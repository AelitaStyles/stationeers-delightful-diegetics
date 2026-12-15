// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using DelightfulDiegetics.Tools;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Attaches <see cref="LaptopInspectController"/> to <see cref="Laptop"/> instances when rendered,
/// picked up into a slot, or populated with a motherboard.
/// </summary>
[HarmonyPatch]
internal static class LaptopPatches {
	[HarmonyPatch(typeof(Laptop), nameof(Laptop.OnStartRender))]
	[HarmonyPatch(typeof(Laptop), nameof(Laptop.OnEnterInventory))]
	[HarmonyPatch(typeof(Laptop), nameof(Laptop.OnChildEnterInventory))]
	[HarmonyPostfix]
	/// <summary>Attaches <see cref="LaptopInspectController"/> to every spawned <see cref="Laptop"/>.</summary>
	private static void EnsureLaptopInspectAttachedPostfix(Laptop __instance) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance == null) {
			return;
		}
		LaptopInspectController.EnsureAttached(__instance);
	}
}
