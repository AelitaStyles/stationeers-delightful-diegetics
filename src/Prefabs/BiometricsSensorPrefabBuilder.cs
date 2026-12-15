// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;
using UnityEngine;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>ItemSensorProcessingUnitCelestialScanner</c> to register
/// <c>ItemSensorProcessingUnitBiometrics</c>, a craftable Sensor Lenses chip that projects
/// personal biometrics, external world telemetry, and compass onto the optical HUD.
/// </summary>
internal static class BiometricsSensorPrefabBuilder {
	public const string PrefabName = "ItemSensorProcessingUnitBiometrics";
	public const string DisplayName = "Sensor Processing Unit (Biometrics)";

	private const string SourcePrefabName = "ItemSensorProcessingUnitCelestialScanner";
	private const float TargetAccentHue = 0.095f; // Warm amber/gold PCB tint

	private static readonly int PrefabHash = Animator.StringToHash(PrefabName);
	private static Sprite _generatedThumbnail;

	/// <summary>
	/// Returns <c>true</c> if <paramref name="unit"/> is an instance of the Biometrics sensor chip.
	/// </summary>
	public static bool IsBiometricsChip(SensorProcessingUnit unit) {
		return unit != null && unit.PrefabHash == PrefabHash;
	}

	/// <summary>
	/// Registers <c>ItemSensorProcessingUnitBiometrics</c> once vanilla prefabs are available.
	/// Safe to call repeatedly before or after <see cref="Assets.Scripts.UI.InputPrefabs.PopulateList"/>.
	/// </summary>
	public static void EnsureRegistered() {
		SensorProcessingUnit existing = Prefab.Find<SensorProcessingUnit>(PrefabName);
		if (existing != null) {
			PrefabCloneHelper.EnsureInputPrefabsEntry(existing, _generatedThumbnail);
			return;
		}

		PrefabLocalization.RegisterThing(
			PrefabHash,
			DisplayName,
			"Projects personal biometrics, exterior atmosphere, and compass onto Sensor Lenses."
		);

		PrefabCloneHelper.CloneAndRegister<SensorProcessingUnit>(
			SourcePrefabName,
			PrefabName,
			PrefabHash,
			DisplayName,
			TargetAccentHue,
			"BiometricsSensor_Thumb",
			out _generatedThumbnail
		);
	}

	/// <summary>
	/// Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/> if already populated.
	/// </summary>
	public static void SyncThumbnail() {
		PrefabCloneHelper.SyncThumbnail(PrefabHash, _generatedThumbnail);
	}

	/// <summary>
	/// Clears cached thumbnail references on <see cref="Prefab.Clear"/>.
	/// </summary>
	public static void Reset() {
		_generatedThumbnail = null;
	}
}
