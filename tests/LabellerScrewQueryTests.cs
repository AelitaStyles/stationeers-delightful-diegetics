// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using DelightfulDiegetics.Tools;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class LabellerScrewQueryTests {
	[Fact]
	public void BuildSortedOptions_SortsByDistanceAscendingWithNameTieBreak() {
		ScrewDeviceOption[] raw = {
			new(10L, 1, "Far Pump", "Active Vent", 18.5f),
			new(11L, 2, "Beta Sensor", "Gas Sensor", 4.0f),
			new(12L, 3, "Alpha Sensor", "Gas Sensor", 4.0f),
			new(13L, 4, "Nearest Light", "Wall Light", 1.2f)
		};

		List<ScrewDeviceOption> sorted = LabellerScrewQuery.BuildSortedOptions(raw, deduplicateByPrefab: false, canClear: true);

		Assert.Equal(5, sorted.Count);
		Assert.Equal(13L, sorted[0].ReferenceId);
		Assert.Equal(12L, sorted[1].ReferenceId);
		Assert.Equal(11L, sorted[2].ReferenceId);
		Assert.Equal(10L, sorted[3].ReferenceId);
		Assert.True(sorted[4].IsClearOption);
		Assert.Equal(0L, sorted[4].ReferenceId);
	}

	[Fact]
	public void BuildSortedOptions_DeduplicatesBatchTypeCandidatesKeepingClosestAndCurrentFlag() {
		ScrewDeviceOption[] raw = {
			new(1L, 100, "Wall Light", "Wall Light", 12.0f, isCurrent: true),
			new(2L, 100, "Wall Light", "Wall Light", 3.5f),
			new(3L, 200, "Solar Panel", "Solar Panel", 7.0f),
			new(4L, 100, "Wall Light", "Wall Light", 20.0f)
		};

		List<ScrewDeviceOption> sorted = LabellerScrewQuery.BuildSortedOptions(raw, deduplicateByPrefab: true, canClear: false);

		Assert.Equal(2, sorted.Count);
		Assert.Equal(2L, sorted[0].ReferenceId);
		Assert.Equal(3.5f, sorted[0].DistanceMetres);
		Assert.True(sorted[0].IsCurrent);
		Assert.Equal(3L, sorted[1].ReferenceId);
		Assert.False(sorted[1].IsCurrent);
	}

	[Fact]
	public void FindInitialSelectionIndex_HighlightsCurrentDeviceOrDefaultsToFirst() {
		ScrewDeviceOption[] withCurrent = {
			new(1L, 1, "Nearest", "Light", 1.0f),
			new(2L, 2, "Current", "Sensor", 12.0f, isCurrent: true),
			new(3L, 3, "Farthest", "Vent", 20.0f)
		};
		ScrewDeviceOption[] withoutCurrent = {
			new(1L, 1, "Nearest", "Light", 1.0f),
			new(2L, 2, "Other", "Sensor", 12.0f)
		};

		Assert.Equal(1, LabellerScrewQuery.FindInitialSelectionIndex(withCurrent));
		Assert.Equal(0, LabellerScrewQuery.FindInitialSelectionIndex(withoutCurrent));
		Assert.Equal(-1, LabellerScrewQuery.FindInitialSelectionIndex(System.Array.Empty<ScrewDeviceOption>()));
	}

	[Fact]
	public void BuildSortedOptions_DisambiguatesDuplicateNamesUsingPrefabName() {
		ScrewDeviceOption[] raw = {
			new(1L, 10, "Lobby", "Gas Sensor", 2.4f),
			new(2L, 20, "Lobby", "Active Vent", 3.1f),
			new(3L, 30, "Unique Pump", "Volume Pump", 5.0f)
		};

		List<ScrewDeviceOption> sorted = LabellerScrewQuery.BuildSortedOptions(raw, deduplicateByPrefab: false, canClear: false);

		Assert.Equal("Lobby (Gas Sensor)", sorted[0].DisplayName);
		Assert.Equal("Lobby (Active Vent)", sorted[1].DisplayName);
		Assert.Equal("Unique Pump", sorted[2].DisplayName);
	}

	[Fact]
	public void Filter_MatchesMultiTokenCaseInsensitiveAcrossDisplayAndPrefabNames() {
		ScrewDeviceOption[] options = {
			new(1L, 1, "North Bay", "Solar Panel", 5.0f),
			new(2L, 2, "South Bay", "Wall Light", 3.0f),
			new(3L, 3, "North Airlock", "Airlock", 8.0f)
		};

		List<ScrewDeviceOption> matches = LabellerScrewQuery.Filter(options, "north solar");

		Assert.Single(matches);
		Assert.Equal(1L, matches[0].ReferenceId);
	}

	[Theory]
	[InlineData(0.4f, "0.4m")]
	[InlineData(2.44f, "2.4m")]
	[InlineData(14.6f, "15m")]
	[InlineData(1250f, "1.3km")]
	[InlineData(float.PositiveInfinity, "")]
	public void FormatDistance_FormatsHumanScaledMetricUnits(float metres, string expected) {
		Assert.Equal(expected, LabellerScrewQuery.FormatDistance(metres));
	}
}
