// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Atmospheric telemetry severity band used for restrained colour accents on control boards.
/// </summary>
public enum AtmosSeverity {
	Nominal,
	Caution,
	Critical
}

/// <summary>
/// Optional crew physiology preset for simple chamber air-safety alerts on Airlock Control boards.
/// </summary>
public enum AirlockCrewPreset : byte {
	Off = 0,
	Human = 1,
	Zillian = 2,
	Droid = 3
}

/// <summary>
/// Pure C# formatting, parsing, and threshold classification helpers for
/// control circuitboards (Solar, Air Control, and Airlock displays).
/// </summary>
internal static class ControlBoardFormatting {
	/// <summary>Standard Stationeers one-atmosphere pressure in kPa.</summary>
	public const double OneAtmosphereKpa = 101.325;

	/// <summary>Stationeers Armstrong limit in kPa (low critical threshold).</summary>
	public const double ArmstrongLimitKpa = 6.25;

	/// <summary>Stationeers minimum breathable oxygen partial pressure in kPa.</summary>
	public const double MinimumOxygenKpa = 16.0;

	/// <summary>Maximum editable target pressure in kPa for Advanced Airlock Control.</summary>
	public const int MaxAirlockTargetKpa = 50000;

	/// <summary>
	/// Formats electrical generation in watts using clean human-scaled metric prefixes
	/// (<c>W</c>, <c>kW</c>, <c>MW</c>).
	/// </summary>
	public static string FormatPowerWatts(float watts) => Stationeers.ModKit.UnitFormatting.FormatPowerWatts(watts);

	/// <summary>
	/// Formats a pressure reading in kilopascals with adaptive decimal precision.
	/// </summary>
	public static string FormatPressureKpa(double kPa) => Stationeers.ModKit.UnitFormatting.FormatPressureKpa(kPa);

	/// <summary>
	/// Formats a Kelvin temperature into Celsius, or <c>"-"</c> when vacuum/invalid.
	/// </summary>
	public static string FormatCelsiusFromKelvin(double kelvin) => Stationeers.ModKit.UnitFormatting.FormatCelsiusFromKelvin(kelvin);

	/// <summary>
	/// Parses a user-entered kPa target pressure string into a clamped integer value (<c>0..50000</c>).
	/// </summary>
	public static bool TryParseTargetPressureKpa(string input, out int clampedKpa) {
		clampedKpa = 0;
		if (string.IsNullOrWhiteSpace(input)) {
			return false;
		}
		string trimmed = input.Trim();
		if (trimmed.EndsWith("kpa", StringComparison.OrdinalIgnoreCase)) {
			trimmed = trimmed.Substring(0, trimmed.Length - 3).Trim();
		}
		if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
			|| double.IsNaN(parsed)
			|| double.IsInfinity(parsed)) {
			return false;
		}
		double clamped = Math.Max(0.0, Math.Min(MaxAirlockTargetKpa, parsed));
		clampedKpa = (int)Math.Round(clamped);
		return true;
	}

	/// <summary>
	/// Classifies room pressure on an Air Control board using vanilla Stationeers thresholds.
	/// </summary>
	public static AtmosSeverity ClassifyAirControlPressure(
		double kPa,
		out string label,
		double armstrongLimitKpa = ArmstrongLimitKpa,
		double oneAtmosphereKpa = OneAtmosphereKpa
	) {
		if (double.IsNaN(kPa) || kPa < armstrongLimitKpa) {
			label = "VACUUM";
			return AtmosSeverity.Critical;
		}
		if (kPa < oneAtmosphereKpa * 0.9) {
			label = "LOW";
			return AtmosSeverity.Caution;
		}
		if (kPa < oneAtmosphereKpa * 1.1) {
			label = "NOMINAL";
			return AtmosSeverity.Nominal;
		}
		if (kPa < oneAtmosphereKpa * 2.0) {
			label = "HIGH";
			return AtmosSeverity.Caution;
		}
		label = "OVERPRESSURE";
		return AtmosSeverity.Critical;
	}

	/// <summary>
	/// Classifies oxygen partial pressure on an Air Control board using vanilla thresholds.
	/// </summary>
	public static AtmosSeverity ClassifyOxygenPartialPressure(
		double o2Kpa,
		double minOxygenKpa = MinimumOxygenKpa
	) {
		if (double.IsNaN(o2Kpa) || o2Kpa < minOxygenKpa) {
			return AtmosSeverity.Critical;
		}
		if (o2Kpa < minOxygenKpa + 5.0) {
			return AtmosSeverity.Caution;
		}
		return AtmosSeverity.Nominal;
	}

	/// <summary>
	/// Classifies chamber pressure on an Airlock Control board using vanilla thresholds.
	/// </summary>
	public static AtmosSeverity ClassifyAirlockPressure(
		double kPa,
		double armstrongLimitKpa = ArmstrongLimitKpa,
		double oneAtmosphereKpa = OneAtmosphereKpa
	) {
		if (double.IsNaN(kPa) || kPa < armstrongLimitKpa) {
			return AtmosSeverity.Critical;
		}
		if (kPa < oneAtmosphereKpa * 0.9) {
			return AtmosSeverity.Caution;
		}
		return AtmosSeverity.Nominal;
	}

	/// <summary>Returns the short UI label for an <see cref="AirlockCrewPreset"/>.</summary>
	public static string FormatCrewPresetName(AirlockCrewPreset preset) => preset switch {
		AirlockCrewPreset.Human => "Human",
		AirlockCrewPreset.Zillian => "Zillian",
		AirlockCrewPreset.Droid => "Droid",
		_ => "Off"
	};

	/// <summary>
	/// Evaluates simple species-aware chamber air hazards when the airlock is open or cycling to
	/// the Interior habitat side (or actively ignited). Returns <c>null</c> when nominal or disabled.
	/// </summary>
	public static string EvaluateAirlockHazard(
		AirlockCrewPreset preset,
		bool checkBreathability,
		bool ignited,
		double pressureKpa,
		double tempKelvin,
		double oxygenRatio,
		double volatilesRatio,
		double carbonDioxideRatio,
		double toxicOtherRatio,
		double acidRatio
	) {
		if (preset == AirlockCrewPreset.Off) {
			return null;
		}
		if (ignited) {
			return "IGNITION";
		}
		if (!checkBreathability) {
			return null;
		}

		bool hasGas = pressureKpa >= 5.0;
		return preset switch {
			AirlockCrewPreset.Human => EvaluateHumanHazard(hasGas, pressureKpa, tempKelvin, oxygenRatio, volatilesRatio, carbonDioxideRatio, toxicOtherRatio, acidRatio),
			AirlockCrewPreset.Zillian => EvaluateZillianHazard(hasGas, pressureKpa, tempKelvin, oxygenRatio, volatilesRatio, toxicOtherRatio, acidRatio),
			AirlockCrewPreset.Droid => EvaluateDroidHazard(hasGas, tempKelvin, acidRatio),
			_ => null
		};
	}

	private static string EvaluateHumanHazard(
		bool hasGas,
		double pressureKpa,
		double tempKelvin,
		double oxygenRatio,
		double volatilesRatio,
		double carbonDioxideRatio,
		double toxicOtherRatio,
		double acidRatio
	) {
		if (hasGas && IsToxicForHuman(volatilesRatio, carbonDioxideRatio, toxicOtherRatio, acidRatio)) {
			return "TOXIC AIR";
		}
		if (pressureKpa * oxygenRatio < MinimumOxygenKpa) {
			return "LOW OXYGEN";
		}
		if (hasGas && (tempKelvin < 273.15 || tempKelvin > 323.15)) {
			return "EXTREME TEMP";
		}
		return null;
	}

	private static bool IsToxicForHuman(
		double volatilesRatio,
		double carbonDioxideRatio,
		double toxicOtherRatio,
		double acidRatio
	) => toxicOtherRatio >= 0.01
		|| volatilesRatio >= 0.01
		|| acidRatio >= 0.005
		|| carbonDioxideRatio >= 0.10;

	private static string EvaluateZillianHazard(
		bool hasGas,
		double pressureKpa,
		double tempKelvin,
		double oxygenRatio,
		double volatilesRatio,
		double toxicOtherRatio,
		double acidRatio
	) {
		// Zillians breathe Volatiles (H2/CH4); Oxygen and Pollutants are toxic to them.
		if (hasGas && (oxygenRatio >= 0.01 || toxicOtherRatio >= 0.01 || acidRatio >= 0.005)) {
			return "TOXIC AIR";
		}
		if (pressureKpa * volatilesRatio < MinimumOxygenKpa) {
			return "LOW VOLATILES";
		}
		if (hasGas && (tempKelvin < 253.15 || tempKelvin > 323.15)) {
			return "EXTREME TEMP";
		}
		return null;
	}

	private static string EvaluateDroidHazard(bool hasGas, double tempKelvin, double acidRatio) {
		if (!hasGas) {
			return null;
		}
		if (acidRatio >= 0.005) {
			return "CORROSIVE GAS";
		}
		if (tempKelvin > 423.15) {
			return "EXTREME TEMP";
		}
		return null;
	}
}
