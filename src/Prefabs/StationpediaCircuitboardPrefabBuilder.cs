// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Boards;
using Stationeers.PrefabKit;
using UnityEngine;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>CircuitboardGasDisplay</c> to register <c>CircuitboardStationpedia</c>
/// with an orange solder-mask tint and an alpha-cropped 3D thumbnail.
/// </summary>
internal static class StationpediaCircuitboardPrefabBuilder {
	public const string PrefabName = "CircuitboardStationpedia";
	public const string DisplayName = "Circuitboard (Stationpedia)";

	private const string SourceBoardName = "CircuitboardGasDisplay";
	private const float TargetAccentHue = 0.062f; // Matches CartridgeStationpedia orange PCB solder-mask

	private static readonly int PrefabHash = Animator.StringToHash(PrefabName);
	private static Sprite _generatedThumbnail;

	static StationpediaCircuitboardPrefabBuilder() {
		StandaloneCircuitboardHelper.Register(PrefabName, blockConfigMode: true);
	}

	/// <summary>
	/// Thread-safe check identifying <c>CircuitboardStationpedia</c> instances without calling Unity APIs.
	/// </summary>
	public static bool IsStationpediaBoard(Motherboard board) =>
		!ReferenceEquals(board, null) && string.Equals(board.PrefabName, PrefabName, StringComparison.Ordinal);

	/// <summary>
	/// Registers <c>CircuitboardStationpedia</c> once vanilla prefabs are available.
	/// Safe to call repeatedly before or after <see cref="Assets.Scripts.UI.InputPrefabs.PopulateList"/>.
	/// </summary>
	public static void EnsureRegistered() {
		StandaloneCircuitboardHelper.Register(PrefabName, blockConfigMode: true);
		Circuitboard existing = Prefab.Find<Circuitboard>(PrefabName);
		if (existing != null) {
			PrefabCloneHelper.EnsureInputPrefabsEntry(existing, _generatedThumbnail);
			return;
		}

		PrefabLocalization.RegisterThing(
			PrefabHash,
			DisplayName,
			"Displays the in-game Stationpedia reference inside a Console."
		);

		PrefabCloneHelper.CloneAndRegister<Circuitboard>(
			SourceBoardName,
			PrefabName,
			PrefabHash,
			DisplayName,
			TargetAccentHue,
			"CircuitboardStationpedia_Thumb",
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
		StationpediaBoardAdapter.ResetAssets();
	}
}
