// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using DelightfulDiegetics.Fabricators;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class FabricatorRecipeQueryTests {
	private static readonly FabricatorRecipeEntry[] SampleRecipes = {
		new(0, 100, "Pipe", "ItemPipe", "Pipes", true),
		new(1, 101, "Insulated Pipe", "ItemInsulatedPipe", "Pipes", false),
		new(2, 102, "Cable Coil (Heavy)", "ItemCableCoilHeavy", "Electrical", true),
		new(3, 103, "Kit (Pipe Analyser)", "ItemKitPipeAnalyser", "Atmospherics", true),
		new(4, 104, "Iron Sheets", "ItemIronSheets", "Construction", false),
	};

	[Fact]
	public void EmptyQuery_ReturnsAllSortedAlphabetically() {
		List<FabricatorRecipeEntry> results = new();
		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, string.Empty, craftableOnly: false, results);

		Assert.Equal(5, results.Count);
		Assert.Equal("Cable Coil (Heavy)", results[0].DisplayName);
		Assert.Equal("Insulated Pipe", results[1].DisplayName);
		Assert.Equal("Iron Sheets", results[2].DisplayName);
		Assert.Equal("Kit (Pipe Analyser)", results[3].DisplayName);
		Assert.Equal("Pipe", results[4].DisplayName);
	}

	[Fact]
	public void PrefixMatch_RanksAheadOfWordAndSubstringMatches() {
		List<FabricatorRecipeEntry> results = new();
		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, "pipe", craftableOnly: false, results);

		Assert.Equal(3, results.Count);
		Assert.Equal("Pipe", results[0].DisplayName);
		Assert.Equal("Insulated Pipe", results[1].DisplayName);
		Assert.Equal("Kit (Pipe Analyser)", results[2].DisplayName);
	}

	[Fact]
	public void MultiTokenQuery_RequiresAllTokens() {
		List<FabricatorRecipeEntry> results = new();
		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, "heavy cable", craftableOnly: false, results);

		Assert.Single(results);
		Assert.Equal("Cable Coil (Heavy)", results[0].DisplayName);
	}

	[Fact]
	public void CraftableOnly_ExcludesMissingReagentRecipes() {
		List<FabricatorRecipeEntry> results = new();
		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, "pipe", craftableOnly: true, results);

		Assert.Equal(2, results.Count);
		Assert.All(results, r => Assert.True(r.Craftable));
	}

	[Fact]
	public void CategoryMatch_FindsMatchingRecipes() {
		List<FabricatorRecipeEntry> results = new();
		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, "electrical", craftableOnly: false, results);

		Assert.Single(results);
		Assert.Equal("Cable Coil (Heavy)", results[0].DisplayName);
	}

	[Theory]
	[InlineData(0.0, "g", "0g")]
	[InlineData(0.5, "g", "0.5g")]
	[InlineData(12.0, "g", "12g")]
	[InlineData(1250.0, "g", "1.25kg")]
	[InlineData(15400.0, "g", "15.4kg")]
	public void FormatAmount_ScalesMetricUnits(double amount, string unit, string expected) {
		Assert.Equal(expected, FabricatorRecipeQuery.FormatAmount(amount, unit));
	}

	[Theory]
	[InlineData(0f, "<1s")]
	[InlineData(3.2f, "4s")]
	[InlineData(60f, "1m")]
	[InlineData(75f, "1m 15s")]
	public void FormatDuration_FormatsCleanly(float seconds, string expected) {
		Assert.Equal(expected, FabricatorRecipeQuery.FormatDuration(seconds));
	}

	[Fact]
	public void FormatLoadedSummary_TruncatesWithOverflowCount() {
		FabricatorReagentLine[] loaded = {
			new("Iron", "Fe", 120, 0),
			new("Copper", "Cu", 40, 0),
			new("Gold", "Au", 15, 0),
			new("Steel", "St", 50, 0),
		};

		Assert.Equal("Fe 120g, Cu 40g, Au 15g (+1)", FabricatorRecipeQuery.FormatLoadedSummary(loaded, 3));
		Assert.Equal("Empty", FabricatorRecipeQuery.FormatLoadedSummary(Array.Empty<FabricatorReagentLine>()));
	}

	[Fact]
	public void ReagentLine_IsSatisfiedWithinTolerance() {
		FabricatorReagentLine met = new("Iron", "Fe", 10.0, 10.0);
		FabricatorReagentLine shortByOne = new("Iron", "Fe", 9.0, 10.0);

		Assert.True(met.IsSatisfied);
		Assert.False(shortByOne.IsSatisfied);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   \t  ")]
	[InlineData("---_")]
	public void NullWhitespaceOrSeparatorQuery_ReturnsAllAlphabetically(string query) {
		List<FabricatorRecipeEntry> results = new() { SampleRecipes[0] };
		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, query, craftableOnly: false, results);

		Assert.Equal(5, results.Count);
		Assert.Equal("Cable Coil (Heavy)", results[0].DisplayName);
		Assert.Equal("Pipe", results[4].DisplayName);
	}

	[Fact]
	public void FilterAndRank_HandlesNullAndEmptyInputs() {
		Assert.Throws<ArgumentNullException>(() =>
			FabricatorRecipeQuery.FilterAndRank(SampleRecipes, "pipe", false, null));

		List<FabricatorRecipeEntry> results = new() { SampleRecipes[0] };
		FabricatorRecipeQuery.FilterAndRank(null, "pipe", false, results);
		Assert.Empty(results);

		results.Add(SampleRecipes[0]);
		FabricatorRecipeQuery.FilterAndRank(Array.Empty<FabricatorRecipeEntry>(), "pipe", false, results);
		Assert.Empty(results);
	}

	[Fact]
	public void CaseInsensitiveAndPrefabNameFallback_MatchesAndRanksBelowDisplayName() {
		List<FabricatorRecipeEntry> results = new();
		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, "PiPe", craftableOnly: false, results);
		Assert.Equal(3, results.Count);
		Assert.Equal("Pipe", results[0].DisplayName);

		FabricatorRecipeQuery.FilterAndRank(SampleRecipes, "ItemIronSheets", craftableOnly: false, results);
		Assert.Single(results);
		Assert.Equal("Iron Sheets", results[0].DisplayName);

		FabricatorRecipeEntry[] mixed = {
			new(0, 200, "Zeta Part", "ItemAlphaWidget", "Misc", true),
			new(1, 201, "Alpha Component", "ItemBetaPart", "Misc", true),
		};
		FabricatorRecipeQuery.FilterAndRank(mixed, "alpha", craftableOnly: false, results);
		Assert.Equal(2, results.Count);
		Assert.Equal("Alpha Component", results[0].DisplayName);
		Assert.Equal("Zeta Part", results[1].DisplayName);
	}

	[Fact]
	public void TieBreaking_BreaksIdenticalDisplayNamesByIndex() {
		FabricatorRecipeEntry[] duplicates = {
			new(7, 301, "Sensor", "ItemSensorB", "Sensors", true),
			new(2, 300, "Sensor", "ItemSensorA", "Sensors", true),
		};

		List<FabricatorRecipeEntry> results = new();
		FabricatorRecipeQuery.FilterAndRank(duplicates, string.Empty, craftableOnly: false, results);
		Assert.Equal(2, results[0].Index);
		Assert.Equal(7, results[1].Index);

		FabricatorRecipeQuery.FilterAndRank(duplicates, "sensor", craftableOnly: false, results);
		Assert.Equal(2, results[0].Index);
		Assert.Equal(7, results[1].Index);
	}

	[Theory]
	[InlineData(float.NaN, "<1s")]
	[InlineData(float.PositiveInfinity, "<1s")]
	[InlineData(float.NegativeInfinity, "<1s")]
	[InlineData(-5f, "<1s")]
	[InlineData(0.04f, "<1s")]
	[InlineData(0.1f, "1s")]
	public void FormatDuration_HandlesEdgeValues(float seconds, string expected) {
		Assert.Equal(expected, FabricatorRecipeQuery.FormatDuration(seconds));
	}

	[Theory]
	[InlineData(double.NaN, "g", "0g")]
	[InlineData(double.PositiveInfinity, "g", "0g")]
	[InlineData(-10.0, "g", "0g")]
	[InlineData(5.0, "", "5g")]
	[InlineData(1500.0, "ml", "1500ml")]
	public void FormatAmount_HandlesEdgeValues(double amount, string unit, string expected) {
		Assert.Equal(expected, FabricatorRecipeQuery.FormatAmount(amount, unit));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-3)]
	public void FormatLoadedSummary_ClampsNonPositiveMaxItems(int maxItems) {
		FabricatorReagentLine[] loaded = {
			new("Iron", "Fe", 120, 0),
			new("Copper", "Cu", 40, 0),
		};

		Assert.Equal("Fe 120g (+1)", FabricatorRecipeQuery.FormatLoadedSummary(loaded, maxItems));
		Assert.Equal("Empty", FabricatorRecipeQuery.FormatLoadedSummary(null, maxItems));
	}

	[Fact]
	public void PrintQuantity_CyclesExpectedPresetsWithAsciiLabels() {
		int index = FabricatorPrintQuantity.DefaultIndex;
		Assert.Equal(0, FabricatorPrintQuantity.GetCount(index));
		Assert.Equal("INF", FabricatorPrintQuantity.GetLabel(index));

		string[] expectedLabels = { "x1", "x2", "x3", "x4", "x5", "x10", "x20", "x50", "INF" };
		int[] expectedCounts = { 1, 2, 3, 4, 5, 10, 20, 50, 0 };

		for (int i = 0; i < expectedLabels.Length; i++) {
			index = FabricatorPrintQuantity.NextIndex(index);
			string label = FabricatorPrintQuantity.GetLabel(index);
			Assert.Equal(expectedLabels[i], label);
			Assert.Equal(expectedCounts[i], FabricatorPrintQuantity.GetCount(index));
			Assert.DoesNotContain('\u221E', label);
		}
	}
}
