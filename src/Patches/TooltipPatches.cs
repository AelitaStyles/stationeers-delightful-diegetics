// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI;
using DelightfulDiegetics.Hud;
using HarmonyLib;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Hooks <see cref="Tooltip"/> display methods so crosshair centring, subtle tinting, and
/// screw-terminal current-selection lines run synchronously before the tooltip's first rendered frame.
/// </summary>
internal static class TooltipPatches {
	/// <summary>
	/// Postfixes <see cref="Tooltip.SetValuesForInteractable"/> so screw and logic-config terminals
	/// still surface their currently selected item when <c>FullToolTipHotKeys</c> is hidden.
	/// </summary>
	[HarmonyPatch(typeof(Tooltip), nameof(Tooltip.SetValuesForInteractable))]
	private static class SetValuesForInteractablePatch {
		/// <summary>
		/// Prepends the current screw-terminal selection to <see cref="PassiveTooltip.State"/>.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(ref PassiveTooltip tooltip, Thing CursorThing, Interactable interactable) {
			if (GameManager.IsBatchMode) return;
			bool isTutorial = GameManager.IsTutorial || GameManager.IsNewTutorial;
			if (!DiegeticHudController.ShouldEnableSubtleTooltip(isTutorial)) return;
			if (!IsScrewConfigInteractable(CursorThing, interactable, in tooltip)) return;

			tooltip.State = ScrewTooltipFormatting.PrependCurrentSelection(
				tooltip.Title,
				tooltip.Action,
				tooltip.State
			);
		}

		private static bool IsScrewConfigInteractable(
			Thing cursorThing,
			Interactable interactable,
			in PassiveTooltip tooltip
		) {
			if (cursorThing == null || interactable == null || !IsScrewAction(interactable.Action)) {
				return false;
			}
			if (cursorThing is LogicUnitBase && cursorThing is not LogicMemory && cursorThing is not LogicDial) {
				return true;
			}
			return HasScrewTooltipCue(in tooltip);
		}

		private static bool IsScrewAction(InteractableType action) =>
			action == InteractableType.Mode
			|| (action >= InteractableType.Button1 && action <= InteractableType.Button5)
			|| (action >= InteractableType.Button6 && action <= InteractableType.Button17);

		private static bool HasScrewTooltipCue(in PassiveTooltip tooltip) {
			string prevHint = InterfaceStrings.HoldForPreviousObject;
			if (!string.IsNullOrEmpty(prevHint)
				&& !string.IsNullOrEmpty(tooltip.Extended)
				&& tooltip.Extended.IndexOf(prevHint, StringComparison.Ordinal) >= 0) {
				return true;
			}
			string reqScrew = GameStrings.RequiresScrewdriver.AsString();
			return !string.IsNullOrEmpty(reqScrew)
				&& !string.IsNullOrEmpty(tooltip.State)
				&& tooltip.State.IndexOf(reqScrew, StringComparison.Ordinal) >= 0;
		}
	}

	/// <summary>
	/// Postfixes <see cref="Pipe.GetExtendedText"/> so plain pipe pieces (<see cref="Piping"/>) do not
	/// display redundant <c>Input</c>/<c>Output</c> labels when adjacent to single-input/single-output
	/// devices, while keeping pipe warnings, machine connection port tooltips, and multi-port device
	/// hints (such as Gas Mixers, Filtration, and Air Conditioners) intact.
	/// </summary>
	[HarmonyPatch(typeof(Pipe), nameof(Pipe.GetExtendedText))]
	private static class PipeExtendedTextPatch {
		/// <summary>
		/// Strips a trailing vanilla connection label from plain <see cref="Piping"/> pieces unless
		/// connected to a multi-port <see cref="DeviceInputOutput"/>.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Pipe __instance, StringBuilder __result) {
			if (GameManager.IsBatchMode
				|| GameManager.IsTutorial
				|| GameManager.IsNewTutorial
				|| __instance is not Piping
				|| __result == null
				|| __result.Length == 0
				|| IsConnectedToMultiPortDevice(__instance)) {
				return;
			}

			string[] labels = {
				InterfaceStrings.ConnectionInput,
				InterfaceStrings.ConnectionOutput,
				InterfaceStrings.ConnectionInput2,
				InterfaceStrings.ConnectionOutput2
			};
			ScrewTooltipFormatting.StripTrailingMatchingLine(__result, labels);
		}

		private static bool IsConnectedToMultiPortDevice(Pipe pipe) {
			if (pipe.OpenEnds == null) {
				return false;
			}
			for (int i = 0; i < pipe.OpenEnds.Count; i++) {
				if (pipe.OpenEnds[i].GetDevice(connected: false) is DeviceInputOutput dev
					&& (HasAssignedConnection(dev.InputConnection2) || HasAssignedConnection(dev.OutputConnection2))) {
					return true;
				}
			}
			return false;
		}

		private static bool HasAssignedConnection(Connection conn) => conn != null && conn.Transform != null;
	}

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
