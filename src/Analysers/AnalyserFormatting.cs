// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Analysers;

/// <summary>
/// Readout unit mode displayed on a Pipe Analyser monochrome LCD.
/// </summary>
public enum PipeDisplayMode : byte {
	/// <summary>Shows total pressure in the header and molar percentages per species.</summary>
	Percent,
	/// <summary>Shows total pressure in the header and partial pressures (kPa) per species.</summary>
	Pressure,
	/// <summary>Shows total moles in the header and molar quantities (mol) per species.</summary>
	Moles,
	/// <summary>Shows total liquid volume in the header and liquid volumes (L) per species.</summary>
	LiquidVolume
}

/// <summary>
/// Fault or operating status displayed on a Pipe Analyser monochrome LCD.
/// </summary>
public enum PipeAnalyserStatus : byte {
	/// <summary>Device is switched off.</summary>
	Off,
	/// <summary>Device is switched on but lacks power.</summary>
	NoPower,
	/// <summary>Device reports a vanilla error state.</summary>
	Error,
	/// <summary>Connected pipe network has burst.</summary>
	Burst,
	/// <summary>Connected pipe network is currently ignited.</summary>
	Ignited,
	/// <summary>Connected pipe network is empty or unreadable.</summary>
	Vacuum,
	/// <summary>Connected pipe network has normal readable contents.</summary>
	Normal
}

/// <summary>
/// Fault or operating status displayed on a Cable Analyser monochrome LCD.
/// </summary>
public enum CableAnalyserStatus : byte {
	/// <summary>No cable network is connected to the analyser.</summary>
	NoCable,
	/// <summary>Connected cable network has negligible load and potential.</summary>
	Idle,
	/// <summary>Connected cable network is operating within available power.</summary>
	Normal,
	/// <summary>Required load exceeds available potential power.</summary>
	Overload
}

/// <summary>
/// Input molar and liquid-volume entry for ranking the top 3 dominant gases or liquids in a pipe network.
/// </summary>
public readonly struct PipeSpeciesSample {
	/// <summary>Gas or liquid species identifier (e.g. <c>Chemistry.GasType</c> enum name).</summary>
	public readonly string Name;

	/// <summary>Measured molar quantity in the pipe atmosphere.</summary>
	public readonly double Moles;

	/// <summary>Measured liquid volume in litres (<c>0</c> for gas-phase species).</summary>
	public readonly double LiquidLitres;

	/// <summary>Creates a species sample for ranking.</summary>
	public PipeSpeciesSample(string name, double moles, double liquidLitres = 0.0) {
		Name = name ?? string.Empty;
		Moles = moles;
		LiquidLitres = liquidLitres;
	}
}

/// <summary>
/// Ranked dominant gas or liquid row for display on a Pipe Analyser monochrome LCD.
/// </summary>
public readonly struct RankedPipeSpecies {
	/// <summary>Gas or liquid species identifier.</summary>
	public readonly string Name;

	/// <summary>Clamped 0..1 molar share of the total atmosphere.</summary>
	public readonly float Share;

	/// <summary>Formatted percentage string (e.g. <c>74%</c>, <c>4.7%</c>, <c>&lt;0.1%</c>).</summary>
	public readonly string PercentText;

	/// <summary>Formatted readout string for the active <see cref="PipeDisplayMode"/>.</summary>
	public readonly string ValueText;

	/// <summary>Creates a ranked species display row whose display text is <paramref name="percentText"/>.</summary>
	public RankedPipeSpecies(string name, float share, string percentText)
		: this(name, share, percentText, percentText) {
	}

	/// <summary>Creates a ranked species display row with separate percentage and active-mode text.</summary>
	public RankedPipeSpecies(string name, float share, string percentText, string valueText) {
		Name = name;
		Share = share;
		PercentText = percentText;
		ValueText = valueText;
	}
}

/// <summary>
/// Pure C# formatting, ranking, and fault-classification helpers for
/// Cable Analyser and Pipe Analyser monochrome LCD screens.
/// </summary>
internal static class AnalyserFormatting {
	/// <summary>Maximum number of dominant gas or liquid rows shown on a Pipe Analyser LCD.</summary>
	public const int MaxDominantSpecies = 3;

	/// <summary>Minimum molar quantity treated as present in a pipe atmosphere.</summary>
	public const double MinVisibleMoles = 0.0001;

	/// <summary>Minimum liquid volume in litres treated as present in a pipe atmosphere.</summary>
	public const double MinVisibleLitres = 0.0001;

	/// <summary>
	/// Formats pipe pressure in kilopascals, scaling to MPa at 1000 kPa and above for compact LCD fit.
	/// </summary>
	public static string FormatPipePressure(double kPa) => UnitFormatting.FormatPressureCompact(kPa);

	/// <summary>Advances <paramref name="current"/> through the Pipe Analyser readout modes (% -> kPa -> mol -> L).</summary>
	public static PipeDisplayMode NextPipeDisplayMode(PipeDisplayMode current) => current switch {
		PipeDisplayMode.Percent => PipeDisplayMode.Pressure,
		PipeDisplayMode.Pressure => PipeDisplayMode.Moles,
		PipeDisplayMode.Moles => PipeDisplayMode.LiquidVolume,
		_ => PipeDisplayMode.Percent
	};

	/// <summary>Returns the compact button badge label for <paramref name="mode"/>.</summary>
	public static string GetPipeDisplayModeLabel(PipeDisplayMode mode) => mode switch {
		PipeDisplayMode.Pressure => "kPa",
		PipeDisplayMode.Moles => "mol",
		PipeDisplayMode.LiquidVolume => "L",
		_ => "%"
	};

	/// <summary>Formats a molar quantity compactly for a monochrome Pipe Analyser LCD.</summary>
	public static string FormatMolesCompact(double moles) {
		if (!IsPositiveFinite(moles)) {
			return "0 mol";
		}
		if (moles >= 1000.0) {
			return FormatScaledUnit(moles / 1000.0, "kmol");
		}
		if (moles >= 100.0) {
			return $"{moles.ToString("0", CultureInfo.InvariantCulture)} mol";
		}
		if (moles >= 1.0) {
			return $"{moles.ToString("0.0", CultureInfo.InvariantCulture)} mol";
		}
		return moles >= 0.01
			? $"{moles.ToString("0.00", CultureInfo.InvariantCulture)} mol"
			: "<0.01 mol";
	}

	/// <summary>Formats a liquid volume in litres (scaling to mL or kL) for a monochrome Pipe Analyser LCD.</summary>
	public static string FormatLitresCompact(double litres) {
		if (!IsPositiveFinite(litres)) {
			return "0 L";
		}
		if (litres >= 1000.0) {
			return FormatScaledUnit(litres / 1000.0, "kL");
		}
		if (litres >= 100.0) {
			return $"{litres.ToString("0", CultureInfo.InvariantCulture)} L";
		}
		if (litres >= 1.0) {
			return $"{litres.ToString("0.0", CultureInfo.InvariantCulture)} L";
		}
		if (litres >= 0.1) {
			return $"{litres.ToString("0.00", CultureInfo.InvariantCulture)} L";
		}
		return litres >= 0.001
			? $"{(litres * 1000.0).ToString("0", CultureInfo.InvariantCulture)} mL"
			: "<1 mL";
	}

	/// <summary>
	/// Formats a per-species partial pressure value for a Pipe Analyser row without repeating the
	/// active <c>kPa</c> unit badge, scaling to <c>M</c> (MPa) at 1000 kPa and above.
	/// </summary>
	public static string FormatSpeciesPartialPressure(double kPa) => FormatSpeciesQuantity(kPa, "M");

	/// <summary>
	/// Formats a per-species numeric value for a Pipe Analyser row without repeating the mode badge unit,
	/// appending <paramref name="kiloSuffix"/> when scaled by 1000.
	/// </summary>
	public static string FormatSpeciesQuantity(double value, string kiloSuffix) {
		if (!IsPositiveFinite(value)) {
			return "0";
		}
		if (value >= 1000.0) {
			double scaled = value / 1000.0;
			return scaled >= 100.0
				? $"{scaled.ToString("0", CultureInfo.InvariantCulture)}{kiloSuffix}"
				: $"{scaled.ToString("0.0", CultureInfo.InvariantCulture)}{kiloSuffix}";
		}
		if (value >= 100.0) {
			return value.ToString("0", CultureInfo.InvariantCulture);
		}
		if (value >= 1.0) {
			return value.ToString("0.0", CultureInfo.InvariantCulture);
		}
		return value >= 0.01
			? value.ToString("0.00", CultureInfo.InvariantCulture)
			: "<0.01";
	}

	/// <summary>Returns <c>true</c> if <paramref name="value"/> is finite and strictly greater than zero.</summary>
	private static bool IsPositiveFinite(double value) =>
		!double.IsNaN(value) && !double.IsInfinity(value) && value > 0.0;

	/// <summary>Formats a scaled metric value (e.g. kmol, kL, MPa) with adaptive precision.</summary>
	private static string FormatScaledUnit(double scaled, string unit) => scaled >= 100.0
		? $"{scaled.ToString("0", CultureInfo.InvariantCulture)} {unit}"
		: $"{scaled.ToString("0.0", CultureInfo.InvariantCulture)} {unit}";

	/// <summary>Formats the primary header readout for the active <see cref="PipeDisplayMode"/>.</summary>
	public static string FormatPipeHeroValue(
		PipeDisplayMode mode,
		double pressureKpa,
		double totalMoles,
		double totalLiquidLitres
	) => mode switch {
		PipeDisplayMode.Moles => FormatMolesCompact(totalMoles),
		PipeDisplayMode.LiquidVolume => FormatLitresCompact(totalLiquidLitres),
		_ => FormatPipePressure(pressureKpa)
	};

	/// <summary>
	/// Formats the secondary header quantity shown alongside temperature so moles and liquid volume
	/// remain visible at a glance across all display modes.
	/// </summary>
	public static string FormatPipeSecondaryValue(
		PipeDisplayMode mode,
		bool preferLiquid,
		double pressureKpa,
		double totalMoles,
		double totalLiquidLitres
	) => mode switch {
		PipeDisplayMode.LiquidVolume => FormatMolesCompact(totalMoles),
		PipeDisplayMode.Moles => preferLiquid ? FormatLitresCompact(totalLiquidLitres) : FormatPipePressure(pressureKpa),
		_ => preferLiquid ? FormatLitresCompact(totalLiquidLitres) : FormatMolesCompact(totalMoles)
	};

	/// <summary>
	/// Classifies the current status of a gas or liquid Pipe Analyser with fault precedence.
	/// </summary>
	public static PipeAnalyserStatus ClassifyPipeStatus(
		bool onOff,
		bool powered,
		bool hasError,
		bool pipeBurst,
		bool pipeIgnited,
		bool hasReadableAtmosphere,
		double totalMoles
	) {
		if (!onOff) return PipeAnalyserStatus.Off;
		if (!powered) return PipeAnalyserStatus.NoPower;
		if (hasError) return PipeAnalyserStatus.Error;
		if (pipeBurst) return PipeAnalyserStatus.Burst;
		if (pipeIgnited) return PipeAnalyserStatus.Ignited;
		if (!hasReadableAtmosphere || double.IsNaN(totalMoles) || totalMoles <= MinVisibleMoles) {
			return PipeAnalyserStatus.Vacuum;
		}
		return PipeAnalyserStatus.Normal;
	}

	/// <summary>
	/// Returns the short uppercase status banner label for <paramref name="status"/>.
	/// </summary>
	public static string GetPipeStatusLabel(PipeAnalyserStatus status) => status switch {
		PipeAnalyserStatus.Off => "OFF",
		PipeAnalyserStatus.NoPower => "NO POWER",
		PipeAnalyserStatus.Error => "ERROR",
		PipeAnalyserStatus.Burst => "BURST",
		PipeAnalyserStatus.Ignited => "IGNITED",
		PipeAnalyserStatus.Vacuum => "VACUUM",
		_ => string.Empty
	};

	/// <summary>
	/// Classifies the current load status of a Cable Analyser.
	/// </summary>
	public static CableAnalyserStatus ClassifyCableStatus(
		bool hasNetwork,
		float actualWatts,
		float requiredWatts,
		float potentialWatts
	) {
		if (!hasNetwork) return CableAnalyserStatus.NoCable;
		if (requiredWatts > potentialWatts + 0.5f && requiredWatts > 0.5f) {
			return CableAnalyserStatus.Overload;
		}
		if (actualWatts <= 0.5f && requiredWatts <= 0.5f && potentialWatts <= 0.5f) {
			return CableAnalyserStatus.Idle;
		}
		return CableAnalyserStatus.Normal;
	}

	/// <summary>
	/// Computes the 0..1 bar fill ratio for a Cable Analyser load meter.
	/// </summary>
	public static float ComputeCableLoadRatio(float actualWatts, float requiredWatts, float potentialWatts) {
		if (potentialWatts <= 0.5f) {
			return requiredWatts > 0.5f ? 1f : 0f;
		}
		float demand = Math.Max(actualWatts, requiredWatts);
		if (demand <= 0f || float.IsNaN(demand)) {
			return 0f;
		}
		float ratio = demand / potentialWatts;
		return ratio > 1f ? 1f : ratio;
	}

	/// <summary>
	/// Computes clamped 0-based page index, total page count, and starting species offset for
	/// paginating <paramref name="totalCount"/> species in windows of <see cref="MaxDominantSpecies"/>.
	/// </summary>
	public static void ComputeSpeciesPage(
		int totalCount,
		int requestedPage,
		out int pageIndex,
		out int totalPages,
		out int startIndex
	) {
		totalPages = totalCount <= 0 ? 1 : (totalCount + MaxDominantSpecies - 1) / MaxDominantSpecies;
		pageIndex = Math.Max(0, Math.Min(requestedPage, totalPages - 1));
		startIndex = pageIndex * MaxDominantSpecies;
	}

	/// <summary>
	/// Populates <paramref name="destination"/> with all present gases or liquids ordered by molar share
	/// descending (stable alphabetical tie-break), formatted for <paramref name="mode"/>.
	/// </summary>
	public static void RankAllSpecies(
		IReadOnlyList<PipeSpeciesSample> samples,
		double totalMoles,
		double totalPressureKpa,
		PipeDisplayMode mode,
		List<RankedPipeSpecies> destination
	) {
		destination.Clear();
		if (samples == null || samples.Count == 0 || double.IsNaN(totalMoles) || totalMoles <= MinVisibleMoles) {
			return;
		}

		List<PipeSpeciesSample> ordered = new(samples.Count);
		for (int i = 0; i < samples.Count; i++) {
			PipeSpeciesSample s = samples[i];
			if (IsValidSample(s)) {
				ordered.Add(s);
			}
		}

		ordered.Sort(CompareSpecies);
		for (int i = 0; i < ordered.Count; i++) {
			AddRankedSpecies(ordered[i], totalMoles, totalPressureKpa, mode, destination);
		}
	}

	/// <summary>
	/// Populates <paramref name="destination"/> with up to <see cref="MaxDominantSpecies"/>
	/// dominant gases or liquids ordered by molar share descending (stable alphabetical tie-break),
	/// formatted as percentages.
	/// </summary>
	public static void RankTopSpecies(
		IReadOnlyList<PipeSpeciesSample> samples,
		double totalMoles,
		List<RankedPipeSpecies> destination
	) => RankTopSpecies(samples, totalMoles, 0.0, PipeDisplayMode.Percent, destination);

	/// <summary>
	/// Populates <paramref name="destination"/> with up to <see cref="MaxDominantSpecies"/>
	/// dominant gases or liquids ordered by molar share descending (stable alphabetical tie-break),
	/// formatted for <paramref name="mode"/>.
	/// </summary>
	public static void RankTopSpecies(
		IReadOnlyList<PipeSpeciesSample> samples,
		double totalMoles,
		double totalPressureKpa,
		PipeDisplayMode mode,
		List<RankedPipeSpecies> destination
	) {
		destination.Clear();
		if (samples == null || samples.Count == 0 || double.IsNaN(totalMoles) || totalMoles <= MinVisibleMoles) {
			return;
		}

		// Zero-allocation top-3 selection ordered by moles descending, then ordinal name ascending.
		PipeSpeciesSample top0 = default;
		PipeSpeciesSample top1 = default;
		PipeSpeciesSample top2 = default;
		int found = 0;

		for (int i = 0; i < samples.Count; i++) {
			PipeSpeciesSample s = samples[i];
			if (!IsValidSample(s)) {
				continue;
			}
			InsertTopSpecies(s, ref top0, ref top1, ref top2, ref found);
		}

		if (found >= 1) AddRankedSpecies(top0, totalMoles, totalPressureKpa, mode, destination);
		if (found >= 2) AddRankedSpecies(top1, totalMoles, totalPressureKpa, mode, destination);
		if (found >= 3) AddRankedSpecies(top2, totalMoles, totalPressureKpa, mode, destination);
	}

	/// <summary>Returns <c>true</c> if <paramref name="sample"/> has a non-empty name and visible molar quantity.</summary>
	private static bool IsValidSample(PipeSpeciesSample sample) =>
		!string.IsNullOrEmpty(sample.Name) && !double.IsNaN(sample.Moles) && sample.Moles > MinVisibleMoles;

	/// <summary>Inserts <paramref name="sample"/> into the sorted top-3 slots if it outranks an existing entry.</summary>
	private static void InsertTopSpecies(
		PipeSpeciesSample sample,
		ref PipeSpeciesSample top0,
		ref PipeSpeciesSample top1,
		ref PipeSpeciesSample top2,
		ref int found
	) {
		if (found == 0 || CompareSpecies(sample, top0) < 0) {
			top2 = top1;
			top1 = top0;
			top0 = sample;
		} else if (found == 1 || CompareSpecies(sample, top1) < 0) {
			top2 = top1;
			top1 = sample;
		} else if (found == 2 || CompareSpecies(sample, top2) < 0) {
			top2 = sample;
		} else {
			return;
		}

		if (found < MaxDominantSpecies) {
			found++;
		}
	}

	/// <summary>Orders pipe gas species by descending molar quantity, breaking ties by name.</summary>
	private static int CompareSpecies(PipeSpeciesSample a, PipeSpeciesSample b) {
		int cmp = b.Moles.CompareTo(a.Moles);
		return cmp != 0 ? cmp : string.CompareOrdinal(a.Name, b.Name);
	}

	/// <summary>Computes molar share and formatted readouts for <paramref name="sample"/> and appends it to <paramref name="destination"/>.</summary>
	private static void AddRankedSpecies(
		PipeSpeciesSample sample,
		double totalMoles,
		double totalPressureKpa,
		PipeDisplayMode mode,
		List<RankedPipeSpecies> destination
	) {
		double rawShare = sample.Moles / totalMoles;
		float share = (float)Math.Max(0.0, Math.Min(1.0, rawShare));
		double pct = share * 100.0;
		string pctText = FormatSpeciesPercent(pct);
		string valueText = FormatSpeciesModeValue(sample, share, totalPressureKpa, mode, pct);
		destination.Add(new RankedPipeSpecies(sample.Name, share, pctText, valueText));
	}

	/// <summary>Formats a single species row value without repeating the active mode badge unit.</summary>
	private static string FormatSpeciesModeValue(
		PipeSpeciesSample sample,
		float share,
		double totalPressureKpa,
		PipeDisplayMode mode,
		double pct
	) => mode switch {
		PipeDisplayMode.Pressure => FormatSpeciesPartialPressure(Math.Max(0.0, totalPressureKpa) * share),
		PipeDisplayMode.Moles => FormatSpeciesQuantity(sample.Moles, "k"),
		PipeDisplayMode.LiquidVolume => sample.LiquidLitres > 0.0 ? FormatSpeciesQuantity(sample.LiquidLitres, "k") : "-",
		_ => FormatSpeciesPercentBare(pct)
	};

	/// <summary>Formats a gas/liquid molar percentage for compact LCD display.</summary>
	private static string FormatSpeciesPercent(double pct) => $"{FormatSpeciesPercentBare(pct)}%";

	/// <summary>Formats a gas/liquid molar percentage without the trailing <c>%</c> sign.</summary>
	private static string FormatSpeciesPercentBare(double pct) {
		if (pct >= 99.95) return "100";
		if (pct >= 10.0) return pct.ToString("0", CultureInfo.InvariantCulture);
		if (pct >= 0.1) return pct.ToString("0.0", CultureInfo.InvariantCulture);
		return "<0.1";
	}
}
