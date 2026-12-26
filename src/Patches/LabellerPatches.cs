// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Tools;
using HarmonyLib;
using Stationeers.UiKit;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Attaches <see cref="LabellerScreenController"/> to handheld <see cref="Labeller"/> instances
/// and intercepts <see cref="Labeller.Rename"/> and <see cref="Labeller.Set"/> for inline
/// monochrome LCD editing (yielding to Signage's custom visual pickers when installed).
/// </summary>
[HarmonyPatch]
internal static class LabellerPatches {
	/// <summary>Attaches <see cref="LabellerScreenController"/> whenever a handheld Labeller refreshes its animation state.</summary>
	[HarmonyPatch(typeof(Labeller), "RefreshAnimState")]
	[HarmonyPostfix]
	private static void LabellerRefreshAnimStatePostfix(Labeller __instance) {
		if (GameManager.IsBatchMode || __instance == null) {
			return;
		}
		LabellerScreenController.EnsureAttached(__instance);
	}

	/// <summary>Intercepts Labeller rename actions for inline monochrome LCD editing, yielding to Signage pickers.</summary>
	[HarmonyPatch(typeof(Labeller), nameof(Labeller.Rename))]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.High)]
	private static bool LabellerRenamePrefix(Labeller __instance, Thing thing) {
		if (!CanInterceptLabeller(__instance) || thing == null) {
			return true;
		}
		if (ModalWindowBase.IsAnyModalOpen || SignageCompat.IsPickerOpenOrRecentlyClosed()) {
			return false;
		}

		SignageLabellerTarget signageTarget = SignageCompat.ClassifyTarget(thing);
		if (signageTarget == SignageLabellerTarget.CustomPicker) {
			// Yield to Signage's SignPickerUI / PicturePickerUI / DoorLabelUI, and show SIGN LINK / IMG LINK on the LCD.
			LabellerScreenController.EnsureAttached(__instance)?.NotifyExternalLink(thing);
			return true;
		}

		LabellerScreenController controller = LabellerScreenController.EnsureAttached(__instance);
		if (controller == null) {
			return true;
		}

		controller.BeginRename(thing, isPlainSignageSign: signageTarget == SignageLabellerTarget.PlainTextSign);
		return false;
	}

	/// <summary>Intercepts Labeller numeric value edits for inline monochrome LCD editing.</summary>
	[HarmonyPatch(typeof(Labeller), nameof(Labeller.Set))]
	[HarmonyPrefix]
	private static bool LabellerSetPrefix(Labeller __instance, ISetable setable, LogicType logicType) {
		if (!CanInterceptLabeller(__instance) || setable == null) {
			return true;
		}
		if (ModalWindowBase.IsAnyModalOpen || SignageCompat.IsPickerOpenOrRecentlyClosed()) {
			return false;
		}

		LabellerScreenController controller = LabellerScreenController.EnsureAttached(__instance);
		if (controller == null) {
			return true;
		}

		controller.BeginSetValue(setable, logicType);
		return false;
	}

	/// <summary>Returns whether the diegetic Labeller screen is active and the local player has authority over <paramref name="labeller"/>.</summary>
	private static bool CanInterceptLabeller(Labeller labeller) {
		return !GameManager.IsBatchMode
			&& DiegeticsConfig.IsDiegeticLabellerScreenEnabled
			&& labeller != null
			&& labeller.ParentSlot?.Parent != null
			&& labeller.ParentSlot.Parent.HasAuthority;
	}
}
