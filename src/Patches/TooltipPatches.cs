// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.UI;
using DelightfulDiegetics.HUD;
using HarmonyLib;
using UnityEngine;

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

	/// <summary>
	/// Prefixes <see cref="Tooltip.UpdateOpacity"/> so applying opacity settings while the tooltip
	/// is hidden (such as during world load) does not leave an empty tooltip background box on screen.
	/// </summary>
	[HarmonyPatch(typeof(Tooltip), nameof(Tooltip.UpdateOpacity))]
	private static class UpdateOpacityPatch {
		/// <summary>
		/// Suppresses opaque alpha writes to <see cref="Tooltip.TooltipBackground"/> while hidden.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(Tooltip __instance) {
			if (GameManager.IsBatchMode || __instance == null) return true;

			bool visible = (__instance.UiComponentRenderer == null || __instance.UiComponentRenderer.IsVisible)
				&& (__instance.FullToolTipPanel == null || __instance.FullToolTipPanel.IsVisible);
			if (visible) return true;

			if (__instance.TooltipBackground != null && __instance.TooltipBackground.color.a > 0.001f) {
				Color col = __instance.TooltipBackground.color;
				col.a = 0f;
				__instance.TooltipBackground.color = col;
			}
			return false;
		}
	}
}
