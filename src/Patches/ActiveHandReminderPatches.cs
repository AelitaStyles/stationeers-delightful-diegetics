// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using DelightfulDiegetics.Hud;
using HarmonyLib;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Detects primary-click pickup attempts made while the local player's active hand is already occupied
/// and drives the first-person arm-heft reminder in <see cref="Human.LateUpdate"/>.
/// </summary>
[HarmonyPatch]
internal static class ActiveHandReminderPatches {
	/// <summary>
	/// Detects when the player clicks a loose world item or an occupied unlocked slot in <c>NormalMode</c>
	/// while holding a non-merging, non-attacking item in their active hand.
	/// </summary>
	[HarmonyPatch(typeof(InventoryManager), "NormalMode")]
	[HarmonyPrefix]
	private static void NormalModePrefix(InventoryManager __instance) {
		if (!ActiveHandReminderEvaluator.ShouldEvaluateClick(__instance)) {
			return;
		}
		ActiveHandReminderEvaluator.EvaluatePickupClick(__instance);
	}

	/// <summary>
	/// Applies the procedural 2-bone first-person arm heft after <see cref="Human.LateUpdate"/> finishes IK solving.
	/// </summary>
	[HarmonyPatch(typeof(Human), nameof(Human.LateUpdate))]
	[HarmonyPostfix]
	private static void HumanLateUpdatePostfix(Human __instance) {
		if (GameManager.IsBatchMode) {
			return;
		}
		ActiveHandReminderController.ApplyFirstPersonHandHeft(__instance);
	}
}

/// <summary>
/// Evaluates whether a primary mouse click in <c>NormalMode</c> represents a blocked pickup attempt
/// while the player's active hand is already occupied.
/// </summary>
internal static class ActiveHandReminderEvaluator {
	/// <summary>Checks global gameplay, config, and input preconditions for evaluating a click.</summary>
	public static bool ShouldEvaluateClick(InventoryManager manager) {
		if (GameManager.IsBatchMode || GameManager.GameState != GameState.Running || WorldManager.IsGamePaused) {
			return false;
		}
		if (InlineCommsInputController.IsTyping || !IsReminderEnabled()) {
			return false;
		}
		return manager != null
			&& InventoryManager.AllowMouseControl
			&& !MyGraphicsRaycaster.ShouldCast
			&& manager.ActionCoroutine == null
			&& KeyManager.GetMouseDown("Primary");
	}

	/// <summary>Inspects the held item and cursor target to decide whether to trigger the active-hand reminder.</summary>
	public static void EvaluatePickupClick(InventoryManager manager) {
		if (!TryGetOccupiedHandAndTarget(out Human human, out Slot activeSlot, out DynamicThing held, out Thing cursorThing)) {
			return;
		}

		Collider col = CursorManager.Instance != null ? CursorManager.Instance.CursorTargetCollider : null;
		if (HasValidToolAttack(manager, held, cursorThing, col)) {
			return;
		}

		Interactable interactable = cursorThing.GetInteractable(col);
		if (ShouldTriggerForWorldItem(interactable, cursorThing, held, activeSlot)
			|| ShouldTriggerForOccupiedSlot(interactable, cursorThing, human, activeSlot)) {
			ActiveHandReminderController.Trigger(human, activeSlot);
		}
	}

	/// <summary>Resolves the local human, occupied active hand slot, held item, and an external cursor target.</summary>
	private static bool TryGetOccupiedHandAndTarget(
		out Human human,
		out Slot activeSlot,
		out DynamicThing held,
		out Thing cursorThing
	) {
		human = InventoryManager.ParentHuman;
		activeSlot = InventoryManager.ActiveHandSlot;
		held = activeSlot?.Get();
		cursorThing = CursorManager.CursorThing;
		return human != null
			&& activeSlot != null
			&& held != null
			&& !IsActiveCableGun(held)
			&& cursorThing != null
			&& cursorThing.RootParent != human;
	}

	/// <summary>Returns whether the active-hand reminder feature is enabled in config.</summary>
	private static bool IsReminderEnabled() {
		return DiegeticsConfig.ActiveHandReminder == null || DiegeticsConfig.ActiveHandReminder.Value;
	}

	/// <summary>Returns whether the held item is a powered-on cable gun (whose primary click lays cable).</summary>
	private static bool IsActiveCableGun(DynamicThing held) => held is CableGun && held.OnOff;

	/// <summary>Returns whether the held tool has an enabled <c>AttackWith</c> action on <paramref name="cursorThing"/>.</summary>
	private static bool HasValidToolAttack(InventoryManager manager, DynamicThing held, Thing cursorThing, Collider col) {
		if (!manager.CanAttackWith(col) || manager.ActiveHand?.Slot == null || manager.InactiveHand?.Slot == null) {
			return false;
		}
		bool qtyMod = held is AuthoringTool && Input.GetKey(KeyMap.QuantityModifier);
		bool authorFlag = held is AuthoringTool && Input.GetKey(KeyCode.F);
		Attack attack = new(
			manager.ActiveHand.Slot,
			manager.InactiveHand.Slot,
			CursorManager.CursorHit.point,
			cursorThing,
			0f,
			col,
			qtyMod,
			authorFlag
		);
		Thing.DelayedActionInstance attackAction = cursorThing.AttackWith(attack, doAction: false);
		return attackAction != null && !attackAction.IsDisabled;
	}

	/// <summary>Returns whether clicking a loose world item should trigger the occupied-hand reminder.</summary>
	private static bool ShouldTriggerForWorldItem(Interactable interactable, Thing cursorThing, DynamicThing held, Slot activeSlot) {
		if (interactable != null || cursorThing is not Item worldItem || worldItem.IsChild || !worldItem.AllowInteraction) {
			return false;
		}
		if (held is Item heldItem && heldItem.AllowSelfUse) {
			return false;
		}
		if (Slot.CanMerge(worldItem, activeSlot)) {
			return false;
		}
		return !(worldItem is IMergeable mergeTarget && held is IMergeable mergeHeld && mergeTarget.CanStack(mergeHeld));
	}

	/// <summary>Returns whether clicking an occupied unlocked slot fails because the active hand is full.</summary>
	private static bool ShouldTriggerForOccupiedSlot(Interactable interactable, Thing cursorThing, Human human, Slot activeSlot) {
		if (!IsUnlockedOccupiedSlot(interactable) || !cursorThing.AllowInteraction) {
			return false;
		}
		Interaction interaction = new(human, activeSlot, cursorThing, KeyManager.GetButton(KeyMap.QuantityModifier));
		Thing.DelayedActionInstance slotAction = !cursorThing.PreventInteraction(out Thing.DelayedActionInstance failResult, interactable, interaction)
			? cursorThing.InteractWith(interactable, interaction, doAction: false)
			: failResult;
		return slotAction == null || slotAction.IsDisabled;
	}

	/// <summary>Returns whether <paramref name="interactable"/> represents an unlocked, interactable slot containing an item.</summary>
	private static bool IsUnlockedOccupiedSlot(Interactable interactable) {
		return interactable?.Slot != null
			&& interactable.Slot.Get() != null
			&& !interactable.Slot.IsLocked
			&& interactable.Slot.IsInteractable;
	}
}
