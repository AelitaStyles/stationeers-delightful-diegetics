// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using DelightfulDiegetics.Analysers;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class AnalyserFormattingTests {
	[Fact]
	public void RankTopSpecies_TruncatesToTopThreeOrderedByMoles() {
		var samples = new[] {
			new PipeSpeciesSample("CO2", 5.0),
			new PipeSpeciesSample("N2", 78.0),
			new PipeSpeciesSample("O2", 21.0),
			new PipeSpeciesSample("VOL", 1.0),
			new PipeSpeciesSample("POL", 0.5)
		};
		var ranked = new List<RankedPipeSpecies>();

		AnalyserFormatting.RankTopSpecies(samples, 105.5, ranked);

		Assert.Equal(3, ranked.Count);
		Assert.Equal("N2", ranked[0].Name);
		Assert.Equal("O2", ranked[1].Name);
		Assert.Equal("CO2", ranked[2].Name);
		Assert.Equal("74%", ranked[0].PercentText);
		Assert.Equal("20%", ranked[1].PercentText);
		Assert.Equal("4.7%", ranked[2].PercentText);
	}

	[Fact]
	public void RankTopSpecies_TiesBreakAlphabetically() {
		var samples = new[] {
			new PipeSpeciesSample("O2", 50.0),
			new PipeSpeciesSample("N2", 50.0)
		};
		var ranked = new List<RankedPipeSpecies>();

		AnalyserFormatting.RankTopSpecies(samples, 100.0, ranked);

		Assert.Equal(2, ranked.Count);
		Assert.Equal("N2", ranked[0].Name);
		Assert.Equal("O2", ranked[1].Name);
	}

	[Fact]
	public void RankTopSpecies_VacuumProducesEmptyList() {
		var samples = new[] { new PipeSpeciesSample("O2", 0.0) };
		var ranked = new List<RankedPipeSpecies>();

		AnalyserFormatting.RankTopSpecies(samples, 0.0, ranked);

		Assert.Empty(ranked);
	}

	[Fact]
	public void ClassifyPipeStatus_RespectsFaultPrecedence() {
		Assert.Equal(PipeAnalyserStatus.Off, AnalyserFormatting.ClassifyPipeStatus(false, true, true, true, true, true, 10));
		Assert.Equal(PipeAnalyserStatus.NoPower, AnalyserFormatting.ClassifyPipeStatus(true, false, true, true, true, true, 10));
		Assert.Equal(PipeAnalyserStatus.Error, AnalyserFormatting.ClassifyPipeStatus(true, true, true, true, true, true, 10));
		Assert.Equal(PipeAnalyserStatus.Burst, AnalyserFormatting.ClassifyPipeStatus(true, true, false, true, true, true, 10));
		Assert.Equal(PipeAnalyserStatus.Ignited, AnalyserFormatting.ClassifyPipeStatus(true, true, false, false, true, true, 10));
		Assert.Equal(PipeAnalyserStatus.Vacuum, AnalyserFormatting.ClassifyPipeStatus(true, true, false, false, false, true, 0));
		Assert.Equal(PipeAnalyserStatus.Normal, AnalyserFormatting.ClassifyPipeStatus(true, true, false, false, false, true, 12.5));
	}

	[Fact]
	public void ClassifyCableStatus_DetectsDisconnectedIdleNormalAndOverload() {
		Assert.Equal(CableAnalyserStatus.NoCable, AnalyserFormatting.ClassifyCableStatus(false, 0, 0, 0));
		Assert.Equal(CableAnalyserStatus.Idle, AnalyserFormatting.ClassifyCableStatus(true, 0, 0, 0));
		Assert.Equal(CableAnalyserStatus.Normal, AnalyserFormatting.ClassifyCableStatus(true, 1200, 1200, 5000));
		Assert.Equal(CableAnalyserStatus.Overload, AnalyserFormatting.ClassifyCableStatus(true, 5000, 6200, 5000));
	}

	[Fact]
	public void ComputeCableLoadRatio_ClampsToUnitRange() {
		Assert.Equal(0f, AnalyserFormatting.ComputeCableLoadRatio(0f, 0f, 5000f));
		Assert.Equal(0.5f, AnalyserFormatting.ComputeCableLoadRatio(2500f, 2500f, 5000f), 3);
		Assert.Equal(1f, AnalyserFormatting.ComputeCableLoadRatio(5000f, 8000f, 5000f));
		Assert.Equal(1f, AnalyserFormatting.ComputeCableLoadRatio(0f, 200f, 0f));
	}

	[Fact]
	public void FormatPipePressure_ScalesToMegapascalsAbove1000Kpa() {
		Assert.Equal("101.3 kPa", AnalyserFormatting.FormatPipePressure(101.325));
		Assert.Equal("2.5 MPa", AnalyserFormatting.FormatPipePressure(2500.0));
		Assert.Equal("120 MPa", AnalyserFormatting.FormatPipePressure(120000.0));
	}
}
