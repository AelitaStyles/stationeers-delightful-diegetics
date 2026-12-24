// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Owns and coordinates the per-frame and throttled visor HUD updater subsystems for
/// <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed class VisorHudPipeline {
	private const float TelemetryPollInterval = 0.10f;

	private readonly VisorBiometricsUpdater _biometrics = new();
	private readonly VisorFlightHudUpdater _flight = new();
	private readonly VisorCommsUpdater _comms = new();
	private readonly VisorCompassUpdater _compass = new();
	private readonly VisorCompassBannerUpdater _compassBanner = new();
	private readonly VisorWarningsUpdater _warnings = new();
	private readonly VisorEffectsUpdater _effects = new();

	private float _nextTelemetryTime;
	private bool _hasLastHumanPos;
	private Human _lastTrackedHuman;
	private Vector3 _lastHumanPos;
	private Vector3 _smoothedVelocity;

	/// <summary><c>true</c> while helmet/Droid visor systems were active on the latest frame.</summary>
	public bool WasHelmetActive => _effects.WasHelmetActive;

	/// <summary>Appends a chat transmission to the visor comms buffer.</summary>
	public void AddCommsMessage(string displayName, string chatText, bool isLocal) {
		_comms.AddMessage(displayName, chatText, isLocal);
	}

	/// <summary>Runs pre-mount cold-boot tracking and comms/sound-alert housekeeping.</summary>
	public void TickUnmountedHousekeeping(in VisorFrameState state, VisorHudBuilder.HudElements ui) {
		_effects.TrackPowerSourceColdBoot(
			state.PowerSourceId, state.SourcePowered, state.SystemsActive, state.IsRobot, state.IsEmergencySuit,
			() => OnColdBootStarted(ui));
		_comms.AgeEntries();
		if (!state.SystemsActive) VisorCompassBannerUpdater.DrainPendingSoundAlert();
	}

	/// <summary>Advances boot/mode timers and returns the latched budget suit mode.</summary>
	public bool AdvanceTimersAndBudgetMode(in VisorFrameState state, VisorHudBuilder.HudElements ui) {
		if (_effects.AdvanceBootAndTimers(
			state.AnyActive, state.SystemsActive, state.BiometricsActive,
			state.SourcePowered, state.IsRobot, state.IsEmergencySuit, () => OnColdBootStarted(ui))) {
			_nextTelemetryTime = 0f;
		}
		return _effects.LatchBudgetSuitMode(
			state.AnyActive, state.HelmetActive, state.IsRobot, state.BiometricsActive, state.IsEmergencySuit);
	}

	/// <summary>Renders all active visor panels, storm/CRT effects, and throttled telemetry.</summary>
	public void RenderActiveFrame(
		VisorHudBuilder.HudElements ui,
		in VisorFrameState state,
		float powerAlpha,
		float targetAlpha,
		bool budgetSuitMode
	) {
		if (state.AnyActive) _effects.ApplyHelmetVisorProfile(ui, state.ClosedEvaHelmet);
		VisorEffectsUpdater.ApplyBudgetSuitMode(ui, budgetSuitMode);

		bool exposedToStorm = state.TryGetStormExposure(out float solarEmIntensity, out float windIntensity);
		float flicker = state.ComputeFlickerMultiplier(powerAlpha, targetAlpha, solarEmIntensity, out float lowBatFlicker);

		ui.Host.SetAlpha(powerAlpha * flicker);
		_effects.ApplyBootSweepAlpha(ui);
		ui.Host.UpdateTransformAndInertia();

		VisorEffectsUpdater.ApplyStormVisorInterference(ui, exposedToStorm, solarEmIntensity, windIntensity, budgetSuitMode, state.SuitWearRatio);
		UpdateHumanVelocity(state.Human);

		UpdatePerFramePanels(ui, in state, solarEmIntensity, budgetSuitMode);
		UpdateTelemetryPoll(ui, in state, budgetSuitMode);

		if (state.SystemsActive && !_effects.IsColdBootCalibrating) {
			_warnings.UpdateAnimations(ui, state.Human);
		}
		_effects.UpdateCrtEffects(ui, solarEmIntensity, lowBatFlicker, budgetSuitMode, state.SuitWearRatio);
	}

	/// <summary>Resets cached rig-bound state after rebuilding the visor hierarchy.</summary>
	public void ResetForRigRebuild() {
		_biometrics.ResetForRigRebuild();
		_effects.ResetForRigRebuild();
		_comms.ResetForRigRebuild();
		_nextTelemetryTime = 0f;
	}

	/// <summary>Resets all per-session pipeline state on world teardown.</summary>
	public void Reset() {
		_biometrics.Reset();
		_flight.Reset();
		_comms.Reset();
		_compass.Reset();
		_compassBanner.Reset();
		_warnings.Reset();
		_effects.Reset();
		_nextTelemetryTime = 0f;
		_hasLastHumanPos = false;
		_lastTrackedHuman = null;
		_smoothedVelocity = Vector3.zero;
	}

	private void OnColdBootStarted(VisorHudBuilder.HudElements ui) {
		_compass.Reset();
		_warnings.ClearForColdBoot();
		_nextTelemetryTime = 0f;
		if (ui != null && ui.EcgGraphic != null) ui.EcgGraphic.ClearTrace();
	}

	private void UpdatePerFramePanels(
		VisorHudBuilder.HudElements ui,
		in VisorFrameState state,
		float solarEmIntensity,
		bool budgetSuitMode
	) {
		bool fullSystems = state.SystemsActive && !budgetSuitMode;
		if (!budgetSuitMode) {
			_compass.Update(
				ui, state.Human, _effects.IsColdBootActive, _effects.ColdBootElapsed, VisorEffectsUpdater.ColdBootCompassLockTime);
		}
		_compassBanner.Update(
			ui, state.Human, state.Suit, fullSystems, _effects.IsColdBootActive, _effects.ColdBootElapsed, _effects.ColdBootIsRobot);
		_comms.UpdatePanel(ui, state.SystemsActive);
		_flight.UpdateFlightTelemetry(ui, state.Human, _smoothedVelocity, fullSystems);
		if (_flight.UpdateJetpackEmptyAttempt(state.Human, fullSystems)) {
			_nextTelemetryTime = 0f;
		}
		if (!budgetSuitMode) {
			_biometrics.UpdateEcgMonitor(
				ui, state.Human, _smoothedVelocity, solarEmIntensity, _effects.IsColdBootCalibrating, _warnings.GetAlertSeverity);
		}
	}

	private void UpdateTelemetryPoll(VisorHudBuilder.HudElements ui, in VisorFrameState state, bool budgetSuitMode) {
		bool coldBootStreaming = _effects.IsColdBootStreaming;
		if (!state.AnyActive || (!coldBootStreaming && Time.unscaledTime < _nextTelemetryTime)) return;

		_nextTelemetryTime = coldBootStreaming ? 0f : Time.unscaledTime + TelemetryPollInterval;
		ui.SuitGroup.SetActive(state.HelmetActive);
		ui.BiometricsGroup.SetActive(!budgetSuitMode);
		bool showWarnings = state.SystemsActive && !_effects.IsColdBootCalibrating;
		ui.WarningsContainer.SetActive(showWarnings);

		_biometrics.ApplySpeciesIcons(ui, state.Human);
		if (state.HelmetActive) {
			VisorSuitTelemetryUpdater.Update(
				ui, state.Suit, _biometrics.AppliedSpecies, _effects.IsColdBootCalibrating, _effects.ColdBootLampTestRatio, budgetSuitMode);
		}
		if (showWarnings) {
			_warnings.UpdateActiveWarnings(ui, state.Human, state.Suit, _flight.IsJetpackEmptyWarningActive, _effects.CanAnimateNewAlert);
		}
		if (!budgetSuitMode) {
			VisorBiometricsPipsUpdater.UpdateBiometricsTelemetry(ui, state.Human, _effects.IsColdBootCalibrating, _effects.ColdBootLampTestRatio);
			VisorExternalTelemetryUpdater.Update(ui, state.Human, state.Suit, state.ClosedEvaHelmet, _effects.IsColdBootCalibrating);
		}
	}

	private void UpdateHumanVelocity(Human human) {
		if (human == null) {
			_hasLastHumanPos = false;
			_lastTrackedHuman = null;
			_smoothedVelocity = Vector3.zero;
			return;
		}
		Vector3 pos = human.transform.position;
		if (!ReferenceEquals(human, _lastTrackedHuman)) {
			_lastTrackedHuman = human;
			_lastHumanPos = pos;
			_hasLastHumanPos = true;
			_smoothedVelocity = Vector3.zero;
			return;
		}
		float dt = Time.unscaledDeltaTime;
		if (_hasLastHumanPos && dt > 0.0001f && !WorldManager.IsGamePaused) {
			Vector3 rawVel = (pos - _lastHumanPos) / dt;
			_smoothedVelocity = Vector3.Lerp(_smoothedVelocity, rawVel, 1f - Mathf.Exp(-10f * dt));
		}
		_lastHumanPos = pos;
		_hasLastHumanPos = true;
	}
}
