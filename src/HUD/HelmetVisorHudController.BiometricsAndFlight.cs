// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Biometric ECG, Droid diagnostics, status badge cycling, and EVA jetpack flight telemetry partial
/// for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed partial class HelmetVisorHudController {
	/// <summary>
	/// Drives the live-sweeping ECG heart-rate oscilloscope and BPM/status badge, locked to the same
	/// physiological BPM model as <see cref="SensoryStateTracker"/> (or the Droid system bus clock).
	/// </summary>
	private void UpdateEcgMonitor(Human human, float solarEmIntensity) {
		if (_ui.EcgGraphic == null || !human.IsAlive()) return;

		bool robot = human.SpeciesClass == SpeciesClass.Robot;
		bool zrilian = human.SpeciesClass == SpeciesClass.Zrilian;
		EcgWaveformGraphic.WaveformMode waveMode = robot
			? EcgWaveformGraphic.WaveformMode.Robot
			: zrilian
				? EcgWaveformGraphic.WaveformMode.Zrilian
				: EcgWaveformGraphic.WaveformMode.Human;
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

		bool calibrating = IsColdBootCalibrating;
		if (!WorldManager.IsGamePaused) {
			float dt = Time.unscaledDeltaTime;
			if (!syncedFromSensory) {
				_currentBpm = PlayerStateHelper.StepBpm(_currentBpm, targetBpm, dt, flatline);
			}
			_ui.EcgGraphic.Tick(dt, _currentBpm, flatline, waveMode, waveAmplitude, busNoise, calibrating);
		}

		if (calibrating) {
			_ui.EcgGraphic.color = VisorHudBuilder.AmberPrimary;
			if (_ui.EcgBpmBadgeBg != null) _ui.EcgBpmBadgeBg.color = Color.clear;
			SetBioBadge("CAL", "POST", VisorHudBuilder.FontSecondary, VisorHudBuilder.AmberPrimary, VisorHudBuilder.AmberSecondary);
			_bioCycleIndex = 0;
			_bioCycleTimer = 0f;
			return;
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

		_ui.EcgGraphic.color = ecgCol;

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
	/// Alternates the ECG numeric badge between live BPM/SYS and active biometric or diagnostic status badges.
	/// </summary>
	private void UpdateBioStatusBadgeCycle(Human human, bool robot, bool zrilian, bool flatline, float damage, Color ecgCol) {
		_bioStatusCycles.Clear();
		if (robot && !flatline) {
			CollectRobotBioStatuses(human, damage);
		} else if (!robot && !flatline && human.DamageState != null) {
			CollectOrganicBioStatuses(human, zrilian, damage);
		}

		AdvanceBioStatusCycle();
		RenderBioStatusBadge(robot, flatline, damage, ecgCol);
	}

	/// <summary>
	/// Appends active Droid hardware, thermal, and EMP fault badges to <see cref="_bioStatusCycles"/>.
	/// </summary>
	private void CollectRobotBioStatuses(Human human, float damage) {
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
	}

	/// <summary>
	/// Appends active organic injury, hypoxia, toxin, radiation, and stun badges to <see cref="_bioStatusCycles"/>.
	/// </summary>
	private void CollectOrganicBioStatuses(Human human, bool zrilian, float damage) {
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

	/// <summary>
	/// Prioritises critical statuses, handles severity escalation preemption, and steps the display cycle timer.
	/// </summary>
	private void AdvanceBioStatusCycle() {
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
	}

	/// <summary>
	/// Renders either the currently selected status badge or the live BPM/SYS numeric readout.
	/// </summary>
	private void RenderBioStatusBadge(bool robot, bool flatline, float damage, Color ecgCol) {
		if (_bioCycleIndex > 0) {
			var mod = _bioStatusCycles[_bioCycleIndex - 1];
			if (_ui.EcgBpmBadgeBg != null) _ui.EcgBpmBadgeBg.color = mod.Color;
			SetBioBadge(mod.SubLabel, mod.Label, VisorHudBuilder.FontSecondary, VisorHudBuilder.DarkInk, VisorHudBuilder.DarkInk);
			return;
		}

		if (_ui.EcgBpmBadgeBg != null) _ui.EcgBpmBadgeBg.color = Color.clear;
		string valueText;
		if (flatline) {
			valueText = "---";
		} else if (robot) {
			int sysPct = Mathf.RoundToInt((1f - damage) * 100f);
			if (sysPct != _lastDisplayedBpm) {
				_lastDisplayedBpm = sysPct;
				_lastDisplayedBpmText = $"{sysPct}%";
			}
			valueText = _lastDisplayedBpmText;
		} else {
			int bpmInt = Mathf.RoundToInt(_currentBpm);
			if (bpmInt != _lastDisplayedBpm) {
				_lastDisplayedBpm = bpmInt;
				_lastDisplayedBpmText = bpmInt.ToString();
			}
			valueText = _lastDisplayedBpmText;
		}
		Color unitCol = ecgCol == VisorHudBuilder.AmberPrimary ? VisorHudBuilder.AmberSecondary : ecgCol;
		SetBioBadge(valueText, robot ? "SYS" : "BPM", robot ? VisorHudBuilder.FontSecondary : VisorHudBuilder.FontPrimary, ecgCol, unitCol);
	}

	/// <summary>
	/// Updates the ECG badge value and unit labels only when text changes to avoid per-frame TMP mesh dirtiness.
	/// </summary>
	private void SetBioBadge(string valueText, string unitText, float valueFontSize, Color valueColor, Color unitColor) {
		if (_ui.EcgBpmValue != null) {
			_ui.EcgBpmValue.fontSize = valueFontSize;
			if (_ui.EcgBpmValue.text != valueText) {
				_ui.EcgBpmValue.text = valueText;
			}
			_ui.EcgBpmValue.color = valueColor;
		}
		if (_ui.EcgBpmUnit != null) {
			if (_ui.EcgBpmUnit.text != unitText) {
				_ui.EcgBpmUnit.text = unitText;
			}
			_ui.EcgBpmUnit.color = unitColor;
		}
	}

	/// <summary>
	/// Returns the active severity (0 = none, 1 = warning, 2 = critical) for canonical alert <paramref name="familyKey"/>.
	/// </summary>
	private int GetAlertSeverity(string familyKey) =>
		_currentAlertSeverity.TryGetValue(familyKey, out int sev) ? sev : 0;

	/// <summary>
	/// Swaps species-appropriate icons (applying complexity-aware optical heights and shared stacked slot widths)
	/// and section headers for Human (O2/CO2), Zrilian (H2/N2O), or Robot/Droid (Diagnostics + Battery/LogicChip).
	/// </summary>
	private void ApplySpeciesIcons(Human human) {
		if (!human.IsAlive() || _ui == null) return;
		SpeciesClass species = human.SpeciesClass;
		if (species == _appliedSpecies) return;
		_appliedSpecies = species;
		_lastDisplayedBpm = -1;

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
		if (!human.IsAlive()) return;

		if (IsColdBootCalibrating) {
			float lamp = ColdBootLampTestRatio;
			_ui.FoodItem.Root.SetActive(true);
			_ui.WaterItem.Root.SetActive(true);
			_ui.FoodItem.SetPips(lamp, VisorHudBuilder.AmberPrimary);
			_ui.WaterItem.SetPips(lamp, VisorHudBuilder.AmberPrimary);
			return;
		}

		if (human.SpeciesClass == SpeciesClass.Robot) {
			float damageRatio = PlayerStateHelper.GetPeakOrganDamageRatio(human);
			float robotBat = human.RobotBattery.IsAlive() ? Mathf.Clamp01(human.RobotBattery.PowerRatio) : 0f;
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
	/// Updates the contextual EVA jetpack flight brackets (vertical speed rail, velocity, thrust, and propellant).
	/// Fades in smoothly only while the jetpack is actively engaged.
	/// </summary>
	private void UpdateFlightTelemetry(Human human, bool helmetActive) {
		if (_ui.FlightRoot == null || _ui.FlightGroup == null) return;

		Jetpack jetpack = null;
		bool jetpackActive = helmetActive
			&& human.IsAlive()
			&& human.TryGetJetpack(out jetpack)
			&& jetpack.IsAlive()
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

		if (!human.IsAlive()) return;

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
			string nextVSpeed = vSpeed > 0.05f
				? $"+{vSpeed:0.0}"
				: vSpeed < -0.05f
					? $"{vSpeed:0.0}"
					: "0.0";
			if (_ui.FlightVSpeedText.text != nextVSpeed) {
				_ui.FlightVSpeedText.text = nextVSpeed;
			}
		}
		if (_ui.FlightSpeedText != null) {
			string nextSpeed = FormatValueWithUnit($"{totalSpeed:0.0}", "m/s", VisorHudBuilder.AmberSecondary, unitSizePct: 82);
			if (_ui.FlightSpeedText.text != nextSpeed) {
				_ui.FlightSpeedText.text = nextSpeed;
			}
		}

		UpdateFlightVelocityVector(totalSpeed);

		if (jetpack.IsAlive()) {
			float heightEff = human.MovementController != null ? Mathf.Clamp01(human.MovementController.HeightEfficiency) : 1f;
			float thrustRatio = Mathf.Clamp01(jetpack.OutputSetting * heightEff);
			int thrustPct = Mathf.RoundToInt(thrustRatio * 100f);
			if (_ui.FlightThrustText != null) {
				string nextThrust = $"{thrustPct}%";
				if (_ui.FlightThrustText.text != nextThrust) {
					_ui.FlightThrustText.text = nextThrust;
				}
				_ui.FlightThrustText.color = heightEff < 0.55f
					? VisorHudBuilder.WarningOrange
					: VisorHudBuilder.AmberPrimary;
			}

			Color propCol = VisorHudBuilder.AmberPrimary;
			string propLabel = "--";
			if (jetpack.IsGasPowered) {
				if (jetpack.PropellentSlot != null
					&& jetpack.PropellentSlot.Contains(out GasCanister propCan)
					&& propCan.IsAlive()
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
			} else if (jetpack is JetpackElectric elecJet && elecJet.Battery.IsAlive()) {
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
				if (_ui.FlightPropText.text != propLabel) {
					_ui.FlightPropText.text = propLabel;
				}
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

		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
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
}
