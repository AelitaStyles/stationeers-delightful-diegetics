// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Prefabs;
using Stationeers.ScreenKit;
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
	private ConsoleBoardOverlaySlot _liveSlot;
	private ConsoleBoardOverlaySlot _configSlot;
	private bool _overlayActive;
	private bool _powerStateInitialised;
	private bool _wasPoweredOn;
	private float _nextLiveRefreshTime;
	private float _nextConfigRefreshTime;
	private volatile bool _liveDirty = true;
	private volatile bool _configDirty = true;

	/// <summary>The adapter currently bound to this host.</summary>
	public ConsoleBoardAdapter Adapter => _adapter;

	/// <summary>Returns <c>true</c> if <paramref name="board"/> has an active, mounted UIKit overlay.</summary>
	public static bool IsOverlayActive(Motherboard board) =>
		!ReferenceEquals(board, null)
		&& HostsByBoard.TryGetValue(board, out ConsoleBoardHost existing)
		&& existing != null
		&& existing._overlayActive;

	/// <summary>
	/// Attaches or retrieves a <see cref="ConsoleBoardHost"/> on <paramref name="board"/> if an adapter is registered.
	/// Must be called on the Unity main thread.
	/// </summary>
	public static ConsoleBoardHost EnsureAttached(Motherboard board) {
		if (GameManager.IsBatchMode || board == null) {
			return null;
		}
		if (!ConsoleBoardHostHelpers.IsEligibleForOverlay(board)) {
			return null;
		}

		if (HostsByBoard.TryGetValue(board, out ConsoleBoardHost existing) && existing != null) {
			existing.SetOverlayActive(true);
			existing.RefreshViewportScales();
			existing.MarkDirty();
			return existing;
		}

		ConsoleBoardAdapter adapter = ConsoleBoardHostHelpers.TryCreateAdapter(board);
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
		if (GameManager.IsMainThread && board != null && board.ParentComputer != null) {
			ScreenLodBridge.NotifyDirty(board.ParentComputer.AsThing());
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
			host.ResetForRemoval();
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

		ConsoleBoardHostHelpers.ApplyConfigToggle(ActiveHosts);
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

	/// <summary>Shows or hides the UIKit overlays and correspondingly suppresses or restores the underlying vanilla screens.</summary>
	public void SetOverlayActive(bool active) {
		if (_overlayActive == active) {
			return;
		}
		_overlayActive = active;

		_liveSlot?.SetActive(active);
		_configSlot?.SetActive(active);

		if (active) {
			EnsureActiveScreenIndex();
			MarkDirty();
			return;
		}

		_configView?.BlurInputs();
		_adapter?.OnDeactivated();
		ConsoleBoardHostHelpers.RefreshVanillaMultiScreen(_adapter?.Board);
	}

	/// <summary>Marks both live and config views for immediate refresh on the next main-thread frame.</summary>
	public void MarkDirty() {
		_liveDirty = true;
		_configDirty = true;
	}

	/// <summary>Re-runs viewport and aperture fitting on mounted overlay slots after host insertion or reparenting.</summary>
	public void RefreshViewportScales() {
		_liveSlot?.RefreshViewportScale();
		_configSlot?.RefreshViewportScale();
	}

	private void ResetForRemoval() {
		_configView?.BlurInputs();
		_configView?.Invalidate();
		_adapter?.OnDeactivated();
		_powerStateInitialised = false;
		_wasPoweredOn = false;
		_liveSlot?.CancelBoot();
		_configSlot?.CancelBoot();
		MarkDirty();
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

		_liveSlot = ConsoleBoardOverlaySlot.Mount(
			board.Screens[liveIndex],
			LiveRootName,
			ConfigRootName,
			_adapter.LiveScreenStyle,
			_adapter.LiveReferenceSize,
			_adapter.LiveScaleMode,
			_adapter.BuildLiveScreen,
			OnLiveViewportResized
		);
	}

	/// <summary>Mounts the shared UIKit configuration view inside the vanilla <c>Screens[1]</c> root.</summary>
	private void MountConfigScreen(Circuitboard circuitboard) {
		if (circuitboard.Screens == null || circuitboard.Screens.Count < 2 || circuitboard.Screens[1] == null) {
			return;
		}

		_configView = new CircuitboardConfigView(circuitboard, _adapter);
		_configSlot = ConsoleBoardOverlaySlot.Mount(
			circuitboard.Screens[1],
			ConfigRootName,
			LiveRootName,
			ScreenStyle.Terminal,
			400f,
			ScreenScaleMode.FitReference,
			_configView.Build,
			OnConfigViewportResized
		);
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

	/// <summary>
	/// Keeps config-less and <see cref="MultiScreenMotherboard"/> overlays pinned to
	/// <see cref="ConsoleBoardAdapter.LiveScreenIndex"/> and hides sibling vanilla screens.
	/// </summary>
	private void EnsureActiveScreenIndex() {
		if (!_overlayActive || _adapter == null || _adapter.HasConfigScreen || _adapter.Board == null || _adapter.Board.Screens == null) {
			return;
		}

		ConsoleBoardHostHelpers.SyncActiveScreenIndex(_adapter.Board, _adapter.LiveScreenIndex);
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
		UpdatePowerTransition(board, computerThing != null ? computerThing.CustomName : null, isPoweredOn);
		if (!isPoweredOn) {
			return;
		}

		float now = Time.unscaledTime;
		RefreshLiveIfDue(board, now);
		RefreshConfigIfDue(board, now);
	}

	private void UpdatePowerTransition(Motherboard board, string customName, bool isPoweredOn) {
		if (!_powerStateInitialised) {
			_powerStateInitialised = true;
			_wasPoweredOn = isPoweredOn;
			return;
		}

		if (!_wasPoweredOn && isPoweredOn) {
			_wasPoweredOn = true;
			ConsoleBoardHostHelpers.PlayBootAnimationIfEnabled(board, customName, _liveSlot, _configSlot);
		} else if (_wasPoweredOn && !isPoweredOn) {
			_wasPoweredOn = false;
			_liveSlot?.CancelBoot();
			_configSlot?.CancelBoot();
			_configView?.BlurInputs();
			_adapter?.OnDeactivated();
		}
	}

	private void RefreshLiveIfDue(Motherboard board, float now) {
		if (_liveSlot == null || !_liveSlot.IsVisibleInHierarchy || (!_liveDirty && now < _nextLiveRefreshTime)) {
			return;
		}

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

	private void RefreshConfigIfDue(Motherboard board, float now) {
		if (_configSlot == null || !_configSlot.IsVisibleInHierarchy || _configView == null || (!_configDirty && now < _nextConfigRefreshTime)) {
			return;
		}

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

	/// <summary>Releases adapter resources and unregisters this host when the board is destroyed.</summary>
	private void OnDestroy() {
		Teardown(restoreVanilla: false);
	}

	/// <summary>Unsubscribes resize callbacks, optionally restores vanilla UI, and disposes the adapter.</summary>
	private void Teardown(bool restoreVanilla) {
		Motherboard board = _adapter?.Board;
		if (!ReferenceEquals(board, null)) {
			HostsByBoard.TryRemove(board, out _);
		}
		ActiveHosts.Remove(this);

		_liveSlot?.Teardown(restoreVanilla);
		_configSlot?.Teardown(restoreVanilla);
		_liveSlot = null;
		_configSlot = null;

		_overlayActive = false;
		_configView?.BlurInputs();
		_adapter?.OnDeactivated();
		_adapter?.Dispose();
		_adapter = null;
		_configView = null;
	}
}

/// <summary>
/// Encapsulates one mounted UIKit overlay slot (live or config) inside a vanilla board screen root,
/// managing vanilla suppression, viewport scaling, boot animation, and teardown.
/// </summary>
internal sealed class ConsoleBoardOverlaySlot {
	private GameObject _root;
	private ScreenViewportScaler _scaler;
	private ScreenBootOverlay _bootOverlay;
	private SuppressedScreenState _suppressed;
	private Action<Vector2> _resizeHandler;

	/// <summary>Whether this overlay currently has a live root GameObject.</summary>
	public bool HasRoot => _root != null;

	/// <summary>Whether this overlay root is alive and active in the scene hierarchy.</summary>
	public bool IsVisibleInHierarchy => _root != null && _root.activeInHierarchy;

	/// <summary>Suppresses vanilla siblings and mounts a UIKit overlay inside <paramref name="vanillaRoot"/>.</summary>
	public static ConsoleBoardOverlaySlot Mount(
		GameObject vanillaRoot,
		string rootName,
		string siblingRootName,
		ScreenStyle style,
		float referenceSize,
		ScreenScaleMode scaleMode,
		Action<RectTransform> buildContent,
		Action<Vector2> onResized
	) {
		ConsoleBoardOverlaySlot slot = new() {
			_suppressed = SuppressedScreenState.CaptureAndSuppress(vanillaRoot, rootName, siblingRootName),
			_resizeHandler = onResized
		};

		var (root, content) = ScreenBuilder.Create(
			rootName,
			style,
			referenceSize,
			vanillaRoot.transform,
			scaleMode
		);
		LayoutElement le = root.AddComponent<LayoutElement>();
		le.ignoreLayout = true;
		root.transform.SetAsLastSibling();
		ScreenViewportScaler scaler = root.GetComponent<ScreenViewportScaler>();
		if (scaler != null) {
			scaler.UpdateViewportScale();
		}
		slot._root = root;

		buildContent(content);
		slot._scaler = scaler;
		if (slot._scaler != null) {
			slot._scaler.OnViewportResized += onResized;
			if (slot._scaler.VirtualSize.x > 1f && slot._scaler.VirtualSize.y > 1f) {
				onResized(slot._scaler.VirtualSize);
			}
		}
		slot._bootOverlay = ScreenBootOverlay.Attach(content);
		return slot;
	}

	/// <summary>Toggles overlay visibility and correspondingly suppresses or restores vanilla siblings.</summary>
	public void SetActive(bool active) {
		if (active) {
			_suppressed?.Suppress();
		} else {
			_suppressed?.Restore();
		}
		if (_root != null) {
			_root.SetActive(active);
		}
	}

	/// <summary>Recomputes viewport and host aperture scaling for this slot.</summary>
	public void RefreshViewportScale() {
		if (_scaler != null) {
			_scaler.UpdateViewportScale();
		}
	}

	/// <summary>Plays the boot sweep animation if attached.</summary>
	public void PlayBoot(string label, string subtitle) {
		if (_bootOverlay != null) _bootOverlay.Play(label, subtitle);
	}

	/// <summary>Cancels any active boot sweep animation.</summary>
	public void CancelBoot() {
		if (_bootOverlay != null) _bootOverlay.Cancel();
	}

	/// <summary>Detaches resize callbacks and optionally restores vanilla children and destroys the overlay root.</summary>
	public void Teardown(bool restoreVanilla) {
		if (_scaler != null) {
			_scaler.OnViewportResized -= _resizeHandler;
			_scaler = null;
		}
		if (restoreVanilla) {
			_suppressed?.Restore();
			if (_root != null) {
				UnityEngine.Object.Destroy(_root);
				_root = null;
			}
		}
		_bootOverlay = null;
	}
}

/// <summary>
/// Config, vanilla screen-index synchronisation, and boot-animation helpers for <see cref="ConsoleBoardHost"/>.
/// </summary>
internal static class ConsoleBoardHostHelpers {
	/// <summary>Returns whether <paramref name="board"/> is eligible for a UIKit overlay.</summary>
	public static bool IsEligibleForOverlay(Motherboard board) =>
		StationpediaCircuitboardPrefabBuilder.IsStationpediaBoard(board) || DiegeticsConfig.IsDiegeticConsoleScreensEnabled;

	/// <summary>Creates an adapter for <paramref name="board"/> via <see cref="ConsoleBoardRegistry"/>.</summary>
	public static ConsoleBoardAdapter TryCreateAdapter(Motherboard board) =>
		ConsoleBoardRegistry.TryCreateAdapter(board);

	/// <summary>Applies a runtime toggle of diegetic console screens to all active hosts and mounted boards.</summary>
	public static void ApplyConfigToggle(HashSet<ConsoleBoardHost> activeHosts) {
		bool enabled = DiegeticsConfig.IsDiegeticConsoleScreensEnabled;
		foreach (ConsoleBoardHost host in activeHosts.Where(IsToggleableHost)) {
			host.SetOverlayActive(enabled);
		}

		if (enabled && GameManager.GameState == GameState.Running) {
			Motherboard[] boards = UnityEngine.Object.FindObjectsOfType<Motherboard>(includeInactive: true);
			for (int i = 0; i < boards.Length; i++) {
				Motherboard board = boards[i];
				if (board != null && board.ParentComputer != null) {
					ConsoleBoardHost.EnsureAttached(board);
				}
			}
		}
	}

	/// <summary>Refreshes a vanilla <see cref="MultiScreenMotherboard"/> when its UIKit overlay is disabled.</summary>
	public static void RefreshVanillaMultiScreen(Motherboard board) {
		if (board is MultiScreenMotherboard multi) {
			multi.RefreshScreen();
		}
	}

	/// <summary>Pins a config-less board's tab index and vanilla screen active flags to <paramref name="liveIdx"/>.</summary>
	public static void SyncActiveScreenIndex(Motherboard board, int liveIdx) {
		if (board is MultiScreenMotherboard multi && multi.CurrentTab != liveIdx) {
			multi._currentTab = liveIdx;
			if (NetworkManager.IsServer) {
				multi.NetworkUpdateFlags |= 256;
			}
		}

		List<GameObject> screens = board.Screens;
		for (int i = 0; i < screens.Count; i++) {
			GameObject screen = screens[i];
			bool shouldBeActive = i == liveIdx;
			if (screen != null && screen.activeSelf != shouldBeActive) {
				screen.SetActive(shouldBeActive);
			}
		}
	}

	/// <summary>Triggers the console boot sweep animation on whichever overlay slot is active.</summary>
	public static void PlayBootAnimationIfEnabled(
		Motherboard board,
		string customName,
		ConsoleBoardOverlaySlot liveSlot,
		ConsoleBoardOverlaySlot configSlot
	) {
		if (!DiegeticsConfig.IsScreenBootAnimationEnabled) {
			return;
		}

		string bootLabel = !string.IsNullOrWhiteSpace(customName) ? customName : board.DisplayName;
		// Check vanilla screen activeSelf rather than activeInHierarchy because Computer.Screen
		// may not activate until later on the same power-on frame.
		bool configActive = configSlot != null
			&& configSlot.HasRoot
			&& board.Screens != null
			&& board.Screens.Count > 1
			&& board.Screens[1] != null
			&& board.Screens[1].activeSelf;
		if (configActive) {
			configSlot.PlayBoot(bootLabel, "DATA BUS");
		} else {
			liveSlot?.PlayBoot(bootLabel, "DATA BUS");
		}
	}

	private static bool IsToggleableHost(ConsoleBoardHost host) =>
		host != null && !StationpediaCircuitboardPrefabBuilder.IsStationpediaBoard(host.Adapter?.Board);
}
