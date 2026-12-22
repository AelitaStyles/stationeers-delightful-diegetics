// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Patches;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Snapshot of averaged chamber telemetry and hazard status for an airlock board.</summary>
internal readonly struct AirlockChamberSnapshot {
	public readonly bool HasSensors;
	public readonly string FormattedPressure;
	public readonly float GaugeFill;
	public readonly ScreenVariant GaugeVariant;
	public readonly string FormattedTemp;
	public readonly string HazardText;

	public AirlockChamberSnapshot(
		bool hasSensors,
		string formattedPressure,
		float gaugeFill,
		ScreenVariant gaugeVariant,
		string formattedTemp,
		string hazardText
	) {
		HasSensors = hasSensors;
		FormattedPressure = formattedPressure;
		GaugeFill = gaugeFill;
		GaugeVariant = gaugeVariant;
		FormattedTemp = formattedTemp;
		HazardText = hazardText;
	}
}

/// <summary>
/// Thread-safe chamber sensor sampling, hazard evaluation, and config device badge classification
/// for <see cref="AirlockBoardAdapterBase"/>.
/// </summary>
internal static class AirlockSensorSampler {
	/// <summary>Accumulates summed sensor readings across all connected chamber gas sensors.</summary>
	private struct SensorTotals {
		public double PressureSum;
		public double TempSum;
		public int PressureCount;
		public int TempCount;
		public int AtmosCount;
		public bool Ignited;
		public double OxygenRatio;
		public double VolatilesRatio;
		public double CarbonDioxideRatio;
		public double ToxicOtherRatio;
		public double AcidRatio;
	}

	/// <summary>Samples linked chamber sensors and evaluates severity and crew hazard alerts.</summary>
	public static AirlockChamberSnapshot Sample(AirlockControlBase effective, bool isTransit, string stateCaption) {
		bool hasSensors = effective.GasSensors != null && effective.GasSensors.Count > 0;
		if (!hasSensors) {
			return new AirlockChamberSnapshot(false, "-", 0f, ScreenVariant.Neutral, "-", null);
		}

		ReadChamberSensorData(effective, out SensorTotals totals);
		return BuildSnapshot(
			effective.ReferenceId,
			totals,
			ResolveReferenceTargetKpa(effective),
			string.Equals(stateCaption, "INTERIOR", StringComparison.Ordinal),
			isTransit
		);
	}

	/// <summary>Samples a single chamber <see cref="GasSensor"/> (used by headless logic airlock controllers).</summary>
	public static AirlockChamberSnapshot SampleSingleSensor(
		long controllerId,
		GasSensor sensor,
		double targetInteriorKpa,
		bool checkBreathability,
		bool isTransit
	) {
		if (sensor == null) {
			return new AirlockChamberSnapshot(false, "-", 0f, ScreenVariant.Neutral, "-", null);
		}
		SensorTotals totals = default;
		AccumulateSensor(sensor, ref totals);
		double refKpa = targetInteriorKpa > 1.0 ? targetInteriorKpa : Chemistry.OneAtmosphere.ToDouble();
		return BuildSnapshot(controllerId, totals, refKpa, checkBreathability, isTransit);
	}

	/// <summary>Builds a formatted <see cref="AirlockChamberSnapshot"/> from accumulated sensor totals.</summary>
	private static AirlockChamberSnapshot BuildSnapshot(
		long controllerId,
		SensorTotals totals,
		double targetRefKpa,
		bool checkBreathability,
		bool isTransit
	) {
		double pressureKpa = totals.PressureCount > 0 ? totals.PressureSum / totals.PressureCount : 0.0;
		double tempKelvin = totals.TempCount > 0 ? totals.TempSum / totals.TempCount : 0.0;
		double armstrong = Chemistry.ArmstrongLimit.ToDouble();

		AtmosSeverity severity = ControlBoardFormatting.ClassifyAirlockPressure(pressureKpa, armstrong, targetRefKpa);
		float gaugeFill = targetRefKpa > 0.5 ? Mathf.Clamp01((float)(pressureKpa / targetRefKpa)) : 0f;
		ScreenVariant gaugeVariant = ResolveGaugeVariant(isTransit, severity);

		AirlockCrewPreset preset = AirlockCrewPresets.Get(controllerId);
		string hazardText = ControlBoardFormatting.EvaluateAirlockHazard(
			preset,
			checkBreathability,
			totals.Ignited,
			pressureKpa,
			tempKelvin,
			totals.OxygenRatio,
			totals.VolatilesRatio,
			totals.CarbonDioxideRatio,
			totals.ToxicOtherRatio,
			totals.AcidRatio
		);

		return new AirlockChamberSnapshot(
			hasSensors: true,
			formattedPressure: ControlBoardFormatting.FormatPressureKpa(pressureKpa),
			gaugeFill: gaugeFill,
			gaugeVariant: gaugeVariant,
			formattedTemp: ControlBoardFormatting.FormatCelsiusFromKelvin(tempKelvin),
			hazardText: hazardText
		);
	}

	/// <summary>Classifies a device row's role badge for airlock configuration screens.</summary>
	public static ConfigDeviceBadge? DescribeConfigDevice(
		AirlockControlBase board,
		Device device,
		Func<IPoweredVent, bool, ConfigDeviceBadge> describeVent
	) {
		if (board == null || device == null) {
			return null;
		}

		bool isLinked = board.LinkedDevices != null && board.LinkedDevices.Contains(device);
		if (device is Door door) {
			return DescribeDoorConfigDevice(board, door);
		}
		if (device is IPoweredVent vent) {
			return describeVent(vent, isLinked);
		}
		return DescribeAccessoryConfigDevice(device, isLinked);
	}

	private static ConfigDeviceBadge DescribeDoorConfigDevice(AirlockControlBase board, Door door) {
		if (door == board.ExteriorAirlock) {
			return new ConfigDeviceBadge("EXTERIOR", ScreenTheme.VariantSuccess);
		}
		if (door == board.InteriorAirlock) {
			return new ConfigDeviceBadge("INTERIOR", ScreenTheme.VariantSuccess);
		}
		if (!board.ExteriorAirlock) {
			return new ConfigDeviceBadge("+ EXTERIOR", ScreenTheme.TextMuted);
		}
		if (!board.InteriorAirlock) {
			return new ConfigDeviceBadge("+ INTERIOR", ScreenTheme.TextMuted);
		}
		return new ConfigDeviceBadge("FULL", ScreenTheme.TextMuted, canInteract: false);
	}

	private static ConfigDeviceBadge? DescribeAccessoryConfigDevice(Device device, bool isLinked) {
		Color badgeColor = isLinked ? ScreenTheme.VariantSuccess : ScreenTheme.TextMuted;
		if (device is WallLight) {
			return new ConfigDeviceBadge("LIGHT", badgeColor);
		}
		if (device is Speaker) {
			return new ConfigDeviceBadge("SPEAKER", badgeColor);
		}
		if (device is GasSensor) {
			return new ConfigDeviceBadge("SENSOR", badgeColor);
		}
		return null;
	}

	private static ScreenVariant ResolveGaugeVariant(bool isTransit, AtmosSeverity severity) {
		if (isTransit) {
			return ScreenVariant.Warning;
		}
		return severity switch {
			AtmosSeverity.Critical => ScreenVariant.Danger,
			AtmosSeverity.Caution => ScreenVariant.Warning,
			_ => ScreenVariant.Success
		};
	}

	private static double ResolveReferenceTargetKpa(AirlockControlBase effective) {
		if (effective is AdvancedAirlockControl adv) {
			double target = adv.AirlockControlState is AdvancedAirlockState.PressurizedExternal or AdvancedAirlockState.PressurizingExternal
				? adv.PressureExternal.ToDouble()
				: adv.PressureInternal.ToDouble();
			if (target > 1.0) {
				return target;
			}
		}
		return Chemistry.OneAtmosphere.ToDouble();
	}

	private static void ReadChamberSensorData(AirlockControlBase effective, out SensorTotals totals) {
		totals = default;
		lock (effective._lockGasSensors) {
			var sensors = effective.GasSensors;
			if (sensors == null || sensors.Count == 0) {
				return;
			}
			for (int i = 0; i < sensors.Count; i++) {
				AccumulateSensor(sensors[i], ref totals);
			}
		}

		if (totals.AtmosCount > 0) {
			double inv = 1.0 / totals.AtmosCount;
			totals.OxygenRatio *= inv;
			totals.VolatilesRatio *= inv;
			totals.CarbonDioxideRatio *= inv;
			totals.ToxicOtherRatio *= inv;
			totals.AcidRatio *= inv;
		}
	}

	private static void AccumulateSensor(GasSensor sensor, ref SensorTotals totals) {
		if (sensor == null) {
			return;
		}
		if (sensor.AirIgnited) {
			totals.Ignited = true;
		}
		double p = sensor.AirPressure.ToDouble();
		if (IsFinite(p)) {
			totals.PressureSum += p;
			totals.PressureCount++;
		}
		double k = sensor.AirTemperature.ToDouble();
		if (IsFinite(k) && k > 0.01) {
			totals.TempSum += k;
			totals.TempCount++;
		}
		AccumulateAtmosphere(sensor.WorldAtmosphere, ref totals);
	}

	private static void AccumulateAtmosphere(Atmosphere air, ref SensorTotals totals) {
		if (air == null || air.TotalMoles.ToDouble() <= 0.0001) {
			return;
		}
		totals.AtmosCount++;
		totals.OxygenRatio += air.GetGasTypeRatio(Chemistry.GasType.Oxygen);
		totals.VolatilesRatio += air.GetGasTypeRatio(Chemistry.GasType.Methane)
			+ air.GetGasTypeRatio(Chemistry.GasType.Hydrogen);
		totals.CarbonDioxideRatio += air.GetGasTypeRatio(Chemistry.GasType.CarbonDioxide);
		totals.ToxicOtherRatio += air.GetGasTypeRatio(Chemistry.GasType.Pollutant)
			+ air.GetGasTypeRatio(Chemistry.GasType.NitrousOxide)
			+ air.GetGasTypeRatio(Chemistry.GasType.Hydrazine)
			+ air.GetGasTypeRatio(Chemistry.GasType.Ozone)
			+ air.GetGasTypeRatio(Chemistry.GasType.Silanol);
		totals.AcidRatio += air.GetGasTypeRatio(Chemistry.GasType.HydrochloricAcid)
			+ air.GetGasTypeRatio(Chemistry.GasType.LiquidHydrochloricAcid);
	}

	private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
}

/// <summary>
/// Animated diagonal caution-stripe hazard banner for <see cref="AirlockBoardAdapterBase"/>.
/// </summary>
internal sealed class AirlockHazardBanner {
	private const float HazardScrollSpeed = 0.55f;

	private static Texture2D _hazardStripeTexture;

	private readonly GameObject _banner;
	private readonly RawImage _stripes;
	private readonly TextMeshProUGUI _label;

	private AirlockHazardBanner(GameObject banner, RawImage stripes, TextMeshProUGUI label) {
		_banner = banner;
		_stripes = stripes;
		_label = label;
	}

	/// <summary>Transform of the hazard banner root object.</summary>
	public Transform Transform => _banner.transform;

	/// <summary><c>true</c> while a hazard banner is currently visible.</summary>
	public bool IsActive { get; private set; }

	/// <summary>Releases the procedural hazard-stripe texture on plugin shutdown.</summary>
	public static void ResetStaticAssets() {
		if (_hazardStripeTexture != null) {
			UnityEngine.Object.Destroy(_hazardStripeTexture);
			_hazardStripeTexture = null;
		}
	}

	/// <summary>Builds the diagonal-stripe hazard banner inside <paramref name="parent"/>.</summary>
	public static AirlockHazardBanner Create(Transform parent) {
		GameObject banner = UiPrimitives.CreateChild(
			parent, "HazardBanner", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Mask), typeof(LayoutElement));
		Image maskBg = UiPrimitives.ConfigureSlicedImage(banner.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: false);
		maskBg.color = ScreenTheme.WellFill;
		UnityEngine.UI.Mask mask = banner.GetComponent<UnityEngine.UI.Mask>();
		mask.showMaskGraphic = true;
		UiPrimitives.SetFixedHeight(banner.GetComponent<LayoutElement>(), 38f, flexibleWidth: 1f);

		GameObject stripesGo = UiPrimitives.CreateChild(banner.transform, "HazardStripes", typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(stripesGo.GetComponent<RectTransform>());
		RawImage stripes = stripesGo.GetComponent<RawImage>();
		stripes.texture = GetHazardStripeTexture();
		stripes.uvRect = new Rect(0f, 0f, 7f, 1.1f);
		stripes.color = ScreenTheme.VariantDanger;
		stripes.raycastTarget = false;

		Image innerCard = UiPrimitives.CreateStretchedImage(
			banner.transform,
			"HazardInner",
			ScreenAssets.FlatFill,
			UiTheme.Rgb(24, 14, 16),
			raycastTarget: false,
			sliced: true,
			offsetMin: new Vector2(6f, 5f),
			offsetMax: new Vector2(-6f, -5f)
		);

		TextMeshProUGUI label = UiPrimitives.CreateCenteredLabel(
			innerCard.transform, "TOXIC AIR", fontSize: 15f, color: UiTheme.Rgb(255, 110, 110), style: FontStyles.Bold);
		label.characterSpacing = 1.5f;
		label.enableWordWrapping = false;
		banner.SetActive(false);

		return new AirlockHazardBanner(banner, stripes, label);
	}

	/// <summary>Updates the banner's fixed layout height for compact vs expanded viewports.</summary>
	public void SetExpandedHeight(bool expanded) =>
		UiPrimitives.SetFixedHeight(_banner.GetComponent<LayoutElement>(), expanded ? 46f : 36f, flexibleWidth: 1f);

	/// <summary>Updates hazard visibility, text, and stripe animation. Returns <c>true</c> if visibility toggled.</summary>
	public bool UpdateState(string hazardText) {
		IsActive = !string.IsNullOrEmpty(hazardText);
		bool changed = _banner.activeSelf != IsActive;
		_banner.SetActive(IsActive);
		if (IsActive) {
			_label.text = hazardText;
			if (_stripes != null) {
				float offset = (Time.unscaledTime * HazardScrollSpeed) % 1f;
				_stripes.uvRect = new Rect(offset, 0f, 7f, 1.1f);
			}
		}
		return changed;
	}

	private static Texture2D GetHazardStripeTexture() {
		if (_hazardStripeTexture != null) {
			return _hazardStripeTexture;
		}

		const int size = 64;
		const int stripeCount = 2;
		Color[] pixels = new Color[size * size];
		float period = (float)size / stripeCount;
		float halfPeriod = period * 0.5f;

		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				float phase = (x + y + 1f) % period;
				float rise = Mathf.Clamp01(phase / 1.2f);
				float fall = Mathf.Clamp01((halfPeriod - phase) / 1.2f);
				pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Min(rise, fall));
			}
		}

		Texture2D tex = new(size, size, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Repeat,
			hideFlags = HideFlags.HideAndDontSave
		};
		tex.SetPixels(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		_hazardStripeTexture = tex;
		return tex;
	}
}

/// <summary>
/// Chamber pressure well (horizontal bar on 1x1, semicircular arc dial + temperature on 2x1/1x2)
/// for <see cref="AirlockBoardAdapterBase"/>.
/// </summary>
internal sealed class AirlockPressurePanel {
	private readonly GameObject _well;
	private readonly TextMeshProUGUI _stateLabel;
	private readonly GameObject _arcDialHost;
	private readonly RectTransform _arcDialRect;
	private readonly ScreenArcGauge _pressureArc;
	private readonly RectTransform _readoutStack;
	private readonly TextMeshProUGUI _pressureValue;
	private readonly TextMeshProUGUI _pressureUnitLabel;
	private readonly ScreenGauge _pressureGauge;
	private readonly TextMeshProUGUI _temperatureValue;

	private AirlockPressurePanel(
		GameObject well,
		TextMeshProUGUI stateLabel,
		GameObject arcDialHost,
		RectTransform arcDialRect,
		ScreenArcGauge pressureArc,
		RectTransform readoutStack,
		TextMeshProUGUI pressureValue,
		TextMeshProUGUI pressureUnitLabel,
		ScreenGauge pressureGauge,
		TextMeshProUGUI temperatureValue
	) {
		_well = well;
		_stateLabel = stateLabel;
		_arcDialHost = arcDialHost;
		_arcDialRect = arcDialRect;
		_pressureArc = pressureArc;
		_readoutStack = readoutStack;
		_pressureValue = pressureValue;
		_pressureUnitLabel = pressureUnitLabel;
		_pressureGauge = pressureGauge;
		_temperatureValue = temperatureValue;
	}

	/// <summary>Transform of the pressure well container.</summary>
	public Transform WellTransform => _well.transform;

	/// <summary>Layout element controlling the pressure well height.</summary>
	public LayoutElement WellLayout => _well.GetComponent<LayoutElement>();

	/// <summary>Creates the chamber pressure well hierarchy inside <paramref name="content"/>.</summary>
	public static AirlockPressurePanel Create(RectTransform content) {
		GameObject well = UiPrimitives.CreateChild(
			content, "PressureWell", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(well.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			well.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(16, 16, 10, 10), alignment: TextAnchor.MiddleCenter);
		UiPrimitives.SetFixedHeight(well.GetComponent<LayoutElement>(), 112f, flexibleWidth: 1f);

		TextMeshProUGUI stateLabel = CreateStateLabel(well.transform);
		(GameObject arcDialHost, RectTransform arcDialRect, ScreenArcGauge pressureArc) = CreateArcDial(well.transform);
		(RectTransform readoutStack, TextMeshProUGUI pressureValue, TextMeshProUGUI pressureUnitLabel) = CreateReadoutStack(well.transform);
		TextMeshProUGUI temperatureValue = CreateTemperatureLabel(well.transform);

		ScreenGauge pressureGauge = ScreenDisplayBuilder.CreateGauge(
			well.transform, initialValue: 0f, variant: ScreenVariant.Neutral, vertical: false, thickness: 20f);

		return new AirlockPressurePanel(
			well, stateLabel, arcDialHost, arcDialRect, pressureArc, readoutStack, pressureValue, pressureUnitLabel, pressureGauge, temperatureValue);
	}

	/// <summary>Applies compact (1x1) or expanded (2x1/1x2) arc-dial layout inside the well.</summary>
	public void ApplyLayout(ScreenAspectLayout layout) {
		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		bool expanded = isWide || isTall;

		_arcDialHost.SetActive(expanded);
		_pressureGauge.gameObject.SetActive(!expanded);
		_temperatureValue.gameObject.SetActive(expanded);

		VerticalLayoutGroup wellGroup = _well.GetComponent<VerticalLayoutGroup>();
		LayoutElement stackLe = _readoutStack.GetComponent<LayoutElement>();
		LayoutElement valLe = _pressureValue.GetComponent<LayoutElement>();

		if (expanded) {
			ConfigureExpandedReadout(stackLe, valLe, wellGroup, isWide, isTall);
		} else {
			ConfigureCompactReadout(stackLe, valLe, wellGroup);
		}
	}

	/// <summary>Updates pressure, gauge, temperature, and state caption from <paramref name="snapshot"/>.</summary>
	public void ApplyTelemetry(AirlockChamberSnapshot snapshot, bool expanded, string stateCaption, bool isTransit) {
		if (!snapshot.HasSensors) {
			ApplyNoSensors();
		} else {
			ApplySensorValues(snapshot, expanded);
		}

		// Keep _stateLabel active at a fixed 18 px slot so the pressure readout and arc dial
		// never jump vertically when transitioning between settled and transit captions.
		_stateLabel.gameObject.SetActive(true);
		if (!string.IsNullOrEmpty(stateCaption)) {
			_stateLabel.text = stateCaption;
			_stateLabel.color = isTransit ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
		} else {
			_stateLabel.text = string.Empty;
		}
	}

	/// <summary>Repositions the pressure value/unit readout vertically to stay centred within the arc gauge.</summary>
	public void SyncArcReadoutPlacement() {
		if (_arcDialRect == null) {
			return;
		}
		Rect hostRect = _arcDialRect.rect;
		if (hostRect.width <= 24f || hostRect.height <= 24f) {
			return;
		}
		ScreenArcGauge.ComputeGeometry(hostRect, out Vector2 arcCenter, out float radius, out float thickness);
		float innerBowlWidth = Mathf.Max(96f, (radius - thickness * 0.85f) * 1.68f);
		_readoutStack.sizeDelta = new Vector2(innerBowlWidth, 84f);
		Vector2 localOffset = new(arcCenter.x - hostRect.center.x, (arcCenter.y - hostRect.center.y) + radius * 0.14f);
		_readoutStack.anchoredPosition = localOffset;
	}

	private void ApplyNoSensors() {
		_pressureValue.text = "-";
		_pressureValue.color = ScreenTheme.TextMuted;
		_pressureUnitLabel.gameObject.SetActive(false);
		_pressureGauge.SetValue(0f);
		_pressureGauge.SetVariant(ScreenVariant.Neutral);
		_pressureArc?.SetState(0f, ScreenVariant.Neutral);
		if (_temperatureValue != null) {
			_temperatureValue.text = "-";
		}
	}

	private void ApplySensorValues(AirlockChamberSnapshot snapshot, bool expanded) {
		ApplyFormattedPressure(snapshot.FormattedPressure, expanded);
		_pressureValue.color = ScreenTheme.TextPrimary;
		_pressureGauge.SetValue(snapshot.GaugeFill);
		_pressureGauge.SetVariant(snapshot.GaugeVariant);
		_pressureArc?.SetState(snapshot.GaugeFill, snapshot.GaugeVariant);

		if (_temperatureValue != null && _temperatureValue.gameObject.activeSelf) {
			_temperatureValue.text = snapshot.FormattedTemp;
		}
	}

	private void ApplyFormattedPressure(string formattedPressure, bool expanded) {
		if (expanded) {
			int unitBreak = formattedPressure.LastIndexOf(' ');
			if (unitBreak > 0) {
				_pressureValue.text = formattedPressure.Substring(0, unitBreak);
				_pressureUnitLabel.text = formattedPressure.Substring(unitBreak + 1);
				_pressureUnitLabel.gameObject.SetActive(true);
				return;
			}
		}

		_pressureValue.text = formattedPressure;
		_pressureUnitLabel.gameObject.SetActive(false);
	}

	private void ConfigureExpandedReadout(
		LayoutElement stackLe,
		LayoutElement valLe,
		VerticalLayoutGroup wellGroup,
		bool isWide,
		bool isTall
	) {
		stackLe.ignoreLayout = true;
		_readoutStack.SetParent(_arcDialHost.transform, worldPositionStays: false);
		_readoutStack.anchorMin = new Vector2(0.5f, 0.5f);
		_readoutStack.anchorMax = new Vector2(0.5f, 0.5f);
		_readoutStack.pivot = new Vector2(0.5f, 0.5f);
		_pressureUnitLabel.gameObject.SetActive(true);
		_temperatureValue.transform.SetAsLastSibling();

		_pressureValue.fontSizeMax = isTall ? 58f : 52f;
		valLe.preferredHeight = isTall ? 60f : 54f;
		valLe.minHeight = isTall ? 60f : 54f;
		wellGroup.spacing = isWide ? 4f : 6f;
		wellGroup.padding = isWide ? new RectOffset(16, 16, 10, 10) : new RectOffset(20, 20, 14, 14);
		wellGroup.childForceExpandHeight = false;
	}

	private void ConfigureCompactReadout(LayoutElement stackLe, LayoutElement valLe, VerticalLayoutGroup wellGroup) {
		stackLe.ignoreLayout = false;
		_pressureUnitLabel.gameObject.SetActive(false);
		_readoutStack.SetParent(_well.transform, worldPositionStays: false);
		_readoutStack.SetSiblingIndex(2);
		stackLe.preferredHeight = 46f;

		_pressureValue.fontSizeMax = 42f;
		valLe.preferredHeight = 46f;
		valLe.minHeight = 46f;
		wellGroup.spacing = 6f;
		wellGroup.padding = new RectOffset(16, 16, 10, 10);
		wellGroup.childForceExpandHeight = false;
	}

	private static TextMeshProUGUI CreateStateLabel(Transform parent) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, string.Empty, 14f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.Center;
		label.characterSpacing = 1.5f;
		label.enableWordWrapping = false;
		label.enableAutoSizing = true;
		label.fontSizeMin = 10f;
		label.fontSizeMax = 14f;
		label.raycastTarget = false;
		UiPrimitives.SetFixedHeight(label.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);
		return label;
	}

	private static (GameObject Host, RectTransform Rect, ScreenArcGauge Arc) CreateArcDial(Transform parent) {
		GameObject host = UiPrimitives.CreateChild(
			parent, "ArcDialHost", typeof(RectTransform), typeof(ScreenArcGauge), typeof(LayoutElement));
		RectTransform rect = host.GetComponent<RectTransform>();
		ScreenArcGauge arc = host.GetComponent<ScreenArcGauge>();
		arc.raycastTarget = false;
		LayoutElement arcLe = host.GetComponent<LayoutElement>();
		arcLe.flexibleWidth = 1f;
		arcLe.flexibleHeight = 1f;
		arcLe.minHeight = 140f;
		host.SetActive(false);
		return (host, rect, arc);
	}

	private static (RectTransform Stack, TextMeshProUGUI Value, TextMeshProUGUI Unit) CreateReadoutStack(Transform parent) {
		GameObject stackGo = UiPrimitives.CreateChild(
			parent, "ReadoutStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		RectTransform stack = stackGo.GetComponent<RectTransform>();
		UiPrimitives.ConfigureVerticalLayout(
			stackGo.GetComponent<VerticalLayoutGroup>(), spacing: 0f, expandHeight: false, alignment: TextAnchor.MiddleCenter);
		LayoutElement stackLe = stackGo.GetComponent<LayoutElement>();
		stackLe.flexibleWidth = 1f;
		stackLe.preferredHeight = 46f;

		TextMeshProUGUI value = UiPrimitives.CreateLabel(stack, "0.0 kPa", 42f, ScreenTheme.TextPrimary, FontStyles.Bold);
		value.alignment = TextAlignmentOptions.Center;
		value.enableWordWrapping = false;
		value.enableAutoSizing = true;
		value.fontSizeMin = 22f;
		value.fontSizeMax = 42f;
		value.raycastTarget = false;
		LayoutElement valLe = value.gameObject.AddComponent<LayoutElement>();
		valLe.flexibleWidth = 1f;
		valLe.preferredHeight = 46f;

		TextMeshProUGUI unit = UiPrimitives.CreateLabel(stack, "kPa", 16f, ScreenTheme.TextMuted, FontStyles.Bold);
		unit.alignment = TextAlignmentOptions.Center;
		unit.characterSpacing = 1f;
		unit.enableWordWrapping = false;
		unit.raycastTarget = false;
		UiPrimitives.SetFixedHeight(unit.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);
		unit.gameObject.SetActive(false);

		return (stack, value, unit);
	}

	private static TextMeshProUGUI CreateTemperatureLabel(Transform parent) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, "-", 18f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.Center;
		label.enableWordWrapping = false;
		label.raycastTarget = false;
		UiPrimitives.SetFixedHeight(label.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 1f);
		label.gameObject.SetActive(false);
		return label;
	}
}

/// <summary>
/// Layout, action-button, crew-preset, and cycle-command helpers for <see cref="AirlockBoardAdapterBase"/>.
/// </summary>
internal static class AirlockBoardLayoutHelper {
	/// <summary>Creates the two-column container used on wide (2x1) consoles.</summary>
	public static (GameObject WideBody, GameObject ActionsCol) CreateWideContainers(RectTransform content) {
		GameObject wideBody = ScreenLayoutBuilder.CreateWideRow(content, "AirlockWideBody");
		GameObject actionsCol = ScreenLayoutBuilder.CreateFlexColumn(
			wideBody.transform, "AirlockWideActions", flexibleWidth: 0.88f, spacing: 10f);
		return (wideBody, actionsCol);
	}

	/// <summary>Reparents and sizes the airlock panel elements for square, tall, or wide consoles.</summary>
	public static void ApplyLayout(
		RectTransform contentRoot,
		GameObject wideBody,
		GameObject wideActionsCol,
		AirlockPressurePanel pressurePanel,
		AirlockHazardBanner hazardBanner,
		Button cycleButton,
		Button overrideButton,
		ScreenAspectLayout layout
	) {
		if (layout == ScreenAspectLayout.Wide) {
			ScreenLayoutBuilder.ReparentInOrder(wideBody.transform, 0, pressurePanel.WellTransform, wideActionsCol.transform);
			ScreenLayoutBuilder.ReparentInOrder(wideActionsCol.transform, 0, hazardBanner.Transform, cycleButton.transform, overrideButton.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(pressurePanel.WellLayout, flexibleWidth: 1.32f, flexibleHeight: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(cycleButton.GetComponent<LayoutElement>(), flexibleWidth: 1f, flexibleHeight: 1f);
			UiPrimitives.SetFixedHeight(overrideButton.GetComponent<LayoutElement>(), 86f, flexibleWidth: 1f);
			return;
		}

		ScreenLayoutBuilder.ReparentInOrder(
			contentRoot, 1, pressurePanel.WellTransform, hazardBanner.Transform, cycleButton.transform, overrideButton.transform);
		if (layout == ScreenAspectLayout.Tall) {
			ScreenLayoutBuilder.SetFlexibleLayout(pressurePanel.WellLayout, flexibleWidth: 1f, flexibleHeight: 1f);
			UiPrimitives.SetFixedHeight(cycleButton.GetComponent<LayoutElement>(), 164f, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(overrideButton.GetComponent<LayoutElement>(), 76f, flexibleWidth: 1f);
		} else {
			UiPrimitives.SetFixedHeight(pressurePanel.WellLayout, 118f, flexibleWidth: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(cycleButton.GetComponent<LayoutElement>(), flexibleWidth: 1f, flexibleHeight: 1f);
			UiPrimitives.SetFixedHeight(overrideButton.GetComponent<LayoutElement>(), 58f, flexibleWidth: 1f);
		}
	}

	/// <summary>Updates cycle and emergency override action pads and returns whether override visibility changed.</summary>
	public static bool UpdateActionButtons(
		Button cycleButton,
		Button overrideButton,
		ScreenAspectLayout layout,
		string title,
		ScreenVariant variant,
		bool interactable,
		bool isTransit
	) {
		bool showOverride = isTransit && DiegeticsConfig.IsSafeAirlockCancelEnabled;
		bool overrideChanged = overrideButton.gameObject.activeSelf != showOverride;
		cycleButton.interactable = interactable;
		ScreenButtonBuilder.SetActionPadState(cycleButton, variant, title);
		overrideButton.gameObject.SetActive(showOverride);
		overrideButton.interactable = showOverride;

		if (layout == ScreenAspectLayout.Tall) {
			UiPrimitives.SetFixedHeight(cycleButton.GetComponent<LayoutElement>(), showOverride ? 77f : 164f, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(overrideButton.GetComponent<LayoutElement>(), 77f, flexibleWidth: 1f);
		}
		return overrideChanged;
	}

	/// <summary>Forces an immediate layout rebuild on <paramref name="contentRoot"/>.</summary>
	public static void ForceRebuildLayout(RectTransform contentRoot) =>
		LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);

	/// <summary>Updates the crew alert preset button in the config screen.</summary>
	public static void RefreshPresetButton(Button presetButton, AirlockControlBase board, AirlockControlBase effective) {
		AirlockCrewPreset preset = AirlockCrewPresets.Get(effective.ReferenceId);
		ScreenButtonBuilder.SetLabel(presetButton, "Alerts: " + ControlBoardFormatting.FormatCrewPresetName(preset));
		ScreenButtonBuilder.SetVariant(presetButton, preset == AirlockCrewPreset.Off ? ScreenVariant.Neutral : ScreenVariant.Light);
		presetButton.interactable = board.MasterMotherboard == null;
	}

	/// <summary>Advances the airlock crew preset if the board is not enslaved.</summary>
	public static bool TryCyclePreset(AirlockControlBase board) {
		if (board == null || board.MasterMotherboard != null) {
			return false;
		}
		AirlockCrewPresets.CycleNext(board);
		return true;
	}

	/// <summary>Sends a safe cancel or standard cycle command depending on transit state and config.</summary>
	public static void ExecuteCycleAction(AirlockControlBase board, bool isTransit) {
		if (isTransit && DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			AirlockControlPatches.SendSafeCancel(board);
		} else {
			board.ButtonCycleAirlock();
		}
	}

	/// <summary>Sends an emergency override command to the airlock board.</summary>
	public static void ExecuteEmergencyOverride(AirlockControlBase board) =>
		AirlockControlPatches.SendEmergencyOverride(board);
}
