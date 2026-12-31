// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Prefabs;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Manages a non-destructive UIKit overlay mounted inside a supported vanilla utility
/// <see cref="Cartridge"/>'s <see cref="Cartridge.RectTransform"/>, drives Alt-to-inspect
/// <see cref="HandheldInspectIk"/>, and supports clean runtime toggling.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class CartridgeScreenHost : MonoBehaviour {
	private const float InspectTransitionSpeed = 6.5f;

	private readonly CartridgeOverlayController _overlay = new();
	private readonly HandheldInspectState _inspect = new(Networking.DiegeticsNetwork.SendCartridgeInspect);

	private CartridgeScreenAdapter _adapter;
	private float _nextRefreshTime;
	private volatile bool _dirty = true;
	private bool _wasTelemetryVisible;

	/// <summary><c>true</c> while this host's UIKit overlay is mounted and active.</summary>
	internal bool IsOverlayActive => _overlay.IsActive;

	/// <summary><c>true</c> if this host wraps a custom craftable cartridge (<c>CartridgeMedical</c> or <c>CartridgeLink</c>).</summary>
	internal bool IsCustomCartridge =>
		_adapter != null
		&& (MedicalCartridgePrefabBuilder.IsMedicalCartridge(_adapter.Cartridge)
			|| LinkCartridgePrefabBuilder.IsLinkCartridge(_adapter.Cartridge));

	/// <summary>Looks up an attached host for <paramref name="cartridge"/>. Safe to call off-thread.</summary>
	public static bool TryGet(Cartridge cartridge, out CartridgeScreenHost host) =>
		CartridgeHostTracker.TryGet(cartridge, out host);

	/// <summary>
	/// Attaches or retrieves a <see cref="CartridgeScreenHost"/> on <paramref name="cartridge"/>
	/// if it is a supported vanilla utility cartridge. Must be called on the Unity main thread.
	/// </summary>
	public static CartridgeScreenHost EnsureAttached(Cartridge cartridge) =>
		CartridgeHostTracker.EnsureAttached(cartridge);

	/// <summary>
	/// Returns <c>true</c> when <paramref name="cartridge"/> has an active UIKit overlay,
	/// lazily attaching one on the main thread when mounted in a tablet.
	/// </summary>
	public static bool IsOverlayActiveOrAttach(Cartridge cartridge) {
		if (GameManager.IsBatchMode || ReferenceEquals(cartridge, null)) {
			return false;
		}
		if (CartridgeHostTracker.TryGet(cartridge, out CartridgeScreenHost host) && !ReferenceEquals(host, null)) {
			return host.IsOverlayActive;
		}
		if (GameManager.IsMainThread && cartridge != null && cartridge.Tablet != null) {
			host = EnsureAttached(cartridge);
			return host != null && host.IsOverlayActive;
		}
		return false;
	}

	/// <summary>Marks an attached cartridge host dirty for refresh on the next main-thread update. Safe off-thread.</summary>
	public static void NotifyDirty(Cartridge cartridge) {
		if (GameManager.IsBatchMode || ReferenceEquals(cartridge, null)) {
			return;
		}
		if (CartridgeHostTracker.TryGet(cartridge, out CartridgeScreenHost host) && !ReferenceEquals(host, null)) {
			host.MarkDirty();
		}
	}

	/// <summary>Handles cartridge removal from a tablet (clears inspect state).</summary>
	public static void NotifyRemoved(Cartridge cartridge) {
		if (GameManager.IsBatchMode || cartridge == null) {
			return;
		}
		if (CartridgeHostTracker.TryGet(cartridge, out CartridgeScreenHost host) && host != null) {
			host._inspect.Reset(cartridge);
			host._overlay.DisableRaycaster(cartridge.Tablet, clearCache: true);
			host.MarkDirty();
		}
	}

	/// <summary>Applies runtime toggles of <see cref="DiegeticsConfig.DiegeticCartridgeScreens"/>.</summary>
	public static void OnConfigToggled() => CartridgeHostTracker.OnConfigToggled();

	/// <summary>Restores vanilla screens and clears static tracking on world teardown or shutdown.</summary>
	public static void ClearSessionState() => CartridgeHostTracker.ClearSessionState();

	/// <summary>Updates inspect state received from a remote multiplayer peer.</summary>
	public void SetRemoteInspecting(bool inspecting) => _inspect.SetRemoteInspecting(inspecting);

	/// <summary>Forwards tablet scroll deltas to the active adapter.</summary>
	public bool HandleScroll(Vector2 scrollDelta) =>
		_overlay.IsActive && _adapter != null && _adapter.HandleScroll(scrollDelta);

	/// <summary>Forwards completed tablet scans to adapters that support scan-to-pin (such as <see cref="LinkCartridgeAdapter"/>).</summary>
	public bool HandleScannedThing(Assets.Scripts.Objects.Thing thing) =>
		_overlay.IsActive && _adapter is LinkCartridgeAdapter link && link.HandleScannedThing(thing);

	/// <summary>Marks the overlay for immediate refresh on the next frame.</summary>
	public void MarkDirty() => _dirty = true;

	/// <summary>Reactivates an already-mounted host and refreshes canvas sharpness.</summary>
	internal void Reactivate() {
		SetOverlayActive(true);
		CartridgeOverlayController.ConfigureCanvasSharpness(_adapter?.Cartridge);
		MarkDirty();
	}

	/// <summary>Mounts the adapter's UIKit screen inside the cartridge's WorldSpace canvas and suppresses vanilla widgets.</summary>
	internal void Initialise(CartridgeScreenAdapter adapter) {
		_adapter = adapter;
		CartridgeHostTracker.Register(_adapter.Cartridge, this);

		try {
			if (!_overlay.TryMount(_adapter)) {
				Teardown(restoreVanilla: false);
				Destroy(this);
				return;
			}
			MarkDirty();
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogError(
				$"Failed to initialise cartridge host for {_adapter.Cartridge?.GetType().Name}: {ex}"
			);
			Teardown(restoreVanilla: true);
			Destroy(this);
		}
	}

	/// <summary>Shows or hides the UIKit overlay and updates adapter active state accordingly.</summary>
	internal void SetOverlayActive(bool active) {
		if (!_overlay.SetActive(active)) {
			return;
		}
		if (!active) {
			Cartridge cartridge = _adapter?.Cartridge;
			_inspect.Reset(cartridge);
			_overlay.DisableRaycaster(cartridge != null ? cartridge.Tablet : null);
		} else {
			MarkDirty();
		}
	}

	/// <summary>Destroys the UIKit overlay, restores vanilla widgets if requested, and clears tracking state.</summary>
	internal void Teardown(bool restoreVanilla) {
		Cartridge cartridge = _adapter?.Cartridge;
		_inspect.Reset(cartridge);
		_overlay.Teardown(cartridge != null ? cartridge.Tablet : null, restoreVanilla);
		CartridgeHostTracker.Unregister(cartridge, this);
		_adapter?.Cleanup();
		_adapter = null;
	}

	/// <summary>Tracks local inspect-key input, visibility, and periodic adapter telemetry refreshes.</summary>
	private void Update() {
		if (!_overlay.IsActive || _adapter == null || _adapter.Cartridge == null) {
			return;
		}

		Cartridge cartridge = _adapter.Cartridge;
		UpdateInspectAndRaycaster(cartridge);

		if (CanRefreshTelemetry(cartridge)) {
			if (!_wasTelemetryVisible) {
				_wasTelemetryVisible = true;
				_dirty = true;
			}
			RefreshAdapterIfDue(cartridge);
		} else {
			_wasTelemetryVisible = false;
		}
	}

	/// <summary>Updates handheld arm-IK inspect pose and per-frame adapter animations.</summary>
	private void LateUpdate() {
		if (!CanRunLateUpdate()) {
			return;
		}

		Cartridge cartridge = _adapter.Cartridge;
		Tablet tablet = cartridge.Tablet;
		if (!IsTabletScreenLive(tablet, cartridge)) {
			_inspect.Reset(cartridge);
			return;
		}

		_inspect.ApplyHeldItemIk(
			tablet,
			tablet.Screen.transform,
			HandheldInspectState.IsLocalInspectInputActive(cartridge.RectTransform),
			InspectTransitionSpeed
		);
	}

	/// <summary>Clears inspect state and raycasting when the cartridge is disabled.</summary>
	private void OnDisable() {
		Cartridge cartridge = _adapter?.Cartridge;
		_inspect.Reset(cartridge);
		_overlay.DisableRaycaster(cartridge != null ? cartridge.Tablet : null);
	}

	/// <summary>Tears down the overlay and unregisters this host on destruction.</summary>
	private void OnDestroy() => Teardown(restoreVanilla: false);

	private void UpdateInspectAndRaycaster(Cartridge cartridge) {
		bool localInspect = HandheldInspectState.IsLocalActiveHeldTablet(cartridge)
			&& HandheldInspectState.IsLocalInspectInputActive(cartridge.RectTransform);
		_inspect.SyncLocalInspect(cartridge, localInspect);
		_inspect.SetCrosshairHidden(localInspect);
		_overlay.UpdateRaycaster(cartridge.Tablet, localInspect);
	}

	private bool CanRefreshTelemetry(Cartridge cartridge) {
		if (WorldManager.IsGamePaused || !_overlay.IsVisibleInHierarchy) {
			return false;
		}
		Tablet tablet = cartridge.Tablet;
		return tablet != null
			&& tablet.OnOff
			&& tablet.Powered
			&& !tablet.IsOccluded
			&& tablet.Cartridge == cartridge;
	}

	private void RefreshAdapterIfDue(Cartridge cartridge) {
		float now = Time.unscaledTime;
		if (!_dirty && now < _nextRefreshTime) {
			return;
		}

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

	private bool CanRunLateUpdate() =>
		_overlay.IsActive
		&& _adapter != null
		&& _adapter.Cartridge != null
		&& !GameManager.IsBatchMode
		&& !WorldManager.IsGamePaused;

	private static bool IsTabletScreenLive(Tablet tablet, Cartridge cartridge) =>
		tablet != null && tablet.OnOff && tablet.Powered && tablet.Screen != null && tablet.Cartridge == cartridge;
}
