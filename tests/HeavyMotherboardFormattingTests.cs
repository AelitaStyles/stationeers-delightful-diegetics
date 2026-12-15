// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Boards;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class HeavyMotherboardFormattingTests {
	[Theory]
	[InlineData(0.0, "0 W")]
	[InlineData(450.4, "450 W")]
	[InlineData(1500.0, "1.50 kW")]
	[InlineData(2_500_000.0, "2.50 MW")]
	[InlineData(-10.0, "0 W")]
	public void FormatWatts_ScalesUnitsCleanly(double watts, string expected) {
		Assert.Equal(expected, HeavyMotherboardFormatting.FormatWatts(watts));
	}

	[Theory]
	[InlineData(0.0, "0:00")]
	[InlineData(-5.0, "0:00")]
	[InlineData(double.NaN, "--:--")]
	[InlineData(double.PositiveInfinity, "--:--")]
	[InlineData(9.2, "0:10")]
	[InlineData(65.0, "1:05")]
	[InlineData(600.0, "10:00")]
	public void FormatDuration_FormatsMinutesAndSeconds(double seconds, string expected) {
		Assert.Equal(expected, HeavyMotherboardFormatting.FormatDuration(seconds));
	}

	[Fact]
	public void FormatTraderRequirements_CombinesActiveTagsOnly() {
		Assert.Equal("MED  RWY 20m  O2", HeavyMotherboardFormatting.FormatTraderRequirements("med", 20, true, true));
		Assert.Equal("SMALL", HeavyMotherboardFormatting.FormatTraderRequirements("Small", 0, false, false));
		Assert.Equal("O2", HeavyMotherboardFormatting.FormatTraderRequirements("", 10, false, true));
	}

	[Fact]
	public void ClampMapZoomAndPan_StayWithinBounds() {
		Assert.Equal(0.9f, HeavyMotherboardFormatting.ClampMapZoom(0.2f));
		Assert.Equal(3.0f, HeavyMotherboardFormatting.ClampMapZoom(9.0f));
		Assert.Equal("150%", HeavyMotherboardFormatting.FormatZoomPercent(1.5f));

		var (x, y) = HeavyMotherboardFormatting.ClampMapPan(250f, -300f, 120f);
		Assert.Equal(120f, x);
		Assert.Equal(-120f, y);
	}

	[Theory]
	[InlineData(250.0, "250 m")]
	[InlineData(1450.0, "1.5 km")]
	[InlineData(double.NaN, "0 m")]
	public void FormatAltitude_FormatsMetresAndKilometres(double metres, string expected) {
		Assert.Equal(expected, HeavyMotherboardFormatting.FormatAltitude(metres));
	}

	[Fact]
	public void ProjectSpaceNode_CentresBoundsUniformly() {
		var (cx, cy) = HeavyMotherboardFormatting.ProjectSpaceNode(5f, 5f, 0f, 10f, 0f, 10f, 220f, 220f, 10f);
		Assert.InRange(cx, -0.01f, 0.01f);
		Assert.InRange(cy, -0.01f, 0.01f);

		var (rx, ry) = HeavyMotherboardFormatting.ProjectSpaceNode(10f, 10f, 0f, 10f, 0f, 10f, 220f, 220f, 10f);
		Assert.InRange(rx, 99.9f, 100.1f);
		Assert.InRange(ry, 99.9f, 100.1f);
	}

	[Fact]
	public void FormatRocketState_HumanisesAndFiltersInvalidMode() {
		Assert.Equal("On Launch Mount", HeavyMotherboardFormatting.FormatRocketState("OnLaunchMount", "Invalid"));
		Assert.Equal("On Launch Mount", HeavyMotherboardFormatting.FormatRocketState("OnLaunchMount", "None"));
		Assert.Equal("In Space / Surface Scan", HeavyMotherboardFormatting.FormatRocketState("InSpace", "SurfaceScan"));
		Assert.Equal("Idle", HeavyMotherboardFormatting.FormatRocketState("None", "None"));
	}

	[Fact]
	public void FormatNodeTypeAndCompactLogicValue_FormatCleanly() {
		Assert.Equal("Launch Pad", HeavyMotherboardFormatting.FormatNodeType("LaunchPad"));
		Assert.Equal("Low Orbit Hub", HeavyMotherboardFormatting.FormatNodeType("LowOrbitHub"));
		Assert.Equal("Low Orbit Hub", HeavyMotherboardFormatting.FormatNodeName("LowOrbitHub"));
		Assert.Equal("Mars Orbit", HeavyMotherboardFormatting.FormatNodeName("Mars Orbit"));
		Assert.Equal("Site", HeavyMotherboardFormatting.FormatNodeName(""));
		Assert.Equal("3.6 M", HeavyMotherboardFormatting.FormatCompactLogicValue(3600000));
		Assert.Equal("12.5 k", HeavyMotherboardFormatting.FormatCompactLogicValue(12500));
		Assert.Equal("42", HeavyMotherboardFormatting.FormatCompactLogicValue(42));
		Assert.Equal("22.7k / 11.3k", HeavyMotherboardFormatting.FormatFuelMoles(22681, 11340));
		Assert.Equal("0 / 500", HeavyMotherboardFormatting.FormatFuelMoles(0, 500));
	}

	[Fact]
	public void FormatDistanceAndBearing_ComputesCardinalDirections() {
		Assert.Equal("0 m", HeavyMotherboardFormatting.FormatDistanceAndBearing(0f, 0f));
		Assert.Equal("500 m N", HeavyMotherboardFormatting.FormatDistanceAndBearing(0f, 500f));
		Assert.Equal("1.5 km E", HeavyMotherboardFormatting.FormatDistanceAndBearing(1500f, 0f));
		Assert.Equal("1.4 km NE", HeavyMotherboardFormatting.FormatDistanceAndBearing(1000f, 1000f));
	}
}
