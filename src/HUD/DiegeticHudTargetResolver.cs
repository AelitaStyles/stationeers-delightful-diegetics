// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using Assets.Scripts.UI.HelperHints;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Tracks a single HUD <see cref="GameObject"/> and its original <see cref="CanvasGroup"/> state
/// so masking can be reversed cleanly.
/// </summary>
internal sealed class HudMaskSlot {
	public readonly GameObject Target;
	public readonly CanvasGroup Group;
	public readonly float OriginalAlpha;
	public readonly bool OriginalInteractable;
	public readonly bool OriginalBlocksRaycasts;
	public bool IsMasked;

	/// <summary>
	/// Captures or attaches a <see cref="CanvasGroup"/> on <paramref name="target"/> and records its original state.
	/// </summary>
	public HudMaskSlot(GameObject target) {
		Target = target;
		Group = target.GetComponent<CanvasGroup>();
		if (Group == null) {
			Group = target.AddComponent<CanvasGroup>();
			OriginalAlpha = 1f;
			OriginalInteractable = true;
			OriginalBlocksRaycasts = true;
		} else {
			OriginalAlpha = Group.alpha;
			OriginalInteractable = Group.interactable;
			OriginalBlocksRaycasts = Group.blocksRaycasts;
		}
	}

	/// <summary>
	/// Hides the target via zero alpha and disabled raycasts, or restores its original state.
	/// </summary>
	public void SetHidden(bool hidden) {
		if (Group == null) return;
		if (hidden) {
			Group.alpha = 0f;
			Group.interactable = false;
			Group.blocksRaycasts = false;
			IsMasked = true;
		} else {
			Restore();
		}
	}

	/// <summary>
	/// Applies a contextual fade opacity to the target, disabling interaction once mostly transparent.
	/// </summary>
	public void SetContextualAlpha(float alpha) {
		if (Group == null) return;
		bool interactive = alpha > 0.15f;
		Group.alpha = alpha;
		Group.interactable = interactive && OriginalInteractable;
		Group.blocksRaycasts = interactive && OriginalBlocksRaycasts;
		IsMasked = alpha < 0.999f;
	}

	/// <summary>
	/// Restores the target's original <see cref="CanvasGroup"/> state if currently masked.
	/// </summary>
	public void Restore() {
		if (Group == null || !IsMasked) return;
		Group.alpha = OriginalAlpha;
		Group.interactable = OriginalInteractable;
		Group.blocksRaycasts = OriginalBlocksRaycasts;
		IsMasked = false;
	}
}

/// <summary>
/// Categorised HUD mask slot collections managed by <see cref="DiegeticHudController"/>.
/// </summary>
internal sealed class DiegeticHudSlotGroups {
	public readonly List<HudMaskSlot> Portrait = new();
	public readonly List<HudMaskSlot> MetaHints = new();
	public readonly List<HudMaskSlot> VitalsWorld = new();
	public readonly List<HudMaskSlot> SuitAlerts = new();
	public readonly List<HudMaskSlot> HoverTooltip = new();
	public readonly List<HudMaskSlot> Contextual = new();
	public readonly List<HudMaskSlot> InventoryWindows = new();

	/// <summary>Restores all tracked HUD groups to their original visibility.</summary>
	public void RestoreAll() {
		RestoreGroup(Portrait);
		RestoreGroup(MetaHints);
		RestoreGroup(VitalsWorld);
		RestoreGroup(SuitAlerts);
		RestoreGroup(HoverTooltip);
		RestoreGroup(Contextual);
		RestoreGroup(InventoryWindows);
	}

	/// <summary>Clears all tracked slot lists.</summary>
	public void ClearAll() {
		Portrait.Clear();
		MetaHints.Clear();
		VitalsWorld.Clear();
		SuitAlerts.Clear();
		HoverTooltip.Clear();
		Contextual.Clear();
		InventoryWindows.Clear();
	}

	/// <summary>Returns <c>true</c> if any static HUD group contains a destroyed Unity target.</summary>
	public bool HasDestroyedTargets() =>
		HasDestroyedSlot(Portrait)
		|| HasDestroyedSlot(MetaHints)
		|| HasDestroyedSlot(VitalsWorld)
		|| HasDestroyedSlot(SuitAlerts)
		|| HasDestroyedSlot(HoverTooltip)
		|| HasDestroyedSlot(Contextual);

	/// <summary>Applies the requested hidden state to every slot in <paramref name="slots"/>.</summary>
	public static void ApplyGroup(List<HudMaskSlot> slots, bool hide) {
		for (int i = 0; i < slots.Count; i++) {
			slots[i].SetHidden(hide);
		}
	}

	/// <summary>Restores every slot in <paramref name="slots"/> to its original visibility.</summary>
	public static void RestoreGroup(List<HudMaskSlot> slots) {
		for (int i = 0; i < slots.Count; i++) {
			slots[i].Restore();
		}
	}

	/// <summary>Removes slots whose Unity target or <see cref="CanvasGroup"/> has been destroyed.</summary>
	public static void PruneDestroyed(List<HudMaskSlot> slots) {
		for (int i = slots.Count - 1; i >= 0; i--) {
			if (slots[i].Target == null || slots[i].Group == null) {
				slots.RemoveAt(i);
			}
		}
	}

	/// <summary>Adds the <see cref="GameObject"/> of <paramref name="target"/> if non-null and not yet tracked.</summary>
	public static void AddUnique(List<HudMaskSlot> list, Component target) {
		if (target != null) {
			AddUnique(list, target.gameObject);
		}
	}

	/// <summary>Adds <paramref name="target"/> if non-null and not yet tracked.</summary>
	public static void AddUnique(List<HudMaskSlot> list, GameObject target) {
		if (target == null) return;
		for (int i = 0; i < list.Count; i++) {
			if (ReferenceEquals(list[i].Target, target)) return;
		}
		list.Add(new HudMaskSlot(target));
	}

	private static bool HasDestroyedSlot(List<HudMaskSlot> slots) {
		for (int i = 0; i < slots.Count; i++) {
			if (slots[i].Target == null || slots[i].Group == null) {
				return true;
			}
		}
		return false;
	}
}

/// <summary>
/// Locates vanilla HUD GameObjects in the active world and populates <see cref="DiegeticHudSlotGroups"/>.
/// </summary>
internal static class DiegeticHudTargetResolver {
	private static readonly string[] HintSiblingKeywords = {
		"Help", "Hint", "Pedia", "F1", "F2", "Instruction"
	};

	/// <summary>
	/// Resolves all vanilla HUD targets from <paramref name="stateWin"/> and <paramref name="invMgr"/>.
	/// </summary>
	public static void Populate(DiegeticHudSlotGroups slots, PlayerStateWindow stateWin, InventoryManager invMgr) {
		ResolvePortrait(slots, stateWin);
		ResolveHelperHints(slots);
		ResolveVitalsAndMovement(slots, stateWin);
		ResolveSuitAlerts(slots, stateWin, invMgr);
		ResolveContextualAndControlHints(slots, stateWin, invMgr);
		ResolveTooltipSlots(slots, invMgr);
	}

	private static void ResolvePortrait(DiegeticHudSlotGroups slots, PlayerStateWindow stateWin) {
		if (stateWin.InfoExternalDays == null) return;
		GameObject portraitCard = ResolvePortraitCard(stateWin.InfoExternalDays.transform, stateWin);
		DiegeticHudSlotGroups.AddUnique(slots.Portrait, portraitCard);
	}

	private static void ResolveHelperHints(DiegeticHudSlotGroups slots) {
		HelperHintsTextController hintsCtrl = HelperHintsTextController._instance != null
			? HelperHintsTextController._instance
			: UnityEngine.Object.FindObjectOfType<HelperHintsTextController>(includeInactive: true);
		if (hintsCtrl == null) return;

		DiegeticHudSlotGroups.AddUnique(slots.MetaHints, hintsCtrl._mainPanelGameObject);

		// Walk siblings in the top-left hints container so F1/F2 prompt bars are masked alongside Helper Hints.
		Transform hintsParent = hintsCtrl.transform.parent;
		if (hintsParent == null) return;

		for (int i = 0; i < hintsParent.childCount; i++) {
			Transform sibling = hintsParent.GetChild(i);
			if (sibling != null && IsHintSiblingName(sibling.name)) {
				DiegeticHudSlotGroups.AddUnique(slots.MetaHints, sibling.gameObject);
			}
		}
	}

	private static bool IsHintSiblingName(string name) {
		for (int i = 0; i < HintSiblingKeywords.Length; i++) {
			if (name.IndexOf(HintSiblingKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0) {
				return true;
			}
		}
		return false;
	}

	private static void ResolveVitalsAndMovement(DiegeticHudSlotGroups slots, PlayerStateWindow stateWin) {
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.InfoHealth);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.InfoExternal);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.InfoInternal);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.InfoJetpack);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.InfoJetpackPressureDeltaPanel);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.InfoJetpackPowerPanel);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.VitalsObject);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.HelmetPanel);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, stateWin.LightPanel);
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, ResolveMovementPanel(stateWin.NavigationText, stateWin));
		DiegeticHudSlotGroups.AddUnique(slots.VitalsWorld, ResolveMovementPanel(stateWin.InfoExternalVelocity, stateWin));
	}

	private static void ResolveSuitAlerts(DiegeticHudSlotGroups slots, PlayerStateWindow stateWin, InventoryManager invMgr) {
		// Mask only visual status/alert icons so StatusUpdates voice audio and pause-menu settings stay untouched.
		DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, invMgr.StatusPanel);
		DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, stateWin.IconJetpackPressureDeltaLow);
		DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, stateWin.IconJetpackPowerLow);

		StatusUpdates statusUpdates = StatusUpdates.Instance != null
			? StatusUpdates.Instance
			: UnityEngine.Object.FindObjectOfType<StatusUpdates>(includeInactive: true);
		if (statusUpdates == null) return;

		DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, statusUpdates.StatusClimbing);
		DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, statusUpdates.StatusState);
		DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, statusUpdates.StatusInSlot);
		CollectStatusUpdateIcons(slots, StatusUpdates.AllStatusUpdates);
	}

	private static void CollectStatusUpdateIcons(DiegeticHudSlotGroups slots, List<StatusUpdate> updates) {
		if (updates == null) return;
		for (int i = 0; i < updates.Count; i++) {
			StatusUpdate su = updates[i];
			if (su == null) continue;
			if (su.ConnectedIcon != null) {
				DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, su.ConnectedIcon.gameObject);
				CollectControlHints(slots.MetaHints, su.ConnectedIcon.gameObject);
			}
			if (su.Image != null) {
				DiegeticHudSlotGroups.AddUnique(slots.SuitAlerts, su.Image.gameObject);
				CollectControlHints(slots.MetaHints, su.Image.gameObject);
			}
		}
	}

	private static void ResolveContextualAndControlHints(
		DiegeticHudSlotGroups slots,
		PlayerStateWindow stateWin,
		InventoryManager invMgr
	) {
		DiegeticHudSlotGroups.AddUnique(slots.Contextual, invMgr.PanelHandsGameObject);
		DiegeticHudSlotGroups.AddUnique(slots.Contextual, invMgr.ClothingPanel);

		CollectControlHints(slots.MetaHints, invMgr.PanelHandsGameObject, includeParentPill: true);
		if (invMgr.ClothingPanel != null) {
			CollectControlHints(slots.MetaHints, invMgr.ClothingPanel.gameObject);
		}
		CollectControlHints(slots.MetaHints, invMgr.StatusPanel);
		CollectControlHints(slots.MetaHints, stateWin.gameObject);
	}

	private static void ResolveTooltipSlots(DiegeticHudSlotGroups slots, InventoryManager invMgr) {
		if (invMgr.TooltipRef == null) return;
		DiegeticHudSlotGroups.AddUnique(slots.MetaHints, invMgr.TooltipRef.FullToolTipHotKeys);
		DiegeticHudSlotGroups.AddUnique(slots.MetaHints, invMgr.TooltipRef.ActionRotateObject);
		DiegeticHudSlotGroups.AddUnique(slots.MetaHints, invMgr.TooltipRef.ActionScrollCycle);
		DiegeticHudSlotGroups.AddUnique(slots.MetaHints, invMgr.TooltipRef.ActionConstructionRotate);
		DiegeticHudSlotGroups.AddUnique(slots.MetaHints, invMgr.TooltipRef.ActionBuildObject);
		DiegeticHudSlotGroups.AddUnique(slots.HoverTooltip, invMgr.TooltipRef.gameObject);
	}

	private static void CollectControlHints(List<HudMaskSlot> metaHintSlots, GameObject container, bool includeParentPill = false) {
		if (container == null) return;
		CollectHotkeyGrids(metaHintSlots, container);
		CollectStandaloneHotkeyDisplays(metaHintSlots, container, includeParentPill);
	}

	private static void CollectHotkeyGrids(List<HudMaskSlot> metaHintSlots, GameObject container) {
		HotkeyGrid[] grids = container.GetComponentsInChildren<HotkeyGrid>(includeInactive: true);
		for (int i = 0; i < grids.Length; i++) {
			if (grids[i] != null) {
				DiegeticHudSlotGroups.AddUnique(metaHintSlots, grids[i].gameObject);
			}
		}
	}

	private static void CollectStandaloneHotkeyDisplays(
		List<HudMaskSlot> metaHintSlots,
		GameObject container,
		bool includeParentPill
	) {
		HotkeyDisplay[] displays = container.GetComponentsInChildren<HotkeyDisplay>(includeInactive: true);
		for (int i = 0; i < displays.Length; i++) {
			HotkeyDisplay display = displays[i];
			if (display == null || display.GetComponentInParent<HotkeyGrid>() != null) continue;

			Transform target = ResolveHintTarget(display.transform, container, includeParentPill);
			DiegeticHudSlotGroups.AddUnique(metaHintSlots, target.gameObject);
		}
	}

	private static Transform ResolveHintTarget(Transform displayTransform, GameObject container, bool includeParentPill) {
		Transform parent = displayTransform.parent;
		bool useParentPill = includeParentPill
			&& parent != null
			&& !ReferenceEquals(parent.gameObject, container)
			&& parent.GetComponent<SlotDisplayButton>() == null
			&& parent.childCount <= 3;
		return useParentPill ? parent : displayTransform;
	}

	private static GameObject ResolveMovementPanel(Component readout, PlayerStateWindow stateWin) {
		if (readout == null) return null;
		Transform externalTransform = stateWin.InfoExternal != null ? stateWin.InfoExternal.transform : null;
		return WalkToEnclosingPanel(readout.transform, stateWin, externalTransform);
	}

	private static GameObject ResolvePortraitCard(Transform daysTransform, PlayerStateWindow stateWin) =>
		WalkToEnclosingPanel(daysTransform, stateWin, stopAncestorOf: null);

	private static GameObject WalkToEnclosingPanel(
		Transform start,
		PlayerStateWindow stateWin,
		Transform stopAncestorOf
	) {
		Transform stateWinRoot = stateWin.transform;
		Transform current = start;
		while (current != null && current.parent != null && current.parent != stateWinRoot) {
			Transform parent = current.parent;
			if (ShouldStopAscending(parent, stateWin, stopAncestorOf)) {
				break;
			}
			current = parent;
		}
		return current != null ? current.gameObject : start.gameObject;
	}

	private static bool ShouldStopAscending(Transform parent, PlayerStateWindow stateWin, Transform stopAncestorOf) {
		if (IsSharedVitalsPanel(parent.gameObject, stateWin)) return true;
		if (stopAncestorOf != null && stopAncestorOf.IsChildOf(parent)) return true;
		return IsStopContainerName(parent.name);
	}

	private static bool IsStopContainerName(string name) =>
		name.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("Canvas", StringComparison.OrdinalIgnoreCase) >= 0
		|| name.IndexOf("PlayerState", StringComparison.OrdinalIgnoreCase) >= 0;

	private static bool IsSharedVitalsPanel(GameObject go, PlayerStateWindow stateWin) {
		if (go == stateWin.VitalsObject || go == stateWin.HelmetPanel || go == stateWin.LightPanel) {
			return true;
		}
		return MatchesComponentObject(go, stateWin.InfoExternal)
			|| MatchesComponentObject(go, stateWin.InfoInternal)
			|| MatchesComponentObject(go, stateWin.InfoHealth)
			|| MatchesComponentObject(go, stateWin.InfoJetpack);
	}

	private static bool MatchesComponentObject(GameObject go, Component comp) =>
		comp != null && go == comp.gameObject;
}
