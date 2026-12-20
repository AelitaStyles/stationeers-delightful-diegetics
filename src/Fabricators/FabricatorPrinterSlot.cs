// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Reagents;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Tracks a registered survival <see cref="SimpleFabricatorBase"/> printer, its lazily mounted
/// WorldSpace monitor view, vanilla collider/renderer overrides, and continuous print-arming state.
/// </summary>
internal sealed class FabricatorPrinterSlot {
	private const float StatusRefreshInterval = 0.50f;
	private const float ClientRecipeSyncGraceSeconds = 1.5f;
	private const float ActivateRetryCooldownSeconds = 0.5f;

	private static readonly int ActivateOnBeepHash = Animator.StringToHash("ActivateOnBeep");
	private static readonly int ActivateOffBeepHash = Animator.StringToHash("ActivateOffBeep");

	private readonly List<Collider> _disabledColliders = new();
	private readonly List<Renderer> _hiddenRenderers = new();

	private int _remainingUnits;
	private bool _sawActivePrint;
	private byte _peakProcessing;
	private bool _wasExportSlotOccupied;
	private bool _awaitingCycleReset;

	/// <summary>The tracked survival printer instance.</summary>
	public readonly SimpleFabricatorBase Fabricator;

	/// <summary>The lazily mounted WorldSpace terminal view, if created.</summary>
	public FabricatorScreenView View;

	/// <summary>Last build-state index for which the screen pose was resolved.</summary>
	public int LastBuildStateIndex = int.MinValue;

	/// <summary>Last recipe index rendered on the passive Idle screen.</summary>
	public int LastIdleIndex = int.MinValue;

	/// <summary>Next unscaled timestamp when the passive Idle screen should refresh.</summary>
	public float NextStatusRefreshTime;

	/// <summary><c>true</c> while armed to auto-start printing once missing reagents arrive.</summary>
	public bool WaitingForMaterials;

	/// <summary>Prefab hash of the recipe currently armed for continuous printing.</summary>
	public int ArmedRecipeHash;

	/// <summary>Grace deadline allowing multiplayer clients to sync the chosen recipe before disarming.</summary>
	public float ArmGraceUntil;

	/// <summary>Cooldown deadline between automatic activate attempts.</summary>
	public float NextActivateAttemptTime;

	/// <summary><c>true</c> once power-transition tracking has observed an initial frame.</summary>
	public bool PowerStateInitialized;

	/// <summary>Last observed powered-and-completed state for detecting boot transitions.</summary>
	public bool WasPoweredOn;

	/// <summary>Initialises a tracking slot for <paramref name="fabricator"/>.</summary>
	public FabricatorPrinterSlot(SimpleFabricatorBase fabricator) {
		Fabricator = fabricator;
	}

	/// <summary><c>true</c> when this slot has a valid mounted view showing a non-Off page.</summary>
	public bool IsViewVisible => View != null && View.IsValid && View.Mode != FabricatorScreenMode.Off;

	/// <summary>
	/// Updates power-transition state and returns <c>true</c> when the printer just powered on
	/// and should play its CRT boot animation.
	/// </summary>
	public bool UpdatePowerTransition(bool isPoweredOn) {
		if (!PowerStateInitialized) {
			PowerStateInitialized = true;
			WasPoweredOn = isPoweredOn;
			return false;
		}
		if (!WasPoweredOn && isPoweredOn) {
			WasPoweredOn = true;
			return true;
		}
		if (WasPoweredOn && !isPoweredOn) {
			WasPoweredOn = false;
			View?.CancelBootAnimation();
		}
		return false;
	}

	/// <summary>
	/// Updates continuous waiting-for-materials and single-unit stop state, disarming if the printer
	/// loses power, faults, finishes a single-unit job, or changes recipe, and triggering activation
	/// once reagents are stocked. Returns <c>true</c> if the printer is actively printing or was just triggered.
	/// </summary>
	public bool UpdateWaitingForMaterials(float now, bool printing) {
		if (!WaitingForMaterials) {
			return printing;
		}
		if (ArmedRecipeHash == 0) {
			DisarmWaiting();
			return printing;
		}
		if (TryCompleteFiniteUnits(printing)) {
			return false;
		}

		int currentHash = GetCurrentProductHash(out DynamicThing currentProduct);
		if (IsArmedRecipeInvalid(currentHash, now)) {
			DisarmWaiting();
			return printing;
		}

		if (!printing && CanTriggerArmedPrint(Fabricator, currentProduct, currentHash, now)) {
			NextActivateAttemptTime = now + ActivateRetryCooldownSeconds;
			TriggerActivate(Fabricator, 1);
			return true;
		}

		return printing;
	}

	/// <summary>
	/// Returns the selected product and its prefab hash, preferring <c>GetProduct(CurrentIndex)</c>
	/// because <see cref="SimpleFabricatorBase.CurrentProduct"/> reads <c>_makingIndex</c> as soon as
	/// <c>Activate == 1</c> (before <c>OnBeginSmelt</c> updates <c>_makingIndex</c>).
	/// </summary>
	private int GetCurrentProductHash(out DynamicThing currentProduct) {
		currentProduct = Fabricator.GetProduct(Fabricator.CurrentIndex) ?? Fabricator.CurrentProduct;
		return currentProduct != null ? currentProduct.PrefabHash : 0;
	}

	/// <summary>
	/// Called from <see cref="SimpleFabricatorBase.Exported"/> on the simulation host immediately
	/// after a crafted item is spawned, decrementing finite print counts before the next cycle begins.
	/// </summary>
	public void HandleItemExported() {
		if (!WaitingForMaterials || _remainingUnits <= 0) {
			return;
		}
		_remainingUnits--;
		if (_remainingUnits <= 0) {
			TriggerActivate(Fabricator, 0);
			DisarmWaiting();
		}
	}

	/// <summary>Updates client sync grace and returns <c>true</c> when the armed printer should disarm.</summary>
	private bool IsArmedRecipeInvalid(int currentHash, float now) {
		if (currentHash == ArmedRecipeHash) {
			ArmGraceUntil = 0f;
		}
		bool recipeMismatch = currentHash != ArmedRecipeHash && now >= ArmGraceUntil;
		return ShouldDisarmWaiting(Fabricator, recipeMismatch);
	}

	/// <summary>
	/// Tracks finite-quantity fabrication progress and stops <see cref="SimpleFabricatorBase.Activate"/>
	/// once <see cref="_remainingUnits"/> items have spawned, returning <c>true</c> when the job finishes.
	/// </summary>
	private bool TryCompleteFiniteUnits(bool printing) {
		// On the simulation host, SimpleFabricatorBase.Exported decrements _remainingUnits directly
		// before WaitThenMake loops; keep polling only as a fallback for non-host multiplayer clients.
		if (_remainingUnits <= 0 || GameManager.RunSimulation) {
			return false;
		}
		if (!printing) {
			return HandleFinitePrintPaused();
		}

		_sawActivePrint = true;
		byte proc = Fabricator.Processing;
		bool exportOccupied = Fabricator.ExportSlot != null && Fabricator.ExportSlot.IsNotEmpty();
		if (IsAwaitingCycleReset(proc, exportOccupied)) {
			return false;
		}

		bool completed = HasUnitCompleted(proc, exportOccupied);
		if (proc > _peakProcessing) {
			_peakProcessing = proc;
		}
		_wasExportSlotOccupied = exportOccupied;

		return completed && RecordCompletedUnit(proc);
	}

	/// <summary>Handles finite-count state when the fabricator stops mid-batch (e.g. awaiting materials).</summary>
	private bool HandleFinitePrintPaused() {
		if (!_sawActivePrint) {
			return false;
		}
		if (_peakProcessing >= 80 && !_awaitingCycleReset && --_remainingUnits <= 0) {
			DisarmWaiting();
			return true;
		}
		_sawActivePrint = false;
		_peakProcessing = 0;
		_awaitingCycleReset = false;
		return false;
	}

	/// <summary>Waits for <c>Processing</c> to wrap below 25 after a unit completes mid-cycle.</summary>
	private bool IsAwaitingCycleReset(byte proc, bool exportOccupied) {
		if (!_awaitingCycleReset) {
			return false;
		}
		if (proc < 25) {
			_awaitingCycleReset = false;
			_peakProcessing = proc;
		}
		_wasExportSlotOccupied = exportOccupied;
		return true;
	}

	/// <summary>Decrements remaining units and stops the fabricator once the target count is reached.</summary>
	private bool RecordCompletedUnit(byte proc) {
		_remainingUnits--;
		if (_remainingUnits <= 0) {
			TriggerActivate(Fabricator, 0);
			DisarmWaiting();
			return true;
		}
		_peakProcessing = 0;
		_awaitingCycleReset = proc >= 25;
		return false;
	}

	/// <summary>Returns <c>true</c> once the active print cycle has spawned a unit.</summary>
	private bool HasUnitCompleted(byte proc, bool exportOccupied) {
		bool wrappedToNextCycle = _peakProcessing >= 50 && proc < 25;
		bool spawnedIntoExport = (_peakProcessing > 0 || proc > 0) && exportOccupied && !_wasExportSlotOccupied;
		bool finishedInExport = _peakProcessing >= 100 && exportOccupied;
		return wrappedToNextCycle || spawnedIntoExport || finishedInExport;
	}

	/// <summary>Synchronises the passive Printing or Idle screen from live printer state.</summary>
	public void ApplyPassiveView(float now, bool forceIdleRefresh) {
		bool printing = UpdateWaitingForMaterials(now, Fabricator.Activate != 0);
		if (printing || WaitingForMaterials) {
			if (View.Mode != FabricatorScreenMode.Printing) {
				View.SetMode(FabricatorScreenMode.Printing);
			}
			View.RefreshPrinting(Fabricator, waitingForMaterials: !printing && WaitingForMaterials);
			return;
		}

		if (View.Mode != FabricatorScreenMode.Idle) {
			View.SetMode(FabricatorScreenMode.Idle);
			NextStatusRefreshTime = 0f;
			LastIdleIndex = int.MinValue;
		}

		int currentIndex = Fabricator.CurrentIndex;
		if (forceIdleRefresh || now >= NextStatusRefreshTime || LastIdleIndex != currentIndex) {
			LastIdleIndex = currentIndex;
			NextStatusRefreshTime = now + StatusRefreshInterval;
			View.RefreshIdle(Fabricator);
		}
	}

	/// <summary>
	/// Starts printing <paramref name="count"/> units (<c>0</c> for continuous) of the printer's currently
	/// selected recipe from the Idle screen, or arms waiting mode if materials are currently missing.
	/// </summary>
	public void HandlePrint(int count) {
		if (!ThingLifetime.IsAlive(Fabricator)) {
			return;
		}
		DynamicThing current = Fabricator.GetProduct(Fabricator.CurrentIndex) ?? Fabricator.CurrentProduct;
		if (current == null) {
			return;
		}

		ArmOrStartPrint(current, allowGraceWindow: false, count: count);
	}

	/// <summary>Cycles the selected recipe forward or backward by <paramref name="delta"/> steps.</summary>
	public void CycleRecipe(int delta) {
		if (!ThingLifetime.IsAlive(Fabricator) || Fabricator.IsLocked || !Fabricator.OnOff || !Fabricator.Powered) {
			return;
		}
		List<DynamicThing> valid = Fabricator.ValidDynamicThings;
		if (valid == null || valid.Count == 0) {
			return;
		}

		int count = valid.Count;
		int nextIndex = ((Fabricator.CurrentIndex + delta) % count + count) % count;
		SelectRecipe(valid[nextIndex]);
	}

	/// <summary>Stops an active print job and disarms continuous waiting mode.</summary>
	public void HandleStopPrint() {
		bool wasWaiting = WaitingForMaterials;
		DisarmWaiting();

		if (!ThingLifetime.IsAlive(Fabricator)) {
			return;
		}

		bool wasActive = Fabricator.Activate != 0;
		if (wasActive && Fabricator.InteractActivate != null) {
			TriggerActivate(Fabricator, 0);
		}
		if (wasActive || wasWaiting) {
			Fabricator.PlaySound(ActivateOffBeepHash);
		}
	}

	/// <summary>
	/// Commits <paramref name="selectedPrefab"/> to the printer whenever it is powered and unlocked,
	/// matching vanilla recipe selection even when an item sits in the export slot.
	/// </summary>
	public void SelectRecipe(DynamicThing selectedPrefab) {
		if (selectedPrefab == null || Fabricator.IsLocked || !Fabricator.OnOff || !Fabricator.Powered) {
			return;
		}
		if (ArmedRecipeHash != 0 && ArmedRecipeHash != selectedPrefab.PrefabHash) {
			DisarmWaiting();
		}

		DynamicThing currentSelected = Fabricator.GetProduct(Fabricator.CurrentIndex);
		if (currentSelected == null || currentSelected.PrefabHash != selectedPrefab.PrefabHash) {
			Fabricator.InputFinished(selectedPrefab);
			SuppressVanillaIcon(Fabricator);
			LastIdleIndex = int.MinValue;
			NextStatusRefreshTime = 0f;
		}
	}

	/// <summary>
	/// Applies <paramref name="prefab"/> via <see cref="SimpleFabricatorBase.InputFinished"/> and starts
	/// printing <paramref name="count"/> units (<c>0</c> for continuous, arming waiting mode if materials are missing).
	/// </summary>
	public void ApplyAndStartRecipe(DynamicThing prefab, int count = 1) {
		DisarmWaiting();
		DynamicThing currentSelected = Fabricator.GetProduct(Fabricator.CurrentIndex);
		if (currentSelected == null || currentSelected.PrefabHash != prefab.PrefabHash) {
			Fabricator.InputFinished(prefab);
		}
		SuppressVanillaIcon(Fabricator);
		ArmOrStartPrint(prefab, allowGraceWindow: NetworkManager.IsClient && !GameManager.RunSimulation, count: count);
	}

	/// <summary>
	/// Arms finite-count or continuous print mode for <paramref name="prefab"/> and immediately triggers
	/// activation when required reagents are already stocked.
	/// </summary>
	public void ArmOrStartPrint(DynamicThing prefab, bool allowGraceWindow, int count = 1) {
		if (!CanArmPrint(Fabricator, prefab)) {
			return;
		}

		float now = Time.unscaledTime;
		WaitingForMaterials = true;
		ArmedRecipeHash = prefab.PrefabHash;
		ArmGraceUntil = allowGraceWindow ? now + ClientRecipeSyncGraceSeconds : 0f;
		_remainingUnits = count > 0 ? count : 0;
		_sawActivePrint = false;
		_peakProcessing = 0;
		_wasExportSlotOccupied = Fabricator.ExportSlot != null && Fabricator.ExportSlot.IsNotEmpty();
		_awaitingCycleReset = false;
		Fabricator.PlaySound(ActivateOnBeepHash);
		if (HasRequiredReagents(Fabricator, prefab)) {
			NextActivateAttemptTime = now + ActivateRetryCooldownSeconds;
			TriggerActivate(Fabricator, 1);
		}
	}

	/// <summary>Clears continuous waiting-for-materials and finite-count tracking state.</summary>
	public void DisarmWaiting() {
		WaitingForMaterials = false;
		ArmedRecipeHash = 0;
		ArmGraceUntil = 0f;
		NextActivateAttemptTime = 0f;
		_remainingUnits = 0;
		_sawActivePrint = false;
		_peakProcessing = 0;
		_wasExportSlotOccupied = false;
		_awaitingCycleReset = false;
	}

	/// <summary>
	/// Disables all vanilla touchscreen/recipe button colliders underneath our monitor
	/// and hides the cyan Tier 2 <c>ScreenNoShadow</c> quad so direct 3D crosshair clicks go cleanly
	/// to our WorldSpace screen without green selection boxes.
	/// </summary>
	public void ApplyMonitorOverrides() {
		if (!ThingLifetime.IsAlive(Fabricator)) {
			return;
		}

		DisableDirectButtonColliders();
		DisableBuildStateInteractables();
		HideVanillaScreenRenderers();
	}

	/// <summary>Per-frame guard keeping tracked disabled colliders and hidden screen quads suppressed.</summary>
	public void EnforceMonitorOverrides() {
		for (int i = 0; i < _disabledColliders.Count; i++) {
			Collider col = _disabledColliders[i];
			if (col != null && col.enabled) {
				col.enabled = false;
			}
		}
		for (int i = 0; i < _hiddenRenderers.Count; i++) {
			Renderer rend = _hiddenRenderers[i];
			if (rend != null && !rend.forceRenderingOff) {
				rend.forceRenderingOff = true;
			}
		}
	}

	/// <summary>Restores any vanilla button colliders and screen renderers modified for this slot.</summary>
	public void RestoreMonitorOverrides() {
		for (int i = 0; i < _disabledColliders.Count; i++) {
			if (_disabledColliders[i] != null) {
				_disabledColliders[i].enabled = true;
			}
		}
		_disabledColliders.Clear();

		for (int i = 0; i < _hiddenRenderers.Count; i++) {
			if (_hiddenRenderers[i] != null) {
				_hiddenRenderers[i].forceRenderingOff = false;
			}
		}
		_hiddenRenderers.Clear();
	}

	/// <summary>Restores vanilla monitor overrides, destroys the mounted view, and clears its reference.</summary>
	public void DestroyView() {
		RestoreMonitorOverrides();
		if (View != null) {
			View.Destroy();
			View = null;
		}
	}

	/// <summary>Keeps the vanilla Tier 2 <see cref="SimpleFabricatorBase.IconMaterial"/> hidden while our screen is active.</summary>
	public static void SuppressVanillaIcon(SimpleFabricatorBase fab) {
		if (fab.IconMaterial != null && fab.IconMaterial.gameObject.activeSelf) {
			fab.IconMaterial.gameObject.SetActive(false);
		}
	}

	/// <summary>Returns <c>true</c> when the printer can no longer remain armed for waiting materials.</summary>
	private static bool ShouldDisarmWaiting(SimpleFabricatorBase fab, bool recipeMismatch) =>
		!fab.IsStructureCompleted
		|| !fab.OnOff
		|| !fab.Powered
		|| fab.IsLocked
		|| fab.Error != 0
		|| recipeMismatch;

	/// <summary>Returns <c>true</c> when an armed printer is ready to trigger its activate interactable.</summary>
	private bool CanTriggerArmedPrint(SimpleFabricatorBase fab, DynamicThing product, int currentHash, float now) =>
		product != null
		&& currentHash == ArmedRecipeHash
		&& now >= NextActivateAttemptTime
		&& !fab.IsBusy()
		&& fab.InteractActivate != null
		&& HasRequiredReagents(fab, product);

	/// <summary>Returns <c>true</c> when <paramref name="fab"/> is in a valid idle state to arm printing.</summary>
	private static bool CanArmPrint(SimpleFabricatorBase fab, DynamicThing prefab) =>
		prefab != null
		&& prefab.PrefabHash != 0
		&& !ShouldDisarmWaiting(fab, recipeMismatch: false)
		&& fab.Activate == 0
		&& !fab.IsBusy()
		&& fab.InteractActivate != null;

	/// <summary>Dispatches a server or client <c>Activate</c> interactable state write on <paramref name="fab"/>.</summary>
	private static void TriggerActivate(SimpleFabricatorBase fab, int state) {
		if (GameManager.RunSimulation) {
			OnServer.Interact(fab.InteractActivate, state);
		} else if (NetworkManager.IsClient) {
			NetworkClient.Interact(fab.InteractActivate, state);
		}
	}

	/// <summary>Returns <c>true</c> if <paramref name="fab"/> currently holds enough reagents to print <paramref name="prefab"/>.</summary>
	private static bool HasRequiredReagents(SimpleFabricatorBase fab, DynamicThing prefab) {
		Recipe recipe = fab.GetRecipeSafe(prefab);
		return !recipe.IsNaN() && fab.ReagentMixture != null && fab.ReagentMixture.Contains(recipe);
	}

	/// <summary>Disables direct references to info panels and top-row touchscreen buttons.</summary>
	private void DisableDirectButtonColliders() {
		DisableCollider(Fabricator.InfoPanel2);
		DisableCollider(Fabricator.InfoPanel);
		DisableCollider(Fabricator.InteractButton1?.Collider);
		DisableCollider(Fabricator.InteractButton2?.Collider);
		DisableCollider(Fabricator.InteractButton3?.Collider);
		DisableCollider(Fabricator.InteractActivate?.Collider);
	}

	/// <summary>Disables screen-button colliders across the printer's interactables and build states.</summary>
	private void DisableBuildStateInteractables() {
		DisableScreenInteractables(Fabricator.Interactables);
		if (Fabricator.BuildStates == null) {
			return;
		}
		for (int b = 0; b < Fabricator.BuildStates.Count; b++) {
			BuildState bs = Fabricator.BuildStates[b];
			if (bs != null) {
				DisableScreenInteractables(bs.Interactables);
			}
		}
	}

	/// <summary>Hides the vanilla cyan Tier 2 screen quads and icon renderer via <c>forceRenderingOff</c>.</summary>
	private void HideVanillaScreenRenderers() {
		Transform root = Fabricator.transform;
		Transform tier2Screen = root.Find("Tier2/Structure/ScreenNoShadow") ?? root.Find("BuildState04/ScreenNoShadow001");
		if (tier2Screen != null && tier2Screen.TryGetComponent(out Renderer screenRend)) {
			HideRenderer(screenRend);
		}
		if (Fabricator.IconMaterial != null) {
			HideRenderer(Fabricator.IconMaterial);
		}
	}

	/// <summary>Tracks and hides <paramref name="renderer"/> via <c>forceRenderingOff</c>.</summary>
	private void HideRenderer(Renderer renderer) {
		if (renderer == null) {
			return;
		}
		if (!_hiddenRenderers.Contains(renderer)) {
			_hiddenRenderers.Add(renderer);
		}
		renderer.forceRenderingOff = true;
	}

	/// <summary>Disables recipe cycling, recipe search, and print button colliders in <paramref name="interactables"/>.</summary>
	private void DisableScreenInteractables(List<Interactable> interactables) {
		if (interactables == null) {
			return;
		}
		for (int i = 0; i < interactables.Count; i++) {
			Interactable inter = interactables[i];
			if (inter == null || inter.Collider == null) {
				continue;
			}
			if (IsScreenButtonAction(inter.Action)) {
				DisableCollider(inter.Collider);
			}
		}
	}

	/// <summary>Returns <c>true</c> for interactable button types overlaid by our WorldSpace monitor.</summary>
	private static bool IsScreenButtonAction(InteractableType action) =>
		action == InteractableType.Button1
		|| action == InteractableType.Button2
		|| action == InteractableType.Button3
		|| action == InteractableType.Activate;

	/// <summary>Tracks and disables <paramref name="col"/> if not already disabled.</summary>
	private void DisableCollider(Collider col) {
		if (col == null) {
			return;
		}
		if (!_disabledColliders.Contains(col)) {
			_disabledColliders.Add(col);
		}
		if (col.enabled) {
			col.enabled = false;
		}
	}
}
