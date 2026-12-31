// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Boards;
using Stationeers.PrefabKit;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>CircuitboardGasDisplay</c> to register <c>CircuitboardStationpedia</c>
/// with an orange solder-mask tint and an alpha-cropped 3D thumbnail.
/// </summary>
internal static class StationpediaCircuitboardPrefabBuilder {
	public const string PrefabName = "CircuitboardStationpedia";
	public const string DisplayName = "Circuitboard (Stationpedia)";

	private static readonly ClonePrefabRegistrar<Circuitboard> Registrar = new(
		sourceName: "CircuitboardGasDisplay",
		prefabName: PrefabName,
		displayName: DisplayName,
		description: "Displays the in-game Stationpedia reference inside a Console.",
		accentHue: 0.062f,
		thumbnailName: "CircuitboardStationpedia_Thumb"
	);

	static StationpediaCircuitboardPrefabBuilder() {
		StandaloneCircuitboardHelper.Register(PrefabName, blockConfigMode: true);
	}

	/// <summary>Thread-safe check identifying <c>CircuitboardStationpedia</c> instances without calling Unity APIs.</summary>
	public static bool IsStationpediaBoard(Motherboard board) =>
		!ReferenceEquals(board, null) && string.Equals(board.PrefabName, PrefabName, StringComparison.Ordinal);

	/// <summary>Registers <c>CircuitboardStationpedia</c> once vanilla prefabs are available.</summary>
	public static void EnsureRegistered() {
		StandaloneCircuitboardHelper.Register(PrefabName, blockConfigMode: true);
		Registrar.Register();
	}

	/// <summary>Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/>.</summary>
	public static void SyncThumbnail() => Registrar.SyncThumbnail();

	/// <summary>Clears cached thumbnail references on <see cref="Assets.Scripts.Objects.Prefab.Clear"/>.</summary>
	public static void Reset() {
		Registrar.Reset();
		StationpediaBoardAdapter.ResetAssets();
	}
}
