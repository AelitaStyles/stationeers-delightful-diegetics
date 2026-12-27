// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using DelightfulDiegetics.Boards;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Pure C# formatting, validation, and aggregation helpers for the
/// handheld Labeller and utility Tablet Cartridges.
/// </summary>
internal static class CartridgeFormatting {
	private static readonly Regex RichTextTagRegex = new("<.*?>", RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

	/// <summary>
	/// Returns <c>true</c> if <paramref name="c"/> is an acceptable character for numeric
	/// Labeller <c>Set</c> input given the existing buffer.
	/// </summary>
	public static bool IsValidNumericChar(char c, string currentBuffer, int insertIndex) {
		if (c >= '0' && c <= '9') {
			return true;
		}
		if (c == '-') {
			return insertIndex == 0 && (string.IsNullOrEmpty(currentBuffer) || currentBuffer[0] != '-');
		}
		if (c == '.') {
			return string.IsNullOrEmpty(currentBuffer) || currentBuffer.IndexOf('.') < 0;
		}
		return false;
	}

	/// <summary>
	/// Sanitises a Labeller rename string matching vanilla rules: strips rich-text tags unless
	/// <paramref name="allowRichText"/> is set, enforces <paramref name="maxLength"/>, and falls
	/// back to <paramref name="fallbackName"/> when blank.
	/// </summary>
	public static string SanitiseLabellerName(string raw, string fallbackName, int maxLength, bool allowRichText) {
		string value = string.IsNullOrEmpty(raw) ? (fallbackName ?? string.Empty) : raw;
		if (!allowRichText && !string.IsNullOrEmpty(value)) {
			value = RichTextTagRegex.Replace(value, string.Empty);
		}
		if (maxLength > 0 && value.Length > maxLength) {
			value = value.Substring(0, maxLength);
		}
		return value;
	}

	/// <summary>
	/// Classifies liquid volume ratio inside a gas pipe using vanilla AtmosAnalyser thresholds
	/// (<c>0.6%</c> caution, <c>1.8%</c> critical; 2% = 100% pipe stress).
	/// </summary>
	public static AtmosSeverity ClassifyPipeLiquidStress(float liquidToVolumeRatio, out float stressPercent) {
		if (float.IsNaN(liquidToVolumeRatio) || float.IsInfinity(liquidToVolumeRatio) || liquidToVolumeRatio <= 0f) {
			stressPercent = 0f;
			return AtmosSeverity.Nominal;
		}
		stressPercent = Math.Min(999f, (liquidToVolumeRatio / 0.02f) * 100f);
		if (liquidToVolumeRatio > 0.018f) {
			return AtmosSeverity.Critical;
		}
		if (liquidToVolumeRatio > 0.006f) {
			return AtmosSeverity.Caution;
		}
		return AtmosSeverity.Nominal;
	}

	/// <summary>
	/// Formats a Tracker distance in metres or kilometres with clean precision.
	/// </summary>
	public static string FormatDistanceMetres(float metres) => Stationeers.ModKit.UnitFormatting.FormatDistanceMetres(metres);

	/// <summary>
	/// Formats a logic value cleanly (omitting trailing decimal zeroes for whole numbers).
	/// </summary>
	public static string FormatLogicValue(double value) => Stationeers.ModKit.UnitFormatting.FormatLogicValue(value);

	/// <summary>
	/// Aggregates distinct non-zero ore type indices from a flat voxel scan array, ordered by
	/// descending voxel count and capped to <paramref name="maxEntries"/>.
	/// </summary>
	public static List<(int oreIndex, int voxelCount)> AggregateDetectedOres(
		IReadOnlyList<int> oreIndices,
		int maxEntries = 6
	) {
		List<(int oreIndex, int voxelCount)> results = new();
		if (oreIndices == null || oreIndices.Count == 0 || maxEntries <= 0) {
			return results;
		}
		AggregateDetectedOres(oreIndices, new Dictionary<int, int>(), results, maxEntries);
		return results;
	}

	/// <summary>
	/// Aggregates distinct non-zero ore type indices into caller-owned scratch buffers to avoid
	/// per-refresh allocations on live scanner screens.
	/// </summary>
	public static void AggregateDetectedOres(
		IReadOnlyList<int> oreIndices,
		Dictionary<int, int> countsScratch,
		List<(int oreIndex, int voxelCount)> results,
		int maxEntries = 6
	) {
		results.Clear();
		if (oreIndices == null || oreIndices.Count == 0 || maxEntries <= 0) {
			return;
		}

		countsScratch.Clear();
		for (int i = 0; i < oreIndices.Count; i++) {
			int idx = oreIndices[i];
			if (idx <= 0) {
				continue;
			}
			countsScratch.TryGetValue(idx, out int existing);
			countsScratch[idx] = existing + 1;
		}

		foreach (var kvp in countsScratch) {
			results.Add((kvp.Key, kvp.Value));
		}
		results.Sort((a, b) => {
			int cmp = b.voxelCount.CompareTo(a.voxelCount);
			return cmp != 0 ? cmp : a.oreIndex.CompareTo(b.oreIndex);
		});
		if (results.Count > maxEntries) {
			results.RemoveRange(maxEntries, results.Count - maxEntries);
		}
	}

	/// <summary>
	/// Converts a PascalCase gas identifier (e.g. <c>CarbonDioxide</c>) into a spaced human label
	/// (<c>Carbon Dioxide</c>), mapping <c>Methane</c> to Stationeers' <c>Volatiles</c> name.
	/// </summary>
	public static string FormatGasLabel(string rawName) {
		if (string.IsNullOrWhiteSpace(rawName)) {
			return "Gas";
		}
		if (string.Equals(rawName, "Methane", StringComparison.Ordinal)) {
			return "Volatiles";
		}
		if (string.Equals(rawName, "LiquidMethane", StringComparison.Ordinal)) {
			return "Liquid Volatiles";
		}

		System.Text.StringBuilder sb = new(rawName.Length + 4);
		sb.Append(rawName[0]);
		for (int i = 1; i < rawName.Length; i++) {
			char c = rawName[i];
			if (char.IsUpper(c) && !char.IsUpper(rawName[i - 1]) && rawName[i - 1] != ' ') {
				sb.Append(' ');
			}
			sb.Append(c);
		}
		return sb.ToString();
	}

	/// <summary>
	/// Returns <c>true</c> for flammable or pyrophoric Stationeers <c>Chemistry.GasType</c> flags
	/// (Volatiles, Hydrogen, Hydrazine, Alcohol, Silanol, and their liquid phases).
	/// </summary>
	public static bool IsFlammableGasType(uint gasTypeFlag) {
		const uint flammableMask =
			8u            // Methane (Volatiles)
			| 0x200u      // LiquidMethane (Liquid Volatiles)
			| 0x4000u     // Hydrogen
			| 0x8000u     // LiquidHydrogen
			| 0x20000u    // Hydrazine
			| 0x40000u    // LiquidHydrazine
			| 0x80000u    // LiquidAlcohol
			| 0x400000u   // Silanol
			| 0x800000u;  // LiquidSilanol
		return (gasTypeFlag & flammableMask) != 0u;
	}

	/// <summary>
	/// Formats a temperature from Kelvin as either Celsius or Kelvin with one decimal place.
	/// </summary>
	public static string FormatTemperature(float kelvin, bool useKelvin) {
		if (float.IsNaN(kelvin) || float.IsInfinity(kelvin) || kelvin <= 0f) {
			return "-";
		}
		if (useKelvin) {
			return kelvin.ToString("F1", CultureInfo.InvariantCulture) + " K";
		}
		float celsius = kelvin - 273.15f;
		return celsius.ToString("F1", CultureInfo.InvariantCulture) + "\u00B0C";
	}

	/// <summary>
	/// Formats a partial pressure in kPa (or Pa for trace values under 1 kPa).
	/// </summary>
	public static string FormatPartialPressureKpa(float kpa) {
		if (float.IsNaN(kpa) || float.IsInfinity(kpa) || kpa < 0f) {
			return "-";
		}
		if (kpa >= 1000f) {
			return (kpa / 1000f).ToString("F2", CultureInfo.InvariantCulture) + " MPa";
		}
		if (kpa >= 100f) {
			return kpa.ToString("F0", CultureInfo.InvariantCulture) + " kPa";
		}
		if (kpa >= 1f) {
			return kpa.ToString("F1", CultureInfo.InvariantCulture) + " kPa";
		}
		return (kpa * 1000f).ToString("F0", CultureInfo.InvariantCulture) + " Pa";
	}

	/// <summary>
	/// Parses vanilla Deep Miner <c>ReagentAction.ToolTip</c> lines into clean (name, value) pairs,
	/// stripping rich-text tags and blank lines.
	/// </summary>
	public static void ParseDeepMinerLines(string rawTooltip, List<(string Name, string Value)> output) {
		output.Clear();
		if (string.IsNullOrWhiteSpace(rawTooltip)) {
			return;
		}
		string cleaned = RichTextTagRegex.Replace(rawTooltip, string.Empty);
		string[] lines = cleaned.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < lines.Length; i++) {
			string line = lines[i].Trim();
			if (string.IsNullOrEmpty(line)) {
				continue;
			}
			output.Add(ParseDeepMinerLine(line));
		}
	}

	/// <summary>Splits a single Deep Miner tooltip line into a (name, value) pair.</summary>
	private static (string Name, string Value) ParseDeepMinerLine(string line) {
		int colonIdx = line.IndexOf(':');
		if (colonIdx > 0 && colonIdx < line.Length - 1) {
			string name = line.Substring(0, colonIdx).Trim();
			if (!string.IsNullOrEmpty(name)) {
				return (name, line.Substring(colonIdx + 1).Trim());
			}
		}

		int lastSpace = line.LastIndexOf(' ');
		char lastChar = line[line.Length - 1];
		if (lastSpace > 0 && (lastChar == '%' || char.IsDigit(lastChar))) {
			string name = line.Substring(0, lastSpace).Trim();
			if (!string.IsNullOrEmpty(name)) {
				return (name, line.Substring(lastSpace + 1).Trim());
			}
		}

		return (line, string.Empty);
	}

	/// <summary>
	/// Computes the visible item range <c>[firstIndex, firstIndex + visibleCount)</c> and total
	/// scrollable height for a fixed-height virtualised list.
	/// </summary>
	public static void ComputeVirtualListWindow(
		float scrollTop,
		float viewportHeight,
		int totalCount,
		float itemHeight,
		float itemSpacing,
		int overscan,
		out int firstIndex,
		out int visibleCount,
		out float totalHeight
	) {
		if (totalCount <= 0 || itemHeight <= 0f) {
			firstIndex = 0;
			visibleCount = 0;
			totalHeight = 0f;
			return;
		}

		float spacing = itemSpacing > 0f ? itemSpacing : 0f;
		float stride = itemHeight + spacing;
		totalHeight = (totalCount * itemHeight) + ((totalCount - 1) * spacing);

		float clampedTop = scrollTop > 0f ? scrollTop : 0f;
		float safeViewport = viewportHeight > 0f ? viewportHeight : itemHeight * 10f;
		int rawFirst = (int)Math.Floor(clampedTop / stride);
		int rawEnd = (int)Math.Ceiling((clampedTop + safeViewport) / stride);
		int pad = overscan > 0 ? overscan : 0;

		firstIndex = Math.Max(0, Math.Min(totalCount - 1, rawFirst - pad));
		int endExclusive = Math.Min(totalCount, Math.Max(firstIndex, rawEnd + pad));
		visibleCount = endExclusive - firstIndex;
	}
}
