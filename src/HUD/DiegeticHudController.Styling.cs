// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using Assets.Scripts.UI.HelperHints;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Diegetic HUD styling, status card theming, and helper-hint suppression partial for <see cref="DiegeticHudController"/>.
/// </summary>
internal sealed partial class DiegeticHudController {
	/// <summary>
	/// Captures <see cref="InventoryManager.TooltipRef"/> layout and graphic colours so the hover info box
	/// can be centred subtly beneath the crosshair and tinted amber while the visor HUD is active.
	/// </summary>
	private void ResolveTooltipStyling(InventoryManager invMgr) {
		_tooltipRef = null;
		_tooltipHotkeysLayoutElement = null;
		_tooltipBgGraphics.Clear();
		_tooltipTextGraphics.Clear();
		_tooltipLayoutGroups.Clear();
		_tooltipStyled = false;

		Tooltip tip = invMgr?.TooltipRef;
		if (tip == null) return;

		_tooltipRef = tip;
		_tooltipOriginalOffset = tip._offset;

		if (tip.FullToolTipHotKeys != null) {
			GameObject hkGo = tip.FullToolTipHotKeys.gameObject;
			_tooltipHotkeysLayoutElement = hkGo.GetComponent<LayoutElement>();
			if (_tooltipHotkeysLayoutElement == null) {
				_tooltipHotkeysLayoutElement = hkGo.AddComponent<LayoutElement>();
				_tooltipHotkeysOriginalIgnoreLayout = false;
			} else {
				_tooltipHotkeysOriginalIgnoreLayout = _tooltipHotkeysLayoutElement.ignoreLayout;
			}
		}

		GameObject panelRoot = tip.FullToolTipPanel != null ? tip.FullToolTipPanel.gameObject : tip.gameObject;
		UiComponentRenderer[] allRenderers = tip.GetComponentsInChildren<UiComponentRenderer>(includeInactive: true);

		if (tip.TooltipBackground != null) {
			_tooltipBgGraphics.Add(new GraphicColorRecord(
				tip.TooltipBackground,
				FindOwningRenderer(allRenderers, tip.TooltipBackground)
			));
		}
		foreach (Image img in panelRoot.GetComponentsInChildren<Image>(includeInactive: true)) {
			if (img == null || ReferenceEquals(img, tip.TooltipBackground) || img == tip.TooltipSliderFill) continue;
			if (tip.FullToolTipHotKeys != null && img.transform.IsChildOf(tip.FullToolTipHotKeys.transform)) continue;
			_tooltipBgGraphics.Add(new GraphicColorRecord(img, FindOwningRenderer(allRenderers, img)));
		}

		foreach (TextMeshProUGUI tmp in panelRoot.GetComponentsInChildren<TextMeshProUGUI>(includeInactive: true)) {
			if (tmp == null) continue;
			if (tip.FullToolTipHotKeys != null && tmp.transform.IsChildOf(tip.FullToolTipHotKeys.transform)) continue;
			_tooltipTextGraphics.Add(new GraphicColorRecord(tmp, FindOwningRenderer(allRenderers, tmp)));
		}

		VerticalLayoutGroup rootVlg = panelRoot.GetComponent<VerticalLayoutGroup>();
		if (rootVlg != null) {
			_tooltipLayoutGroups.Add(new LayoutAlignmentRecord(rootVlg));
		}
		Transform panelTransform = panelRoot.transform;
		for (int i = 0; i < panelTransform.childCount; i++) {
			Transform child = panelTransform.GetChild(i);
			if (tip.FullToolTipHotKeys != null && child.IsChildOf(tip.FullToolTipHotKeys.transform)) continue;
			VerticalLayoutGroup childVlg = child.GetComponent<VerticalLayoutGroup>();
			if (childVlg != null) {
				_tooltipLayoutGroups.Add(new LayoutAlignmentRecord(childVlg));
			}
		}
	}

	/// <summary>
	/// Finds the <see cref="UiComponentRenderer"/> that controls <paramref name="graphic"/>'s alpha,
	/// falling back to the nearest parent renderer.
	/// </summary>
	private static UiComponentRenderer FindOwningRenderer(UiComponentRenderer[] renderers, Graphic graphic) {
		if (graphic is Image img) {
			for (int i = 0; i < renderers.Length; i++) {
				Image[] list = renderers[i].ImageComponents;
				if (list == null) continue;
				for (int j = 0; j < list.Length; j++) {
					if (ReferenceEquals(list[j], img)) return renderers[i];
				}
			}
		} else if (graphic is TextMeshProUGUI tmp) {
			for (int i = 0; i < renderers.Length; i++) {
				TextMeshProUGUI[] list = renderers[i].TextComponents;
				if (list == null) continue;
				for (int j = 0; j < list.Length; j++) {
					if (ReferenceEquals(list[j], tmp)) return renderers[i];
				}
			}
		}
		return graphic.GetComponentInParent<UiComponentRenderer>();
	}

	/// <summary>
	/// Returns <c>true</c> when the hover tooltip should render with centred subtle styling.
	/// </summary>
	internal static bool ShouldEnableSubtleTooltip(bool isTutorial) {
		bool hideMetaHints = DiegeticsConfig.ShouldHideMetaHints && !isTutorial;
		bool hideHover = (DiegeticsConfig.ShouldHideHoverTooltip && !isTutorial) || Tools.LabellerScreenController.IsAnyEditing;
		return hideMetaHints && !hideHover;
	}

	/// <summary>
	/// Immediately applies subtle crosshair tooltip styling and centring right after
	/// <see cref="Tooltip"/> updates its layout, preventing a one-frame jump on first appearance.
	/// </summary>
	internal static void OnTooltipUpdated(Tooltip tooltip) {
		if (GameManager.IsBatchMode || _instance == null || !_instance._resolvedForWorld) return;
		if (!ReferenceEquals(_instance._tooltipRef, tooltip)) return;

		bool isTutorial = GameManager.IsTutorial || GameManager.IsNewTutorial;
		_instance.UpdateCrosshairTooltip(enableSubtle: ShouldEnableSubtleTooltip(isTutorial));
	}

	/// <summary>
	/// Centres the hover tooltip beneath the crosshair with subtle translucent styling (and amber tint when
	/// the helmet/biometrics optical HUD is active), or restores its vanilla layout and colours.
	/// </summary>
	private void UpdateCrosshairTooltip(bool enableSubtle) {
		if (_tooltipRef == null) return;

		if (!enableSubtle) {
			RestoreTooltipStyling();
			return;
		}

		if (!_tooltipStyled) {
			_tooltipStyled = true;

			if (_tooltipHotkeysLayoutElement != null) {
				_tooltipHotkeysLayoutElement.ignoreLayout = true;
			}
			for (int i = 0; i < _tooltipLayoutGroups.Count; i++) {
				if (_tooltipLayoutGroups[i].Group != null) {
					_tooltipLayoutGroups[i].Group.childAlignment = TextAnchor.UpperCenter;
				}
			}
			for (int i = 0; i < _tooltipTextGraphics.Count; i++) {
				if (_tooltipTextGraphics[i].Text != null) {
					_tooltipTextGraphics[i].Text.alignment = TextAlignmentOptions.Center;
				}
			}
		}

		// UiComponentRenderer hides inactive sub-elements by setting Graphic.color.a = 0 without
		// disabling GameObjects; never touch alpha on hidden renderers or ghost bars stay on screen.
		bool panelVisible = (_tooltipRef.UiComponentRenderer == null || _tooltipRef.UiComponentRenderer.IsVisible)
			&& (_tooltipRef.FullToolTipPanel == null || _tooltipRef.FullToolTipPanel.IsVisible);
		if (!panelVisible) {
			if (_tooltipRef.TooltipBackground != null && _tooltipRef.TooltipBackground.color.a > 0.001f) {
				_tooltipRef.UiComponentRenderer?.RefreshVisible(forceRefresh: true);
				if (_tooltipRef.TooltipBackground.color.a > 0.001f) {
					Color col = _tooltipRef.TooltipBackground.color;
					col.a = 0f;
					_tooltipRef.TooltipBackground.color = col;
				}
			}
			return;
		}

		bool amber = HelmetVisorHudController.IsOpticalHudActive;
		Color bgCol = amber ? UiTheme.Rgb(18, 10, 2, 0.78f) : UiTheme.Rgb(10, 12, 16, 0.80f);

		for (int i = 0; i < _tooltipBgGraphics.Count; i++) {
			GraphicColorRecord rec = _tooltipBgGraphics[i];
			if (rec.Graphic == null) continue;
			if (rec.Owner != null && !rec.Owner.IsVisible) continue;
			if (rec.Graphic.color.a <= 0.001f) continue;
			rec.Graphic.color = bgCol;
		}

		for (int i = 0; i < _tooltipTextGraphics.Count; i++) {
			GraphicColorRecord rec = _tooltipTextGraphics[i];
			if (rec.Graphic == null) continue;
			if (rec.Owner != null && !rec.Owner.IsVisible) continue;
			if (rec.Graphic.color.a <= 0.001f) continue;
			Color rgb = amber ? VisorHudBuilder.AmberPrimary : rec.OriginalColor;
			rec.Graphic.color = new Color(rgb.r, rgb.g, rgb.b, 0.96f);
		}

		if (!_tooltipRef.TooltipFollowMouse && _tooltipRef.RectTransform != null) {
			_tooltipRef._offset = new Vector2(0f, CrosshairTooltipOffsetY);
			RectTransform panelRect = _tooltipRef.FullToolTipPanel != null
				? _tooltipRef.FullToolTipPanel.transform as RectTransform
				: _tooltipRef.TooltipTransform;
			if (panelRect != null) {
				LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
				if (!ReferenceEquals(panelRect, _tooltipRef.RectTransform)) {
					LayoutRebuilder.ForceRebuildLayoutImmediate(_tooltipRef.RectTransform);
				}
				Vector3 topCenter = panelRect.TransformPoint(new Vector3(panelRect.rect.center.x, panelRect.rect.yMax, 0f));
				Vector3 pos = _tooltipRef.RectTransform.position;
				pos.x += Screen.width * 0.5f - topCenter.x;
				pos.y += (Screen.height * 0.5f + CrosshairTooltipOffsetY) - topCenter.y;
				_tooltipRef.RectTransform.position = pos;
			}
		}
	}

	/// <summary>
	/// Restores <see cref="InventoryManager.TooltipRef"/> offset, hotkey layout participation,
	/// alignment, and original colours without revealing hidden <see cref="UiComponentRenderer"/> elements.
	/// </summary>
	private void RestoreTooltipStyling() {
		if (!_tooltipStyled) return;
		_tooltipStyled = false;

		if (_tooltipRef != null) {
			_tooltipRef._offset = _tooltipOriginalOffset;
		}
		if (_tooltipHotkeysLayoutElement != null) {
			_tooltipHotkeysLayoutElement.ignoreLayout = _tooltipHotkeysOriginalIgnoreLayout;
		}
		for (int i = 0; i < _tooltipLayoutGroups.Count; i++) {
			if (_tooltipLayoutGroups[i].Group != null) {
				_tooltipLayoutGroups[i].Group.childAlignment = _tooltipLayoutGroups[i].OriginalAlignment;
			}
		}
		for (int i = 0; i < _tooltipBgGraphics.Count; i++) {
			GraphicColorRecord rec = _tooltipBgGraphics[i];
			if (rec.Graphic == null) continue;
			float a = rec.Graphic.color.a > 0.001f ? rec.OriginalColor.a : 0f;
			rec.Graphic.color = new Color(rec.OriginalColor.r, rec.OriginalColor.g, rec.OriginalColor.b, a);
		}
		for (int i = 0; i < _tooltipTextGraphics.Count; i++) {
			GraphicColorRecord rec = _tooltipTextGraphics[i];
			if (rec.Graphic == null) continue;
			if (rec.Text != null) {
				rec.Text.alignment = rec.OriginalTextAlignment;
			}
			float a = rec.Graphic.color.a > 0.001f ? rec.OriginalColor.a : 0f;
			rec.Graphic.color = new Color(rec.OriginalColor.r, rec.OriginalColor.g, rec.OriginalColor.b, a);
		}
		if (_tooltipRef != null) {
			_tooltipRef.UiComponentRenderer?.RefreshVisible(forceRefresh: true);
			bool panelVisible = (_tooltipRef.UiComponentRenderer == null || _tooltipRef.UiComponentRenderer.IsVisible)
				&& (_tooltipRef.FullToolTipPanel == null || _tooltipRef.FullToolTipPanel.IsVisible);
			if (panelVisible) {
				_tooltipRef.UpdateOpacity();
			}
		}
	}

	/// <summary>
	/// Captures the vanilla centre crosshair graphics on <see cref="InventoryManager.UiCursor"/> so
	/// the reticle can tint warm amber while the visor HUD is active.
	/// </summary>
	private void ResolveCrosshairTint(InventoryManager invMgr) {
		_crosshairGraphics.Clear();
		_crosshairTinted = false;

		GameObject cursorGo = invMgr?.UiCursor;
		if (cursorGo == null) return;

		foreach (Graphic g in cursorGo.GetComponentsInChildren<Graphic>(includeInactive: true)) {
			if (g != null) {
				_crosshairGraphics.Add(new GraphicColorRecord(g, owner: null));
			}
		}
	}

	/// <summary>
	/// Tints the vanilla centre crosshair warm amber when the visor HUD is active, or restores its original colour.
	/// </summary>
	private void UpdateCrosshairTint(bool amber) {
		if (_crosshairGraphics.Count == 0) return;

		if (!amber) {
			if (!_crosshairTinted) return;
			_crosshairTinted = false;
			for (int i = 0; i < _crosshairGraphics.Count; i++) {
				GraphicColorRecord rec = _crosshairGraphics[i];
				if (rec.Graphic != null) {
					rec.Graphic.color = rec.OriginalColor;
				}
			}
			return;
		}

		if (_crosshairTinted) return;
		_crosshairTinted = true;
		Color tint = UiTheme.Rgb(255, 192, 88, 0.88f);
		for (int i = 0; i < _crosshairGraphics.Count; i++) {
			GraphicColorRecord rec = _crosshairGraphics[i];
			if (rec.Graphic != null) {
				rec.Graphic.color = tint;
			}
		}
	}

	/// <summary>
	/// Records the clothing strip and docked inventory window container so they can shift flush to the
	/// left edge when clothing slot hotkey badges (1-6) are hidden.
	/// </summary>
	private void ResolveClothingLeftShift(InventoryManager invMgr) {
		_clothingShiftTargets.Clear();
		_clothingShiftX = 0f;
		_clothingShiftedLeft = false;

		if (invMgr?.ClothingPanel == null) return;
		if (invMgr.ClothingPanel.transform is not RectTransform clothingRect) return;

		float shiftX = 0f;
		HotkeyGrid[] grids = invMgr.ClothingPanel.GetComponentsInChildren<HotkeyGrid>(includeInactive: true);
		for (int i = 0; i < grids.Length; i++) {
			if (grids[i] != null && grids[i].transform is RectTransform hkRect && hkRect.rect.width > 1f) {
				shiftX = Mathf.Max(shiftX, hkRect.rect.width);
			}
		}

		if (shiftX <= 1f) {
			shiftX = Mathf.Max(0f, clothingRect.anchoredPosition.x - 6f);
		}
		shiftX = Mathf.Clamp(shiftX, 0f, 40f);
		if (shiftX <= 1f) return;

		_clothingShiftX = shiftX;
		_clothingShiftTargets.Add(new PortraitShiftTarget(clothingRect));

		InventoryWindowManager winMgr = InventoryWindowManager.Instance;
		if (winMgr != null && winMgr.transform is RectTransform winRect && !ReferenceEquals(winRect, clothingRect)) {
			_clothingShiftTargets.Add(new PortraitShiftTarget(winRect));
		}
	}

	/// <summary>
	/// Shifts the clothing strip and docked inventory container flush to the left edge when hotkey badges are hidden.
	/// </summary>
	private void ApplyClothingLeftShift(bool shifted) {
		if (_clothingShiftedLeft == shifted) return;
		_clothingShiftedLeft = shifted;

		if (_clothingShiftX <= 0f) return;
		for (int i = 0; i < _clothingShiftTargets.Count; i++) {
			PortraitShiftTarget target = _clothingShiftTargets[i];
			if (target.Rect == null) continue;
			target.Rect.anchoredPosition = shifted
				? target.OriginalAnchoredPos - new Vector2(_clothingShiftX, 0f)
				: target.OriginalAnchoredPos;
		}
	}

	/// <summary>
	/// Finds keybind badges (<see cref="HotkeyGrid"/> and standalone <see cref="HotkeyDisplay"/>)
	/// inside <paramref name="container"/> and registers them under <see cref="_metaHintSlots"/>.
	/// </summary>
	private void CollectControlHints(GameObject container, bool includeParentPill = false) {
		if (container == null) return;

		HotkeyGrid[] grids = container.GetComponentsInChildren<HotkeyGrid>(includeInactive: true);
		for (int i = 0; i < grids.Length; i++) {
			if (grids[i] != null) {
				AddUniqueSlot(_metaHintSlots, grids[i].gameObject);
			}
		}

		HotkeyDisplay[] displays = container.GetComponentsInChildren<HotkeyDisplay>(includeInactive: true);
		for (int i = 0; i < displays.Length; i++) {
			HotkeyDisplay display = displays[i];
			if (display == null || display.GetComponentInParent<HotkeyGrid>() != null) continue;

			Transform target = display.transform;
			Transform parent = target.parent;
			if (includeParentPill
				&& parent != null
				&& !ReferenceEquals(parent.gameObject, container)
				&& parent.GetComponent<SlotDisplayButton>() == null
				&& parent.childCount <= 3) {
				target = parent;
			}
			AddUniqueSlot(_metaHintSlots, target.gameObject);
		}
	}

	/// <summary>
	/// Configures how bottom-right telemetry panels reclaim the portrait's space when the portrait is hidden:
	/// collapses the portrait's <see cref="LayoutElement"/> if inside a <see cref="LayoutGroup"/>, or records
	/// sibling panels to shift flush to the portrait's right edge otherwise.
	/// </summary>
	private void ResolvePortraitReflow() {
		_portraitLayoutElement = null;
		_portraitLayoutParent = null;
		_portraitShiftTargets.Clear();
		_portraitShiftX = 0f;
		_portraitSpaceCollapsed = false;

		if (_portraitSlots.Count == 0 || _portraitSlots[0].Target == null) return;

		GameObject portraitGo = _portraitSlots[0].Target;
		Transform portraitParent = portraitGo.transform.parent;
		if (portraitParent == null) return;

		if (portraitParent.GetComponent<LayoutGroup>() != null) {
			_portraitLayoutElement = portraitGo.GetComponent<LayoutElement>();
			if (_portraitLayoutElement == null) {
				_portraitLayoutElement = portraitGo.AddComponent<LayoutElement>();
				_portraitOriginalIgnoreLayout = false;
			} else {
				_portraitOriginalIgnoreLayout = _portraitLayoutElement.ignoreLayout;
			}
			_portraitLayoutParent = portraitParent as RectTransform;
			return;
		}

		RectTransform portraitRect = portraitGo.transform as RectTransform;
		if (portraitRect == null) return;

		HashSet<RectTransform> seen = new();
		for (int i = 0; i < _vitalsWorldSlots.Count; i++) {
			GameObject target = _vitalsWorldSlots[i].Target;
			if (target == null) continue;

			Transform current = target.transform;
			while (current != null && current.parent != portraitParent) {
				current = current.parent;
			}
			if (current == null || ReferenceEquals(current.gameObject, portraitGo)) continue;

			RectTransform siblingRect = current as RectTransform;
			if (siblingRect != null && seen.Add(siblingRect)) {
				_portraitShiftTargets.Add(new PortraitShiftTarget(siblingRect));
			}
		}

		if (_portraitShiftTargets.Count == 0) return;

		float portraitRight = portraitRect.localPosition.x + (1f - portraitRect.pivot.x) * portraitRect.rect.width;
		float maxActiveRight = float.NegativeInfinity;
		float maxAnyRight = float.NegativeInfinity;

		for (int i = 0; i < _portraitShiftTargets.Count; i++) {
			RectTransform rect = _portraitShiftTargets[i].Rect;
			float right = rect.localPosition.x + (1f - rect.pivot.x) * rect.rect.width;
			if (right > maxAnyRight) maxAnyRight = right;
			if (rect.gameObject.activeInHierarchy && right > maxActiveRight) maxActiveRight = right;
		}

		float referenceRight = float.IsNegativeInfinity(maxActiveRight) ? maxAnyRight : maxActiveRight;
		float delta = portraitRight - referenceRight;
		_portraitShiftX = delta > 1f ? delta : 0f;
	}

	/// <summary>
	/// Collapses or restores the horizontal space occupied by the portrait card so bottom-right
	/// telemetry panels slide flush into the corner when the portrait is hidden.
	/// </summary>
	private void ApplyPortraitCollapse(bool collapsed) {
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
		for (int i = 0; i < _portraitShiftTargets.Count; i++) {
			PortraitShiftTarget target = _portraitShiftTargets[i];
			if (target.Rect == null) continue;
			target.Rect.anchoredPosition = collapsed
				? target.OriginalAnchoredPos + new Vector2(_portraitShiftX, 0f)
				: target.OriginalAnchoredPos;
		}
	}
}
