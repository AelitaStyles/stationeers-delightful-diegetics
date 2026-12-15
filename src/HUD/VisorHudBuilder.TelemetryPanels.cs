// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Bottom telemetry, external environment, flight HUD, and biometrics panel builders for
/// <see cref="VisorHudBuilder"/>.
/// </summary>
internal static partial class VisorHudBuilder {
	/// <summary>
	/// Builds the bottom-left telemetry column containing the Biometrics and Suit blocks, angled along the lower-left visor curve.
	/// </summary>
	private static void BuildBottomLeftTelemetry(RectTransform root, HudElements ui) {
		GameObject col = UiPrimitives.CreateChild(root, "BottomLeft", typeof(RectTransform), typeof(VerticalLayoutGroup));
		RectTransform rect = col.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(0f, 0f);
		rect.pivot = new Vector2(0f, 0f);
		rect.anchoredPosition = new Vector2(38f, 34f);
		rect.sizeDelta = new Vector2(LeftPanelWidth, 162f);
		ApplyVisorCurve(rect, new Vector3(7f, -16f, 0f), zPullForward: 36f);
		ui.BottomLeftRect = rect;

		VerticalLayoutGroup layout = col.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 12f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerLeft;

		// Personal Biometrics: full-width 248 px row (ECG + BPM/status badge + stacked Food/Water pips flush-right)
		GameObject bioGroup = CreateTelemetryBlock(col.transform, "Biometrics", "BIOMETRICS", out TextMeshProUGUI bioHeader, out _, ruleWidth: LeftPanelWidth);
		ui.BiometricsGroup = bioGroup;
		ui.BiometricsHeader = bioHeader;
		ui.BiometricsCanvasGroup = bioGroup.AddComponent<CanvasGroup>();

		BuildBiometricsRow(bioGroup.transform, ui);
		bioGroup.SetActive(false);

		// Suit Hardware: full-width 248 px rows (Row 1: primary kPa + °C + Coolant/Filter; Row 2: Battery, Air, Waste justified)
		GameObject suitGroup = CreateTelemetryBlock(col.transform, "Suit", "SUIT", out TextMeshProUGUI suitHeader, out Image suitRule, ruleWidth: LeftPanelWidth);
		ui.SuitGroup = suitGroup;
		ui.SuitHeaderText = suitHeader;
		ui.SuitHeaderRule = suitRule;
		ui.SuitCanvasGroup = suitGroup.AddComponent<CanvasGroup>();

		GameObject atmosRow = CreateFullWidthStrip(suitGroup.transform, "SuitAtmosRow", LeftPanelWidth, 23f, 8f);
		ui.SuitPressure = CreateVisorText(atmosRow.transform, "SuitPressure", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		ui.SuitPressure.margin = new Vector4(0f, 0f, 8f, 0f);
		ui.SuitPressure.rectTransform.sizeDelta = new Vector2(78f, 23f);
		ContentSizeFitter pressCsf = ui.SuitPressure.gameObject.AddComponent<ContentSizeFitter>();
		pressCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		pressCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		ui.SuitTemp = CreateVisorText(atmosRow.transform, "SuitTemp", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		ui.SuitTemp.rectTransform.sizeDelta = new Vector2(52f, 23f);
		ContentSizeFitter tempCsf = ui.SuitTemp.gameObject.AddComponent<ContentSizeFitter>();
		tempCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		tempCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		AddFlexibleSpacer(atmosRow.transform);
		ui.CoolantItem = AddInlineMetric(atmosRow.transform, "Coolant", VisorIconSprites.Coolant, opticalHeight: 16.5f, pipHeight: 9f, rowHeight: 20f, valueFontSize: FontSecondary);
		ui.CoolantItem.Root.SetActive(false);
		ui.FilterItem = AddInlineMetric(atmosRow.transform, "Filter", VisorIconSprites.Filter, opticalHeight: 16.5f, pipHeight: 9f, rowHeight: 20f, valueFontSize: FontSecondary);
		ui.FilterItem.Root.SetActive(false);

		GameObject suitStrip = CreateFullWidthStrip(suitGroup.transform, "SuitStrip", LeftPanelWidth, 21f, 0f);
		ui.SuitStripRow = suitStrip;
		ui.BatteryItem = AddInlineMetric(suitStrip.transform, "Battery", VisorIconSprites.Battery, opticalHeight: 15.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: FontSecondary);
		AddFlexibleSpacer(suitStrip.transform);
		ui.AirItem = AddInlineMetric(suitStrip.transform, "Air", VisorIconSprites.AirO2, opticalHeight: 15.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: FontSecondary);
		AddFlexibleSpacer(suitStrip.transform);
		ui.WasteItem = AddInlineMetric(suitStrip.transform, "Waste", VisorIconSprites.WasteCO2, opticalHeight: 16.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: FontSecondary);

		// Dedicated 21 px row for slotless Emergency Suit (leaves normal SuitStrip untouched for EVA/Hardsuit/HARM)
		GameObject emgRow = CreateFullWidthStrip(suitGroup.transform, "EmergencyIntegrityRow", LeftPanelWidth, 21f, 8f);
		TextMeshProUGUI intTitle = CreateVisorText(
			emgRow.transform,
			"IntegrityLabel",
			"GARMENT INTEGRITY",
			FontHeader,
			P1GreenSecondary,
			FontStyles.Bold,
			TextAlignmentOptions.MidlineLeft
		);
		intTitle.characterSpacing = 1.0f;
		ContentSizeFitter intTitleCsf = intTitle.gameObject.AddComponent<ContentSizeFitter>();
		intTitleCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		intTitleCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		AddFlexibleSpacer(emgRow.transform);

		ui.EmergencyIntegrityItem = AddInlineMetric(emgRow.transform, "IntegrityPips", null, opticalHeight: 0f, pipWidth: 5f, pipHeight: 10f, rowHeight: 20f, valueFontSize: FontSecondary);
		if (ui.EmergencyIntegrityItem.IconSlot != null) {
			ui.EmergencyIntegrityItem.IconSlot.gameObject.SetActive(false);
		}

		TextMeshProUGUI integrityPct = CreateVisorText(
			emgRow.transform,
			"IntegrityPct",
			"100%",
			FontSecondary,
			P1GreenPrimary,
			FontStyles.Bold,
			TextAlignmentOptions.MidlineRight
		);
		integrityPct.rectTransform.sizeDelta = new Vector2(40f, 20f);
		ContentSizeFitter intPctCsf = integrityPct.gameObject.AddComponent<ContentSizeFitter>();
		intPctCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		intPctCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
		ui.EmergencyIntegrityLabel = integrityPct;

		emgRow.SetActive(false);
		ui.EmergencyIntegrityRow = emgRow;

		suitGroup.SetActive(false);
	}

	/// <summary>
	/// Builds the bottom-right external atmosphere readout block as a horizontal baseline mirror of <c>SUIT</c>,
	/// with the continuous solid status tab (<c>NOMINAL</c> / <c>EVA</c> / <c>DANGER</c>) flowing into the rule.
	/// </summary>
	private static void BuildBottomRightExternal(RectTransform root, HudElements ui) {
		GameObject col = UiPrimitives.CreateChild(root, "BottomRight", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(CanvasGroup));
		ui.ExternalGroup = col.GetComponent<CanvasGroup>();
		RectTransform rect = col.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(1f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(1f, 0f);
		rect.anchoredPosition = new Vector2(-38f, 34f);
		rect.sizeDelta = new Vector2(RightPanelWidth, 82f);
		ApplyVisorCurve(rect, new Vector3(7f, 16f, 0f), zPullForward: 36f);
		ui.BottomRightRect = rect;

		VerticalLayoutGroup layout = col.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4.5f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerRight;

		// Continuous header assembly: solid status tab on the left joining the 1.5 px rule under EXTERIOR
		GameObject headerRow = CreateFullWidthStrip(col.transform, "ExtHeaderRow", RightPanelWidth, 17.5f, 0f);
		ui.ExternalHeaderRow = headerRow;
		HorizontalLayoutGroup hdrHlg = headerRow.GetComponent<HorizontalLayoutGroup>();
		hdrHlg.childControlHeight = false;
		hdrHlg.childAlignment = TextAnchor.LowerLeft;

		// Solid tab whose bottom edge merges directly into the divider rule (level with SUIT's rule)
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

		TextMeshProUGUI pillLbl = CreateVisorText(pillGo.transform, "Label", "NOMINAL", FontSubUnit, DarkInk, FontStyles.Bold, TextAlignmentOptions.Center);
		pillLbl.characterSpacing = 1.2f;
		ui.ExternalStatusLabel = pillLbl;

		// Right-hand column: EXTERIOR baseline-matched to NOMINAL and flush-right with the rule (no trailing characterSpacing offset)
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

		TextMeshProUGUI extHeader = CreateVisorText(rightCol.transform, "Header", "EXTERIOR", FontHeader, AmberHeader, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		extHeader.characterSpacing = 2.2f;
		UiPrimitives.SetFixedHeight(extHeader.gameObject.AddComponent<LayoutElement>(), 15f, flexibleWidth: 1f);

		GameObject ruleGo = UiPrimitives.CreateChild(rightCol.transform, "Rule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(ruleGo.GetComponent<LayoutElement>(), 1.5f, flexibleWidth: 1f);
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = AmberDim;
		ruleImg.raycastTarget = false;
		ui.ExternalRuleLeft = ruleImg;

		// Row 1 (23 px, matching SuitAtmosRow): right-aligned Pressure + Temperature with clear 16 px separation
		GameObject extAtmosRow = CreateFullWidthStrip(col.transform, "ExtAtmosRow", RightPanelWidth, 23f, 16f);
		ui.ExternalAtmosRow = extAtmosRow;
		extAtmosRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
		AddFlexibleSpacer(extAtmosRow.transform);

		ui.ExternalPressure = CreateVisorText(extAtmosRow.transform, "ExtPressure", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		ui.ExternalPressure.rectTransform.sizeDelta = new Vector2(78f, 23f);
		ContentSizeFitter extPressCsf = ui.ExternalPressure.gameObject.AddComponent<ContentSizeFitter>();
		extPressCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		extPressCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		ui.ExternalTemp = CreateVisorText(extAtmosRow.transform, "ExtTemp", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		ui.ExternalTemp.rectTransform.sizeDelta = new Vector2(52f, 23f);
		ContentSizeFitter extTempCsf = ui.ExternalTemp.gameObject.AddComponent<ContentSizeFitter>();
		extTempCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		extTempCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		// Row 2 (21 px, matching SuitStrip): right-aligned Mission Clock flush-right with zero trailing characterSpacing
		ui.ExternalClock = CreateVisorText(col.transform, "ExtClock", string.Empty, FontSecondary, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		ui.ExternalClock.characterSpacing = 0f;
		LayoutElement clockLe = ui.ExternalClock.gameObject.AddComponent<LayoutElement>();
		clockLe.minWidth = RightPanelWidth;
		clockLe.preferredWidth = RightPanelWidth;
		clockLe.flexibleWidth = 0f;
		clockLe.minHeight = 21f;
		clockLe.preferredHeight = 21f;

		// Disposable Emergency Suit legal disclaimer (exact 248x70.5 px mirror of EMG SUIT so header rules align horizontally)
		GameObject disclaimerRoot = UiPrimitives.CreateChild(col.transform, "EmergencyDisclaimerBlock", typeof(RectTransform), typeof(VerticalLayoutGroup));
		VerticalLayoutGroup discVlg = disclaimerRoot.GetComponent<VerticalLayoutGroup>();
		discVlg.spacing = 4.5f;
		discVlg.childControlWidth = true;
		discVlg.childControlHeight = true;
		discVlg.childForceExpandWidth = false;
		discVlg.childForceExpandHeight = false;
		discVlg.childAlignment = TextAnchor.LowerRight;

		TextMeshProUGUI discHdr = AddSectionHeader(disclaimerRoot.transform, "NOTICE", TextAlignmentOptions.MidlineRight, out Image discRule, ruleWidth: LeftPanelWidth);
		discHdr.color = P1GreenHeader;
		discRule.color = P1GreenDim;

		const string emergencyDisclaimer =
			"SINGLE-USE RECOVERY GARMENT.\n"
			+ "FILE COMPLAINTS IN PERSON.\n"
			+ "OFFICE OPEN: TUE 01:00-01:01 UTC. BRING OWN O2.\n"
			+ "DEATH OR INJURY VOIDS WARRANTY.";
		TextMeshProUGUI disclaimerText = CreateVisorText(
			disclaimerRoot.transform,
			"EmergencyDisclaimer",
			emergencyDisclaimer,
			9.0f,
			P1GreenSecondary,
			FontStyles.Bold,
			TextAlignmentOptions.TopRight
		);
		disclaimerText.enableWordWrapping = false;
		disclaimerText.overflowMode = TextOverflowModes.Overflow;
		disclaimerText.lineSpacing = 2.5f;
		disclaimerText.characterSpacing = 0.15f;
		LayoutElement discLe = disclaimerText.gameObject.AddComponent<LayoutElement>();
		discLe.minWidth = LeftPanelWidth;
		discLe.preferredWidth = LeftPanelWidth;
		discLe.minHeight = 48.5f;
		discLe.preferredHeight = 48.5f;
		discLe.flexibleWidth = 0f;

		disclaimerRoot.SetActive(false);
		ui.EmergencyDisclaimerRoot = disclaimerRoot;
	}

	/// <summary>
	/// Builds the contextual EVA jetpack flight brackets flanking the crosshair (hidden until jetpack is active).
	/// Left rail displays vertical climb rate and total velocity; right rail displays thrust and propellant.
	/// </summary>
	private static void BuildFlightHud(RectTransform root, HudElements ui) {
		GameObject container = UiPrimitives.CreateChild(root, "FlightHud", typeof(RectTransform), typeof(CanvasGroup));
		UiPrimitives.StretchFull(container.GetComponent<RectTransform>());
		ui.FlightRoot = container;
		ui.FlightGroup = container.GetComponent<CanvasGroup>();
		ui.FlightGroup.alpha = 0f;

		const float railOffsetX = 128f;
		const float halfRail = FlightRailHeight * 0.5f;

		// Centre flight-path velocity vector marker (prograde / retrograde)
		GameObject fpvGo = UiPrimitives.CreateChild(container.transform, "FlightVector", typeof(RectTransform), typeof(Image));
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

		// Left bracket: vertical speed rail + velocity readout
		GameObject left = UiPrimitives.CreateChild(container.transform, "FlightLeft", typeof(RectTransform));
		RectTransform leftRect = left.GetComponent<RectTransform>();
		leftRect.anchorMin = new Vector2(0.5f, 0.5f);
		leftRect.anchorMax = new Vector2(0.5f, 0.5f);
		leftRect.pivot = new Vector2(0.5f, 0.5f);
		leftRect.anchoredPosition = new Vector2(-railOffsetX, 0f);
		leftRect.sizeDelta = new Vector2(86f, FlightRailHeight + 16f);
		ApplyVisorCurve(leftRect, new Vector3(0f, -10f, 0f), zPullForward: 14f);
		ui.FlightLeftRect = leftRect;

		CreateLine(left.transform, "VRail", new Vector2(1f, 0.5f), new Vector2(-2f, 0f), new Vector2(1.25f, FlightRailHeight), AmberDim);
		CreateLine(left.transform, "TickTop", new Vector2(1f, 0.5f), new Vector2(-5f, halfRail), new Vector2(6f, 1.25f), AmberDim);
		CreateLine(left.transform, "TickMid", new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(8f, 1.5f), AmberPrimary);
		CreateLine(left.transform, "TickBot", new Vector2(1f, 0.5f), new Vector2(-5f, -halfRail), new Vector2(6f, 1.25f), AmberDim);
		CreateLine(left.transform, "TickQ1", new Vector2(1f, 0.5f), new Vector2(-4f, halfRail * 0.5f), new Vector2(4f, 1f), AmberDim);
		CreateLine(left.transform, "TickQ3", new Vector2(1f, 0.5f), new Vector2(-4f, -halfRail * 0.5f), new Vector2(4f, 1f), AmberDim);

		Image caret = CreateLine(left.transform, "VSpeedCaret", new Vector2(1f, 0.5f), new Vector2(1f, 0f), new Vector2(6f, 2.5f), AmberPrimary);
		ui.FlightVSpeedCaret = caret.rectTransform;

		ui.FlightVSpeedText = CreateVisorText(left.transform, "VSpeed", "0.0", FontSecondary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		RectTransform vsRect = ui.FlightVSpeedText.rectTransform;
		vsRect.anchorMin = new Vector2(1f, 0.5f);
		vsRect.anchorMax = new Vector2(1f, 0.5f);
		vsRect.pivot = new Vector2(1f, 0.5f);
		vsRect.anchoredPosition = new Vector2(-12f, 9f);
		vsRect.sizeDelta = new Vector2(72f, 17f);

		ui.FlightSpeedText = CreateVisorText(left.transform, "Speed", "0.0 m/s", FontHeader, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		RectTransform spRect = ui.FlightSpeedText.rectTransform;
		spRect.anchorMin = new Vector2(1f, 0.5f);
		spRect.anchorMax = new Vector2(1f, 0.5f);
		spRect.pivot = new Vector2(1f, 0.5f);
		spRect.anchoredPosition = new Vector2(-12f, -9f);
		spRect.sizeDelta = new Vector2(72f, 15f);

		// Right bracket: vertical propellant bar + thrust readout
		GameObject right = UiPrimitives.CreateChild(container.transform, "FlightRight", typeof(RectTransform));
		RectTransform rightRect = right.GetComponent<RectTransform>();
		rightRect.anchorMin = new Vector2(0.5f, 0.5f);
		rightRect.anchorMax = new Vector2(0.5f, 0.5f);
		rightRect.pivot = new Vector2(0.5f, 0.5f);
		rightRect.anchoredPosition = new Vector2(railOffsetX, 0f);
		rightRect.sizeDelta = new Vector2(86f, FlightRailHeight + 16f);
		ApplyVisorCurve(rightRect, new Vector3(0f, 10f, 0f), zPullForward: 14f);
		ui.FlightRightRect = rightRect;

		CreateLine(right.transform, "PropTrack", new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(3.5f, FlightRailHeight), AmberUnlit);
		CreateLine(right.transform, "RTickTop", new Vector2(0f, 0.5f), new Vector2(5f, halfRail), new Vector2(6f, 1.25f), AmberDim);
		CreateLine(right.transform, "RTickBot", new Vector2(0f, 0.5f), new Vector2(5f, -halfRail), new Vector2(6f, 1.25f), AmberDim);

		GameObject fillGo = UiPrimitives.CreateChild(right.transform, "PropFill", typeof(RectTransform), typeof(Image));
		RectTransform fillRect = fillGo.GetComponent<RectTransform>();
		fillRect.anchorMin = new Vector2(0f, 0.5f);
		fillRect.anchorMax = new Vector2(0f, 0.5f);
		fillRect.pivot = new Vector2(0.5f, 0f);
		fillRect.anchoredPosition = new Vector2(2f, -halfRail);
		fillRect.sizeDelta = new Vector2(3.5f, FlightRailHeight);
		Image fillImg = fillGo.GetComponent<Image>();
		fillImg.color = AmberPrimary;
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
		iconImg.color = AmberPrimary;
		iconImg.raycastTarget = false;
		ui.FlightThrusterIcon = iconImg;

		ui.FlightThrustText = CreateVisorText(right.transform, "Thrust", "100%", FontSecondary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		RectTransform thrRect = ui.FlightThrustText.rectTransform;
		thrRect.anchorMin = new Vector2(0f, 0.5f);
		thrRect.anchorMax = new Vector2(0f, 0.5f);
		thrRect.pivot = new Vector2(0f, 0.5f);
		thrRect.anchoredPosition = new Vector2(12f, 5f);
		thrRect.sizeDelta = new Vector2(72f, 17f);

		ui.FlightPropText = CreateVisorText(right.transform, "Prop", "0.0 MPa", FontHeader, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		RectTransform propRect = ui.FlightPropText.rectTransform;
		propRect.anchorMin = new Vector2(0f, 0.5f);
		propRect.anchorMax = new Vector2(0f, 0.5f);
		propRect.pivot = new Vector2(0f, 0.5f);
		propRect.anchoredPosition = new Vector2(12f, -13f);
		propRect.sizeDelta = new Vector2(72f, 15f);

		container.SetActive(false);
	}

	/// <summary>
	/// Builds the full-width Biometrics row: live ECG trace expanding cleanly + BPM pill + flush-right Food/Water pips.
	/// </summary>
	private static void BuildBiometricsRow(Transform parent, HudElements ui) {
		GameObject row = CreateFullWidthStrip(parent, "BiometricsRow", LeftPanelWidth, 32f, 9f);

		GameObject traceGo = UiPrimitives.CreateChild(
			row.transform, "EcgTrace", typeof(RectTransform), typeof(Stationeers.SensoryKit.EcgWaveformGraphic), typeof(LayoutElement));
		traceGo.GetComponent<RectTransform>().sizeDelta = new Vector2(124f, 29f);
		LayoutElement traceLe = traceGo.GetComponent<LayoutElement>();
		traceLe.minWidth = 96f;
		traceLe.preferredWidth = 124f;
		traceLe.flexibleWidth = 1f;
		traceLe.minHeight = 29f;
		traceLe.preferredHeight = 29f;

		Stationeers.SensoryKit.EcgWaveformGraphic ecg = traceGo.GetComponent<Stationeers.SensoryKit.EcgWaveformGraphic>();
		ecg.color = AmberPrimary;
		ecg.raycastTarget = false;
		ui.EcgGraphic = ecg;

		GameObject bpmCol = UiPrimitives.CreateChild(row.transform, "BpmCol", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		bpmCol.GetComponent<RectTransform>().sizeDelta = new Vector2(50f, 31f);
		LayoutElement bpmLe = bpmCol.GetComponent<LayoutElement>();
		bpmLe.minWidth = 50f;
		bpmLe.preferredWidth = 50f;
		bpmLe.flexibleWidth = 0f;
		bpmLe.minHeight = 31f;
		bpmLe.preferredHeight = 31f;

		Image bpmBg = bpmCol.GetComponent<Image>();
		bpmBg.color = Color.clear;
		bpmBg.raycastTarget = false;
		ui.EcgBpmBadgeBg = bpmBg;

		VerticalLayoutGroup vlg = bpmCol.GetComponent<VerticalLayoutGroup>();
		vlg.spacing = 0f;
		vlg.padding = new RectOffset(3, 3, 1, 1);
		vlg.childControlWidth = true;
		vlg.childControlHeight = true;
		vlg.childForceExpandWidth = true;
		vlg.childForceExpandHeight = false;
		vlg.childAlignment = TextAnchor.MiddleCenter;

		ui.EcgBpmValue = CreateVisorText(bpmCol.transform, "BpmValue", "70", FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		UiPrimitives.SetFixedHeight(ui.EcgBpmValue.gameObject.AddComponent<LayoutElement>(), 17.5f, flexibleWidth: 1f);

		ui.EcgBpmUnit = CreateVisorText(bpmCol.transform, "BpmUnit", "BPM", FontSubUnit, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.Center);
		ui.EcgBpmUnit.characterSpacing = 1.2f;
		UiPrimitives.SetFixedHeight(ui.EcgBpmUnit.gameObject.AddComponent<LayoutElement>(), 11f, flexibleWidth: 1f);

		// Compact 2-row stack (Food over Water): shared 13 px icon column aligns both 5-pip bars while scaling Food > Water for complexity
		GameObject vitalsStack = UiPrimitives.CreateChild(
			row.transform, "VitalsStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		vitalsStack.GetComponent<RectTransform>().sizeDelta = new Vector2(50f, 32f);
		LayoutElement stackLe = vitalsStack.GetComponent<LayoutElement>();
		stackLe.minWidth = 50f;
		stackLe.preferredWidth = 50f;
		stackLe.flexibleWidth = 0f;
		stackLe.minHeight = 32f;
		stackLe.preferredHeight = 32f;

		VerticalLayoutGroup stackVlg = vitalsStack.GetComponent<VerticalLayoutGroup>();
		stackVlg.spacing = 3f;
		stackVlg.childControlWidth = true;
		stackVlg.childControlHeight = true;
		stackVlg.childForceExpandWidth = false;
		stackVlg.childForceExpandHeight = false;
		stackVlg.childAlignment = TextAnchor.MiddleRight;

		ui.FoodItem = AddInlineMetric(vitalsStack.transform, "Food", VisorIconSprites.Food, opticalHeight: 15.0f, minSlotWidth: 13.0f, pipWidth: 4f, pipHeight: 8.5f, rowHeight: 15f);
		ui.WaterItem = AddInlineMetric(vitalsStack.transform, "Water", VisorIconSprites.Water, opticalHeight: 13.0f, minSlotWidth: 13.0f, pipWidth: 4f, pipHeight: 8.5f, rowHeight: 14f);
	}
}
