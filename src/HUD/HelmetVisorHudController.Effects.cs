// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Cold-boot sequencing, storm/CRT visor effects, helmet profile switching, budget suit mode,
/// flicker maths, and alert label helpers for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed partial class HelmetVisorHudController {
	/// <summary>
	/// Detects unpowered-to-powered transitions on the currently worn suit or Droid and triggers or queues a cold boot.
	/// </summary>
	private void TrackPowerSourceColdBoot(long currentPowerSourceId, bool currentSourcePowered, bool systemsActive, bool isRobot, bool isEmergencySuit) {
		bool justPoweredUpFromCold = false;
		if (currentPowerSourceId == 0) {
			_trackedPowerSourceId = 0;
			_wasTrackedSourceUnpowered = false;
			_pendingColdBootUntil = 0f;
		} else if (currentPowerSourceId != _trackedPowerSourceId) {
			_trackedPowerSourceId = currentPowerSourceId;
			_wasTrackedSourceUnpowered = !currentSourcePowered;
			_pendingColdBootUntil = 0f;
		} else {
			if (_wasTrackedSourceUnpowered && currentSourcePowered) {
				justPoweredUpFromCold = true;
			}
			_wasTrackedSourceUnpowered = !currentSourcePowered;
		}

		if (!justPoweredUpFromCold) return;
		if (systemsActive) {
			if (isEmergencySuit) {
				_bootElapsed = BootSweepTotalDuration;
			} else {
				StartColdBootSequence(isRobot);
			}
		} else if (!isEmergencySuit) {
			_pendingColdBootUntil = Time.unscaledTime + ColdBootPendingWindowSeconds;
		}
	}

	/// <summary>
	/// Updates boot-sweep, cold-boot, and active-helmet timers across mode transitions.
	/// </summary>
	private void AdvanceBootAndTimers(bool anyActive, bool systemsActive, bool biometricsActive, bool currentSourcePowered, bool isRobot, bool isEmergencySuit) {
		bool modeChanged = systemsActive != _wasHelmetActive || biometricsActive != _wasBiometricsActive;
		if (systemsActive && !_wasHelmetActive && _pendingColdBootUntil > Time.unscaledTime && currentSourcePowered && !isEmergencySuit) {
			StartColdBootSequence(isRobot);
		} else if (anyActive && !_wasAnyActive && !_coldBootActive) {
			_bootElapsed = isEmergencySuit ? BootSweepTotalDuration : 0f;
		}
		if (!systemsActive && _coldBootActive) {
			_coldBootActive = false;
			_coldBootElapsed = ColdBootTotalDuration;
		}
		if (systemsActive && !_wasHelmetActive) {
			_helmetActiveElapsedTime = 0f;
		}
		_wasAnyActive = anyActive;
		_wasHelmetActive = systemsActive;
		_wasBiometricsActive = biometricsActive;

		if (modeChanged) {
			_nextTelemetryTime = 0f;
		}

		if (WorldManager.IsGamePaused) return;
		if (systemsActive) {
			_helmetActiveElapsedTime += Time.unscaledDeltaTime;
		}
		if (_coldBootActive) {
			_coldBootElapsed = Mathf.Min(ColdBootTotalDuration, _coldBootElapsed + Time.unscaledDeltaTime);
			if (_coldBootElapsed >= ColdBootTotalDuration) {
				_coldBootActive = false;
			}
		} else if (anyActive && _bootElapsed < BootSweepTotalDuration) {
			_bootElapsed = Mathf.Min(BootSweepTotalDuration, _bootElapsed + Time.unscaledDeltaTime);
		}
	}

	/// <summary>
	/// Initialises the avionics cold-boot self-test sequence (CRT deflection expand, compass slew,
	/// 5-pip lamp test, 1 mV ECG calibration step, and POST diagnostic banner) when a worn suit or Droid powers up from empty.
	/// </summary>
	private void StartColdBootSequence(bool isRobot) {
		_coldBootActive = true;
		_coldBootElapsed = 0f;
		_pendingColdBootUntil = 0f;
		_coldBootIsRobot = isRobot;
		_bootElapsed = BootSweepTotalDuration;
		_lastHeadingDeg = -1;
		_nextTelemetryTime = 0f;
		_lastAlertSeverity.Clear();
		_alertAnimElapsed.Clear();
		_exitingAlerts.Clear();
		_ui?.EcgGraphic?.ClearTrace();
		SensoryFeedbackController.NotifySuitColdBoot(isRobot);
	}

	/// <summary>
	/// Applies staggered per-zone CRT deflection expansion and phosphor wink-in curves when the visor powers on:
	/// uses the extended hardware bring-up during a cold boot, or the snappy 0.56 s wink-in otherwise.
	/// </summary>
	private void ApplyBootSweepAlpha() {
		bool allowBlink = !SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryRadiationFlashes;
		bool allowDeflect = allowBlink && (!SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryMotionEffects);
		if (_coldBootActive) {
			float t = _coldBootElapsed;
			ApplyZoneBoot(_ui.CornersGroup, t, 0.04f, 0.24f, allowBlink, verticalDeflect: false);
			ApplyZoneBoot(_ui.CompassGroup, t, 0.20f, 0.46f, allowBlink, allowDeflect);
			ApplyZoneBoot(_ui.ExternalGroup, t, 0.24f, 0.50f, allowBlink, allowDeflect);
			ApplyZoneBoot(_ui.SuitCanvasGroup, t, 0.42f, 0.68f, allowBlink, allowDeflect);
			ApplyZoneBoot(_ui.BiometricsCanvasGroup, t, 0.46f, 0.72f, allowBlink, allowDeflect);
			return;
		}

		float b = _bootElapsed;
		ApplyZoneBoot(_ui.CornersGroup, b, 0.00f, 0.14f, allowBlink, verticalDeflect: false);
		ApplyZoneBoot(_ui.CompassGroup, b, 0.08f, 0.26f, allowBlink, allowDeflect);
		ApplyZoneBoot(_ui.ExternalGroup, b, 0.16f, 0.34f, allowBlink, allowDeflect);
		ApplyZoneBoot(_ui.SuitCanvasGroup, b, 0.22f, 0.42f, allowBlink, allowDeflect);
		ApplyZoneBoot(_ui.BiometricsCanvasGroup, b, 0.30f, 0.52f, allowBlink, allowDeflect);
	}

	/// <summary>
	/// Applies both phosphor alpha wink-in and inverse-CRT vertical deflection unfold to a HUD zone <paramref name="group"/>.
	/// </summary>
	private static void ApplyZoneBoot(CanvasGroup group, float t, float start, float end, bool allowBlink, bool verticalDeflect) {
		if (group == null) return;
		group.alpha = EvalBootWindow(t, start, end, allowBlink);

		Transform tf = group.transform;
		if (!verticalDeflect || t >= end) {
			if (tf.localScale != Vector3.one) {
				tf.localScale = Vector3.one;
			}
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

	/// <summary>
	/// Evaluates a snappy phosphor wink-in curve (or smooth ramp when flash effects are disabled)
	/// over [<paramref name="start"/>, <paramref name="end"/>].
	/// </summary>
	private static float EvalBootWindow(float t, float start, float end, bool allowBlink) {
		if (t <= start) return 0f;
		if (t >= end) return 1f;
		float u = (t - start) / (end - start);
		if (!allowBlink) return u * u * (3f - 2f * u);
		// Single-blip CRT wink-in
		if (u < 0.28f) return Mathf.Lerp(0f, 0.85f, u / 0.28f);
		if (u < 0.44f) return 0.35f;
		return Mathf.Lerp(0.55f, 1f, (u - 0.44f) / 0.56f);
	}

	/// <summary>
	/// Applies subtle, readable visor jitter when exposed outdoors during a storm:
	/// smooth wind-buffet micro-tremor for dust/ash storms, and brief horizontal EM glitch ticks for solar storms.
	/// </summary>
	private void ApplyStormVisorInterference(bool exposed, float emIntensity, float windIntensity, bool budgetSuitMode, float suitWearRatio) {
		if (_ui?.Host?.CanvasRect == null) return;
		if (WorldManager.IsGamePaused || (!exposed && !budgetSuitMode)) {
			_ui.Host.CanvasRect.anchoredPosition = Vector2.zero;
			return;
		}

		float t = Time.unscaledTime;
		float ox = 0f;
		float oy = 0f;

		if (exposed) {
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
		}

		// Budget Emergency Suit CRT flyback horizontal sync micro-tick (subtle when fresh, widens slightly as suit decays)
		if (budgetSuitMode && SensoryConfig.EffectiveSensoryMotionEffects) {
			float twitchGate = Mathf.PerlinNoise(t * 7.5f, 23.7f);
			float threshold = Mathf.Lerp(0.91f, 0.78f, suitWearRatio);
			if (twitchGate > threshold) {
				float mag = ((twitchGate - threshold) / (1f - threshold)) * Mathf.Lerp(0.75f, 2.0f, suitWearRatio);
				float dir = Mathf.Sin(t * 139f) >= 0f ? 1f : -1f;
				ox += dir * mag;
			}
		}

		_ui.Host.CanvasRect.anchoredPosition = new Vector2(ox, oy);
	}

	/// <summary>
	/// Modulates only the HUD's own <see cref="UnityEngine.UI.Graphic"/> elements via
	/// <see cref="CanvasRenderer.SetColor"/> as an invisible CRT electron beam sweeps downward across
	/// the visor canvas, exciting each line of text, icon, and rule in turn with zero background tint
	/// or empty-glass streaks. In <paramref name="budgetSuitMode"/>, shifts non-critical elements to
	/// surplus P1 monochrome green phosphor with a heavier, slower 50 Hz hum bar.
	/// </summary>
	private void UpdateCrtEffects(float solarEmIntensity, float lowBatFlicker, bool budgetSuitMode, float suitWearRatio) {
		if (_ui?.CrtSweepGraphics == null || _ui.Host?.CanvasRect == null) return;

		bool booting = _coldBootActive || _bootElapsed < BootSweepTotalDuration;
		if (!WorldManager.IsGamePaused) {
			float dt = Time.unscaledDeltaTime;
			float sweepSpeed = budgetSuitMode
				? (0.24f + solarEmIntensity * 0.35f)
				: (booting ? 1.85f : (0.36f + solarEmIntensity * 0.40f));
			_crtSweepPhase = Mathf.Repeat(_crtSweepPhase + dt * sweepSpeed, 1f);
		}

		// Sweep runs top (+0.55) to bottom (-0.55) in normalised canvas height space.
		Transform canvasTf = _ui.Host.CanvasRect;
		float refHeight = Mathf.Max(1f, _ui.Host.ReferenceHeight);
		float beamNormY = Mathf.Lerp(0.56f, -0.56f, _crtSweepPhase);
		float baseLevel = budgetSuitMode
			? Mathf.Lerp(0.76f, 0.62f, suitWearRatio)
			: (lowBatFlicker < 0.92f ? 0.78f : 0.84f);
		float boostAmp = budgetSuitMode
			? (0.26f + suitWearRatio * 0.12f + solarEmIntensity * 0.08f)
			: ((booting ? 0.22f : 0.16f) + solarEmIntensity * 0.08f);
		float tailDecay = budgetSuitMode ? 9.5f : 18f;
		float tailMax = budgetSuitMode ? 0.24f : 0.16f;

		var graphics = _ui.CrtSweepGraphics;
		for (int i = 0; i < graphics.Length; i++) {
			var g = graphics[i];
			if (g == null || !g.isActiveAndEnabled) continue;

			CanvasRenderer cr = g.canvasRenderer;
			if (cr == null) continue;

			// Convert graphic centre into normalised canvas Y [-0.5 .. +0.5]
			float localY = canvasTf.InverseTransformPoint(g.rectTransform.position).y / refHeight;
			// Positive delta means the beam just passed below this element (phosphor persistence tail).
			float delta = localY - beamNormY;
			float excite = 0f;
			if (delta >= -0.03f && delta <= tailMax) {
				if (delta < 0f) {
					excite = 1f - (-delta / 0.03f);
				} else {
					excite = Mathf.Exp(-delta * tailDecay);
				}
			}

			float mult = Mathf.Clamp01(baseLevel + excite * boostAmp);
			cr.SetColor(new Color(mult, mult, mult, 1f));
		}
	}

	/// <summary>
	/// Updates the active <see cref="VisorHudBuilder.VisorProfile"/> from the worn closed EVA helmet
	/// (independent of which suit is equipped), or falls back to <see cref="VisorHudBuilder.VisorProfile.SensorLenses"/>.
	/// </summary>
	private void ApplyHelmetVisorProfile(GasMask closedEvaHelmet) {
		VisorHudBuilder.VisorProfile profile;
		if (closedEvaHelmet != null) {
			if (closedEvaHelmet is HarmSuitHelmet) {
				profile = VisorHudBuilder.VisorProfile.HarmHelmet;
			} else if (closedEvaHelmet.PrefabHash == HardsuitHelmetHash) {
				profile = VisorHudBuilder.VisorProfile.HardsuitHelmet;
			} else if (closedEvaHelmet.PrefabHash == EmergencyHelmetHash) {
				profile = VisorHudBuilder.VisorProfile.EmergencyHelmet;
			} else {
				profile = VisorHudBuilder.VisorProfile.SpaceHelmet;
			}
		} else {
			profile = VisorHudBuilder.VisorProfile.SensorLenses;
		}

		if (profile == _appliedProfile) return;
		_appliedProfile = profile;
		VisorHudBuilder.ApplyProfile(_ui, profile);
	}

	/// <summary>
	/// Strips non-essential telemetry (ECG biometrics, magnetometer compass, exterior weather/clock,
	/// EVA flight rails, and corner reticles) when wearing a disposable <see cref="EmergencySuit"/>
	/// without Biometrics Sensor Lenses, leaving bare-minimum life-support, warnings, and comms.
	/// </summary>
	private void ApplyBudgetSuitMode(bool budgetMode) {
		if (_ui == null) return;
		bool showFull = !budgetMode;
		if (_ui.CompassRect != null && _ui.CompassRect.gameObject.activeSelf != showFull) {
			_ui.CompassRect.gameObject.SetActive(showFull);
		}
		if (_ui.ExternalHeaderRow != null && _ui.ExternalHeaderRow.activeSelf != showFull) {
			_ui.ExternalHeaderRow.SetActive(showFull);
		}
		if (_ui.ExternalAtmosRow != null && _ui.ExternalAtmosRow.activeSelf != showFull) {
			_ui.ExternalAtmosRow.SetActive(showFull);
		}
		if (_ui.ExternalClock != null && _ui.ExternalClock.gameObject.activeSelf != showFull) {
			_ui.ExternalClock.gameObject.SetActive(showFull);
		}
		if (_ui.EmergencyDisclaimerRoot != null && _ui.EmergencyDisclaimerRoot.activeSelf != budgetMode) {
			_ui.EmergencyDisclaimerRoot.SetActive(budgetMode);
		}
		if (_ui.CornersGroup != null && _ui.CornersGroup.gameObject.activeSelf != showFull) {
			_ui.CornersGroup.gameObject.SetActive(showFull);
		}
		if (_ui.SuitHeaderText != null) {
			string expected = budgetMode ? "EMG SUIT" : "SUIT";
			if (_ui.SuitHeaderText.text != expected) {
				_ui.SuitHeaderText.text = expected;
			}
			_ui.SuitHeaderText.color = budgetMode ? VisorHudBuilder.P1GreenHeader : VisorHudBuilder.AmberHeader;
		}
		if (_ui.SuitHeaderRule != null) {
			_ui.SuitHeaderRule.color = budgetMode ? VisorHudBuilder.P1GreenDim : VisorHudBuilder.AmberDim;
		}
	}

	/// <summary>
	/// Returns an amber-phosphor micro-shimmer with occasional brief refresh dips, plus an
	/// ignition flicker while powering up and mild EM interference during an exposed solar storm.
	/// </summary>
	private static float ComputePhosphorFlicker(float currentAlpha, float targetAlpha, float solarEmIntensity) {
		float t = Time.unscaledTime;

		// Brief 2-pulse ignition flutter while powering on.
		if (targetAlpha > 0.01f && currentAlpha < targetAlpha * 0.95f) {
			float progress = currentAlpha / targetAlpha;
			if (progress > 0.25f && progress < 0.42f) return 0.45f;
			if (progress > 0.58f && progress < 0.68f) return 0.72f;
		}

		// Subtle phosphor hum (~±2.2%) plus rare brief EM refresh dip (~12%, stronger during solar storms).
		float hum = 1f + Mathf.Sin(t * 53f) * 0.014f + Mathf.Sin(t * 117f) * 0.008f;
		float glitchThreshold = Mathf.Lerp(0.87f, 0.78f, solarEmIntensity);
		float glitchDip = Mathf.Lerp(0.88f, 0.76f, solarEmIntensity);
		float glitch = Mathf.PerlinNoise(t * Mathf.Lerp(3.7f, 9.5f, solarEmIntensity), 11.3f) > glitchThreshold ? glitchDip : 1f;
		return hum * glitch;
	}

	/// <summary>
	/// Returns a stepped flicker multiplier when the active power source is below <see cref="LowBatteryThreshold"/>,
	/// running on Droid reserve capacitors, or drawing from a damaged battery cell. Holds a steady dim
	/// brownout instead of strobing when sensory flash effects are disabled.
	/// </summary>
	private static float ComputeLowBatteryFlicker(BatteryCell suitBat, BatteryCell lensesBat, bool onCapacitor = false, float cellDamage = 0f) {
		bool allowFlicker = !SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryRadiationFlashes;
		float t = Time.unscaledTime;
		if (onCapacitor) {
			if (!allowFlicker) return 0.60f;
			float capNoise = Mathf.PerlinNoise(t * 27f, 5.1f);
			return capNoise < 0.55f ? Mathf.Lerp(0.18f, 0.72f, capNoise / 0.55f) : 0.92f;
		}

		float minRatio = 1f;
		if (suitBat != null && suitBat.PowerStored > 0f) {
			minRatio = Mathf.Min(minRatio, suitBat.PowerRatio);
		}
		if (lensesBat != null && lensesBat.PowerStored > 0f) {
			minRatio = Mathf.Min(minRatio, lensesBat.PowerRatio);
		}

		float flicker = 1f;
		if (minRatio < LowBatteryThreshold) {
			float severity = 1f - (minRatio / LowBatteryThreshold);
			if (!allowFlicker) {
				flicker = Mathf.Lerp(0.95f, 0.76f, severity);
			} else {
				float n = Mathf.PerlinNoise(t * 19f, 3.7f);
				if (n < 0.35f * severity) {
					flicker = Mathf.Lerp(0.85f, 0.35f, severity);
				}
			}
		}

		if (cellDamage > 0.08f) {
			float rippleSev = Mathf.Clamp01((cellDamage - 0.08f) / 0.82f);
			if (!allowFlicker) {
				flicker = Mathf.Min(flicker, Mathf.Lerp(0.96f, 0.82f, rippleSev));
			} else {
				float r = Mathf.PerlinNoise(t * 31f, 17.9f);
				if (r < 0.28f * rippleSev) {
					flicker = Mathf.Min(flicker, Mathf.Lerp(0.88f, 0.45f, rippleSev));
				}
			}
		}

		return flicker;
	}

	/// <summary>
	/// Returns the clamped visor opacity configured in <see cref="DiegeticsConfig.VisorHudOpacity"/>.
	/// </summary>
	private static float GetConfiguredOpacity() {
		return DiegeticsConfig.VisorHudOpacity != null
			? Mathf.Clamp(DiegeticsConfig.VisorHudOpacity.Value, 0.25f, 1f)
			: 0.85f;
	}

	/// <summary>
	/// Maps paired Warning/Critical <see cref="StatusUpdate"/> instances to a single canonical family key
	/// so escalating or recovering alerts promote and demote in place rather than appearing twice.
	/// </summary>
	private static string GetAlertFamilyKey(StatusUpdates mgr, StatusUpdate su) {
		if (mgr != null) {
			if (ReferenceEquals(su, mgr.OxygenWarning) || ReferenceEquals(su, mgr.OxygenCritical)) return "OXYGEN";
			if (ReferenceEquals(su, mgr.AirTankWarning) || ReferenceEquals(su, mgr.AirTankCritical)) return "AIR_TANK";
			if (ReferenceEquals(su, mgr.FilterWarning) || ReferenceEquals(su, mgr.FilterCritical)) return "FILTER";
			if (ReferenceEquals(su, mgr.CoolantWarning) || ReferenceEquals(su, mgr.CoolantCritical)) return "COOLANT";
			if (ReferenceEquals(su, mgr.WasteWarning) || ReferenceEquals(su, mgr.WasteCritical)) return "WASTE";
			if (ReferenceEquals(su, mgr.PowerStateWarning) || ReferenceEquals(su, mgr.PowerStateCritical)) return "POWER";
			if (ReferenceEquals(su, mgr.PressureLowWarning) || ReferenceEquals(su, mgr.PressureLowCritical)) return "PRESSURE_LOW";
			if (ReferenceEquals(su, mgr.PressureHighWarning) || ReferenceEquals(su, mgr.PressureHighCritical)) return "PRESSURE_HIGH";
			if (ReferenceEquals(su, mgr.TemperatureLowWarning) || ReferenceEquals(su, mgr.TemperatureLowCritical)) return "TEMP_LOW";
			if (ReferenceEquals(su, mgr.TemperatureHighWarning) || ReferenceEquals(su, mgr.TemperatureHighCritical)) return "TEMP_HIGH";
			if (ReferenceEquals(su, mgr.ToxinsWarning) || ReferenceEquals(su, mgr.ToxinsCritical)) return "TOXINS";
			if (ReferenceEquals(su, mgr.LeakWarning) || ReferenceEquals(su, mgr.LeakCritical)) return "LEAK";
			if (ReferenceEquals(su, mgr.AccelerationWarning) || ReferenceEquals(su, mgr.AccelerationCritical)) return "ACCEL";
			if (ReferenceEquals(su, mgr.JetpackWarning) || ReferenceEquals(su, mgr.JetpackCritical)) return "JETPACK";
			if (ReferenceEquals(su, mgr.NutritionWarning) || ReferenceEquals(su, mgr.NutritionCritical)) return "NUTRITION";
			if (ReferenceEquals(su, mgr.HydrationWarning) || ReferenceEquals(su, mgr.HydrationCritical)) return "HYDRATION";
			if (ReferenceEquals(su, mgr.SanitationWarning) || ReferenceEquals(su, mgr.SanitationCritical) || ReferenceEquals(su, mgr.SoiledCritical)) return "SANITATION";
			if (ReferenceEquals(su, mgr.HygieneWarning) || ReferenceEquals(su, mgr.HygieneCritical)) return "HYGIENE";
			if (ReferenceEquals(su, mgr.MoodWarning) || ReferenceEquals(su, mgr.MoodCritical)) return "MOOD";
			if (ReferenceEquals(su, mgr.HealthWarning) || ReferenceEquals(su, mgr.HealthCritical)) return "HEALTH";
			if (ReferenceEquals(su, mgr.StunWarning) || ReferenceEquals(su, mgr.StunCritical)) return "STUN";
		}
		return su.DisplayName;
	}

	/// <summary>
	/// Returns an uppercase localised alert label for <paramref name="su"/>, falling back to a
	/// humanised form of <see cref="StatusUpdate.DisplayName"/> when vanilla's localisation table
	/// lacks an entry for <see cref="StatusUpdate.StringHash"/> (which would otherwise render as
	/// a raw <c>A:EN:...</c> sentinel).
	/// </summary>
	private static string FormatAlertLabel(StatusUpdate su) {
		string raw = Localization.InterfaceExists(su.StringHash) ? su.GetDisplayName() : null;
		if (!string.IsNullOrWhiteSpace(raw) && !IsMissingLocalizationSentinel(raw)) {
			return raw.ToUpperInvariant();
		}
		return HumanizeAlertDisplayName(su.DisplayName);
	}

	/// <summary>
	/// Detects vanilla <see cref="Localization"/> missing-key sentinels such as <c>A:EN:1085340350</c>
	/// or <c>I:EN:KeyName</c>.
	/// </summary>
	internal static bool IsMissingLocalizationSentinel(string text) {
		if (string.IsNullOrEmpty(text) || text.Length < 5) return false;
		if ((text[0] != 'A' && text[0] != 'I') || text[1] != ':') return false;
		int secondColon = text.IndexOf(':', 2);
		return secondColon > 2 && secondColon < text.Length - 1;
	}

	/// <summary>
	/// Splits a PascalCase/camelCase <see cref="StatusUpdate.DisplayName"/> into uppercase words
	/// (e.g. <c>SanitationCritical</c> to <c>SANITATION CRITICAL</c>).
	/// </summary>
	internal static string HumanizeAlertDisplayName(string displayName) {
		if (string.IsNullOrWhiteSpace(displayName)) return string.Empty;
		var sb = new System.Text.StringBuilder(displayName.Length + 6);
		for (int i = 0; i < displayName.Length; i++) {
			char c = displayName[i];
			if (c == '_') {
				if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
				continue;
			}
			if (i > 0 && char.IsUpper(c) && !char.IsUpper(displayName[i - 1]) && displayName[i - 1] != ' ' && displayName[i - 1] != '_') {
				sb.Append(' ');
			}
			sb.Append(char.ToUpperInvariant(c));
		}
		return sb.ToString().Trim();
	}
}
