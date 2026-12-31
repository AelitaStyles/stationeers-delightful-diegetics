// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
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
		(_headerRow, _headerTitle, _headerBadge, _modeButton, _footerLabel) =
			AirControlChromeHelper.CreateChrome(content, OnToggleModeClicked);
		(_telemetryWell, _pressureValue, _pressureStateLabel, _pressureGauge, _oxygenValue, _oxygenRow, _temperatureValue, _temperatureRow) =
			AirControlViewBuilder.CreateTelemetryWell(content);
		(_wideStatsWell, _wideOxygenValue, _wideTempValue) = AirControlViewBuilder.CreateWideStatsWell(content);
		(_wideBody, _wideLeftCol, _wideRightCol) = AirControlViewBuilder.CreateWideContainers(content);
		AirControlChromeHelper.OrderInitialChildren(content, _headerRow, _telemetryWell, _wideStatsWell, _modeButton, _wideBody, _footerLabel);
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
		AirControlViewBuilder.ApplyLayout(
			_contentRoot, _wideBody, _wideLeftCol, _wideRightCol, _telemetryWell, _wideStatsWell,
			_modeButton, _footerLabel, _pressureValue, isWide, isTall);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_air == null) {
			return;
		}

		UpdateHeader();

		AirControl effective = _air.MasterMotherboard as AirControl ?? _air;
		bool hasSensors = effective.GasSensors != null && effective.GasSensors.Count > 0;
		bool hasVents = effective.ActiveVents != null && effective.ActiveVents.Count > 0;

		if (!hasSensors) {
			AirControlTelemetryApplier.ApplyNoSensorsState(
				_pressureValue, _pressureStateLabel, _pressureGauge,
				_oxygenValue, _temperatureValue, _wideStatsWell, _wideOxygenValue, _wideTempValue);
		} else {
			AirControlTelemetryApplier.ApplySnapshot(
				AirControlSensorSampler.Sample(effective),
				_pressureValue, _pressureStateLabel, _pressureGauge,
				_oxygenValue, _temperatureValue, _wideStatsWell, _wideOxygenValue, _wideTempValue);
		}

		AirControlChromeHelper.UpdateModePad(_modeButton, effective.ControlMode);
		AirControlChromeHelper.UpdateFooter(_footerLabel, effective.ControlMode, hasSensors, hasVents);
	}

	/// <inheritdoc />
	public override ConfigDeviceBadge? DescribeConfigDevice(Device device) =>
		AirControlSensorSampler.DescribeConfigDevice(_air, device);

	private void UpdateHeader() {
		string customTitle = GetCustomConsoleTitle();
		bool showHeader = !string.IsNullOrEmpty(customTitle);
		_headerRow.SetActive(showHeader);
		if (showHeader) {
			_headerTitle.text = customTitle;
			_headerBadge.text = string.Empty;
		}
	}

	private void OnToggleModeClicked() {
		_air?.ButtonToggleMode();
		ConsoleBoardHost.NotifyDirty(_air);
	}
}

/// <summary>Applies atmospheric telemetry snapshots to <see cref="AirControlAdapter"/> readouts.</summary>
internal static class AirControlTelemetryApplier {
	/// <summary>Clears telemetry readouts and gauge fill when no gas sensors are linked.</summary>
	public static void ApplyNoSensorsState(
		TextMeshProUGUI pressureValue,
		TextMeshProUGUI pressureStateLabel,
		ScreenGauge pressureGauge,
		TextMeshProUGUI oxygenValue,
		TextMeshProUGUI temperatureValue,
		GameObject wideStatsWell,
		TextMeshProUGUI wideOxygenValue,
		TextMeshProUGUI wideTempValue
	) {
		pressureValue.text = "-";
		pressureValue.color = ScreenTheme.TextMuted;
		pressureStateLabel.gameObject.SetActive(false);
		pressureGauge.SetValue(0f);
		pressureGauge.SetVariant(ScreenVariant.Neutral);
		ApplyOxygenAndTemp(
			"-", ScreenTheme.TextMuted, "-", ScreenTheme.TextMuted,
			oxygenValue, temperatureValue, wideStatsWell, wideOxygenValue, wideTempValue);
	}

	/// <summary>Applies an averaged <see cref="AirControlTelemetrySnapshot"/> to all pressure, O2, and temperature widgets.</summary>
	public static void ApplySnapshot(
		AirControlTelemetrySnapshot snap,
		TextMeshProUGUI pressureValue,
		TextMeshProUGUI pressureStateLabel,
		ScreenGauge pressureGauge,
		TextMeshProUGUI oxygenValue,
		TextMeshProUGUI temperatureValue,
		GameObject wideStatsWell,
		TextMeshProUGUI wideOxygenValue,
		TextMeshProUGUI wideTempValue
	) {
		pressureValue.text = snap.PressureText;
		pressureValue.color = ScreenTheme.TextPrimary;
		pressureStateLabel.gameObject.SetActive(snap.ShowPressureState);
		if (snap.ShowPressureState) {
			pressureStateLabel.text = snap.PressureStateLabel;
			pressureStateLabel.color = snap.PressureStateColor;
		}

		pressureGauge.SetValue(snap.GaugeFill);
		pressureGauge.SetVariant(snap.GaugeVariant);
		ApplyOxygenAndTemp(
			snap.OxygenText, snap.OxygenColor, snap.TempText, snap.TempColor,
			oxygenValue, temperatureValue, wideStatsWell, wideOxygenValue, wideTempValue);
	}

	private static void ApplyOxygenAndTemp(
		string o2Text,
		Color o2Col,
		string tempText,
		Color tempCol,
		TextMeshProUGUI oxygenValue,
		TextMeshProUGUI temperatureValue,
		GameObject wideStatsWell,
		TextMeshProUGUI wideOxygenValue,
		TextMeshProUGUI wideTempValue
	) {
		oxygenValue.text = o2Text;
		oxygenValue.color = o2Col;
		temperatureValue.text = tempText;
		temperatureValue.color = tempCol;

		if (wideStatsWell != null && wideStatsWell.activeSelf) {
			wideOxygenValue.text = o2Text;
			wideOxygenValue.color = o2Col;
			wideTempValue.text = tempText;
			wideTempValue.color = tempCol;
		}
	}
}

/// <summary>Header, mode action pad, and footer helpers for <see cref="AirControlAdapter"/>.</summary>
internal static class AirControlChromeHelper {
	/// <summary>Creates the header row, mode toggle action pad, and configuration error footer.</summary>
	public static (GameObject HeaderRow, TextMeshProUGUI HeaderTitle, TextMeshProUGUI HeaderBadge, Button ModeButton, TextMeshProUGUI FooterLabel)
		CreateChrome(RectTransform content, System.Action onToggleMode) {
		(TextMeshProUGUI headerTitle, TextMeshProUGUI headerBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, string.Empty, height: 26f, titleSize: 15f, badgeSize: 12f);
		GameObject headerRow = headerTitle.transform.parent.gameObject;
		headerRow.SetActive(false);

		Button modeButton = ScreenButtonBuilder.CreateActionPad(
			content, title: "OFFLINE", onClick: onToggleMode, variant: ScreenVariant.Neutral, height: 74f);
		TextMeshProUGUI footerLabel = ScreenLayoutBuilder.CreateFooterLabel(content, string.Empty);
		footerLabel.gameObject.SetActive(false);
		return (headerRow, headerTitle, headerBadge, modeButton, footerLabel);
	}

	/// <summary>Places Air Control top-level widgets in default portrait sibling order.</summary>
	public static void OrderInitialChildren(
		RectTransform content,
		GameObject headerRow,
		GameObject telemetryWell,
		GameObject wideStatsWell,
		Button modeButton,
		GameObject wideBody,
		TextMeshProUGUI footerLabel
	) {
		ScreenLayoutBuilder.ReparentInOrder(
			content, 0, headerRow.transform, telemetryWell.transform, wideStatsWell.transform,
			modeButton.transform, wideBody.transform, footerLabel.transform);
	}

	/// <summary>Updates the primary action pad label and variant to reflect <paramref name="mode"/>.</summary>
	public static void UpdateModePad(Button modeButton, AirControlMode mode) {
		(string modeTitle, ScreenVariant modeVariant) = mode switch {
			AirControlMode.Pressure => ("PRESSURE", ScreenVariant.Light),
			AirControlMode.Draught => ("DRAUGHT", ScreenVariant.Light),
			_ => ("OFFLINE", ScreenVariant.Neutral)
		};
		ScreenButtonBuilder.SetActionPadState(modeButton, modeVariant, modeTitle);
	}

	/// <summary>Shows or hides the footer diagnostic hint when sensors or vents are missing.</summary>
	public static void UpdateFooter(TextMeshProUGUI footerLabel, AirControlMode mode, bool hasSensors, bool hasVents) {
		bool configError = mode != AirControlMode.Offline && (!hasSensors || !hasVents);
		if (!hasSensors && !hasVents) {
			footerLabel.gameObject.SetActive(true);
			footerLabel.text = "Not set up";
			footerLabel.color = ScreenTheme.TextMuted;
		} else if (configError) {
			footerLabel.gameObject.SetActive(true);
			footerLabel.text = !hasSensors ? "Missing gas sensor" : "Missing active vent";
			footerLabel.color = ScreenTheme.VariantDanger;
		} else {
			footerLabel.gameObject.SetActive(false);
		}
	}
}

/// <summary>Snapshot of averaged and classified telemetry for <see cref="AirControlAdapter"/>.</summary>
internal readonly struct AirControlTelemetrySnapshot {
	public readonly string PressureText;
	public readonly bool ShowPressureState;
	public readonly string PressureStateLabel;
	public readonly Color PressureStateColor;
	public readonly float GaugeFill;
	public readonly ScreenVariant GaugeVariant;
	public readonly string OxygenText;
	public readonly Color OxygenColor;
	public readonly string TempText;
	public readonly Color TempColor;

	/// <summary>Creates an atmospheric telemetry snapshot for <see cref="AirControlAdapter"/>.</summary>
	public AirControlTelemetrySnapshot(
		string pressureText,
		bool showPressureState,
		string pressureStateLabel,
		Color pressureStateColor,
		float gaugeFill,
		ScreenVariant gaugeVariant,
		string oxygenText,
		Color oxygenColor,
		string tempText,
		Color tempColor
	) {
		PressureText = pressureText;
		ShowPressureState = showPressureState;
		PressureStateLabel = pressureStateLabel;
		PressureStateColor = pressureStateColor;
		GaugeFill = gaugeFill;
		GaugeVariant = gaugeVariant;
		OxygenText = oxygenText;
		OxygenColor = oxygenColor;
		TempText = tempText;
		TempColor = tempColor;
	}
}

/// <summary>UI widget construction helpers for <see cref="AirControlAdapter"/>.</summary>
internal static class AirControlViewBuilder {
	/// <summary>Builds the central pressure readout, fill gauge, and stacked oxygen/temperature rows.</summary>
	public static (
		GameObject Well,
		TextMeshProUGUI PressureValue,
		TextMeshProUGUI PressureStateLabel,
		ScreenGauge PressureGauge,
		TextMeshProUGUI OxygenValue,
		GameObject OxygenRow,
		TextMeshProUGUI TempValue,
		GameObject TempRow
	) CreateTelemetryWell(RectTransform content) {
		GameObject well = ScreenLayoutBuilder.CreateWell(
			content, "AirTelemetryWell", verticalLayout: true, padding: 14, spacing: 8f);
		well.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

		var (titleLabel, valueLabel, unitLabel) = ScreenDisplayBuilder.CreateReadout(
			well.transform, title: string.Empty, initialValue: "-", unit: "kPa", height: 92f);
		titleLabel.gameObject.SetActive(false);
		valueLabel.fontSizeMax = 46f;
		valueLabel.GetComponent<LayoutElement>().preferredHeight = 52f;
		valueLabel.GetComponent<LayoutElement>().minHeight = 52f;
		unitLabel.fontSizeMax = 14f;
		unitLabel.GetComponent<LayoutElement>().preferredHeight = 20f;
		unitLabel.GetComponent<LayoutElement>().minHeight = 20f;
		unitLabel.gameObject.SetActive(false);

		ScreenGauge pressureGauge = ScreenDisplayBuilder.CreateGauge(
			well.transform, initialValue: 0f, variant: ScreenVariant.Neutral, vertical: false, thickness: 18f);

		(_, TextMeshProUGUI oxygenValue) = ScreenDisplayBuilder.CreateMetricRow(well.transform, "Oxygen", "-", height: 24f);
		GameObject oxygenRow = oxygenValue.transform.parent.gameObject;
		(_, TextMeshProUGUI tempValue) = ScreenDisplayBuilder.CreateMetricRow(well.transform, "Temperature", "-", height: 24f);
		GameObject tempRow = tempValue.transform.parent.gameObject;

		return (well, valueLabel, unitLabel, pressureGauge, oxygenValue, oxygenRow, tempValue, tempRow);
	}

	/// <summary>Builds the horizontal oxygen and temperature stat strip used in wide and tall layouts.</summary>
	public static (GameObject Well, TextMeshProUGUI OxygenValue, TextMeshProUGUI TempValue) CreateWideStatsWell(RectTransform content) {
		GameObject well = ScreenLayoutBuilder.CreateStatStrip(content, "AirWideStatsWell", height: 68f, spacing: 12f, paddingX: 16, paddingY: 10);
		well.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
		(_, TextMeshProUGUI oxygenValue) = ScreenDisplayBuilder.CreateStatTile(
			well.transform, "OxygenTile", "Oxygen", "-", TextAlignmentOptions.Left,
			captionSize: 12f, valueMinSize: 14f, valueMaxSize: 26f, captionHeight: 16f, valueHeight: 34f);
		(_, TextMeshProUGUI tempValue) = ScreenDisplayBuilder.CreateStatTile(
			well.transform, "TempTile", "Temperature", "-", TextAlignmentOptions.Right,
			captionSize: 12f, valueMinSize: 14f, valueMaxSize: 26f, captionHeight: 16f, valueHeight: 34f);
		well.SetActive(false);
		return (well, oxygenValue, tempValue);
	}

	/// <summary>Creates the two-column container row used when mounted on wide consoles.</summary>
	public static (GameObject WideBody, GameObject LeftCol, GameObject RightCol) CreateWideContainers(RectTransform content) {
		GameObject wideBody = ScreenLayoutBuilder.CreateWideRow(content, "AirWideBody");
		GameObject leftCol = ScreenLayoutBuilder.CreateFlexColumn(wideBody.transform, "AirWideLeft", flexibleWidth: 1.25f);
		GameObject rightCol = ScreenLayoutBuilder.CreateFlexColumn(wideBody.transform, "AirWideRight", flexibleWidth: 0.95f);
		return (wideBody, leftCol, rightCol);
	}

	/// <summary>Reflows the Air Control widgets between compact, wide, and tall console aspect layouts.</summary>
	public static void ApplyLayout(
		RectTransform contentRoot,
		GameObject wideBody,
		GameObject wideLeftCol,
		GameObject wideRightCol,
		GameObject telemetryWell,
		GameObject wideStatsWell,
		Button modeButton,
		TextMeshProUGUI footerLabel,
		TextMeshProUGUI pressureValue,
		bool isWide,
		bool isTall
	) {
		bool expanded = isWide || isTall;
		LayoutElement valLe = pressureValue.GetComponent<LayoutElement>();
		pressureValue.fontSizeMax = expanded ? 66f : 46f;
		valLe.preferredHeight = expanded ? 76f : 52f;
		valLe.minHeight = expanded ? 76f : 52f;

		if (isWide) {
			ScreenLayoutBuilder.ReparentInOrder(wideBody.transform, 0, wideLeftCol.transform, wideRightCol.transform);
			ScreenLayoutBuilder.ReparentInOrder(wideLeftCol.transform, 0, telemetryWell.transform, footerLabel.transform);
			ScreenLayoutBuilder.ReparentInOrder(wideRightCol.transform, 0, wideStatsWell.transform, modeButton.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(telemetryWell.GetComponent<LayoutElement>(), flexibleWidth: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(wideStatsWell.GetComponent<LayoutElement>(), flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(modeButton.GetComponent<LayoutElement>(), 140f, flexibleWidth: 1f);
			return;
		}

		ScreenLayoutBuilder.ReparentInOrder(
			contentRoot,
			1,
			telemetryWell.transform,
			wideStatsWell != null ? wideStatsWell.transform : null,
			modeButton.transform,
			footerLabel.transform
		);
		ScreenLayoutBuilder.SetFlexibleLayout(telemetryWell.GetComponent<LayoutElement>(), flexibleWidth: 1f);
		UiPrimitives.SetFixedHeight(wideStatsWell.GetComponent<LayoutElement>(), 72f, flexibleWidth: 1f);
		UiPrimitives.SetFixedHeight(modeButton.GetComponent<LayoutElement>(), isTall ? 132f : 74f, flexibleWidth: 1f);
	}
}

/// <summary>Sensor sampling, atmospheric classification, and config badge helper for <see cref="AirControlAdapter"/>.</summary>
internal static class AirControlSensorSampler {
	/// <summary>Samples averaged chamber pressure, O2 partial pressure, and temperature across linked sensors.</summary>
	public static AirControlTelemetrySnapshot Sample(AirControl board) {
		ReadAverageSensorAtmosphere(board, out double pressureKpa, out double o2Kpa, out double avgTempKelvin);
		double oneAtm = Chemistry.OneAtmosphere.ToDouble();
		double armstrong = Chemistry.ArmstrongLimit.ToDouble();
		double minO2 = Chemistry.MinimumOxygenPartialPressure.ToDouble();

		AtmosSeverity pressureSeverity = ControlBoardFormatting.ClassifyAirControlPressure(
			pressureKpa, out string pressureLabel, armstrong, oneAtm);
		AtmosSeverity o2Severity = ControlBoardFormatting.ClassifyOxygenPartialPressure(o2Kpa, minO2);

		float gaugeFill = oneAtm > 0.001 ? Mathf.Clamp01((float)(pressureKpa / oneAtm)) : 0f;
		return new AirControlTelemetrySnapshot(
			pressureText: ControlBoardFormatting.FormatPressureKpa(pressureKpa),
			showPressureState: pressureSeverity != AtmosSeverity.Nominal,
			pressureStateLabel: pressureLabel,
			pressureStateColor: SeverityToTextColor(pressureSeverity, ScreenTheme.TextMuted),
			gaugeFill: gaugeFill,
			gaugeVariant: SeverityToGaugeVariant(pressureSeverity),
			oxygenText: ControlBoardFormatting.FormatPressureKpa(o2Kpa),
			oxygenColor: SeverityToTextColor(o2Severity, ScreenTheme.TextPrimary),
			tempText: ControlBoardFormatting.FormatCelsiusFromKelvin(avgTempKelvin),
			tempColor: avgTempKelvin > 0.01 ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted
		);
	}

	/// <summary>Returns the config-list device badge for linked vents and gas sensors.</summary>
	public static ConfigDeviceBadge? DescribeConfigDevice(AirControl board, Device device) {
		if (board == null || device == null) {
			return null;
		}

		bool isLinked = board.LinkedDevices != null && board.LinkedDevices.Contains(device);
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
			AccumulateSensor(sensors[i], ref pSum, ref o2Sum, ref pCount, ref tSum, ref tCount);
		}

		if (pCount > 0) {
			pressureKpa = pSum / pCount;
			o2Kpa = o2Sum / pCount;
		}
		if (tCount > 0) {
			tempKelvin = tSum / tCount;
		}
	}

	private static void AccumulateSensor(
		GasSensor sensor,
		ref double pSum,
		ref double o2Sum,
		ref int pCount,
		ref double tSum,
		ref int tCount
	) {
		if (sensor == null) {
			return;
		}

		double p = sensor.AirPressure.ToDouble();
		if (IsFinite(p)) {
			double o2 = sensor.PartialPressureO2.ToDouble();
			pSum += p;
			o2Sum += IsFinite(o2) ? o2 : 0.0;
			pCount++;
		}

		double k = sensor.AirTemperature.ToDouble();
		if (IsFinite(k) && k > 0.01) {
			tSum += k;
			tCount++;
		}
	}

	private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

	private static Color SeverityToTextColor(AtmosSeverity severity, Color nominalColor) => severity switch {
		AtmosSeverity.Critical => ScreenTheme.VariantDanger,
		AtmosSeverity.Caution => ScreenTheme.VariantWarning,
		_ => nominalColor
	};

	private static ScreenVariant SeverityToGaugeVariant(AtmosSeverity severity) => severity switch {
		AtmosSeverity.Critical => ScreenVariant.Danger,
		AtmosSeverity.Caution => ScreenVariant.Warning,
		_ => ScreenVariant.Success
	};
}
