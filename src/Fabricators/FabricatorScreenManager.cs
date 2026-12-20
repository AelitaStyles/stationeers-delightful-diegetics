// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ModKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Manages diegetic WorldSpace monitor screens across all nearby survival
/// <see cref="SimpleFabricatorBase"/> printers and coordinates the active recipe-browsing session
/// (live reagent refresh, continuous print auto-trigger, and range auto-close).
/// </summary>
internal sealed class FabricatorScreenManager : MonoBehaviour {
	private const float ActiveScreenShowRangeSqr = 14f * 14f;
	private const float ActiveScreenHideRangeSqr = 16f * 16f;
	private const float LodMountShowRangeSqr = 64f * 64f;
	private const float LodMountHideRangeSqr = 68f * 68f;
	private const float BrowseMaxRangeSqr = 4.5f * 4.5f;
	private const float BrowseRefreshInterval = 0.25f;

	private static FabricatorScreenManager _instance;

	private readonly Dictionary<long, FabricatorPrinterSlot> _slots = new();
	private readonly List<long> _pruneKeys = new();

	private FabricatorPrinterSlot _browsingSlot;
	private float _nextBrowseRefreshTime;
	private bool _wasEnabled = true;

	/// <summary>
	/// <c>true</c> while the diegetic fabricator monitor feature is enabled in configuration.
	/// </summary>
	public static bool IsFeatureEnabled => !GameManager.IsBatchMode
		&& (DiegeticsConfig.DiegeticFabricatorBrowser == null || DiegeticsConfig.DiegeticFabricatorBrowser.Value);

	/// <summary>
	/// Ensures the persistent fabricator screen manager exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) {
			return;
		}

		GameObject host = new("DelightfulDiegetics_FabricatorScreenManager");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<FabricatorScreenManager>();
	}

	/// <summary>
	/// Clears all tracked printer screens and closes any active browse session on world unload.
	/// </summary>
	public static void ClearSessionState() {
		if (_instance != null) {
			_instance.ResetAll();
		}
	}

	/// <summary>
	/// Tears down all screens and destroys the manager GameObject on plugin unload.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) {
			return;
		}
		_instance.ResetAll();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>
	/// Registers a survival <see cref="SimpleFabricatorBase"/> instance for diegetic monitor management.
	/// </summary>
	public static void Register(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || fabricator == null || fabricator.IsCursor) {
			return;
		}
		EnsureInitialized();
		if (_instance != null) {
			_instance.RegisterInternal(fabricator);
		}
	}

	/// <summary>
	/// Unregisters a destroyed <see cref="SimpleFabricatorBase"/> and tears down its screen if mounted.
	/// </summary>
	public static void Unregister(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || _instance == null || fabricator == null) {
			return;
		}
		_instance.UnregisterInternal(fabricator.ReferenceId);
	}

	/// <summary>
	/// Opens the searchable recipe menu on <paramref name="fabricator"/>'s built-in monitor.
	/// Returns <c>true</c> if the diegetic browser took over (suppressing the vanilla 2D modal).
	/// </summary>
	public static bool TryOpenBrowser(SimpleFabricatorBase fabricator) {
		if (!IsFeatureEnabled || fabricator == null || !ThingLifetime.IsAlive(fabricator)) {
			return false;
		}
		EnsureInitialized();
		return _instance != null && _instance.OpenBrowserInternal(fabricator);
	}

	/// <summary>
	/// Returns the tracked <see cref="FabricatorPrinterSlot"/> for <paramref name="fabricator"/>,
	/// registering it first if needed (used by the Link Cartridge tablet mirror).
	/// </summary>
	internal static FabricatorPrinterSlot GetOrCreateSlot(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || !ThingLifetime.IsAlive(fabricator)) {
			return null;
		}
		EnsureInitialized();
		if (_instance == null) {
			return null;
		}
		_instance.RegisterInternal(fabricator);
		return _instance._slots.TryGetValue(fabricator.ReferenceId, out FabricatorPrinterSlot slot) ? slot : null;
	}

	/// <summary>
	/// Notifies the tracked slot that <paramref name="fabricator"/> just exported a crafted item
	/// so finite-quantity print jobs stop cleanly before starting another cycle.
	/// </summary>
	public static void NotifyItemExported(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || _instance == null || fabricator == null) {
			return;
		}
		if (_instance._slots.TryGetValue(fabricator.ReferenceId, out FabricatorPrinterSlot slot)) {
			slot.HandleItemExported();
		}
	}

	/// <summary>
	/// Re-applies disabled touchscreen collider overrides immediately after
	/// <see cref="Structure.UpdateStateVisualizer"/> re-enables build-state colliders.
	/// </summary>
	public static void ReapplyMonitorOverrides(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || _instance == null || !IsFeatureEnabled || !ThingLifetime.IsAlive(fabricator)) {
			return;
		}
		if (!_instance._slots.TryGetValue(fabricator.ReferenceId, out FabricatorPrinterSlot slot)) {
			return;
		}
		slot.ApplyMonitorOverrides();
		FabricatorPrinterSlot.SuppressVanillaIcon(fabricator);
	}

	/// <summary>Clears the singleton reference when the matching manager instance is destroyed.</summary>
	private static void ClearInstanceIfMatches(FabricatorScreenManager manager) {
		if (ReferenceEquals(_instance, manager)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Releases all mounted printer screens when the manager GameObject is destroyed.
	/// </summary>
	private void OnDestroy() {
		ResetAll();
		ClearInstanceIfMatches(this);
	}

	/// <summary>
	/// Polls active browse validity, updates nearby powered printer screens, and animates standby/printing views.
	/// </summary>
	private void Update() {
		if (GameManager.IsBatchMode) {
			return;
		}

		if (GameManager.GameState == GameState.None) {
			if (_slots.Count > 0 || _browsingSlot != null) {
				ResetAll();
			}
			return;
		}
		if (GameManager.GameState != GameState.Running) {
			return;
		}

		if (!IsFeatureEnabled) {
			HandleFeatureDisabled();
			return;
		}
		_wasEnabled = true;

		Camera cam = Camera.main;
		if (cam == null) {
			return;
		}

		Vector3 camPos = cam.transform.position;
		float now = Time.unscaledTime;

		UpdateBrowseSession(camPos, now);
		UpdateNearbyScreens(camPos, now);
	}

	/// <summary>Hides screens and restores vanilla icons once when the feature is toggled off.</summary>
	private void HandleFeatureDisabled() {
		if (!_wasEnabled) {
			return;
		}
		_wasEnabled = false;
		CloseBrowse(restorePassiveView: false);
		HideAllScreensAndRestoreIcons();
	}

	/// <summary>
	/// Adds or replaces the tracking slot for <paramref name="fabricator"/> keyed by its <c>ReferenceId</c>.
	/// </summary>
	private void RegisterInternal(SimpleFabricatorBase fabricator) {
		long id = fabricator.ReferenceId;
		if (id == 0) {
			return;
		}

		if (_slots.TryGetValue(id, out FabricatorPrinterSlot existing)) {
			if (ReferenceEquals(existing.Fabricator, fabricator)) {
				if (IsFeatureEnabled) {
					existing.ApplyMonitorOverrides();
					FabricatorPrinterSlot.SuppressVanillaIcon(fabricator);
				}
				return;
			}
			if (ReferenceEquals(_browsingSlot, existing)) {
				CloseBrowse(restorePassiveView: false);
			}
			existing.DestroyView();
		}

		FabricatorPrinterSlot created = new(fabricator);
		_slots[id] = created;
		if (IsFeatureEnabled) {
			created.ApplyMonitorOverrides();
			FabricatorPrinterSlot.SuppressVanillaIcon(fabricator);
		}
	}

	/// <summary>
	/// Closes any active browse session on <paramref name="referenceId"/>, destroys its view, and removes the slot.
	/// </summary>
	private void UnregisterInternal(long referenceId) {
		if (!_slots.TryGetValue(referenceId, out FabricatorPrinterSlot slot)) {
			return;
		}

		if (ReferenceEquals(_browsingSlot, slot)) {
			CloseBrowse(restorePassiveView: false);
		}
		slot.DestroyView();
		_slots.Remove(referenceId);
	}

	/// <summary>
	/// Mounts the monitor view on <paramref name="fabricator"/> and switches its terminal into Materials mode.
	/// </summary>
	private void OpenMaterialsInternal(SimpleFabricatorBase fabricator) {
		if (!PrepareInteractiveSession(fabricator, out FabricatorPrinterSlot slot)) {
			return;
		}
		slot.View.OpenMaterials(fabricator);
	}

	/// <summary>
	/// Mounts the monitor view on <paramref name="fabricator"/> and switches its terminal into Browse mode.
	/// </summary>
	private bool OpenBrowserInternal(SimpleFabricatorBase fabricator) {
		if (!PrepareInteractiveSession(fabricator, out FabricatorPrinterSlot slot)) {
			return false;
		}
		slot.View.OpenBrowse(fabricator);
		return true;
	}

	private bool PrepareInteractiveSession(SimpleFabricatorBase fabricator, out FabricatorPrinterSlot slot) {
		slot = null;
		if (!fabricator.OnOff || !fabricator.Powered || !fabricator.IsStructureCompleted) {
			return false;
		}

		RegisterInternal(fabricator);
		if (!_slots.TryGetValue(fabricator.ReferenceId, out slot)) {
			return false;
		}

		if (_browsingSlot != null && !ReferenceEquals(_browsingSlot, slot)) {
			CloseBrowse();
		}

		EnsureViewMounted(slot);
		if (slot.View == null || !slot.View.IsValid) {
			return false;
		}

		FabricatorPrinterSlot.SuppressVanillaIcon(fabricator);

		_browsingSlot = slot;
		_nextBrowseRefreshTime = Time.unscaledTime + BrowseRefreshInterval;
		return true;
	}

	/// <summary>
	/// Exits the active browse/detail session and optionally restores the printer's passive Idle/Printing/Off screen.
	/// </summary>
	private void CloseBrowse(bool restorePassiveView = true) {
		if (_browsingSlot == null) {
			return;
		}

		FabricatorPrinterSlot slot = _browsingSlot;
		_browsingSlot = null;

		if (!restorePassiveView || slot.View == null || !slot.View.IsValid) {
			return;
		}

		if (IsPoweredAndCompleted(slot.Fabricator)) {
			slot.ApplyPassiveView(Time.unscaledTime, forceIdleRefresh: true);
		} else {
			slot.View.SetMode(FabricatorScreenMode.Off);
		}
	}

	/// <summary>
	/// Validates that the currently browsed printer remains alive, powered, completed, and within range,
	/// refreshing live recipe craftability on a steady cadence.
	/// </summary>
	private void UpdateBrowseSession(Vector3 camPos, float now) {
		if (_browsingSlot == null) {
			return;
		}

		SimpleFabricatorBase fab = _browsingSlot.Fabricator;
		if (!IsPoweredAndCompleted(fab) || _browsingSlot.View == null || !_browsingSlot.View.IsValid) {
			CloseBrowse();
			return;
		}

		if ((fab.transform.position - camPos).sqrMagnitude > BrowseMaxRangeSqr) {
			CloseBrowse();
			return;
		}

		if (now >= _nextBrowseRefreshTime) {
			_nextBrowseRefreshTime = now + BrowseRefreshInterval;
			_browsingSlot.View.RefreshBrowseData(fab, resetScroll: false);
		}
	}

	/// <summary>
	/// Updates visibility, build-state pose, and passive standby/printing telemetry
	/// for all tracked printers within active screen range.
	/// </summary>
	private void UpdateNearbyScreens(Vector3 camPos, float now) {
		_pruneKeys.Clear();

		foreach (KeyValuePair<long, FabricatorPrinterSlot> kvp in _slots) {
			if (!ThingLifetime.IsAlive(kvp.Value.Fabricator)) {
				_pruneKeys.Add(kvp.Key);
				continue;
			}
			UpdateSingleSlot(kvp.Value, camPos, now);
		}

		for (int i = 0; i < _pruneKeys.Count; i++) {
			UnregisterInternal(_pruneKeys[i]);
		}
	}

	/// <summary>Updates power transitions, LOD range visibility, and passive telemetry for one printer slot.</summary>
	private void UpdateSingleSlot(FabricatorPrinterSlot slot, Vector3 camPos, float now) {
		SimpleFabricatorBase fab = slot.Fabricator;
		bool isCurrentlyVisible = slot.IsViewVisible;
		bool isBrowsing = ReferenceEquals(slot, _browsingSlot);
		bool isPoweredOn = fab.IsStructureCompleted && fab.OnOff && fab.Powered;
		bool triggerBoot = slot.UpdatePowerTransition(isPoweredOn);

		if (!ShouldDisplaySlot(fab, camPos, isPoweredOn, isBrowsing, isCurrentlyVisible)) {
			slot.UpdateWaitingForMaterials(now, fab.Activate != 0);
			if (isCurrentlyVisible) {
				slot.View.CancelBootAnimation();
				slot.View.SetMode(FabricatorScreenMode.Off);
			}
			return;
		}

		EnsureViewMounted(slot);
		if (slot.View == null || !slot.View.IsValid) {
			return;
		}

		if (triggerBoot) {
			slot.View.PlayBootAnimation(fab.DisplayName);
		}

		slot.EnforceMonitorOverrides();
		FabricatorPrinterSlot.SuppressVanillaIcon(fab);

		if (!isBrowsing) {
			slot.ApplyPassiveView(now, forceIdleRefresh: false);
		}
	}

	/// <summary>Returns <c>true</c> when <paramref name="fab"/> should render its WorldSpace monitor.</summary>
	private static bool ShouldDisplaySlot(
		SimpleFabricatorBase fab,
		Vector3 camPos,
		bool isPoweredOn,
		bool isBrowsing,
		bool isCurrentlyVisible
	) {
		if (!isPoweredOn) {
			return false;
		}
		if (isBrowsing) {
			return true;
		}
		if (fab.IsOccluded) {
			return false;
		}

		float distSqr = (fab.transform.position - camPos).sqrMagnitude;
		return distSqr <= GetMaxDisplayRangeSqr(isCurrentlyVisible);
	}

	/// <summary>Returns the squared show/hide range threshold based on ScreenLOD availability and current visibility.</summary>
	private static float GetMaxDisplayRangeSqr(bool isCurrentlyVisible) {
		if (ScreenLodBridge.IsActive) {
			return isCurrentlyVisible ? LodMountHideRangeSqr : LodMountShowRangeSqr;
		}
		return isCurrentlyVisible ? ActiveScreenHideRangeSqr : ActiveScreenShowRangeSqr;
	}

	/// <summary>
	/// Lazily constructs the WorldSpace view for <paramref name="slot"/> and re-resolves its flush
	/// monitor pose whenever the printer's build state changes (e.g. Tier 1 to Tier 2 upgrade).
	/// </summary>
	private void EnsureViewMounted(FabricatorPrinterSlot slot) {
		if (slot.View == null || !slot.View.IsValid) {
			CreateSlotView(slot);
		}
		UpdateSlotPoseIfNeeded(slot);
	}

	/// <summary>Constructs and registers the WorldSpace terminal view for <paramref name="slot"/>.</summary>
	private void CreateSlotView(FabricatorPrinterSlot slot) {
		SimpleFabricatorBase fab = slot.Fabricator;
		slot.View = new FabricatorScreenView(
			fab.transform,
			$"DelightfulDiegetics_FabScreen_{fab.ReferenceId}",
			onOpenBrowse: () => OpenBrowserInternal(fab),
			onOpenMaterials: () => OpenMaterialsInternal(fab),
			onPrevRecipe: () => slot.CycleRecipe(-1),
			onNextRecipe: () => slot.CycleRecipe(1),
			onPrint: slot.HandlePrint,
			onStopPrint: slot.HandleStopPrint,
			onPrintRecipe: (prefab, count) => HandlePrintRecipe(slot, prefab, count),
			onCloseRequested: () => CloseBrowse(),
			searchFocusValidator: () => ReferenceEquals(_browsingSlot, slot) && IsPoweredAndCompleted(fab)
		);
		slot.View.OnDetailOpened = selectedPrefab => HandleDetailOpened(slot, selectedPrefab);
		slot.View.RegisterWithScreenLod(
			fab,
			canRender: () => IsFeatureEnabled && IsPoweredAndCompleted(fab),
			isPinnedLive: () => ReferenceEquals(_browsingSlot, slot)
		);
		slot.LastBuildStateIndex = int.MinValue;
	}

	/// <summary>Handles detail-view selection by committing the chosen recipe to the printer.</summary>
	private void HandleDetailOpened(FabricatorPrinterSlot slot, DynamicThing selectedPrefab) {
		if (!ReferenceEquals(_browsingSlot, slot) || !ThingLifetime.IsAlive(slot.Fabricator)) {
			return;
		}
		slot.SelectRecipe(selectedPrefab);
		slot.View.RefreshDetailView(slot.Fabricator);
	}

	/// <summary>Re-resolves and applies the flush monitor pose whenever the printer's build state changes.</summary>
	private void UpdateSlotPoseIfNeeded(FabricatorPrinterSlot slot) {
		SimpleFabricatorBase fab = slot.Fabricator;
		if (slot.LastBuildStateIndex == fab.CurrentBuildStateIndex) {
			return;
		}

		FabricatorMeshOverrides.EnforceHiddenButtons(fab);
		slot.RestoreMonitorOverrides();
		ScreenSurfacePose pose = FabricatorScreenGeometry.Resolve(fab);
		if (!pose.IsValid) {
			return;
		}

		slot.LastBuildStateIndex = fab.CurrentBuildStateIndex;
		slot.View.ApplyPose(pose);
		slot.ApplyMonitorOverrides();
		slot.NextStatusRefreshTime = 0f;
		if (ReferenceEquals(slot, _browsingSlot)) {
			_nextBrowseRefreshTime = 0f;
		}
	}

	/// <summary>
	/// Applies the chosen recipe and starts printing <paramref name="count"/> units (<c>0</c> for continuous,
	/// arming waiting mode if materials are missing).
	/// </summary>
	private void HandlePrintRecipe(FabricatorPrinterSlot slot, DynamicThing prefab, int count) {
		if (ThingLifetime.IsAlive(slot.Fabricator) && prefab != null) {
			slot.ApplyAndStartRecipe(prefab, count);
		}
		CloseBrowse();
	}

	/// <summary>
	/// Hides all mounted diegetic monitors and restores vanilla Tier 2 icons when the feature is toggled off.
	/// </summary>
	private void HideAllScreensAndRestoreIcons() {
		foreach (FabricatorPrinterSlot slot in _slots.Values) {
			slot.DisarmWaiting();
			if (slot.View != null && slot.View.IsValid) {
				slot.View.SetMode(FabricatorScreenMode.Off);
			}
			slot.RestoreMonitorOverrides();
			slot.LastBuildStateIndex = int.MinValue;
			if (ThingLifetime.IsAlive(slot.Fabricator)) {
				slot.Fabricator.ToggleIcon();
			}
		}
	}

	/// <summary>Closes any active browse session and destroys all mounted printer screen views.</summary>
	private void ResetAll() {
		CloseBrowse(restorePassiveView: false);
		foreach (FabricatorPrinterSlot slot in _slots.Values) {
			slot.DestroyView();
		}
		_slots.Clear();
		_pruneKeys.Clear();
	}

	/// <summary>Returns <c>true</c> when <paramref name="fab"/> is alive, completed, switched on, and powered.</summary>
	private static bool IsPoweredAndCompleted(SimpleFabricatorBase fab) =>
		ThingLifetime.IsAlive(fab) && fab.IsStructureCompleted && fab.OnOff && fab.Powered;
}
