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
/// Stepper row (<c>[←] VALUE [→]</c>) backed by embedded ISO arrow icons and a framed UIKit readout well.
/// </summary>
internal sealed class DoorStepperRow {
	public readonly GameObject Root;
	private readonly Button _prevBtn;
	private readonly DoorIconGraphic _prevIcon;
	private readonly Button _nextBtn;
	private readonly DoorIconGraphic _nextIcon;
	private readonly TextMeshProUGUI _valueLabel;

	public DoorStepperRow(
		GameObject root,
		Button prevBtn,
		DoorIconGraphic prevIcon,
		Button nextBtn,
		DoorIconGraphic nextIcon,
		TextMeshProUGUI valueLabel
	) {
		Root = root;
		_prevBtn = prevBtn;
		_prevIcon = prevIcon;
		_nextBtn = nextBtn;
		_nextIcon = nextIcon;
		_valueLabel = valueLabel;
	}

	/// <summary>Updates readout text, colour, and button interactability.</summary>
	public void SetState(string value, Color textColor, bool interactable) {
		_valueLabel.text = value ?? string.Empty;
		_valueLabel.color = textColor;
		DoorIconRowFactory.SetIconButtonState(_prevBtn, _prevIcon, DoorIconKind.ArrowLeft, ScreenVariant.Neutral, interactable);
		DoorIconRowFactory.SetIconButtonState(_nextBtn, _nextIcon, DoorIconKind.ArrowIn, ScreenVariant.Neutral, interactable);
	}
}

/// <summary>
/// Navigation button carrying a left-aligned label and a right-aligned ISO arrow chevron.
/// </summary>
internal sealed class DoorNavButton {
	public readonly Button Button;
	private readonly DoorIconGraphic _chevron;

	public DoorNavButton(Button button, DoorIconGraphic chevron) {
		Button = button;
		_chevron = chevron;
	}

	/// <summary>Updates label, variant, and interactable tinting.</summary>
	public void SetState(string label, ScreenVariant variant, bool interactable) {
		DoorButtonFactory.SetCompactButton(Button, label, variant, interactable);
		Color baseCol = ScreenTheme.GetVariantColors(variant).text;
		_chevron.color = interactable ? baseCol : UiTheme.WithAlpha(baseCol, 0.40f);
	}
}

/// <summary>
/// Reusable UIKit settings widgets (section headers, steppers, segmented pairs, and sub-page nav rows)
/// for portrait door displays.
/// </summary>
internal static class DoorSettingsWidgets {
	/// <summary>Creates a small muted uppercase section header.</summary>
	public static GameObject CreateSectionCaption(Transform parent, string text) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, text, 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.BottomLeft;
		label.characterSpacing = 1f;
		label.enableWordWrapping = false;
		label.raycastTarget = false;
		UiPrimitives.SetFixedHeight(label.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);
		return label.gameObject;
	}

	/// <summary>Creates a grouped section container with a muted caption above its controls.</summary>
	public static GameObject CreateSection(Transform parent, string name, string caption, float spacing = 5f) {
		GameObject section = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			section.GetComponent<VerticalLayoutGroup>(), spacing: spacing, padding: new RectOffset(0, 0, 2, 2));
		LayoutElement le = section.GetComponent<LayoutElement>();
		le.flexibleWidth = 1f;
		le.flexibleHeight = 0f;
		CreateSectionCaption(section.transform, caption);
		return section;
	}

	/// <summary>Creates a full-width UIKit checkbox row.</summary>
	public static Toggle CreateCheckboxRow(Transform parent, string label, Action<bool> onChanged) {
		Toggle toggle = ScreenButtonBuilder.CreateCheckbox(
			parent, label, initialValue: true, onChanged: onChanged, width: -1f, height: 30f, fontSize: 12f);
		LayoutElement le = toggle.GetComponent<LayoutElement>();
		if (le != null) {
			le.flexibleWidth = 1f;
			le.preferredWidth = -1f;
		}
		return toggle;
	}

	/// <summary>Creates a 2-way side-by-side segmented button row (e.g. INSIDE / OUTSIDE).</summary>
	public static (GameObject Row, Button LeftBtn, Button RightBtn) CreateSegmentedPair(
		Transform parent,
		string leftText,
		string rightText,
		Action onLeft,
		Action onRight
	) {
		GameObject row = ScreenBuilder.CreateRow(parent, $"Seg_{leftText}_{rightText}", height: 34f, spacing: 6f);
		Button left = CreateCompactSegment(row.transform, leftText, onLeft);
		Button right = CreateCompactSegment(row.transform, rightText, onRight);
		return (row, left, right);
	}

	private static Button CreateCompactSegment(Transform parent, string text, Action onClick) {
		Button btn = ScreenButtonBuilder.Create(parent, text, onClick, height: 34f, variant: ScreenVariant.Neutral);
		Transform titleTf = btn.transform.Find("TitleLabel");
		if (titleTf != null && titleTf.TryGetComponent(out TextMeshProUGUI title)) {
			title.enableAutoSizing = true;
			title.fontSizeMin = 9f;
			title.fontSizeMax = 12f;
		}
		return btn;
	}
}

/// <summary>
/// Stepper-row and chevron navigation-button builders for portrait door settings pages.
/// </summary>
internal static class DoorSettingsNavBuilder {
	/// <summary>Creates a <c>[←] VALUE [→]</c> stepper row using ISO arrow icons.</summary>
	public static DoorStepperRow CreateStepperRow(Transform parent, string name, Action onPrev, Action onNext) {
		GameObject row = ScreenBuilder.CreateRow(parent, name, height: 34f, spacing: 4f);
		var (prevBtn, prevIcon) = CreateStepperArrow(row.transform, "Prev", DoorIconKind.ArrowLeft, onPrev);

		GameObject well = ScreenLayoutBuilder.CreateWell(row.transform, "ValueWell", verticalLayout: false, padding: 4, spacing: 0f);
		LayoutElement wellLe = well.GetComponent<LayoutElement>();
		wellLe.flexibleWidth = 1f;
		wellLe.preferredHeight = 34f;
		wellLe.flexibleHeight = 0f;

		TextMeshProUGUI valueLabel = UiPrimitives.CreateCenteredLabel(well.transform, string.Empty, 12.5f, ScreenTheme.TextPrimary, paddingX: 4f, paddingY: 2f, style: FontStyles.Bold);
		valueLabel.enableAutoSizing = true;
		valueLabel.fontSizeMin = 8.5f;
		valueLabel.fontSizeMax = 12.5f;
		valueLabel.enableWordWrapping = false;
		valueLabel.overflowMode = TextOverflowModes.Ellipsis;

		var (nextBtn, nextIcon) = CreateStepperArrow(row.transform, "Next", DoorIconKind.ArrowIn, onNext);
		return new DoorStepperRow(row, prevBtn, prevIcon, nextBtn, nextIcon, valueLabel);
	}

	/// <summary>Creates a sub-page navigation button with a right-aligned ISO arrow chevron.</summary>
	public static DoorNavButton CreateNavButton(Transform parent, string label, Action onClick) {
		Button btn = ScreenButtonBuilder.Create(parent, label, onClick, height: 40f, variant: ScreenVariant.Neutral);
		Transform titleTf = btn.transform.Find("TitleLabel");
		if (titleTf != null && titleTf.TryGetComponent(out TextMeshProUGUI title)) {
			title.alignment = TextAlignmentOptions.MidlineLeft;
			title.enableAutoSizing = true;
			title.fontSizeMin = 9.5f;
			title.fontSizeMax = 13f;
			title.rectTransform.offsetMin = new Vector2(10f, 2f);
			title.rectTransform.offsetMax = new Vector2(-28f, -2f);
		}

		GameObject iconGo = UiPrimitives.CreateChild(btn.transform, "Chevron", typeof(RectTransform), typeof(DoorIconGraphic));
		RectTransform rt = iconGo.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(1f, 0.5f);
		rt.anchorMax = new Vector2(1f, 0.5f);
		rt.pivot = new Vector2(1f, 0.5f);
		rt.anchoredPosition = new Vector2(-10f, 0f);
		rt.sizeDelta = new Vector2(14f, 14f);

		DoorIconGraphic chevron = iconGo.GetComponent<DoorIconGraphic>();
		chevron.Kind = DoorIconKind.ArrowIn;
		chevron.color = ScreenTheme.GetVariantColors(ScreenVariant.Neutral).text;
		chevron.raycastTarget = false;
		return new DoorNavButton(btn, chevron);
	}

	private static (Button Button, DoorIconGraphic Icon) CreateStepperArrow(
		Transform parent,
		string name,
		DoorIconKind kind,
		Action onClick
	) {
		var (btn, icon) = DoorIconRowFactory.CreateIconButton(parent, name, kind, onClick, ScreenVariant.Neutral);
		UiPrimitives.SetFixedSize(btn.GetComponent<LayoutElement>(), width: 30f, height: 34f);
		RectTransform iconRt = icon.rectTransform;
		iconRt.offsetMin = new Vector2(8f, 9f);
		iconRt.offsetMax = new Vector2(-8f, -9f);
		return (btn, icon);
	}
}
