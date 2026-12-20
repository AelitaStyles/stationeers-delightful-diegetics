// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Analysers;

/// <summary>Snapshot of formatted pipe analyser telemetry ready for LCD rendering.</summary>
internal readonly struct PipeTelemetrySnapshot {
	public readonly PipeAnalyserStatus Status;
	public readonly bool IsPoweredOn;
	public readonly bool ShowHeader;
	public readonly bool FlashOn;
	public readonly string StatusText;
	public readonly string HeroText;
	public readonly string TemperatureText;
	public readonly string SecondaryText;
	public readonly string ModeLabel;
	public readonly int PageIndex;
	public readonly int TotalPages;
	public readonly int PageStartIndex;
	public readonly string Signature;

	/// <summary>Initialises a formatted pipe analyser telemetry snapshot.</summary>
	public PipeTelemetrySnapshot(
		PipeAnalyserStatus status,
		bool isPoweredOn,
		bool showHeader,
		bool flashOn,
		string statusText,
		string heroText,
		string temperatureText,
		string secondaryText,
		string modeLabel,
		string signature,
		int pageIndex = 0,
		int totalPages = 1,
		int pageStartIndex = 0
	) {
		Status = status;
		IsPoweredOn = isPoweredOn;
		ShowHeader = showHeader;
		FlashOn = flashOn;
		StatusText = statusText;
		HeroText = heroText;
		TemperatureText = temperatureText;
		SecondaryText = secondaryText;
		ModeLabel = modeLabel;
		PageIndex = pageIndex;
		TotalPages = totalPages;
		PageStartIndex = pageStartIndex;
		Signature = signature;
	}
}

/// <summary>Snapshot of formatted cable analyser telemetry ready for LCD rendering.</summary>
internal readonly struct CableTelemetrySnapshot {
	public readonly CableAnalyserStatus Status;
	public readonly string ActualText;
	public readonly string RequiredText;
	public readonly string PotentialText;
	public readonly string PercentText;
	public readonly float LoadRatio;
	public readonly string Signature;

	public CableTelemetrySnapshot(
		CableAnalyserStatus status,
		string actualText,
		string requiredText,
		string potentialText,
		string percentText,
		float loadRatio,
		string signature
	) {
		Status = status;
		ActualText = actualText;
		RequiredText = requiredText;
		PotentialText = potentialText;
		PercentText = percentText;
		LoadRatio = loadRatio;
		Signature = signature;
	}
}

/// <summary>
/// Reads live telemetry from <see cref="PipeAnalysizer"/> and <see cref="CableAnalyser"/> devices
/// into render-ready snapshots with change-detection signatures.
/// </summary>
internal static class AnalyserTelemetryReader {
	private static readonly (Chemistry.GasType Type, string Name)[] SingleGasTypes = BuildSingleGasTypes();

	/// <summary>Captures a formatted telemetry snapshot for <paramref name="pipe"/> in <paramref name="mode"/>.</summary>
	public static PipeTelemetrySnapshot ReadPipe(
		PipeAnalysizer pipe,
		PipeDisplayMode mode,
		ref int pageIndex,
		List<PipeSpeciesSample> sampleScratch,
		List<RankedPipeSpecies> rankedScratch
	) {
		Atmosphere atmos = pipe.NetworkAtmosphere;
		double totalMoles = atmos != null ? atmos.TotalMoles.ToDouble() : 0.0;
		PipeAnalyserStatus status = AnalyserFormatting.ClassifyPipeStatus(
			pipe.OnOff,
			pipe.Powered,
			pipe.Error == 1,
			pipe.PipeBurst,
			pipe.PipeIgnited,
			pipe.HasReadableAtmosphere && atmos != null,
			totalMoles
		);

		bool isPoweredOn = status is not (PipeAnalyserStatus.Off or PipeAnalyserStatus.NoPower);
		if (!isPoweredOn) {
			return new PipeTelemetrySnapshot(
				status, isPoweredOn: false, showHeader: false, flashOn: false,
				string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, "P|BLANK");
		}

		bool isLiquidPipe = pipe.contentType == Pipe.ContentType.Liquid;
		if (status != PipeAnalyserStatus.Normal) {
			return BuildPipeFaultSnapshot(status, mode, isLiquidPipe, atmos, totalMoles);
		}

		return BuildPipeNormalSnapshot(mode, ref pageIndex, isLiquidPipe, atmos, totalMoles, sampleScratch, rankedScratch);
	}

	private static PipeTelemetrySnapshot BuildPipeFaultSnapshot(
		PipeAnalyserStatus status,
		PipeDisplayMode mode,
		bool isLiquidPipe,
		Atmosphere atmos,
		double totalMoles
	) {
		string statusText = AnalyserFormatting.GetPipeStatusLabel(status);
		bool isUrgent = status is PipeAnalyserStatus.Burst or PipeAnalyserStatus.Ignited;
		bool showHeader = isUrgent && atmos != null;
		bool flashOn = !isUrgent || ((int)(Time.unscaledTime * 2f) & 1) == 0;
		string modeLabel = AnalyserFormatting.GetPipeDisplayModeLabel(mode);

		string hero = string.Empty;
		string temp = string.Empty;
		string secondary = string.Empty;
		if (showHeader) {
			double pressureKpa = atmos.PressureGassesAndLiquids.ToDouble();
			double liquidLitres = atmos.TotalVolumeLiquids.ToDouble();
			bool preferLiquid = isLiquidPipe || liquidLitres > AnalyserFormatting.MinVisibleLitres;
			hero = AnalyserFormatting.FormatPipeHeroValue(mode, pressureKpa, totalMoles, liquidLitres);
			temp = UnitFormatting.FormatCelsiusFromKelvin(atmos.Temperature.ToDouble());
			secondary = AnalyserFormatting.FormatPipeSecondaryValue(mode, preferLiquid, pressureKpa, totalMoles, liquidLitres);
		}

		string sig = $"P|{(byte)status}|{(byte)mode}|{hero}|{temp}|{secondary}|{(flashOn ? 1 : 0)}";
		return new PipeTelemetrySnapshot(
			status, isPoweredOn: true, showHeader, flashOn, statusText, hero, temp, secondary, modeLabel, sig);
	}

	private static PipeTelemetrySnapshot BuildPipeNormalSnapshot(
		PipeDisplayMode mode,
		ref int pageIndex,
		bool isLiquidPipe,
		Atmosphere atmos,
		double totalMoles,
		List<PipeSpeciesSample> sampleScratch,
		List<RankedPipeSpecies> rankedScratch
	) {
		double pressureKpa = atmos.PressureGassesAndLiquids.ToDouble();
		double liquidLitres = atmos.TotalVolumeLiquids.ToDouble();
		bool preferLiquid = isLiquidPipe || liquidLitres > AnalyserFormatting.MinVisibleLitres;

		string heroText = AnalyserFormatting.FormatPipeHeroValue(mode, pressureKpa, totalMoles, liquidLitres);
		string tempText = UnitFormatting.FormatCelsiusFromKelvin(atmos.Temperature.ToDouble());
		string secondaryText = AnalyserFormatting.FormatPipeSecondaryValue(mode, preferLiquid, pressureKpa, totalMoles, liquidLitres);
		string modeLabel = AnalyserFormatting.GetPipeDisplayModeLabel(mode);

		PopulatePipeSpeciesSamples(atmos, sampleScratch);
		AnalyserFormatting.RankAllSpecies(sampleScratch, totalMoles, pressureKpa, mode, rankedScratch);
		AnalyserFormatting.ComputeSpeciesPage(rankedScratch.Count, pageIndex, out pageIndex, out int totalPages, out int startIndex);
		string sig = BuildPipeSignature(mode, pageIndex, totalPages, startIndex, heroText, tempText, secondaryText, rankedScratch);

		return new PipeTelemetrySnapshot(
			PipeAnalyserStatus.Normal, isPoweredOn: true, showHeader: true, flashOn: true,
			string.Empty, heroText, tempText, secondaryText, modeLabel, sig, pageIndex, totalPages, startIndex);
	}

	/// <summary>Extracts present gas and liquid species moles and liquid volumes from <paramref name="atmos"/>.</summary>
	private static void PopulatePipeSpeciesSamples(Atmosphere atmos, List<PipeSpeciesSample> sampleScratch) {
		sampleScratch.Clear();
		GasMixture mix = atmos.GasMixture;
		for (int i = 0; i < SingleGasTypes.Length; i++) {
			var (gasType, gasName) = SingleGasTypes[i];
			Mole mole = mix.GetMoleValue(gasType);
			double moles = mole.Quantity.ToDouble();
			if (moles > AnalyserFormatting.MinVisibleMoles) {
				sampleScratch.Add(new PipeSpeciesSample(gasName, moles, mole.Volume.ToDouble()));
			}
		}
	}

	private static string BuildPipeSignature(
		PipeDisplayMode mode,
		int pageIndex,
		int totalPages,
		int startIndex,
		string hero,
		string temp,
		string secondary,
		List<RankedPipeSpecies> ranked
	) {
		string s0 = FormatSpeciesSignatureSlot(ranked, startIndex);
		string s1 = FormatSpeciesSignatureSlot(ranked, startIndex + 1);
		string s2 = FormatSpeciesSignatureSlot(ranked, startIndex + 2);
		return $"P|N|{(byte)mode}|{pageIndex}/{totalPages}|{hero}|{temp}|{secondary}|{s0}|{s1}|{s2}";
	}

	private static string FormatSpeciesSignatureSlot(List<RankedPipeSpecies> ranked, int index) =>
		index < ranked.Count ? $"{ranked[index].Name}:{ranked[index].ValueText}" : string.Empty;

	private static (Chemistry.GasType Type, string Name)[] BuildSingleGasTypes() {
		Array all = Enum.GetValues(typeof(Chemistry.GasType));
		List<(Chemistry.GasType, string)> singles = new(all.Length);
		for (int i = 0; i < all.Length; i++) {
			Chemistry.GasType g = (Chemistry.GasType)all.GetValue(i);
			uint bits = (uint)g;
			if (bits > 0u && (bits & (bits - 1u)) == 0u) {
				singles.Add((g, g.ToString()));
			}
		}
		return singles.ToArray();
	}
}

/// <summary>
/// Samples <see cref="CableAnalyser"/> power loads into render-ready telemetry snapshots.
/// </summary>
internal static class CableTelemetryReader {
	/// <summary>Captures a formatted telemetry snapshot for <paramref name="cable"/>.</summary>
	public static CableTelemetrySnapshot ReadCable(CableAnalyser cable) {
		bool hasNetwork = cable.CableNetwork != null;
		float actual = hasNetwork ? cable.CurrentLoad : 0f;
		float required = hasNetwork ? cable.RequiredLoad : 0f;
		float potential = hasNetwork ? cable.PotentialLoad : 0f;

		CableAnalyserStatus status = AnalyserFormatting.ClassifyCableStatus(hasNetwork, actual, required, potential);
		if (status == CableAnalyserStatus.NoCable) {
			return new CableTelemetrySnapshot(
				status, string.Empty, string.Empty, string.Empty, string.Empty, 0f, "C|NOCABLE");
		}

		string actualText = UnitFormatting.FormatPowerWatts(actual);
		string reqText = UnitFormatting.FormatPowerWatts(required);
		string potText = UnitFormatting.FormatPowerWatts(potential);
		float ratio = AnalyserFormatting.ComputeCableLoadRatio(actual, required, potential);
		int barStep = Mathf.RoundToInt(ratio * 100f);
		string pctText = $"{barStep.ToString(CultureInfo.InvariantCulture)}%";
		string sig = $"C|{(byte)status}|{actualText}|{reqText}|{potText}|{barStep}";

		return new CableTelemetrySnapshot(status, actualText, reqText, potText, pctText, ratio, sig);
	}
}
