// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Cartridges;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class CartridgeFormattingTests {
	[Theory]
	[InlineData('5', "", 0, true)]
	[InlineData('-', "", 0, true)]
	[InlineData('-', "12", 1, false)]
	[InlineData('-', "-12", 0, false)]
	[InlineData('.', "12", 2, true)]
	[InlineData('.', "12.3", 4, false)]
	[InlineData('a', "12", 2, false)]
	public void IsValidNumericChar_ValidatesDigitsSignAndDecimal(char c, string buffer, int index, bool expected) {
		Assert.Equal(expected, CartridgeFormatting.IsValidNumericChar(c, buffer, index));
	}

	[Theory]
	[InlineData("Airlock", "Console", 32, false, "Airlock")]
	[InlineData("", "Console", 32, false, "Console")]
	[InlineData("<color=red>Alert</color>", "Console", 32, false, "Alert")]
	[InlineData("<color=red>Alert</color>", "Sign", 128, true, "<color=red>Alert</color>")]
	[InlineData("1234567890", "Console", 5, false, "12345")]
	public void SanitiseLabellerName_AppliesVanillaRules(string raw, string fallback, int maxLen, bool allowRich, string expected) {
		Assert.Equal(expected, CartridgeFormatting.SanitiseLabellerName(raw, fallback, maxLen, allowRich));
	}

	[Theory]
	[InlineData(0f, AtmosSeverity.Nominal, 0f)]
	[InlineData(0.004f, AtmosSeverity.Nominal, 20f)]
	[InlineData(0.010f, AtmosSeverity.Caution, 50f)]
	[InlineData(0.020f, AtmosSeverity.Critical, 100f)]
	public void ClassifyPipeLiquidStress_MatchesAtmosAnalyserThresholds(float ratio, AtmosSeverity expectedSev, float expectedPct) {
		AtmosSeverity actual = CartridgeFormatting.ClassifyPipeLiquidStress(ratio, out float pct);
		Assert.Equal(expectedSev, actual);
		Assert.Equal(expectedPct, pct, precision: 1);
	}

	[Theory]
	[InlineData(-1f, "?")]
	[InlineData(float.NaN, "?")]
	[InlineData(42.4f, "42 m")]
	[InlineData(1260f, "1.3 km")]
	[InlineData(145000f, "145 km")]
	public void FormatDistanceMetres_FormatsCleanly(float metres, string expected) {
		Assert.Equal(expected, CartridgeFormatting.FormatDistanceMetres(metres));
	}

	[Theory]
	[InlineData(0.0, "0")]
	[InlineData(101.0001, "101")]
	[InlineData(20.5, "20.5")]
	[InlineData(3.14159, "3.142")]
	[InlineData(double.NaN, "NaN")]
	public void FormatLogicValue_RoundsAndTrimsTrailingZeroes(double value, string expected) {
		Assert.Equal(expected, CartridgeFormatting.FormatLogicValue(value));
	}

	[Fact]
	public void AggregateDetectedOres_OrdersByDescendingCountAndCapsEntries() {
		int[] voxels = { 0, 2, 3, 2, 5, 3, 3, 4, 6, 7, 8, 9, 2, 2 };
		var result = CartridgeFormatting.AggregateDetectedOres(voxels, maxEntries: 3);

		Assert.Equal(3, result.Count);
		Assert.Equal((2, 4), result[0]);
		Assert.Equal((3, 3), result[1]);
		Assert.Equal((4, 1), result[2]);
	}

	[Theory]
	[InlineData("CarbonDioxide", "Carbon Dioxide")]
	[InlineData("NitrousOxide", "Nitrous Oxide")]
	[InlineData("Methane", "Volatiles")]
	[InlineData("LiquidMethane", "Liquid Volatiles")]
	[InlineData("PollutedWater", "Polluted Water")]
	[InlineData("Oxygen", "Oxygen")]
	public void FormatGasLabel_SpacesAndRenamesCleanly(string raw, string expected) {
		Assert.Equal(expected, CartridgeFormatting.FormatGasLabel(raw));
	}

	[Theory]
	[InlineData(1u, false)]       // Oxygen
	[InlineData(2u, false)]       // Nitrogen
	[InlineData(4u, false)]       // CarbonDioxide
	[InlineData(8u, true)]        // Methane (Volatiles)
	[InlineData(0x200u, true)]    // LiquidMethane
	[InlineData(0x4000u, true)]   // Hydrogen
	[InlineData(0x20000u, true)]  // Hydrazine
	public void IsFlammableGasType_IdentifiesCombustibleGases(uint flag, bool expected) {
		Assert.Equal(expected, CartridgeFormatting.IsFlammableGasType(flag));
	}

	[Theory]
	[InlineData(293.65f, false, "20.5\u00B0C")]
	[InlineData(293.65f, true, "293.6 K")]
	[InlineData(0f, false, "-")]
	public void FormatTemperature_ConvertsUnitsCleanly(float kelvin, bool useKelvin, string expected) {
		Assert.Equal(expected, CartridgeFormatting.FormatTemperature(kelvin, useKelvin));
	}

	[Theory]
	[InlineData(0.25f, "250 Pa")]
	[InlineData(23.9f, "23.9 kPa")]
	[InlineData(101.3f, "101 kPa")]
	[InlineData(2500f, "2.50 MPa")]
	public void FormatPartialPressureKpa_ScalesUnits(float kpa, string expected) {
		Assert.Equal(expected, CartridgeFormatting.FormatPartialPressureKpa(kpa));
	}

	[Fact]
	public void ParseDeepMinerLines_StripsTagsAndSplitsNameAndValue() {
		System.Collections.Generic.List<(string Name, string Value)> parsed = new();
		CartridgeFormatting.ParseDeepMinerLines("<color=yellow>Iron:</color> 45%\nCopper 30%\n<color=grey>Silicon</color>", parsed);

		Assert.Equal(3, parsed.Count);
		Assert.Equal(("Iron", "45%"), parsed[0]);
		Assert.Equal(("Copper", "30%"), parsed[1]);
		Assert.Equal(("Silicon", string.Empty), parsed[2]);
	}

	[Fact]
	public void ComputeVirtualListWindow_HandlesEmptyAndSmallLists() {
		CartridgeFormatting.ComputeVirtualListWindow(0f, 200f, 0, 24f, 4f, 1, out int firstEmpty, out int countEmpty, out float heightEmpty);
		Assert.Equal(0, firstEmpty);
		Assert.Equal(0, countEmpty);
		Assert.Equal(0f, heightEmpty);

		CartridgeFormatting.ComputeVirtualListWindow(0f, 200f, 3, 24f, 4f, 1, out int firstSmall, out int countSmall, out float heightSmall);
		Assert.Equal(0, firstSmall);
		Assert.Equal(3, countSmall);
		Assert.Equal(80f, heightSmall);
	}

	[Fact]
	public void ComputeVirtualListWindow_SlicesLargeListsAtTopMiddleAndBottom() {
		CartridgeFormatting.ComputeVirtualListWindow(0f, 200f, 300, 24f, 4f, 1, out int firstTop, out int countTop, out float totalHeight);
		Assert.Equal(0, firstTop);
		Assert.Equal(9, countTop);
		Assert.Equal(8396f, totalHeight);

		CartridgeFormatting.ComputeVirtualListWindow(2800f, 200f, 300, 24f, 4f, 1, out int firstMid, out int countMid, out _);
		Assert.Equal(99, firstMid);
		Assert.Equal(10, countMid);

		CartridgeFormatting.ComputeVirtualListWindow(8200f, 200f, 300, 24f, 4f, 1, out int firstEnd, out int countEnd, out _);
		Assert.Equal(291, firstEnd);
		Assert.Equal(9, countEnd);
	}

	[Fact]
	public void ComputeVirtualListWindow_ClampsNegativeScrollAndZeroViewport() {
		CartridgeFormatting.ComputeVirtualListWindow(-50f, 0f, 100, 24f, 4f, 1, out int first, out int count, out _);
		Assert.Equal(0, first);
		Assert.InRange(count, 8, 12);
	}
}
