// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>ItemSensorProcessingUnitCelestialScanner</c> to register
/// <c>ItemSensorProcessingUnitBiometrics</c>, a craftable Sensor Lenses chip that projects
/// personal biometrics, external world telemetry, and compass onto the optical HUD.
/// </summary>
internal static class BiometricsSensorPrefabBuilder {
	public const string PrefabName = "ItemSensorProcessingUnitBiometrics";
	public const string DisplayName = "Sensor Processing Unit (Biometrics)";

	private static readonly ClonePrefabRegistrar<SensorProcessingUnit> Registrar = new(
		sourceName: "ItemSensorProcessingUnitCelestialScanner",
		prefabName: PrefabName,
		displayName: DisplayName,
		description: "Projects personal biometrics, exterior atmosphere, and compass onto Sensor Lenses.",
		accentHue: 0.095f,
		thumbnailName: "BiometricsSensor_Thumb"
	);

	/// <summary>Returns <c>true</c> if <paramref name="unit"/> is an instance of the Biometrics sensor chip.</summary>
	public static bool IsBiometricsChip(SensorProcessingUnit unit) =>
		unit != null && unit.PrefabHash == Registrar.PrefabHash;

	/// <summary>Registers <c>ItemSensorProcessingUnitBiometrics</c> once vanilla prefabs are available.</summary>
	public static void EnsureRegistered() => Registrar.Register();

	/// <summary>Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/>.</summary>
	public static void SyncThumbnail() => Registrar.SyncThumbnail();

	/// <summary>Clears cached thumbnail references on <see cref="Assets.Scripts.Objects.Prefab.Clear"/>.</summary>
	public static void Reset() => Registrar.Reset();
}
