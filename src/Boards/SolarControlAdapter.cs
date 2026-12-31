// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live and config adapter for vanilla <see cref="SolarControl"/> circuitboards.
/// Displays generation and panel count in a balanced top header, with dual 2D azimuth and
/// elevation schematics above the horizontal and vertical degree steppers.
/// </summary>
internal sealed class SolarControlAdapter : ConsoleBoardAdapter {
	private const float MinVerticalDeg = 15f;
	private const float MaxVerticalDeg = 165f;

	private readonly SolarControl _solar;

	private GameObject _headerRow;
	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _headerBadge;

	private RectTransform _contentRoot;
	private GameObject _wideBody;
	private GameObject _wideSchematicWell;
	private GameObject _wideRightColumn;
	private GameObject _statsWell;
	private GameObject _controlsWell;
	private GameObject _schematicGo;

	private TextMeshProUGUI _generationValue;
	private TextMeshProUGUI _panelsCaption;
	private TextMeshProUGUI _panelsValue;

	private SolarPanelSchematicGraphic _schematic;
	private TextMeshProUGUI _horizontalValue;
	private ScreenGauge _horizontalGauge;

	private TextMeshProUGUI _verticalValue;
	private ScreenGauge _verticalGauge;

	/// <summary>Creates a UIKit adapter for the given <see cref="SolarControl"/> board.</summary>
	public SolarControlAdapter(SolarControl board) : base(board) {
		_solar = board;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.12f;

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _headerBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, string.Empty, height: 26f, titleSize: 15f, badgeSize: 12f);
		_headerRow = _headerTitle.transform.parent.gameObject;
		_headerRow.SetActive(false);

		(_statsWell, _generationValue, _panelsCaption, _panelsValue) = SolarControlViewBuilder.CreateStatsWell(content);

		_controlsWell = ScreenLayoutBuilder.CreateWell(
			content, "SolarControlsWell", verticalLayout: true, padding: 12, spacing: 6f);
		(_schematicGo, _schematic) = SolarControlViewBuilder.CreateSchematic(_controlsWell.transform);

		(_horizontalValue, _horizontalGauge) = SolarControlViewBuilder.CreateAxisSection(
			_controlsWell.transform, "Horizontal", OnDecreaseHorizontal, OnIncreaseHorizontal);
		(_verticalValue, _verticalGauge) = SolarControlViewBuilder.CreateAxisSection(
			_controlsWell.transform, "Vertical", OnDecreaseVertical, OnIncreaseVertical);

		(_wideBody, _wideSchematicWell, _wideRightColumn) = SolarControlViewBuilder.CreateWideBody(content);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_wideBody == null || _statsWell == null || _controlsWell == null || _schematicGo == null) {
			return;
		}

		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		_wideBody.SetActive(isWide);

		VerticalLayoutGroup controlsLayout = _controlsWell.GetComponent<VerticalLayoutGroup>();
		if (isWide) {
			controlsLayout.childAlignment = TextAnchor.MiddleCenter;
			controlsLayout.spacing = 18f;
			ScreenLayoutBuilder.ReparentInOrder(_wideSchematicWell.transform, 0, _schematicGo.transform);
			ScreenLayoutBuilder.ReparentInOrder(_wideRightColumn.transform, 0, _statsWell.transform, _controlsWell.transform);
		} else {
			controlsLayout.childAlignment = TextAnchor.UpperLeft;
			controlsLayout.spacing = isTall ? 10f : 6f;
			ScreenLayoutBuilder.ReparentInOrder(_contentRoot, 1, _statsWell.transform, _controlsWell.transform);
			ScreenLayoutBuilder.ReparentInOrder(_controlsWell.transform, 0, _schematicGo.transform);
		}

		_schematic?.SetVerticesDirty();
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_solar == null) {
			return;
		}

		string customTitle = GetCustomConsoleTitle();
		bool showHeader = !string.IsNullOrEmpty(customTitle);
		_headerRow.SetActive(showHeader);
		if (showHeader) {
			_headerTitle.text = customTitle;
			_headerBadge.text = string.Empty;
		}

		SolarControl effective = _solar.MasterMotherboard as SolarControl ?? _solar;
		float horiz = Mathf.Clamp01(effective.TargetHorizontal);
		float vert = Mathf.Clamp01(effective.TargetVertical);
		_schematic?.SetOrientation(horiz, vert);

		int horizDeg = Mathf.RoundToInt(horiz * 360f);
		int vertDeg = Mathf.RoundToInt(Mathf.Lerp(MinVerticalDeg, MaxVerticalDeg, vert));
		_horizontalGauge.SetValue(horiz);
		_horizontalValue.text = $"{horizDeg}\u00B0";
		_verticalGauge.SetValue(vert);
		_verticalValue.text = $"{vertDeg}\u00B0";

		(int panelCount, float totalGeneration) = SolarPanelSampler.SamplePanels(effective);
		if (panelCount > 0) {
			_generationValue.text = ControlBoardFormatting.FormatPowerWatts(totalGeneration);
			_generationValue.color = totalGeneration > 0.5f ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
			_panelsCaption.text = "Panels";
			_panelsValue.text = panelCount.ToString();
			_panelsValue.color = ScreenTheme.TextPrimary;
		} else {
			_generationValue.text = "-";
			_generationValue.color = ScreenTheme.TextMuted;
			_panelsCaption.text = "Status";
			_panelsValue.text = "Not set up";
			_panelsValue.color = ScreenTheme.TextMuted;
		}
	}

	private void OnDecreaseHorizontal() {
		_solar?.ButtonDecreaseHorizontal();
		ConsoleBoardHost.NotifyDirty(_solar);
	}

	private void OnIncreaseHorizontal() {
		_solar?.ButtonIncreaseHorizontal();
		ConsoleBoardHost.NotifyDirty(_solar);
	}

	private void OnDecreaseVertical() {
		_solar?.ButtonDecreaseVertical();
		ConsoleBoardHost.NotifyDirty(_solar);
	}

	private void OnIncreaseVertical() {
		_solar?.ButtonIncreaseVertical();
		ConsoleBoardHost.NotifyDirty(_solar);
	}
}

/// <summary>
/// UI construction and solar panel sampling helpers for <see cref="SolarControlAdapter"/>.
/// </summary>
internal static class SolarControlViewBuilder {
	/// <summary>Creates the top two-column stats well for generation and panel count.</summary>
	public static (GameObject Well, TextMeshProUGUI Generation, TextMeshProUGUI PanelsCaption, TextMeshProUGUI PanelsValue)
		CreateStatsWell(RectTransform content) {
		GameObject well = ScreenLayoutBuilder.CreateStatStrip(content, "SolarStatsWell", height: 60f, spacing: 12f, paddingX: 14, paddingY: 7);
		(_, TextMeshProUGUI generation) = ScreenDisplayBuilder.CreateStatTile(
			well.transform, "GenerationCell", "Generation", "0 W", TextAlignmentOptions.Left,
			captionSize: 12f, valueMinSize: 13f, valueMaxSize: 24f, captionHeight: 15f, valueHeight: 28f);
		(TextMeshProUGUI panelsCaption, TextMeshProUGUI panelsValue) = ScreenDisplayBuilder.CreateStatTile(
			well.transform, "PanelsCell", "Panels", "0", TextAlignmentOptions.Right,
			captionSize: 12f, valueMinSize: 13f, valueMaxSize: 24f, captionHeight: 15f, valueHeight: 28f);
		return (well, generation, panelsCaption, panelsValue);
	}

	/// <summary>Creates the dual 2D azimuth + elevation schematic widget.</summary>
	public static (GameObject Go, SolarPanelSchematicGraphic Schematic) CreateSchematic(Transform parent) {
		GameObject go = UiPrimitives.CreateChild(
			parent, "SolarSchematic", typeof(RectTransform), typeof(SolarPanelSchematicGraphic), typeof(LayoutElement));
		SolarPanelSchematicGraphic schematic = go.GetComponent<SolarPanelSchematicGraphic>();
		schematic.raycastTarget = false;
		LayoutElement schemLe = go.GetComponent<LayoutElement>();
		schemLe.flexibleWidth = 1f;
		schemLe.flexibleHeight = 1f;
		schemLe.minHeight = 110f;
		return (go, schematic);
	}

	/// <summary>Builds a horizontal or vertical orientation gauge row with minus/plus stepper pads.</summary>
	public static (TextMeshProUGUI ValueLabel, ScreenGauge Gauge) CreateAxisSection(
		Transform parent,
		string axisName,
		Action onDecrease,
		Action onIncrease
	) {
		GameObject section = UiPrimitives.CreateChild(
			parent, $"{axisName}Section", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(section.GetComponent<VerticalLayoutGroup>(), spacing: 3f);
		UiPrimitives.SetFixedHeight(section.GetComponent<LayoutElement>(), 56f, flexibleWidth: 1f);

		(_, TextMeshProUGUI valueLabel) = ScreenDisplayBuilder.CreateMetricRow(section.transform, axisName, "0\u00B0", height: 18f);

		GameObject row = ScreenBuilder.CreateRow(section.transform, "StepperRow", height: 34f, spacing: 8f);
		ScreenButtonBuilder.CreateActionPad(row.transform, "-", onDecrease, ScreenVariant.Neutral, height: 34f, width: 50f);
		ScreenGauge gauge = ScreenDisplayBuilder.CreateGauge(
			row.transform, initialValue: 0f, variant: ScreenVariant.Light, vertical: false, thickness: 16f);
		ScreenButtonBuilder.CreateActionPad(row.transform, "+", onIncrease, ScreenVariant.Neutral, height: 34f, width: 50f);
		return (valueLabel, gauge);
	}

	/// <summary>Creates the two-column container used on wide (2x1) consoles.</summary>
	public static (GameObject WideBody, GameObject SchematicWell, GameObject RightColumn) CreateWideBody(RectTransform content) {
		GameObject wideBody = ScreenLayoutBuilder.CreateWideRow(content, "SolarWideBody");
		GameObject schematicWell = ScreenLayoutBuilder.CreateWell(
			wideBody.transform, "WideSchematicWell", verticalLayout: true, padding: 10, spacing: 0f);
		ScreenLayoutBuilder.SetFlexibleLayout(schematicWell.GetComponent<LayoutElement>(), flexibleWidth: 1.05f);
		GameObject rightColumn = ScreenLayoutBuilder.CreateFlexColumn(wideBody.transform, "WideRightColumn", flexibleWidth: 1f);
		return (wideBody, schematicWell, rightColumn);
	}
}

/// <summary>
/// Samples connected solar panel counts and total power generation for <see cref="SolarControlAdapter"/>.
/// </summary>
internal static class SolarPanelSampler {
	/// <summary>Counts connected solar panels and sums their total generation in watts.</summary>
	public static (int PanelCount, float TotalGeneration) SamplePanels(SolarControl board) {
		if (board?.SolarPanels == null) {
			return (0, 0f);
		}
		int panelCount = 0;
		float totalGeneration = 0f;
		foreach (SolarPanel panel in board.SolarPanels.Where(p => p != null)) {
			panelCount++;
			totalGeneration += panel.GenerationRate;
		}
		return (panelCount, totalGeneration);
	}
}
