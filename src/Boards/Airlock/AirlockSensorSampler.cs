// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using DelightfulDiegetics.Airlocks;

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
