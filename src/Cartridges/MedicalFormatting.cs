// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Severity band for medical vitals and injury channels.
/// </summary>
public enum MedicalSeverity : byte {
	/// <summary>Healthy or uninjured baseline.</summary>
	Nominal,
	/// <summary>Mildly degraded vital or minor injury.</summary>
	Minor,
	/// <summary>Moderately degraded vital or notable injury.</summary>
	Moderate,
	/// <summary>Severely degraded vital or serious injury.</summary>
	Severe,
	/// <summary>Critically depleted vital, lethal injury, or flatline.</summary>
	Critical
}

/// <summary>
/// Display snapshot for a single injury channel on the Medical Cartridge Injuries tab.
/// </summary>
public readonly struct MedicalInjuryEntry {
	/// <summary>Human-readable injury channel name (e.g. <c>Brute</c>, <c>Burn</c>).</summary>
	public readonly string Label;

	/// <summary>Clamped 0..1 injury ratio.</summary>
	public readonly float Ratio;

	/// <summary>Formatted percentage string for display.</summary>
	public readonly string PercentText;

	/// <summary>Classified severity band for this injury channel.</summary>
	public readonly MedicalSeverity Severity;

	/// <summary>Creates a medical injury display entry.</summary>
	public MedicalInjuryEntry(string label, float ratio, string percentText, MedicalSeverity severity) {
		Label = label;
		Ratio = ratio;
		PercentText = percentText;
		Severity = severity;
	}
}

/// <summary>
/// Pure C# formatting and severity-classification helpers for
/// <see cref="MedicalCartridgeAdapter"/> (zero legacy organ mechanics).
/// </summary>
internal static class MedicalFormatting {
	/// <summary>Minimum injury ratio considered non-zero for display.</summary>
	public const float InjuryDisplayThreshold = 0.005f;

	/// <summary>Formats a 0..1 ratio as a clamped whole percentage string (e.g. <c>84%</c>).</summary>
	public static string FormatPercent(float ratio) {
		if (float.IsNaN(ratio) || float.IsInfinity(ratio)) {
			return "-";
		}
		int pct = (int)Math.Round(Clamp01(ratio) * 100f);
		return $"{pct.ToString(CultureInfo.InvariantCulture)}%";
	}

	/// <summary>
	/// Formats a non-negative ratio as a whole percentage string without clamping at 100%
	/// (e.g. Hygiene reaching <c>150%</c> after showering).
	/// </summary>
	public static string FormatPercentUnclamped(float ratio, float maxRatio = 2f) {
		if (float.IsNaN(ratio) || float.IsInfinity(ratio)) {
			return "-";
		}
		float clamped = Math.Max(0f, Math.Min(maxRatio, ratio));
		int pct = (int)Math.Round(clamped * 100f);
		return $"{pct.ToString(CultureInfo.InvariantCulture)}%";
	}

	/// <summary>Formats an organic cardiac rate in BPM, or <c>0 BPM</c> when flatlined.</summary>
	public static string FormatHeartRateBpm(float bpm) {
		if (float.IsNaN(bpm) || float.IsInfinity(bpm) || bpm <= 0.5f) {
			return "0 BPM";
		}
		int rounded = (int)Math.Round(bpm);
		return $"{rounded.ToString(CultureInfo.InvariantCulture)} BPM";
	}

	/// <summary>Formats a Droid bus frequency in Hz based on battery/health state.</summary>
	public static string FormatDroidBusHz(float batteryRatio, bool isDead) {
		if (isDead || float.IsNaN(batteryRatio) || batteryRatio <= 0.001f) {
			return "0 Hz";
		}
		float hz = 50f + Clamp01(batteryRatio) * 10f;
		return $"{hz.ToString("0.0", CultureInfo.InvariantCulture)} Hz";
	}

	/// <summary>Classifies an injury ratio (0 = uninjured, 1 = lethal) into a severity band.</summary>
	public static MedicalSeverity ClassifyInjuryRatio(float ratio) {
		if (float.IsNaN(ratio) || ratio < InjuryDisplayThreshold) return MedicalSeverity.Nominal;
		if (ratio < 0.20f) return MedicalSeverity.Minor;
		if (ratio < 0.45f) return MedicalSeverity.Moderate;
		if (ratio < 0.75f) return MedicalSeverity.Severe;
		return MedicalSeverity.Critical;
	}

	/// <summary>Classifies a vital ratio (1 = full, 0 = depleted) into a severity band.</summary>
	public static MedicalSeverity ClassifyVitalRatio(float ratio) {
		if (float.IsNaN(ratio)) return MedicalSeverity.Critical;
		float clamped = Clamp01(ratio);
		if (clamped >= 0.70f) return MedicalSeverity.Nominal;
		if (clamped >= 0.45f) return MedicalSeverity.Minor;
		if (clamped >= 0.25f) return MedicalSeverity.Moderate;
		if (clamped >= 0.10f) return MedicalSeverity.Severe;
		return MedicalSeverity.Critical;
	}

	/// <summary>
	/// Builds the ordered six-channel injury list from raw 0..100 <c>EntityDamageState</c> values
	/// and returns <c>true</c> if any channel exceeds <see cref="InjuryDisplayThreshold"/>.
	/// </summary>
	public static bool PopulateInjuryEntries(
		float brute,
		float burn,
		float oxygen,
		float toxic,
		float radiation,
		float stun,
		List<MedicalInjuryEntry> destination,
		float organDamage = 0f,
		string organLabel = null
	) {
		destination.Clear();
		bool anyInjury = false;

		anyInjury |= AddChannel("Brute", brute, destination);
		anyInjury |= AddChannel("Burn", burn, destination);
		anyInjury |= AddChannel("Oxygen", oxygen, destination);
		anyInjury |= AddChannel("Toxic", toxic, destination);
		anyInjury |= AddChannel("Radiation", radiation, destination);
		anyInjury |= AddChannel("Stun", stun, destination);
		if (!string.IsNullOrEmpty(organLabel)) {
			anyInjury |= AddChannel(organLabel, organDamage, destination);
		}

		return anyInjury;
	}

	/// <summary>
	/// Appends a single injury channel from a raw 0..100 damage value to <paramref name="destination"/>
	/// and returns <c>true</c> if it exceeds <see cref="InjuryDisplayThreshold"/>.
	/// </summary>
	public static bool AppendInjuryChannel(string label, float rawDamage, List<MedicalInjuryEntry> destination) =>
		AddChannel(label, rawDamage, destination);

	/// <summary>Appends a non-zero injury channel to <paramref name="destination"/> and returns <c>true</c> if active.</summary>
	private static bool AddChannel(string label, float rawDamage, List<MedicalInjuryEntry> destination) {
		float ratio = float.IsNaN(rawDamage) || float.IsInfinity(rawDamage)
			? 0f
			: Clamp01(rawDamage / 100f);
		MedicalSeverity sev = ClassifyInjuryRatio(ratio);
		destination.Add(new MedicalInjuryEntry(label, ratio, FormatPercent(ratio), sev));
		return ratio >= InjuryDisplayThreshold;
	}

	/// <summary>Clamps <paramref name="v"/> to the unit interval [0, 1].</summary>
	private static float Clamp01(float v) => Math.Max(0f, Math.Min(1f, v));
}
