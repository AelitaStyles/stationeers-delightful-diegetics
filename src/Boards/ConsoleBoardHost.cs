// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Prefabs;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Manages non-destructive UIKit screen overlays mounted inside a <see cref="Motherboard"/>'s
/// vanilla <c>Screens[0]</c> (live) and <c>Screens[1]</c> (config) roots.
/// Travelling inside the vanilla screen roots ensures Large Consoles, Modular Consoles Reloaded,
/// and <see cref="Circuitboard.SetMode"/> work automatically without altering vanilla hierarchy.
/// </summary>
internal sealed class ConsoleBoardHost : MonoBehaviour {
	private const string LiveRootName = "DD_LiveScreen";
	private const string ConfigRootName = "DD_ConfigScreen";

	private static readonly HashSet<ConsoleBoardHost> ActiveHosts = new();
	private static readonly ConcurrentDictionary<Motherboard, ConsoleBoardHost> HostsByBoard = new();

	private ConsoleBoardAdapter _adapter;
	private CircuitboardConfigView _configView;
	private GameObject _liveRoot;
	private GameObject _configRoot;
	private ScreenViewportScaler _liveScaler;
	private ScreenViewportScaler _configScaler;
	private ScreenBootOverlay _liveBootOverlay;
	private ScreenBootOverlay _configBootOverlay;
	private SuppressedScreenState _suppressedLive;
	private SuppressedScreenState _suppressedConfig;
	private bool _overlayActive;
	private bool _powerStateInitialised;
	private bool _wasPoweredOn;
	private float _nextLiveRefreshTime;
	private float _nextConfigRefreshTime;
	private volatile bool _liveDirty = true;
	private volatile bool _configDirty = true;

	/// <summary>The adapter currently bound to this host.</summary>
	public ConsoleBoardAdapter Adapter => _adapter;

	/// <summary>
	/// Attaches or retrieves a <see cref="ConsoleBoardHost"/> on <paramref name="board"/> if an adapter is registered.
	/// Must be called on the Unity main thread.
	/// </summary>
	public static ConsoleBoardHost EnsureAttached(Motherboard board) {
		if (GameManager.IsBatchMode || board == null) {
			return null;
		}
		bool isCustomBoard = StationpediaCircuitboardPrefabBuilder.IsStationpediaBoard(board);
		if (!isCustomBoard && !DiegeticsConfig.IsDiegeticConsoleScreensEnabled) {
			return null;
		}

		if (HostsByBoard.TryGetValue(board, out ConsoleBoardHost existing) && existing != null) {
			existing.SetOverlayActive(true);
			existing.MarkDirty();
			return existing;
		}

		ConsoleBoardAdapter adapter = ConsoleBoardRegistry.TryCreateAdapter(board);
		if (adapter == null) {
			return null;
		}

		ConsoleBoardHost host = board.gameObject.AddComponent<ConsoleBoardHost>();
		host.Initialise(adapter);
		return host;
	}

	/// <summary>
	/// Marks any attached host on <paramref name="board"/> dirty so it refreshes on the next main-thread frame.
	/// Safe to call from background simulation threads.
	/// </summary>
	public static void NotifyDirty(Motherboard board) {
		if (GameManager.IsBatchMode || ReferenceEquals(board, null)) {
			return;
		}
		if (HostsByBoard.TryGetValue(board, out ConsoleBoardHost host) && !ReferenceEquals(host, null)) {
			host.MarkDirty();
		}
	}

	/// <summary>
	/// Invoked after vanilla <see cref="Motherboard.RefreshScreen"/> completes so config-less and
	/// <see cref="MultiScreenMotherboard"/> overlays stay pinned to <see cref="ConsoleBoardAdapter.LiveScreenIndex"/>
	/// even if a save load or network update switched <c>CurrentTab</c>.
	/// </summary>
	public static void OnVanillaRefreshScreen(Motherboard board) {
		if (GameManager.IsBatchMode || ReferenceEquals(board, null)) {
			return;
		}
		if (HostsByBoard.TryGetValue(board, out ConsoleBoardHost host) && !ReferenceEquals(host, null)) {
			if (GameManager.IsMainThread && host != null) {
				host.EnsureActiveScreenIndex();
			}
			host.MarkDirty();
		}
	}

	/// <summary>
	/// Clears cached view state when <paramref name="board"/> is removed from a computer so
	/// re-inserting it into another console forces a full refresh.
	/// </summary>
	public static void NotifyRemoved(Motherboard board) {
		if (GameManager.IsBatchMode || board == null) {
			return;
		}
		if (HostsByBoard.TryGetValue(board, out ConsoleBoardHost host) && host != null) {
			host._configView?.BlurInputs();
			host._configView?.Invalidate();
			host._adapter?.OnDeactivated();
			host._powerStateInitialised = false;
			host._wasPoweredOn = false;
			host._liveBootOverlay?.Cancel();
			host._configBootOverlay?.Cancel();
			host.MarkDirty();
		}
	}

	/// <summary>
	/// Applies runtime toggles of <see cref="DiegeticsConfig.DiegeticConsoleScreens"/> to all
	/// active hosts and attaches to any already-mounted supported boards when re-enabled.
	/// </summary>
	public static void OnConfigToggled() {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread) {
			return;
		}

		bool enabled = DiegeticsConfig.IsDiegeticConsoleScreensEnabled;
		foreach (ConsoleBoardHost host in ActiveHosts) {
			if (host != null && !StationpediaCircuitboardPrefabBuilder.IsStationpediaBoard(host._adapter?.Board)) {
				host.SetOverlayActive(enabled);
			}
		}

		if (!enabled || GameManager.GameState != GameState.Running) {
			return;
		}

		Motherboard[] boards = UnityEngine.Object.FindObjectsOfType<Motherboard>(includeInactive: true);
		for (int i = 0; i < boards.Length; i++) {
			Motherboard board = boards[i];
			if (board != null && board.ParentComputer != null) {
				EnsureAttached(board);
			}
		}
	}

	/// <summary>
	/// Restores vanilla screens if still alive, disposes adapters, and clears tracked host references
	/// on world teardown or plugin shutdown.
	/// </summary>
	public static void ClearSessionState() {
		if (ActiveHosts.Count > 0) {
			List<ConsoleBoardHost> snapshot = new(ActiveHosts);
			ActiveHosts.Clear();
			HostsByBoard.Clear();
			for (int i = 0; i < snapshot.Count; i++) {
				ConsoleBoardHost host = snapshot[i];
				if (host != null) {
					host.Teardown(restoreVanilla: true);
				}
			}
		} else {
			HostsByBoard.Clear();
		}
	}

	/// <summary>Registers this host and mounts the adapter's live and config overlays.</summary>
	private void Initialise(ConsoleBoardAdapter adapter) {
		_adapter = adapter;
		ActiveHosts.Add(this);
		HostsByBoard[_adapter.Board] = this;

		try {
			if (_adapter.HasLiveScreen) {
				MountLiveScreen();
			}
			if (_adapter.HasConfigScreen && _adapter.Board is Circuitboard circuitboard) {
				MountConfigScreen(circuitboard);
			}
			_overlayActive = true;
			EnsureActiveScreenIndex();
			MarkDirty();
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogError(
				$"Failed to initialise console board host for {_adapter.Board?.GetType().Name}: {ex}"
			);
			Teardown(restoreVanilla: true);
			Destroy(this);
		}
	}

	/// <summary>Mounts the UIKit live screen inside the vanilla <c>Screens[LiveScreenIndex]</c> root.</summary>
	private void MountLiveScreen() {
		Motherboard board = _adapter.Board;
		int liveIndex = _adapter.LiveScreenIndex;
		if (board.Screens == null || liveIndex < 0 || liveIndex >= board.Screens.Count || board.Screens[liveIndex] == null) {
			return;
		}

		GameObject vanillaRoot = board.Screens[liveIndex];
		_suppressedLive = SuppressedScreenState.CaptureAndSuppress(vanillaRoot, LiveRootName, ConfigRootName);

		var (root, content) = ScreenBuilder.Create(
			LiveRootName,
			_adapter.LiveScreenStyle,
			_adapter.LiveReferenceSize,
			vanillaRoot.transform,
			_adapter.LiveScaleMode
		);
		ConfigureOverlayRoot(root);
		_liveRoot = root;

		_adapter.BuildLiveScreen(content);
		_liveScaler = root.GetComponent<ScreenViewportScaler>();
		if (_liveScaler != null) {
			_liveScaler.OnViewportResized += OnLiveViewportResized;
			if (_liveScaler.VirtualSize.x > 1f && _liveScaler.VirtualSize.y > 1f) {
				_adapter.NotifyViewportResized(_liveScaler.VirtualSize);
			}
		}
		_liveBootOverlay = ScreenBootOverlay.Attach(content);
	}

	/// <summary>Mounts the shared UIKit configuration view inside the vanilla <c>Screens[1]</c> root.</summary>
	private void MountConfigScreen(Circuitboard circuitboard) {
		if (circuitboard.Screens == null || circuitboard.Screens.Count < 2 || circuitboard.Screens[1] == null) {
			return;
		}

		GameObject vanillaRoot = circuitboard.Screens[1];
		_suppressedConfig = SuppressedScreenState.CaptureAndSuppress(vanillaRoot, LiveRootName, ConfigRootName);

		var (root, content) = ScreenBuilder.Create(
			ConfigRootName,
			ScreenStyle.Terminal,
			400f,
			vanillaRoot.transform,
			ScreenScaleMode.FitReference
		);
		ConfigureOverlayRoot(root);
		_configRoot = root;

		_configView = new CircuitboardConfigView(circuitboard, _adapter);
		_configView.Build(content);
		_configScaler = root.GetComponent<ScreenViewportScaler>();
		if (_configScaler != null) {
			_configScaler.OnViewportResized += OnConfigViewportResized;
			if (_configScaler.VirtualSize.x > 1f && _configScaler.VirtualSize.y > 1f) {
				_configView.OnViewportResized(_configScaler.VirtualSize);
			}
		}
		_configBootOverlay = ScreenBootOverlay.Attach(content);
	}

	/// <summary>Forwards live viewport resize events to the adapter and schedules a redraw.</summary>
	private void OnLiveViewportResized(Vector2 virtualSize) {
		_adapter?.NotifyViewportResized(virtualSize);
		_liveDirty = true;
	}

	/// <summary>Forwards config viewport resize events to the config view and schedules a redraw.</summary>
	private void OnConfigViewportResized(Vector2 virtualSize) {
		_configView?.OnViewportResized(virtualSize);
		_configDirty = true;
	}

	/// <summary>Excludes an overlay root from parent layouts and keeps it on top of suppressed vanilla siblings.</summary>
	private static void ConfigureOverlayRoot(GameObject root) {
		LayoutElement le = root.AddComponent<LayoutElement>();
		le.ignoreLayout = true;
		root.transform.SetAsLastSibling();
		root.GetComponent<ScreenViewportScaler>()?.UpdateViewportScale();
	}

	/// <summary>
	/// Shows or hides the UIKit overlays and correspondingly suppresses or restores the underlying vanilla screens.
	/// </summary>
	public void SetOverlayActive(bool active) {
		if (_overlayActive == active) {
			return;
		}
		_overlayActive = active;

		if (active) {
			_suppressedLive?.Suppress();
			_suppressedConfig?.Suppress();
		} else {
			_suppressedLive?.Restore();
			_suppressedConfig?.Restore();
		}

		if (!active) {
			_configView?.BlurInputs();
			_adapter?.OnDeactivated();
		}

		if (_liveRoot != null) {
			_liveRoot.SetActive(active);
		}
		if (_configRoot != null) {
			_configRoot.SetActive(active);
		}
		if (active) {
			EnsureActiveScreenIndex();
			MarkDirty();
		} else if (_adapter?.Board is MultiScreenMotherboard multi) {
			multi.RefreshScreen();
		}
	}

	/// <summary>
	/// Keeps config-less and <see cref="MultiScreenMotherboard"/> overlays pinned to
	/// <see cref="ConsoleBoardAdapter.LiveScreenIndex"/> and hides sibling vanilla screens.
	/// </summary>
	private void EnsureActiveScreenIndex() {
		if (!_overlayActive || _adapter == null || _adapter.HasConfigScreen || _adapter.Board?.Screens == null) {
			return;
		}

		int liveIdx = _adapter.LiveScreenIndex;
		if (_adapter.Board is MultiScreenMotherboard multi && multi.CurrentTab != liveIdx) {
			multi._currentTab = liveIdx;
			if (NetworkManager.IsServer) {
				multi.NetworkUpdateFlags |= 256;
			}
		}

		for (int i = 0; i < _adapter.Board.Screens.Count; i++) {
			GameObject screen = _adapter.Board.Screens[i];
			if (screen != null) {
				bool shouldBeActive = i == liveIdx;
				if (screen.activeSelf != shouldBeActive) {
					screen.SetActive(shouldBeActive);
				}
			}
		}
	}

	/// <summary>Marks both live and config views for immediate refresh on the next main-thread frame.</summary>
	public void MarkDirty() {
		_liveDirty = true;
		_configDirty = true;
	}

	/// <summary>Tracks console power transitions and refreshes visible live and config views.</summary>
	private void Update() {
		if (!_overlayActive || _adapter == null || _adapter.Board == null || WorldManager.IsGamePaused) {
			return;
		}

		Motherboard board = _adapter.Board;
		if (board.ParentComputer == null) {
			return;
		}

		var computerThing = board.ParentComputer.AsThing();
		bool isPoweredOn = computerThing != null && computerThing.OnOff && computerThing.Powered;
		if (!_powerStateInitialised) {
			_powerStateInitialised = true;
			_wasPoweredOn = isPoweredOn;
		} else if (!_wasPoweredOn && isPoweredOn) {
			_wasPoweredOn = true;
			string bootLabel = !string.IsNullOrWhiteSpace(computerThing.CustomName)
				? computerThing.CustomName
				: board.DisplayName;
			// Check vanilla screen activeSelf rather than activeInHierarchy because Computer.Screen
			// may not activate until later on the same power-on frame.
			bool configActive = _configRoot != null
				&& board.Screens != null
				&& board.Screens.Count > 1
				&& board.Screens[1] != null
				&& board.Screens[1].activeSelf;
			if (DiegeticsConfig.IsScreenBootAnimationEnabled) {
				if (configActive) {
					_configBootOverlay?.Play(bootLabel, "DATA BUS");
				} else {
					_liveBootOverlay?.Play(bootLabel, "DATA BUS");
				}
			}
		} else if (_wasPoweredOn && !isPoweredOn) {
			_wasPoweredOn = false;
			_liveBootOverlay?.Cancel();
			_configBootOverlay?.Cancel();
			_configView?.BlurInputs();
			_adapter?.OnDeactivated();
		}

		if (!isPoweredOn) {
			return;
		}

		float now = Time.unscaledTime;

		if (_liveRoot != null && _liveRoot.activeInHierarchy) {
			if (_liveDirty || now >= _nextLiveRefreshTime) {
				_liveDirty = false;
				_nextLiveRefreshTime = now + Math.Max(0.05f, _adapter.RefreshInterval);
				try {
					_adapter.RefreshLive();
				} catch (Exception ex) {
					DelightfulDiegeticsPlugin.Log?.LogError(
						$"Error refreshing live screen for {board.GetType().Name}: {ex}"
					);
				}
			}
		}

		if (_configRoot != null && _configRoot.activeInHierarchy && _configView != null) {
			if (_configDirty || now >= _nextConfigRefreshTime) {
				_configDirty = false;
				_nextConfigRefreshTime = now + 0.35f;
				try {
					_configView.Refresh();
				} catch (Exception ex) {
					DelightfulDiegeticsPlugin.Log?.LogError(
						$"Error refreshing config screen for {board.GetType().Name}: {ex}"
					);
				}
			}
		}
	}

	/// <summary>Releases adapter resources and unregisters this host when the board is destroyed.</summary>
	private void OnDestroy() {
		Teardown(restoreVanilla: false);
	}

	/// <summary>Unsubscribes resize callbacks, optionally restores vanilla UI, and disposes the adapter.</summary>
	private void Teardown(bool restoreVanilla) {
		if (_liveScaler != null) {
			_liveScaler.OnViewportResized -= OnLiveViewportResized;
			_liveScaler = null;
		}
		if (_configScaler != null) {
			_configScaler.OnViewportResized -= OnConfigViewportResized;
			_configScaler = null;
		}

		Motherboard board = _adapter?.Board;
		if (!ReferenceEquals(board, null)) {
			HostsByBoard.TryRemove(board, out _);
		}
		ActiveHosts.Remove(this);

		if (restoreVanilla) {
			_suppressedLive?.Restore();
			_suppressedConfig?.Restore();
			if (_liveRoot != null) {
				Destroy(_liveRoot);
				_liveRoot = null;
			}
			if (_configRoot != null) {
				Destroy(_configRoot);
				_configRoot = null;
			}
		}

		_overlayActive = false;
		_configView?.BlurInputs();
		_adapter?.OnDeactivated();
		_liveBootOverlay = null;
		_configBootOverlay = null;
		_adapter?.Dispose();
		_adapter = null;
		_configView = null;
	}

}
