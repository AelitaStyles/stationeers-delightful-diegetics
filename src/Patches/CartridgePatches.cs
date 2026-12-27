// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Prefabs;
using HarmonyLib;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Suppresses cloned <see cref="ConfigCartridge"/> behaviour on <c>CartridgeStationpedia</c> and
/// <c>CartridgeMedical</c>, and routes scan, scroll, update, and tablet mount callbacks to
/// <see cref="StationpediaCartridgeBehaviour"/> and <see cref="CartridgeScreenHost"/>.
/// </summary>
internal static class CartridgePatches {
	/// <summary>
	/// Skips <see cref="ConfigCartridge.OnMainTick"/> for custom cloned cartridges.
	/// </summary>
	[HarmonyPatch(typeof(ConfigCartridge), nameof(ConfigCartridge.OnMainTick))]
	private static class ConfigCartridgeMainTickPatch {
		/// <summary>
		/// Returns <c>false</c> to suppress the vanilla tick on custom cloned cartridges.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(ConfigCartridge __instance) {
			return !StationpediaCartridgeBehaviour.TryGet(__instance, out _)
				&& !MedicalCartridgePrefabBuilder.IsMedicalCartridge(__instance)
				&& !LinkCartridgePrefabBuilder.IsLinkCartridge(__instance);
		}
	}

	/// <summary>
	/// Skips <see cref="ConfigCartridge.OnScreenUpdate"/> for custom cloned cartridges.
	/// </summary>
	[HarmonyPatch(typeof(ConfigCartridge), nameof(ConfigCartridge.OnScreenUpdate))]
	private static class ConfigCartridgeScreenUpdatePatch {
		/// <summary>
		/// Returns <c>false</c> to suppress the vanilla screen update on custom cloned cartridges.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(ConfigCartridge __instance) {
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out _)) {
				return false;
			}
			if (MedicalCartridgePrefabBuilder.IsMedicalCartridge(__instance)
				|| LinkCartridgePrefabBuilder.IsLinkCartridge(__instance)) {
				if (!GameManager.IsBatchMode
					&& GameManager.IsMainThread
					&& __instance != null
					&& __instance.Tablet != null
					&& !CartridgeScreenHost.TryGet(__instance, out _)) {
					CartridgeScreenHost.EnsureAttached(__instance);
				}
				return false;
			}
			return !CartridgeScreenHost.IsOverlayActiveOrAttach(__instance);
		}
	}

	/// <summary>
	/// Skips vanilla <see cref="NetworkAnalyser.OnPreScreenUpdate"/> string concatenation when
	/// our UIKit overlay is active, keeping only <c>_scannedNetwork</c> up to date.
	/// </summary>
	[HarmonyPatch(typeof(NetworkAnalyser), nameof(NetworkAnalyser.OnPreScreenUpdate))]
	private static class NetworkAnalyserPreScreenUpdatePatch {
		/// <summary>Updates <c>_scannedNetwork</c> without building the unused vanilla rich-text device dump.</summary>
		[HarmonyPrefix]
		private static bool Prefix(NetworkAnalyser __instance) {
			if (GameManager.IsBatchMode || ReferenceEquals(__instance, null)) {
				return true;
			}
			if (!CartridgeScreenHost.TryGet(__instance, out CartridgeScreenHost host)
				|| ReferenceEquals(host, null)
				|| !host.IsOverlayActive) {
				return true;
			}
			if (__instance._isActiveHand) {
				Tablet tablet = __instance.Tablet;
				__instance._scannedNetwork = !ReferenceEquals(tablet, null) && ReferenceEquals(tablet.Cartridge, __instance)
					? __instance.GetScannedNetwork()
					: null;
			}
			return false;
		}
	}

	/// <summary>
	/// Skips hidden vanilla <see cref="NetworkAnalyser.OnScreenUpdate"/> TMP layout rebuilds while our overlay is active.
	/// </summary>
	[HarmonyPatch(typeof(NetworkAnalyser), nameof(NetworkAnalyser.OnScreenUpdate))]
	private static class NetworkAnalyserScreenUpdatePatch {
		/// <summary>Returns <c>false</c> when our UIKit overlay handles rendering.</summary>
		[HarmonyPrefix]
		private static bool Prefix(NetworkAnalyser __instance) =>
			!CartridgeScreenHost.IsOverlayActiveOrAttach(__instance);
	}

	/// <summary>
	/// Skips hidden vanilla <see cref="AtmosAnalyser.OnScreenUpdate"/> (<c>PrepareText</c>, per-gas
	/// async symbol updates, and <c>MoleGrid</c> layout rebuilds) while our overlay is active.
	/// </summary>
	[HarmonyPatch(typeof(AtmosAnalyser), nameof(AtmosAnalyser.OnScreenUpdate))]
	private static class AtmosAnalyserScreenUpdatePatch {
		/// <summary>Returns <c>false</c> when our UIKit overlay handles rendering.</summary>
		[HarmonyPrefix]
		private static bool Prefix(AtmosAnalyser __instance) =>
			!CartridgeScreenHost.IsOverlayActiveOrAttach(__instance);
	}

	/// <summary>
	/// Overrides the secondary name shown in tablet UI for custom cloned cartridges.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.GetSecondaryNameText))]
	private static class CartridgeSecondaryNamePatch {
		/// <summary>
		/// Sets the secondary label for Stationpedia and Medical cartridges.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Cartridge __instance, ref string __result) {
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out _)) {
				__result = "Stationpedia";
			} else if (MedicalCartridgePrefabBuilder.IsMedicalCartridge(__instance)) {
				__result = "Medical";
			} else if (LinkCartridgePrefabBuilder.IsLinkCartridge(__instance)) {
				__result = "Link";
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
			} else if (LinkCartridgePrefabBuilder.IsLinkCartridge(__instance)) {
				__result = 0.25f;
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
			} else if (LinkCartridgePrefabBuilder.IsLinkCartridge(__instance)) {
				__result = "Pin Link";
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
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out StationpediaCartridgeBehaviour behaviour)) {
				behaviour.HandleScannedThing(thing);
				return false;
			}
			if (LinkCartridgePrefabBuilder.IsLinkCartridge(__instance)
				&& CartridgeScreenHost.TryGet(__instance, out CartridgeScreenHost host)) {
				host.HandleScannedThing(thing);
				return false;
			}
			return true;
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
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out StationpediaCartridgeBehaviour behaviour)) {
				if (scrollDelta != Vector2.zero) {
					behaviour.HandleScroll(scrollDelta);
				}
				return false;
			}
			if (CartridgeScreenHost.TryGet(__instance, out CartridgeScreenHost host) && host.HandleScroll(scrollDelta)) {
				return false;
			}
			return true;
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
				return;
			}
			CartridgeScreenHost.EnsureAttached(__instance);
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
				return;
			}
			CartridgeScreenHost.NotifyRemoved(__instance);
		}
	}

	/// <summary>
	/// Lazily attaches utility cartridge overlays when <see cref="Cartridge.OnScreenUpdate"/> runs
	/// without bypassing <see cref="CartridgeScreenAdapter.RefreshInterval"/>.
	/// </summary>
	[HarmonyPatch(typeof(Cartridge), nameof(Cartridge.OnScreenUpdate))]
	private static class CartridgeScreenUpdatePatch {
		/// <summary>Attaches a missing utility cartridge host on the main thread.</summary>
		[HarmonyPostfix]
		private static void Postfix(Cartridge __instance) {
			if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance == null) {
				return;
			}
			if (StationpediaCartridgeBehaviour.TryGet(__instance, out _)) {
				return;
			}
			if (!CartridgeScreenHost.TryGet(__instance, out _) && __instance.Tablet != null) {
				CartridgeScreenHost.EnsureAttached(__instance);
			}
		}
	}
}
