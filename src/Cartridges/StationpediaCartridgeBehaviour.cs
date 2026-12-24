// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;
using DelightfulDiegetics.StationpediaUi;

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
	private readonly HandheldInspectState _inspect = new(Networking.DiegeticsNetwork.SendCartridgeInspect);

	/// <summary>
	/// Looks up the active behaviour component for <paramref name="cartridge"/>. Safe to call off-thread.
	/// </summary>
	public static bool TryGet(Cartridge cartridge, out StationpediaCartridgeBehaviour behaviour) {
		if (ReferenceEquals(cartridge, null)) {
			behaviour = null;
			return false;
		}
		return _byCartridge.TryGetValue(cartridge, out behaviour);
	}

	/// <summary>
	/// Clears the cartridge lookup table on world teardown.
	/// </summary>
	public static void ClearSessionState() {
		foreach (StationpediaCartridgeBehaviour behaviour in _byCartridge.Values.Where(b => b != null)) {
			behaviour._ui?.BlurSearch();
			behaviour._inspect.Reset(behaviour._cartridge);
		}
		_byCartridge.Clear();
	}

	/// <summary>
	/// Updates the inspect state received from a remote peer for third-person arm IK.
	/// </summary>
	public void SetRemoteInspecting(bool inspecting) {
		_inspect.SetRemoteInspecting(inspecting);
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
	/// Releases active search focus, inspect state, and tablet raycaster if the cartridge is deactivated.
	/// </summary>
	private void OnDisable() {
		_ui?.BlurSearch();
		_inspect.Reset(_cartridge);
		Tablet tablet = _cartridge != null ? _cartridge.Tablet : null;
		_raycasterActive = TabletScreenHost.SetRaycasterEnabled(tablet, false, ref _tabletCanvas, ref _tabletRaycaster);
	}

	/// <summary>
	/// Clears local inspect state, disables the tablet raycaster, and unregisters this cartridge.
	/// </summary>
	private void OnDestroy() {
		_ui?.BlurSearch();
		_inspect.Reset(_cartridge);
		Tablet tablet = _cartridge != null ? _cartridge.Tablet : null;
		_raycasterActive = TabletScreenHost.SetRaycasterEnabled(tablet, false, ref _tabletCanvas, ref _tabletRaycaster);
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
			&& (HandheldInspectState.IsLocalInspectInputActive() || searchLatched);

		_inspect.SyncLocalInspect(_cartridge, localInspect);

		if (_ui == null) {
			return;
		}

		_inspect.SetCrosshairHidden(localInspect);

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

		Tablet tablet = _cartridge.Tablet;
		if (!IsTabletActiveForCartridge(tablet)) {
			_inspect.Reset(_cartridge);
			return;
		}

		bool wantLocal = HandheldInspectState.IsLocalInspectInputActive() || _ui.IsSearchFocused;
		_inspect.ApplyHeldItemIk(tablet, tablet.Screen.transform, wantLocal, InspectTransitionSpeed);
	}

	private bool IsTabletActiveForCartridge(Tablet tablet) =>
		tablet != null && tablet.OnOff && tablet.Powered && tablet.Screen != null && tablet.Cartridge == _cartridge;

	/// <summary>
	/// Resets transient inspect state and refreshes canvas sharpness when inserted into a Tablet.
	/// </summary>
	public void OnInsertedInTablet() {
		_inspect.Reset(_cartridge);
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
		_inspect.Reset(_cartridge);
		Tablet tablet = _cartridge != null ? _cartridge.Tablet : null;
		_raycasterActive = TabletScreenHost.SetRaycasterEnabled(tablet, false, ref _tabletCanvas, ref _tabletRaycaster);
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
	/// Returns <c>true</c> when this cartridge is active in a powered Tablet held in the local player's active hand.
	/// </summary>
	private bool IsLocalActiveHeldTablet() {
		return HandheldInspectState.IsLocalActiveHeldTablet(_cartridge);
	}
}
