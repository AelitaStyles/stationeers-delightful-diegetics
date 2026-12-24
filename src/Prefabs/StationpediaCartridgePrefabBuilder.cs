// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Cartridges;
using Stationeers.PrefabKit;
using UnityEngine;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>CartridgeConfiguration</c> to register <c>CartridgeStationpedia</c>
/// with an orange solder-mask tint and an alpha-cropped 3D thumbnail.
/// </summary>
internal static class StationpediaCartridgePrefabBuilder {
	public const string StationpediaCartridgeName = "CartridgeStationpedia";
	public const string StationpediaCartridgeDisplayName = "Cartridge (Stationpedia)";

	private const string SourceCartridgeName = "CartridgeConfiguration";
	private const float TargetAccentHue = 0.062f; // Rich orange PCB solder-mask

	private static readonly int StationpediaCartridgeHash = Animator.StringToHash(StationpediaCartridgeName);
	private static Sprite _generatedThumbnail;

	/// <summary>
	/// Registers <c>CartridgeStationpedia</c> once vanilla prefabs are available.
	/// Safe to call repeatedly before or after <see cref="Assets.Scripts.UI.InputPrefabs.PopulateList"/>.
	/// </summary>
	public static void EnsureRegistered() {
		Cartridge existing = Prefab.Find<Cartridge>(StationpediaCartridgeName);
		if (existing != null) {
			PrefabCloneHelper.EnsureInputPrefabsEntry(existing, _generatedThumbnail);
			return;
		}

		PrefabLocalization.RegisterThing(
			StationpediaCartridgeHash,
			StationpediaCartridgeDisplayName,
			"Provides in-world Stationpedia reference browsing on a Tablet."
		);

		PrefabCloneHelper.CloneAndRegister<Cartridge>(
			SourceCartridgeName,
			StationpediaCartridgeName,
			StationpediaCartridgeHash,
			StationpediaCartridgeDisplayName,
			TargetAccentHue,
			"CartridgeStationpedia_Thumb",
			out _generatedThumbnail,
			c => c.gameObject.AddComponent<StationpediaCartridgeBehaviour>()
		);
	}

	/// <summary>
	/// Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/> if already populated.
	/// </summary>
	public static void SyncThumbnail() {
		PrefabCloneHelper.SyncThumbnail(StationpediaCartridgeHash, _generatedThumbnail);
	}

	/// <summary>
	/// Clears cached thumbnail references on <see cref="Prefab.Clear"/>.
	/// </summary>
	public static void Reset() {
		_generatedThumbnail = null;
	}
}
