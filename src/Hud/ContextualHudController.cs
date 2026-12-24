// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Drives Contextual HUD fade-in/out for the Hands, Clothing, and docked/undocked
/// <see cref="InventoryWindow"/> panels based on Alt-pinning and slot/hand activity.
/// </summary>
internal sealed class ContextualHudController {
	private const float ContextualFadeSpeed = 6f;

	private float _contextualAlpha = 1f;
	private float _contextualRemainingTime;
	private Slot _lastActiveHandSlot;
	private Thing _lastLeftHandThing;
	private Thing _lastRightHandThing;

	/// <summary>
	/// Immediately wakes the Contextual HUD Hands and Clothing strips (e.g. on a blocked pickup attempt).
	/// </summary>
	public void Wake() {
		_contextualRemainingTime = GetClampedFadeDelay();
		_contextualAlpha = Mathf.Max(_contextualAlpha, 0.45f);
	}

	/// <summary>
	/// Resets fade timers and last-seen hand state on world teardown.
	/// </summary>
	public void Reset() {
		_contextualAlpha = 1f;
		_contextualRemainingTime = 0f;
		_lastActiveHandSlot = null;
		_lastLeftHandThing = null;
		_lastRightHandThing = null;
	}

	/// <summary>
	/// Updates the fade timer and opacity for the contextual slot groups when Contextual HUD is active.
	/// </summary>
	public void Update(DiegeticHudSlotGroups slots) {
		bool enabled = DiegeticsConfig.ContextualHud != null && DiegeticsConfig.ContextualHud.Value;
		if (!enabled) {
			ResetContextualFade(slots);
			return;
		}

		SyncInventoryWindowSlots(slots.InventoryWindows);
		AdvanceContextualAlpha();
		ApplyContextualAlphaToGroup(slots.Contextual);
		ApplyContextualAlphaToGroup(slots.InventoryWindows);
	}

	private static float GetClampedFadeDelay() =>
		DiegeticsConfig.ContextualHudFadeDelay != null
			? Mathf.Clamp(DiegeticsConfig.ContextualHudFadeDelay.Value, 0.5f, 15f)
			: 3f;

	private void ResetContextualFade(DiegeticHudSlotGroups slots) {
		_contextualAlpha = 1f;
		DiegeticHudSlotGroups.RestoreGroup(slots.Contextual);
		DiegeticHudSlotGroups.RestoreGroup(slots.InventoryWindows);
		slots.InventoryWindows.Clear();
	}

	private void AdvanceContextualAlpha() {
		bool pinned = MouseModeController.AltKeyDown;
		bool activity = DetectContextualActivity();

		if (pinned || activity) {
			// Fade delay begins once Alt is released.
			_contextualRemainingTime = GetClampedFadeDelay();
		} else if (_contextualRemainingTime > 0f && !WorldManager.IsGamePaused) {
			_contextualRemainingTime = Mathf.Max(0f, _contextualRemainingTime - Time.unscaledDeltaTime);
		}

		float targetAlpha = (pinned || _contextualRemainingTime > 0f) ? 1f : 0f;
		_contextualAlpha = Mathf.MoveTowards(_contextualAlpha, targetAlpha, Time.unscaledDeltaTime * ContextualFadeSpeed);
	}

	private void ApplyContextualAlphaToGroup(List<HudMaskSlot> slots) {
		for (int i = 0; i < slots.Count; i++) {
			slots[i].SetContextualAlpha(_contextualAlpha);
		}
	}

	private static void SyncInventoryWindowSlots(List<HudMaskSlot> windowSlots) {
		DiegeticHudSlotGroups.PruneDestroyed(windowSlots);

		InventoryWindowManager mgr = InventoryWindowManager.Instance;
		if (mgr == null) return;

		DiegeticHudSlotGroups.AddUnique(windowSlots, mgr.CloseAllButton);
		AddInventoryWindowList(windowSlots, mgr.Windows);
		AddInventoryWindowList(windowSlots, mgr.UndockedWindows);
	}

	private static void AddInventoryWindowList(List<HudMaskSlot> windowSlots, List<InventoryWindow> windows) {
		if (windows == null) return;
		for (int i = 0; i < windows.Count; i++) {
			InventoryWindow w = windows[i];
			if (w != null) {
				DiegeticHudSlotGroups.AddUnique(windowSlots, w.gameObject);
			}
		}
	}

	private bool DetectContextualActivity() {
		bool triggered = HasActiveSlotChanged() || HasHeldItemsChanged();
		if (KeyManager.InputState != KeyInputState.Typing && IsContextualTriggerKeyDown()) {
			triggered = true;
		}
		return triggered;
	}

	private bool HasActiveSlotChanged() {
		Slot activeSlot = InventoryManager.ActiveHandSlot;
		if (activeSlot == _lastActiveHandSlot) return false;
		_lastActiveHandSlot = activeSlot;
		return true;
	}

	private bool HasHeldItemsChanged() {
		var human = InventoryManager.ParentHuman;
		if (human == null) return false;

		Thing left = human.LeftHandSlot?.Get();
		Thing right = human.RightHandSlot?.Get();
		if (left == _lastLeftHandThing && right == _lastRightHandThing) return false;

		_lastLeftHandThing = left;
		_lastRightHandThing = right;
		return true;
	}

	private static bool IsContextualTriggerKeyDown() => IsSlotHotkeyDown() || IsHandActionHotkeyDown();

	private static bool IsSlotHotkeyDown() =>
		IsMappedKeyDown(KeyMap.HelmetSlot)
		|| IsMappedKeyDown(KeyMap.GlassesSlot)
		|| IsMappedKeyDown(KeyMap.SuitSlot)
		|| IsMappedKeyDown(KeyMap.BackSlot)
		|| IsMappedKeyDown(KeyMap.UniformSlot)
		|| IsMappedKeyDown(KeyMap.ToolBeltSlot);

	private static bool IsHandActionHotkeyDown() =>
		IsMappedKeyDown(KeyMap.ActiveHandSlot)
		|| IsMappedKeyDown(KeyMap.SwapHands)
		|| IsMappedKeyDown(KeyMap.SmartStow)
		|| IsMappedKeyDown(KeyMap.ToggleHandPower)
		|| IsMappedKeyDown(KeyMap.Grab);

	private static bool IsMappedKeyDown(KeyCode key) => key != KeyCode.None && Input.GetKeyDown(key);
}
