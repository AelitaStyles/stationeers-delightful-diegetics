// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Analysers;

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
/// Input molar entry for ranking the top 3 dominant gases or liquids in a pipe network.
/// </summary>
public readonly struct PipeSpeciesSample {
	/// <summary>Gas or liquid species identifier (e.g. <c>Chemistry.GasType</c> enum name).</summary>
	public readonly string Name;

	/// <summary>Measured molar quantity in the pipe atmosphere.</summary>
	public readonly double Moles;

	/// <summary>Creates a species sample for ranking.</summary>
	public PipeSpeciesSample(string name, double moles) {
		Name = name ?? string.Empty;
		Moles = moles;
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

	/// <summary>Creates a ranked species display row.</summary>
	public RankedPipeSpecies(string name, float share, string percentText) {
		Name = name;
		Share = share;
		PercentText = percentText;
	}
}

/// <summary>
/// Pure, Unity-free formatting, ranking, and fault-classification helpers for
/// Cable Analyser and Pipe Analyser monochrome LCD screens.
/// </summary>
internal static class AnalyserFormatting {
	/// <summary>Maximum number of dominant gas or liquid rows shown on a Pipe Analyser LCD.</summary>
	public const int MaxDominantSpecies = 3;

	/// <summary>Minimum molar quantity treated as present in a pipe atmosphere.</summary>
	public const double MinVisibleMoles = 0.0001;

	/// <summary>
	/// Formats pipe pressure in kilopascals, scaling to MPa at 1000 kPa and above for compact LCD fit.
	/// </summary>
	public static string FormatPipePressure(double kPa) => UnitFormatting.FormatPressureCompact(kPa);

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
	/// Populates <paramref name="destination"/> with up to <see cref="MaxDominantSpecies"/>
	/// dominant gases or liquids ordered by molar share descending (stable alphabetical tie-break).
	/// </summary>
	public static void RankTopSpecies(
		IReadOnlyList<PipeSpeciesSample> samples,
		double totalMoles,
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
			if (string.IsNullOrEmpty(s.Name) || double.IsNaN(s.Moles) || s.Moles <= MinVisibleMoles) {
				continue;
			}

			if (found == 0 || CompareSpecies(s, top0) < 0) {
				top2 = top1;
				top1 = top0;
				top0 = s;
				if (found < MaxDominantSpecies) found++;
			} else if (found == 1 || CompareSpecies(s, top1) < 0) {
				top2 = top1;
				top1 = s;
				if (found < MaxDominantSpecies) found++;
			} else if (found == 2 || CompareSpecies(s, top2) < 0) {
				top2 = s;
				if (found < MaxDominantSpecies) found++;
			}
		}

		if (found >= 1) AddRankedSpecies(top0, totalMoles, destination);
		if (found >= 2) AddRankedSpecies(top1, totalMoles, destination);
		if (found >= 3) AddRankedSpecies(top2, totalMoles, destination);
	}

	/// <summary>Orders pipe gas species by descending molar quantity, breaking ties by name.</summary>
	private static int CompareSpecies(PipeSpeciesSample a, PipeSpeciesSample b) {
		int cmp = b.Moles.CompareTo(a.Moles);
		return cmp != 0 ? cmp : string.CompareOrdinal(a.Name, b.Name);
	}

	/// <summary>Computes molar share and formatted percentage for <paramref name="sample"/> and appends it to <paramref name="destination"/>.</summary>
	private static void AddRankedSpecies(PipeSpeciesSample sample, double totalMoles, List<RankedPipeSpecies> destination) {
		double rawShare = sample.Moles / totalMoles;
		float share = (float)Math.Max(0.0, Math.Min(1.0, rawShare));
		double pct = share * 100.0;
		string pctText = pct >= 99.95
			? "100%"
			: pct >= 10.0
				? $"{pct.ToString("0", CultureInfo.InvariantCulture)}%"
				: pct >= 0.1
					? $"{pct.ToString("0.0", CultureInfo.InvariantCulture)}%"
					: "<0.1%";
		destination.Add(new RankedPipeSpecies(sample.Name, share, pctText));
	}
}
