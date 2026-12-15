// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Pure formatting, clamping, and coordinate projection helpers for <c>CommsMotherboard</c>,
/// <c>MapMotherboard</c>, and <c>RocketMotherboard</c> WorldSpace adapters.
/// </summary>
internal static class HeavyMotherboardFormatting {
	/// <summary>Formats a power reading in watts using human-scaled W / kW / MW units.</summary>
	public static string FormatWatts(double watts) {
		if (double.IsNaN(watts) || double.IsInfinity(watts) || watts < 0.0) {
			watts = 0.0;
		}
		return UnitFormatting.FormatPowerWatts((float)watts);
	}

	/// <summary>Formats a remaining duration in seconds as <c>mm:ss</c>, or <c>--:--</c> for NaN/Infinity.</summary>
	public static string FormatDuration(double seconds) {
		if (double.IsNaN(seconds) || double.IsInfinity(seconds)) {
			return "--:--";
		}
		if (seconds <= 0.0) {
			return "0:00";
		}
		int total = (int)Math.Ceiling(seconds);
		int mins = total / 60;
		int secs = total % 60;
		return mins.ToString(CultureInfo.InvariantCulture) + ":" + secs.ToString("00", CultureInfo.InvariantCulture);
	}

	/// <summary>Formats compact landing pad requirements for a trader contact row.</summary>
	public static string FormatTraderRequirements(string padSize, int runwayLength, bool requiresRunway, bool requiresO2) {
		string size = string.IsNullOrWhiteSpace(padSize) ? string.Empty : padSize.Trim().ToUpperInvariant();
		string runway = requiresRunway && runwayLength > 0 ? $"RWY {runwayLength}m" : string.Empty;
		string o2 = requiresO2 ? "O2" : string.Empty;

		string result = size;
		if (runway.Length > 0) {
			result = result.Length > 0 ? result + "  " + runway : runway;
		}
		if (o2.Length > 0) {
			result = result.Length > 0 ? result + "  " + o2 : o2;
		}
		return result;
	}

	/// <summary>Clamps map zoom scale to the supported range and formats it as a percentage label.</summary>
	public static float ClampMapZoom(float zoom, float minZoom = 0.9f, float maxZoom = 3.0f) {
		if (float.IsNaN(zoom) || float.IsInfinity(zoom)) return 1f;
		if (zoom < minZoom) return minZoom;
		if (zoom > maxZoom) return maxZoom;
		return zoom;
	}

	/// <summary>Formats a zoom multiplier as an integer percentage (e.g. <c>150%</c>).</summary>
	public static string FormatZoomPercent(float zoom) {
		int pct = (int)Math.Round(ClampMapZoom(zoom) * 100f);
		return pct.ToString(CultureInfo.InvariantCulture) + "%";
	}

	/// <summary>Clamps map pan offset so the map never scrolls completely out of the viewport.</summary>
	public static (float x, float y) ClampMapPan(float x, float y, float maxOffset) {
		float limit = Math.Max(0f, maxOffset);
		float cx = Math.Max(-limit, Math.Min(limit, x));
		float cy = Math.Max(-limit, Math.Min(limit, y));
		return (cx, cy);
	}

	/// <summary>Formats rocket fuel or delta-V values in metres per second or moles cleanly.</summary>
	public static string FormatMetricValue(double value, string unit, int decimals = 1) {
		if (double.IsNaN(value) || double.IsInfinity(value)) {
			value = 0.0;
		}
		string fmt = decimals <= 0 ? "0" : "0." + new string('0', Math.Min(3, decimals));
		string num = value.ToString(fmt, CultureInfo.InvariantCulture);
		return string.IsNullOrEmpty(unit) ? num : num + " " + unit;
	}

	/// <summary>Formats an altitude in metres or kilometres.</summary>
	public static string FormatAltitude(double metres) {
		if (double.IsNaN(metres) || double.IsInfinity(metres)) {
			return "0 m";
		}
		if (Math.Abs(metres) >= 1000.0) {
			return (metres / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km";
		}
		return Math.Round(metres).ToString("0", CultureInfo.InvariantCulture) + " m";
	}

	/// <summary>Formats a 0..1 ratio as an integer percentage string.</summary>
	public static string FormatPercent(double ratio01) {
		if (double.IsNaN(ratio01) || double.IsInfinity(ratio01)) {
			ratio01 = 0.0;
		}
		double clamped = Math.Max(0.0, Math.Min(1.0, ratio01));
		return Math.Round(clamped * 100.0).ToString("0", CultureInfo.InvariantCulture) + "%";
	}

	/// <summary>
	/// Projects a 2D orbital map coordinate into a padded viewport rectangle given the graph bounds.
	/// </summary>
	public static (float px, float py) ProjectSpaceNode(
		float nodeX,
		float nodeY,
		float minX,
		float maxX,
		float minY,
		float maxY,
		float viewportWidth,
		float viewportHeight,
		float padding
	) {
		float spanX = Math.Max(1f, maxX - minX);
		float spanY = Math.Max(1f, maxY - minY);
		float usableW = Math.Max(10f, viewportWidth - padding * 2f);
		float usableH = Math.Max(10f, viewportHeight - padding * 2f);
		float scale = Math.Min(usableW / spanX, usableH / spanY);

		float cx = (minX + maxX) * 0.5f;
		float cy = (minY + maxY) * 0.5f;
		return ((nodeX - cx) * scale, (nodeY - cy) * scale);
	}

	/// <summary>Formats a rocket state and optional mode into readable English, omitting <c>None</c> and <c>Invalid</c>.</summary>
	public static string FormatRocketState(string stateName, string modeName) {
		string state = HumaniseEnumName(stateName);
		if (string.IsNullOrEmpty(state) || string.Equals(state, "None", StringComparison.OrdinalIgnoreCase)) {
			state = "Idle";
		}
		if (string.IsNullOrWhiteSpace(modeName)
			|| string.Equals(modeName, "None", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(modeName, "Invalid", StringComparison.OrdinalIgnoreCase)) {
			return state;
		}
		return state + " / " + HumaniseEnumName(modeName);
	}

	/// <summary>Formats a space map <c>NodeType</c> enum name into spaced readable English.</summary>
	public static string FormatNodeType(string nodeTypeName) {
		string formatted = HumaniseEnumName(nodeTypeName);
		return string.IsNullOrEmpty(formatted) ? "Unknown" : formatted;
	}

	/// <summary>Formats a space map node display name, spacing unspaced PascalCase keys such as <c>LowOrbitHub</c>.</summary>
	public static string FormatNodeName(string rawName) {
		if (string.IsNullOrWhiteSpace(rawName)) return "Site";
		string trimmed = rawName.Trim();
		return trimmed.IndexOf(' ') >= 0 ? trimmed : HumaniseEnumName(trimmed);
	}

	/// <summary>
	/// Formats large read-only logic values using compact k / M / G suffixes to avoid raw digit walls,
	/// while keeping small values exact to 2 decimal places.
	/// </summary>
	public static string FormatCompactLogicValue(double value) {
		if (double.IsNaN(value) || double.IsInfinity(value)) {
			return "0";
		}
		double abs = Math.Abs(value);
		if (abs >= 1_000_000_000.0) {
			return (value / 1_000_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + " G";
		}
		if (abs >= 1_000_000.0) {
			return (value / 1_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + " M";
		}
		if (abs >= 10_000.0) {
			return (value / 1_000.0).ToString("0.##", CultureInfo.InvariantCulture) + " k";
		}
		return UnitFormatting.FormatLogicValue(value);
	}

	/// <summary>Formats volatiles and oxidiser mole totals with compact <c>k</c> scaling so they never truncate.</summary>
	public static string FormatFuelMoles(double volatiles, double oxidiser) {
		string v = FormatCompactMoles(volatiles);
		string o = FormatCompactMoles(oxidiser);
		return $"{v} / {o}";
	}

	private static string FormatCompactMoles(double moles) {
		if (double.IsNaN(moles) || double.IsInfinity(moles) || moles <= 0.0) return "0";
		if (moles >= 1000.0) return (moles / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k";
		return Math.Round(moles).ToString("0", CultureInfo.InvariantCulture);
	}

	/// <summary>Formats horizontal distance and 8-point compass bearing from (<c>0,0</c>) to (<paramref name="dx"/>, <paramref name="dz"/>).</summary>
	public static string FormatDistanceAndBearing(float dx, float dz) {
		double dist = Math.Sqrt(dx * (double)dx + dz * (double)dz);
		string distStr = dist >= 1000.0
			? (dist / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km"
			: Math.Round(dist).ToString("0", CultureInfo.InvariantCulture) + " m";
		if (dist < 1.0) {
			return "0 m";
		}
		// Bearing clockwise from +Z (North), +X (East).
		double deg = Math.Atan2(dx, dz) * (180.0 / Math.PI);
		if (deg < 0.0) deg += 360.0;
		string[] dirs = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
		int idx = (int)Math.Round(deg / 45.0) % 8;
		return $"{distStr} {dirs[idx]}";
	}

	/// <summary>Inserts spaces into PascalCase enum identifiers (e.g. <c>OnLaunchMount</c> -> <c>On Launch Mount</c>).</summary>
	public static string HumaniseEnumName(string name) {
		if (string.IsNullOrWhiteSpace(name)) return string.Empty;
		System.Text.StringBuilder sb = new(name.Length + 6);
		for (int i = 0; i < name.Length; i++) {
			char c = name[i];
			if (i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1]) && name[i - 1] != ' ') {
				sb.Append(' ');
			}
			sb.Append(c);
		}
		return sb.ToString();
	}
}
