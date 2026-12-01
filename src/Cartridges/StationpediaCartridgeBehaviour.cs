// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using DelightfulDiegetics.Networking;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Attached to <c>CartridgeStationpedia</c> instances. Hosts the UIKit
/// <see cref="TabletStationpediaUi"/> inside <see cref="Cartridge.RectTransform"/>,
/// manages Alt-click 3D <see cref="GraphicRaycaster"/> activation, synchronises inspect state
/// to multiplayer peers, and drives <see cref="HandheldInspectIk"/> in first- and third-person.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class StationpediaCartridgeBehaviour : MonoBehaviour {
	private static readonly ConcurrentDictionary<Cartridge, StationpediaCartridgeBehaviour> _byCartridge = new();

	private const float InspectTransitionSpeed = 6.5f;

	private Cartridge _cartridge;
	private TabletStationpediaUi _ui;
	private Canvas _tabletCanvas;
	private GraphicRaycaster _tabletRaycaster;
	private bool _raycasterActive;
	private bool _hidCrosshair;

	private float _inspectBlend;
	private bool _remoteInspecting;
	private bool _lastSentInspectState;

	/// <summary>
	/// Looks up the active behaviour component for <paramref name="cartridge"/>.
	/// </summary>
	public static bool TryGet(Cartridge cartridge, out StationpediaCartridgeBehaviour behaviour) {
		if (cartridge == null) {
			behaviour = null;
			return false;
		}
		return _byCartridge.TryGetValue(cartridge, out behaviour);
	}

	/// <summary>
	/// Clears the cartridge lookup table on world teardown.
	/// </summary>
	public static void ClearSessionState() {
		_byCartridge.Clear();
	}

	/// <summary>
	/// Updates the inspect state received from a remote peer for third-person arm IK.
	/// </summary>
	public void SetRemoteInspecting(bool inspecting) {
		_remoteInspecting = inspecting;
	}

	/// <summary>
	/// Registers the cartridge instance and builds the embedded Stationpedia UI on non-headless builds.
	/// </summary>
	private void Awake() {
		_cartridge = GetComponent<Cartridge>();
		if (_cartridge != null) {
			_byCartridge[_cartridge] = this;
		}

		if (GameManager.IsBatchMode || _cartridge == null || _cartridge.RectTransform == null) {
			return;
		}

		// Soft-hide cloned ConfigCartridge UI children so vanilla serialised references stay intact.
		TabletScreenHost.SoftHideChildren(_cartridge.RectTransform);

		_ui = new TabletStationpediaUi(_cartridge.RectTransform, IsLocalActiveHeldTablet);
	}

	/// <summary>
	/// Clears local inspect state, disables the tablet raycaster, and unregisters this cartridge.
	/// </summary>
	private void OnDestroy() {
		_ui?.BlurSearch();
		SyncLocalInspectState(false);
		TabletScreenHost.SetCrosshairHidden(false, ref _hidCrosshair);
		_raycasterActive = TabletScreenHost.SetRaycasterEnabled(_cartridge?.Tablet, false, ref _tabletCanvas, ref _tabletRaycaster);
		if (!ReferenceEquals(_cartridge, null)) {
			_byCartridge.TryRemove(_cartridge, out _);
		}
	}

	/// <summary>
	/// Polls local Alt-inspect input, syncs state to multiplayer peers, and toggles the 3D raycaster.
	/// </summary>
	private void Update() {
		if (GameManager.IsBatchMode || _cartridge == null) {
			return;
		}

		bool searchLatched = _ui != null && _ui.IsSearchFocused;
		bool localInspect = IsLocalActiveHeldTablet()
			&& (IsLocalInspectInputActive() || searchLatched);

		SyncLocalInspectState(localInspect);

		if (_ui == null) {
			return;
		}

		TabletScreenHost.SetCrosshairHidden(localInspect, ref _hidCrosshair);

		if (localInspect || _raycasterActive) {
			_raycasterActive = TabletScreenHost.SetRaycasterEnabled(_cartridge.Tablet, localInspect, ref _tabletCanvas, ref _tabletRaycaster);
		}
	}

	/// <summary>
	/// Applies handheld arm inspect IK after animation and camera updates have completed.
	/// </summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode || WorldManager.IsGamePaused || _cartridge == null || _ui == null) {
			return;
		}

		UpdateHeldArmInspectIk();
	}

	/// <summary>
	/// Resets transient inspect state and refreshes canvas sharpness when inserted into a Tablet.
	/// </summary>
	public void OnInsertedInTablet() {
		_inspectBlend = 0f;
		_remoteInspecting = false;
		if (GameManager.IsBatchMode) return;
		_tabletCanvas = null;
		_tabletRaycaster = null;
		_raycasterActive = false;
		TabletScreenHost.ConfigureCanvasSharpness(_cartridge?.Tablet);
		_ui?.RefreshViewport();
	}

	/// <summary>
	/// Clears inspect state and disables the tablet raycaster when removed from a Tablet.
	/// </summary>
	public void OnRemovedFromTablet() {
		_ui?.BlurSearch();
		SyncLocalInspectState(false);
		_inspectBlend = 0f;
		_remoteInspecting = false;
		TabletScreenHost.SetCrosshairHidden(false, ref _hidCrosshair);
		_raycasterActive = TabletScreenHost.SetRaycasterEnabled(_cartridge?.Tablet, false, ref _tabletCanvas, ref _tabletRaycaster);
		_tabletCanvas = null;
		_tabletRaycaster = null;
	}

	/// <summary>
	/// Forwards mouse-wheel scroll input to the embedded Stationpedia UI.
	/// </summary>
	public void HandleScroll(Vector2 scrollDelta) {
		if (GameManager.IsBatchMode || _ui == null) return;
		_ui.ScrollBy(scrollDelta);
	}

	/// <summary>
	/// Opens the Stationpedia page corresponding to a scanned in-world <see cref="Thing"/>.
	/// </summary>
	public void HandleScannedThing(Thing thing) {
		if (GameManager.IsBatchMode || _ui == null || thing == null) return;
		_ui.OpenThing(thing);
	}

	/// <summary>
	/// Sends an edge-triggered inspect update to multiplayer peers when the local inspect flag changes.
	/// </summary>
	private void SyncLocalInspectState(bool wantInspect) {
		if (wantInspect == _lastSentInspectState) {
			return;
		}
		_lastSentInspectState = wantInspect;
		if (GameManager.GameState == GameState.Running && _cartridge != null && !_cartridge.BeingDestroyed && _cartridge.ReferenceId > 0) {
			DiegeticsNetwork.SendCartridgeInspect(_cartridge.ReferenceId, wantInspect);
		}
	}

	/// <summary>
	/// Returns <c>true</c> while Alt is held and no modal text input is capturing keyboard focus.
	/// </summary>
	private static bool IsLocalInspectInputActive() {
		return MouseModeController.AltKeyDown
			&& !InputWindowBase.IsInputWindow
			&& KeyManager.InputState != KeyInputState.Typing;
	}

	/// <summary>
	/// Returns <c>true</c> when this cartridge's powered Tablet is in the local player's active hand.
	/// </summary>
	private bool IsLocalActiveHeldTablet() {
		Tablet tablet = _cartridge.Tablet;
		if (tablet == null || !tablet.OnOff || !tablet.Powered || tablet.IsOccluded) {
			return false;
		}

		Human human = tablet.RootParentHuman;
		if (human == null || human.State != EntityState.Alive || human != InventoryManager.ParentHuman || !human.HasAuthority) {
			return false;
		}

		return InventoryManager.ActiveHandSlot?.Get() == tablet;
	}

	/// <summary>
	/// Smoothly blends and applies <see cref="HandheldInspectIk"/> for local and remote holders.
	/// </summary>
	private void UpdateHeldArmInspectIk() {
		Tablet tablet = _cartridge.Tablet;
		if (tablet == null || !tablet.OnOff || !tablet.Powered || tablet.Screen == null) {
			_inspectBlend = 0f;
			_remoteInspecting = false;
			return;
		}

		Human human = tablet.RootParentHuman;
		if (human == null || human.State != EntityState.Alive || human.IsOccluded || human.Animator == null) {
			_inspectBlend = 0f;
			return;
		}

		bool inLeft = human.LeftHandSlot?.Get() == tablet;
		bool inRight = !inLeft && human.RightHandSlot?.Get() == tablet;
		if (!inLeft && !inRight) {
			_inspectBlend = 0f;
			_remoteInspecting = false;
			return;
		}

		bool isLocalHuman = human == InventoryManager.ParentHuman && human.HasAuthority;
		bool searchLatched = _ui != null && _ui.IsSearchFocused;
		bool wantInspect = isLocalHuman
			? (InventoryManager.ActiveHandSlot?.Get() == tablet && (IsLocalInspectInputActive() || searchLatched))
			: _remoteInspecting;

		float targetBlend = wantInspect ? 1f : 0f;
		if (_inspectBlend <= 0.0001f && targetBlend <= 0f) {
			return;
		}

		_inspectBlend = Mathf.MoveTowards(_inspectBlend, targetBlend, Time.unscaledDeltaTime * InspectTransitionSpeed);
		if (_inspectBlend <= 0.0001f) {
			_inspectBlend = 0f;
			return;
		}

		float smooth = _inspectBlend * _inspectBlend * (3f - 2f * _inspectBlend);
		bool useFirstPersonCam = isLocalHuman && !CameraController.IsThirdPerson;

		HandheldInspectIk.Apply(human, tablet.Screen.transform, inLeft, useFirstPersonCam, smooth);
	}
}
