// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Pure-math symptom target curves, asymmetric hysteresis smoothing, damage spike thresholds,
/// and cardiac beat timing helpers shared by <see cref="SensoryStateTracker"/>.
/// </summary>
internal static class SensoryCurves {
	public const float SafeN2OKpaHuman = 5f;
	public const float SafeN2OKpaZrilian = 16f;

	/// <summary>
	/// Moves a symptom severity towards <paramref name="target"/> using asymmetric onset vs recovery rates.
	/// </summary>
	public static float SmoothSymptom(float current, float target, float dt, float onsetRate, float recoverRate) {
		float rate = target > current ? onsetRate : recoverRate;
		return Mathf.MoveTowards(current, target, rate * dt);
	}

	/// <summary>
	/// Evaluates discrete single-frame damage spike intensities and Droid fault spikes from frame deltas.
	/// </summary>
	public static void ComputeDamageSpikes(
		bool isRobot,
		float dBrute,
		float dBurn,
		float dStun,
		float dRad,
		float dTotal,
		out float bruteSpike,
		out float burnSpike,
		out float stunSpike,
		out float radDelta,
		out float droidFault
	) {
		bruteSpike = dBrute > 0.75f ? Mathf.Clamp01(dBrute / 18f) : 0f;
		burnSpike = dBurn > 0.35f ? Mathf.Clamp01(dBurn / 10f) : 0f;
		stunSpike = dStun > 4.0f ? Mathf.Clamp01(dStun / 25f) : 0f;

		if (isRobot && (dTotal > 0.012f || dStun > 3.0f || bruteSpike > 0.15f || burnSpike > 0.15f)) {
			droidFault = Mathf.Clamp01(Mathf.Max(
				Mathf.Max(dTotal * 8f, dStun / 25f),
				Mathf.Max(bruteSpike * 0.85f, burnSpike * 0.75f)
			));
		} else {
			droidFault = 0f;
		}

		radDelta = dRad > 0.02f ? Mathf.Clamp01(dRad / 2.5f) : 0f;
	}

	/// <summary>
	/// Computes organic hypoxia target severity in [0, 1].
	/// </summary>
	public static float ComputeHypoxiaTarget(bool isDead, float oxygenQuality, float lungDamageRatio, float oxygenDamage) {
		if (isDead) return 0f;
		float o2Loss = oxygenQuality < 0.75f ? Mathf.InverseLerp(0.75f, 0.05f, oxygenQuality) : 0f;
		float lungLoss = Mathf.InverseLerp(0.15f, 0.85f, lungDamageRatio);
		float oxyDmgFactor = Mathf.Clamp01(oxygenDamage / 55f);
		return Mathf.Clamp01(Mathf.Max(o2Loss, Mathf.Max(lungLoss * 0.8f, oxyDmgFactor)));
	}

	/// <summary>
	/// Computes organic hypothermia and hyperthermia target severities in [0, 1].
	/// </summary>
	public static void ComputeThermalTargets(
		bool isDead,
		bool isZrilian,
		float tempC,
		float burnSpike,
		out float targetCold,
		out float targetHot
	) {
		if (isDead) {
			targetCold = 0f;
			targetHot = 0f;
			return;
		}

		float coldStart = isZrilian ? -2f : 8f;
		float coldCrit = isZrilian ? -26f : -22f;
		float hotStart = isZrilian ? 58f : 38f;
		float hotCrit = isZrilian ? 86f : 74f;
		targetCold = Mathf.InverseLerp(coldStart, coldCrit, tempC);
		targetHot = Mathf.InverseLerp(hotStart, hotCrit, tempC);
		if (burnSpike > 0f) {
			targetHot = Mathf.Max(targetHot, 0.65f);
		}
	}

	/// <summary>
	/// Computes organic toxins and N2O narcosis target severity in [0, 1].
	/// </summary>
	public static float ComputeToxinsTarget(
		bool isDead,
		bool isZrilian,
		bool hasBreathingAtmosphere,
		float toxinPartialPressureKpa,
		float n2oPartialPressureKpa,
		float toxicDamage
	) {
		if (isDead) return 0f;

		float toxP = 0f;
		float n2oNarcosis = 0f;
		if (hasBreathingAtmosphere) {
			toxP = Mathf.InverseLerp(0.3f, 5.0f, toxinPartialPressureKpa);
			float safeN2O = isZrilian ? SafeN2OKpaZrilian : SafeN2OKpaHuman;
			n2oNarcosis = Mathf.InverseLerp(safeN2O * 0.50f, safeN2O * 1.15f, n2oPartialPressureKpa) * 0.78f;
		}

		return Mathf.Clamp01(Mathf.Max(Mathf.Max(toxP, n2oNarcosis), toxicDamage / 55f));
	}

	/// <summary>
	/// Computes radiation target severity in [0, 1] for organic or robotic entities.
	/// </summary>
	public static float ComputeRadiationTarget(
		bool isDead,
		bool isRobot,
		float stormEm,
		float radiationDamage,
		float radDelta
	) {
		if (isDead) return 0f;
		if (isRobot) {
			return Mathf.Clamp01(Mathf.Max(stormEm, Mathf.Max(radiationDamage / 55f, radDelta)));
		}
		return Mathf.Clamp01(Mathf.Max(stormEm * 0.85f, Mathf.Max(radiationDamage / 45f, radDelta)));
	}

	/// <summary>
	/// Computes organic trauma target severity in [0, 1] from total damage ratio and decaying acute hit boost.
	/// </summary>
	public static float ComputeTraumaTarget(bool isDead, float totalDamageRatio, float acuteHitBoost) {
		if (isDead) return 0f;
		float healthTrauma = Mathf.InverseLerp(0.35f, 0.90f, totalDamageRatio);
		return Mathf.Clamp01(Mathf.Max(healthTrauma, acuteHitBoost * 0.55f));
	}

	/// <summary>
	/// Computes hunger or thirst target severity in [0, 1] below 30% storage.
	/// </summary>
	public static float ComputeNeedTarget(bool isDead, float storageRatio) =>
		isDead ? 0f : Mathf.InverseLerp(0.30f, 0.0f, Mathf.Clamp01(storageRatio));

	/// <summary>
	/// Computes Droid power strain target severity in [0, 1].
	/// </summary>
	public static float ComputeDroidPowerTarget(bool isDead, bool onCapacitor, float batteryRatio) =>
		isDead ? 0f : (onCapacitor ? 1f : Mathf.InverseLerp(0.25f, 0.0f, batteryRatio));

	/// <summary>
	/// Computes Droid hull/subsystem damage target severity in [0, 1].
	/// </summary>
	public static float ComputeDroidHullTarget(bool isDead, float peakSubsystemRatio) =>
		isDead ? 0f : Mathf.InverseLerp(0.08f, 0.85f, peakSubsystemRatio);

	/// <summary>
	/// Computes Droid battery cell damage target severity in [0, 1].
	/// </summary>
	public static float ComputeDroidCellTarget(bool isDead, float batteryDamageRatio) =>
		isDead ? 0f : Mathf.InverseLerp(0.06f, 0.85f, batteryDamageRatio);

	/// <summary>
	/// Computes Droid thermal dark-current (heat) and cryo lag (cold) target severities in [0, 1].
	/// </summary>
	public static void ComputeDroidThermalTargets(
		bool isDead,
		bool hasEffectiveTemp,
		float tempC,
		float burnSpike,
		out float targetHeat,
		out float targetCryo
	) {
		targetHeat = 0f;
		targetCryo = 0f;
		if (isDead) return;

		if (hasEffectiveTemp) {
			targetHeat = Mathf.InverseLerp(75f, 240f, tempC);
			targetCryo = Mathf.InverseLerp(-40f, -150f, tempC);
		}
		if (burnSpike > 0f) {
			targetHeat = Mathf.Max(targetHeat, 0.55f);
		}
	}

	/// <summary>
	/// Computes cardiac beat period and S1-to-S2 gap in seconds for the given BPM and species.
	/// </summary>
	public static void ComputeBeatTiming(float liveBpm, bool isZrilian, out float period, out float s2Gap) {
		period = 60f / Mathf.Max(18f, liveBpm);
		s2Gap = isZrilian
			? Mathf.Clamp(period * 0.33f, 0.145f, 0.30f)
			: Mathf.Clamp(period * 0.28f, 0.125f, 0.24f);
	}
}
