// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using DelightfulDiegetics.Prefabs;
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
	internal static void HandleGenerateRecipeList(DynamicThingRecipeComparable target) {
		EnsureAllPrefabsRegistered();

		if (target != ElectronicsPrinter.RecipeComparable) {
			return;
		}

		PrefabRecipeHelper.InjectRecipe(target, StationpediaCartridgePrefabBuilder.StationpediaCartridgeName, new Recipe {
			Iron = 1,
			Copper = 1,
			Time = 5f,
			Energy = 100f
		});

		PrefabRecipeHelper.InjectRecipe(target, MedicalCartridgePrefabBuilder.PrefabName, new Recipe {
			Iron = 1,
			Copper = 1,
			Gold = 1,
			Time = 5f,
			Energy = 100f
		});

		PrefabRecipeHelper.InjectRecipe(target, LinkCartridgePrefabBuilder.PrefabName, new Recipe {
			Iron = 1,
			Copper = 1,
			Gold = 1,
			Time = 5f,
			Energy = 100f
		});

		PrefabRecipeHelper.InjectRecipe(target, StationpediaCircuitboardPrefabBuilder.PrefabName, new Recipe {
			Iron = 1,
			Copper = 1,
			Time = 5f,
			Energy = 100f
		});

		PrefabRecipeHelper.InjectRecipe(target, BiometricsSensorPrefabBuilder.PrefabName, new Recipe {
			Iron = 2,
			Copper = 2,
			Gold = 1,
			Time = 5f,
			Energy = 500f
		});

		PrefabRecipeHelper.InjectRecipe(target, AirlockControllerKitPrefabBuilder.KitPrefabName, new Recipe {
			Iron = 2,
			Copper = 2,
			Gold = 1,
			Time = 5f,
			Energy = 250f
		});
	}
}
