// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Reagents;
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
	/// <summary>
	/// Tracks a registered survival printer, its lazily mounted WorldSpace monitor view,
	/// build-state pose version, and periodic refresh deadline.
	/// </summary>
	private sealed class PrinterSlot {
		public readonly SimpleFabricatorBase Fabricator;
		public readonly List<Collider> DisabledColliders = new();
		public readonly List<Renderer> HiddenRenderers = new();
		public FabricatorScreenView View;
		public int LastBuildStateIndex = int.MinValue;
		public int LastIdleIndex = int.MinValue;
		public float NextStatusRefreshTime;
		public bool WaitingForMaterials;
		public int ArmedRecipeHash;
		public float ArmGraceUntil;
		public float NextActivateAttemptTime;
		public bool PowerStateInitialized;
		public bool WasPoweredOn;

		/// <summary>
		/// Initialises a tracking slot for <paramref name="fabricator"/>.
		/// </summary>
		public PrinterSlot(SimpleFabricatorBase fabricator) {
			Fabricator = fabricator;
		}
	}

	private const float ActiveScreenShowRangeSqr = 14f * 14f;
	private const float ActiveScreenHideRangeSqr = 16f * 16f;
	private const float LodMountShowRangeSqr = 64f * 64f;
	private const float LodMountHideRangeSqr = 68f * 68f;
	private const float BrowseMaxRangeSqr = 4.5f * 4.5f;
	private const float StatusRefreshInterval = 0.50f;
	private const float BrowseRefreshInterval = 0.25f;
	private const float ClientRecipeSyncGraceSeconds = 1.5f;
	private const float ActivateRetryCooldownSeconds = 0.5f;

	private static readonly int ActivateOnBeepHash = Animator.StringToHash("ActivateOnBeep");
	private static readonly int ActivateOffBeepHash = Animator.StringToHash("ActivateOffBeep");

	private static FabricatorScreenManager _instance;

	private readonly Dictionary<long, PrinterSlot> _slots = new();
	private readonly List<long> _pruneKeys = new();

	private PrinterSlot _browsingSlot;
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
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_FabricatorScreenManager");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<FabricatorScreenManager>();
	}

	/// <summary>
	/// Clears all tracked printer screens and closes any active browse session on world unload.
	/// </summary>
	public static void ClearSessionState() {
		_instance?.ResetAll();
	}

	/// <summary>
	/// Tears down all screens and destroys the manager GameObject on plugin unload.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) return;
		_instance.ResetAll();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>
	/// Registers a survival <see cref="SimpleFabricatorBase"/> instance for diegetic monitor management.
	/// </summary>
	public static void Register(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || fabricator == null || fabricator.IsCursor) return;
		EnsureInitialized();
		_instance?.RegisterInternal(fabricator);
	}

	/// <summary>
	/// Unregisters a destroyed <see cref="SimpleFabricatorBase"/> and tears down its screen if mounted.
	/// </summary>
	public static void Unregister(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || _instance == null || fabricator == null) return;
		_instance.UnregisterInternal(fabricator.ReferenceId);
	}

	/// <summary>
	/// Opens the searchable recipe menu on <paramref name="fabricator"/>'s built-in monitor.
	/// Returns <c>true</c> if the diegetic browser took over (suppressing the vanilla 2D modal).
	/// </summary>
	public static bool TryOpenBrowser(SimpleFabricatorBase fabricator) {
		if (!IsFeatureEnabled || fabricator == null || !ThingLifetime.IsAlive(fabricator)) return false;
		EnsureInitialized();
		return _instance != null && _instance.OpenBrowserInternal(fabricator);
	}

	/// <summary>
	/// Releases all mounted printer screens when the manager GameObject is destroyed.
	/// </summary>
	private void OnDestroy() {
		ResetAll();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Polls active browse validity, updates nearby powered printer screens, and animates standby/printing views.
	/// </summary>
	private void Update() {
		if (GameManager.IsBatchMode) return;

		if (GameManager.GameState == GameState.None) {
			if (_slots.Count > 0 || _browsingSlot != null) {
				ResetAll();
			}
			return;
		}
		if (GameManager.GameState != GameState.Running) return;

		bool enabled = IsFeatureEnabled;
		if (!enabled) {
			if (_wasEnabled) {
				_wasEnabled = false;
				CloseBrowse(restorePassiveView: false);
				HideAllScreensAndRestoreIcons();
			}
			return;
		}
		_wasEnabled = true;

		Camera cam = Camera.main;
		if (cam == null) return;

		Vector3 camPos = cam.transform.position;
		float now = Time.unscaledTime;

		UpdateBrowseSession(camPos, now);
		UpdateNearbyScreens(camPos, now);
	}

	/// <summary>
	/// Adds or replaces the tracking slot for <paramref name="fabricator"/> keyed by its <c>ReferenceId</c>.
	/// </summary>
	private void RegisterInternal(SimpleFabricatorBase fabricator) {
		long id = fabricator.ReferenceId;
		if (id == 0) return;

		if (_slots.TryGetValue(id, out PrinterSlot existing)) {
			if (ReferenceEquals(existing.Fabricator, fabricator)) {
				if (IsFeatureEnabled) {
					ApplyMonitorOverrides(existing);
					SuppressVanillaIcon(fabricator);
				}
				return;
			}
			if (ReferenceEquals(_browsingSlot, existing)) {
				CloseBrowse(restorePassiveView: false);
			}
			DestroySlotView(existing);
		}
		PrinterSlot created = new(fabricator);
		_slots[id] = created;
		if (IsFeatureEnabled) {
			ApplyMonitorOverrides(created);
			SuppressVanillaIcon(fabricator);
		}
	}

	/// <summary>
	/// Closes any active browse session on <paramref name="referenceId"/>, destroys its view, and removes the slot.
	/// </summary>
	private void UnregisterInternal(long referenceId) {
		if (!_slots.TryGetValue(referenceId, out PrinterSlot slot)) return;

		if (ReferenceEquals(_browsingSlot, slot)) {
			CloseBrowse(restorePassiveView: false);
		}
		DestroySlotView(slot);
		_slots.Remove(referenceId);
	}

	/// <summary>
	/// Mounts the monitor view on <paramref name="fabricator"/> and switches its terminal into Browse mode.
	/// </summary>
	private bool OpenBrowserInternal(SimpleFabricatorBase fabricator) {
		if (!fabricator.OnOff || !fabricator.Powered || !fabricator.IsStructureCompleted) {
			return false;
		}

		RegisterInternal(fabricator);
		if (!_slots.TryGetValue(fabricator.ReferenceId, out PrinterSlot slot)) {
			return false;
		}

		if (_browsingSlot != null && !ReferenceEquals(_browsingSlot, slot)) {
			CloseBrowse();
		}

		EnsureViewMounted(slot);
		if (slot.View == null || !slot.View.IsValid) {
			return false;
		}

		SuppressVanillaIcon(fabricator);

		_browsingSlot = slot;
		_nextBrowseRefreshTime = Time.unscaledTime + BrowseRefreshInterval;

		slot.View.OpenBrowse(fabricator);
		return true;
	}

	/// <summary>
	/// Exits the active browse/detail session and optionally restores the printer's passive Idle/Printing/Off screen.
	/// </summary>
	private void CloseBrowse(bool restorePassiveView = true) {
		if (_browsingSlot == null) {
			return;
		}

		PrinterSlot slot = _browsingSlot;
		_browsingSlot = null;

		if (!restorePassiveView || slot.View == null || !slot.View.IsValid) {
			return;
		}

		if (ThingLifetime.IsAlive(slot.Fabricator) && slot.Fabricator.OnOff && slot.Fabricator.Powered && slot.Fabricator.IsStructureCompleted) {
			ApplyPassiveView(slot, Time.unscaledTime, forceIdleRefresh: true);
		} else {
			slot.View.SetMode(FabricatorScreenMode.Off);
		}
	}

	/// <summary>
	/// Validates that the currently browsed printer remains alive, powered, completed, and within range,
	/// refreshing live recipe craftability on a steady cadence.
	/// </summary>
	private void UpdateBrowseSession(Vector3 camPos, float now) {
		if (_browsingSlot == null) return;

		SimpleFabricatorBase fab = _browsingSlot.Fabricator;
		if (!ThingLifetime.IsAlive(fab)
			|| !fab.OnOff
			|| !fab.Powered
			|| !fab.IsStructureCompleted
			|| _browsingSlot.View == null
			|| !_browsingSlot.View.IsValid) {
			CloseBrowse();
			return;
		}

		float distSqr = (fab.transform.position - camPos).sqrMagnitude;
		if (distSqr > BrowseMaxRangeSqr) {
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

		foreach (KeyValuePair<long, PrinterSlot> kvp in _slots) {
			PrinterSlot slot = kvp.Value;
			SimpleFabricatorBase fab = slot.Fabricator;
			if (!ThingLifetime.IsAlive(fab)) {
				_pruneKeys.Add(kvp.Key);
				continue;
			}

			bool isCurrentlyVisible = IsViewVisible(slot);
			bool isBrowsing = ReferenceEquals(slot, _browsingSlot);
			bool isPoweredOn = fab.IsStructureCompleted && fab.OnOff && fab.Powered;

			bool triggerBoot = false;
			if (!slot.PowerStateInitialized) {
				slot.PowerStateInitialized = true;
				slot.WasPoweredOn = isPoweredOn;
			} else if (!slot.WasPoweredOn && isPoweredOn) {
				slot.WasPoweredOn = true;
				triggerBoot = true;
			} else if (slot.WasPoweredOn && !isPoweredOn) {
				slot.WasPoweredOn = false;
				slot.View?.CancelBootAnimation();
			}

			bool shouldDisplay = isPoweredOn;
			if (shouldDisplay && !isBrowsing) {
				float distSqr = (fab.transform.position - camPos).sqrMagnitude;
				bool useScreenLod = ScreenLodBridge.IsActive;
				float maxRangeSqr = useScreenLod
					? (isCurrentlyVisible ? LodMountHideRangeSqr : LodMountShowRangeSqr)
					: (isCurrentlyVisible ? ActiveScreenHideRangeSqr : ActiveScreenShowRangeSqr);
				if (distSqr > maxRangeSqr || fab.IsOccluded) {
					shouldDisplay = false;
				}
			}

			if (!shouldDisplay) {
				UpdateWaitingForMaterials(slot, now, fab.Activate != 0);
				if (isCurrentlyVisible) {
					slot.View.CancelBootAnimation();
					slot.View.SetMode(FabricatorScreenMode.Off);
				}
				continue;
			}

			EnsureViewMounted(slot);
			if (slot.View == null || !slot.View.IsValid) continue;

			if (triggerBoot) {
				slot.View.PlayBootAnimation(fab.DisplayName);
			}

			EnforceMonitorOverrides(slot);
			SuppressVanillaIcon(fab);

			if (isBrowsing) {
				continue;
			}

			ApplyPassiveView(slot, now, forceIdleRefresh: false);
		}

		for (int i = 0; i < _pruneKeys.Count; i++) {
			UnregisterInternal(_pruneKeys[i]);
		}
	}

	/// <summary>
	/// Lazily constructs the WorldSpace view for <paramref name="slot"/> and re-resolves its flush
	/// monitor pose whenever the printer's build state changes (e.g. Tier 1 to Tier 2 upgrade).
	/// </summary>
	private void EnsureViewMounted(PrinterSlot slot) {
		SimpleFabricatorBase fab = slot.Fabricator;
		if (slot.View == null || !slot.View.IsValid) {
			slot.View = new FabricatorScreenView(
				fab.transform,
				$"DelightfulDiegetics_FabScreen_{fab.ReferenceId}",
				onOpenBrowse: () => OpenBrowserInternal(fab),
				onQuickPrint: () => HandleQuickPrint(slot),
				onStopPrint: () => HandleStopPrint(slot),
				onPrintRecipe: prefab => HandlePrintRecipe(slot, prefab),
				onCloseRequested: () => CloseBrowse(),
				searchFocusValidator: () => ReferenceEquals(_browsingSlot, slot) && ThingLifetime.IsAlive(fab) && fab.OnOff && fab.Powered
			);
			slot.View.OnDetailOpened = selectedPrefab => {
				if (ReferenceEquals(_browsingSlot, slot) && ThingLifetime.IsAlive(fab)) {
					if (selectedPrefab != null
						&& !fab.IsLocked
						&& fab.Activate == 0
						&& !fab.IsBusy()
						&& (fab.CurrentProduct == null || fab.CurrentProduct.PrefabHash != selectedPrefab.PrefabHash)) {
						fab.InputFinished(selectedPrefab);
						SuppressVanillaIcon(fab);
					}
					slot.View.RefreshDetailView(fab);
				}
			};
			slot.View.RegisterWithScreenLod(
				fab,
				canRender: () => IsFeatureEnabled
					&& ThingLifetime.IsAlive(fab)
					&& fab.IsStructureCompleted
					&& fab.OnOff
					&& fab.Powered,
				isPinnedLive: () => ReferenceEquals(_browsingSlot, slot)
			);
			slot.LastBuildStateIndex = int.MinValue;
		}

		if (slot.LastBuildStateIndex != fab.CurrentBuildStateIndex) {
			FabricatorMeshOverrides.EnforceHiddenButtons(fab);
			RestoreMonitorOverrides(slot);
			ScreenSurfacePose pose = FabricatorScreenGeometry.Resolve(fab);
			if (pose.IsValid) {
				slot.LastBuildStateIndex = fab.CurrentBuildStateIndex;
				slot.View.ApplyPose(pose);
				ApplyMonitorOverrides(slot);
				slot.NextStatusRefreshTime = 0f;
				if (ReferenceEquals(slot, _browsingSlot)) {
					_nextBrowseRefreshTime = 0f;
				}
			}
		}
	}

	/// <summary>
	/// Updates continuous waiting-for-materials state for <paramref name="slot"/>, disarming if the printer
	/// loses power/faults/changes recipe and triggering activation once reagents are stocked.
	/// Returns <c>true</c> if the printer is actively printing or was just triggered.
	/// </summary>
	private static bool UpdateWaitingForMaterials(PrinterSlot slot, float now, bool printing) {
		if (!slot.WaitingForMaterials) return printing;

		if (slot.ArmedRecipeHash == 0) {
			DisarmWaiting(slot);
			return printing;
		}

		SimpleFabricatorBase fab = slot.Fabricator;
		DynamicThing currentProduct = fab.CurrentProduct;
		int currentHash = currentProduct != null ? currentProduct.PrefabHash : 0;

		if (currentHash == slot.ArmedRecipeHash) {
			slot.ArmGraceUntil = 0f;
		}

		bool recipeMismatch = currentHash != slot.ArmedRecipeHash && now >= slot.ArmGraceUntil;
		if (!fab.IsStructureCompleted || !fab.OnOff || !fab.Powered || fab.IsLocked || fab.Error != 0 || recipeMismatch) {
			DisarmWaiting(slot);
			return printing;
		}

		if (!printing
			&& currentProduct != null
			&& currentHash == slot.ArmedRecipeHash
			&& now >= slot.NextActivateAttemptTime
			&& !fab.IsBusy()
			&& fab.InteractActivate != null
			&& HasRequiredReagents(fab, currentProduct)) {
			slot.NextActivateAttemptTime = now + ActivateRetryCooldownSeconds;
			TriggerActivate(fab, 1);
			return true;
		}

		return printing;
	}

	/// <summary>
	/// Synchronises <paramref name="slot"/>'s passive Printing or Idle screen from live printer state.
	/// </summary>
	private static void ApplyPassiveView(PrinterSlot slot, float now, bool forceIdleRefresh) {
		SimpleFabricatorBase fab = slot.Fabricator;
		bool printing = UpdateWaitingForMaterials(slot, now, fab.Activate != 0);

		if (printing || slot.WaitingForMaterials) {
			if (slot.View.Mode != FabricatorScreenMode.Printing) {
				slot.View.SetMode(FabricatorScreenMode.Printing);
			}
			slot.View.RefreshPrinting(fab, waitingForMaterials: !printing && slot.WaitingForMaterials);
		} else {
			if (slot.View.Mode != FabricatorScreenMode.Idle) {
				slot.View.SetMode(FabricatorScreenMode.Idle);
				slot.NextStatusRefreshTime = 0f;
				slot.LastIdleIndex = int.MinValue;
			}
			int currentIndex = fab.CurrentIndex;
			if (forceIdleRefresh || now >= slot.NextStatusRefreshTime || slot.LastIdleIndex != currentIndex) {
				slot.LastIdleIndex = currentIndex;
				slot.NextStatusRefreshTime = now + StatusRefreshInterval;
				slot.View.RefreshIdle(fab);
			}
		}
	}

	/// <summary>
	/// Starts printing the printer's currently selected recipe directly from the Idle touchscreen,
	/// or arms continuous waiting mode if materials are currently missing.
	/// </summary>
	private void HandleQuickPrint(PrinterSlot slot) {
		SimpleFabricatorBase fab = slot.Fabricator;
		if (!ThingLifetime.IsAlive(fab)) return;
		DynamicThing current = fab.CurrentProduct;
		if (current == null) return;

		ArmOrStartPrint(slot, current, allowGraceWindow: false);
	}

	/// <summary>
	/// Stops an active print job and disarms continuous waiting mode on <paramref name="slot"/>.
	/// </summary>
	private void HandleStopPrint(PrinterSlot slot) {
		bool wasWaiting = slot.WaitingForMaterials;
		DisarmWaiting(slot);

		SimpleFabricatorBase fab = slot.Fabricator;
		if (!ThingLifetime.IsAlive(fab)) {
			return;
		}

		bool wasActive = fab.Activate != 0;
		if (wasActive && fab.InteractActivate != null) {
			TriggerActivate(fab, 0);
		}
		if (wasActive || wasWaiting) {
			fab.PlaySound(ActivateOffBeepHash);
		}
	}

	/// <summary>
	/// Applies the chosen recipe via <see cref="SimpleFabricatorBase.InputFinished"/> and starts
	/// fabrication (or arms continuous waiting mode if materials are not yet stocked).
	/// </summary>
	private void HandlePrintRecipe(PrinterSlot slot, DynamicThing prefab) {
		SimpleFabricatorBase fab = slot.Fabricator;
		if (!ThingLifetime.IsAlive(fab) || prefab == null) {
			CloseBrowse();
			return;
		}

		DisarmWaiting(slot);
		if (fab.CurrentProduct == null || fab.CurrentProduct.PrefabHash != prefab.PrefabHash) {
			fab.InputFinished(prefab);
		}
		SuppressVanillaIcon(fab);

		ArmOrStartPrint(slot, prefab, allowGraceWindow: NetworkManager.IsClient && !GameManager.RunSimulation);
		CloseBrowse();
	}

	/// <summary>
	/// Arms continuous print mode for <paramref name="prefab"/> and immediately triggers activation
	/// when required reagents are already stocked.
	/// </summary>
	private static void ArmOrStartPrint(PrinterSlot slot, DynamicThing prefab, bool allowGraceWindow) {
		SimpleFabricatorBase fab = slot.Fabricator;
		if (prefab == null
			|| prefab.PrefabHash == 0
			|| !fab.IsStructureCompleted
			|| !fab.OnOff
			|| !fab.Powered
			|| fab.IsLocked
			|| fab.Error != 0
			|| fab.Activate != 0
			|| fab.IsBusy()
			|| fab.InteractActivate == null) {
			return;
		}

		float now = Time.unscaledTime;
		slot.WaitingForMaterials = true;
		slot.ArmedRecipeHash = prefab.PrefabHash;
		slot.ArmGraceUntil = allowGraceWindow ? now + ClientRecipeSyncGraceSeconds : 0f;
		fab.PlaySound(ActivateOnBeepHash);
		if (HasRequiredReagents(fab, prefab)) {
			slot.NextActivateAttemptTime = now + ActivateRetryCooldownSeconds;
			TriggerActivate(fab, 1);
		}
	}

	/// <summary>
	/// Clears continuous waiting-for-materials state on <paramref name="slot"/>.
	/// </summary>
	private static void DisarmWaiting(PrinterSlot slot) {
		slot.WaitingForMaterials = false;
		slot.ArmedRecipeHash = 0;
		slot.ArmGraceUntil = 0f;
		slot.NextActivateAttemptTime = 0f;
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="slot"/> has a valid mounted view currently showing a non-Off page.
	/// </summary>
	private static bool IsViewVisible(PrinterSlot slot) {
		return slot.View != null && slot.View.IsValid && slot.View.Mode != FabricatorScreenMode.Off;
	}

	/// <summary>
	/// Dispatches a server or client <c>Activate</c> interactable state write on <paramref name="fab"/>.
	/// </summary>
	private static void TriggerActivate(SimpleFabricatorBase fab, int state) {
		if (GameManager.RunSimulation) {
			OnServer.Interact(fab.InteractActivate, state);
		} else if (NetworkManager.IsClient) {
			NetworkClient.Interact(fab.InteractActivate, state);
		}
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="fab"/> currently holds enough reagents to print <paramref name="prefab"/>.
	/// </summary>
	private static bool HasRequiredReagents(SimpleFabricatorBase fab, DynamicThing prefab) {
		Recipe recipe = fab.GetRecipeSafe(prefab);
		return !recipe.IsNaN() && fab.ReagentMixture != null && fab.ReagentMixture.Contains(recipe);
	}

	/// <summary>
	/// Hides all mounted diegetic monitors and restores vanilla Tier 2 icons when the feature is toggled off.
	/// </summary>
	private void HideAllScreensAndRestoreIcons() {
		foreach (PrinterSlot slot in _slots.Values) {
			DisarmWaiting(slot);
			if (slot.View != null && slot.View.IsValid) {
				slot.View.SetMode(FabricatorScreenMode.Off);
			}
			RestoreMonitorOverrides(slot);
			slot.LastBuildStateIndex = int.MinValue;
			if (ThingLifetime.IsAlive(slot.Fabricator)) {
				slot.Fabricator.ToggleIcon();
			}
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
		if (!_instance._slots.TryGetValue(fabricator.ReferenceId, out PrinterSlot slot)) {
			return;
		}
		ApplyMonitorOverrides(slot);
		SuppressVanillaIcon(fabricator);
	}

	/// <summary>
	/// Disables all vanilla touchscreen/recipe button colliders (<c>Button1</c>, <c>Button2</c>,
	/// <c>Button3</c>, <c>Activate</c>, <c>InfoPanel</c>, <c>InfoPanel2</c>) underneath our monitor
	/// and hides the cyan Tier 2 <c>ScreenNoShadow</c> quad so direct 3D crosshair clicks go cleanly
	/// to <see cref="DeviceScreenHost"/> without green selection boxes.
	/// </summary>
	private static void ApplyMonitorOverrides(PrinterSlot slot) {
		SimpleFabricatorBase fab = slot.Fabricator;
		if (!ThingLifetime.IsAlive(fab)) return;

		DisableCollider(slot, fab.InfoPanel2);
		DisableCollider(slot, fab.InfoPanel);
		DisableCollider(slot, fab.InteractButton1?.Collider);
		DisableCollider(slot, fab.InteractButton2?.Collider);
		DisableCollider(slot, fab.InteractButton3?.Collider);
		DisableCollider(slot, fab.InteractActivate?.Collider);

		DisableScreenInteractables(slot, fab.Interactables);
		if (fab.BuildStates != null) {
			for (int b = 0; b < fab.BuildStates.Count; b++) {
				BuildState bs = fab.BuildStates[b];
				if (bs != null) {
					DisableScreenInteractables(slot, bs.Interactables);
				}
			}
		}

		// Hide the vanilla cyan Tier 2 ScreenNoShadow and ProductNoShadow quads via forceRenderingOff
		// so ThingRenderer / OcclusionManager / UpdateStateVisualizer cannot re-enable them.
		Transform root = fab.transform;
		Transform tier2Screen = root.Find("Tier2/Structure/ScreenNoShadow") ?? root.Find("BuildState04/ScreenNoShadow001");
		if (tier2Screen != null && tier2Screen.TryGetComponent(out Renderer screenRend)) {
			HideRenderer(slot, screenRend);
		}
		if (fab.IconMaterial != null) {
			HideRenderer(slot, fab.IconMaterial);
		}
	}

	/// <summary>
	/// Tracks and hides <paramref name="renderer"/> via <c>forceRenderingOff</c>.
	/// </summary>
	private static void HideRenderer(PrinterSlot slot, Renderer renderer) {
		if (renderer == null) return;
		if (!slot.HiddenRenderers.Contains(renderer)) {
			slot.HiddenRenderers.Add(renderer);
		}
		renderer.forceRenderingOff = true;
	}

	/// <summary>
	/// Disables recipe cycling, recipe search, and print button colliders in <paramref name="interactables"/>.
	/// </summary>
	private static void DisableScreenInteractables(PrinterSlot slot, List<Interactable> interactables) {
		if (interactables == null) return;
		for (int i = 0; i < interactables.Count; i++) {
			Interactable inter = interactables[i];
			if (inter == null || inter.Collider == null) continue;
			if (inter.Action == InteractableType.Button1
				|| inter.Action == InteractableType.Button2
				|| inter.Action == InteractableType.Button3
				|| inter.Action == InteractableType.Activate) {
				DisableCollider(slot, inter.Collider);
			}
		}
	}

	/// <summary>
	/// Tracks and disables <paramref name="col"/> under <paramref name="slot"/> if not already disabled.
	/// </summary>
	private static void DisableCollider(PrinterSlot slot, Collider col) {
		if (col == null) return;
		if (!slot.DisabledColliders.Contains(col)) {
			slot.DisabledColliders.Add(col);
		}
		if (col.enabled) {
			col.enabled = false;
		}
	}

	/// <summary>
	/// Per-frame guard keeping tracked disabled colliders and hidden screen quads suppressed.
	/// </summary>
	private static void EnforceMonitorOverrides(PrinterSlot slot) {
		for (int i = 0; i < slot.DisabledColliders.Count; i++) {
			Collider col = slot.DisabledColliders[i];
			if (col != null && col.enabled) {
				col.enabled = false;
			}
		}
		for (int i = 0; i < slot.HiddenRenderers.Count; i++) {
			Renderer rend = slot.HiddenRenderers[i];
			if (rend != null && !rend.forceRenderingOff) {
				rend.forceRenderingOff = true;
			}
		}
	}

	/// <summary>
	/// Restores any vanilla button colliders and screen renderers modified for <paramref name="slot"/>.
	/// </summary>
	private static void RestoreMonitorOverrides(PrinterSlot slot) {
		if (slot == null) return;

		for (int i = 0; i < slot.DisabledColliders.Count; i++) {
			if (slot.DisabledColliders[i] != null) {
				slot.DisabledColliders[i].enabled = true;
			}
		}
		slot.DisabledColliders.Clear();

		for (int i = 0; i < slot.HiddenRenderers.Count; i++) {
			if (slot.HiddenRenderers[i] != null) {
				slot.HiddenRenderers[i].forceRenderingOff = false;
			}
		}
		slot.HiddenRenderers.Clear();
	}

	/// <summary>
	/// Closes any active browse session and destroys all mounted printer screen views.
	/// </summary>
	private void ResetAll() {
		CloseBrowse(restorePassiveView: false);
		foreach (PrinterSlot slot in _slots.Values) {
			DestroySlotView(slot);
		}
		_slots.Clear();
		_pruneKeys.Clear();
	}

	/// <summary>
	/// Destroys the view owned by <paramref name="slot"/> and clears its reference.
	/// </summary>
	private static void DestroySlotView(PrinterSlot slot) {
		if (slot == null) return;
		RestoreMonitorOverrides(slot);
		if (slot.View != null) {
			slot.View.Destroy();
			slot.View = null;
		}
	}

	/// <summary>
	/// Keeps the vanilla Tier 2 <see cref="SimpleFabricatorBase.IconMaterial"/> hidden while our screen is active.
	/// </summary>
	private static void SuppressVanillaIcon(SimpleFabricatorBase fab) {
		if (fab.IconMaterial != null && fab.IconMaterial.gameObject.activeSelf) {
			fab.IconMaterial.gameObject.SetActive(false);
		}
	}
}
