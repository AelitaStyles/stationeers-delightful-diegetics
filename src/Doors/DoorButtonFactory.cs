// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Button and action-pad factory helpers for portrait WorldSpace door displays.
/// </summary>
internal static class DoorButtonFactory {
	private const string PrimaryTitleName = "PrimaryTitle";
	private const string PrimaryIconName = "PrimaryIcon";

	/// <summary>
	/// Creates a flat <see cref="ScreenTheme"/> primary action pad with bold top-left title typography
	/// and an optional vector status glyph in the lower area.
	/// </summary>
	public static Button CreatePrimaryActionPad(
		Transform parent,
		string initialTitle,
		Action onClick,
		ScreenVariant variant
	) {
		GameObject child = UiPrimitives.CreateChild(
			parent, "PrimaryActionPad", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));

		Image bg = UiPrimitives.ConfigureSlicedImage(child.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		Button btn = UiPrimitives.ConfigureButton(child.GetComponent<Button>(), bg, ScreenTheme.InteractiveColors(variant), onClick);
		ScreenAudio.Attach(child);
		ScreenLayoutBuilder.SetFlexibleLayout(child.GetComponent<LayoutElement>(), 1f, 1f);

		Color textCol = ScreenTheme.GetVariantColors(variant).text;
		TextMeshProUGUI title = CreatePadOverlayLabel(
			child.transform, PrimaryTitleName, initialTitle, 26f, 13f, textCol, TextAlignmentOptions.TopLeft,
			offsetMin: new Vector2(10f, 10f), offsetMax: new Vector2(-10f, -10f), wrap: true);
		title.lineSpacing = -8f;

		GameObject iconGo = UiPrimitives.CreateChild(child.transform, PrimaryIconName, typeof(RectTransform), typeof(DoorIconGraphic));
		RectTransform iconRt = iconGo.GetComponent<RectTransform>();
		iconRt.anchorMin = new Vector2(1f, 0f);
		iconRt.anchorMax = new Vector2(1f, 0f);
		iconRt.pivot = new Vector2(1f, 0f);
		iconRt.anchoredPosition = new Vector2(-12f, 12f);
		iconRt.sizeDelta = new Vector2(46f, 46f);
		DoorIconGraphic icon = iconGo.GetComponent<DoorIconGraphic>();
		icon.color = textCol;
		icon.raycastTarget = false;
		iconGo.SetActive(false);

		return btn;
	}

	/// <summary>Updates the colour variant, top-left title, and optional status glyph on a primary action pad.</summary>
	public static void SetPrimaryActionPadState(Button pad, ScreenVariant variant, string title, DoorIconKind? iconKind = null) {
		if (pad == null) {
			return;
		}
		pad.colors = ScreenTheme.InteractiveColors(variant);
		Color textCol = ScreenTheme.GetVariantColors(variant).text;

		Transform titleTf = pad.transform.Find(PrimaryTitleName);
		if (titleTf != null && titleTf.TryGetComponent(out TextMeshProUGUI titleLabel)) {
			titleLabel.text = (title ?? string.Empty).ToUpperInvariant();
			titleLabel.color = textCol;
		}

		Transform iconTf = pad.transform.Find(PrimaryIconName);
		if (iconTf != null && iconTf.TryGetComponent(out DoorIconGraphic icon)) {
			bool showIcon = iconKind.HasValue;
			if (iconTf.gameObject.activeSelf != showIcon) {
				iconTf.gameObject.SetActive(showIcon);
			}
			if (showIcon) {
				icon.Kind = iconKind.Value;
				icon.color = textCol;
			}
		}
	}

	/// <summary>Creates a two-line auto-sizing option button for the permissions sub-view.</summary>
	public static Button CreateOptionButton(Transform parent, string initialText, Action onClick, float height = 58f) {
		Button btn = ScreenButtonBuilder.Create(parent, initialText, onClick, height: height, variant: ScreenVariant.Neutral);
		Transform labelTf = btn.transform.Find("TitleLabel");
		if (labelTf != null && labelTf.TryGetComponent(out TextMeshProUGUI label)) {
			label.enableWordWrapping = true;
			label.enableAutoSizing = true;
			label.fontSizeMin = 9f;
			label.fontSizeMax = 13.5f;
			label.overflowMode = TextOverflowModes.Ellipsis;
		}
		return btn;
	}

	/// <summary>Applies label, visual variant, and interactable state to a compact portrait button.</summary>
	public static void SetCompactButton(Button btn, string label, ScreenVariant variant, bool interactable) {
		btn.interactable = interactable;
		ScreenButtonBuilder.SetLabel(btn, label);
		ScreenButtonBuilder.SetVariant(btn, variant);
	}

	private static TextMeshProUGUI CreatePadOverlayLabel(
		Transform parent,
		string name,
		string text,
		float maxSize,
		float minSize,
		Color color,
		TextAlignmentOptions alignment,
		Vector2 offsetMin,
		Vector2 offsetMax,
		bool wrap
	) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, text, maxSize, color, FontStyles.Bold);
		label.gameObject.name = name;
		RectTransform rt = label.rectTransform;
		UiPrimitives.StretchFull(rt);
		rt.offsetMin = offsetMin;
		rt.offsetMax = offsetMax;
		label.alignment = alignment;
		label.enableWordWrapping = wrap;
		label.enableAutoSizing = true;
		label.fontSizeMin = minSize;
		label.fontSizeMax = maxSize;
		label.overflowMode = TextOverflowModes.Ellipsis;
		label.raycastTarget = false;
		return label;
	}
}
