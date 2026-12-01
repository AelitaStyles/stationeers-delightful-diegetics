// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class CardiacBpmModelTests {
	[Theory]
	[InlineData(false, 68.5f)]
	[InlineData(true, 48.0f)]
	public void GetRestingBpm_ReturnsExpectedSpeciesBaseline(bool isZrilian, float expected) {
		Assert.Equal(expected, CardiacBpmModel.GetRestingBpm(isZrilian), precision: 3);
	}

	[Fact]
	public void ComputeOrganicTargetBpm_DeadOrFatalDamage_ReturnsZero() {
		OrganicBpmInputs dead = OrganicBpmInputs.CreateHealthyBaseline();
		dead.IsDead = true;
		Assert.Equal(0f, CardiacBpmModel.ComputeOrganicTargetBpm(in dead));

		OrganicBpmInputs fatal = OrganicBpmInputs.CreateHealthyBaseline();
		fatal.PeakOrganDamageRatio = 0.999f;
		Assert.Equal(0f, CardiacBpmModel.ComputeOrganicTargetBpm(in fatal));
	}

	[Theory]
	[InlineData(false, 66.9f, 70.1f)]
	[InlineData(true, 46.4f, 49.6f)]
	public void ComputeOrganicTargetBpm_HealthyBaseline_StaysWithinSinusoidalRestingBand(
		bool isZrilian,
		float minExpected,
		float maxExpected
	) {
		for (int i = 0; i < 40; i++) {
			OrganicBpmInputs input = OrganicBpmInputs.CreateHealthyBaseline(isZrilian);
			input.UnscaledTime = i * 0.25f;
			float bpm = CardiacBpmModel.ComputeOrganicTargetBpm(in input);
			Assert.InRange(bpm, minExpected, maxExpected);
		}
	}

	[Fact]
	public void ComputeOrganicTargetBpm_HumanMildColdShivers_SevereColdDropsToBradycardia() {
		OrganicBpmInputs baseline = OrganicBpmInputs.CreateHealthyBaseline(isZrilian: false);
		float restBpm = CardiacBpmModel.ComputeOrganicTargetBpm(in baseline);

		OrganicBpmInputs mildCold = baseline;
		mildCold.TemperatureC = 2f; // < 8 °C triggers shivering (+14 BPM)
		float mildColdBpm = CardiacBpmModel.ComputeOrganicTargetBpm(in mildCold);
		Assert.True(mildColdBpm > restBpm + 10f);

		OrganicBpmInputs severeCold = baseline;
		severeCold.TemperatureC = -25f; // < -10 °C triggers hypothermic bradycardia (-24 BPM, clamped 42..135)
		float severeColdBpm = CardiacBpmModel.ComputeOrganicTargetBpm(in severeCold);
		Assert.True(severeColdBpm < restBpm - 15f);
		Assert.InRange(severeColdBpm, 42f, 135f);
	}

	[Fact]
	public void ComputeOrganicTargetBpm_ZrilianEntersEctothermicTorporInCold() {
		OrganicBpmInputs baseline = OrganicBpmInputs.CreateHealthyBaseline(isZrilian: true);
		float restBpm = CardiacBpmModel.ComputeOrganicTargetBpm(in baseline);

		OrganicBpmInputs mildCold = baseline;
		mildCold.TemperatureC = -5f; // < -2 °C enters mild torpor (-14 BPM)
		float mildColdBpm = CardiacBpmModel.ComputeOrganicTargetBpm(in mildCold);
		Assert.True(mildColdBpm < restBpm - 10f);
		Assert.InRange(mildColdBpm, 18f, 118f);

		OrganicBpmInputs deepCold = baseline;
		deepCold.TemperatureC = -30f; // < -16 °C enters deep torpor (-28 BPM, clamped at 18 BPM floor)
		float deepColdBpm = CardiacBpmModel.ComputeOrganicTargetBpm(in deepCold);
		Assert.InRange(deepColdBpm, 18f, mildColdBpm);
	}

	[Theory]
	[InlineData(false, false, 184f)]
	[InlineData(false, true, 135f)]
	[InlineData(true, false, 158f)]
	[InlineData(true, true, 118f)]
	public void ComputeOrganicTargetBpm_ExtremeStress_ClampsAtSpeciesCeiling(
		bool isZrilian,
		bool hypothermic,
		float expectedCeiling
	) {
		OrganicBpmInputs extreme = OrganicBpmInputs.CreateHealthyBaseline(isZrilian);
		extreme.Speed = 12f;
		extreme.Exertion = 1f;
		extreme.Stress = 1f;
		extreme.GForce = 6f;
		extreme.PeakOrganDamageRatio = 0.9f;
		extreme.AcuteHitBoost = 1f;
		extreme.ToxicDamage = 60f;
		extreme.StunDamage = 60f;
		extreme.RadiationDamage = 60f;
		extreme.HydrationRatio = 0f;
		extreme.Breathlessness = 1f;
		extreme.OxygenQuality = 0f;
		extreme.OxygenOrPressureCritical = true;
		extreme.LeakCritical = true;
		extreme.AirTankLow = true;
		extreme.TemperatureC = hypothermic ? -40f : 150f;

		float bpm = CardiacBpmModel.ComputeOrganicTargetBpm(in extreme);
		Assert.Equal(expectedCeiling, bpm, precision: 3);
	}

	[Fact]
	public void ComputeOrganicTargetBpm_StatusFlagsElevateOrSuppressBpmAsExpected() {
		OrganicBpmInputs baseline = OrganicBpmInputs.CreateHealthyBaseline();
		float rest = CardiacBpmModel.ComputeOrganicTargetBpm(in baseline);

		OrganicBpmInputs toxWarn = baseline;
		toxWarn.ToxinsWarning = true;
		OrganicBpmInputs toxCrit = baseline;
		toxCrit.ToxinsCritical = true;
		Assert.True(CardiacBpmModel.ComputeOrganicTargetBpm(in toxCrit) > CardiacBpmModel.ComputeOrganicTargetBpm(in toxWarn));
		Assert.True(CardiacBpmModel.ComputeOrganicTargetBpm(in toxWarn) > rest);

		OrganicBpmInputs o2Warn = baseline;
		o2Warn.OxygenOrPressureWarning = true;
		OrganicBpmInputs leakWarn = baseline;
		leakWarn.LeakWarning = true;
		Assert.True(CardiacBpmModel.ComputeOrganicTargetBpm(in o2Warn) > CardiacBpmModel.ComputeOrganicTargetBpm(in leakWarn));

		OrganicBpmInputs hotWarn = baseline;
		hotWarn.TemperatureHighWarning = true;
		OrganicBpmInputs hotCrit = baseline;
		hotCrit.TemperatureHighCritical = true;
		Assert.True(CardiacBpmModel.ComputeOrganicTargetBpm(in hotCrit) > CardiacBpmModel.ComputeOrganicTargetBpm(in hotWarn));

		OrganicBpmInputs coldWarn = baseline;
		coldWarn.TemperatureLowWarning = true;
		OrganicBpmInputs coldCrit = baseline;
		coldCrit.TemperatureLowCritical = true;
		Assert.True(CardiacBpmModel.ComputeOrganicTargetBpm(in coldWarn) > rest);
		Assert.True(CardiacBpmModel.ComputeOrganicTargetBpm(in coldCrit) < rest);
	}

	[Fact]
	public void StepBpm_AsymmetricSlewRates_RisesFasterThanRecovers_AndFlatlinesFastest() {
		float dt = 0.5f;
		float rising = CardiacBpmModel.StepBpm(70f, 140f, dt, flatline: false);
		float recovering = CardiacBpmModel.StepBpm(140f, 70f, dt, flatline: false);
		float flatlining = CardiacBpmModel.StepBpm(140f, 0f, dt, flatline: true);

		Assert.Equal(70f + 42f * dt, rising, precision: 3);
		Assert.Equal(140f - 14f * dt, recovering, precision: 3);
		Assert.Equal(140f - 120f * dt, flatlining, precision: 3);
	}

	[Fact]
	public void StepBpm_ConvergesExactlyToTargetWithoutOvershoot() {
		float bpm = 68.5f;
		for (int i = 0; i < 60; i++) {
			bpm = CardiacBpmModel.StepBpm(bpm, 160f, 0.1f, flatline: false);
		}
		Assert.Equal(160f, bpm, precision: 3);

		for (int i = 0; i < 100; i++) {
			bpm = CardiacBpmModel.StepBpm(bpm, 68.5f, 0.1f, flatline: false);
		}
		Assert.Equal(68.5f, bpm, precision: 3);

		for (int i = 0; i < 20; i++) {
			bpm = CardiacBpmModel.StepBpm(bpm, 0f, 0.1f, flatline: true);
		}
		Assert.Equal(0f, bpm, precision: 3);
	}
}
