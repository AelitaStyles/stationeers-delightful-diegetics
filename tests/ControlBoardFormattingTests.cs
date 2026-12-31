// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Boards;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class ControlBoardFormattingTests {
	[Theory]
	[InlineData(0f, "0 W")]
	[InlineData(0.2f, "0 W")]
	[InlineData(-5f, "0 W")]
	[InlineData(float.NaN, "0 W")]
	[InlineData(450f, "450 W")]
	[InlineData(1250f, "1.25 kW")]
	[InlineData(12400f, "12.4 kW")]
	[InlineData(150000f, "150 kW")]
	[InlineData(1250000f, "1.25 MW")]
	public void FormatPowerWatts_UsesExpectedMetricScaling(float watts, string expected) {
		Assert.Equal(expected, ControlBoardFormatting.FormatPowerWatts(watts));
	}

	[Theory]
	[InlineData(0.0, "0.0 kPa")]
	[InlineData(0.002, "0.0 kPa")]
	[InlineData(double.NaN, "0.0 kPa")]
	[InlineData(101.325, "101.3 kPa")]
	[InlineData(2450.4, "2450 kPa")]
	public void FormatPressureKpa_FormatsCleanly(double kPa, string expected) {
		Assert.Equal(expected, ControlBoardFormatting.FormatPressureKpa(kPa));
	}

	[Theory]
	[InlineData(0.0, "-")]
	[InlineData(double.NaN, "-")]
	[InlineData(273.15, "0.0 °C")]
	[InlineData(293.15, "20.0 °C")]
	[InlineData(223.15, "-50.0 °C")]
	public void FormatCelsiusFromKelvin_ConvertsOrReturnsDash(double kelvin, string expected) {
		Assert.Equal(expected, ControlBoardFormatting.FormatCelsiusFromKelvin(kelvin));
	}

	[Theory]
	[InlineData("101", true, 101)]
	[InlineData("101.6", true, 102)]
	[InlineData(" 50 kPa ", true, 50)]
	[InlineData("-15", true, 0)]
	[InlineData("999999", true, ControlBoardFormatting.MaxAirlockTargetKpa)]
	[InlineData("", false, 0)]
	[InlineData("abc", false, 0)]
	public void TryParseTargetPressureKpa_ParsesAndClamps(string input, bool expectedOk, int expectedKpa) {
		bool ok = ControlBoardFormatting.TryParseTargetPressureKpa(input, out int actual);
		Assert.Equal(expectedOk, ok);
		if (expectedOk) {
			Assert.Equal(expectedKpa, actual);
		}
	}

	[Theory]
	[InlineData(0.0, AtmosSeverity.Critical, "VACUUM")]
	[InlineData(50.0, AtmosSeverity.Caution, "LOW")]
	[InlineData(101.3, AtmosSeverity.Nominal, "NOMINAL")]
	[InlineData(150.0, AtmosSeverity.Caution, "HIGH")]
	[InlineData(250.0, AtmosSeverity.Critical, "OVERPRESSURE")]
	public void ClassifyAirControlPressure_MatchesVanillaThresholds(double kPa, AtmosSeverity expectedSeverity, string expectedLabel) {
		AtmosSeverity actual = ControlBoardFormatting.ClassifyAirControlPressure(kPa, out string label);
		Assert.Equal(expectedSeverity, actual);
		Assert.Equal(expectedLabel, label);
	}

	[Theory]
	[InlineData(0.0, AtmosSeverity.Critical)]
	[InlineData(15.9, AtmosSeverity.Critical)]
	[InlineData(18.0, AtmosSeverity.Caution)]
	[InlineData(21.5, AtmosSeverity.Nominal)]
	public void ClassifyOxygenPartialPressure_MatchesVanillaThresholds(double o2Kpa, AtmosSeverity expected) {
		Assert.Equal(expected, ControlBoardFormatting.ClassifyOxygenPartialPressure(o2Kpa));
	}

	[Theory]
	[InlineData(0.0, AtmosSeverity.Critical)]
	[InlineData(45.0, AtmosSeverity.Caution)]
	[InlineData(100.0, AtmosSeverity.Nominal)]
	public void ClassifyAirlockPressure_MatchesVanillaThresholds(double kPa, AtmosSeverity expected) {
		Assert.Equal(expected, ControlBoardFormatting.ClassifyAirlockPressure(kPa));
	}

	[Theory]
	[InlineData(400f, 400f, ScreenAspectLayout.Square)]
	[InlineData(800f, 800f, ScreenAspectLayout.Square)]
	[InlineData(540f, 400f, ScreenAspectLayout.Wide)]
	[InlineData(800f, 400f, ScreenAspectLayout.Wide)]
	[InlineData(296f, 400f, ScreenAspectLayout.Tall)]
	[InlineData(400f, 800f, ScreenAspectLayout.Tall)]
	[InlineData(0f, 400f, ScreenAspectLayout.Square)]
	[InlineData(400f, 0f, ScreenAspectLayout.Square)]
	[InlineData(1f, 400f, ScreenAspectLayout.Square)]
	[InlineData(float.NaN, 400f, ScreenAspectLayout.Square)]
	[InlineData(float.PositiveInfinity, 400f, ScreenAspectLayout.Square)]
	public void ClassifyAspect_BucketsSquareWideTallAndInvalidSizes(
		float width,
		float height,
		ScreenAspectLayout expected
	) {
		Assert.Equal(expected, ScreenAspectClassifier.Classify(width, height));
	}

	[Theory]
	[InlineData(AirlockCrewPreset.Off, "Off")]
	[InlineData(AirlockCrewPreset.Human, "Human")]
	[InlineData(AirlockCrewPreset.Zillian, "Zillian")]
	[InlineData(AirlockCrewPreset.Droid, "Droid")]
	public void FormatCrewPresetName_ReturnsExpectedLabel(AirlockCrewPreset preset, string expected) {
		Assert.Equal(expected, ControlBoardFormatting.FormatCrewPresetName(preset));
	}

	[Fact]
	public void EvaluateAirlockHazard_OffOrExteriorSkipsBreathabilityExceptIgnition() {
		Assert.Null(ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Off, checkBreathability: true, ignited: true,
			pressureKpa: 0.0, tempKelvin: 0.0, oxygenRatio: 0.0, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));

		Assert.Null(ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Human, checkBreathability: false, ignited: false,
			pressureKpa: 0.0, tempKelvin: 0.0, oxygenRatio: 0.0, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));

		Assert.Equal("IGNITION", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Human, checkBreathability: false, ignited: true,
			pressureKpa: 80.0, tempKelvin: 900.0, oxygenRatio: 0.2, volatilesRatio: 0.2,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));
	}

	[Fact]
	public void EvaluateAirlockHazard_HumanPresetChecksBreathabilityToxinsAndTemp() {
		// Nominal 101 kPa room at 20 °C with 21% O2.
		Assert.Null(ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Human, checkBreathability: true, ignited: false,
			pressureKpa: 101.3, tempKelvin: 293.15, oxygenRatio: 0.21, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.01, toxicOtherRatio: 0.0, acidRatio: 0.0));

		// Low oxygen partial pressure (< 16 kPa).
		Assert.Equal("LOW OXYGEN", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Human, checkBreathability: true, ignited: false,
			pressureKpa: 100.0, tempKelvin: 293.15, oxygenRatio: 0.10, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));

		// Volatiles or pollutant contamination.
		Assert.Equal("TOXIC AIR", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Human, checkBreathability: true, ignited: false,
			pressureKpa: 100.0, tempKelvin: 293.15, oxygenRatio: 0.21, volatilesRatio: 0.02,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));

		// Extreme heat (> 50 °C).
		Assert.Equal("EXTREME TEMP", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Human, checkBreathability: true, ignited: false,
			pressureKpa: 100.0, tempKelvin: 340.0, oxygenRatio: 0.21, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));
	}

	[Fact]
	public void EvaluateAirlockHazard_ZillianAndDroidFollowSpeciesRules() {
		// Zillian nominal: 100 kPa N2/H2 mix at 10 °C, zero O2.
		Assert.Null(ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Zillian, checkBreathability: true, ignited: false,
			pressureKpa: 100.0, tempKelvin: 283.15, oxygenRatio: 0.0, volatilesRatio: 0.25,
			carbonDioxideRatio: 0.05, toxicOtherRatio: 0.0, acidRatio: 0.0));

		// Oxygen is toxic to Zillians.
		Assert.Equal("TOXIC AIR", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Zillian, checkBreathability: true, ignited: false,
			pressureKpa: 100.0, tempKelvin: 283.15, oxygenRatio: 0.05, volatilesRatio: 0.25,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));

		// Insufficient volatiles partial pressure for Zillians.
		Assert.Equal("LOW VOLATILES", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Zillian, checkBreathability: true, ignited: false,
			pressureKpa: 100.0, tempKelvin: 283.15, oxygenRatio: 0.0, volatilesRatio: 0.10,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));

		// Droids ignore vacuum / zero O2, but alert on corrosive acid or extreme heat (> 150 °C).
		Assert.Null(ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Droid, checkBreathability: true, ignited: false,
			pressureKpa: 0.0, tempKelvin: 0.0, oxygenRatio: 0.0, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));

		Assert.Equal("CORROSIVE GAS", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Droid, checkBreathability: true, ignited: false,
			pressureKpa: 80.0, tempKelvin: 293.15, oxygenRatio: 0.0, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.01));

		Assert.Equal("EXTREME TEMP", ControlBoardFormatting.EvaluateAirlockHazard(
			AirlockCrewPreset.Droid, checkBreathability: true, ignited: false,
			pressureKpa: 80.0, tempKelvin: 450.0, oxygenRatio: 0.0, volatilesRatio: 0.0,
			carbonDioxideRatio: 0.0, toxicOtherRatio: 0.0, acidRatio: 0.0));
	}
}
