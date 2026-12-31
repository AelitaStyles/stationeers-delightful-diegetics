// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Cartridges;
using Stationeers.PrefabKit;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>CartridgeConfiguration</c> to register <c>CartridgeStationpedia</c>
/// with an orange solder-mask tint and an alpha-cropped 3D thumbnail.
/// </summary>
internal static class StationpediaCartridgePrefabBuilder {
	public const string StationpediaCartridgeName = "CartridgeStationpedia";
	public const string StationpediaCartridgeDisplayName = "Cartridge (Stationpedia)";

	private static readonly ClonePrefabRegistrar<Cartridge> Registrar = new(
		sourceName: "CartridgeConfiguration",
		prefabName: StationpediaCartridgeName,
		displayName: StationpediaCartridgeDisplayName,
		description: "Provides in-world Stationpedia reference browsing on a Tablet.",
		accentHue: 0.062f,
		thumbnailName: "CartridgeStationpedia_Thumb",
		configure: static c => c.gameObject.AddComponent<StationpediaCartridgeBehaviour>()
	);

	/// <summary>Registers <c>CartridgeStationpedia</c> once vanilla prefabs are available.</summary>
	public static void EnsureRegistered() => Registrar.Register();

	/// <summary>Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/>.</summary>
	public static void SyncThumbnail() => Registrar.SyncThumbnail();

	/// <summary>Clears cached thumbnail references on <see cref="Assets.Scripts.Objects.Prefab.Clear"/>.</summary>
	public static void Reset() => Registrar.Reset();
}
