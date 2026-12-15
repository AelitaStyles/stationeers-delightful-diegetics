// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live and config adapter for vanilla <see cref="AirControl"/> circuitboards.
/// Displays chamber pressure, oxygen partial pressure, averaged sensor temperature,
/// and mode cycling (<c>Offline</c>, <c>Pressure</c>, <c>Draught</c>).
/// </summary>
internal sealed class AirControlAdapter : ConsoleBoardAdapter {
	private readonly AirControl _air;

	private RectTransform _contentRoot;
	private GameObject _wideBody;
	private GameObject _wideLeftCol;
	private GameObject _wideRightCol;
	private GameObject _telemetryWell;
	private GameObject _oxygenRow;
	private GameObject _temperatureRow;
	private GameObject _wideStatsWell;
	private TextMeshProUGUI _wideOxygenValue;
	private TextMeshProUGUI _wideTempValue;

	private GameObject _headerRow;
	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _headerBadge;

	private TextMeshProUGUI _pressureValue;
	private TextMeshProUGUI _pressureStateLabel;
	private ScreenGauge _pressureGauge;
	private TextMeshProUGUI _oxygenValue;
	private TextMeshProUGUI _temperatureValue;

	private Button _modeButton;
	private TextMeshProUGUI _footerLabel;

	/// <summary>Creates a UIKit adapter for the given <see cref="AirControl"/> board.</summary>
	public AirControlAdapter(AirControl board) : base(board) {
		_air = board;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _headerBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, string.Empty, height: 26f, titleSize: 15f, badgeSize: 12f);
		_headerRow = _headerTitle.transform.parent.gameObject;
		_headerRow.SetActive(false);

		_telemetryWell = ScreenLayoutBuilder.CreateWell(
			content, "AirTelemetryWell", verticalLayout: true, padding: 14, spacing: 8f);
		_telemetryWell.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

		var (titleLabel, valueLabel, unitLabel) = ScreenDisplayBuilder.CreateReadout(
			_telemetryWell.transform, title: string.Empty, initialValue: "-", unit: "kPa", height: 92f);
		titleLabel.gameObject.SetActive(false);
		valueLabel.fontSizeMax = 46f;
		valueLabel.GetComponent<LayoutElement>().preferredHeight = 52f;
		valueLabel.GetComponent<LayoutElement>().minHeight = 52f;
		unitLabel.fontSizeMax = 14f;
		unitLabel.GetComponent<LayoutElement>().preferredHeight = 20f;
		unitLabel.GetComponent<LayoutElement>().minHeight = 20f;
		_pressureValue = valueLabel;
		_pressureStateLabel = unitLabel;
		_pressureStateLabel.gameObject.SetActive(false);

		_pressureGauge = ScreenDisplayBuilder.CreateGauge(
			_telemetryWell.transform, initialValue: 0f, variant: ScreenVariant.Neutral, vertical: false, thickness: 18f);

		(_, _oxygenValue) = ScreenDisplayBuilder.CreateMetricRow(_telemetryWell.transform, "Oxygen", "-", height: 24f);
		_oxygenRow = _oxygenValue.transform.parent.gameObject;
		(_, _temperatureValue) = ScreenDisplayBuilder.CreateMetricRow(_telemetryWell.transform, "Temperature", "-", height: 24f);
		_temperatureRow = _temperatureValue.transform.parent.gameObject;

		// Two-column stat strip (Oxygen / Temperature) shown on 2x1 (above Mode pad) and 1x2 (below Pressure).
		_wideStatsWell = ScreenLayoutBuilder.CreateStatStrip(content, "AirWideStatsWell", height: 68f, spacing: 12f, paddingX: 16, paddingY: 10);
		_wideStatsWell.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
		(_, _wideOxygenValue) = ScreenDisplayBuilder.CreateStatTile(
			_wideStatsWell.transform, "OxygenTile", "Oxygen", "-", TextAlignmentOptions.Left,
			captionSize: 12f, valueMinSize: 14f, valueMaxSize: 26f, captionHeight: 16f, valueHeight: 34f);
		(_, _wideTempValue) = ScreenDisplayBuilder.CreateStatTile(
			_wideStatsWell.transform, "TempTile", "Temperature", "-", TextAlignmentOptions.Right,
			captionSize: 12f, valueMinSize: 14f, valueMaxSize: 26f, captionHeight: 16f, valueHeight: 34f);
		_wideStatsWell.SetActive(false);

		_modeButton = ScreenButtonBuilder.CreateActionPad(
			content,
			title: "OFFLINE",
			onClick: OnToggleModeClicked,
			variant: ScreenVariant.Neutral,
			height: 74f
		);

		// Balanced two-column layout on wide (2x1) consoles:
		// Chamber pressure well on the left; Oxygen/Temp well stacked above a proportional Mode pad on the right.
		_wideBody = ScreenLayoutBuilder.CreateWideRow(content, "AirWideBody");
		_wideLeftCol = ScreenLayoutBuilder.CreateFlexColumn(_wideBody.transform, "AirWideLeft", flexibleWidth: 1.25f);
		_wideRightCol = ScreenLayoutBuilder.CreateFlexColumn(_wideBody.transform, "AirWideRight", flexibleWidth: 0.95f);

		_footerLabel = ScreenLayoutBuilder.CreateFooterLabel(content, string.Empty);
		_footerLabel.gameObject.SetActive(false);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_wideBody == null || _telemetryWell == null || _modeButton == null) {
			return;
		}

		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		bool expanded = isWide || isTall;
		_wideBody.SetActive(isWide);
		_wideStatsWell?.SetActive(expanded);
		_oxygenRow?.SetActive(!expanded);
		_temperatureRow?.SetActive(!expanded);

		LayoutElement wellLe = _telemetryWell.GetComponent<LayoutElement>();
		LayoutElement valLe = _pressureValue.GetComponent<LayoutElement>();
		LayoutElement statsLe = _wideStatsWell.GetComponent<LayoutElement>();
		LayoutElement btnLe = _modeButton.GetComponent<LayoutElement>();

		_pressureValue.fontSizeMax = expanded ? 66f : 46f;
		valLe.preferredHeight = expanded ? 76f : 52f;
		valLe.minHeight = expanded ? 76f : 52f;

		if (isWide) {
			ScreenLayoutBuilder.ReparentInOrder(_wideBody.transform, 0, _wideLeftCol.transform, _wideRightCol.transform);
			ScreenLayoutBuilder.ReparentInOrder(_wideLeftCol.transform, 0, _telemetryWell.transform, _footerLabel.transform);
			ScreenLayoutBuilder.ReparentInOrder(_wideRightCol.transform, 0, _wideStatsWell.transform, _modeButton.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(wellLe, flexibleWidth: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(statsLe, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(btnLe, 140f, flexibleWidth: 1f);
		} else {
			ScreenLayoutBuilder.ReparentInOrder(
				_contentRoot,
				1,
				_telemetryWell.transform,
				_wideStatsWell != null ? _wideStatsWell.transform : null,
				_modeButton.transform,
				_footerLabel.transform
			);
			ScreenLayoutBuilder.SetFlexibleLayout(wellLe, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(statsLe, 72f, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(btnLe, isTall ? 132f : 74f, flexibleWidth: 1f);
		}
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_air == null) {
			return;
		}

		string customTitle = GetCustomConsoleTitle();
		bool showHeader = !string.IsNullOrEmpty(customTitle);
		_headerRow.SetActive(showHeader);
		if (showHeader) {
			_headerTitle.text = customTitle;
			_headerBadge.text = string.Empty;
		}

		AirControl effective = _air.MasterMotherboard as AirControl ?? _air;
		bool hasSensors = effective.GasSensors != null && effective.GasSensors.Count > 0;
		bool hasVents = effective.ActiveVents != null && effective.ActiveVents.Count > 0;
		bool configError = effective.ControlMode != AirControlMode.Offline && (!hasSensors || !hasVents);

		if (!hasSensors) {
			_pressureValue.text = "-";
			_pressureValue.color = ScreenTheme.TextMuted;
			_pressureStateLabel.gameObject.SetActive(false);
			_pressureGauge.SetValue(0f);
			_pressureGauge.SetVariant(ScreenVariant.Neutral);
			_oxygenValue.text = "-";
			_oxygenValue.color = ScreenTheme.TextMuted;
			_temperatureValue.text = "-";
			_temperatureValue.color = ScreenTheme.TextMuted;
			if (_wideStatsWell != null && _wideStatsWell.activeSelf) {
				_wideOxygenValue.text = "-";
				_wideOxygenValue.color = ScreenTheme.TextMuted;
				_wideTempValue.text = "-";
				_wideTempValue.color = ScreenTheme.TextMuted;
			}
		} else {
			ReadAverageSensorAtmosphere(effective, out double pressureKpa, out double o2Kpa, out double avgTempKelvin);
			double oneAtm = Chemistry.OneAtmosphere.ToDouble();
			double armstrong = Chemistry.ArmstrongLimit.ToDouble();
			double minO2 = Chemistry.MinimumOxygenPartialPressure.ToDouble();

			AtmosSeverity pressureSeverity = ControlBoardFormatting.ClassifyAirControlPressure(
				pressureKpa, out string pressureLabel, armstrong, oneAtm);
			AtmosSeverity o2Severity = ControlBoardFormatting.ClassifyOxygenPartialPressure(o2Kpa, minO2);

			_pressureValue.text = ControlBoardFormatting.FormatPressureKpa(pressureKpa);
			_pressureValue.color = ScreenTheme.TextPrimary;
			bool showState = pressureSeverity != AtmosSeverity.Nominal;
			_pressureStateLabel.gameObject.SetActive(showState);
			if (showState) {
				_pressureStateLabel.text = pressureLabel;
				_pressureStateLabel.color = SeverityToTextColor(pressureSeverity, ScreenTheme.TextMuted);
			}

			float gaugeFill = oneAtm > 0.001 ? Mathf.Clamp01((float)(pressureKpa / oneAtm)) : 0f;
			_pressureGauge.SetValue(gaugeFill);
			_pressureGauge.SetVariant(SeverityToGaugeVariant(pressureSeverity));

			string o2Text = ControlBoardFormatting.FormatPressureKpa(o2Kpa);
			Color o2Col = SeverityToTextColor(o2Severity, ScreenTheme.TextPrimary);
			_oxygenValue.text = o2Text;
			_oxygenValue.color = o2Col;

			string tempText = ControlBoardFormatting.FormatCelsiusFromKelvin(avgTempKelvin);
			Color tempCol = avgTempKelvin > 0.01 ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
			_temperatureValue.text = tempText;
			_temperatureValue.color = tempCol;

			if (_wideStatsWell != null && _wideStatsWell.activeSelf) {
				_wideOxygenValue.text = o2Text;
				_wideOxygenValue.color = o2Col;
				_wideTempValue.text = tempText;
				_wideTempValue.color = tempCol;
			}
		}

		(string modeTitle, ScreenVariant modeVariant) = effective.ControlMode switch {
			AirControlMode.Pressure => ("PRESSURE", ScreenVariant.Light),
			AirControlMode.Draught => ("DRAUGHT", ScreenVariant.Light),
			_ => ("OFFLINE", ScreenVariant.Neutral)
		};
		ScreenButtonBuilder.SetActionPadState(_modeButton, modeVariant, modeTitle);

		if (!hasSensors && !hasVents) {
			_footerLabel.gameObject.SetActive(true);
			_footerLabel.text = "Not set up";
			_footerLabel.color = ScreenTheme.TextMuted;
		} else if (configError) {
			_footerLabel.gameObject.SetActive(true);
			_footerLabel.text = !hasSensors ? "Missing gas sensor" : "Missing active vent";
			_footerLabel.color = ScreenTheme.VariantDanger;
		} else {
			_footerLabel.gameObject.SetActive(false);
		}
	}

	/// <inheritdoc />
	public override ConfigDeviceBadge? DescribeConfigDevice(Device device) {
		if (_air == null || device == null) {
			return null;
		}

		bool isLinked = _air.LinkedDevices != null && _air.LinkedDevices.Contains(device);
		Color badgeColor = isLinked ? ScreenTheme.VariantSuccess : ScreenTheme.TextMuted;

		if (device is IPoweredVent vent) {
			string dir = vent.VentDirection == VentDirection.Inward ? "INWARD" : "OUTWARD";
			return new ConfigDeviceBadge(dir, badgeColor);
		}

		if (device is GasSensor) {
			return new ConfigDeviceBadge("SENSOR", badgeColor);
		}

		return null;
	}

	/// <summary>Averages pressure, oxygen partial pressure, and temperature across all linked gas sensors.</summary>
	private static void ReadAverageSensorAtmosphere(
		AirControl board,
		out double pressureKpa,
		out double o2Kpa,
		out double tempKelvin
	) {
		pressureKpa = 0.0;
		o2Kpa = 0.0;
		tempKelvin = 0.0;
		var sensors = board.GasSensors;
		if (sensors == null || sensors.Count == 0) {
			return;
		}

		double pSum = 0.0;
		double o2Sum = 0.0;
		double tSum = 0.0;
		int pCount = 0;
		int tCount = 0;

		for (int i = 0; i < sensors.Count; i++) {
			GasSensor sensor = sensors[i];
			if (sensor == null) {
				continue;
			}
			double p = sensor.AirPressure.ToDouble();
			double o2 = sensor.PartialPressureO2.ToDouble();
			if (!double.IsNaN(p) && !double.IsInfinity(p)) {
				pSum += p;
				o2Sum += !double.IsNaN(o2) && !double.IsInfinity(o2) ? o2 : 0.0;
				pCount++;
			}
			double k = sensor.AirTemperature.ToDouble();
			if (!double.IsNaN(k) && !double.IsInfinity(k) && k > 0.01) {
				tSum += k;
				tCount++;
			}
		}

		if (pCount > 0) {
			pressureKpa = pSum / pCount;
			o2Kpa = o2Sum / pCount;
		}
		if (tCount > 0) {
			tempKelvin = tSum / tCount;
		}
	}

	/// <summary>Maps an atmospheric severity band to its corresponding text colour.</summary>
	private static Color SeverityToTextColor(AtmosSeverity severity, Color nominalColor) {
		return severity switch {
			AtmosSeverity.Critical => ScreenTheme.VariantDanger,
			AtmosSeverity.Caution => ScreenTheme.VariantWarning,
			_ => nominalColor
		};
	}

	/// <summary>Maps an atmospheric severity band to its corresponding gauge colour variant.</summary>
	private static ScreenVariant SeverityToGaugeVariant(AtmosSeverity severity) {
		return severity switch {
			AtmosSeverity.Critical => ScreenVariant.Danger,
			AtmosSeverity.Caution => ScreenVariant.Warning,
			_ => ScreenVariant.Success
		};
	}

	/// <summary>Cycles the board between Offline, Pressure, and Draught modes.</summary>
	private void OnToggleModeClicked() {
		_air?.ButtonToggleMode();
		ConsoleBoardHost.NotifyDirty(_air);
	}
}
