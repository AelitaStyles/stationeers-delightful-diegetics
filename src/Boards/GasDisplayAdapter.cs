// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live and config adapter for vanilla <see cref="GasDisplay"/> circuitboards
/// (Pressure and Temperature modes). Displays a single large readout on 1x1 consoles, and adds
/// a companion secondary panel for the opposite metric (Temperature alongside Pressure, or
/// Pressure alongside Temperature) on 2x1 Wide and 1x2 Tall consoles.
/// </summary>
internal sealed class GasDisplayAdapter : ConsoleBoardAdapter {
	private readonly GasDisplay _gas;

	private RectTransform _contentRoot;
	private GameObject _wideRow;
	private GameObject _primaryWell;
	private GameObject _companionWell;

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _modeBadge;
	private TextMeshProUGUI _valueLabel;
	private TextMeshProUGUI _unitLabel;

	private TextMeshProUGUI _companionTitleLabel;
	private TextMeshProUGUI _companionValueLabel;
	private TextMeshProUGUI _companionUnitLabel;

	private TextMeshProUGUI _footerLabel;
	private Button _configModeButton;

	/// <summary>Creates a UIKit adapter for the given <see cref="GasDisplay"/> board.</summary>
	public GasDisplayAdapter(GasDisplay board) : base(board) {
		_gas = board;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _modeBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, "PRESSURE", height: 26f, titleSize: 15f, badgeSize: 12f);

		_primaryWell = ScreenLayoutBuilder.CreateWell(content, "ReadoutWell", verticalLayout: true);
		var (titleLabel, valueLabel, unitLabel) = ScreenDisplayBuilder.CreateReadout(
			_primaryWell.transform, title: string.Empty, initialValue: "-", unit: "kPa", height: -1f);
		titleLabel.gameObject.SetActive(false);
		_valueLabel = valueLabel;
		_unitLabel = unitLabel;

		// Companion readout well activated on 2x1 Wide and 1x2 Tall consoles.
		_companionWell = ScreenLayoutBuilder.CreateWell(content, "CompanionWell", verticalLayout: true);
		var (compTitle, compValue, compUnit) = ScreenDisplayBuilder.CreateReadout(
			_companionWell.transform, title: "TEMPERATURE", initialValue: "-", unit: "\u00B0C", height: -1f);
		compTitle.color = ScreenTheme.TextMuted;
		compTitle.fontSizeMax = 16f;
		compValue.fontSizeMax = 48f;
		_companionTitleLabel = compTitle;
		_companionValueLabel = compValue;
		_companionUnitLabel = compUnit;
		_companionWell.SetActive(false);

		_wideRow = ScreenLayoutBuilder.CreateWideRow(content, "GasWideRow");

		_footerLabel = ScreenLayoutBuilder.CreateFooterLabel(content, string.Empty);
		_footerLabel.gameObject.SetActive(false);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_primaryWell == null || _companionWell == null || _wideRow == null) {
			return;
		}

		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		bool expanded = isWide || isTall;

		_wideRow.SetActive(isWide);
		_companionWell.SetActive(expanded);

		LayoutElement primLe = _primaryWell.GetComponent<LayoutElement>();
		LayoutElement compLe = _companionWell.GetComponent<LayoutElement>();

		if (isWide) {
			ScreenLayoutBuilder.ReparentInOrder(_wideRow.transform, 0, _primaryWell.transform, _companionWell.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(primLe, flexibleWidth: 1.25f, flexibleHeight: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(compLe, flexibleWidth: 0.90f, flexibleHeight: 1f);
		} else if (isTall) {
			ScreenLayoutBuilder.ReparentInOrder(_contentRoot, 1, _primaryWell.transform, _companionWell.transform, _footerLabel.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(primLe, flexibleWidth: 1f, flexibleHeight: 1.35f);
			ScreenLayoutBuilder.SetFlexibleLayout(compLe, flexibleWidth: 1f, flexibleHeight: 0.90f);
		} else {
			ScreenLayoutBuilder.ReparentInOrder(_contentRoot, 1, _primaryWell.transform, _companionWell.transform, _footerLabel.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(primLe, flexibleWidth: 1f, flexibleHeight: 1f);
		}
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_gas == null) {
			return;
		}

		GasDisplay effective = _gas.MasterMotherboard as GasDisplay ?? _gas;
		bool isPressure = effective.DisplayMode == GasDisplayMode.Pressure;
		UpdateHeader(isPressure);

		int linked = effective.LinkedDevices != null ? effective.LinkedDevices.Count : 0;
		if (linked == 0) {
			ApplyUnlinkedState(isPressure);
			return;
		}

		ApplySensorReading(effective, isPressure);
	}

	private void UpdateHeader(bool isPressure) {
		string customTitle = GetCustomConsoleTitle();
		string modeName = isPressure ? "PRESSURE" : "TEMPERATURE";
		_headerTitle.text = string.IsNullOrEmpty(customTitle) ? modeName : customTitle;
		_modeBadge.text = string.IsNullOrEmpty(customTitle) ? string.Empty : modeName;
		_modeBadge.color = ScreenTheme.TextMuted;
	}

	private void ApplyUnlinkedState(bool isPressure) {
		_valueLabel.text = "-";
		_valueLabel.color = ScreenTheme.TextMuted;
		_unitLabel.gameObject.SetActive(false);
		UpdateCompanionEmpty(isPressure);
		_footerLabel.gameObject.SetActive(true);
		_footerLabel.text = "Not set up";
		_footerLabel.color = ScreenTheme.TextMuted;
	}

	private void ApplySensorReading(GasDisplay effective, bool isPressure) {
		string rawText = effective.DisplayLabel != null ? effective.DisplayLabel.text : "-";
		string rawUnits = ResolveDisplayUnits(effective, isPressure);
		bool isError = effective.IsError || string.Equals(rawText, "NAN", StringComparison.OrdinalIgnoreCase);

		_valueLabel.text = string.IsNullOrEmpty(rawText) ? "-" : rawText;
		_valueLabel.color = isError ? ScreenTheme.VariantDanger : ScreenTheme.TextPrimary;

		_unitLabel.text = rawUnits;
		_unitLabel.color = ScreenTheme.TextMuted;
		_unitLabel.gameObject.SetActive(!isError && !string.IsNullOrEmpty(rawUnits));

		if (_companionWell != null && _companionWell.activeSelf) {
			RefreshCompanionReadout(effective, isPressure, isError);
		}

		_footerLabel.gameObject.SetActive(isError);
		if (isError) {
			_footerLabel.text = "Sensor offline";
			_footerLabel.color = ScreenTheme.VariantDanger;
		}
	}

	private static string ResolveDisplayUnits(GasDisplay effective, bool isPressure) {
		if (effective.DisplayUnits != null) {
			return effective.DisplayUnits.text ?? string.Empty;
		}
		return isPressure ? "kPa" : "\u00B0C";
	}

	/// <summary>Resets the secondary companion readout well when no linked sensor data is available.</summary>
	private void UpdateCompanionEmpty(bool primaryIsPressure) {
		if (_companionWell == null) {
			return;
		}
		_companionTitleLabel.text = primaryIsPressure ? "TEMPERATURE" : "PRESSURE";
		_companionValueLabel.text = "-";
		_companionValueLabel.color = ScreenTheme.TextMuted;
		_companionUnitLabel.gameObject.SetActive(false);
	}

	/// <summary>Averages the complementary gas reading (temperature or pressure) across linked sensors.</summary>
	private void RefreshCompanionReadout(GasDisplay effective, bool primaryIsPressure, bool isError) {
		_companionTitleLabel.text = primaryIsPressure ? "TEMPERATURE" : "PRESSURE";
		if (isError || !GasDisplayCompanionSampler.TrySampleFormatted(effective, primaryIsPressure, out string valueText, out string unitText)) {
			_companionValueLabel.text = "-";
			_companionValueLabel.color = ScreenTheme.TextMuted;
			_companionUnitLabel.gameObject.SetActive(false);
			return;
		}

		_companionValueLabel.text = valueText;
		_companionValueLabel.color = ScreenTheme.TextPrimary;
		bool hasUnit = !string.IsNullOrEmpty(unitText);
		_companionUnitLabel.text = unitText ?? string.Empty;
		_companionUnitLabel.color = ScreenTheme.TextMuted;
		_companionUnitLabel.gameObject.SetActive(hasUnit);
	}

	/// <inheritdoc />
	public override void BuildConfigExtras(RectTransform extrasContainer) {
		_configModeButton = ScreenButtonBuilder.Create(
			extrasContainer,
			"Mode: Pressure",
			OnToggleModeClicked,
			height: 34f,
			width: -1f,
			variant: ScreenVariant.Neutral
		);
	}

	/// <inheritdoc />
	public override void RefreshConfigExtras() {
		if (_gas == null || _configModeButton == null) {
			return;
		}

		bool isPressure = _gas.DisplayMode == GasDisplayMode.Pressure;
		ScreenButtonBuilder.SetLabel(_configModeButton, isPressure ? "Mode: Pressure" : "Mode: Temperature");
		ScreenButtonBuilder.SetVariant(_configModeButton, ScreenVariant.Neutral);
		_configModeButton.interactable = _gas.MasterMotherboard == null;
	}

	/// <summary>Toggles between Pressure and Temperature readout modes via the vanilla command.</summary>
	private void OnToggleModeClicked() => _gas?.ButtonToggleMode();
}

/// <summary>
/// Sensor sampling and formatting helper for <see cref="GasDisplayAdapter"/>'s companion readout panel.
/// </summary>
internal static class GasDisplayCompanionSampler {
	/// <summary>
	/// Averages the complementary gas reading (temperature when primary is pressure, or pressure when primary is temperature)
	/// across connected linked sensors and formats it into value + unit strings.
	/// </summary>
	public static bool TrySampleFormatted(
		GasDisplay effective,
		bool primaryIsPressure,
		out string valueText,
		out string unitText
	) {
		if (!TrySampleAverage(effective, primaryIsPressure, out double average)) {
			valueText = "-";
			unitText = string.Empty;
			return false;
		}

		if (primaryIsPressure) {
			double celsius = average - 273.15;
			valueText = celsius.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
			unitText = "\u00B0C";
			return true;
		}

		SplitPressureValueAndUnit(ControlBoardFormatting.FormatPressureKpa(average), out valueText, out unitText);
		return true;
	}

	private static bool TrySampleAverage(GasDisplay effective, bool primaryIsPressure, out double average) {
		average = 0.0;
		if (effective.LinkedDevices == null) {
			return false;
		}

		LogicType targetLogic = primaryIsPressure ? LogicType.Temperature : LogicType.Pressure;
		double sum = 0.0;
		int count = 0;

		for (int i = 0; i < effective.LinkedDevices.Count; i++) {
			if (TryReadSensorValue(effective, effective.LinkedDevices[i], targetLogic, primaryIsPressure, out double val)) {
				sum += val;
				count++;
			}
		}

		if (count == 0) {
			return false;
		}

		average = sum / count;
		return true;
	}

	private static bool TryReadSensorValue(
		GasDisplay effective,
		Device dev,
		LogicType targetLogic,
		bool skipVacuumZero,
		out double val
	) {
		val = 0.0;
		if (dev == null || !effective.IsDeviceConnected(dev) || !dev.CanLogicRead(targetLogic)) {
			return false;
		}

		double reading = dev.GetLogicValue(targetLogic);
		if (double.IsNaN(reading) || double.IsInfinity(reading)) {
			return false;
		}
		if (skipVacuumZero && reading <= 0.01) {
			// Vacuum sensor reports 0 K; skip so vacuum displays "-" for Celsius.
			return false;
		}

		val = reading;
		return true;
	}

	private static void SplitPressureValueAndUnit(string formatted, out string valueText, out string unitText) {
		int spaceIdx = formatted.LastIndexOf(' ');
		if (spaceIdx > 0) {
			valueText = formatted.Substring(0, spaceIdx);
			unitText = formatted.Substring(spaceIdx + 1);
			return;
		}

		valueText = formatted;
		unitText = string.Empty;
	}
}
