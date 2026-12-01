// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace DelightfulDiegetics;

/// <summary>
/// Pure-data physiological inputs for <see cref="CardiacBpmModel.ComputeOrganicTargetBpm"/>.
/// </summary>
internal struct OrganicBpmInputs {
	public bool IsZrilian { get; set; }
	public bool IsDead { get; set; }
	public float PeakOrganDamageRatio { get; set; }
	public float UnscaledTime { get; set; }
	public float Speed { get; set; }
	public float Exertion { get; set; }
	public float Stress { get; set; }
	public float GForce { get; set; }
	public float AcuteHitBoost { get; set; }
	public float ToxicDamage { get; set; }
	public float StunDamage { get; set; }
	public float RadiationDamage { get; set; }
	public bool ToxinsWarning { get; set; }
	public bool ToxinsCritical { get; set; }
	public float HydrationRatio { get; set; }
	public float Breathlessness { get; set; }
	public float OxygenQuality { get; set; }
	public bool OxygenOrPressureWarning { get; set; }
	public bool OxygenOrPressureCritical { get; set; }
	public bool LeakWarning { get; set; }
	public bool LeakCritical { get; set; }
	public bool AirTankLow { get; set; }
	public float TemperatureC { get; set; }
	public bool TemperatureHighWarning { get; set; }
	public bool TemperatureHighCritical { get; set; }
	public bool TemperatureLowWarning { get; set; }
	public bool TemperatureLowCritical { get; set; }

	/// <summary>
	/// Returns a calm, healthy baseline snapshot at 20 °C with full oxygen and hydration.
	/// </summary>
	public static OrganicBpmInputs CreateHealthyBaseline(bool isZrilian = false) => new() {
		IsZrilian = isZrilian,
		HydrationRatio = 1f,
		OxygenQuality = 1f,
		GForce = 1f,
		TemperatureC = 20f
	};
}

/// <summary>
/// Pure-math canonical organic cardiac BPM model shared by the Visor ECG trace,
/// heartbeat audio, and beat-pulsing tunnel overlay.
/// </summary>
internal static class CardiacBpmModel {
	/// <summary>
	/// Returns the resting cardiac rate in BPM for an organic species.
	/// </summary>
	public static float GetRestingBpm(bool isZrilian) => isZrilian ? 48.0f : 68.5f;

	/// <summary>
	/// Computes the target organic heart rate (BPM) from physiological inputs.
	/// Incorporates species resting pulse, exertion, stress, G-load, trauma, hypoxia,
	/// suit leaks, dehydration, acute hits, and thermal response.
	/// </summary>
	public static float ComputeOrganicTargetBpm(in OrganicBpmInputs input) {
		if (input.IsDead || input.PeakOrganDamageRatio >= 0.999f) {
			return 0f;
		}

		bool zrilian = input.IsZrilian;

		// Reptilian Zrilians run a slower resting pulse (~48 BPM) with stronger thermal scaling.
		float restBase = GetRestingBpm(zrilian);
		float baseline = restBase + Mathf.Sin(input.UnscaledTime * (zrilian ? 0.95f : 1.35f)) * 1.6f;

		// Physical exertion, built-in Human stress/exertion, & G-load
		float speedExertion = Mathf.Clamp01(input.Speed / 6.5f) * (zrilian ? 30f : 34f);
		float exertion = Mathf.Max(speedExertion, Mathf.Clamp01(input.Exertion) * 28f);
		float builtInStress = Mathf.Clamp01(input.Stress) * 36f;
		float gStrain = Mathf.Clamp01((input.GForce - 1.3f) / 2.7f) * 32f;

		// Pain, trauma, toxins, radiation, stun, dehydration, acute hit spike
		float pain = input.PeakOrganDamageRatio * (zrilian ? 52f : 62f) + Mathf.Clamp01(input.AcuteHitBoost) * 24f;
		float toxStun = 0f;
		if (input.ToxicDamage > 0.5f) toxStun += Mathf.Lerp(16f, 38f, Mathf.Clamp01(input.ToxicDamage / 60f));
		if (input.StunDamage > 0.5f) toxStun += Mathf.Lerp(14f, 32f, Mathf.Clamp01(input.StunDamage / 60f));
		if (input.RadiationDamage > 0.5f) toxStun += Mathf.Lerp(10f, 24f, Mathf.Clamp01(input.RadiationDamage / 60f));

		if (input.ToxinsCritical) {
			toxStun = Mathf.Max(toxStun, 34f);
		} else if (input.ToxinsWarning) {
			toxStun = Mathf.Max(toxStun, 18f);
		}

		float dehydration = input.HydrationRatio < 0.25f ? (1f - input.HydrationRatio / 0.25f) * 16f : 0f;

		// Hypoxia / gasping / depressurisation / suit breach panic
		float breathPanic = Mathf.Clamp01(input.Breathlessness) * 48f;
		if (input.OxygenQuality < 0.5f) {
			breathPanic = Mathf.Max(breathPanic, Mathf.Lerp(28f, 54f, 1f - Mathf.Clamp01(input.OxygenQuality / 0.5f)));
		}
		if (input.OxygenOrPressureCritical) {
			breathPanic = Mathf.Max(breathPanic, 56f);
		} else if (input.OxygenOrPressureWarning) {
			breathPanic = Mathf.Max(breathPanic, 32f);
		}

		float leakPanic = input.LeakCritical ? 44f
			: input.LeakWarning ? 26f : 0f;
		float airLowStress = input.AirTankLow ? 14f : 0f;

		// Thermal response: Humans shiver in mild cold then drop into bradycardia in severe cold;
		// Zrilians tolerate -20..+80 °C, entering ectothermic torpor below -2 °C and overdrive above 58 °C.
		bool hypothermic = false;
		float thermalDelta = 0f;
		float tempC = input.TemperatureC;

		if (input.TemperatureHighCritical || tempC > (zrilian ? 78f : 65f)) {
			thermalDelta = tempC > 120f ? (zrilian ? 72f : 62f) : (zrilian ? 58f : 48f);
		} else if (input.TemperatureHighWarning || tempC > (zrilian ? 58f : 38f)) {
			thermalDelta = zrilian ? 34f : 26f;
		} else if (input.TemperatureLowCritical || tempC < (zrilian ? -16f : -10f)) {
			hypothermic = true;
			thermalDelta = zrilian ? -28f : -24f;
		} else if (input.TemperatureLowWarning || tempC < (zrilian ? -2f : 8f)) {
			if (zrilian) {
				hypothermic = true;
				thermalDelta = -14f;
			} else {
				thermalDelta = 14f;
			}
		}

		float panicAdditive = Mathf.Max(breathPanic, leakPanic) + builtInStress + airLowStress;
		float rawTarget = baseline + exertion + gStrain + pain + toxStun + dehydration + panicAdditive + thermalDelta;
		if (zrilian) {
			return hypothermic ? Mathf.Clamp(rawTarget, 18f, 118f) : Mathf.Clamp(rawTarget, 42f, 158f);
		}
		return hypothermic ? Mathf.Clamp(rawTarget, 42f, 135f) : Mathf.Clamp(rawTarget, 62f, 184f);
	}

	/// <summary>
	/// Advances <paramref name="currentBpm"/> towards <paramref name="targetBpm"/> using realistic
	/// asymmetric adrenaline onset vs recovery slew rates.
	/// </summary>
	public static float StepBpm(float currentBpm, float targetBpm, float dt, bool flatline) {
		float slewRate = flatline ? 120f : (targetBpm > currentBpm ? 42f : 14f);
		return Mathf.MoveTowards(currentBpm, targetBpm, dt * slewRate);
	}
}
