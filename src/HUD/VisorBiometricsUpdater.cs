// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Drives the live-sweeping ECG heart-rate oscilloscope, species icon adaptation,
/// status badge cycling, and Food/Water or Battery/Chassis pips for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed class VisorBiometricsUpdater {
	private readonly List<(string Label, string SubLabel, Color Color, bool IsCritical)> _bioStatusCycles = new(4);
	private readonly Dictionary<string, int> _lastBioStatusSeverity = new();

	private float _currentBpm = 70f;
	private float _bioCycleTimer;
	private int _bioCycleIndex;
	private int _lastDisplayedBpm = -1;
	private string _lastDisplayedBpmText = string.Empty;
	private SpeciesClass _appliedSpecies;

	/// <summary>Currently applied player species class.</summary>
	public SpeciesClass AppliedSpecies => _appliedSpecies;

	/// <summary>Resets cached species icons after a rig rebuild.</summary>
	public void ResetForRigRebuild() {
		_appliedSpecies = SpeciesClass.None;
	}

	/// <summary>Resets all per-session biometrics state on world teardown.</summary>
	public void Reset() {
		_bioStatusCycles.Clear();
		_lastBioStatusSeverity.Clear();
		_currentBpm = 70f;
		_bioCycleTimer = 0f;
		_bioCycleIndex = 0;
		_lastDisplayedBpm = -1;
		_lastDisplayedBpmText = string.Empty;
		_appliedSpecies = SpeciesClass.None;
	}

	/// <summary>
	/// Drives the live-sweeping ECG heart-rate oscilloscope and BPM/status badge.
	/// </summary>
	public void UpdateEcgMonitor(
		VisorHudBuilder.HudElements ui,
		Human human,
		Vector3 smoothedVelocity,
		float solarEmIntensity,
		bool isCalibrating,
		Func<string, int> getAlertSeverity
	) {
		if (ui.EcgGraphic == null || !human.IsAlive()) return;

		bool robot = human.SpeciesClass == SpeciesClass.Robot;
		bool zrilian = human.SpeciesClass == SpeciesClass.Zrilian;
		EcgWaveformGraphic.WaveformMode waveMode = ResolveWaveformMode(robot, zrilian);
		float damage = PlayerStateHelper.GetPeakOrganDamageRatio(human);
		bool flatline = human.IsDead || damage >= 0.999f;

		RobotBusSample sample = EvaluateWaveformSample(human, robot, flatline, damage, smoothedVelocity, solarEmIntensity, out bool syncedFromSensory);
		TickWaveform(ui, sample, flatline, waveMode, isCalibrating, syncedFromSensory);

		if (isCalibrating) {
			RenderCalibratingBadge(ui);
			return;
		}

		Color ecgCol = ResolveEcgColor(robot, zrilian, flatline, damage, sample.Warn, sample.Crit);
		ui.EcgGraphic.color = ecgCol;
		UpdateBioStatusBadgeCycle(ui, human, robot, zrilian, flatline, damage, ecgCol, getAlertSeverity);
	}

	/// <summary>
	/// Swaps species-appropriate icons and section headers for Human, Zrilian, or Robot/Droid.
	/// </summary>
	public void ApplySpeciesIcons(VisorHudBuilder.HudElements ui, Human human) {
		if (VisorBiometricsPipsUpdater.ApplySpeciesIconsIfChanged(ui, human, ref _appliedSpecies)) {
			_lastDisplayedBpm = -1;
		}
	}

	private static EcgWaveformGraphic.WaveformMode ResolveWaveformMode(bool robot, bool zrilian) {
		if (robot) return EcgWaveformGraphic.WaveformMode.Robot;
		if (zrilian) return EcgWaveformGraphic.WaveformMode.Zrilian;
		return EcgWaveformGraphic.WaveformMode.Human;
	}

	private RobotBusSample EvaluateWaveformSample(
		Human human,
		bool robot,
		bool flatline,
		float damage,
		Vector3 smoothedVelocity,
		float solarEmIntensity,
		out bool syncedFromSensory
	) {
		syncedFromSensory = false;
		if (flatline) return new RobotBusSample(0f, 1f, 0f, false, false);
		if (robot) return VisorRobotBusDiagnostics.ComputeBusTelemetry(human, damage, smoothedVelocity, solarEmIntensity);

		SensorySnapshot snap = SensoryFeedbackController.CurrentSnapshot;
		if (snap.Valid && !snap.IsRobot) {
			_currentBpm = snap.LiveBpm;
			syncedFromSensory = true;
			return new RobotBusSample(snap.LiveBpm, 1f, 0f, false, false);
		}

		float target = PlayerStateHelper.ComputeOrganicTargetBpm(human, smoothedVelocity.magnitude);
		return new RobotBusSample(target, 1f, 0f, false, false);
	}

	private void TickWaveform(
		VisorHudBuilder.HudElements ui,
		RobotBusSample sample,
		bool flatline,
		EcgWaveformGraphic.WaveformMode waveMode,
		bool isCalibrating,
		bool syncedFromSensory
	) {
		if (WorldManager.IsGamePaused) return;
		float dt = Time.unscaledDeltaTime;
		if (!syncedFromSensory) {
			_currentBpm = PlayerStateHelper.StepBpm(_currentBpm, sample.TargetBpm, dt, flatline);
		}
		ui.EcgGraphic.Tick(dt, _currentBpm, flatline, waveMode, sample.WaveAmplitude, sample.BusNoise, isCalibrating);
	}

	private void RenderCalibratingBadge(VisorHudBuilder.HudElements ui) {
		ui.EcgGraphic.color = VisorHudBuilder.AmberPrimary;
		if (ui.EcgBpmBadgeBg != null) ui.EcgBpmBadgeBg.color = Color.clear;
		SetBioBadge(ui, "CAL", "POST", VisorHudBuilder.FontSecondary, VisorHudBuilder.AmberPrimary, VisorHudBuilder.AmberSecondary);
		_bioCycleIndex = 0;
		_bioCycleTimer = 0f;
	}

	private Color ResolveEcgColor(bool robot, bool zrilian, bool flatline, float damage, bool droidWarn, bool droidCrit) {
		bool criticalRate = robot ? droidCrit : IsOrganicRateCritical(zrilian, flatline);
		if (flatline || damage > 0.55f || criticalRate) return VisorHudBuilder.CriticalRed;

		bool warningRate = robot ? droidWarn : IsOrganicRateWarning(zrilian, flatline);
		if (damage > 0.05f || warningRate) return VisorHudBuilder.WarningOrange;
		return VisorHudBuilder.AmberPrimary;
	}

	private bool IsOrganicRateCritical(bool zrilian, bool flatline) {
		float critHigh = zrilian ? 132f : 148f;
		float critLow = zrilian ? 24f : 48f;
		return _currentBpm > critHigh || (!flatline && _currentBpm < critLow);
	}

	private bool IsOrganicRateWarning(bool zrilian, bool flatline) {
		float warnHigh = zrilian ? 102f : 118f;
		float warnLow = zrilian ? 32f : 56f;
		return _currentBpm > warnHigh || (!flatline && _currentBpm < warnLow);
	}

	private void UpdateBioStatusBadgeCycle(
		VisorHudBuilder.HudElements ui,
		Human human,
		bool robot,
		bool zrilian,
		bool flatline,
		float damage,
		Color ecgCol,
		Func<string, int> getAlertSeverity
	) {
		_bioStatusCycles.Clear();
		if (robot && !flatline) {
			VisorRobotBusDiagnostics.CollectStatuses(human, damage, _bioStatusCycles);
		} else if (!robot && !flatline && human.DamageState != null) {
			CollectOrganicBioStatuses(human, zrilian, damage, getAlertSeverity);
		}

		AdvanceBioStatusCycle();
		RenderBioStatusBadge(ui, robot, flatline, damage, ecgCol);
	}

	private void CollectOrganicBioStatuses(Human human, bool zrilian, float damage, Func<string, int> getAlertSeverity) {
		if (damage > 0.05f) {
			int hpPct = Mathf.RoundToInt((1f - damage) * 100f);
			AddStatusEntry("HP", $"{hpPct}%", damage > 0.55f);
		}
		if (human.OxygenQuality < 0.5f || human.DamageState.Oxygen > 5f) {
			bool crit = human.DamageState.Oxygen > 35f || getAlertSeverity("OXYGEN") >= 2;
			AddStatusEntry("HYP", zrilian ? "H2" : "O2", crit);
		}
		AddDamageStatBadge("TOX", human.DamageState.Toxic);
		AddDamageStatBadge("RAD", human.DamageState.Radiation);
		AddDamageStatBadge("STUN", human.DamageState.Stun);
	}

	private void AddDamageStatBadge(string label, float value) {
		if (value <= 0.5f) return;
		AddStatusEntry(label, $"{(int)value}%", value > 40f);
	}

	private void AddStatusEntry(string label, string subLabel, bool isCritical) {
		Color col = isCritical ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange;
		_bioStatusCycles.Add((label, subLabel, col, isCritical));
	}

	private void AdvanceBioStatusCycle() {
		PrioritiseCriticalStatuses();
		int preemptSlot = DetectEscalationPreemption();
		RecordLastSeverities();
		StepCycleIndex(preemptSlot);
	}

	private void PrioritiseCriticalStatuses() {
		for (int i = 1; i < _bioStatusCycles.Count; i++) {
			var cur = _bioStatusCycles[i];
			if (!cur.IsCritical) continue;
			int j = i - 1;
			while (j >= 0 && !_bioStatusCycles[j].IsCritical) {
				_bioStatusCycles[j + 1] = _bioStatusCycles[j];
				j--;
			}
			_bioStatusCycles[j + 1] = cur;
		}
	}

	private int DetectEscalationPreemption() {
		for (int i = 0; i < _bioStatusCycles.Count; i++) {
			string key = _bioStatusCycles[i].Label;
			int sev = _bioStatusCycles[i].IsCritical ? 2 : 1;
			_lastBioStatusSeverity.TryGetValue(key, out int prevSev);
			if (sev > prevSev) return i + 1;
		}
		return -1;
	}

	private void RecordLastSeverities() {
		_lastBioStatusSeverity.Clear();
		for (int i = 0; i < _bioStatusCycles.Count; i++) {
			_lastBioStatusSeverity[_bioStatusCycles[i].Label] = _bioStatusCycles[i].IsCritical ? 2 : 1;
		}
	}

	private void StepCycleIndex(int preemptSlot) {
		if (_bioStatusCycles.Count == 0) {
			_bioCycleIndex = 0;
			_bioCycleTimer = 0f;
			return;
		}
		if (preemptSlot > 0) {
			_bioCycleIndex = preemptSlot;
			_bioCycleTimer = 0f;
			return;
		}

		int totalSlots = 1 + _bioStatusCycles.Count;
		if (_bioCycleIndex >= totalSlots) {
			_bioCycleIndex = 0;
			_bioCycleTimer = 0f;
		}
		if (WorldManager.IsGamePaused) return;

		_bioCycleTimer += Time.unscaledDeltaTime;
		if (_bioCycleTimer >= 1.35f) {
			_bioCycleTimer = 0f;
			_bioCycleIndex = (_bioCycleIndex + 1) % totalSlots;
		}
	}

	private void RenderBioStatusBadge(VisorHudBuilder.HudElements ui, bool robot, bool flatline, float damage, Color ecgCol) {
		if (_bioCycleIndex > 0) {
			var mod = _bioStatusCycles[_bioCycleIndex - 1];
			if (ui.EcgBpmBadgeBg != null) ui.EcgBpmBadgeBg.color = mod.Color;
			SetBioBadge(ui, mod.SubLabel, mod.Label, VisorHudBuilder.FontSecondary, VisorHudBuilder.DarkInk, VisorHudBuilder.DarkInk);
			return;
		}

		if (ui.EcgBpmBadgeBg != null) ui.EcgBpmBadgeBg.color = Color.clear;
		string valueText = FormatPrimaryBioValue(robot, flatline, damage);
		Color unitCol = ecgCol == VisorHudBuilder.AmberPrimary ? VisorHudBuilder.AmberSecondary : ecgCol;
		SetBioBadge(ui, valueText, robot ? "SYS" : "BPM", robot ? VisorHudBuilder.FontSecondary : VisorHudBuilder.FontPrimary, ecgCol, unitCol);
	}

	private string FormatPrimaryBioValue(bool robot, bool flatline, float damage) {
		if (flatline) return "---";
		int nextVal = robot ? Mathf.RoundToInt((1f - damage) * 100f) : Mathf.RoundToInt(_currentBpm);
		if (nextVal != _lastDisplayedBpm) {
			_lastDisplayedBpm = nextVal;
			_lastDisplayedBpmText = robot ? $"{nextVal}%" : nextVal.ToString();
		}
		return _lastDisplayedBpmText;
	}

	private static void SetBioBadge(
		VisorHudBuilder.HudElements ui,
		string valueText,
		string unitText,
		float valueFontSize,
		Color valueColor,
		Color unitColor
	) {
		if (ui.EcgBpmValue != null) {
			ui.EcgBpmValue.fontSize = valueFontSize;
			if (ui.EcgBpmValue.text != valueText) ui.EcgBpmValue.text = valueText;
			ui.EcgBpmValue.color = valueColor;
		}
		if (ui.EcgBpmUnit != null) {
			if (ui.EcgBpmUnit.text != unitText) ui.EcgBpmUnit.text = unitText;
			ui.EcgBpmUnit.color = unitColor;
		}
	}
}
