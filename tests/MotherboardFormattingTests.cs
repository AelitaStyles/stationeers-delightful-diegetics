// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using DelightfulDiegetics.Boards;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class MotherboardFormattingTests {
	private static readonly SorterOptionEntry[] SampleOptions = [
		new(0, "*Ore*", isCategory: true),
		new(1, "*Ingot*", isCategory: true),
		new(2, "Iron Ore", isCategory: false),
		new(3, "Iron Ingot", isCategory: false),
		new(4, "Copper Ore", isCategory: false),
		new(5, "Ore Scanner", isCategory: false),
		new(6, "Steel Frames", isCategory: false)
	];

	[Fact]
	public void FilterSorterOptions_RanksExactPrefixWordSubstring() {
		List<int> results = new();
		MotherboardFormatting.FilterSorterOptions(SampleOptions, "ore", SorterFilterScope.All, results);

		// "*Ore*" is exact (rank 0), "Ore Scanner" is prefix (rank 1), "Copper Ore" & "Iron Ore" are word-boundary (rank 2).
		Assert.Equal([0, 5, 4, 2], results);
	}

	[Fact]
	public void FilterSorterOptions_MultiTokenAndScopeFiltering() {
		List<int> results = new();
		MotherboardFormatting.FilterSorterOptions(SampleOptions, "iron ore", SorterFilterScope.Items, results);
		Assert.Equal([2], results);

		MotherboardFormatting.FilterSorterOptions(SampleOptions, string.Empty, SorterFilterScope.Categories, results);
		Assert.Equal([0, 1], results);
	}

	[Fact]
	public void FilterSorterOptions_EmptyQueryOrdersCategoriesBeforeItems() {
		SorterOptionEntry[] mixed = [
			new(10, "Iron Ore", isCategory: false),
			new(11, "*Ore*", isCategory: true),
			new(12, "Steel Frames", isCategory: false),
			new(13, "*Ingot*", isCategory: true)
		];
		List<int> results = new();
		MotherboardFormatting.FilterSorterOptions(mixed, string.Empty, SorterFilterScope.All, results);
		Assert.Equal([11, 13, 10, 12], results);
	}

	[Fact]
	public void FormatFilterLabel_StripsCategoryAsterisks() {
		Assert.Equal("Ore", MotherboardFormatting.FormatFilterLabel("*Ore*", isCategory: true));
		Assert.Equal("Iron Ore", MotherboardFormatting.FormatFilterLabel("Iron Ore", isCategory: false));
		Assert.Equal("-", MotherboardFormatting.FormatFilterLabel("", isCategory: false));
	}

	[Fact]
	public void FormatSorterMode_HandlesKnownAndUnknownModes() {
		Assert.Equal("SPLIT", MotherboardFormatting.FormatSorterMode(0));
		Assert.Equal("FILTER", MotherboardFormatting.FormatSorterMode(1));
		Assert.Equal("LOGIC", MotherboardFormatting.FormatSorterMode(2));
		Assert.Equal("UNKNOWN", MotherboardFormatting.FormatSorterMode(99));
	}

	[Fact]
	public void TryParseNumericInput_HandlesDecimalsAndInvalidInput() {
		Assert.True(MotherboardFormatting.TryParseNumericInput("293.15", out double v1));
		Assert.Equal(293.15, v1, 3);
		Assert.True(MotherboardFormatting.TryParseNumericInput(" -42,5 ", out double v2));
		Assert.Equal(-42.5, v2, 3);
		Assert.False(MotherboardFormatting.TryParseNumericInput("abc", out _));
		Assert.False(MotherboardFormatting.TryParseNumericInput("NaN", out _));
	}

	[Fact]
	public void FormatStateCounts_FormatsCleanly() {
		Assert.Equal("2C / 1A", MotherboardFormatting.FormatStateCounts(2, 1));
		Assert.Equal("0C / 0A", MotherboardFormatting.FormatStateCounts(-1, 0));
	}
}
