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
/// Registers craftable prefabs (<c>CartridgeStationpedia</c> and <c>ItemSensorProcessingUnitBiometrics</c>),
/// syncs their thumbnails, and injects Electronics Printer recipes.
/// </summary>
internal static class PrefabPatches {
	/// <summary>
	/// Ensures custom prefabs are registered before fabricator UI population and syncs thumbnails afterwards.
	/// </summary>
	[HarmonyPatch(typeof(InputPrefabs), nameof(InputPrefabs.PopulateList))]
	private static class InputPrefabsPopulateListPatch {
		/// <summary>
		/// Registers custom prefabs before <see cref="InputPrefabs.PopulateList"/> runs.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix() {
			CartridgePrefabBuilder.EnsureRegistered();
			BiometricsSensorPrefabBuilder.EnsureRegistered();
		}

		/// <summary>
		/// Copies generated 3D thumbnails onto the new <see cref="PrefabReference"/> entries.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix() {
			CartridgePrefabBuilder.SyncThumbnail();
			BiometricsSensorPrefabBuilder.SyncThumbnail();
		}
	}

	/// <summary>
	/// Ensures custom prefabs exist before <see cref="Stationpedia.Initialize"/> builds pages.
	/// </summary>
	[HarmonyPatch(typeof(Stationpedia), nameof(Stationpedia.Initialize))]
	private static class StationpediaInitializePatch {
		/// <summary>
		/// Registers custom prefabs so Stationpedia generates pages for them.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix() {
			CartridgePrefabBuilder.EnsureRegistered();
			BiometricsSensorPrefabBuilder.EnsureRegistered();
		}
	}

	/// <summary>
	/// Injects Tier 1 Electronics Printer recipes for <c>CartridgeStationpedia</c> and
	/// <c>ItemSensorProcessingUnitBiometrics</c>.
	/// </summary>
	[HarmonyPatch(typeof(DynamicThingRecipeComparable), nameof(DynamicThingRecipeComparable.GenerateRecipieList))]
	private static class RecipeInjectionPatch {
		/// <summary>
		/// Adds custom Electronics Printer recipes to <see cref="ElectronicsPrinter.RecipeComparable"/>.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix(DynamicThingRecipeComparable __instance) {
			CartridgePrefabBuilder.EnsureRegistered();
			BiometricsSensorPrefabBuilder.EnsureRegistered();

			if (__instance != ElectronicsPrinter.RecipeComparable) {
				return;
			}

			PrefabRecipeHelper.InjectRecipe(__instance, CartridgePrefabBuilder.StationpediaCartridgeName, new Recipe {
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
		}
	}
}
