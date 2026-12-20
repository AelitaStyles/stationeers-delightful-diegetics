// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.UI;
using DelightfulDiegetics.Fabricators;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Hooks <see cref="SimpleFabricatorBase"/> lifecycle and <see cref="InputPrefabs.ShowInputPanel"/>
/// so survival printers display a diegetic WorldSpace monitor and recipe browser instead of the
/// 2D recipe popup modal.
/// </summary>
[HarmonyPatch]
internal static class FabricatorPatches {
	/// <summary>
	/// Registers newly awakened survival printers with <see cref="FabricatorScreenManager"/>.
	/// </summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.Awake))]
	[HarmonyPostfix]
	private static void SimpleFabricatorAwakePostfix(SimpleFabricatorBase __instance) => TryRegisterFabricator(__instance);

	/// <summary>
	/// Ensures newly placed survival printers register once their world cell and <c>ReferenceId</c> are assigned.
	/// </summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.OnRegistered))]
	[HarmonyPostfix]
	private static void SimpleFabricatorRegisteredPostfix(SimpleFabricatorBase __instance) => TryRegisterFabricator(__instance);

	/// <summary>
	/// Ensures loaded survival printers register once world load finishes.
	/// </summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void SimpleFabricatorFinishedLoadPostfix(SimpleFabricatorBase __instance) => TryRegisterFabricator(__instance);

	/// <summary>
	/// Applies custom MkI fascia overrides and registers <paramref name="fabricator"/> when running on a client.
	/// </summary>
	private static void TryRegisterFabricator(SimpleFabricatorBase fabricator) {
		if (GameManager.IsBatchMode || fabricator == null || fabricator.IsCursor) return;
		FabricatorMeshOverrides.ApplyIfNeeded(fabricator);
		FabricatorScreenManager.Register(fabricator);
	}

	/// <summary>
	/// Re-applies collider overrides immediately after <see cref="Structure.UpdateStateVisualizer"/>
	/// re-enables build-state colliders (matching vanilla <see cref="Console.UpdateStateVisualizer"/>).
	/// </summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.UpdateStateVisualizer))]
	[HarmonyPostfix]
	private static void StructureUpdateStateVisualizerPostfix(Structure __instance) {
		if (GameManager.IsBatchMode || __instance is not SimpleFabricatorBase fab) return;
		FabricatorMeshOverrides.EnforceHiddenButtons(fab);
		FabricatorScreenManager.ReapplyMonitorOverrides(fab);
	}

	/// <summary>
	/// Unregisters destroyed or deconstructed survival printers immediately so their mounted screens tear down cleanly.
	/// </summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.OnDestroy))]
	[HarmonyPrefix]
	private static void StructureOnDestroyPrefix(Structure __instance) {
		if (GameManager.IsBatchMode || __instance is not SimpleFabricatorBase fab) return;
		FabricatorScreenManager.Unregister(fab);
	}

	/// <summary>
	/// Keeps the vanilla Tier 2 <see cref="SimpleFabricatorBase.IconMaterial"/> quad hidden
	/// while our diegetic WorldSpace monitor owns the printer's screen area.
	/// </summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.SetIcon))]
	[HarmonyPostfix]
	private static void SimpleFabricatorSetIconPostfix(SimpleFabricatorBase __instance) {
		if (GameManager.IsBatchMode || __instance == null) return;
		if (FabricatorScreenManager.IsFeatureEnabled
			&& __instance.IconMaterial != null
			&& __instance.IconMaterial.gameObject.activeSelf) {
			__instance.IconMaterial.gameObject.SetActive(false);
		}
	}

	/// <summary>
	/// Notifies <see cref="FabricatorScreenManager"/> whenever a survival printer spawns a crafted item
	/// so finite-quantity print jobs stop before starting the next cycle.
	/// </summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.Exported))]
	[HarmonyPostfix]
	private static void SimpleFabricatorExportedPostfix(SimpleFabricatorBase __instance) {
		if (GameManager.IsBatchMode || __instance == null) return;
		FabricatorScreenManager.NotifyItemExported(__instance);
	}

	/// <summary>
	/// Intercepts <see cref="InputPrefabs.ShowInputPanel"/> for survival printers and routes it
	/// to the built-in WorldSpace monitor browser, leaving Creative Spawner and
	/// <see cref="InputPrefabs.PopulateList"/> untouched.
	/// </summary>
	[HarmonyPatch(typeof(InputPrefabs), nameof(InputPrefabs.ShowInputPanel))]
	[HarmonyPrefix]
	private static bool InputPrefabsShowInputPanelPrefix(SimpleFabricatorBase fabricator, ref bool __result) {
		if (GameManager.IsBatchMode || fabricator == null) return true;
		if (!FabricatorScreenManager.TryOpenBrowser(fabricator)) {
			return true;
		}

		// Returning false from ShowInputPanel prevents SimpleFabricatorBase from subscribing
		// InputPrefabs.OnSubmit or starting its 2D WaitForDropdown coroutine.
		__result = false;
		return false;
	}
}
