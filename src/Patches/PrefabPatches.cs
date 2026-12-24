// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using DelightfulDiegetics.Prefabs;
using HarmonyLib;
using Reagents;
using Stationeers.PrefabKit;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Registers craftable prefabs (<c>CartridgeStationpedia</c>, <c>CartridgeMedical</c>,
/// <c>CartridgeLink</c>, <c>CircuitboardStationpedia</c>, <c>ItemSensorProcessingUnitBiometrics</c>,
/// and <c>ItemKitAirlockController</c>), syncs their thumbnails, and injects Electronics Printer recipes.
/// </summary>
internal static class PrefabPatches {
	/// <summary>Registers all custom prefabs added by Delightful Diegetics if not yet registered.</summary>
	internal static void EnsureAllPrefabsRegistered() {
		StationpediaCartridgePrefabBuilder.EnsureRegistered();
		MedicalCartridgePrefabBuilder.EnsureRegistered();
		LinkCartridgePrefabBuilder.EnsureRegistered();
		StationpediaCircuitboardPrefabBuilder.EnsureRegistered();
		BiometricsSensorPrefabBuilder.EnsureRegistered();
		AirlockControllerKitPrefabBuilder.EnsureRegistered();
	}

	/// <summary>
	/// Copies generated 3D thumbnails onto the new <see cref="PrefabReference"/> entries after
	/// <see cref="InputPrefabs.PopulateList"/> completes.
	/// </summary>
	internal static void SyncAllThumbnails() {
		StationpediaCartridgePrefabBuilder.SyncThumbnail();
		MedicalCartridgePrefabBuilder.SyncThumbnail();
		LinkCartridgePrefabBuilder.SyncThumbnail();
		StationpediaCircuitboardPrefabBuilder.SyncThumbnail();
		BiometricsSensorPrefabBuilder.SyncThumbnail();
		AirlockControllerKitPrefabBuilder.SyncThumbnail();
	}

	/// <summary>
	/// Injects Tier 1 Electronics Printer recipes for all Delightful Diegetics craftable prefabs.
	/// </summary>
	[HarmonyPatch(typeof(DynamicThingRecipeComparable), nameof(DynamicThingRecipeComparable.GenerateRecipieList))]
	private static class RecipeInjectionPatch {
		/// <summary>
		/// Adds custom Electronics Printer recipes to <see cref="ElectronicsPrinter.RecipeComparable"/>.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix(DynamicThingRecipeComparable __instance) {
			EnsureAllPrefabsRegistered();

			if (__instance != ElectronicsPrinter.RecipeComparable) {
				return;
			}

			PrefabRecipeHelper.InjectRecipe(__instance, StationpediaCartridgePrefabBuilder.StationpediaCartridgeName, new Recipe {
				Iron = 1,
				Copper = 1,
				Time = 5f,
				Energy = 100f
			});

			PrefabRecipeHelper.InjectRecipe(__instance, MedicalCartridgePrefabBuilder.PrefabName, new Recipe {
				Iron = 1,
				Copper = 1,
				Gold = 1,
				Time = 5f,
				Energy = 100f
			});

			PrefabRecipeHelper.InjectRecipe(__instance, LinkCartridgePrefabBuilder.PrefabName, new Recipe {
				Iron = 1,
				Copper = 1,
				Gold = 1,
				Time = 5f,
				Energy = 100f
			});

			PrefabRecipeHelper.InjectRecipe(__instance, StationpediaCircuitboardPrefabBuilder.PrefabName, new Recipe {
				Iron = 1,
				Copper = 1,
				Time = 5f,
				Energy = 100f
			});

			PrefabRecipeHelper.InjectRecipe(__instance, BiometricsSensorPrefabBuilder.PrefabName, new Recipe {
				Iron = 2,
				Copper = 2,
				Gold = 1,
				Time = 5f,
				Energy = 500f
			});

			PrefabRecipeHelper.InjectRecipe(__instance, AirlockControllerKitPrefabBuilder.KitPrefabName, new Recipe {
				Iron = 2,
				Copper = 2,
				Gold = 1,
				Time = 5f,
				Energy = 250f
			});
		}
	}
}
