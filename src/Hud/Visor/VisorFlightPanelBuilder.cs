// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Constructs the contextual EVA jetpack flight brackets flanking the crosshair for <see cref="VisorHudBuilder"/>.
/// </summary>
internal static class VisorFlightPanelBuilder {
	/// <summary>
	/// Builds the contextual EVA jetpack flight brackets flanking the crosshair (hidden until jetpack is active).
	/// </summary>
	public static void BuildFlightHud(RectTransform root, VisorHudBuilder.HudElements ui) {
		GameObject container = UiPrimitives.CreateChild(root, "FlightHud", typeof(RectTransform), typeof(CanvasGroup));
		UiPrimitives.StretchFull(container.GetComponent<RectTransform>());
		ui.FlightRoot = container;
		ui.FlightGroup = container.GetComponent<CanvasGroup>();
		ui.FlightGroup.alpha = 0f;

		BuildFlightVectorIcon(container.transform, ui);
		BuildFlightLeftBracket(container.transform, ui);
		BuildFlightRightBracket(container.transform, ui);

		container.SetActive(false);
	}

	private static void BuildFlightVectorIcon(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject fpvGo = UiPrimitives.CreateChild(parent, "FlightVector", typeof(RectTransform), typeof(Image));
		RectTransform fpvRect = fpvGo.GetComponent<RectTransform>();
		fpvRect.anchorMin = new Vector2(0.5f, 0.5f);
		fpvRect.anchorMax = new Vector2(0.5f, 0.5f);
		fpvRect.pivot = new Vector2(0.5f, 0.5f);
		fpvRect.anchoredPosition = Vector2.zero;
		fpvRect.sizeDelta = new Vector2(20f, 20f);
		Image fpvImg = fpvGo.GetComponent<Image>();
		fpvImg.sprite = VisorIconSprites.Prograde;
		fpvImg.preserveAspect = true;
		fpvImg.color = Color.clear;
		fpvImg.raycastTarget = false;
		ui.FlightVectorRect = fpvRect;
		ui.FlightVectorIcon = fpvImg;
	}

	private static void BuildFlightLeftBracket(Transform parent, VisorHudBuilder.HudElements ui) {
		const float railOffsetX = 128f;
		const float halfRail = VisorHudBuilder.FlightRailHeight * 0.5f;

		GameObject left = UiPrimitives.CreateChild(parent, "FlightLeft", typeof(RectTransform));
		RectTransform leftRect = left.GetComponent<RectTransform>();
		leftRect.anchorMin = new Vector2(0.5f, 0.5f);
		leftRect.anchorMax = new Vector2(0.5f, 0.5f);
		leftRect.pivot = new Vector2(0.5f, 0.5f);
		leftRect.anchoredPosition = new Vector2(-railOffsetX, 0f);
		leftRect.sizeDelta = new Vector2(86f, VisorHudBuilder.FlightRailHeight + 16f);
		VisorHudUiPrimitives.ApplyVisorCurve(leftRect, new Vector3(0f, -10f, 0f), zPullForward: 14f);
		ui.FlightLeftRect = leftRect;

		VisorHudUiPrimitives.CreateLine(left.transform, "VRail", new Vector2(1f, 0.5f), new Vector2(-2f, 0f), new Vector2(1.25f, VisorHudBuilder.FlightRailHeight), VisorHudBuilder.AmberDim);
		VisorHudUiPrimitives.CreateLine(left.transform, "TickTop", new Vector2(1f, 0.5f), new Vector2(-5f, halfRail), new Vector2(6f, 1.25f), VisorHudBuilder.AmberDim);
		VisorHudUiPrimitives.CreateLine(left.transform, "TickMid", new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(8f, 1.5f), VisorHudBuilder.AmberPrimary);
		VisorHudUiPrimitives.CreateLine(left.transform, "TickBot", new Vector2(1f, 0.5f), new Vector2(-5f, -halfRail), new Vector2(6f, 1.25f), VisorHudBuilder.AmberDim);
		VisorHudUiPrimitives.CreateLine(left.transform, "TickQ1", new Vector2(1f, 0.5f), new Vector2(-4f, halfRail * 0.5f), new Vector2(4f, 1f), VisorHudBuilder.AmberDim);
		VisorHudUiPrimitives.CreateLine(left.transform, "TickQ3", new Vector2(1f, 0.5f), new Vector2(-4f, -halfRail * 0.5f), new Vector2(4f, 1f), VisorHudBuilder.AmberDim);

		Image caret = VisorHudUiPrimitives.CreateLine(left.transform, "VSpeedCaret", new Vector2(1f, 0.5f), new Vector2(1f, 0f), new Vector2(6f, 2.5f), VisorHudBuilder.AmberPrimary);
		ui.FlightVSpeedCaret = caret.rectTransform;

		ui.FlightVSpeedText = CreateAnchoredFlightLabel(left.transform, "VSpeed", "0.0", VisorHudBuilder.FontSecondary, VisorHudBuilder.AmberPrimary, TextAlignmentOptions.MidlineRight, new Vector2(1f, 0.5f), new Vector2(-12f, 9f), new Vector2(72f, 17f));
		ui.FlightSpeedText = CreateAnchoredFlightLabel(left.transform, "Speed", "0.0 m/s", VisorHudBuilder.FontHeader, VisorHudBuilder.AmberSecondary, TextAlignmentOptions.MidlineRight, new Vector2(1f, 0.5f), new Vector2(-12f, -9f), new Vector2(72f, 15f));
	}

	private static void BuildFlightRightBracket(Transform parent, VisorHudBuilder.HudElements ui) {
		const float railOffsetX = 128f;
		const float halfRail = VisorHudBuilder.FlightRailHeight * 0.5f;

		GameObject right = UiPrimitives.CreateChild(parent, "FlightRight", typeof(RectTransform));
		RectTransform rightRect = right.GetComponent<RectTransform>();
		rightRect.anchorMin = new Vector2(0.5f, 0.5f);
		rightRect.anchorMax = new Vector2(0.5f, 0.5f);
		rightRect.pivot = new Vector2(0.5f, 0.5f);
		rightRect.anchoredPosition = new Vector2(railOffsetX, 0f);
		rightRect.sizeDelta = new Vector2(86f, VisorHudBuilder.FlightRailHeight + 16f);
		VisorHudUiPrimitives.ApplyVisorCurve(rightRect, new Vector3(0f, 10f, 0f), zPullForward: 14f);
		ui.FlightRightRect = rightRect;

		VisorHudUiPrimitives.CreateLine(right.transform, "PropTrack", new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(3.5f, VisorHudBuilder.FlightRailHeight), VisorHudBuilder.AmberUnlit);
		VisorHudUiPrimitives.CreateLine(right.transform, "RTickTop", new Vector2(0f, 0.5f), new Vector2(5f, halfRail), new Vector2(6f, 1.25f), VisorHudBuilder.AmberDim);
		VisorHudUiPrimitives.CreateLine(right.transform, "RTickBot", new Vector2(0f, 0.5f), new Vector2(5f, -halfRail), new Vector2(6f, 1.25f), VisorHudBuilder.AmberDim);

		GameObject fillGo = UiPrimitives.CreateChild(right.transform, "PropFill", typeof(RectTransform), typeof(Image));
		RectTransform fillRect = fillGo.GetComponent<RectTransform>();
		fillRect.anchorMin = new Vector2(0f, 0.5f);
		fillRect.anchorMax = new Vector2(0f, 0.5f);
		fillRect.pivot = new Vector2(0.5f, 0f);
		fillRect.anchoredPosition = new Vector2(2f, -halfRail);
		fillRect.sizeDelta = new Vector2(3.5f, VisorHudBuilder.FlightRailHeight);
		Image fillImg = fillGo.GetComponent<Image>();
		fillImg.color = VisorHudBuilder.AmberPrimary;
		fillImg.raycastTarget = false;
		ui.FlightPropFill = fillRect;
		ui.FlightPropFillImage = fillImg;

		GameObject iconGo = UiPrimitives.CreateChild(right.transform, "ThrusterIcon", typeof(RectTransform), typeof(Image));
		RectTransform iconRect = iconGo.GetComponent<RectTransform>();
		iconRect.anchorMin = new Vector2(0f, 0.5f);
		iconRect.anchorMax = new Vector2(0f, 0.5f);
		iconRect.pivot = new Vector2(0f, 0.5f);
		iconRect.anchoredPosition = new Vector2(12f, 25f);
		iconRect.sizeDelta = new Vector2(16.5f, 16.5f);
		Image iconImg = iconGo.GetComponent<Image>();
		iconImg.sprite = VisorIconSprites.Thruster;
		iconImg.preserveAspect = true;
		iconImg.color = VisorHudBuilder.AmberPrimary;
		iconImg.raycastTarget = false;
		ui.FlightThrusterIcon = iconImg;

		ui.FlightThrustText = CreateAnchoredFlightLabel(right.transform, "Thrust", "100%", VisorHudBuilder.FontSecondary, VisorHudBuilder.AmberPrimary, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(12f, 5f), new Vector2(72f, 17f));
		ui.FlightPropText = CreateAnchoredFlightLabel(right.transform, "Prop", "0.0 MPa", VisorHudBuilder.FontHeader, VisorHudBuilder.AmberSecondary, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(12f, -13f), new Vector2(72f, 15f));
	}

	private static TextMeshProUGUI CreateAnchoredFlightLabel(
		Transform parent,
		string name,
		string text,
		float fontSize,
		Color color,
		TextAlignmentOptions alignment,
		Vector2 anchor,
		Vector2 pos,
		Vector2 size
	) {
		TextMeshProUGUI label = VisorHudUiPrimitives.CreateVisorText(parent, name, text, fontSize, color, FontStyles.Bold, alignment);
		RectTransform rect = label.rectTransform;
		rect.anchorMin = anchor;
		rect.anchorMax = anchor;
		rect.pivot = anchor;
		rect.anchoredPosition = pos;
		rect.sizeDelta = size;
		return label;
	}
}
