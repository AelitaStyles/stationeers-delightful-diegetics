// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using DelightfulDiegetics.Analysers;
using Xunit;

namespace DelightfulDiegetics.Tests;

/// <summary>
/// Unit tests for Pipe Analyser display modes (% / kPa / mol / L) and liquid/molar formatters.
/// </summary>
public sealed class AnalyserPipeModesTests {
	[Fact]
	public void NextPipeDisplayMode_CyclesThroughAllFourModes() {
		Assert.Equal(PipeDisplayMode.Pressure, AnalyserFormatting.NextPipeDisplayMode(PipeDisplayMode.Percent));
		Assert.Equal(PipeDisplayMode.Moles, AnalyserFormatting.NextPipeDisplayMode(PipeDisplayMode.Pressure));
		Assert.Equal(PipeDisplayMode.LiquidVolume, AnalyserFormatting.NextPipeDisplayMode(PipeDisplayMode.Moles));
		Assert.Equal(PipeDisplayMode.Percent, AnalyserFormatting.NextPipeDisplayMode(PipeDisplayMode.LiquidVolume));
	}

	[Fact]
	public void GetPipeDisplayModeLabel_ReturnsShortBadges() {
		Assert.Equal("%", AnalyserFormatting.GetPipeDisplayModeLabel(PipeDisplayMode.Percent));
		Assert.Equal("kPa", AnalyserFormatting.GetPipeDisplayModeLabel(PipeDisplayMode.Pressure));
		Assert.Equal("mol", AnalyserFormatting.GetPipeDisplayModeLabel(PipeDisplayMode.Moles));
		Assert.Equal("L", AnalyserFormatting.GetPipeDisplayModeLabel(PipeDisplayMode.LiquidVolume));
	}

	[Fact]
	public void FormatMolesCompact_ScalesCleanlyAcrossMagnitudes() {
		Assert.Equal("0 mol", AnalyserFormatting.FormatMolesCompact(0.0));
		Assert.Equal("0 mol", AnalyserFormatting.FormatMolesCompact(double.NaN));
		Assert.Equal("<0.01 mol", AnalyserFormatting.FormatMolesCompact(0.004));
		Assert.Equal("0.42 mol", AnalyserFormatting.FormatMolesCompact(0.42));
		Assert.Equal("12.4 mol", AnalyserFormatting.FormatMolesCompact(12.4));
		Assert.Equal("500 mol", AnalyserFormatting.FormatMolesCompact(500.0));
		Assert.Equal("2.5 kmol", AnalyserFormatting.FormatMolesCompact(2500.0));
		Assert.Equal("120 kmol", AnalyserFormatting.FormatMolesCompact(120000.0));
	}

	[Fact]
	public void FormatLitresCompact_ScalesFromMillilitresToKilolitres() {
		Assert.Equal("0 L", AnalyserFormatting.FormatLitresCompact(0.0));
		Assert.Equal("<1 mL", AnalyserFormatting.FormatLitresCompact(0.0004));
		Assert.Equal("25 mL", AnalyserFormatting.FormatLitresCompact(0.025));
		Assert.Equal("0.45 L", AnalyserFormatting.FormatLitresCompact(0.45));
		Assert.Equal("9.0 L", AnalyserFormatting.FormatLitresCompact(9.0));
		Assert.Equal("240 L", AnalyserFormatting.FormatLitresCompact(240.0));
		Assert.Equal("1.5 kL", AnalyserFormatting.FormatLitresCompact(1500.0));
		Assert.Equal("120 kL", AnalyserFormatting.FormatLitresCompact(120000.0));
	}

	[Fact]
	public void FormatSpeciesPartialPressure_OmitsBaseUnitAndScalesToMegapascals() {
		Assert.Equal("0", AnalyserFormatting.FormatSpeciesPartialPressure(0.0));
		Assert.Equal("<0.01", AnalyserFormatting.FormatSpeciesPartialPressure(0.0002));
		Assert.Equal("0.45", AnalyserFormatting.FormatSpeciesPartialPressure(0.45));
		Assert.Equal("21.3", AnalyserFormatting.FormatSpeciesPartialPressure(21.3));
		Assert.Equal("250", AnalyserFormatting.FormatSpeciesPartialPressure(250.0));
		Assert.Equal("2.5M", AnalyserFormatting.FormatSpeciesPartialPressure(2500.0));
	}

	[Fact]
	public void RankTopSpecies_WaterRecyclingLiquidPipe_FormatsUnitlessRowValues() {
		var samples = new[] {
			new PipeSpeciesSample("PollutedWater", 500.0, 9.0)
		};
		var ranked = new List<RankedPipeSpecies>();

		AnalyserFormatting.RankTopSpecies(samples, 500.0, 0.0, PipeDisplayMode.LiquidVolume, ranked);
		Assert.Single(ranked);
		Assert.Equal("100%", ranked[0].PercentText);
		Assert.Equal("9.0", ranked[0].ValueText);

		AnalyserFormatting.RankTopSpecies(samples, 500.0, 0.0, PipeDisplayMode.Moles, ranked);
		Assert.Equal("500", ranked[0].ValueText);

		AnalyserFormatting.RankTopSpecies(samples, 500.0, 0.0, PipeDisplayMode.Pressure, ranked);
		Assert.Equal("0", ranked[0].ValueText);

		AnalyserFormatting.RankTopSpecies(samples, 500.0, 0.0, PipeDisplayMode.Percent, ranked);
		Assert.Equal("100", ranked[0].ValueText);
	}

	[Fact]
	public void RankTopSpecies_GasMix_FormatsUnitlessPartialPressureAndDashForLiquidMode() {
		var samples = new[] {
			new PipeSpeciesSample("Nitrogen", 80.0, 0.0),
			new PipeSpeciesSample("Oxygen", 20.0, 0.0)
		};
		var ranked = new List<RankedPipeSpecies>();

		AnalyserFormatting.RankTopSpecies(samples, 100.0, 100.0, PipeDisplayMode.Pressure, ranked);
		Assert.Equal(2, ranked.Count);
		Assert.Equal("80.0", ranked[0].ValueText);
		Assert.Equal("20.0", ranked[1].ValueText);

		AnalyserFormatting.RankTopSpecies(samples, 100.0, 100.0, PipeDisplayMode.LiquidVolume, ranked);
		Assert.Equal("-", ranked[0].ValueText);
		Assert.Equal("-", ranked[1].ValueText);
	}

	[Fact]
	public void HeroAndSecondaryReadouts_SurfaceMolesAndLitresAcrossModes() {
		// Liquid water recycling pipe at 0 kPa, 500 mol, 9.0 L:
		Assert.Equal("9.0 L", AnalyserFormatting.FormatPipeHeroValue(PipeDisplayMode.LiquidVolume, 0.0, 500.0, 9.0));
		Assert.Equal("500 mol", AnalyserFormatting.FormatPipeSecondaryValue(PipeDisplayMode.LiquidVolume, preferLiquid: true, 0.0, 500.0, 9.0));

		Assert.Equal("500 mol", AnalyserFormatting.FormatPipeHeroValue(PipeDisplayMode.Moles, 0.0, 500.0, 9.0));
		Assert.Equal("9.0 L", AnalyserFormatting.FormatPipeSecondaryValue(PipeDisplayMode.Moles, preferLiquid: true, 0.0, 500.0, 9.0));

		Assert.Equal("0.0 kPa", AnalyserFormatting.FormatPipeHeroValue(PipeDisplayMode.Percent, 0.0, 500.0, 9.0));
		Assert.Equal("9.0 L", AnalyserFormatting.FormatPipeSecondaryValue(PipeDisplayMode.Percent, preferLiquid: true, 0.0, 500.0, 9.0));

		// Gas pipe at 101.3 kPa, 42.0 mol, 0 L:
		Assert.Equal("101.3 kPa", AnalyserFormatting.FormatPipeHeroValue(PipeDisplayMode.Percent, 101.3, 42.0, 0.0));
		Assert.Equal("42.0 mol", AnalyserFormatting.FormatPipeSecondaryValue(PipeDisplayMode.Percent, preferLiquid: false, 101.3, 42.0, 0.0));

		Assert.Equal("42.0 mol", AnalyserFormatting.FormatPipeHeroValue(PipeDisplayMode.Moles, 101.3, 42.0, 0.0));
		Assert.Equal("101.3 kPa", AnalyserFormatting.FormatPipeSecondaryValue(PipeDisplayMode.Moles, preferLiquid: false, 101.3, 42.0, 0.0));
	}

	[Fact]
	public void RankAllSpecies_PreservesAllValidSpeciesOrderedByMoles() {
		var samples = new[] {
			new PipeSpeciesSample("CO2", 5.0),
			new PipeSpeciesSample("N2", 50.0),
			new PipeSpeciesSample("O2", 30.0),
			new PipeSpeciesSample("VOL", 10.0),
			new PipeSpeciesSample("POL", 5.0)
		};
		var ranked = new List<RankedPipeSpecies>();

		AnalyserFormatting.RankAllSpecies(samples, 100.0, 100.0, PipeDisplayMode.Moles, ranked);

		Assert.Equal(5, ranked.Count);
		Assert.Equal("N2", ranked[0].Name);
		Assert.Equal("O2", ranked[1].Name);
		Assert.Equal("VOL", ranked[2].Name);
		Assert.Equal("CO2", ranked[3].Name);
		Assert.Equal("POL", ranked[4].Name);
		Assert.Equal("5.0", ranked[3].ValueText);
		Assert.Equal("5.0", ranked[4].ValueText);
	}

	[Fact]
	public void ComputeSpeciesPage_ClampsPageIndexAndCalculatesStartIndex() {
		AnalyserFormatting.ComputeSpeciesPage(totalCount: 0, requestedPage: 2, out int page, out int totalPages, out int start);
		Assert.Equal(0, page);
		Assert.Equal(1, totalPages);
		Assert.Equal(0, start);

		AnalyserFormatting.ComputeSpeciesPage(totalCount: 3, requestedPage: 1, out page, out totalPages, out start);
		Assert.Equal(0, page);
		Assert.Equal(1, totalPages);
		Assert.Equal(0, start);

		AnalyserFormatting.ComputeSpeciesPage(totalCount: 5, requestedPage: 1, out page, out totalPages, out start);
		Assert.Equal(1, page);
		Assert.Equal(2, totalPages);
		Assert.Equal(3, start);

		AnalyserFormatting.ComputeSpeciesPage(totalCount: 7, requestedPage: 99, out page, out totalPages, out start);
		Assert.Equal(2, page);
		Assert.Equal(3, totalPages);
		Assert.Equal(6, start);

		AnalyserFormatting.ComputeSpeciesPage(totalCount: 7, requestedPage: -1, out page, out totalPages, out start);
		Assert.Equal(0, page);
		Assert.Equal(3, totalPages);
		Assert.Equal(0, start);
	}
}
