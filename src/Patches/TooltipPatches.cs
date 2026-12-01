// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.UI;
using DelightfulDiegetics.HUD;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Hooks <see cref="Tooltip"/> display methods so crosshair centring and subtle tinting run
/// synchronously before the tooltip's first rendered frame.
/// </summary>
internal static class TooltipPatches {
	/// <summary>
	/// Postfixes <see cref="Tooltip.HandleToolTipDisplay"/> to centre and style the hover tooltip immediately.
	/// </summary>
	[HarmonyPatch(typeof(Tooltip), nameof(Tooltip.HandleToolTipDisplay))]
	private static class HandleToolTipDisplayPatch {
		/// <summary>
		/// Applies crosshair tooltip positioning and colours right after vanilla sets visibility and offset.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Tooltip __instance) {
			if (GameManager.IsBatchMode) return;
			DiegeticHudController.OnTooltipUpdated(__instance);
		}
	}

	/// <summary>
	/// Postfixes <see cref="Tooltip.DrawTooltip"/> so anchor updates cannot snap the tooltip off-centre.
	/// </summary>
	[HarmonyPatch(typeof(Tooltip), nameof(Tooltip.DrawTooltip))]
	private static class DrawTooltipPatch {
		/// <summary>
		/// Re-applies crosshair tooltip positioning and colours right after vanilla draws the tooltip.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Tooltip __instance) {
			if (GameManager.IsBatchMode) return;
			DiegeticHudController.OnTooltipUpdated(__instance);
		}
	}
}
