// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Shared uGUI thumbnail and label construction helpers for the diegetic fabricator terminal pages.
/// </summary>
internal static class FabricatorUiHelpers {
	/// <summary>
	/// Creates a centred aspect-preserving item thumbnail image (hidden until assigned a sprite).
	/// </summary>
	public static Image CreateThumbnailImage(Transform parent, string name, float size) {
		GameObject go = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image));
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.sizeDelta = new Vector2(size, size);
		Image img = go.GetComponent<Image>();
		img.preserveAspect = true;
		img.raycastTarget = false;
		img.enabled = false;
		return img;
	}

	/// <summary>
	/// Assigns <paramref name="sprite"/> to <paramref name="img"/> and toggles visibility when null.
	/// </summary>
	public static void SetThumbnail(Image img, Sprite sprite) {
		if (img == null) {
			return;
		}
		if (!ReferenceEquals(img.sprite, sprite)) {
			img.sprite = sprite;
		}
		bool shouldEnable = sprite != null;
		if (img.enabled != shouldEnable) {
			img.enabled = shouldEnable;
		}
	}

	/// <summary>
	/// Creates a centred, auto-sized bold hero label with ellipsis overflow and flexible width.
	/// </summary>
	public static TextMeshProUGUI CreateCenteredAutoLabel(
		Transform parent,
		string initialText,
		float maxSize,
		float minSize,
		Color color,
		float minHeight,
		float preferredHeight
	) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, initialText, maxSize, color, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.Center;
		label.enableWordWrapping = true;
		label.enableAutoSizing = true;
		label.fontSizeMin = minSize;
		label.fontSizeMax = maxSize;
		label.overflowMode = TextOverflowModes.Ellipsis;
		label.raycastTarget = false;
		LayoutElement le = label.gameObject.AddComponent<LayoutElement>();
		le.flexibleWidth = 1f;
		le.minHeight = minHeight;
		le.preferredHeight = preferredHeight;
		return label;
	}

	/// <summary>
	/// Creates a single-line non-raycast label with fixed height and flexible width.
	/// </summary>
	public static TextMeshProUGUI CreateSingleLineLabel(
		Transform parent,
		string initialText,
		float fontSize,
		Color color,
		float height,
		bool bold = false,
		bool centered = false
	) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(
			parent,
			initialText,
			fontSize,
			color,
			bold ? FontStyles.Bold : FontStyles.Normal
		);
		if (centered) {
			label.alignment = TextAlignmentOptions.Center;
		}
		label.enableWordWrapping = false;
		label.overflowMode = TextOverflowModes.Ellipsis;
		label.raycastTarget = false;
		UiPrimitives.SetFixedHeight(label.gameObject.AddComponent<LayoutElement>(), height, flexibleWidth: 1f);
		return label;
	}

	/// <summary>
	/// Applies auto-sizing ellipsis formatting to a recipe row or header label.
	/// </summary>
	public static void ConfigureAutoSizeEllipsis(TextMeshProUGUI label, float minSize, float maxSize) {
		if (label == null) {
			return;
		}
		label.enableWordWrapping = true;
		label.enableAutoSizing = true;
		label.fontSizeMin = minSize;
		label.fontSizeMax = maxSize;
		label.overflowMode = TextOverflowModes.Ellipsis;
	}
}
