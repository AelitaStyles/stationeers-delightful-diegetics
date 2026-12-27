// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using HarmonyLib;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Optional soft-compatibility bridge enabling <see cref="Labeller.Set"/> on Modular Consoles
/// Reloaded numerical inputs (<c>StructureConsoleSlider</c>, <c>StructureConsoleThrottle</c>,
/// <c>StructureConsoleNumpad</c>, and <c>StructureConsoleDial</c> setting controls).
/// Modular Consoles defines those control colliders with <c>isTrigger = false</c>, which causes
/// vanilla <c>InventoryManager.CanAttackWith</c> to shadow <c>InteractWith</c> with
/// <c>Device.AttackWith</c> (<c>Rename</c>); yielding from <c>AttackWith</c> when aiming a Labeller
/// at the control collider lets <c>InteractWith</c> handle numeric entry while keeping body rename
/// and Screwdriver relocation intact.
/// </summary>
internal static class ModularConsoleLabellerCompat {
	private const string DraggableTypeName = "modularconsolemod.StructureConsoleDraggable";
	private const string NumpadTypeName = "modularconsolemod.StructureConsoleNumpad";
	private const string DialTypeName = "modularconsolemod.StructureConsoleDial";

	private static readonly Type[] InteractWithParams = { typeof(Interactable), typeof(Interaction), typeof(bool) };
	private static readonly Type[] AttackWithParams = { typeof(Attack), typeof(bool) };

	private static readonly AssemblyProbe Probe = new();
	private static bool _patched;

	/// <summary>Installs Harmony prefixes on Modular Consoles numerical inputs once its assembly is loaded.</summary>
	internal static void TryPatch(Harmony harmony) {
		if (_patched || harmony == null || !Probe.ShouldProbe()) {
			return;
		}

		SoftModCompat.TryFindType(DraggableTypeName, out Type draggableType);
		SoftModCompat.TryFindType(NumpadTypeName, out Type numpadType);
		SoftModCompat.TryFindType(DialTypeName, out Type dialType);
		if (draggableType == null && numpadType == null && dialType == null) {
			return;
		}

		_patched = true;
		PatchMethod(harmony, draggableType, "AttackWith", AttackWithParams, nameof(DraggableAttackWithPrefix));
		PatchMethod(harmony, draggableType, "InteractWith", InteractWithParams, nameof(DraggableInteractWithPrefix));
		PatchMethod(harmony, numpadType, "AttackWith", AttackWithParams, nameof(NumpadAttackWithPrefix));
		PatchMethod(harmony, numpadType, "InteractWith", InteractWithParams, nameof(NumpadInteractWithPrefix));
		PatchMethod(harmony, dialType, "AttackWith", AttackWithParams, nameof(DialAttackWithPrefix));

		DelightfulDiegeticsPlugin.Log?.LogInfo("Modular Consoles Reloaded detected: enabled Labeller numeric input support.");
	}

	/// <summary>Resets patch tracking on plugin teardown.</summary>
	internal static void Reset() {
		_patched = false;
		Probe.Reset();
	}

	private static void PatchMethod(Harmony harmony, Type targetType, string methodName, Type[] parameters, string prefixName) {
		if (targetType == null) return;
		MethodInfo target = AccessTools.DeclaredMethod(targetType, methodName, parameters);
		if (target == null) return;

		SoftModCompat.TryPatch(
			harmony,
			typeof(ModularConsoleLabellerCompat),
			target,
			prefix: prefixName,
			logWarning: msg => DelightfulDiegeticsPlugin.Log?.LogWarning(msg)
		);
	}

	private static bool DraggableAttackWithPrefix(
		Thing __instance,
		Attack attack,
		ref Thing.DelayedActionInstance __result
	) {
#pragma warning disable Harmony003
		return HandleControlAttack(__instance, attack, IsDraggableAction, ref __result);
#pragma warning restore Harmony003
	}

	private static bool NumpadAttackWithPrefix(
		Thing __instance,
		Attack attack,
		ref Thing.DelayedActionInstance __result
	) {
#pragma warning disable Harmony003
		return HandleControlAttack(__instance, attack, IsNumpadButton, ref __result);
#pragma warning restore Harmony003
	}

	private static bool DialAttackWithPrefix(
		Thing __instance,
		Attack attack,
		ref Thing.DelayedActionInstance __result
	) {
#pragma warning disable Harmony003
		return HandleControlAttack(__instance, attack, IsDialSettingAction, ref __result);
#pragma warning restore Harmony003
	}

	private static bool HandleControlAttack(
		Thing instance,
		Attack attack,
		Func<InteractableType, bool> matchAction,
		ref Thing.DelayedActionInstance result
	) {
		if (instance == null || attack.SourceItem is not Labeller || attack.TargetCollider == null) {
			return true;
		}
		Interactable interactable = instance.GetInteractable(attack.TargetCollider);
		if (interactable == null || !matchAction(interactable.Action)) {
			return true;
		}

		// Yield from Device.AttackWith (Rename) so InventoryManager routes this collider to InteractWith (Set).
		result = null;
		return false;
	}

	private static bool DraggableInteractWithPrefix(
		ISetable __instance,
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (interactable == null || !IsDraggableAction(interactable.Action)) {
			return true;
		}
#pragma warning disable Harmony003
		return TryHandleLabellerSet(__instance, interaction, doAction, ref __result);
#pragma warning restore Harmony003
	}

	private static bool NumpadInteractWithPrefix(
		ISetable __instance,
		Interactable target,
		Interaction interaction,
		bool performAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (target == null || !IsNumpadButton(target.Action)) {
			return true;
		}
#pragma warning disable Harmony003
		return TryHandleLabellerSet(__instance, interaction, performAction, ref __result);
#pragma warning restore Harmony003
	}

	private static bool TryHandleLabellerSet(
		ISetable setable,
		Interaction interaction,
		bool doAction,
		ref Thing.DelayedActionInstance result
	) {
		if (setable == null || interaction.SourceSlot?.Get() is not Labeller labeller) {
			return true;
		}

		Thing.DelayedActionInstance action = new() {
			Duration = 0f,
			ActionMessage = ActionStrings.Set
		};
		action.AppendStateMessage(GameStrings.DeviceManualInputWindow);

		if (!labeller.OnOff) {
			result = action.Fail(GameStrings.DeviceNotOn);
			return false;
		}
		if (!labeller.IsOperable) {
			result = action.Fail(GameStrings.DeviceNoPower);
			return false;
		}
		if (doAction) {
			labeller.Set(setable, LogicType.Setting);
		}
		result = action.Succeed();
		return false;
	}

	private static bool IsDraggableAction(InteractableType action) => action == InteractableType.Activate;

	private static bool IsDialSettingAction(InteractableType action) =>
		action is InteractableType.Button3 or InteractableType.Button4;

	private static bool IsNumpadButton(InteractableType action) =>
		(action >= InteractableType.Button1 && action <= InteractableType.Button5)
		|| (action >= InteractableType.Button6 && action <= InteractableType.Button11);
}
