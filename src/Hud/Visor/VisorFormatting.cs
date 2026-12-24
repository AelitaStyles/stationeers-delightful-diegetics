// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts;
using Assets.Scripts.UI;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Shared formatting, threshold colour mapping, and alert-label helpers for the 3D Helmet Visor HUD.
/// </summary>
internal static class VisorFormatting {
	private static readonly string AmberPrimaryUnitHex = ToUnitHex(VisorHudBuilder.AmberPrimary);
	private static readonly string AmberSecondaryUnitHex = ToUnitHex(VisorHudBuilder.AmberSecondary);
	private static readonly string WarningOrangeUnitHex = ToUnitHex(VisorHudBuilder.WarningOrange);
	private static readonly string CriticalRedUnitHex = ToUnitHex(VisorHudBuilder.CriticalRed);
	private static readonly string P1GreenPrimaryUnitHex = ToUnitHex(VisorHudBuilder.P1GreenPrimary);

	/// <summary>
	/// Maps a suit-envelope severity (0 = within spec, 1 = approaching limit, 2 = exceeding limit)
	/// to its visor readout text colour.
	/// </summary>
	public static Color SeverityToTextColor(int severity) {
		if (severity >= 2) return VisorHudBuilder.CriticalRed;
		if (severity == 1) return VisorHudBuilder.WarningOrange;
		return VisorHudBuilder.AmberPrimary;
	}

	/// <summary>
	/// Returns CriticalRed, WarningOrange, or <paramref name="nominal"/> based on low-threshold bounds.
	/// </summary>
	public static Color LowThresholdColor(float value, float critBelow, float warnBelow, Color nominal) {
		if (value < critBelow) return VisorHudBuilder.CriticalRed;
		if (value < warnBelow) return VisorHudBuilder.WarningOrange;
		return nominal;
	}

	/// <summary>
	/// Returns CriticalRed, WarningOrange, or <paramref name="nominal"/> based on high-threshold bounds.
	/// </summary>
	public static Color HighThresholdColor(float value, float critAbove, float warnAbove, Color nominal) {
		if (value > critAbove) return VisorHudBuilder.CriticalRed;
		if (value > warnAbove) return VisorHudBuilder.WarningOrange;
		return nominal;
	}

	/// <summary>
	/// Formats a pressure reading in kPa, switching automatically to MPa at 1000 kPa and above.
	/// </summary>
	public static string FormatPressure(float kPa, Color baseColor, int unitSizePct) =>
		kPa >= 1000f
			? FormatValueWithUnit($"{kPa * 0.001f:0.0}", "MPa", baseColor, unitSizePct)
			: FormatValueWithUnit($"{kPa:0}", "kPa", baseColor, unitSizePct);

	/// <summary>
	/// Formats a primary/secondary numeric readout with a smaller, softer unit suffix so hero numerals lead visually.
	/// </summary>
	public static string FormatValueWithUnit(
		string value,
		string unit,
		Color baseColor,
		int unitSizePct = 74,
		bool spaceBeforeUnit = true
	) {
		string hex = GetUnitHex(baseColor);
		string sep = spaceBeforeUnit ? " " : string.Empty;
		return $"{value}{sep}<size={unitSizePct}%><color=#{hex}>{unit}</color></size>";
	}

	/// <summary>
	/// Maps paired Warning/Critical <see cref="StatusUpdate"/> instances to a single canonical family key
	/// so escalating or recovering alerts promote and demote in place rather than appearing twice.
	/// </summary>
	public static string GetAlertFamilyKey(StatusUpdates mgr, StatusUpdate su) {
		if (mgr == null) return su.DisplayName;

		return TryGetAtmosAlertFamily(mgr, su)
			?? TryGetHardwareAlertFamily(mgr, su)
			?? TryGetSurvivalAlertFamily(mgr, su)
			?? su.DisplayName;
	}

	/// <summary>
	/// Returns an uppercase localised alert label for <paramref name="su"/>, falling back to a
	/// humanised form of <see cref="StatusUpdate.DisplayName"/> when vanilla's localisation table
	/// lacks an entry for <see cref="StatusUpdate.StringHash"/>.
	/// </summary>
	public static string FormatAlertLabel(StatusUpdate su) {
		string raw = Localization.InterfaceExists(su.StringHash) ? su.GetDisplayName() : null;
		if (!string.IsNullOrWhiteSpace(raw) && !IsMissingLocalizationSentinel(raw)) {
			return raw.ToUpperInvariant();
		}
		return HumanizeAlertDisplayName(su.DisplayName);
	}

	/// <summary>
	/// Detects vanilla <see cref="Localization"/> missing-key sentinels such as <c>&lt;A:EN:1085340350&gt;</c>,
	/// <c>A:EN:-591804852</c>, or <c>&lt;T:EN:KeyName&gt;</c>.
	/// </summary>
	internal static bool IsMissingLocalizationSentinel(string text) {
		if (string.IsNullOrWhiteSpace(text)) return false;
		string trimmed = StripAngleBrackets(text.Trim());
		if (trimmed.Length < 5 || !IsSentinelPrefix(trimmed[0]) || trimmed[1] != ':') return false;
		int secondColon = trimmed.IndexOf(':', 2);
		return secondColon > 2 && secondColon < trimmed.Length - 1;
	}

	private static string StripAngleBrackets(string text) =>
		text.Length >= 2 && text[0] == '<' && text[text.Length - 1] == '>'
			? text.Substring(1, text.Length - 2)
			: text;

	private static bool IsSentinelPrefix(char c) =>
		c == 'A' || c == 'I' || c == 'T' || c == 'N' || c == 'M';

	/// <summary>
	/// Splits a PascalCase/camelCase <see cref="StatusUpdate.DisplayName"/> into uppercase words
	/// (e.g. <c>SanitationCritical</c> to <c>SANITATION CRITICAL</c>).
	/// </summary>
	internal static string HumanizeAlertDisplayName(string displayName) {
		if (string.IsNullOrWhiteSpace(displayName)) return string.Empty;
		StringBuilder sb = new(displayName.Length + 6);
		for (int i = 0; i < displayName.Length; i++) {
			AppendHumanizedChar(sb, displayName, i);
		}
		return sb.ToString().Trim();
	}

	private static void AppendHumanizedChar(StringBuilder sb, string source, int index) {
		char c = source[index];
		if (c == '_') {
			if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
			return;
		}
		if (NeedsWordBoundarySpace(source, index, c)) {
			sb.Append(' ');
		}
		sb.Append(char.ToUpperInvariant(c));
	}

	private static bool NeedsWordBoundarySpace(string source, int index, char current) {
		if (index <= 0 || !char.IsUpper(current)) return false;
		char prev = source[index - 1];
		return !char.IsUpper(prev) && prev != ' ' && prev != '_';
	}

	private static string TryGetAtmosAlertFamily(StatusUpdates mgr, StatusUpdate su) {
		if (MatchesPair(su, mgr.OxygenWarning, mgr.OxygenCritical)) return "OXYGEN";
		if (MatchesPair(su, mgr.PressureLowWarning, mgr.PressureLowCritical)) return "PRESSURE_LOW";
		if (MatchesPair(su, mgr.PressureHighWarning, mgr.PressureHighCritical)) return "PRESSURE_HIGH";
		if (MatchesPair(su, mgr.TemperatureLowWarning, mgr.TemperatureLowCritical)) return "TEMP_LOW";
		if (MatchesPair(su, mgr.TemperatureHighWarning, mgr.TemperatureHighCritical)) return "TEMP_HIGH";
		if (MatchesPair(su, mgr.ToxinsWarning, mgr.ToxinsCritical)) return "TOXINS";
		if (MatchesPair(su, mgr.LeakWarning, mgr.LeakCritical)) return "LEAK";
		return null;
	}

	private static string TryGetHardwareAlertFamily(StatusUpdates mgr, StatusUpdate su) {
		if (MatchesPair(su, mgr.AirTankWarning, mgr.AirTankCritical)) return "AIR_TANK";
		if (MatchesPair(su, mgr.FilterWarning, mgr.FilterCritical)) return "FILTER";
		if (MatchesPair(su, mgr.CoolantWarning, mgr.CoolantCritical)) return "COOLANT";
		if (MatchesPair(su, mgr.WasteWarning, mgr.WasteCritical)) return "WASTE";
		if (MatchesPair(su, mgr.PowerStateWarning, mgr.PowerStateCritical)) return "POWER";
		if (MatchesPair(su, mgr.AccelerationWarning, mgr.AccelerationCritical)) return "ACCEL";
		if (MatchesPair(su, mgr.JetpackWarning, mgr.JetpackCritical)) return "JETPACK";
		return null;
	}

	private static string TryGetSurvivalAlertFamily(StatusUpdates mgr, StatusUpdate su) {
		if (MatchesPair(su, mgr.NutritionWarning, mgr.NutritionCritical)) return "NUTRITION";
		if (MatchesPair(su, mgr.HydrationWarning, mgr.HydrationCritical)) return "HYDRATION";
		if (MatchesPair(su, mgr.SanitationWarning, mgr.SanitationCritical) || ReferenceEquals(su, mgr.SoiledCritical)) return "SANITATION";
		if (MatchesPair(su, mgr.HygieneWarning, mgr.HygieneCritical)) return "HYGIENE";
		if (ReferenceEquals(su, mgr.RefreshedNotice)) return "REFRESHED";
		if (MatchesPair(su, mgr.MoodWarning, mgr.MoodCritical)) return "MOOD";
		if (MatchesPair(su, mgr.HealthWarning, mgr.HealthCritical)) return "HEALTH";
		if (MatchesPair(su, mgr.StunWarning, mgr.StunCritical)) return "STUN";
		return null;
	}

	private static bool MatchesPair(StatusUpdate su, StatusUpdate warn, StatusUpdate crit) =>
		ReferenceEquals(su, warn) || ReferenceEquals(su, crit);

	private static string GetUnitHex(Color baseColor) {
		if (baseColor == VisorHudBuilder.AmberPrimary) return AmberPrimaryUnitHex;
		if (baseColor == VisorHudBuilder.AmberSecondary) return AmberSecondaryUnitHex;
		if (baseColor == VisorHudBuilder.WarningOrange) return WarningOrangeUnitHex;
		if (baseColor == VisorHudBuilder.CriticalRed) return CriticalRedUnitHex;
		if (baseColor == VisorHudBuilder.P1GreenPrimary) return P1GreenPrimaryUnitHex;
		return ToUnitHex(baseColor);
	}

	private static string ToUnitHex(Color baseColor) =>
		ColorUtility.ToHtmlStringRGBA(new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * 0.78f));
}
