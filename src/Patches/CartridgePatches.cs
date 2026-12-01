// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Cartridges;
using HarmonyLib;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Suppresses cloned <see cref="ConfigCartridge"/> behaviour on <c>CartridgeStationpedia</c>
/// and routes scan, scroll, and tablet mount callbacks to <see cref="StationpediaCartridgeBehaviour"/>.
/// </summary>
internal static class CartridgePatches {
	/// <summary>
	/// Skips <see cref="ConfigCartridge.OnMainTick"/> for Stationpedia cartridges.
	/// </summary>
	[HarmonyPatch(typeof(ConfigCartridge), nameof(ConfigCartridge.OnMainTick))]
	private static class ConfigCartridgeMainTickPatch {
		/// <summary>
		/// Returns <c>false</c> to suppress the vanilla tick on Stationpedia cartridges.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(ConfigCartridge __instance) {
			return !StationpediaCartridgeBehaviour.TryGet(__instance, out _);
		}
	}

	/// <summary>
	/// Skips <see cref="ConfigCartridge.OnScreenUpdate"/> for Stationpedia cartridges.
	/// </summary>
	[HarmonyPatch(typeof(ConfigCartridge), nameof(ConfigCartridge.OnScreenUpdate))]
	private static class ConfigCartridgeScreenUpdatePatch {
		/// <summary>
		/// Returns <c>false</c> to suppress the vanilla screen update on Stationpedia cartridges.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(ConfigCartridge __instance) {
			return !StationpediaCartridgeBehaviour.TryGet(__instance, out _);
		}
	}

	/// <summary>
	/// Overrides the secondary name shown in tablet UI for Stationpedia cartridges.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.GetSecondaryNameText))]
	private static class CartridgeSecondaryNamePatch {
		/// <summary>
		/// Sets the secondary label to <c>Stationpedia</c> for Stationpedia cartridges.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Cartridge __instance, ref string __result) {
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out _)) {
				__result = "Stationpedia";
			}
		}
	}

	/// <summary>
	/// Shortens the scan duration when aiming a Tablet with a Stationpedia cartridge.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.ScanTime), MethodType.Getter)]
	private static class CartridgeScanTimePatch {
		/// <summary>
		/// Sets the scan duration to 0.35 seconds for Stationpedia cartridges.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Cartridge __instance, ref float __result) {
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out _)) {
				__result = 0.35f;
			}
		}
	}

	/// <summary>
	/// Overrides the tablet scan tooltip for Stationpedia cartridges.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.ScanActionText), MethodType.Getter)]
	private static class CartridgeScanActionTextPatch {
		/// <summary>
		/// Sets the scan prompt text to <c>Inspect in Stationpedia</c>.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Cartridge __instance, ref string __result) {
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out _)) {
				__result = "Inspect in Stationpedia";
			}
		}
	}

	/// <summary>
	/// Routes completed tablet scans to the Stationpedia cartridge UI.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.OnTabletScanned))]
	private static class CartridgeScannedPatch {
		/// <summary>
		/// Opens the scanned thing in Stationpedia and suppresses vanilla scan handling.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(Cartridge __instance, Thing thing) {
			if (!StationpediaCartridgeBehaviour.TryGet(__instance, out StationpediaCartridgeBehaviour behaviour)) {
				return true;
			}
			behaviour.HandleScannedThing(thing);
			return false;
		}
	}

	/// <summary>
	/// Routes tablet mouse-wheel scrolling to the Stationpedia reading pane.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.OnScroll))]
	private static class CartridgeScrollPatch {
		/// <summary>
		/// Forwards non-zero scroll deltas to the cartridge behaviour and suppresses vanilla scrolling.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(Cartridge __instance, Vector2 scrollDelta) {
			if (!StationpediaCartridgeBehaviour.TryGet(__instance, out StationpediaCartridgeBehaviour behaviour)) {
				return true;
			}
			if (scrollDelta != Vector2.zero) {
				behaviour.HandleScroll(scrollDelta);
			}
			return false;
		}
	}

	/// <summary>
	/// Notifies <see cref="StationpediaCartridgeBehaviour"/> when inserted into a Tablet.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.OnInsertedInTablet))]
	private static class CartridgeInsertedPatch {
		/// <summary>
		/// Refreshes canvas sharpness and viewport scaling on insertion.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Cartridge __instance) {
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out StationpediaCartridgeBehaviour behaviour)) {
				behaviour.OnInsertedInTablet();
			}
		}
	}

	/// <summary>
	/// Notifies <see cref="StationpediaCartridgeBehaviour"/> when removed from a Tablet.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.OnRemovedFromTablet))]
	private static class CartridgeRemovedPatch {
		/// <summary>
		/// Clears inspect state and disables the tablet raycaster on removal.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Cartridge __instance) {
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out StationpediaCartridgeBehaviour behaviour)) {
				behaviour.OnRemovedFromTablet();
			}
		}
	}
}
