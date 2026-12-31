// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Constructs the bottom-right external atmosphere readout block and Emergency Suit legal disclaimer
/// for <see cref="VisorHudBuilder"/>.
/// </summary>
internal static class VisorExternalPanelBuilder {
	/// <summary>
	/// Builds the bottom-right external atmosphere readout block as a horizontal baseline mirror of <c>SUIT</c>,
	/// with the continuous solid status tab (<c>NOMINAL</c> / <c>EVA</c> / <c>DANGER</c>) flowing into the rule.
	/// </summary>
	public static void BuildBottomRightExternal(RectTransform root, VisorHudBuilder.HudElements ui) {
		GameObject col = UiPrimitives.CreateChild(root, "BottomRight", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(CanvasGroup));
		ui.ExternalGroup = col.GetComponent<CanvasGroup>();
		RectTransform rect = col.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(1f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(1f, 0f);
		rect.anchoredPosition = new Vector2(-38f, 34f);
		rect.sizeDelta = new Vector2(VisorHudBuilder.RightPanelWidth, 82f);
		VisorHudUiPrimitives.ApplyVisorCurve(rect, new Vector3(7f, 16f, 0f), zPullForward: 36f);
		ui.BottomRightRect = rect;

		VerticalLayoutGroup layout = col.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4.5f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerRight;

		BuildExternalHeaderRow(col.transform, ui);
		BuildExternalAtmosAndClock(col.transform, ui);
		BuildEmergencyDisclaimer(col.transform, ui);
	}

	private static void BuildExternalHeaderRow(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject headerRow = VisorHudUiPrimitives.CreateFullWidthStrip(parent, "ExtHeaderRow", VisorHudBuilder.RightPanelWidth, 17.5f, 0f);
		ui.ExternalHeaderRow = headerRow;
		HorizontalLayoutGroup hdrHlg = headerRow.GetComponent<HorizontalLayoutGroup>();
		hdrHlg.childControlHeight = false;
		hdrHlg.childAlignment = TextAnchor.LowerLeft;

		GameObject pillGo = UiPrimitives.CreateChild(
			headerRow.transform, "StatusPill", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
		pillGo.GetComponent<RectTransform>().sizeDelta = new Vector2(62f, 17.5f);
		LayoutElement pillLe = pillGo.GetComponent<LayoutElement>();
		pillLe.minHeight = 17.5f;
		pillLe.preferredHeight = 17.5f;
		pillLe.flexibleWidth = 0f;

		HorizontalLayoutGroup pillHlg = pillGo.GetComponent<HorizontalLayoutGroup>();
		pillHlg.padding = new RectOffset(7, 7, 1, 1);
		pillHlg.childControlWidth = true;
		pillHlg.childControlHeight = true;
		pillHlg.childForceExpandWidth = false;
		pillHlg.childForceExpandHeight = false;
		pillHlg.childAlignment = TextAnchor.MiddleCenter;

		ContentSizeFitter pillCsf = pillGo.GetComponent<ContentSizeFitter>();
		pillCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		pillCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		Image pillBg = pillGo.GetComponent<Image>();
		pillBg.color = UiTheme.Rgb(255, 172, 52, 0.72f);
		pillBg.raycastTarget = false;
		ui.ExternalStatusBg = pillBg;

		TextMeshProUGUI pillLbl = VisorHudUiPrimitives.CreateVisorText(pillGo.transform, "Label", "NOMINAL", VisorHudBuilder.FontSubUnit, VisorHudBuilder.DarkInk, FontStyles.Bold, TextAlignmentOptions.Center);
		pillLbl.characterSpacing = 1.2f;
		ui.ExternalStatusLabel = pillLbl;

		GameObject rightCol = UiPrimitives.CreateChild(headerRow.transform, "ExtHeaderRight", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		rightCol.GetComponent<RectTransform>().sizeDelta = new Vector2(140f, 17.5f);
		LayoutElement rightColLe = rightCol.GetComponent<LayoutElement>();
		rightColLe.flexibleWidth = 1f;
		rightColLe.minHeight = 17.5f;
		rightColLe.preferredHeight = 17.5f;

		VerticalLayoutGroup rightVlg = rightCol.GetComponent<VerticalLayoutGroup>();
		rightVlg.spacing = 0f;
		rightVlg.padding = new RectOffset(0, 0, 1, 0);
		rightVlg.childControlWidth = true;
		rightVlg.childControlHeight = true;
		rightVlg.childForceExpandWidth = true;
		rightVlg.childForceExpandHeight = false;
		rightVlg.childAlignment = TextAnchor.LowerRight;

		TextMeshProUGUI extHeader = VisorHudUiPrimitives.CreateVisorText(rightCol.transform, "Header", "EXTERIOR", VisorHudBuilder.FontHeader, VisorHudBuilder.AmberHeader, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		extHeader.characterSpacing = 2.2f;
		UiPrimitives.SetFixedHeight(extHeader.gameObject.AddComponent<LayoutElement>(), 15f, flexibleWidth: 1f);

		GameObject ruleGo = UiPrimitives.CreateChild(rightCol.transform, "Rule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(ruleGo.GetComponent<LayoutElement>(), 1.5f, flexibleWidth: 1f);
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = VisorHudBuilder.AmberDim;
		ruleImg.raycastTarget = false;
		ui.ExternalRuleLeft = ruleImg;
	}

	private static void BuildExternalAtmosAndClock(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject extAtmosRow = VisorHudUiPrimitives.CreateFullWidthStrip(parent, "ExtAtmosRow", VisorHudBuilder.RightPanelWidth, 23f, 16f);
		ui.ExternalAtmosRow = extAtmosRow;
		extAtmosRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
		VisorHudUiPrimitives.AddFlexibleSpacer(extAtmosRow.transform);

		ui.ExternalPressure = VisorHudTelemetryPanelBuilder.CreateFittedPrimaryText(extAtmosRow.transform, "ExtPressure", 78f, 23f, TextAlignmentOptions.MidlineRight);
		ui.ExternalTemp = VisorHudTelemetryPanelBuilder.CreateFittedPrimaryText(extAtmosRow.transform, "ExtTemp", 52f, 23f, TextAlignmentOptions.MidlineRight);

		ui.ExternalClock = VisorHudUiPrimitives.CreateVisorText(parent, "ExtClock", string.Empty, VisorHudBuilder.FontSecondary, VisorHudBuilder.AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		ui.ExternalClock.characterSpacing = 0f;
		LayoutElement clockLe = ui.ExternalClock.gameObject.AddComponent<LayoutElement>();
		clockLe.minWidth = VisorHudBuilder.RightPanelWidth;
		clockLe.preferredWidth = VisorHudBuilder.RightPanelWidth;
		clockLe.flexibleWidth = 0f;
		clockLe.minHeight = 21f;
		clockLe.preferredHeight = 21f;
	}

	private static void BuildEmergencyDisclaimer(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject disclaimerRoot = UiPrimitives.CreateChild(parent, "EmergencyDisclaimerBlock", typeof(RectTransform), typeof(VerticalLayoutGroup));
		VerticalLayoutGroup discVlg = disclaimerRoot.GetComponent<VerticalLayoutGroup>();
		discVlg.spacing = 4.5f;
		discVlg.childControlWidth = true;
		discVlg.childControlHeight = true;
		discVlg.childForceExpandWidth = false;
		discVlg.childForceExpandHeight = false;
		discVlg.childAlignment = TextAnchor.LowerRight;

		TextMeshProUGUI discHdr = VisorHudUiPrimitives.AddSectionHeader(disclaimerRoot.transform, "NOTICE", TextAlignmentOptions.MidlineRight, out Image discRule, ruleWidth: VisorHudBuilder.LeftPanelWidth);
		discHdr.color = VisorHudBuilder.P1GreenHeader;
		discRule.color = VisorHudBuilder.P1GreenDim;

		const string emergencyDisclaimer =
			"SINGLE-USE RECOVERY GARMENT.\n"
			+ "FILE COMPLAINTS IN PERSON.\n"
			+ "OFFICE OPEN: TUE 01:00-01:01 UTC. BRING OWN O2.\n"
			+ "DEATH OR INJURY VOIDS WARRANTY.";
		TextMeshProUGUI disclaimerText = VisorHudUiPrimitives.CreateVisorText(
			disclaimerRoot.transform, "EmergencyDisclaimer", emergencyDisclaimer, 9.0f, VisorHudBuilder.P1GreenSecondary, FontStyles.Bold, TextAlignmentOptions.TopRight);
		disclaimerText.enableWordWrapping = false;
		disclaimerText.overflowMode = TextOverflowModes.Overflow;
		disclaimerText.lineSpacing = 2.5f;
		disclaimerText.characterSpacing = 0.15f;
		LayoutElement discLe = disclaimerText.gameObject.AddComponent<LayoutElement>();
		discLe.minWidth = VisorHudBuilder.LeftPanelWidth;
		discLe.preferredWidth = VisorHudBuilder.LeftPanelWidth;
		discLe.minHeight = 48.5f;
		discLe.preferredHeight = 48.5f;
		discLe.flexibleWidth = 0f;

		disclaimerRoot.SetActive(false);
		ui.EmergencyDisclaimerRoot = disclaimerRoot;
	}
}
