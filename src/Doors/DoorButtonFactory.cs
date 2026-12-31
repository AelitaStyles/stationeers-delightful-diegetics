// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Resolved presentation state for a portrait door display's primary action pad.
/// </summary>
internal readonly struct DoorPrimaryPadState {
	public readonly string Title;
	public readonly ScreenVariant Variant;
	public readonly bool Interactable;
	public readonly DoorIconKind? Icon;
	public readonly DoorIconKind? SecondaryIcon;

	public DoorPrimaryPadState(
		string title,
		ScreenVariant variant,
		bool interactable,
		DoorIconKind? icon = null,
		DoorIconKind? secondaryIcon = null
	) {
		Title = title;
		Variant = variant;
		Interactable = interactable;
		Icon = icon;
		SecondaryIcon = secondaryIcon;
	}
}

/// <summary>
/// Button and action-pad factory helpers for portrait WorldSpace door displays.
/// </summary>
internal static class DoorButtonFactory {
	private const string PrimaryTitleName = "PrimaryTitle";
	private const string PrimaryIconName = "PrimaryIcon";
	private const string SecondaryIconName = "SecondaryIcon";

	/// <summary>
	/// Creates a flat <see cref="ScreenTheme"/> primary action pad with bold top-left title typography
	/// and optional vector status glyphs in the lower-right corner.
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

		CreatePadIcon(child.transform, PrimaryIconName, textCol);
		CreatePadIcon(child.transform, SecondaryIconName, textCol);

		return btn;
	}

	/// <summary>Updates a primary action pad from a resolved <see cref="DoorPrimaryPadState"/>.</summary>
	public static void SetPrimaryActionPadState(Button pad, DoorPrimaryPadState state) =>
		SetPrimaryActionPadState(pad, state.Variant, state.Title, state.Icon, state.SecondaryIcon);

	/// <summary>Updates the colour variant, top-left title, and optional primary/secondary status glyphs on a primary action pad.</summary>
	public static void SetPrimaryActionPadState(
		Button pad,
		ScreenVariant variant,
		string title,
		DoorIconKind? iconKind = null,
		DoorIconKind? secondaryIconKind = null
	) {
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

		ApplyPadIcon(pad.transform.Find(PrimaryIconName), iconKind, textCol, new Vector2(-12f, 12f));
		Vector2 secondaryPos = iconKind.HasValue ? new Vector2(-66f, 12f) : new Vector2(-12f, 12f);
		ApplyPadIcon(pad.transform.Find(SecondaryIconName), secondaryIconKind, textCol, secondaryPos);
	}

	private static void CreatePadIcon(Transform parent, string name, Color color) {
		GameObject iconGo = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(DoorIconGraphic));
		RectTransform iconRt = iconGo.GetComponent<RectTransform>();
		iconRt.anchorMin = new Vector2(1f, 0f);
		iconRt.anchorMax = new Vector2(1f, 0f);
		iconRt.pivot = new Vector2(1f, 0f);
		iconRt.anchoredPosition = new Vector2(-12f, 12f);
		iconRt.sizeDelta = new Vector2(46f, 46f);
		DoorIconGraphic icon = iconGo.GetComponent<DoorIconGraphic>();
		icon.color = color;
		icon.raycastTarget = false;
		iconGo.SetActive(false);
	}

	private static void ApplyPadIcon(Transform iconTf, DoorIconKind? kind, Color color, Vector2 position) {
		if (iconTf == null || !iconTf.TryGetComponent(out DoorIconGraphic icon)) {
			return;
		}
		bool show = kind.HasValue;
		if (iconTf.gameObject.activeSelf != show) {
			iconTf.gameObject.SetActive(show);
		}
		if (!show) {
			return;
		}
		icon.Kind = kind.Value;
		icon.color = color;
		icon.rectTransform.anchoredPosition = position;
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
