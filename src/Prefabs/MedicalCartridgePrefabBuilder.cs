// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>CartridgeConfiguration</c> to register <c>CartridgeMedical</c>
/// with the default circuitboard texture and an alpha-cropped 3D thumbnail.
/// </summary>
internal static class MedicalCartridgePrefabBuilder {
	/// <summary>Internal prefab name for the Medical Cartridge.</summary>
	public const string PrefabName = "CartridgeMedical";

	/// <summary>Player-facing display name for the Medical Cartridge.</summary>
	public const string DisplayName = "Cartridge (Medical)";

	private static readonly ClonePrefabRegistrar<Cartridge> Registrar = new(
		sourceName: "CartridgeConfiguration",
		prefabName: PrefabName,
		displayName: DisplayName,
		description: "Displays vital signs and injuries for yourself or a nearby Stationeer on a Tablet.",
		accentHue: null,
		thumbnailName: "CartridgeMedical_Thumb"
	);

	/// <summary>Stable prefab hash for <c>CartridgeMedical</c>.</summary>
	public static int PrefabHash => Registrar.PrefabHash;

	/// <summary>Returns <c>true</c> if <paramref name="cartridge"/> is an instance of <c>CartridgeMedical</c>.</summary>
	public static bool IsMedicalCartridge(Cartridge cartridge) =>
		cartridge != null && cartridge.PrefabHash == PrefabHash;

	/// <summary>Registers <c>CartridgeMedical</c> once vanilla prefabs are available.</summary>
	public static void EnsureRegistered() => Registrar.Register();

	/// <summary>Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/>.</summary>
	public static void SyncThumbnail() => Registrar.SyncThumbnail();

	/// <summary>Clears cached thumbnail references on <see cref="Assets.Scripts.Objects.Prefab.Clear"/> or shutdown.</summary>
	public static void Reset() => Registrar.Reset();
}
