// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Manages portrait-gap reflow on bottom-right telemetry panels and left-edge shifting of the
/// clothing strip when hotkey badges are hidden.
/// </summary>
internal sealed class DiegeticHudReflowController {
	/// <summary>Captures a <see cref="RectTransform"/> and its original anchored position for reversible shifts.</summary>
	private sealed class ShiftTarget {
		public readonly RectTransform Rect;
		public readonly Vector2 OriginalAnchoredPos;

		public ShiftTarget(RectTransform rect) {
			Rect = rect;
			OriginalAnchoredPos = rect.anchoredPosition;
		}
	}

	private readonly List<ShiftTarget> _portraitShiftTargets = new();
	private readonly List<ShiftTarget> _clothingShiftTargets = new();

	private LayoutElement _portraitLayoutElement;
	private bool _portraitOriginalIgnoreLayout;
	private RectTransform _portraitLayoutParent;
	private float _portraitShiftX;
	private bool _portraitSpaceCollapsed;
	private float _clothingShiftX;
	private bool _clothingShiftedLeft;

	/// <summary>Restores both portrait and clothing strip positions.</summary>
	public void RestoreAll() {
		ApplyPortraitCollapse(false);
		ApplyClothingLeftShift(false);
	}

	/// <summary>Clears all cached reflow references.</summary>
	public void Clear() {
		_portraitShiftTargets.Clear();
		_clothingShiftTargets.Clear();
		_portraitLayoutElement = null;
		_portraitLayoutParent = null;
		_portraitShiftX = 0f;
		_portraitSpaceCollapsed = false;
		_clothingShiftX = 0f;
		_clothingShiftedLeft = false;
	}

	/// <summary>
	/// Records the clothing strip and docked inventory window container so they can shift flush to the
	/// left edge when clothing slot hotkey badges (1-6) are hidden.
	/// </summary>
	public void ResolveClothingLeftShift(InventoryManager invMgr) {
		_clothingShiftTargets.Clear();
		_clothingShiftX = 0f;
		_clothingShiftedLeft = false;

		if (invMgr == null || invMgr.ClothingPanel == null) return;
		if (invMgr.ClothingPanel.transform is not RectTransform clothingRect) return;

		float shiftX = ComputeClothingShiftWidth(invMgr.ClothingPanel, clothingRect);
		if (shiftX <= 1f) return;

		_clothingShiftX = shiftX;
		_clothingShiftTargets.Add(new ShiftTarget(clothingRect));

		InventoryWindowManager winMgr = InventoryWindowManager.Instance;
		if (winMgr != null && winMgr.transform is RectTransform winRect && !ReferenceEquals(winRect, clothingRect)) {
			_clothingShiftTargets.Add(new ShiftTarget(winRect));
		}
	}

	/// <summary>
	/// Shifts the clothing strip and docked inventory container flush to the left edge when hotkey badges are hidden.
	/// </summary>
	public void ApplyClothingLeftShift(bool shifted) {
		if (_clothingShiftedLeft == shifted) return;
		_clothingShiftedLeft = shifted;

		if (_clothingShiftX <= 0f) return;
		ApplyHorizontalShift(_clothingShiftTargets, shifted ? -_clothingShiftX : 0f);
	}

	/// <summary>
	/// Configures how bottom-right telemetry panels reclaim the portrait's space when the portrait is hidden.
	/// </summary>
	public void ResolvePortraitReflow(List<HudMaskSlot> portraitSlots, List<HudMaskSlot> vitalsWorldSlots) {
		_portraitLayoutElement = null;
		_portraitLayoutParent = null;
		_portraitShiftTargets.Clear();
		_portraitShiftX = 0f;
		_portraitSpaceCollapsed = false;

		if (portraitSlots.Count == 0 || portraitSlots[0].Target == null) return;

		GameObject portraitGo = portraitSlots[0].Target;
		Transform portraitParent = portraitGo.transform.parent;
		if (portraitParent == null) return;

		if (portraitParent.GetComponent<LayoutGroup>() != null) {
			SetupPortraitLayoutCollapse(portraitGo, portraitParent);
			return;
		}

		if (portraitGo.transform is not RectTransform portraitRect) return;
		CollectPortraitShiftTargets(portraitGo, portraitParent, vitalsWorldSlots);
		if (_portraitShiftTargets.Count == 0) return;

		_portraitShiftX = ComputePortraitShiftDelta(portraitRect);
	}

	/// <summary>
	/// Collapses or restores the horizontal space occupied by the portrait card so bottom-right
	/// telemetry panels slide flush into the corner when the portrait is hidden.
	/// </summary>
	public void ApplyPortraitCollapse(bool collapsed) {
		if (_portraitSpaceCollapsed == collapsed) return;
		_portraitSpaceCollapsed = collapsed;

		if (_portraitLayoutElement != null) {
			_portraitLayoutElement.ignoreLayout = collapsed || _portraitOriginalIgnoreLayout;
			if (_portraitLayoutParent != null) {
				LayoutRebuilder.MarkLayoutForRebuild(_portraitLayoutParent);
			}
			return;
		}

		if (_portraitShiftX <= 0f) return;
		ApplyHorizontalShift(_portraitShiftTargets, collapsed ? _portraitShiftX : 0f);
	}

	private static float ComputeClothingShiftWidth(Component clothingPanel, RectTransform clothingRect) {
		float shiftX = MeasureHotkeyGridWidth(clothingPanel);
		if (shiftX <= 1f) {
			shiftX = Mathf.Max(0f, clothingRect.anchoredPosition.x - 6f);
		}
		return Mathf.Clamp(shiftX, 0f, 40f);
	}

	private static float MeasureHotkeyGridWidth(Component clothingPanel) {
		float maxWidth = 0f;
		HotkeyGrid[] grids = clothingPanel.GetComponentsInChildren<HotkeyGrid>(includeInactive: true);
		for (int i = 0; i < grids.Length; i++) {
			if (grids[i] != null && grids[i].transform is RectTransform hkRect && hkRect.rect.width > 1f) {
				maxWidth = Mathf.Max(maxWidth, hkRect.rect.width);
			}
		}
		return maxWidth;
	}

	private void SetupPortraitLayoutCollapse(GameObject portraitGo, Transform portraitParent) {
		_portraitLayoutElement = portraitGo.GetComponent<LayoutElement>();
		if (_portraitLayoutElement == null) {
			_portraitLayoutElement = portraitGo.AddComponent<LayoutElement>();
			_portraitOriginalIgnoreLayout = false;
		} else {
			_portraitOriginalIgnoreLayout = _portraitLayoutElement.ignoreLayout;
		}
		_portraitLayoutParent = portraitParent as RectTransform;
	}

	private void CollectPortraitShiftTargets(
		GameObject portraitGo,
		Transform portraitParent,
		List<HudMaskSlot> vitalsWorldSlots
	) {
		HashSet<RectTransform> seen = new();
		for (int i = 0; i < vitalsWorldSlots.Count; i++) {
			if (TryFindDirectSiblingRect(vitalsWorldSlots[i].Target, portraitGo, portraitParent, out RectTransform siblingRect)
				&& seen.Add(siblingRect)) {
				_portraitShiftTargets.Add(new ShiftTarget(siblingRect));
			}
		}
	}

	private static bool TryFindDirectSiblingRect(
		GameObject target,
		GameObject portraitGo,
		Transform portraitParent,
		out RectTransform siblingRect
	) {
		siblingRect = null;
		if (target == null) return false;
		Transform current = target.transform;
		while (current != null && current.parent != portraitParent) {
			current = current.parent;
		}
		if (current == null || ReferenceEquals(current.gameObject, portraitGo)) return false;
		siblingRect = current as RectTransform;
		return siblingRect != null;
	}

	private float ComputePortraitShiftDelta(RectTransform portraitRect) {
		float portraitRight = ComputeRightEdge(portraitRect);
		float maxActiveRight = float.NegativeInfinity;
		float maxAnyRight = float.NegativeInfinity;

		for (int i = 0; i < _portraitShiftTargets.Count; i++) {
			RectTransform rect = _portraitShiftTargets[i].Rect;
			float right = ComputeRightEdge(rect);
			if (right > maxAnyRight) maxAnyRight = right;
			if (rect.gameObject.activeInHierarchy && right > maxActiveRight) maxActiveRight = right;
		}

		float referenceRight = float.IsNegativeInfinity(maxActiveRight) ? maxAnyRight : maxActiveRight;
		float delta = portraitRight - referenceRight;
		return delta > 1f ? delta : 0f;
	}

	private static float ComputeRightEdge(RectTransform rect) =>
		rect.localPosition.x + (1f - rect.pivot.x) * rect.rect.width;

	private static void ApplyHorizontalShift(List<ShiftTarget> targets, float offsetX) {
		Vector2 delta = new(offsetX, 0f);
		for (int i = 0; i < targets.Count; i++) {
			ShiftTarget target = targets[i];
			if (target.Rect != null) {
				target.Rect.anchoredPosition = target.OriginalAnchoredPos + delta;
			}
		}
	}
}
