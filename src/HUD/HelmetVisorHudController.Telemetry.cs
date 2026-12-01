// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using CharacterCustomisation;
using DelightfulDiegetics.Sensory;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Biometric, suit, atmosphere, and power telemetry polling partial for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed partial class HelmetVisorHudController {
	/// <summary>
	/// Drives the live-sweeping ECG heart-rate oscilloscope and BPM/status badge, locked to the same
	/// physiological BPM model as <see cref="SensoryStateTracker"/> (or the Droid system bus clock).
	/// </summary>
	private void UpdateEcgMonitor(Human human, float solarEmIntensity) {
		if (_ui.EcgMonitor == null || human == null) return;

		bool robot = human.SpeciesClass == SpeciesClass.Robot;
		bool zrilian = human.SpeciesClass == SpeciesClass.Zrilian;
		VisorEcgMonitor.WaveformMode waveMode = robot
			? VisorEcgMonitor.WaveformMode.Robot
			: zrilian
				? VisorEcgMonitor.WaveformMode.Zrilian
				: VisorEcgMonitor.WaveformMode.Human;
		float damage = PlayerStateHelper.GetPeakOrganDamageRatio(human);
		bool flatline = human.IsDead || damage >= 0.999f;

		float targetBpm;
		float waveAmplitude = 1f;
		float busNoise = 0f;
		bool droidWarn = false;
		bool droidCrit = false;
		bool syncedFromSensory = false;

		if (flatline) {
			targetBpm = 0f;
		} else if (robot) {
			targetBpm = ComputeRobotBusTelemetry(human, damage, solarEmIntensity, out waveAmplitude, out busNoise, out droidWarn, out droidCrit);
		} else {
			SensorySnapshot snap = SensoryFeedbackController.CurrentSnapshot;
			if (snap.Valid && !snap.IsRobot) {
				_currentBpm = snap.LiveBpm;
				targetBpm = snap.LiveBpm;
				syncedFromSensory = true;
			} else {
				targetBpm = PlayerStateHelper.ComputeOrganicTargetBpm(human, _smoothedVelocity.magnitude);
			}
		}

		if (!WorldManager.IsGamePaused) {
			float dt = Time.unscaledDeltaTime;
			if (!syncedFromSensory) {
				_currentBpm = PlayerStateHelper.StepBpm(_currentBpm, targetBpm, dt, flatline);
			}
			_ui.EcgMonitor.Tick(dt, _currentBpm, flatline, waveMode, waveAmplitude, busNoise);
		}

		float warnHigh = zrilian ? 102f : 118f;
		float critHigh = zrilian ? 132f : 148f;
		float warnLow = zrilian ? 32f : 56f;
		float critLow = zrilian ? 24f : 48f;

		bool criticalRate = robot ? droidCrit : (_currentBpm > critHigh || (!flatline && _currentBpm < critLow));
		bool warningRate = robot ? droidWarn : (_currentBpm > warnHigh || (!flatline && _currentBpm < warnLow));
		Color ecgCol = flatline || damage > 0.55f || criticalRate
			? VisorHudBuilder.CriticalRed
			: damage > 0.05f || warningRate
				? VisorHudBuilder.WarningOrange
				: VisorHudBuilder.AmberPrimary;

		if (_ui.EcgImage != null) _ui.EcgImage.color = ecgCol;

		UpdateBioStatusBadgeCycle(human, robot, zrilian, flatline, damage, ecgCol);
	}

	/// <summary>
	/// Computes the Droid system bus frequency, brownout amplitude sag, and damage/EMP noise level.
	/// </summary>
	private float ComputeRobotBusTelemetry(
		Human human,
		float damage,
		float solarEmIntensity,
		out float waveAmplitude,
		out float busNoise,
		out bool droidWarn,
		out bool droidCrit
	) {
		waveAmplitude = 1f;
		busNoise = 0f;
		droidWarn = false;
		droidCrit = false;

		StatusUpdates su = StatusUpdates.Instance;
		bool onCapacitor = PlayerStateHelper.IsDroidOnReserveCapacitor(human);
		float robotBat = PlayerStateHelper.GetPrimaryPowerRatio(human);
		float cellDmg = PlayerStateHelper.GetDroidBatteryDamageRatio(human);
		float submersion = PlayerStateHelper.GetDroidLiquidSubmersion(human);
		float actuatorLoad = Mathf.Clamp01(_smoothedVelocity.magnitude / 6.5f) * 34f;

		Atmosphere worldAtmos = human.WorldAtmosphere;
		float tempC = worldAtmos != null && worldAtmos.PressureGassesAndLiquids.ToFloat() > 0.5f
			? worldAtmos.Temperature.ToFloat() - 273.15f
			: 20f;
		float thermalLoad = 0f;
		if (PlayerStateHelper.IsStatusActive(su?.TemperatureLowCritical) || tempC < -30f) {
			thermalLoad = 32f;
			droidWarn = true;
		} else if (PlayerStateHelper.IsStatusActive(su?.TemperatureLowWarning) || tempC < 0f) {
			thermalLoad = 18f;
		} else if (PlayerStateHelper.IsStatusActive(su?.TemperatureHighCritical) || tempC > 80f) {
			thermalLoad = 36f;
			droidCrit = true;
		} else if (PlayerStateHelper.IsStatusActive(su?.TemperatureHighWarning) || tempC > 55f) {
			thermalLoad = 20f;
			droidWarn = true;
		}

		float targetBpm;
		if (onCapacitor) {
			targetBpm = 24f;
			waveAmplitude = 0.34f;
			busNoise = Mathf.Max(busNoise, 0.55f);
			droidCrit = true;
		} else if (robotBat < 0.20f) {
			float brownout = 1f - (robotBat / 0.20f);
			targetBpm = Mathf.Lerp(58f, 34f, brownout);
			waveAmplitude = Mathf.Lerp(0.95f, 0.52f, brownout);
			if (robotBat < 0.10f) droidCrit = true;
			else droidWarn = true;
		} else {
			targetBpm = Mathf.Clamp(64f + actuatorLoad + thermalLoad, 60f, 132f);
		}

		float stun = human.DamageState != null ? human.DamageState.Stun : 0f;
		if (damage > 0.05f) {
			busNoise = Mathf.Max(busNoise, Mathf.Lerp(0.22f, 0.90f, damage));
			if (damage > 0.50f) droidCrit = true;
			else droidWarn = true;
		}
		if (cellDmg > 0.08f) {
			busNoise = Mathf.Max(busNoise, Mathf.Lerp(0.20f, 0.75f, cellDmg));
			if (cellDmg > 0.55f) droidCrit = true;
			else droidWarn = true;
		}
		if (submersion > 0.08f) {
			busNoise = Mathf.Max(busNoise, Mathf.Lerp(0.25f, 0.70f, submersion));
			droidWarn = true;
		}
		if (stun > 0.5f) {
			busNoise = Mathf.Max(busNoise, Mathf.Lerp(0.35f, 0.95f, Mathf.Clamp01(stun / 50f)));
			droidWarn = true;
		}
		if (solarEmIntensity > 0.01f) {
			busNoise = Mathf.Max(busNoise, 0.30f * solarEmIntensity);
		}
		return targetBpm;
	}

	/// <summary>
	/// Alternates the ECG numeric badge between live BPM/SYS and active biometric/diagnostic status pills.
	/// </summary>
	private void UpdateBioStatusBadgeCycle(Human human, bool robot, bool zrilian, bool flatline, float damage, Color ecgCol) {
		_bioStatusCycles.Clear();
		if (robot && !flatline) {
			bool onCapacitor = PlayerStateHelper.IsDroidOnReserveCapacitor(human);
			float robotBat = PlayerStateHelper.GetPrimaryPowerRatio(human);
			if (onCapacitor) {
				_bioStatusCycles.Add(("CAP", "0%", VisorHudBuilder.CriticalRed, true));
			} else if (PlayerStateHelper.IsUsingHandheldAuxBattery(human)) {
				bool crit = robotBat < 0.12f;
				_bioStatusCycles.Add(("AUX", $"{Mathf.RoundToInt(robotBat * 100f)}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			} else if (robotBat < 0.20f) {
				bool crit = robotBat < 0.10f;
				_bioStatusCycles.Add(("PWR", $"{Mathf.RoundToInt(robotBat * 100f)}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			float cellDmg = PlayerStateHelper.GetDroidBatteryDamageRatio(human);
			if (cellDmg > 0.08f) {
				bool crit = cellDmg > 0.55f;
				int cellHp = Mathf.RoundToInt((1f - cellDmg) * 100f);
				_bioStatusCycles.Add(("CELL", $"{cellHp}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			if (damage > 0.05f) {
				bool crit = damage > 0.50f;
				_bioStatusCycles.Add(("DMG", $"{Mathf.RoundToInt(damage * 100f)}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			if (PlayerStateHelper.GetDroidLiquidSubmersion(human) > 0.10f) {
				_bioStatusCycles.Add(("SHORT", "LIQ", VisorHudBuilder.WarningOrange, false));
			}
			if (human.DamageState != null && human.DamageState.Stun > 0.5f) {
				bool crit = human.DamageState.Stun > 40f;
				_bioStatusCycles.Add(("EMP", $"{(int)human.DamageState.Stun}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			Atmosphere worldAtmos = human.WorldAtmosphere;
			if (worldAtmos != null && worldAtmos.PressureGassesAndLiquids.ToFloat() > 0.5f) {
				float tempC = worldAtmos.Temperature.ToFloat() - 273.15f;
				if (tempC < -30f || tempC > 75f) {
					bool crit = tempC < -60f || tempC > 95f;
					_bioStatusCycles.Add(("THRM", $"{tempC:0}°", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
				}
			}
		} else if (!robot && !flatline && human.DamageState != null) {
			if (damage > 0.05f) {
				int hpPct = Mathf.RoundToInt((1f - damage) * 100f);
				bool crit = damage > 0.55f;
				_bioStatusCycles.Add(("HP", $"{hpPct}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			if (human.OxygenQuality < 0.5f || human.DamageState.Oxygen > 5f) {
				bool crit = human.DamageState.Oxygen > 35f || GetAlertSeverity("OXYGEN") >= 2;
				_bioStatusCycles.Add(("HYP", zrilian ? "H2" : "O2", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			if (human.DamageState.Toxic > 0.5f) {
				bool crit = human.DamageState.Toxic > 40f;
				_bioStatusCycles.Add(("TOX", $"{(int)human.DamageState.Toxic}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			if (human.DamageState.Radiation > 0.5f) {
				bool crit = human.DamageState.Radiation > 40f;
				_bioStatusCycles.Add(("RAD", $"{(int)human.DamageState.Radiation}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
			if (human.DamageState.Stun > 0.5f) {
				bool crit = human.DamageState.Stun > 40f;
				_bioStatusCycles.Add(("STUN", $"{(int)human.DamageState.Stun}%", crit ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange, crit));
			}
		}

		// Sort critical statuses ahead of warnings while preserving relative order.
		if (_bioStatusCycles.Count > 1) {
			for (int i = 1; i < _bioStatusCycles.Count; i++) {
				var cur = _bioStatusCycles[i];
				int j = i - 1;
				while (j >= 0 && !_bioStatusCycles[j].IsCritical && cur.IsCritical) {
					_bioStatusCycles[j + 1] = _bioStatusCycles[j];
					j--;
				}
				_bioStatusCycles[j + 1] = cur;
			}
		}

		// Preempt the cycle immediately when a new status appears or escalates to critical.
		int preemptSlot = -1;
		for (int i = 0; i < _bioStatusCycles.Count; i++) {
			string key = _bioStatusCycles[i].Label;
			int sev = _bioStatusCycles[i].IsCritical ? 2 : 1;
			_lastBioStatusSeverity.TryGetValue(key, out int prevSev);
			if (sev > prevSev && preemptSlot < 0) {
				preemptSlot = i + 1;
			}
		}
		_lastBioStatusSeverity.Clear();
		for (int i = 0; i < _bioStatusCycles.Count; i++) {
			_lastBioStatusSeverity[_bioStatusCycles[i].Label] = _bioStatusCycles[i].IsCritical ? 2 : 1;
		}

		int totalSlots = 1 + _bioStatusCycles.Count;
		if (_bioStatusCycles.Count == 0) {
			_bioCycleIndex = 0;
			_bioCycleTimer = 0f;
		} else if (preemptSlot > 0) {
			_bioCycleIndex = preemptSlot;
			_bioCycleTimer = 0f;
		} else {
			if (_bioCycleIndex >= totalSlots) {
				_bioCycleIndex = 0;
				_bioCycleTimer = 0f;
			}
			if (!WorldManager.IsGamePaused) {
				_bioCycleTimer += Time.unscaledDeltaTime;
				if (_bioCycleTimer >= 1.35f) {
					_bioCycleTimer = 0f;
					_bioCycleIndex = (_bioCycleIndex + 1) % totalSlots;
				}
			}
		}

		if (_bioCycleIndex > 0) {
			var mod = _bioStatusCycles[_bioCycleIndex - 1];
			if (_ui.EcgBpmBadgeBg != null) _ui.EcgBpmBadgeBg.color = mod.Color;
			if (_ui.EcgBpmValue != null) {
				_ui.EcgBpmValue.fontSize = VisorHudBuilder.FontSecondary;
				_ui.EcgBpmValue.text = mod.SubLabel;
				_ui.EcgBpmValue.color = VisorHudBuilder.DarkInk;
			}
			if (_ui.EcgBpmUnit != null) {
				_ui.EcgBpmUnit.text = mod.Label;
				_ui.EcgBpmUnit.color = VisorHudBuilder.DarkInk;
			}
		} else {
			if (_ui.EcgBpmBadgeBg != null) _ui.EcgBpmBadgeBg.color = Color.clear;
			if (_ui.EcgBpmValue != null) {
				_ui.EcgBpmValue.fontSize = robot ? VisorHudBuilder.FontSecondary : VisorHudBuilder.FontPrimary;
				_ui.EcgBpmValue.text = flatline
					? "---"
					: robot
						? $"{Mathf.RoundToInt((1f - damage) * 100f)}%"
						: $"{Mathf.RoundToInt(_currentBpm)}";
				_ui.EcgBpmValue.color = ecgCol;
			}
			if (_ui.EcgBpmUnit != null) {
				_ui.EcgBpmUnit.text = robot ? "SYS" : "BPM";
				_ui.EcgBpmUnit.color = ecgCol == VisorHudBuilder.AmberPrimary ? VisorHudBuilder.AmberSecondary : ecgCol;
			}
		}
	}

	/// <summary>
	/// Returns the active severity (0 = none, 1 = warning, 2 = critical) for canonical alert <paramref name="familyKey"/>.
	/// </summary>
	private int GetAlertSeverity(string familyKey) =>
		_currentAlertSeverity.TryGetValue(familyKey, out int sev) ? sev : 0;

	/// <summary>
	/// Updates the contextual EVA jetpack flight brackets (vertical speed rail, velocity, thrust, and propellant).
	/// Fades in smoothly only while the jetpack is actively engaged.
	/// </summary>
	private void UpdateFlightTelemetry(Human human, bool helmetActive) {
		if (_ui.FlightRoot == null || _ui.FlightGroup == null) return;

		Jetpack jetpack = null;
		bool jetpackActive = helmetActive
			&& human != null
			&& human.TryGetJetpack(out jetpack)
			&& jetpack != null
			&& jetpack.JetPackActivate;

		float targetAlpha = jetpackActive ? 1f : 0f;
		_flightAlpha = Mathf.MoveTowards(_flightAlpha, targetAlpha, Time.unscaledDeltaTime * FlightFadeSpeed);

		if (_flightAlpha <= 0.001f) {
			if (_ui.FlightRoot.activeSelf) {
				_ui.FlightRoot.SetActive(false);
			}
			return;
		}

		if (!_ui.FlightRoot.activeSelf) {
			_ui.FlightRoot.SetActive(true);
		}
		_ui.FlightGroup.alpha = _flightAlpha;

		if (human == null) return;

		float vSpeed = _smoothedVelocity.y;
		float totalSpeed = _smoothedVelocity.magnitude;
		float halfRail = VisorHudBuilder.FlightRailHeight * 0.5f;
		float caretY = Mathf.Clamp(vSpeed / FlightMaxVSpeed, -1f, 1f) * halfRail;
		if (_ui.FlightVSpeedCaret != null) {
			Vector2 cp = _ui.FlightVSpeedCaret.anchoredPosition;
			cp.y = caretY;
			_ui.FlightVSpeedCaret.anchoredPosition = cp;
		}

		if (_ui.FlightVSpeedText != null) {
			_ui.FlightVSpeedText.text = vSpeed > 0.05f
				? $"+{vSpeed:0.0}"
				: vSpeed < -0.05f
					? $"{vSpeed:0.0}"
					: "0.0";
		}
		if (_ui.FlightSpeedText != null) {
			_ui.FlightSpeedText.text = FormatValueWithUnit($"{totalSpeed:0.0}", "m/s", VisorHudBuilder.AmberSecondary, unitSizePct: 82);
		}

		UpdateFlightVelocityVector(totalSpeed);

		if (jetpack != null) {
			float heightEff = human.MovementController != null ? Mathf.Clamp01(human.MovementController.HeightEfficiency) : 1f;
			float thrustRatio = Mathf.Clamp01(jetpack.OutputSetting * heightEff);
			int thrustPct = Mathf.RoundToInt(thrustRatio * 100f);
			if (_ui.FlightThrustText != null) {
				_ui.FlightThrustText.text = $"{thrustPct}%";
				_ui.FlightThrustText.color = heightEff < 0.55f
					? VisorHudBuilder.WarningOrange
					: VisorHudBuilder.AmberPrimary;
			}

			Color propCol = VisorHudBuilder.AmberPrimary;
			string propLabel = "--";
			if (jetpack.IsGasPowered) {
				if (jetpack.PropellentSlot != null
					&& jetpack.PropellentSlot.Contains(out GasCanister propCan)
					&& propCan.InternalAtmosphere != null) {
					float kPa = propCan.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
					propCol = kPa < 500f
						? VisorHudBuilder.CriticalRed
						: kPa < 1500f
							? VisorHudBuilder.WarningOrange
							: VisorHudBuilder.AmberPrimary;
					Color propTextCol = propCol != VisorHudBuilder.AmberPrimary ? propCol : VisorHudBuilder.AmberSecondary;
					propLabel = FormatValueWithUnit($"{kPa * 0.001f:0.0}", "MPa", propTextCol, unitSizePct: 82);
				} else {
					propLabel = "EMPTY";
					propCol = VisorHudBuilder.CriticalRed;
				}
			} else if (jetpack is JetpackElectric elecJet && elecJet.Battery != null) {
				float batRatio = Mathf.Clamp01(elecJet.Battery.PowerRatio);
				propLabel = $"{Mathf.RoundToInt(batRatio * 100f)}%";
				propCol = batRatio < 0.10f
					? VisorHudBuilder.CriticalRed
					: batRatio < 0.25f
						? VisorHudBuilder.WarningOrange
						: VisorHudBuilder.AmberPrimary;
			}

			if (_ui.FlightPropFill != null) {
				_ui.FlightPropFill.sizeDelta = new Vector2(3.5f, Mathf.Max(1f, VisorHudBuilder.FlightRailHeight * thrustRatio));
			}
			if (_ui.FlightPropFillImage != null) _ui.FlightPropFillImage.color = propCol;
			if (_ui.FlightThrusterIcon != null) _ui.FlightThrusterIcon.color = propCol;
			if (_ui.FlightPropText != null) {
				_ui.FlightPropText.text = propLabel;
				_ui.FlightPropText.color = propCol != VisorHudBuilder.AmberPrimary ? propCol : VisorHudBuilder.AmberSecondary;
			}
		}
	}

	/// <summary>
	/// Projects the player's 3D velocity vector into camera space to position a prograde or retrograde
	/// flight-path marker on the visor canvas while moving under jetpack thrust.
	/// </summary>
	private void UpdateFlightVelocityVector(float totalSpeed) {
		if (_ui.FlightVectorRect == null || _ui.FlightVectorIcon == null) return;

		Camera cam = Camera.main;
		float visibility = Mathf.Clamp01((totalSpeed - 0.25f) / 0.75f);
		if (cam == null || visibility <= 0.01f) {
			_ui.FlightVectorIcon.color = Color.clear;
			return;
		}

		Vector3 localDir = cam.transform.InverseTransformDirection(_smoothedVelocity / totalSpeed);
		bool retrograde = localDir.z < -0.15f;
		Vector3 projDir = retrograde ? -localDir : localDir;

		float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
		float halfHeight = _ui.Host.ReferenceHeight * 0.5f;
		float focal = halfHeight / Mathf.Max(0.1f, Mathf.Tan(halfFovRad));
		float z = Mathf.Max(0.25f, projDir.z);
		Vector2 screenPos = new(projDir.x / z * focal, projDir.y / z * focal);
		if (screenPos.magnitude > FlightVectorMaxRadius) {
			screenPos = screenPos.normalized * FlightVectorMaxRadius;
		}

		_ui.FlightVectorRect.anchoredPosition = screenPos;
		_ui.FlightVectorIcon.sprite = retrograde ? VisorIconSprites.Retrograde : VisorIconSprites.Prograde;
		Color baseCol = retrograde ? VisorHudBuilder.WarningOrange : VisorHudBuilder.AmberPrimary;
		_ui.FlightVectorIcon.color = new Color(baseCol.r, baseCol.g, baseCol.b, visibility * 0.85f);
	}

	/// <summary>
	/// Updates the bottom-left Suit hardware telemetry block: internal atmos on line 1 plus a single
	/// horizontal status strip on line 2 (Battery pips, Air &amp; Waste pressures, and Filter when low/empty).
	/// </summary>
	private void UpdateSuitTelemetry(ISuit suit) {
		if (suit == null) return;

		Atmosphere internalAtmos = suit.InternalAtmosphere;
		if (internalAtmos != null) {
			float kPa = internalAtmos.PressureGassesAndLiquids.ToFloat();
			float tempC = internalAtmos.Temperature.ToFloat() - 273.15f;
			StatusUpdates su = StatusUpdates.Instance;
			bool zrilian = _appliedSpecies == SpeciesClass.Zrilian;

			Color pCol = kPa < 20f || kPa > 250f
				|| PlayerStateHelper.IsStatusActive(su?.PressureLowCritical)
				|| PlayerStateHelper.IsStatusActive(su?.PressureHighCritical)
				? VisorHudBuilder.CriticalRed
				: kPa < 50f || kPa > 150f
					|| PlayerStateHelper.IsStatusActive(su?.PressureLowWarning)
					|| PlayerStateHelper.IsStatusActive(su?.PressureHighWarning)
					? VisorHudBuilder.WarningOrange
					: VisorHudBuilder.AmberPrimary;

			float lowCrit = zrilian ? -18f : 0f;
			float lowWarn = zrilian ? -5f : 10f;
			float highWarn = zrilian ? 62f : 38f;
			float highCrit = zrilian ? 76f : 50f;

			Color tCol = tempC < lowCrit || tempC > highCrit
				|| PlayerStateHelper.IsStatusActive(su?.TemperatureLowCritical)
				|| PlayerStateHelper.IsStatusActive(su?.TemperatureHighCritical)
				? VisorHudBuilder.CriticalRed
				: tempC < lowWarn || tempC > highWarn
					|| PlayerStateHelper.IsStatusActive(su?.TemperatureLowWarning)
					|| PlayerStateHelper.IsStatusActive(su?.TemperatureHighWarning)
					? VisorHudBuilder.WarningOrange
					: VisorHudBuilder.AmberPrimary;

			_ui.SuitPressure.color = pCol;
			_ui.SuitPressure.text = FormatValueWithUnit($"{kPa:0}", "kPa", pCol, unitSizePct: 72);
			_ui.SuitTemp.color = tCol;
			_ui.SuitTemp.text = FormatValueWithUnit($"{tempC:0}", "°C", tCol, unitSizePct: 74, spaceBeforeUnit: false);
		} else {
			_ui.SuitPressure.color = VisorHudBuilder.CriticalRed;
			_ui.SuitPressure.text = FormatValueWithUnit("--", "kPa", VisorHudBuilder.CriticalRed, unitSizePct: 72);
			_ui.SuitTemp.color = VisorHudBuilder.CriticalRed;
			_ui.SuitTemp.text = FormatValueWithUnit("--", "°C", VisorHudBuilder.CriticalRed, unitSizePct: 74, spaceBeforeUnit: false);
		}

		// Battery (percentage -> 5 pips)
		float batRatio = suit.Battery != null ? Mathf.Clamp01(suit.Battery.PowerRatio) : 0f;
		Color batCol = batRatio < 0.10f
			? VisorHudBuilder.CriticalRed
			: batRatio < 0.25f
				? VisorHudBuilder.WarningOrange
				: VisorHudBuilder.AmberPrimary;
		_ui.BatteryItem.SetPips(batRatio, batCol);

		// Breathing air tank (pressure -> direct number with subordinate unit)
		bool airPresent = suit.AirTank != null && suit.AirTank.InternalAtmosphere != null;
		if (airPresent) {
			float airKpa = suit.AirTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
			Color airCol = airKpa < 500f
				? VisorHudBuilder.CriticalRed
				: airKpa < 1500f
					? VisorHudBuilder.WarningOrange
					: VisorHudBuilder.AmberPrimary;
			string airText = airKpa >= 1000f
				? FormatValueWithUnit($"{airKpa * 0.001f:0.0}", "MPa", airCol, unitSizePct: 78)
				: FormatValueWithUnit($"{airKpa:0}", "kPa", airCol, unitSizePct: 78);
			_ui.AirItem.SetText(airText, airCol);
		} else {
			_ui.AirItem.SetText("--", VisorHudBuilder.CriticalRed);
		}

		// Waste tank (pressure -> direct number with subordinate unit)
		if (suit.HasWasteTankSlot) {
			_ui.WasteItem.Root.SetActive(true);
			if (suit.WasteTank != null && suit.WasteTank.InternalAtmosphere != null) {
				float wasteKpa = suit.WasteTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
				float maxWaste = suit.WasteMaxPressure.ToFloat();
				float wasteRatio = maxWaste > 0.01f ? wasteKpa / maxWaste : 0f;
				Color wasteCol = wasteRatio > 0.90f
					? VisorHudBuilder.CriticalRed
					: wasteRatio > 0.65f
						? VisorHudBuilder.WarningOrange
						: VisorHudBuilder.AmberPrimary;
				string wasteText = wasteKpa >= 1000f
					? FormatValueWithUnit($"{wasteKpa * 0.001f:0.0}", "MPa", wasteCol, unitSizePct: 78)
					: FormatValueWithUnit($"{wasteKpa:0}", "kPa", wasteCol, unitSizePct: 78);
				_ui.WasteItem.SetText(wasteText, wasteCol);
			} else {
				_ui.WasteItem.SetText("--", VisorHudBuilder.WarningOrange);
			}
		} else if (_ui.WasteItem.Root.activeSelf) {
			_ui.WasteItem.Root.SetActive(false);
		}

		// HARM Suit / coolant-equipped suit canister temperature readout (AmberSecondary when nominal so cabin temp leads)
		bool hasCoolantSlot = suit is SuitBase suitBase
			&& suitBase.HasCoolantTankSlot
			&& suitBase.CoolantTankSlot != null
			&& !ReferenceEquals(suitBase.CoolantTankSlot, suitBase.AirTankSlot)
			&& !ReferenceEquals(suitBase.CoolantTankSlot, suitBase.WasteTankSlot);
		if (hasCoolantSlot) {
			SuitBase sb = (SuitBase)suit;
			_ui.CoolantItem.Root.SetActive(true);
			GasCanister coolant = sb.CoolantTank;
			if (coolant != null && !coolant.IsBroken && coolant.InternalAtmosphere != null
				&& coolant.InternalAtmosphere.TotalMoles.ToFloat() > 0.001f) {
				float coolC = coolant.InternalAtmosphere.Temperature.ToFloat() - 273.15f;
				Color coolCol = sb.IsCoolantCritical()
					? VisorHudBuilder.CriticalRed
					: sb.IsCoolantWarning()
						? VisorHudBuilder.WarningOrange
						: VisorHudBuilder.AmberSecondary;
				_ui.CoolantItem.SetText(FormatValueWithUnit($"{coolC:0}", "°C", coolCol, unitSizePct: 78, spaceBeforeUnit: false), coolCol);
			} else {
				_ui.CoolantItem.SetText("--", VisorHudBuilder.CriticalRed);
			}
		} else if (_ui.CoolantItem.Root.activeSelf) {
			_ui.CoolantItem.Root.SetActive(false);
		}

		// Filter warning item (only when low or empty)
		bool showFilter = suit.EmptyFilter || suit.LowFilter;
		_ui.FilterItem.Root.SetActive(showFilter);
		if (showFilter) {
			_ui.FilterItem.SetText(
				suit.EmptyFilter ? "EMPTY" : "LOW",
				suit.EmptyFilter ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange
			);
		}
	}

	/// <summary>
	/// Swaps species-appropriate icons (applying complexity-aware optical heights and shared stacked slot widths)
	/// and section headers for Human (O2/CO2), Zrilian (H2/N2O), or Robot/Droid (Diagnostics + Battery/LogicChip).
	/// </summary>
	private void ApplySpeciesIcons(Human human) {
		if (human == null || _ui == null) return;
		SpeciesClass species = human.SpeciesClass;
		if (species == _appliedSpecies) return;
		_appliedSpecies = species;

		bool isZrilian = species == SpeciesClass.Zrilian;
		bool isRobot = species == SpeciesClass.Robot;

		if (_ui.BiometricsHeader != null) {
			_ui.BiometricsHeader.text = isRobot ? "DIAGNOSTICS" : "BIOMETRICS";
		}
		if (_ui.AirItem != null) {
			_ui.AirItem.SetIcon(isZrilian ? VisorIconSprites.AirH2 : VisorIconSprites.AirO2, opticalHeight: 15.5f);
		}
		if (_ui.WasteItem != null) {
			_ui.WasteItem.SetIcon(
				isZrilian ? VisorIconSprites.WasteN2O : VisorIconSprites.WasteCO2,
				opticalHeight: isZrilian ? 15.0f : 16.5f
			);
		}
		if (isRobot) {
			_ui.FoodItem?.SetIcon(VisorIconSprites.Battery, opticalHeight: 14.5f, minSlotWidth: 15.5f);
			_ui.WaterItem?.SetIcon(VisorIconSprites.LogicChip, opticalHeight: 15.5f, minSlotWidth: 15.5f);
		} else {
			_ui.FoodItem?.SetIcon(VisorIconSprites.Food, opticalHeight: 15.0f, minSlotWidth: 13.0f);
			_ui.WaterItem?.SetIcon(VisorIconSprites.Water, opticalHeight: 13.0f, minSlotWidth: 13.0f);
		}
	}

	/// <summary>
	/// Updates the single-line Biometrics/Diagnostics row (ECG + Food/Water pips, or Droid Battery/Chassis pips).
	/// </summary>
	private void UpdateBiometricsTelemetry(Human human) {
		if (human == null) return;

		if (human.SpeciesClass == SpeciesClass.Robot) {
			float damageRatio = PlayerStateHelper.GetPeakOrganDamageRatio(human);
			float robotBat = human.RobotBattery != null ? Mathf.Clamp01(human.RobotBattery.PowerRatio) : 0f;
			bool usingAux = PlayerStateHelper.IsUsingHandheldAuxBattery(human);
			float integrity = 1f - damageRatio;
			Color batCol = robotBat < 0.10f
				? VisorHudBuilder.CriticalRed
				: (robotBat < 0.25f || usingAux)
					? VisorHudBuilder.WarningOrange
					: VisorHudBuilder.AmberPrimary;
			Color chCol = damageRatio > 0.50f
				? VisorHudBuilder.CriticalRed
				: damageRatio > 0.05f
					? VisorHudBuilder.WarningOrange
					: VisorHudBuilder.AmberPrimary;

			_ui.FoodItem.Root.SetActive(true);
			_ui.WaterItem.Root.SetActive(true);
			_ui.FoodItem.SetPips(robotBat, batCol);
			_ui.WaterItem.SetPips(integrity, chCol);
			return;
		}

		float foodRatio = Mathf.Clamp01(human.NutritionRatio);
		float waterRatio = Mathf.Clamp01(human.HydrationRatio);
		Color foodCol = foodRatio < 0.15f
			? VisorHudBuilder.CriticalRed
			: foodRatio < 0.30f
				? VisorHudBuilder.WarningOrange
				: VisorHudBuilder.AmberPrimary;
		Color waterCol = waterRatio < 0.15f
			? VisorHudBuilder.CriticalRed
			: waterRatio < 0.30f
				? VisorHudBuilder.WarningOrange
				: VisorHudBuilder.AmberPrimary;

		_ui.FoodItem.Root.SetActive(true);
		_ui.WaterItem.Root.SetActive(true);
		_ui.FoodItem.SetPips(foodRatio, foodCol);
		_ui.WaterItem.SetPips(waterRatio, waterCol);
	}

	/// <summary>
	/// Updates the bottom-right external world pressure, temperature (calm amber while within the
	/// worn suit's operating envelope, shifting orange/red only near or past suit limits), the
	/// line-integrated <c>NOMINAL</c> / <c>EVA</c> / <c>DANGER</c> pill, and the mission clock.
	/// </summary>
	private void UpdateExternalTelemetry(Human human, ISuit suit, GasMask closedEvaHelmet) {
		if (_ui.ExternalClock != null) {
			uint day = WorldManager.DaysPast + 1;
			float tod = Mathf.Repeat(OrbitalSimulation.TimeOfDay, 1f);
			int totalMinutes = Mathf.FloorToInt(tod * 1440f);
			int hours = (totalMinutes / 60) % 24;
			int minutes = totalMinutes % 60;
			_ui.ExternalClock.text = $"<size=84%><color=#FFA62EB4>DAY {day}</color></size>  {hours:00}:{minutes:00}";
		}

		bool robot = human != null && human.SpeciesClass == SpeciesClass.Robot;
		bool zrilian = human != null && human.SpeciesClass == SpeciesClass.Zrilian;
		bool sealedEva = robot || (suit != null && closedEvaHelmet != null);
		GetSuitEnvelope(suit, closedEvaHelmet, robot, out float warnP, out float critP, out float warnLowT, out float critLowT, out float warnHighT, out float critHighT);

		Atmosphere worldAtmos = human?.WorldAtmosphere;
		bool isVacuum = worldAtmos == null || worldAtmos.PressureGassesAndLiquids.ToFloat() < 0.1f;

		int pSev = 0; // 0 = within spec, 1 = approaching limit, 2 = exceeding limit
		int tSev = 0;
		bool unsuitedSafe;

		if (isVacuum) {
			_ui.ExternalPressure.text = "<size=92%>VACUUM</size>";
			if (_ui.ExternalTemp.gameObject.activeSelf) {
				_ui.ExternalTemp.gameObject.SetActive(false);
			}

			// Vacuum is normal only when fully sealed in suit + EVA helmet (or Droid); exposed head/body is critical.
			pSev = sealedEva ? 0 : 2;
			_ui.ExternalPressure.color = pSev == 2 ? VisorHudBuilder.CriticalRed : VisorHudBuilder.AmberPrimary;
			unsuitedSafe = robot;
		} else {
			if (!_ui.ExternalTemp.gameObject.activeSelf) {
				_ui.ExternalTemp.gameObject.SetActive(true);
			}
			float kPa = worldAtmos.PressureGassesAndLiquids.ToFloat();
			float tempC = worldAtmos.Temperature.ToFloat() - 273.15f;

			if (!sealedEva) {
				float unsuitedCritLow = zrilian ? -20f : -10f;
				float unsuitedWarnLow = zrilian ? -8f : 5f;
				float unsuitedWarnHigh = zrilian ? 62f : 35f;
				float unsuitedCritHigh = zrilian ? 78f : 55f;
				pSev = (kPa < 20f || kPa > 220f) ? 2 : (kPa < 60f || kPa > 140f) ? 1 : 0;
				tSev = (tempC < unsuitedCritLow || tempC > unsuitedCritHigh) ? 2
					: (tempC < unsuitedWarnLow || tempC > unsuitedWarnHigh) ? 1 : 0;
			} else {
				pSev = kPa > critP ? 2 : kPa > warnP ? 1 : 0;
				tSev = (tempC < critLowT || tempC > critHighT) ? 2 : (tempC < warnLowT || tempC > warnHighT) ? 1 : 0;
			}

			Color pCol = SeverityToTextColor(pSev);
			Color tCol = SeverityToTextColor(tSev);
			_ui.ExternalPressure.color = pCol;
			_ui.ExternalTemp.color = tCol;
			_ui.ExternalPressure.text = kPa >= 1000f
				? FormatValueWithUnit($"{kPa * 0.001f:0.0}", "MPa", pCol, unitSizePct: 72)
				: FormatValueWithUnit($"{kPa:0}", "kPa", pCol, unitSizePct: 72);
			_ui.ExternalTemp.text = FormatValueWithUnit($"{tempC:0}", "°C", tCol, unitSizePct: 74, spaceBeforeUnit: false);
			unsuitedSafe = robot
				? (tempC >= -30f && tempC <= 65f)
				: zrilian
					? (kPa >= 60f && kPa <= 140f && tempC >= -12f && tempC <= 60f)
					: (kPa >= 60f && kPa <= 140f && tempC >= 5f && tempC <= 35f);
		}

		int suitSev = Mathf.Max(pSev, tSev);
		ApplyExternalStatusPill(suitSev, unsuitedSafe);
	}

	/// <summary>
	/// Returns external pressure (kPa) and temperature (°C) warning/critical limits bounded by the weaker
	/// of the worn suit and closed EVA helmet (supporting mixed suit/helmet combinations).
	/// </summary>
	private static void GetSuitEnvelope(
		ISuit suit,
		GasMask closedEvaHelmet,
		bool robot,
		out float warnPressureKpa,
		out float critPressureKpa,
		out float warnLowTempC,
		out float critLowTempC,
		out float warnHighTempC,
		out float critHighTempC
	) {
		if (robot) {
			warnPressureKpa = 400f;
			critPressureKpa = 600f;
			warnLowTempC = -40f;
			critLowTempC = -80f;
			warnHighTempC = 70f;
			critHighTempC = 110f;
			return;
		}

		int suitTier = suit is HARMSuit ? 2
			: (suit is HardSuit || suit is AdvancedSuit || suit is InsulatedSuit || suit is AdvancedACSuit) ? 1
			: 0;
		int helmetTier = closedEvaHelmet is HarmSuitHelmet ? 2
			: (closedEvaHelmet != null && closedEvaHelmet.PrefabHash == HardsuitHelmetHash) ? 1
			: 0;
		int effectiveTier = Mathf.Min(suitTier, helmetTier);

		switch (effectiveTier) {
		case 2:
			warnPressureKpa = 400f;
			critPressureKpa = 550f;
			warnLowTempC = -220f;
			critLowTempC = -255f;
			warnHighTempC = 480f;
			critHighTempC = 600f;
			break;
		case 1:
			warnPressureKpa = 260f;
			critPressureKpa = 360f;
			warnLowTempC = -180f;
			critLowTempC = -230f;
			warnHighTempC = 240f;
			critHighTempC = 320f;
			break;
		default:
			warnPressureKpa = 180f;
			critPressureKpa = 260f;
			warnLowTempC = -120f;
			critLowTempC = -160f;
			warnHighTempC = 110f;
			critHighTempC = 160f;
			break;
		}
	}

	/// <summary>
	/// Maps a suit-envelope severity (0 = within spec, 1 = approaching limit, 2 = exceeding limit)
	/// to its visor readout text colour.
	/// </summary>
	private static Color SeverityToTextColor(int severity) =>
		severity >= 2 ? VisorHudBuilder.CriticalRed
			: severity == 1 ? VisorHudBuilder.WarningOrange
				: VisorHudBuilder.AmberPrimary;

	/// <summary>
	/// Formats a primary/secondary numeric readout with a smaller, softer unit suffix so hero numerals lead visually.
	/// </summary>
	private static string FormatValueWithUnit(
		string value,
		string unit,
		Color baseColor,
		int unitSizePct = 74,
		bool spaceBeforeUnit = true
	) {
		Color unitCol = new(baseColor.r, baseColor.g, baseColor.b, baseColor.a * 0.78f);
		string hex = ColorUtility.ToHtmlStringRGBA(unitCol);
		string sep = spaceBeforeUnit ? " " : string.Empty;
		return $"{value}{sep}<size={unitSizePct}%><color=#{hex}>{unit}</color></size>";
	}

	/// <summary>
	/// Updates the flush solid <c>NOMINAL</c> / <c>EVA</c> / <c>DANGER</c> status tab and divider rule.
	/// </summary>
	private void ApplyExternalStatusPill(int suitSeverity, bool unsuitedSafe) {
		if (_ui.ExternalStatusLabel == null || _ui.ExternalStatusBg == null) return;

		string text;
		Color bg;
		Color fg;
		Color ruleCol;

		if (suitSeverity >= 2) {
			text = "DANGER";
			bg = VisorHudBuilder.CriticalRed;
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.CriticalRed;
		} else if (suitSeverity == 1) {
			text = "DANGER";
			bg = VisorHudBuilder.WarningOrange;
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.WarningOrange;
		} else if (!unsuitedSafe) {
			text = "EVA";
			bg = VisorHudBuilder.AmberPrimary;
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.AmberDim;
		} else {
			text = "NOMINAL";
			bg = UiTheme.Rgb(255, 172, 52, 0.72f);
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.AmberDim;
		}

		_ui.ExternalStatusLabel.text = text;
		_ui.ExternalStatusLabel.color = fg;
		_ui.ExternalStatusBg.color = bg;
		if (_ui.ExternalRuleLeft != null) _ui.ExternalRuleLeft.color = ruleCol;
	}
}
