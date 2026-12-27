// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Items;
using Stationeers.SensoryKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Manages visor boot/cold-boot sequencing, CRT phosphor sweep &amp; flicker effects, storm interference,
/// helmet optical profile selection, and budget Emergency Suit mode for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed class VisorEffectsUpdater {
	public const float BootSweepTotalDuration = 0.56f;
	public const float ColdBootTotalDuration = 2.95f;
	public const float ColdBootCompassLockTime = 1.12f;
	public const float ColdBootPostLockTime = 1.38f;
	public const float ColdBootBannerEndTime = 2.55f;

	private const float LowBatteryThreshold = 0.08f;
	private const float InitialAlertAnimSuppressSeconds = 2.0f;
	private const float ColdBootPendingWindowSeconds = 6.0f;

	private static readonly int HardsuitHelmetHash = Animator.StringToHash("ItemHardsuitHelmet");
	private static readonly int EmergencyHelmetHash = Animator.StringToHash("ItemEmergencySpaceHelmet");

	private float _bootElapsed = BootSweepTotalDuration;
	private bool _coldBootActive;
	private float _coldBootElapsed = ColdBootTotalDuration;
	private float _pendingColdBootUntil;
	private long _trackedPowerSourceId;
	private bool _wasTrackedSourceUnpowered;
	private bool _coldBootIsRobot;
	private float _crtSweepPhase;
	private float _helmetActiveElapsedTime;
	private bool _wasAnyActive;
	private bool _wasHelmetActive;
	private bool _wasBiometricsActive;
	private bool _latchedBudgetSuitMode;
	private VisorHudBuilder.VisorProfile _appliedProfile;

	/// <summary><c>true</c> while a full avionics cold-boot sequence is active.</summary>
	public bool IsColdBootActive => _coldBootActive;

	/// <summary>Elapsed seconds into the current cold-boot sequence.</summary>
	public float ColdBootElapsed => _coldBootElapsed;

	/// <summary><c>true</c> if the active cold-boot sequence is for a Droid.</summary>
	public bool ColdBootIsRobot => _coldBootIsRobot;

	/// <summary><c>true</c> while cold-boot ADCs, 5-pip lamp tests, and ECG calibration are running.</summary>
	public bool IsColdBootCalibrating => _coldBootActive && _coldBootElapsed < ColdBootPostLockTime;

	/// <summary><c>true</c> while cold-boot telemetry should stream without poll throttling.</summary>
	public bool IsColdBootStreaming => _coldBootActive && _coldBootElapsed < 1.55f;

	/// <summary><c>true</c> while helmet/Droid visor systems were active on the latest frame.</summary>
	public bool WasHelmetActive => _wasHelmetActive;

	/// <summary><c>true</c> when newly appearing warning badges should play their slide-in animation.</summary>
	public bool CanAnimateNewAlert => _helmetActiveElapsedTime >= InitialAlertAnimSuppressSeconds || _coldBootActive;

	/// <summary>Returns the 0..1 full-scale 5-pip lamp-test sweep ratio prior to POST lock.</summary>
	public float ColdBootLampTestRatio {
		get {
			if (_coldBootElapsed < 0.56f) return 0f;
			if (_coldBootElapsed < 1.08f) return Mathf.Clamp01((_coldBootElapsed - 0.56f) / 0.52f);
			return 1f;
		}
	}

	/// <summary>Resets cached helmet profile after a rig rebuild.</summary>
	public void ResetForRigRebuild() {
		_appliedProfile = VisorHudBuilder.VisorProfile.None;
	}

	/// <summary>Resets all boot, CRT, and profile state on world teardown.</summary>
	public void Reset() {
		_bootElapsed = BootSweepTotalDuration;
		_coldBootActive = false;
		_coldBootIsRobot = false;
		_coldBootElapsed = ColdBootTotalDuration;
		_pendingColdBootUntil = 0f;
		_trackedPowerSourceId = 0;
		_wasTrackedSourceUnpowered = false;
		_crtSweepPhase = 0f;
		_helmetActiveElapsedTime = 0f;
		_wasAnyActive = false;
		_wasHelmetActive = false;
		_wasBiometricsActive = false;
		_latchedBudgetSuitMode = false;
		_appliedProfile = VisorHudBuilder.VisorProfile.None;
	}

	/// <summary>Updates the latched budget suit mode while any visor mode is active.</summary>
	public bool LatchBudgetSuitMode(bool anyActive, bool helmetActive, bool isRobot, bool biometricsActive, bool isEmergencySuit) {
		if (anyActive) {
			_latchedBudgetSuitMode = helmetActive && !isRobot && !biometricsActive && isEmergencySuit;
		}
		return _latchedBudgetSuitMode;
	}

	/// <summary>
	/// Detects unpowered-to-powered transitions on the currently worn suit or Droid and triggers or queues a cold boot.
	/// </summary>
	public void TrackPowerSourceColdBoot(
		long currentPowerSourceId,
		bool currentSourcePowered,
		bool systemsActive,
		bool isRobot,
		bool isEmergencySuit,
		Action onColdBootStarted
	) {
		bool justPoweredUpFromCold = DetectPowerSourceTransition(currentPowerSourceId, currentSourcePowered);
		if (!justPoweredUpFromCold) return;

		if (systemsActive) {
			if (isEmergencySuit) {
				_bootElapsed = BootSweepTotalDuration;
			} else {
				StartColdBootSequence(isRobot, onColdBootStarted);
			}
		} else if (!isEmergencySuit) {
			_pendingColdBootUntil = Time.unscaledTime + ColdBootPendingWindowSeconds;
		}
	}

	/// <summary>
	/// Updates boot-sweep, cold-boot, and active-helmet timers across mode transitions.
	/// Returns <c>true</c> if the active visor mode changed and telemetry should refresh immediately.
	/// </summary>
	public bool AdvanceBootAndTimers(
		bool anyActive,
		bool systemsActive,
		bool biometricsActive,
		bool currentSourcePowered,
		bool isRobot,
		bool isEmergencySuit,
		Action onColdBootStarted
	) {
		bool modeChanged = systemsActive != _wasHelmetActive || biometricsActive != _wasBiometricsActive;
		HandleModeTransitions(anyActive, systemsActive, currentSourcePowered, isRobot, isEmergencySuit, onColdBootStarted);

		_wasAnyActive = anyActive;
		_wasHelmetActive = systemsActive;
		_wasBiometricsActive = biometricsActive;

		AdvanceActiveTimers(anyActive, systemsActive);
		return modeChanged;
	}

	/// <summary>
	/// Applies staggered per-zone CRT deflection expansion and phosphor wink-in curves when the visor powers on.
	/// </summary>
	public void ApplyBootSweepAlpha(VisorHudBuilder.HudElements ui) {
		bool allowBlink = !SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryRadiationFlashes;
		bool allowDeflect = allowBlink && (!SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryMotionEffects);
		if (_coldBootActive) {
			float t = _coldBootElapsed;
			ApplyZoneBoot(ui.CornersGroup, t, 0.04f, 0.24f, allowBlink, verticalDeflect: false);
			ApplyZoneBoot(ui.CompassGroup, t, 0.20f, 0.46f, allowBlink, allowDeflect);
			ApplyZoneBoot(ui.ExternalGroup, t, 0.24f, 0.50f, allowBlink, allowDeflect);
			ApplyZoneBoot(ui.SuitCanvasGroup, t, 0.42f, 0.68f, allowBlink, allowDeflect);
			ApplyZoneBoot(ui.BiometricsCanvasGroup, t, 0.46f, 0.72f, allowBlink, allowDeflect);
			return;
		}

		float b = _bootElapsed;
		ApplyZoneBoot(ui.CornersGroup, b, 0.00f, 0.14f, allowBlink, verticalDeflect: false);
		ApplyZoneBoot(ui.CompassGroup, b, 0.08f, 0.26f, allowBlink, allowDeflect);
		ApplyZoneBoot(ui.ExternalGroup, b, 0.16f, 0.34f, allowBlink, allowDeflect);
		ApplyZoneBoot(ui.SuitCanvasGroup, b, 0.22f, 0.42f, allowBlink, allowDeflect);
		ApplyZoneBoot(ui.BiometricsCanvasGroup, b, 0.30f, 0.52f, allowBlink, allowDeflect);
	}

	/// <summary>
	/// Applies subtle, readable visor jitter when exposed outdoors during a storm or wearing a budget suit.
	/// </summary>
	public static void ApplyStormVisorInterference(
		VisorHudBuilder.HudElements ui,
		bool exposed,
		float emIntensity,
		float windIntensity,
		bool budgetSuitMode,
		float suitWearRatio
	) {
		if (ui?.Host?.CanvasRect == null) return;
		if (WorldManager.IsGamePaused || !SensoryConfig.EffectiveSensoryMotionEffects || (!exposed && !budgetSuitMode)) {
			ui.Host.CanvasRect.anchoredPosition = Vector2.zero;
			return;
		}

		float t = Time.unscaledTime;
		Vector2 offsetPx = exposed ? ComputeStormJitter(t, windIntensity, emIntensity) : Vector2.zero;
		if (budgetSuitMode) {
			offsetPx.x += ComputeBudgetFlybackTick(t, suitWearRatio);
		}
		// CanvasRect sits directly under the 1:1 world-metre Pivot; convert virtual UI pixels to local metres.
		float pxToMeters = ui.Host.CanvasRect.localScale.x;
		ui.Host.CanvasRect.anchoredPosition = offsetPx * pxToMeters;
	}

	/// <summary>
	/// Modulates HUD graphics via <see cref="CanvasRenderer.SetColor"/> as a CRT electron beam sweeps downward.
	/// </summary>
	public void UpdateCrtEffects(
		VisorHudBuilder.HudElements ui,
		float solarEmIntensity,
		float lowBatFlicker,
		bool budgetSuitMode,
		float suitWearRatio
	) {
		if (ui?.CrtSweepGraphics == null || ui.Host?.CanvasRect == null) return;

		bool booting = _coldBootActive || _bootElapsed < BootSweepTotalDuration;
		AdvanceCrtSweepPhase(solarEmIntensity, budgetSuitMode, booting);

		float baseLevel = ComputeCrtBaseLevel(budgetSuitMode, suitWearRatio, lowBatFlicker);
		float boostAmp = ComputeCrtBoostAmp(budgetSuitMode, suitWearRatio, solarEmIntensity, booting);
		float tailDecay = budgetSuitMode ? 9.5f : 18f;
		float tailMax = budgetSuitMode ? 0.24f : 0.16f;
		float beamNormY = Mathf.Lerp(0.56f, -0.56f, _crtSweepPhase);

		ApplyCrtSweepToGraphics(ui, beamNormY, baseLevel, boostAmp, tailDecay, tailMax);
	}

	/// <summary>
	/// Updates the active <see cref="VisorHudBuilder.VisorProfile"/> from the worn closed EVA helmet.
	/// </summary>
	public void ApplyHelmetVisorProfile(VisorHudBuilder.HudElements ui, GasMask closedEvaHelmet) {
		VisorHudBuilder.VisorProfile profile = ResolveHelmetProfile(closedEvaHelmet);
		if (profile == _appliedProfile) return;
		_appliedProfile = profile;
		VisorHudBuilder.ApplyProfile(ui, profile);
	}

	/// <summary>
	/// Strips non-essential telemetry when wearing a disposable Emergency Suit without Biometrics Sensor Lenses.
	/// </summary>
	public static void ApplyBudgetSuitMode(VisorHudBuilder.HudElements ui, bool budgetMode) {
		if (ui == null) return;
		bool showFull = !budgetMode;
		SetActiveIfChanged(ui.CompassRect != null ? ui.CompassRect.gameObject : null, showFull);
		SetActiveIfChanged(ui.ExternalHeaderRow, showFull);
		SetActiveIfChanged(ui.ExternalAtmosRow, showFull);
		SetActiveIfChanged(ui.ExternalClock != null ? ui.ExternalClock.gameObject : null, showFull);
		SetActiveIfChanged(ui.EmergencyDisclaimerRoot, budgetMode);
		SetActiveIfChanged(ui.CornersGroup != null ? ui.CornersGroup.gameObject : null, showFull);

		ApplySuitHeaderTheme(ui, budgetMode);
	}

	/// <summary>
	/// Returns an amber-phosphor micro-shimmer with occasional brief refresh dips and ignition flutter.
	/// </summary>
	public static float ComputePhosphorFlicker(float currentAlpha, float targetAlpha, float solarEmIntensity) {
		float t = Time.unscaledTime;
		if (targetAlpha > 0.01f && currentAlpha < targetAlpha * 0.95f) {
			float progress = currentAlpha / targetAlpha;
			if (progress > 0.25f && progress < 0.42f) return 0.45f;
			if (progress > 0.58f && progress < 0.68f) return 0.72f;
		}

		float hum = 1f + Mathf.Sin(t * 53f) * 0.014f + Mathf.Sin(t * 117f) * 0.008f;
		float glitchThreshold = Mathf.Lerp(0.87f, 0.78f, solarEmIntensity);
		float glitchDip = Mathf.Lerp(0.88f, 0.76f, solarEmIntensity);
		float glitch = Mathf.PerlinNoise(t * Mathf.Lerp(3.7f, 9.5f, solarEmIntensity), 11.3f) > glitchThreshold ? glitchDip : 1f;
		return hum * glitch;
	}

	/// <summary>
	/// Returns a stepped flicker multiplier for low battery, Droid reserve capacitors, or damaged battery cells.
	/// </summary>
	public static float ComputeLowBatteryFlicker(BatteryCell suitBat, BatteryCell lensesBat, bool onCapacitor = false, float cellDamage = 0f) {
		bool allowFlicker = !SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryRadiationFlashes;
		float t = Time.unscaledTime;
		if (onCapacitor) {
			return ComputeCapacitorFlicker(t, allowFlicker);
		}

		float minRatio = GetMinimumBatteryRatio(suitBat, lensesBat);
		float flicker = ComputeLowChargeFlicker(minRatio, t, allowFlicker);
		return Mathf.Min(flicker, ComputeCellDamageFlicker(cellDamage, t, allowFlicker));
	}

	/// <summary>Returns the clamped visor opacity configured in <see cref="DiegeticsConfig.VisorHudOpacity"/>.</summary>
	public static float GetConfiguredOpacity() =>
		DiegeticsConfig.VisorHudOpacity != null
			? Mathf.Clamp(DiegeticsConfig.VisorHudOpacity.Value, 0.25f, 1f)
			: 0.85f;

	private bool DetectPowerSourceTransition(long currentPowerSourceId, bool currentSourcePowered) {
		if (currentPowerSourceId == 0) {
			_trackedPowerSourceId = 0;
			_wasTrackedSourceUnpowered = false;
			_pendingColdBootUntil = 0f;
			return false;
		}
		if (currentPowerSourceId != _trackedPowerSourceId) {
			_trackedPowerSourceId = currentPowerSourceId;
			_wasTrackedSourceUnpowered = !currentSourcePowered;
			_pendingColdBootUntil = 0f;
			return false;
		}
		bool justPoweredUp = _wasTrackedSourceUnpowered && currentSourcePowered;
		_wasTrackedSourceUnpowered = !currentSourcePowered;
		return justPoweredUp;
	}

	private void HandleModeTransitions(
		bool anyActive,
		bool systemsActive,
		bool currentSourcePowered,
		bool isRobot,
		bool isEmergencySuit,
		Action onColdBootStarted
	) {
		TryStartBootOnActivation(anyActive, systemsActive, currentSourcePowered, isRobot, isEmergencySuit, onColdBootStarted);
		if (!systemsActive && _coldBootActive) {
			_coldBootActive = false;
			_coldBootElapsed = ColdBootTotalDuration;
		}
		if (systemsActive && !_wasHelmetActive) {
			_helmetActiveElapsedTime = 0f;
		}
	}

	private void TryStartBootOnActivation(
		bool anyActive,
		bool systemsActive,
		bool currentSourcePowered,
		bool isRobot,
		bool isEmergencySuit,
		Action onColdBootStarted
	) {
		if (ShouldTriggerPendingColdBoot(systemsActive, currentSourcePowered, isEmergencySuit)) {
			StartColdBootSequence(isRobot, onColdBootStarted);
		} else if (anyActive && !_wasAnyActive && !_coldBootActive) {
			_bootElapsed = isEmergencySuit ? BootSweepTotalDuration : 0f;
		}
	}

	private bool ShouldTriggerPendingColdBoot(bool systemsActive, bool currentSourcePowered, bool isEmergencySuit) =>
		systemsActive && !_wasHelmetActive && _pendingColdBootUntil > Time.unscaledTime && currentSourcePowered && !isEmergencySuit;

	private void AdvanceActiveTimers(bool anyActive, bool systemsActive) {
		if (WorldManager.IsGamePaused) return;
		float dt = Time.unscaledDeltaTime;
		if (systemsActive) {
			_helmetActiveElapsedTime += dt;
		}
		if (_coldBootActive) {
			_coldBootElapsed = Mathf.Min(ColdBootTotalDuration, _coldBootElapsed + dt);
			if (_coldBootElapsed >= ColdBootTotalDuration) _coldBootActive = false;
		} else if (anyActive && _bootElapsed < BootSweepTotalDuration) {
			_bootElapsed = Mathf.Min(BootSweepTotalDuration, _bootElapsed + dt);
		}
	}

	private void StartColdBootSequence(bool isRobot, Action onColdBootStarted) {
		_coldBootActive = true;
		_coldBootElapsed = 0f;
		_pendingColdBootUntil = 0f;
		_coldBootIsRobot = isRobot;
		_bootElapsed = BootSweepTotalDuration;
		onColdBootStarted?.Invoke();
		SensoryFeedbackController.NotifySuitColdBoot(isRobot);
	}

	private static void ApplyZoneBoot(CanvasGroup group, float t, float start, float end, bool allowBlink, bool verticalDeflect) {
		if (group == null) return;
		group.alpha = EvalBootWindow(t, start, end, allowBlink);

		Transform tf = group.transform;
		if (!verticalDeflect || t >= end) {
			if (tf.localScale != Vector3.one) tf.localScale = Vector3.one;
			return;
		}
		if (t <= start) {
			tf.localScale = new Vector3(0.72f, 0.06f, 1f);
			return;
		}

		float span = Mathf.Max(0.01f, (end - start) * 0.78f);
		float v = Mathf.Clamp01((t - start) / span);
		float inv = 1f - v;
		float sy = Mathf.Lerp(0.06f, 1f, 1f - inv * inv * inv);
		float sx = Mathf.Lerp(0.72f, 1f, Mathf.Clamp01(v * 1.65f));
		tf.localScale = new Vector3(sx, sy, 1f);
	}

	private static float EvalBootWindow(float t, float start, float end, bool allowBlink) {
		if (t <= start) return 0f;
		if (t >= end) return 1f;
		float u = (t - start) / (end - start);
		if (!allowBlink) return u * u * (3f - 2f * u);
		if (u < 0.28f) return Mathf.Lerp(0f, 0.85f, u / 0.28f);
		if (u < 0.44f) return 0.35f;
		return Mathf.Lerp(0.55f, 1f, (u - 0.44f) / 0.56f);
	}

	private static Vector2 ComputeStormJitter(float t, float windIntensity, float emIntensity) {
		float ox = 0f;
		float oy = 0f;
		if (windIntensity > 0.01f) {
			float amp = 1.4f * windIntensity;
			ox += (Mathf.PerlinNoise(t * 14f, 2.1f) - 0.5f) * 2f * amp;
			oy += (Mathf.PerlinNoise(7.3f, t * 14f) - 0.5f) * 2f * amp;
		}
		if (emIntensity > 0.01f) {
			float glitch = Mathf.PerlinNoise(t * 21f, 31.7f);
			if (glitch > 0.86f) {
				float dir = Mathf.Sin(t * 173f) >= 0f ? 1f : -1f;
				ox += dir * Mathf.Lerp(1.2f, 2.8f, (glitch - 0.86f) / 0.14f) * emIntensity;
			}
		}
		return new Vector2(ox, oy);
	}

	private static float ComputeBudgetFlybackTick(float t, float suitWearRatio) {
		float twitchGate = Mathf.PerlinNoise(t * 7.5f, 23.7f);
		float threshold = Mathf.Lerp(0.91f, 0.78f, suitWearRatio);
		if (twitchGate <= threshold) return 0f;

		float mag = ((twitchGate - threshold) / (1f - threshold)) * Mathf.Lerp(0.75f, 2.0f, suitWearRatio);
		float dir = Mathf.Sin(t * 139f) >= 0f ? 1f : -1f;
		return dir * mag;
	}

	private void AdvanceCrtSweepPhase(float solarEmIntensity, bool budgetSuitMode, bool booting) {
		if (WorldManager.IsGamePaused) return;
		float sweepSpeed = ComputeCrtSweepSpeed(solarEmIntensity, budgetSuitMode, booting);
		_crtSweepPhase = Mathf.Repeat(_crtSweepPhase + Time.unscaledDeltaTime * sweepSpeed, 1f);
	}

	private static float ComputeCrtSweepSpeed(float solarEmIntensity, bool budgetSuitMode, bool booting) {
		if (budgetSuitMode) return 0.24f + solarEmIntensity * 0.35f;
		return booting ? 1.85f : (0.36f + solarEmIntensity * 0.40f);
	}

	private static float ComputeCrtBaseLevel(bool budgetSuitMode, float suitWearRatio, float lowBatFlicker) {
		if (budgetSuitMode) return Mathf.Lerp(0.76f, 0.62f, suitWearRatio);
		return lowBatFlicker < 0.92f ? 0.78f : 0.84f;
	}

	private static float ComputeCrtBoostAmp(bool budgetSuitMode, float suitWearRatio, float solarEmIntensity, bool booting) {
		if (budgetSuitMode) return 0.26f + suitWearRatio * 0.12f + solarEmIntensity * 0.08f;
		float baseBoost = booting ? 0.22f : 0.16f;
		return baseBoost + solarEmIntensity * 0.08f;
	}

	private static void ApplyCrtSweepToGraphics(
		VisorHudBuilder.HudElements ui,
		float beamNormY,
		float baseLevel,
		float boostAmp,
		float tailDecay,
		float tailMax
	) {
		Transform canvasTf = ui.Host.CanvasRect;
		float refHeight = Mathf.Max(1f, ui.Host.ReferenceHeight);
		Graphic[] graphics = ui.CrtSweepGraphics;

		for (int i = 0; i < graphics.Length; i++) {
			Graphic g = graphics[i];
			if (g == null || !g.isActiveAndEnabled) continue;

			CanvasRenderer cr = g.canvasRenderer;
			if (cr == null) continue;

			float localY = canvasTf.InverseTransformPoint(g.rectTransform.position).y / refHeight;
			float excite = ComputeBeamExcitation(localY - beamNormY, tailDecay, tailMax);
			float mult = Mathf.Clamp01(baseLevel + excite * boostAmp);
			cr.SetColor(new Color(mult, mult, mult, 1f));
		}
	}

	private static float ComputeBeamExcitation(float delta, float tailDecay, float tailMax) {
		if (delta < -0.03f || delta > tailMax) return 0f;
		if (delta < 0f) return 1f - (-delta / 0.03f);
		return Mathf.Exp(-delta * tailDecay);
	}

	private static VisorHudBuilder.VisorProfile ResolveHelmetProfile(GasMask closedEvaHelmet) {
		if (closedEvaHelmet == null) return VisorHudBuilder.VisorProfile.SensorLenses;
		if (closedEvaHelmet is HarmSuitHelmet) return VisorHudBuilder.VisorProfile.HarmHelmet;
		if (closedEvaHelmet.PrefabHash == HardsuitHelmetHash) return VisorHudBuilder.VisorProfile.HardsuitHelmet;
		if (closedEvaHelmet.PrefabHash == EmergencyHelmetHash) return VisorHudBuilder.VisorProfile.EmergencyHelmet;
		return VisorHudBuilder.VisorProfile.SpaceHelmet;
	}

	private static void SetActiveIfChanged(GameObject go, bool active) {
		if (go != null && go.activeSelf != active) go.SetActive(active);
	}

	private static void ApplySuitHeaderTheme(VisorHudBuilder.HudElements ui, bool budgetMode) {
		if (ui.SuitHeaderText != null) {
			string expected = budgetMode ? "EMG SUIT" : "SUIT";
			if (ui.SuitHeaderText.text != expected) ui.SuitHeaderText.text = expected;
			ui.SuitHeaderText.color = budgetMode ? VisorHudBuilder.P1GreenHeader : VisorHudBuilder.AmberHeader;
		}
		if (ui.SuitHeaderRule != null) {
			ui.SuitHeaderRule.color = budgetMode ? VisorHudBuilder.P1GreenDim : VisorHudBuilder.AmberDim;
		}
	}

	private static float ComputeCapacitorFlicker(float t, bool allowFlicker) {
		if (!allowFlicker) return 0.60f;
		float capNoise = Mathf.PerlinNoise(t * 27f, 5.1f);
		return capNoise < 0.55f ? Mathf.Lerp(0.18f, 0.72f, capNoise / 0.55f) : 0.92f;
	}

	private static float GetMinimumBatteryRatio(BatteryCell suitBat, BatteryCell lensesBat) {
		float minRatio = 1f;
		if (PlayerStateHelper.HasBatteryCharge(suitBat)) minRatio = Mathf.Min(minRatio, PlayerStateHelper.GetBatteryChargeRatio(suitBat));
		if (PlayerStateHelper.HasBatteryCharge(lensesBat)) minRatio = Mathf.Min(minRatio, PlayerStateHelper.GetBatteryChargeRatio(lensesBat));
		return minRatio;
	}

	private static float ComputeLowChargeFlicker(float minRatio, float t, bool allowFlicker) {
		if (minRatio >= LowBatteryThreshold) return 1f;
		float severity = 1f - (minRatio / LowBatteryThreshold);
		if (!allowFlicker) return Mathf.Lerp(0.95f, 0.76f, severity);
		float n = Mathf.PerlinNoise(t * 19f, 3.7f);
		return n < 0.35f * severity ? Mathf.Lerp(0.85f, 0.35f, severity) : 1f;
	}

	private static float ComputeCellDamageFlicker(float cellDamage, float t, bool allowFlicker) {
		if (cellDamage <= 0.08f) return 1f;
		float rippleSev = Mathf.Clamp01((cellDamage - 0.08f) / 0.82f);
		if (!allowFlicker) return Mathf.Lerp(0.96f, 0.82f, rippleSev);
		float r = Mathf.PerlinNoise(t * 31f, 17.9f);
		return r < 0.28f * rippleSev ? Mathf.Lerp(0.88f, 0.45f, rippleSev) : 1f;
	}
}
