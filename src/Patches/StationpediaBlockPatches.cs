// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Optionally suppresses the 2D F1 <see cref="Stationpedia"/> modal outside tutorials when
/// <see cref="DiegeticsConfig.BlockVanillaStationpedia"/> is enabled.
/// </summary>
internal static class StationpediaBlockPatches {
	/// <summary>
	/// Returns <c>true</c> when the 2D Stationpedia window should be suppressed.
	/// </summary>
	private static bool ShouldBlock() {
		return !GameManager.IsBatchMode
			&& DiegeticsConfig.BlockVanillaStationpedia != null
			&& DiegeticsConfig.BlockVanillaStationpedia.Value
			&& !GameManager.IsTutorial
			&& !GameManager.IsNewTutorial;
	}

	/// <summary>
	/// Blocks <see cref="Stationpedia.Open"/> when tablet-only mode is active.
	/// </summary>
	[HarmonyPatch(typeof(Stationpedia), nameof(Stationpedia.Open))]
	private static class StationpediaOpenPatch {
		/// <summary>
		/// Skips opening the 2D Stationpedia window when blocked.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix() => !ShouldBlock();
	}

	/// <summary>
	/// Blocks <see cref="Stationpedia.Toggle"/> from opening the 2D window when tablet-only mode is active,
	/// while still allowing an already-open window to be closed.
	/// </summary>
	[HarmonyPatch(typeof(Stationpedia), nameof(Stationpedia.Toggle))]
	private static class StationpediaTogglePatch {
		/// <summary>
		/// Skips toggling the 2D Stationpedia window open when blocked.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix() => !ShouldBlock() || Stationpedia.IsOpen;
	}

	/// <summary>
	/// Blocks <see cref="Stationpedia.OpenAt(Thing)"/> when tablet-only mode is active.
	/// </summary>
	[HarmonyPatch(typeof(Stationpedia), nameof(Stationpedia.OpenAt), typeof(Thing))]
	private static class StationpediaOpenAtThingPatch {
		/// <summary>
		/// Skips opening a thing page in the 2D Stationpedia window when blocked.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix() => !ShouldBlock();
	}

	/// <summary>
	/// Blocks <see cref="Stationpedia.OpenAt(string, bool)"/> when tablet-only mode is active.
	/// </summary>
	[HarmonyPatch(typeof(Stationpedia), nameof(Stationpedia.OpenAt), typeof(string), typeof(bool))]
	private static class StationpediaOpenAtKeyPatch {
		/// <summary>
		/// Skips opening a keyed page in the 2D Stationpedia window when blocked.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix() => !ShouldBlock();
	}
}
