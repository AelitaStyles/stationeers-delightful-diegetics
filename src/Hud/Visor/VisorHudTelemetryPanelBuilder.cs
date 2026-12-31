// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Constructs the bottom telemetry, external environment, flight HUD, and biometrics panels for
/// <see cref="VisorHudBuilder"/>.
/// </summary>
internal static class VisorHudTelemetryPanelBuilder {
	/// <summary>
	/// Builds the bottom-left telemetry column containing the Biometrics and Suit blocks, angled along the lower-left visor curve.
	/// </summary>
	public static void BuildBottomLeftTelemetry(RectTransform root, VisorHudBuilder.HudElements ui) {
		GameObject col = UiPrimitives.CreateChild(root, "BottomLeft", typeof(RectTransform), typeof(VerticalLayoutGroup));
		RectTransform rect = col.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(0f, 0f);
		rect.pivot = new Vector2(0f, 0f);
		rect.anchoredPosition = new Vector2(38f, 34f);
		rect.sizeDelta = new Vector2(VisorHudBuilder.LeftPanelWidth, 162f);
		VisorHudUiPrimitives.ApplyVisorCurve(rect, new Vector3(7f, -16f, 0f), zPullForward: 36f);
		ui.BottomLeftRect = rect;

		VerticalLayoutGroup layout = col.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 12f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerLeft;

		BuildBiometricsBlock(col.transform, ui);
		BuildSuitBlock(col.transform, ui);
	}

	private static void BuildBiometricsBlock(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject bioGroup = VisorHudUiPrimitives.CreateTelemetryBlock(parent, "Biometrics", "BIOMETRICS", out TextMeshProUGUI bioHeader, out _, ruleWidth: VisorHudBuilder.LeftPanelWidth);
		ui.BiometricsGroup = bioGroup;
		ui.BiometricsHeader = bioHeader;
		ui.BiometricsCanvasGroup = bioGroup.AddComponent<CanvasGroup>();

		BuildBiometricsRow(bioGroup.transform, ui);
		bioGroup.SetActive(false);
	}

	private static void BuildSuitBlock(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject suitGroup = VisorHudUiPrimitives.CreateTelemetryBlock(parent, "Suit", "SUIT", out TextMeshProUGUI suitHeader, out Image suitRule, ruleWidth: VisorHudBuilder.LeftPanelWidth);
		ui.SuitGroup = suitGroup;
		ui.SuitHeaderText = suitHeader;
		ui.SuitHeaderRule = suitRule;
		ui.SuitCanvasGroup = suitGroup.AddComponent<CanvasGroup>();

		BuildSuitAtmosRow(suitGroup.transform, ui);
		BuildSuitStripRow(suitGroup.transform, ui);
		BuildEmergencyIntegrityRow(suitGroup.transform, ui);
		suitGroup.SetActive(false);
	}

	private static void BuildSuitAtmosRow(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject atmosRow = VisorHudUiPrimitives.CreateFullWidthStrip(parent, "SuitAtmosRow", VisorHudBuilder.LeftPanelWidth, 23f, 8f);
		ui.SuitPressure = CreateFittedPrimaryText(atmosRow.transform, "SuitPressure", 78f, 23f, TextAlignmentOptions.MidlineLeft);
		ui.SuitPressure.margin = new Vector4(0f, 0f, 8f, 0f);

		ui.SuitTemp = CreateFittedPrimaryText(atmosRow.transform, "SuitTemp", 52f, 23f, TextAlignmentOptions.MidlineLeft);

		VisorHudUiPrimitives.AddFlexibleSpacer(atmosRow.transform);
		ui.CoolantItem = VisorHudUiPrimitives.AddInlineMetric(atmosRow.transform, "Coolant", VisorIconSprites.Coolant, opticalHeight: 16.5f, pipHeight: 9f, rowHeight: 20f, valueFontSize: VisorHudBuilder.FontSecondary);
		ui.CoolantItem.Root.SetActive(false);
		ui.FilterItem = VisorHudUiPrimitives.AddInlineMetric(atmosRow.transform, "Filter", VisorIconSprites.Filter, opticalHeight: 16.5f, pipHeight: 9f, rowHeight: 20f, valueFontSize: VisorHudBuilder.FontSecondary);
		ui.FilterItem.Root.SetActive(false);
	}

	private static void BuildSuitStripRow(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject suitStrip = VisorHudUiPrimitives.CreateFullWidthStrip(parent, "SuitStrip", VisorHudBuilder.LeftPanelWidth, 21f, 0f);
		ui.SuitStripRow = suitStrip;
		ui.BatteryItem = VisorHudUiPrimitives.AddInlineMetric(suitStrip.transform, "Battery", VisorIconSprites.Battery, opticalHeight: 15.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: VisorHudBuilder.FontSecondary);
		VisorHudUiPrimitives.AddFlexibleSpacer(suitStrip.transform);
		ui.AirItem = VisorHudUiPrimitives.AddInlineMetric(suitStrip.transform, "Air", VisorIconSprites.AirO2, opticalHeight: 16.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: VisorHudBuilder.FontSecondary);
		VisorHudUiPrimitives.AddFlexibleSpacer(suitStrip.transform);
		ui.WasteItem = VisorHudUiPrimitives.AddInlineMetric(suitStrip.transform, "Waste", VisorIconSprites.WasteCO2, opticalHeight: 16.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: VisorHudBuilder.FontSecondary);
	}

	private static void BuildEmergencyIntegrityRow(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject emgRow = VisorHudUiPrimitives.CreateFullWidthStrip(parent, "EmergencyIntegrityRow", VisorHudBuilder.LeftPanelWidth, 21f, 8f);
		TextMeshProUGUI intTitle = VisorHudUiPrimitives.CreateVisorText(
			emgRow.transform, "IntegrityLabel", "GARMENT INTEGRITY", VisorHudBuilder.FontHeader, VisorHudBuilder.P1GreenSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		intTitle.characterSpacing = 1.0f;
		AddHorizontalPreferredFitter(intTitle.gameObject);

		VisorHudUiPrimitives.AddFlexibleSpacer(emgRow.transform);

		ui.EmergencyIntegrityItem = VisorHudUiPrimitives.AddInlineMetric(emgRow.transform, "IntegrityPips", null, opticalHeight: 0f, pipWidth: 5f, pipHeight: 10f, rowHeight: 20f, valueFontSize: VisorHudBuilder.FontSecondary);
		if (ui.EmergencyIntegrityItem.IconSlot != null) {
			ui.EmergencyIntegrityItem.IconSlot.gameObject.SetActive(false);
		}

		TextMeshProUGUI integrityPct = VisorHudUiPrimitives.CreateVisorText(
			emgRow.transform, "IntegrityPct", "100%", VisorHudBuilder.FontSecondary, VisorHudBuilder.P1GreenPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		integrityPct.rectTransform.sizeDelta = new Vector2(40f, 20f);
		AddHorizontalPreferredFitter(integrityPct.gameObject);
		ui.EmergencyIntegrityLabel = integrityPct;

		emgRow.SetActive(false);
		ui.EmergencyIntegrityRow = emgRow;
	}

	private static void BuildBiometricsRow(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject row = VisorHudUiPrimitives.CreateFullWidthStrip(parent, "BiometricsRow", VisorHudBuilder.LeftPanelWidth, 32f, 9f);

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
		ecg.color = VisorHudBuilder.AmberPrimary;
		ecg.raycastTarget = false;
		ui.EcgGraphic = ecg;

		BuildBpmBadge(row.transform, ui);
		BuildVitalsStack(row.transform, ui);
	}

	private static void BuildBpmBadge(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject bpmCol = UiPrimitives.CreateChild(parent, "BpmCol", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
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

		ui.EcgBpmValue = VisorHudUiPrimitives.CreateVisorText(bpmCol.transform, "BpmValue", "70", VisorHudBuilder.FontPrimary, VisorHudBuilder.AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		UiPrimitives.SetFixedHeight(ui.EcgBpmValue.gameObject.AddComponent<LayoutElement>(), 17.5f, flexibleWidth: 1f);

		ui.EcgBpmUnit = VisorHudUiPrimitives.CreateVisorText(bpmCol.transform, "BpmUnit", "BPM", VisorHudBuilder.FontSubUnit, VisorHudBuilder.AmberSecondary, FontStyles.Bold, TextAlignmentOptions.Center);
		ui.EcgBpmUnit.characterSpacing = 1.2f;
		UiPrimitives.SetFixedHeight(ui.EcgBpmUnit.gameObject.AddComponent<LayoutElement>(), 11f, flexibleWidth: 1f);
	}

	private static void BuildVitalsStack(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject vitalsStack = UiPrimitives.CreateChild(
			parent, "VitalsStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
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

		ui.FoodItem = VisorHudUiPrimitives.AddInlineMetric(vitalsStack.transform, "Food", VisorIconSprites.Food, opticalHeight: 15.0f, minSlotWidth: 13.0f, pipWidth: 4f, pipHeight: 8.5f, rowHeight: 15f);
		ui.WaterItem = VisorHudUiPrimitives.AddInlineMetric(vitalsStack.transform, "Water", VisorIconSprites.Water, opticalHeight: 14.5f, minSlotWidth: 13.0f, pipWidth: 4f, pipHeight: 8.5f, rowHeight: 14f);
	}

	/// <summary>Creates a preferred-width primary visor text readout.</summary>
	public static TextMeshProUGUI CreateFittedPrimaryText(
		Transform parent,
		string name,
		float width,
		float height,
		TextAlignmentOptions alignment
	) {
		TextMeshProUGUI label = VisorHudUiPrimitives.CreateVisorText(
			parent, name, string.Empty, VisorHudBuilder.FontPrimary, VisorHudBuilder.AmberPrimary, FontStyles.Bold, alignment);
		label.rectTransform.sizeDelta = new Vector2(width, height);
		AddHorizontalPreferredFitter(label.gameObject);
		return label;
	}

	private static void AddHorizontalPreferredFitter(GameObject target) {
		ContentSizeFitter csf = target.AddComponent<ContentSizeFitter>();
		csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
	}
}
