// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Prefabs;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Manages a non-destructive UIKit overlay mounted inside a supported vanilla utility
/// <see cref="Cartridge"/>'s <see cref="Cartridge.RectTransform"/>, drives Alt-to-inspect
/// <see cref="HandheldInspectIk"/>, and supports clean runtime toggling.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class CartridgeScreenHost : MonoBehaviour {
	private const string OverlayRootName = "DD_CartridgeScreen";
	private const float InspectTransitionSpeed = 6.5f;

	private static readonly HashSet<CartridgeScreenHost> ActiveHosts = new();
	private static readonly ConcurrentDictionary<Cartridge, CartridgeScreenHost> ByCartridge = new();

	private CartridgeScreenAdapter _adapter;
	private GameObject _overlayRoot;
	private SuppressedScreenState _suppressedVanilla;
	private bool _overlayActive;
	private float _nextRefreshTime;
	private volatile bool _dirty = true;

	private readonly HandheldInspectState _inspect = new(Networking.DiegeticsNetwork.SendCartridgeInspect);
	private Canvas _tabletCanvas;
	private GraphicRaycaster _tabletRaycaster;
	private bool _raycasterActive;

	/// <summary>Looks up an attached host for <paramref name="cartridge"/>. Safe to call off-thread.</summary>
	public static bool TryGet(Cartridge cartridge, out CartridgeScreenHost host) {
		if (ReferenceEquals(cartridge, null)) {
			host = null;
			return false;
		}
		return ByCartridge.TryGetValue(cartridge, out host);
	}

	/// <summary>
	/// Attaches or retrieves a <see cref="CartridgeScreenHost"/> on <paramref name="cartridge"/>
	/// if it is a supported vanilla utility cartridge. Must be called on the Unity main thread.
	/// </summary>
	public static CartridgeScreenHost EnsureAttached(Cartridge cartridge) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || cartridge == null) {
			return null;
		}
		bool isCustomMedical = MedicalCartridgePrefabBuilder.IsMedicalCartridge(cartridge);
		if (!isCustomMedical && !DiegeticsConfig.IsDiegeticCartridgeScreensEnabled) {
			return null;
		}
		if (StationpediaCartridgeBehaviour.TryGet(cartridge, out _)) {
			return null;
		}

		if (ByCartridge.TryGetValue(cartridge, out CartridgeScreenHost existing) && existing != null) {
			existing.SetOverlayActive(true);
			existing.ConfigureCanvasSharpness();
			existing.MarkDirty();
			return existing;
		}

		CartridgeScreenAdapter adapter = CartridgeScreenRegistry.TryCreateAdapter(cartridge);
		if (adapter == null) {
			return null;
		}

		CartridgeScreenHost host = cartridge.gameObject.AddComponent<CartridgeScreenHost>();
		host.Initialise(adapter);
		return host;
	}

	/// <summary>Marks an attached cartridge host dirty for refresh on the next main-thread update. Safe off-thread.</summary>
	public static void NotifyDirty(Cartridge cartridge) {
		if (GameManager.IsBatchMode || ReferenceEquals(cartridge, null)) {
			return;
		}
		if (ByCartridge.TryGetValue(cartridge, out CartridgeScreenHost host) && !ReferenceEquals(host, null)) {
			host.MarkDirty();
		}
	}

	/// <summary>Handles cartridge removal from a tablet (clears inspect state).</summary>
	public static void NotifyRemoved(Cartridge cartridge) {
		if (GameManager.IsBatchMode || cartridge == null) {
			return;
		}
		if (ByCartridge.TryGetValue(cartridge, out CartridgeScreenHost host) && host != null) {
			host._inspect.Reset(cartridge);
			host.DisableRaycaster(cartridge.Tablet);
			host._tabletCanvas = null;
			host._tabletRaycaster = null;
			host.MarkDirty();
		}
	}

	/// <summary>Applies runtime toggles of <see cref="DiegeticsConfig.DiegeticCartridgeScreens"/>.</summary>
	public static void OnConfigToggled() {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread) {
			return;
		}

		bool enabled = DiegeticsConfig.IsDiegeticCartridgeScreensEnabled;
		foreach (CartridgeScreenHost host in ActiveHosts) {
			if (host != null) {
				bool keepActive = enabled || (host._adapter != null && MedicalCartridgePrefabBuilder.IsMedicalCartridge(host._adapter.Cartridge));
				host.SetOverlayActive(keepActive);
			}
		}

		if (!enabled || GameManager.GameState != GameState.Running) {
			return;
		}

		for (int i = 0; i < Cartridge.AllCartridges.Count; i++) {
			Cartridge c = Cartridge.AllCartridges[i];
			if (c != null && c.Tablet != null) {
				EnsureAttached(c);
			}
		}
	}

	/// <summary>Restores vanilla screens and clears static tracking on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		GpsAdapter.ClearSessionWaypoints();
		if (ActiveHosts.Count > 0) {
			List<CartridgeScreenHost> snapshot = new(ActiveHosts);
			ActiveHosts.Clear();
			ByCartridge.Clear();
			for (int i = 0; i < snapshot.Count; i++) {
				CartridgeScreenHost host = snapshot[i];
				if (host != null) {
					host.Teardown(restoreVanilla: true);
				}
			}
		} else {
			ByCartridge.Clear();
		}
	}

	/// <summary>Updates inspect state received from a remote multiplayer peer.</summary>
	public void SetRemoteInspecting(bool inspecting) {
		_inspect.SetRemoteInspecting(inspecting);
	}

	/// <summary>Forwards tablet scroll deltas to the active adapter.</summary>
	public bool HandleScroll(Vector2 scrollDelta) {
		return _overlayActive && _adapter != null && _adapter.HandleScroll(scrollDelta);
	}

	/// <summary>Marks the overlay for immediate refresh on the next frame.</summary>
	public void MarkDirty() {
		_dirty = true;
	}

	/// <summary>Mounts the adapter's UIKit screen inside the cartridge's WorldSpace canvas and suppresses vanilla widgets.</summary>
	private void Initialise(CartridgeScreenAdapter adapter) {
		_adapter = adapter;
		ActiveHosts.Add(this);
		ByCartridge[_adapter.Cartridge] = this;

		try {
			RectTransform rect = _adapter.Cartridge.RectTransform;
			if (rect == null) {
				Teardown(restoreVanilla: false);
				Destroy(this);
				return;
			}

			CaptureAndSuppressVanilla(rect);
			var (root, content) = TabletScreenHost.CreateScreen(
				rect,
				name: OverlayRootName,
				style: _adapter.Style,
				referenceSize: _adapter.ReferenceSize
			);
			ConfigureOverlayRoot(root);
			_overlayRoot = root;
			_adapter.BuildScreen(content);

			_overlayActive = true;
			ConfigureCanvasSharpness();
			MarkDirty();
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogError(
				$"Failed to initialise cartridge host for {_adapter.Cartridge?.GetType().Name}: {ex}"
			);
			Teardown(restoreVanilla: true);
			Destroy(this);
		}
	}

	/// <summary>Captures vanilla child elements under <paramref name="rect"/> and soft-hides them.</summary>
	private void CaptureAndSuppressVanilla(RectTransform rect) {
		List<Transform> targets = new();
		_adapter.CollectSuppressedVanillaChildren(rect, OverlayRootName, targets);
		_suppressedVanilla = SuppressedScreenState.CaptureChildrenAndSuppress(targets, OverlayRootName);
	}

	/// <summary>Soft-hides captured vanilla cartridge UI children.</summary>
	private void SuppressVanilla() => _suppressedVanilla?.Suppress();

	/// <summary>Restores captured vanilla cartridge UI children.</summary>
	private void RestoreVanilla() => _suppressedVanilla?.Restore();

	/// <summary>Stretches the UIKit overlay root to fill the cartridge screen rect.</summary>
	private static void ConfigureOverlayRoot(GameObject root) {
		UiPrimitives.StretchFull(root.GetComponent<RectTransform>());
		LayoutElement le = root.AddComponent<LayoutElement>();
		le.ignoreLayout = true;
		root.transform.SetAsLastSibling();
	}

	/// <summary>Ensures the cartridge canvas has TexCoord1 enabled for crisp SDF text rendering.</summary>
	private void ConfigureCanvasSharpness() {
		if (_adapter?.Cartridge?.Tablet != null) {
			TabletScreenHost.ConfigureCanvasSharpness(_adapter.Cartridge.Tablet);
		}
	}

	/// <summary>Shows or hides the UIKit overlay and updates adapter active state accordingly.</summary>
	private void SetOverlayActive(bool active) {
		if (_overlayActive == active) {
			return;
		}
		_overlayActive = active;

		if (_suppressedVanilla != null) {
			if (active) {
				SuppressVanilla();
			} else {
				RestoreVanilla();
			}
		}
		if (_overlayRoot != null) {
			_overlayRoot.SetActive(active);
		}
		if (!active) {
			_inspect.Reset(_adapter?.Cartridge);
			DisableRaycaster(_adapter?.Cartridge?.Tablet);
		} else {
			MarkDirty();
		}
	}

	/// <summary>Tracks local inspect-key input, visibility, and periodic adapter telemetry refreshes.</summary>
	private void Update() {
		if (!_overlayActive || _adapter == null || _adapter.Cartridge == null) {
			return;
		}

		Cartridge cartridge = _adapter.Cartridge;
		bool localInspect = HandheldInspectState.IsLocalActiveHeldTablet(cartridge)
			&& HandheldInspectState.IsLocalInspectInputActive();
		_inspect.SyncLocalInspect(cartridge, localInspect);
		_inspect.SetCrosshairHidden(localInspect);

		if (localInspect || _raycasterActive) {
			_raycasterActive = TabletScreenHost.SetRaycasterEnabled(
				cartridge.Tablet, localInspect, ref _tabletCanvas, ref _tabletRaycaster);
		}

		if (WorldManager.IsGamePaused) {
			return;
		}

		Tablet tablet = cartridge.Tablet;
		if (tablet == null || !tablet.OnOff || !tablet.Powered || _overlayRoot == null || !_overlayRoot.activeInHierarchy) {
			return;
		}

		float now = Time.unscaledTime;
		if (_dirty || now >= _nextRefreshTime) {
			_dirty = false;
			_nextRefreshTime = now + Math.Max(0.05f, _adapter.RefreshInterval);
			try {
				_adapter.Refresh();
			} catch (Exception ex) {
				DelightfulDiegeticsPlugin.Log?.LogError(
					$"Error refreshing cartridge screen for {cartridge.GetType().Name}: {ex}"
				);
			}
		}
	}

	/// <summary>Updates handheld arm-IK inspect pose and per-frame adapter animations.</summary>
	private void LateUpdate() {
		if (!_overlayActive || _adapter == null || _adapter.Cartridge == null || GameManager.IsBatchMode || WorldManager.IsGamePaused) {
			return;
		}

		Cartridge cartridge = _adapter.Cartridge;
		Tablet tablet = cartridge.Tablet;
		if (tablet == null || !tablet.OnOff || !tablet.Powered || tablet.Screen == null || tablet.Cartridge != cartridge) {
			_inspect.Reset(cartridge);
			return;
		}

		_inspect.ApplyHeldItemIk(
			tablet,
			tablet.Screen.transform,
			HandheldInspectState.IsLocalInspectInputActive(),
			InspectTransitionSpeed
		);
	}

	/// <summary>Clears inspect state and raycasting when the cartridge is disabled.</summary>
	private void OnDisable() {
		Cartridge cartridge = _adapter?.Cartridge;
		_inspect.Reset(cartridge);
		DisableRaycaster(cartridge != null ? cartridge.Tablet : null);
	}

	/// <summary>Tears down the overlay and unregisters this host on destruction.</summary>
	private void OnDestroy() {
		Teardown(restoreVanilla: false);
	}

	/// <summary>Disables free-cursor UI raycasting on <paramref name="tablet"/> when exiting inspect zoom.</summary>
	private void DisableRaycaster(Tablet tablet) {
		if (_raycasterActive || _tabletRaycaster != null) {
			_raycasterActive = TabletScreenHost.SetRaycasterEnabled(
				tablet, false, ref _tabletCanvas, ref _tabletRaycaster);
		}
	}

	/// <summary>Destroys the UIKit overlay, restores vanilla widgets if requested, and clears tracking state.</summary>
	private void Teardown(bool restoreVanilla) {
		Cartridge cartridge = _adapter?.Cartridge;
		_inspect.Reset(cartridge);
		DisableRaycaster(cartridge != null ? cartridge.Tablet : null);
		_tabletCanvas = null;
		_tabletRaycaster = null;

		if (!ReferenceEquals(cartridge, null)) {
			ByCartridge.TryRemove(cartridge, out _);
		}
		ActiveHosts.Remove(this);

		if (restoreVanilla) {
			RestoreVanilla();
			if (_overlayRoot != null) {
				Destroy(_overlayRoot);
				_overlayRoot = null;
			}
		}

		_overlayActive = false;
		_adapter?.Dispose();
		_adapter = null;
	}
}
