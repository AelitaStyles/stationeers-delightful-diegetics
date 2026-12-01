// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using UnityEngine;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Per-frame snapshot of smoothed 3-stage physiological and robotic symptom severities (0..1),
/// discrete trauma spikes, and synchronised cardiac beat phase.
/// </summary>
internal struct SensorySnapshot {
	public bool Valid;
	public bool IsRobot;
	public bool IsZrilian;
	public bool IsFemale;
	public bool IsDead;
	public bool IsUnconscious;
	public bool HasClosedHelmet;
	public bool HasPoweredOptics;
	public bool HasPoweredSuit;
	public float SuitBatteryRatio;

	// Smoothed 0..1 progressive symptom severities (0..0.33 Stage 1, 0.33..0.67 Stage 2, 0.67..1.0 Stage 3)
	public float Hypoxia;
	public float Hypothermia;
	public float Hyperthermia;
	public float Radiation;
	public float SolarStormExposure;
	public float Toxins;
	public float Trauma;
	public float Hunger;
	public float Thirst;
	public float Exertion01;
	public float DroidPowerStrain;
	public float DroidHullDamage;
	public float DroidCellDamage;
	public float DroidHeatStrain;
	public float DroidCryoStrain;
	public float DroidSubmersion;
	public bool DroidOnCapacitor;
	public float StunRatio;

	// Discrete one-frame spikes
	public float BruteHitIntensity;
	public float BurnTickIntensity;
	public float StunSpikeIntensity;
	public float DroidFaultIntensity;
	public bool JustDied;

	// Optional external contributor floors/flags (zeroed when no ISensoryContributor is registered)
	public float ExternalBlurFloor;
	public float ExternalChromaFloor;
	public float ExternalDesatFloor;
	public float ExternalTunnelFloor;
	public bool SuppressShiver;
	public bool SuppressHeatGlare;

	// Live cardiac rhythm (synced with BPM & beat-pulsing tunnel)
	public float LiveBpm;
	public float BeatPulse01;
	public bool BeatS1Triggered;
	public bool BeatS2Triggered;
}

/// <summary>
/// Tracks smooth 3-stage symptom progression with physiological recovery tails, discrete damage
/// spikes, and live cardiac phase for the local <see cref="Human"/>.
/// </summary>
internal sealed class SensoryStateTracker {
	private long _trackedEntityId = -1;
	private bool _hasPrevSample;
	private float _prevBrute;
	private float _prevBurn;
	private float _prevStun;
	private float _prevRadiation;
	private float _prevTotalDamage;
	private bool _prevDead;

	private float _hypoxia;
	private float _hypothermia;
	private float _hyperthermia;
	private float _radiation;
	private float _solarExposure;
	private float _toxins;
	private float _trauma;
	private float _acuteHitBoost;
	private float _hunger;
	private float _thirst;
	private float _droidPower;
	private float _droidHull;
	private float _droidCell;
	private float _droidHeat;
	private float _droidCryo;
	private float _droidSubmersion;

	private float _liveBpm = 68.5f;
	private float _beatTimer;
	private bool _s2Pending;
	private float _s2Timer;
	private float _beatPulse;
	private bool _hasLastPos;
	private Vector3 _lastPos;
	private float _smoothedSpeed;
	private readonly SensoryExternalModifiers _externalModifiers = new();

	/// <summary>
	/// Resets all tracked severities and previous-frame deltas on world teardown or entity switch.
	/// </summary>
	public void Reset() {
		_trackedEntityId = -1;
		_hasPrevSample = false;
		_prevBrute = 0f;
		_prevBurn = 0f;
		_prevStun = 0f;
		_prevRadiation = 0f;
		_prevTotalDamage = 0f;
		_prevDead = false;

		_hypoxia = 0f;
		_hypothermia = 0f;
		_hyperthermia = 0f;
		_radiation = 0f;
		_solarExposure = 0f;
		_toxins = 0f;
		_trauma = 0f;
		_acuteHitBoost = 0f;
		_hunger = 0f;
		_thirst = 0f;
		_droidPower = 0f;
		_droidHull = 0f;
		_droidCell = 0f;
		_droidHeat = 0f;
		_droidCryo = 0f;
		_droidSubmersion = 0f;

		_liveBpm = 68.5f;
		_beatTimer = 0f;
		_s2Pending = false;
		_s2Timer = 0f;
		_beatPulse = 0f;
		_hasLastPos = false;
		_lastPos = Vector3.zero;
		_smoothedSpeed = 0f;
	}

	/// <summary>
	/// Evaluates the local player's physiological/robotic state and returns an updated <see cref="SensorySnapshot"/>.
	/// </summary>
	public SensorySnapshot Sample(Human human, float dt) {
		SensorySnapshot snap = default;
		if (human == null || dt <= 0f) {
			return snap;
		}

		if (human.ReferenceId != _trackedEntityId) {
			Reset();
			_trackedEntityId = human.ReferenceId;
			_liveBpm = PlayerStateHelper.GetRestingBpm(human);
		}

		float clampedDt = Mathf.Min(dt, 0.1f);
		Vector3 pos = human.transform.position;
		if (_hasLastPos && clampedDt > 0.0001f) {
			float rawSpeed = (pos - _lastPos).magnitude / clampedDt;
			_smoothedSpeed = Mathf.Lerp(_smoothedSpeed, rawSpeed, 1f - Mathf.Exp(-10f * clampedDt));
		}
		_lastPos = pos;
		_hasLastPos = true;
		bool isRobot = human.SpeciesClass == SpeciesClass.Robot;
		bool isZrilian = human.SpeciesClass == SpeciesClass.Zrilian;
		bool isDead = human.State == EntityState.Dead || human.IsDead;
		bool isUnconscious = human.State == EntityState.Unconscious || human.Unconscious;

		bool hasClosedHelmet = PlayerStateHelper.GetClosedEvaHelmet(human) != null;
		bool hasPoweredSuit = PlayerStateHelper.HasPoweredSuit(human);
		bool hasPoweredOptics = isRobot || (hasClosedHelmet && hasPoweredSuit) || PlayerStateHelper.TryGetPoweredSensorLenses(human, out _);
		float suitBat = PlayerStateHelper.GetPrimaryPowerRatio(human);

		var dmg = human.DamageState;
		float brute = dmg != null ? dmg.Brute : 0f;
		float burn = dmg != null ? dmg.Burn : 0f;
		float stun = dmg != null ? dmg.Stun : 0f;
		float radDmg = dmg != null ? dmg.Radiation : 0f;
		float toxDmg = dmg != null ? dmg.Toxic : 0f;
		float oxyDmg = dmg != null ? dmg.Oxygen : 0f;
		float totalRatio = dmg != null ? Mathf.Clamp01(dmg.TotalRatio) : 0f;
		float peakSubsystemRatio = isRobot ? PlayerStateHelper.GetPeakOrganDamageRatio(human) : totalRatio;

		// Discrete deltas
		float bruteSpike = 0f;
		float burnSpike = 0f;
		float stunSpike = 0f;
		float radDelta = 0f;
		float droidFault = 0f;
		bool justDied = false;

		if (_hasPrevSample) {
			SensoryCurves.ComputeDamageSpikes(
				isRobot,
				brute - _prevBrute,
				burn - _prevBurn,
				stun - _prevStun,
				radDmg - _prevRadiation,
				peakSubsystemRatio - _prevTotalDamage,
				out bruteSpike,
				out burnSpike,
				out stunSpike,
				out radDelta,
				out droidFault
			);

			if (isDead && !_prevDead) justDied = true;
		}

		_hasPrevSample = true;
		_prevBrute = brute;
		_prevBurn = burn;
		_prevStun = stun;
		_prevRadiation = radDmg;
		_prevTotalDamage = peakSubsystemRatio;
		_prevDead = isDead;

		// Evaluate optional external contributors (zero allocation when empty)
		bool hasExt = SensoryApi.HasContributors;
		if (hasExt) {
			SensoryApi.EvaluateContributors(human, _externalModifiers);
		} else {
			_externalModifiers.Reset();
		}

		// Solar storm / radiation exposure
		float stormEm = PlayerStateHelper.GetSolarStormExposure(human);
		float targetSolar = stormEm;

		if (!isRobot) {
			// 1. Hypoxia (Stage 1: O2 quality < 0.75, Stage 2: < 0.45 or oxyDmg > 8, Stage 3: < 0.20 or oxyDmg > 35)
			float lungRatio = human.OrganLungs?.DamageState != null ? human.OrganLungs.DamageState.TotalRatio : 0f;
			float targetHypoxia = SensoryCurves.ComputeHypoxiaTarget(isDead, human.OxygenQuality, lungRatio, oxyDmg);

			// 2. Thermal (breathing/suit atmosphere when sealed, exterior atmosphere when unsuited)
			PlayerStateHelper.TryGetEffectiveTemperatureC(human, hasClosedHelmet, out float tempC);
			SensoryCurves.ComputeThermalTargets(isDead, isZrilian, tempC, burnSpike, out float targetCold, out float targetHot);

			// 3. Toxins & incipient N2O narcosis (Zrilian safe limit 16 kPa vs Human 5 kPa)
			bool hasBreathAtmos = human.BreathingAtmosphere != null;
			float toxP = hasBreathAtmos
				? (isZrilian
					? human.BreathingAtmosphere.PartialPressureZrillianToxins.ToFloat()
					: human.BreathingAtmosphere.PartialPressureHumanToxins.ToFloat())
				: 0f;
			float n2oP = hasBreathAtmos ? human.BreathingAtmosphere.PartialPressureNitrousOxide.ToFloat() : 0f;
			float targetToxins = SensoryCurves.ComputeToxinsTarget(isDead, isZrilian, hasBreathAtmos, toxP, n2oP, toxDmg);

			// 4. Radiation
			float targetRad = SensoryCurves.ComputeRadiationTarget(isDead, isRobot: false, stormEm, radDmg, radDelta);

			// 5. Trauma / Blood Loss (ramps below 55% health, plus acute hit decay)
			if (bruteSpike > 0f || burnSpike > 0f) {
				_acuteHitBoost = Mathf.Max(_acuteHitBoost, Mathf.Max(bruteSpike, burnSpike) * 0.65f);
			}
			_acuteHitBoost = Mathf.MoveTowards(_acuteHitBoost, 0f, clampedDt * 0.08f);
			float targetTrauma = SensoryCurves.ComputeTraumaTarget(isDead, totalRatio, _acuteHitBoost);

			// 6. Hunger & Thirst (< 30% storage)
			float targetHunger = SensoryCurves.ComputeNeedTarget(isDead, human.NutritionRatio);
			float targetThirst = SensoryCurves.ComputeNeedTarget(isDead, human.HydrationRatio);

			if (hasExt && !isDead) {
				targetHypoxia = Mathf.Max(targetHypoxia, Mathf.Clamp01(_externalModifiers.HypoxiaFloor));
				targetCold = Mathf.Max(targetCold, Mathf.Clamp01(_externalModifiers.HypothermiaFloor));
				targetHot = Mathf.Max(targetHot, Mathf.Clamp01(_externalModifiers.HyperthermiaFloor));
				targetToxins = Mathf.Max(targetToxins, Mathf.Clamp01(_externalModifiers.ToxinsFloor));
				targetTrauma = Mathf.Max(targetTrauma, Mathf.Clamp01(_externalModifiers.TraumaFloor));
			}

			// Smooth with faster onset, slower physiological recovery tail
			_hypoxia = SensoryCurves.SmoothSymptom(_hypoxia, targetHypoxia, clampedDt, onsetRate: 0.45f, recoverRate: 0.14f);
			_hypothermia = SensoryCurves.SmoothSymptom(_hypothermia, targetCold, clampedDt, onsetRate: 0.25f, recoverRate: 0.10f);
			_hyperthermia = SensoryCurves.SmoothSymptom(_hyperthermia, targetHot, clampedDt, onsetRate: 0.35f, recoverRate: 0.12f);
			_toxins = SensoryCurves.SmoothSymptom(_toxins, targetToxins, clampedDt, onsetRate: 0.40f, recoverRate: 0.12f);
			_radiation = SensoryCurves.SmoothSymptom(_radiation, targetRad, clampedDt, onsetRate: 0.60f, recoverRate: 0.22f);
			_trauma = SensoryCurves.SmoothSymptom(_trauma, targetTrauma, clampedDt, onsetRate: 0.55f, recoverRate: 0.12f);
			_hunger = SensoryCurves.SmoothSymptom(_hunger, targetHunger, clampedDt, onsetRate: 0.30f, recoverRate: 0.35f);
			_thirst = SensoryCurves.SmoothSymptom(_thirst, targetThirst, clampedDt, onsetRate: 0.30f, recoverRate: 0.35f);
			_droidPower = 0f;
			_droidHull = 0f;
			_droidCell = 0f;
			_droidHeat = 0f;
			_droidCryo = 0f;
			_droidSubmersion = 0f;
		} else {
			// Droid power strain, subsystem damage, thermal dark-current / cryo lag, and liquid submersion
			bool onCap = !isDead && PlayerStateHelper.IsDroidOnReserveCapacitor(human);
			float targetPower = SensoryCurves.ComputeDroidPowerTarget(isDead, onCap, suitBat);
			float targetHull = SensoryCurves.ComputeDroidHullTarget(isDead, peakSubsystemRatio);
			float targetCell = SensoryCurves.ComputeDroidCellTarget(isDead, PlayerStateHelper.GetDroidBatteryDamageRatio(human));
			float targetRad = SensoryCurves.ComputeRadiationTarget(isDead, isRobot: true, stormEm, radDmg, radDelta);
			float targetSubmersion = isDead ? 0f : PlayerStateHelper.GetDroidLiquidSubmersion(human);

			float droidTempC = 20f;
			bool hasDroidTemp = !isDead && PlayerStateHelper.TryGetEffectiveTemperatureC(human, hasClosedHelmet && human.Suit != null, out droidTempC);
			SensoryCurves.ComputeDroidThermalTargets(isDead, hasDroidTemp, droidTempC, burnSpike, out float targetHeat, out float targetCryo);

			_droidPower = SensoryCurves.SmoothSymptom(_droidPower, targetPower, clampedDt, onsetRate: 0.55f, recoverRate: 0.40f);
			_droidHull = SensoryCurves.SmoothSymptom(_droidHull, targetHull, clampedDt, onsetRate: 0.60f, recoverRate: 0.25f);
			_droidCell = SensoryCurves.SmoothSymptom(_droidCell, targetCell, clampedDt, onsetRate: 0.60f, recoverRate: 0.30f);
			_droidHeat = SensoryCurves.SmoothSymptom(_droidHeat, targetHeat, clampedDt, onsetRate: 0.30f, recoverRate: 0.16f);
			_droidCryo = SensoryCurves.SmoothSymptom(_droidCryo, targetCryo, clampedDt, onsetRate: 0.25f, recoverRate: 0.14f);
			_droidSubmersion = SensoryCurves.SmoothSymptom(_droidSubmersion, targetSubmersion, clampedDt, onsetRate: 1.40f, recoverRate: 0.45f);
			_radiation = SensoryCurves.SmoothSymptom(_radiation, targetRad, clampedDt, onsetRate: 0.70f, recoverRate: 0.30f);
			_hypoxia = 0f;
			_hypothermia = 0f;
			_hyperthermia = 0f;
			_toxins = 0f;
			_trauma = 0f;
			_hunger = 0f;
			_thirst = 0f;
		}

		_solarExposure = SensoryCurves.SmoothSymptom(_solarExposure, targetSolar, clampedDt, onsetRate: 0.75f, recoverRate: 0.45f);

		// Live cardiac BPM & beat scheduler (organic only; unified with Visor ECG monitor)
		bool s1Trig = false;
		bool s2Trig = false;
		if (!isRobot) {
			bool flatline = isDead || PlayerStateHelper.GetPeakOrganDamageRatio(human) >= 0.999f;
			float targetBpm = flatline ? 0f : PlayerStateHelper.ComputeOrganicTargetBpm(human, _smoothedSpeed, _acuteHitBoost);
			if (!flatline && hasExt && Mathf.Abs(_externalModifiers.BpmDelta) > 0.01f) {
				targetBpm = Mathf.Clamp(targetBpm + _externalModifiers.BpmDelta, isZrilian ? 18f : 38f, isZrilian ? 168f : 196f);
			}
			_liveBpm = PlayerStateHelper.StepBpm(_liveBpm, targetBpm, clampedDt, flatline);

			if (!flatline && _liveBpm > 1f) {
				SensoryCurves.ComputeBeatTiming(_liveBpm, isZrilian, out float period, out float s2Gap);

				_beatTimer += clampedDt;
				if (_beatTimer >= period) {
					_beatTimer -= period;
					s1Trig = true;
					_s2Pending = true;
					_s2Timer = s2Gap;
					_beatPulse = 1f;
				}

				if (_s2Pending) {
					_s2Timer -= clampedDt;
					if (_s2Timer <= 0f) {
						_s2Pending = false;
						s2Trig = true;
						_beatPulse = Mathf.Max(_beatPulse, 0.72f);
					}
				}

				_beatPulse = Mathf.MoveTowards(_beatPulse, 0f, clampedDt * 3.4f);
			} else {
				_beatTimer = 0f;
				_s2Pending = false;
				_beatPulse = 0f;
			}
		} else {
			_beatPulse = 0f;
		}

		snap.Valid = true;
		snap.IsRobot = isRobot;
		snap.IsZrilian = isZrilian;
		snap.IsFemale = human.Gender == Gender.Female;
		snap.IsDead = isDead;
		snap.IsUnconscious = isUnconscious;
		snap.HasClosedHelmet = hasClosedHelmet;
		snap.HasPoweredOptics = hasPoweredOptics;
		snap.HasPoweredSuit = hasPoweredSuit;
		snap.SuitBatteryRatio = suitBat;

		snap.Hypoxia = _hypoxia;
		snap.Hypothermia = _hypothermia;
		snap.Hyperthermia = _hyperthermia;
		snap.Radiation = _radiation;
		snap.SolarStormExposure = _solarExposure;
		snap.Toxins = _toxins;
		snap.Trauma = _trauma;
		snap.Hunger = _hunger;
		snap.Thirst = _thirst;
		snap.Exertion01 = Mathf.InverseLerp(0.8f, 4.5f, _smoothedSpeed);
		snap.DroidPowerStrain = _droidPower;
		snap.DroidHullDamage = _droidHull;
		snap.DroidCellDamage = _droidCell;
		snap.DroidHeatStrain = _droidHeat;
		snap.DroidCryoStrain = _droidCryo;
		snap.DroidSubmersion = _droidSubmersion;
		snap.DroidOnCapacitor = isRobot && !isDead && PlayerStateHelper.IsDroidOnReserveCapacitor(human);
		snap.StunRatio = Mathf.Clamp01(stun / 100f);

		snap.BruteHitIntensity = bruteSpike;
		snap.BurnTickIntensity = burnSpike;
		snap.StunSpikeIntensity = stunSpike;
		snap.DroidFaultIntensity = droidFault;
		snap.JustDied = justDied;

		snap.ExternalBlurFloor = Mathf.Clamp01(_externalModifiers.BlurFloor);
		snap.ExternalChromaFloor = Mathf.Max(0f, _externalModifiers.ChromaFloor);
		snap.ExternalDesatFloor = Mathf.Clamp01(_externalModifiers.DesatFloor);
		snap.ExternalTunnelFloor = Mathf.Clamp01(_externalModifiers.TunnelFloor);
		snap.SuppressShiver = _externalModifiers.SuppressShiver;
		snap.SuppressHeatGlare = _externalModifiers.SuppressHeatGlare;

		snap.LiveBpm = _liveBpm;
		snap.BeatPulse01 = _beatPulse;
		snap.BeatS1Triggered = s1Trig;
		snap.BeatS2Triggered = s2Trig;
		return snap;
	}
}
