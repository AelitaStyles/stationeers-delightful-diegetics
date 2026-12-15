// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.HUD;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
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
		if (GameManager.IsBatchMode
			|| GameManager.GameState != GameState.Running
			|| WorldManager.IsGamePaused
			|| InlineCommsInputController.IsTyping
			|| (DiegeticsConfig.ActiveHandReminder != null && !DiegeticsConfig.ActiveHandReminder.Value)) {
			return;
		}
		if (__instance == null || !InventoryManager.AllowMouseControl || MyGraphicsRaycaster.ShouldCast || __instance.ActionCoroutine != null) {
			return;
		}
		if (!KeyManager.GetMouseDown("Primary")) {
			return;
		}

		Human human = InventoryManager.ParentHuman;
		Slot activeSlot = InventoryManager.ActiveHandSlot;
		DynamicThing held = activeSlot?.Get();
		if (human == null || activeSlot == null || held == null) {
			return;
		}
		if (held is CableGun && held.OnOff) {
			return;
		}

		Thing cursorThing = CursorManager.CursorThing;
		if (cursorThing == null || cursorThing.RootParent == human) {
			return;
		}

		Collider col = CursorManager.Instance != null ? CursorManager.Instance.CursorTargetCollider : null;

		// Never trigger when the held tool has a valid AttackWith action on the target (wrenching, welding, mining, etc.).
		if (__instance.CanAttackWith(col) && __instance.ActiveHand?.Slot != null && __instance.InactiveHand?.Slot != null) {
			bool qtyMod = held is AuthoringTool && Input.GetKey(KeyMap.QuantityModifier);
			bool authorFlag = held is AuthoringTool && Input.GetKey(KeyCode.F);
			Attack attack = new(
				__instance.ActiveHand.Slot,
				__instance.InactiveHand.Slot,
				CursorManager.CursorHit.point,
				cursorThing,
				0f,
				col,
				qtyMod,
				authorFlag
			);
			Thing.DelayedActionInstance attackAction = cursorThing.AttackWith(attack, doAction: false);
			if (attackAction != null && !attackAction.IsDisabled) {
				return;
			}
		}

		Interactable interactable = cursorThing.GetInteractable(col);

		// Case 1: Loose world item that cannot merge into the occupied active hand.
		if (interactable == null && cursorThing is Item worldItem && !worldItem.IsChild && worldItem.AllowInteraction) {
			if (held is Item heldItem && heldItem.AllowSelfUse) {
				return;
			}
			if (Slot.CanMerge(worldItem, activeSlot)) {
				return;
			}
			if (worldItem is IMergeable mergeTarget && held is IMergeable mergeHeld && mergeTarget.CanStack(mergeHeld)) {
				return;
			}
			ActiveHandReminderController.Trigger(human, activeSlot);
			return;
		}

		// Case 2: Unlocked interactable slot holding an item where interaction fails because the active hand is occupied.
		if (interactable != null
			&& interactable.Slot != null
			&& interactable.Slot.Get() != null
			&& !interactable.Slot.IsLocked
			&& interactable.Slot.IsInteractable
			&& cursorThing.AllowInteraction) {
			Interaction interaction = new(human, activeSlot, cursorThing, KeyManager.GetButton(KeyMap.QuantityModifier));
			Thing.DelayedActionInstance slotAction = !cursorThing.PreventInteraction(out Thing.DelayedActionInstance failResult, interactable, interaction)
				? cursorThing.InteractWith(interactable, interaction, doAction: false)
				: failResult;
			if (slotAction == null || slotAction.IsDisabled) {
				ActiveHandReminderController.Trigger(human, activeSlot);
			}
		}
	}

	/// <summary>
	/// Applies the procedural 2-bone first-person arm heft after <see cref="Human.LateUpdate"/> finishes IK solving.
	/// </summary>
	[HarmonyPatch(typeof(Human), nameof(Human.LateUpdate))]
	[HarmonyPostfix]
	private static void HumanLateUpdatePostfix(Human __instance) {
		if (GameManager.IsBatchMode) return;
		ActiveHandReminderController.ApplyFirstPersonHandHeft(__instance);
	}
}
