// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Manages subtle crosshair tooltip centring/tinting and centre reticle amber tinting
/// for <see cref="DiegeticHudController"/>.
/// </summary>
internal sealed class DiegeticTooltipStyler {
	private const float CrosshairTooltipOffsetY = -28f;
	private static readonly Color AmberTooltipBg = UiTheme.Rgb(8, 5, 2, 0.94f);
	private static readonly Color NeutralTooltipBg = UiTheme.Rgb(7, 9, 13, 0.94f);
	private static readonly Color AmberTooltipBorder = UiTheme.Rgb(255, 182, 62, 0.44f);
	private static readonly Color NeutralTooltipBorder = UiTheme.Rgb(180, 198, 218, 0.36f);

	/// <summary>Records a UI graphic, its owning <see cref="UiComponentRenderer"/>, and its original colour/alignment.</summary>
	private sealed class GraphicColorRecord {
		public readonly Graphic Graphic;
		public readonly UiComponentRenderer Owner;
		public readonly Color OriginalColor;
		public readonly TextMeshProUGUI Text;
		public readonly TextAlignmentOptions OriginalTextAlignment;

		public GraphicColorRecord(Graphic graphic, UiComponentRenderer owner) {
			Graphic = graphic;
			Owner = owner;
			OriginalColor = graphic.color;
			Text = graphic as TextMeshProUGUI;
			OriginalTextAlignment = Text != null ? Text.alignment : TextAlignmentOptions.TopLeft;
		}
	}

	/// <summary>Records a <see cref="VerticalLayoutGroup"/> and its original child alignment.</summary>
	private sealed class LayoutAlignmentRecord {
		public readonly VerticalLayoutGroup Group;
		public readonly TextAnchor OriginalAlignment;

		public LayoutAlignmentRecord(VerticalLayoutGroup group) {
			Group = group;
			OriginalAlignment = group.childAlignment;
		}
	}

	private readonly List<GraphicColorRecord> _tooltipBgGraphics = new();
	private readonly List<GraphicColorRecord> _tooltipTextGraphics = new();
	private readonly List<LayoutAlignmentRecord> _tooltipLayoutGroups = new();
	private readonly List<GraphicColorRecord> _crosshairGraphics = new();

	private Tooltip _tooltipRef;
	private Vector2 _tooltipOriginalOffset;
	private LayoutElement _tooltipHotkeysLayoutElement;
	private bool _tooltipHotkeysOriginalIgnoreLayout;
	private Outline _tooltipBorder;
	private bool _tooltipBorderOriginalEnabled;
	private bool _tooltipStyled;
	private bool _crosshairTinted;

	/// <summary>Returns <c>true</c> if <paramref name="tooltip"/> is the currently tracked tooltip instance.</summary>
	public bool IsTrackedTooltip(Tooltip tooltip) => ReferenceEquals(_tooltipRef, tooltip);

	/// <summary>Captures tooltip and crosshair graphics from <paramref name="invMgr"/>.</summary>
	public void Resolve(InventoryManager invMgr) {
		ResolveTooltipStyling(invMgr);
		ResolveCrosshairTint(invMgr);
	}

	/// <summary>Restores both tooltip styling and crosshair tinting to vanilla defaults.</summary>
	public void RestoreAll() {
		RestoreTooltipStyling();
		UpdateCrosshairTint(false);
	}

	/// <summary>Clears all cached references.</summary>
	public void Clear() {
		_tooltipBgGraphics.Clear();
		_tooltipTextGraphics.Clear();
		_tooltipLayoutGroups.Clear();
		_crosshairGraphics.Clear();
		_tooltipRef = null;
		_tooltipHotkeysLayoutElement = null;
		_tooltipBorder = null;
		_tooltipStyled = false;
		_crosshairTinted = false;
	}

	/// <summary>
	/// Centres the hover tooltip beneath the crosshair with subtle translucent styling (and amber tint when
	/// the helmet/biometrics optical HUD is active), or restores its vanilla layout and colours.
	/// </summary>
	public void UpdateCrosshairTooltip(bool enableSubtle) {
		if (_tooltipRef == null) return;

		if (!enableSubtle) {
			RestoreTooltipStyling();
			return;
		}

		if (!_tooltipStyled) {
			ApplyInitialTooltipLayout();
		}

		// UiComponentRenderer hides inactive sub-elements by setting Graphic.color.a = 0 without
		// disabling GameObjects; never touch alpha on hidden renderers or ghost bars stay on screen.
		if (!IsTooltipPanelVisible()) {
			ClearGhostTooltipBackground();
			return;
		}

		ApplyTooltipColors(HelmetVisorHudController.IsOpticalHudActive);
		PositionTooltipUnderCrosshair();
	}

	/// <summary>
	/// Tints the vanilla centre crosshair warm amber when the visor HUD is active, or restores its original colour.
	/// </summary>
	public void UpdateCrosshairTint(bool amber) {
		if (_crosshairGraphics.Count == 0) return;

		if (!amber) {
			RestoreCrosshairTint();
			return;
		}

		if (_crosshairTinted) return;
		_crosshairTinted = true;
		Color tint = UiTheme.Rgb(255, 192, 88, 0.88f);
		for (int i = 0; i < _crosshairGraphics.Count; i++) {
			Graphic g = _crosshairGraphics[i].Graphic;
			if (g != null) g.color = tint;
		}
	}

	private void RestoreCrosshairTint() {
		if (!_crosshairTinted) return;
		_crosshairTinted = false;
		for (int i = 0; i < _crosshairGraphics.Count; i++) {
			GraphicColorRecord rec = _crosshairGraphics[i];
			if (rec.Graphic != null) {
				rec.Graphic.color = rec.OriginalColor;
			}
		}
	}

	private void ResolveTooltipStyling(InventoryManager invMgr) {
		_tooltipRef = null;
		_tooltipHotkeysLayoutElement = null;
		_tooltipBorder = null;
		_tooltipBgGraphics.Clear();
		_tooltipTextGraphics.Clear();
		_tooltipLayoutGroups.Clear();
		_tooltipStyled = false;

		Tooltip tip = invMgr != null ? invMgr.TooltipRef : null;
		if (tip == null) return;

		_tooltipRef = tip;
		_tooltipOriginalOffset = tip._offset;

		ResolveTooltipHotkeysLayout(tip);
		ResolveTooltipBorder(tip);

		GameObject panelRoot = tip.FullToolTipPanel != null ? tip.FullToolTipPanel.gameObject : tip.gameObject;
		UiComponentRenderer[] allRenderers = tip.GetComponentsInChildren<UiComponentRenderer>(includeInactive: true);

		CollectTooltipBgGraphics(tip, panelRoot, allRenderers);
		CollectTooltipTextGraphics(tip, panelRoot, allRenderers);
		CollectTooltipLayoutGroups(tip, panelRoot);
	}

	private void ResolveTooltipHotkeysLayout(Tooltip tip) {
		if (tip.FullToolTipHotKeys == null) return;
		GameObject hkGo = tip.FullToolTipHotKeys.gameObject;
		_tooltipHotkeysLayoutElement = hkGo.GetComponent<LayoutElement>();
		if (_tooltipHotkeysLayoutElement == null) {
			_tooltipHotkeysLayoutElement = hkGo.AddComponent<LayoutElement>();
			_tooltipHotkeysOriginalIgnoreLayout = false;
		} else {
			_tooltipHotkeysOriginalIgnoreLayout = _tooltipHotkeysLayoutElement.ignoreLayout;
		}
	}

	private void ResolveTooltipBorder(Tooltip tip) {
		if (tip.TooltipBackground == null) return;
		GameObject bgGo = tip.TooltipBackground.gameObject;
		_tooltipBorder = bgGo.GetComponent<Outline>();
		if (_tooltipBorder == null) {
			_tooltipBorder = bgGo.AddComponent<Outline>();
			_tooltipBorder.effectDistance = new Vector2(1f, -1f);
			_tooltipBorder.useGraphicAlpha = true;
			_tooltipBorder.enabled = false;
			_tooltipBorderOriginalEnabled = false;
		} else {
			_tooltipBorderOriginalEnabled = _tooltipBorder.enabled;
		}
	}

	private void CollectTooltipBgGraphics(Tooltip tip, GameObject panelRoot, UiComponentRenderer[] allRenderers) {
		if (tip.TooltipBackground != null) {
			_tooltipBgGraphics.Add(new GraphicColorRecord(
				tip.TooltipBackground,
				FindOwningRenderer(allRenderers, tip.TooltipBackground)
			));
		}

		Image[] images = panelRoot.GetComponentsInChildren<Image>(includeInactive: true);
		Transform hotkeysTf = tip.FullToolTipHotKeys != null ? tip.FullToolTipHotKeys.transform : null;
		for (int i = 0; i < images.Length; i++) {
			Image img = images[i];
			if (ShouldSkipTooltipImage(img, tip, hotkeysTf)) continue;
			_tooltipBgGraphics.Add(new GraphicColorRecord(img, FindOwningRenderer(allRenderers, img)));
		}
	}

	private static bool ShouldSkipTooltipImage(Image img, Tooltip tip, Transform hotkeysTf) {
		if (img == null || ReferenceEquals(img, tip.TooltipBackground) || img == tip.TooltipSliderFill) {
			return true;
		}
		return hotkeysTf != null && img.transform.IsChildOf(hotkeysTf);
	}

	private void CollectTooltipTextGraphics(Tooltip tip, GameObject panelRoot, UiComponentRenderer[] allRenderers) {
		TextMeshProUGUI[] texts = panelRoot.GetComponentsInChildren<TextMeshProUGUI>(includeInactive: true);
		Transform hotkeysTf = tip.FullToolTipHotKeys != null ? tip.FullToolTipHotKeys.transform : null;
		for (int i = 0; i < texts.Length; i++) {
			TextMeshProUGUI tmp = texts[i];
			if (tmp == null) continue;
			if (hotkeysTf != null && tmp.transform.IsChildOf(hotkeysTf)) continue;
			_tooltipTextGraphics.Add(new GraphicColorRecord(tmp, FindOwningRenderer(allRenderers, tmp)));
		}
	}

	private void CollectTooltipLayoutGroups(Tooltip tip, GameObject panelRoot) {
		VerticalLayoutGroup rootVlg = panelRoot.GetComponent<VerticalLayoutGroup>();
		if (rootVlg != null) {
			_tooltipLayoutGroups.Add(new LayoutAlignmentRecord(rootVlg));
		}

		Transform panelTransform = panelRoot.transform;
		Transform hotkeysTf = tip.FullToolTipHotKeys != null ? tip.FullToolTipHotKeys.transform : null;
		for (int i = 0; i < panelTransform.childCount; i++) {
			Transform child = panelTransform.GetChild(i);
			if (hotkeysTf != null && child.IsChildOf(hotkeysTf)) continue;
			VerticalLayoutGroup childVlg = child.GetComponent<VerticalLayoutGroup>();
			if (childVlg != null) {
				_tooltipLayoutGroups.Add(new LayoutAlignmentRecord(childVlg));
			}
		}
	}

	private static UiComponentRenderer FindOwningRenderer(UiComponentRenderer[] renderers, Graphic graphic) {
		UiComponentRenderer matched = graphic switch {
			Image img => FindImageOwner(renderers, img),
			TextMeshProUGUI tmp => FindTextOwner(renderers, tmp),
			_ => null
		};
		return matched != null ? matched : graphic.GetComponentInParent<UiComponentRenderer>();
	}

	private static UiComponentRenderer FindImageOwner(UiComponentRenderer[] renderers, Image img) {
		for (int i = 0; i < renderers.Length; i++) {
			if (ContainsReference(renderers[i].ImageComponents, img)) return renderers[i];
		}
		return null;
	}

	private static UiComponentRenderer FindTextOwner(UiComponentRenderer[] renderers, TextMeshProUGUI tmp) {
		for (int i = 0; i < renderers.Length; i++) {
			if (ContainsReference(renderers[i].TextComponents, tmp)) return renderers[i];
		}
		return null;
	}

	private static bool ContainsReference<T>(T[] items, T target) where T : class {
		if (items == null) return false;
		for (int i = 0; i < items.Length; i++) {
			if (ReferenceEquals(items[i], target)) return true;
		}
		return false;
	}

	private void ApplyInitialTooltipLayout() {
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

	private bool IsTooltipPanelVisible() =>
		(_tooltipRef.UiComponentRenderer == null || _tooltipRef.UiComponentRenderer.IsVisible)
		&& (_tooltipRef.FullToolTipPanel == null || _tooltipRef.FullToolTipPanel.IsVisible);

	private void ClearGhostTooltipBackground() {
		if (_tooltipBorder != null) {
			_tooltipBorder.enabled = false;
		}
		if (_tooltipRef.TooltipBackground == null || _tooltipRef.TooltipBackground.color.a <= 0.001f) return;
		if (_tooltipRef.UiComponentRenderer != null) {
			_tooltipRef.UiComponentRenderer.RefreshVisible(forceRefresh: true);
		}
		if (_tooltipRef.TooltipBackground.color.a > 0.001f) {
			Color col = _tooltipRef.TooltipBackground.color;
			col.a = 0f;
			_tooltipRef.TooltipBackground.color = col;
		}
	}

	private void ApplyTooltipColors(bool amber) {
		Color bgCol = amber ? AmberTooltipBg : NeutralTooltipBg;
		for (int i = 0; i < _tooltipBgGraphics.Count; i++) {
			GraphicColorRecord rec = _tooltipBgGraphics[i];
			if (IsVisibleGraphic(rec)) {
				rec.Graphic.color = bgCol;
			}
		}

		ApplyTooltipBorder(amber);

		for (int i = 0; i < _tooltipTextGraphics.Count; i++) {
			GraphicColorRecord rec = _tooltipTextGraphics[i];
			if (!IsVisibleGraphic(rec)) continue;
			Color rgb = amber ? VisorHudBuilder.AmberPrimary : rec.OriginalColor;
			rec.Graphic.color = new Color(rgb.r, rgb.g, rgb.b, 1.00f);
		}
	}

	private void ApplyTooltipBorder(bool amber) {
		if (_tooltipBorder == null) return;
		bool bgVisible = _tooltipRef.TooltipBackground != null && _tooltipRef.TooltipBackground.color.a > 0.001f;
		_tooltipBorder.enabled = bgVisible;
		if (bgVisible) {
			_tooltipBorder.effectColor = amber ? AmberTooltipBorder : NeutralTooltipBorder;
		}
	}

	private static bool IsVisibleGraphic(GraphicColorRecord rec) =>
		rec.Graphic != null
		&& (rec.Owner == null || rec.Owner.IsVisible)
		&& rec.Graphic.color.a > 0.001f;

	private void PositionTooltipUnderCrosshair() {
		if (_tooltipRef.TooltipFollowMouse || _tooltipRef.RectTransform == null) return;

		_tooltipRef._offset = new Vector2(0f, CrosshairTooltipOffsetY);
		RectTransform panelRect = _tooltipRef.FullToolTipPanel != null
			? _tooltipRef.FullToolTipPanel.transform as RectTransform
			: _tooltipRef.TooltipTransform;
		if (panelRect == null) return;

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

	private void RestoreTooltipStyling() {
		if (!_tooltipStyled) return;
		_tooltipStyled = false;

		RestoreTooltipLayout();
		RestoreTooltipGraphics();
		RefreshRestoredTooltip();
	}

	private void RestoreTooltipLayout() {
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
	}

	private void RestoreTooltipGraphics() {
		if (_tooltipBorder != null) {
			_tooltipBorder.enabled = _tooltipBorderOriginalEnabled;
		}
		for (int i = 0; i < _tooltipBgGraphics.Count; i++) {
			RestoreGraphicColor(_tooltipBgGraphics[i]);
		}
		for (int i = 0; i < _tooltipTextGraphics.Count; i++) {
			GraphicColorRecord rec = _tooltipTextGraphics[i];
			if (rec.Text != null) {
				rec.Text.alignment = rec.OriginalTextAlignment;
			}
			RestoreGraphicColor(rec);
		}
	}

	private static void RestoreGraphicColor(GraphicColorRecord rec) {
		if (rec.Graphic == null) return;
		float a = rec.Graphic.color.a > 0.001f ? rec.OriginalColor.a : 0f;
		rec.Graphic.color = new Color(rec.OriginalColor.r, rec.OriginalColor.g, rec.OriginalColor.b, a);
	}

	private void RefreshRestoredTooltip() {
		if (_tooltipRef == null) return;
		if (_tooltipRef.UiComponentRenderer != null) {
			_tooltipRef.UiComponentRenderer.RefreshVisible(forceRefresh: true);
		}
		if (IsTooltipPanelVisible()) {
			_tooltipRef.UpdateOpacity();
		}
	}

	private void ResolveCrosshairTint(InventoryManager invMgr) {
		_crosshairGraphics.Clear();
		_crosshairTinted = false;

		GameObject cursorGo = invMgr != null ? invMgr.UiCursor : null;
		if (cursorGo == null) return;

		Graphic[] graphics = cursorGo.GetComponentsInChildren<Graphic>(includeInactive: true);
		for (int i = 0; i < graphics.Length; i++) {
			if (graphics[i] != null) {
				_crosshairGraphics.Add(new GraphicColorRecord(graphics[i], owner: null));
			}
		}
	}
}
