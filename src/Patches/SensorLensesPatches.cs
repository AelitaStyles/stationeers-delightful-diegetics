// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Prefabs;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Suppresses vanilla <see cref="SensorLenses"/> full-screen scanline post-processing and cloned
/// <see cref="SPUCelestialScanner.Render"/> side effects when the Biometrics sensor chip is installed,
/// leaving all vanilla sensor processing units untouched.
/// </summary>
internal static class SensorLensesPatches {
	/// <summary>
	/// Prevents the cloned Biometrics chip from enabling <see cref="SPUCelestialScanner.ShowVisualization"/>.
	/// </summary>
	[HarmonyPatch(typeof(SPUCelestialScanner), nameof(SPUCelestialScanner.Render))]
	private static class CelestialScannerRenderPatch {
		/// <summary>
		/// Skips celestial scanner rendering on Biometrics sensor chips.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(SPUCelestialScanner __instance) {
			return !BiometricsSensorPrefabBuilder.IsBiometricsChip(__instance);
		}
	}

	/// <summary>
	/// Clears <see cref="CameraController.IsSensorLensesFxActive"/> whenever the local player's worn
	/// <see cref="SensorLenses"/> holds the Biometrics chip so our optical HUD projects onto clean glass.
	/// </summary>
	[HarmonyPatch(typeof(SensorLenses), nameof(SensorLenses.UpdateEachFrame))]
	private static class SensorLensesUpdateEachFramePatch {
		/// <summary>
		/// Disables vanilla scanline post-processing while the local player wears Biometrics lenses.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(SensorLenses __instance) {
			if (GameManager.IsBatchMode || __instance == null || CameraController.Instance == null) return;
			if (!BiometricsSensorPrefabBuilder.IsBiometricsChip(__instance.Sensor)) return;

			var human = InventoryManager.ParentHuman;
			if (human != null
				&& __instance.RootParentHuman == human
				&& __instance.ParentSlot == human.GlassesSlot) {
				CameraController.Instance.IsSensorLensesFxActive = false;
			}
		}
	}
}
