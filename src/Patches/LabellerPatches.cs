// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Tools;
using HarmonyLib;
using Stationeers.ScreenKit;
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

	/// <summary>Intercepts Labeller rename actions for inline monochrome LCD editing, yielding to Signage and higher-priority patches.</summary>
	[HarmonyPatch(typeof(Labeller), nameof(Labeller.Rename))]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.Low)]
	private static bool LabellerRenamePrefix(Labeller __instance, Thing thing, bool __runOriginal) {
		if (!CanInterceptLabeller(__instance) || thing == null) {
			return __runOriginal;
		}
		if (TryYieldToExternalRename(__instance, thing, __runOriginal)) {
			return false;
		}
		if (ModalWindowBase.IsAnyModalOpen || SignageCompat.IsPickerOpenOrRecentlyClosed()) {
			return false;
		}

		LabellerScreenController controller = LabellerScreenController.EnsureAttached(__instance);
		if (controller == null) {
			return true;
		}

		controller.BeginRename(thing);
		return false;
	}

	/// <summary>Intercepts Labeller numeric value edits for inline monochrome LCD editing.</summary>
	[HarmonyPatch(typeof(Labeller), nameof(Labeller.Set))]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.Low)]
	private static bool LabellerSetPrefix(Labeller __instance, ISetable setable, LogicType logicType, bool __runOriginal) {
		if (!__runOriginal) {
			return false;
		}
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

	/// <summary>Yields to Signage or any higher-priority rename prefix, updating the idle LCD link state when Signage owns <paramref name="thing"/>.</summary>
	private static bool TryYieldToExternalRename(Labeller labeller, Thing thing, bool runOriginal) {
		bool isSignageTarget = SignageCompat.HandlesLabellerRename(thing);
		if (isSignageTarget) {
			LabellerScreenController.EnsureAttached(labeller)?.NotifyExternalLink(thing);
			return true;
		}
		return !runOriginal;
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
