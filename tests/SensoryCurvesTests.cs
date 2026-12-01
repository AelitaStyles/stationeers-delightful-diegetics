// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Sensory;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class SensoryCurvesTests {
	[Fact]
	public void SmoothSymptom_UsesAsymmetricOnsetAndRecoveryRates_AndConverges() {
		float dt = 0.25f;
		float onset = SensoryCurves.SmoothSymptom(0.2f, 1.0f, dt, onsetRate: 0.45f, recoverRate: 0.14f);
		float recover = SensoryCurves.SmoothSymptom(0.8f, 0.0f, dt, onsetRate: 0.45f, recoverRate: 0.14f);

		Assert.Equal(0.2f + 0.45f * dt, onset, precision: 4);
		Assert.Equal(0.8f - 0.14f * dt, recover, precision: 4);

		// Overshoot guard
		float snapped = SensoryCurves.SmoothSymptom(0.95f, 1.0f, 1.0f, onsetRate: 0.45f, recoverRate: 0.14f);
		Assert.Equal(1.0f, snapped, precision: 4);
	}

	[Fact]
	public void ComputeHypoxiaTarget_RampsMonotonicallyAsOxygenDrops_AndZeroesWhenDead() {
		Assert.Equal(0f, SensoryCurves.ComputeHypoxiaTarget(isDead: false, oxygenQuality: 0.90f, lungDamageRatio: 0f, oxygenDamage: 0f), precision: 4);
		Assert.Equal(0f, SensoryCurves.ComputeHypoxiaTarget(isDead: false, oxygenQuality: 0.75f, lungDamageRatio: 0f, oxygenDamage: 0f), precision: 4);

		float mild = SensoryCurves.ComputeHypoxiaTarget(isDead: false, oxygenQuality: 0.50f, lungDamageRatio: 0f, oxygenDamage: 0f);
		float severe = SensoryCurves.ComputeHypoxiaTarget(isDead: false, oxygenQuality: 0.20f, lungDamageRatio: 0f, oxygenDamage: 0f);
		float critical = SensoryCurves.ComputeHypoxiaTarget(isDead: false, oxygenQuality: 0.05f, lungDamageRatio: 0f, oxygenDamage: 0f);

		Assert.True(mild > 0f && mild < severe && severe < critical);
		Assert.Equal(1f, critical, precision: 4);
		Assert.Equal(0f, SensoryCurves.ComputeHypoxiaTarget(isDead: true, oxygenQuality: 0f, lungDamageRatio: 1f, oxygenDamage: 100f));
	}

	[Fact]
	public void ComputeThermalTargets_SpeciesBandsAndBurnSpikeFloor() {
		// Human comfort at 20 °C
		SensoryCurves.ComputeThermalTargets(isDead: false, isZrilian: false, tempC: 20f, burnSpike: 0f, out float hCold, out float hHot);
		Assert.Equal(0f, hCold);
		Assert.Equal(0f, hHot);

		// Zrilian tolerates 50 °C comfortably whereas Human is already hyperthermic
		SensoryCurves.ComputeThermalTargets(isDead: false, isZrilian: true, tempC: 50f, burnSpike: 0f, out float zCold50, out float zHot50);
		SensoryCurves.ComputeThermalTargets(isDead: false, isZrilian: false, tempC: 50f, burnSpike: 0f, out _, out float hHot50);
		Assert.Equal(0f, zCold50);
		Assert.Equal(0f, zHot50);
		Assert.True(hHot50 > 0.3f);

		// Burn spike enforces at least 0.65 hot target even at ambient temperature
		SensoryCurves.ComputeThermalTargets(isDead: false, isZrilian: false, tempC: 20f, burnSpike: 0.2f, out _, out float burnHot);
		Assert.Equal(0.65f, burnHot, precision: 4);

		// Dead entity zeroes both
		SensoryCurves.ComputeThermalTargets(isDead: true, isZrilian: false, tempC: 120f, burnSpike: 1f, out float dCold, out float dHot);
		Assert.Equal(0f, dCold);
		Assert.Equal(0f, dHot);
	}

	[Fact]
	public void ComputeToxinsTarget_RespectsSpeciesN2OThresholds() {
		// 6 kPa N2O is above Human safe limit (5 kPa) but below Zrilian onset (0.5 * 16 = 8 kPa)
		float humanTox = SensoryCurves.ComputeToxinsTarget(
			isDead: false, isZrilian: false, hasBreathingAtmosphere: true,
			toxinPartialPressureKpa: 0f, n2oPartialPressureKpa: 6f, toxicDamage: 0f);
		float zrilianTox = SensoryCurves.ComputeToxinsTarget(
			isDead: false, isZrilian: true, hasBreathingAtmosphere: true,
			toxinPartialPressureKpa: 0f, n2oPartialPressureKpa: 6f, toxicDamage: 0f);

		Assert.Equal(0.78f, humanTox, precision: 4);
		Assert.Equal(0f, zrilianTox, precision: 4);
	}

	[Fact]
	public void ComputeDamageSpikes_RespectsDeadbandsAndDroidFaultAggregation() {
		// Below deadbands -> all zero
		SensoryCurves.ComputeDamageSpikes(
			isRobot: true, dBrute: 0.75f, dBurn: 0.35f, dStun: 4.0f, dRad: 0.02f, dTotal: 0.012f,
			out float brute0, out float burn0, out float stun0, out float rad0, out float fault0);
		Assert.Equal(0f, brute0);
		Assert.Equal(0f, burn0);
		Assert.Equal(0f, stun0);
		Assert.Equal(0f, rad0);
		Assert.True(fault0 > 0f); // dStun > 3.0 triggers Droid fault even below organic stun deadband

		// Organic never emits droidFault
		SensoryCurves.ComputeDamageSpikes(
			isRobot: false, dBrute: 9f, dBurn: 5f, dStun: 12.5f, dRad: 1.25f, dTotal: 0.2f,
			out float brute1, out float burn1, out float stun1, out float rad1, out float fault1);
		Assert.Equal(0.5f, brute1, precision: 4);
		Assert.Equal(0.5f, burn1, precision: 4);
		Assert.Equal(0.5f, stun1, precision: 4);
		Assert.Equal(0.5f, rad1, precision: 4);
		Assert.Equal(0f, fault1);
	}

	[Fact]
	public void ComputeDroidCurves_HandleCapacitorAndThermalExtremes() {
		Assert.Equal(1f, SensoryCurves.ComputeDroidPowerTarget(isDead: false, onCapacitor: true, batteryRatio: 0.5f));
		Assert.Equal(0f, SensoryCurves.ComputeDroidPowerTarget(isDead: false, onCapacitor: false, batteryRatio: 0.5f));
		Assert.Equal(0.5f, SensoryCurves.ComputeDroidPowerTarget(isDead: false, onCapacitor: false, batteryRatio: 0.125f), precision: 4);

		SensoryCurves.ComputeDroidThermalTargets(isDead: false, hasEffectiveTemp: true, tempC: 240f, burnSpike: 0f, out float heat, out float cryo);
		Assert.Equal(1f, heat, precision: 4);
		Assert.Equal(0f, cryo, precision: 4);

		SensoryCurves.ComputeDroidThermalTargets(isDead: false, hasEffectiveTemp: true, tempC: -150f, burnSpike: 0f, out float heat2, out float cryo2);
		Assert.Equal(0f, heat2, precision: 4);
		Assert.Equal(1f, cryo2, precision: 4);
	}

	[Fact]
	public void ComputeBeatTiming_RespectsClampedFloorAndS2GapBounds() {
		// Floor at 18 BPM prevents division by tiny values
		SensoryCurves.ComputeBeatTiming(liveBpm: 5f, isZrilian: false, out float slowPeriod, out float slowGap);
		Assert.Equal(60f / 18f, slowPeriod, precision: 4);
		Assert.Equal(0.24f, slowGap, precision: 4);

		// Fast Human BPM clamps S2 gap at lower bound 0.125 s
		SensoryCurves.ComputeBeatTiming(liveBpm: 184f, isZrilian: false, out float fastPeriod, out float fastGap);
		Assert.Equal(60f / 184f, fastPeriod, precision: 4);
		Assert.Equal(0.125f, fastGap, precision: 4);

		// Zrilian S2 gap uses wider bounds [0.145, 0.30]
		SensoryCurves.ComputeBeatTiming(liveBpm: 48f, isZrilian: true, out float zPeriod, out float zGap);
		Assert.Equal(1.25f, zPeriod, precision: 4);
		Assert.Equal(0.30f, zGap, precision: 4);
	}
}
