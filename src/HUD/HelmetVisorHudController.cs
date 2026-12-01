// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Threading;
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
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Prefabs;
using DelightfulDiegetics.Sensory;
using Stationeers.UiKit;
using UnityEngine;
using Weather;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Drives the 3D WorldSpace Helmet Visor HUD and Biometrics Sensor Lenses optical projection
/// via <see cref="VisorOverlayHost"/>. Handles low-battery flicker, telemetry polling,
/// contextual warnings, and centre-visor alert escalation banners.
/// </summary>
internal sealed partial class HelmetVisorHudController : MonoBehaviour {
	private const float PowerFadeSpeed = 4.2f;
	private const float FlightFadeSpeed = 6.5f;
	private const float TelemetryPollInterval = 0.10f;
	private const float LowBatteryThreshold = 0.08f;
	private const float InitialAlertAnimSuppressSeconds = 2.0f;
	private const float BootSweepTotalDuration = 0.56f;
	private const float ColdBootTotalDuration = 2.15f;
	private const float ColdBootPendingWindowSeconds = 6.0f;
	private const float FlightMaxVSpeed = 8f;
	private const float FlightVectorMaxRadius = 108f;

	private const float AlertSlideInDuration = 0.32f;
	private const float AlertHoldSolidDuration = 2.40f;
	private const float AlertRetractDuration = 0.45f;
	private const float AlertTotalAnimDuration = AlertSlideInDuration + AlertHoldSolidDuration + AlertRetractDuration;
	private const float AlertSwipeOutDuration = 0.28f;
	private const float CompassEdgeFadeWidth = 26f;
	private const string JetpackEmptyAlertKey = "DD_JetpackEmpty";
	private const float JetpackEmptyWarnDuration = 4.5f;
	private const float SoundAlertMinHoldDuration = 2.6f;
	private const float BannerAnimSpeed = 2.5f;
	private static readonly int HardsuitHelmetHash = Animator.StringToHash("ItemHardsuitHelmet");

	/// <summary>
	/// Tracks a recently cleared alert swiping off the right edge of the visor.
	/// </summary>
	private sealed class ExitingAlert {
		public string Key;
		public string Label;
		public bool IsCritical;
		public float Elapsed;
	}

	private sealed class CommsEntry {
		public string FormattedText;
		public bool IsLocal;
		public float Age;
	}

	private const float CommsHoldDuration = 12.0f;
	private const float CommsFadeDuration = 1.4f;
	private const float CommsTotalDuration = CommsHoldDuration + CommsFadeDuration;

	private static HelmetVisorHudController _instance;

	private VisorHudBuilder.HudElements _ui;
	private readonly Dictionary<string, int> _lastAlertSeverity = new();
	private readonly Dictionary<string, int> _currentAlertSeverity = new();
	private readonly Dictionary<string, StatusUpdate> _activeAlertUpdates = new();
	private readonly Dictionary<string, string> _lastAlertLabel = new();
	private readonly Dictionary<string, float> _alertAnimElapsed = new();
	private readonly List<ExitingAlert> _exitingAlerts = new();
	private readonly List<CommsEntry> _commsEntries = new(VisorHudBuilder.MaxCommsMessages);
	private readonly List<(string Label, string SubLabel, Color Color, bool IsCritical)> _bioStatusCycles = new(4);
	private readonly Dictionary<string, int> _lastBioStatusSeverity = new();

	private float _powerAlpha;
	private float _bootElapsed = BootSweepTotalDuration;
	private bool _coldBootActive;
	private float _coldBootElapsed = ColdBootTotalDuration;
	private float _pendingColdBootUntil;
	private long _trackedPowerSourceId;
	private bool _wasTrackedSourceUnpowered;
	private string _coldBootOsLabel = "EVA-OS v4.2 // COLD BOOT";
	private int _coldBootBatPct = 100;
	private bool _coldBootIsRobot;
	private bool _coldBootUsingAux;
	private int _coldBootLastStage = -1;
	private float _crtSweepPhase;
	private float _flightAlpha;
	private float _currentBpm = 70f;
	private float _jetpackEmptyWarnTimer;
	private float _bioCycleTimer;
	private int _bioCycleIndex;
	private float _nextTelemetryTime;
	private float _helmetActiveElapsedTime;
	private int _lastHeadingDeg = -1;
	private bool _wasAnyActive;
	private bool _wasHelmetActive;
	private bool _wasBiometricsActive;
	private bool _wasAltPeek;
	private SpeciesClass _appliedSpecies;
	private VisorHudBuilder.VisorProfile _appliedProfile;
	private bool _hasLastHumanPos;
	private Vector3 _lastHumanPos;
	private Vector3 _smoothedVelocity;

	// Below-compass storm / SoundAlert banner state (locked for thread-safe IC10 capture)
	private static readonly object SoundAlertLock = new();
	private static long _localEquippedSuitId;
	private static long _pendingSoundAlertSuitId;
	private static byte _pendingSoundAlertCode;
	private SoundAlert _activeSuitAlert;
	private float _suitAlertRemainingTime;
	private float _bannerAnimProgress;
	private float _bannerStripePhase;
	private string _bannerText = string.Empty;
	private Color _bannerColor = VisorHudBuilder.AmberPrimary;
	private bool _bannerAnimated;
	private bool _bannerCritical;

	/// <summary>
	/// Records a <see cref="SoundAlert"/> written to the local player's equipped suit (safe to call off-main-thread).
	/// Remote players' suits are ignored before locking so they cannot overwrite a local suit alert.
	/// </summary>
	internal static void NotifySuitSoundAlert(long suitReferenceId, byte soundAlertCode) {
		if (suitReferenceId == 0 || suitReferenceId != Interlocked.Read(ref _localEquippedSuitId)) return;
		lock (SoundAlertLock) {
			_pendingSoundAlertSuitId = suitReferenceId;
			_pendingSoundAlertCode = soundAlertCode;
		}
	}

	/// <summary>
	/// Appends an incoming or outgoing multiplayer chat message to the 3D visor <c>COMMS</c> feed.
	/// </summary>
	internal static void NotifyChatMessage(string displayName, string chatText, bool isLocal) {
		if (GameManager.IsBatchMode || _instance == null || string.IsNullOrWhiteSpace(chatText)) return;
		_instance.AddCommsMessage(displayName, chatText, isLocal);
	}

	/// <summary>
	/// <c>true</c> while the 3D helmet visor or biometrics optical HUD is currently visible.
	/// </summary>
	public static bool IsOpticalHudActive => _instance != null && _instance._powerAlpha > 0.15f;

	/// <summary>
	/// <c>true</c> while the 3D helmet/Droid visor systems (including the top-left <c>COMMS</c> feed) are active.
	/// </summary>
	public static bool IsCommsHudActive => _instance != null && _instance._wasHelmetActive && _instance._powerAlpha > 0.15f;

	/// <summary>
	/// Ensures the persistent visor HUD controller exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_VisorHudController");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<HelmetVisorHudController>();
	}

	/// <summary>
	/// Tears down the mounted visor rig and resets per-world state on world unload.
	/// </summary>
	public static void ClearSessionState() {
		_instance?.ResetSessionState();
	}

	/// <summary>
	/// Destroys the visor rig and controller on plugin unload.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) return;
		_instance.ResetSessionState();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>
	/// Destroys the mounted visor rig and clears the singleton reference on destruction.
	/// </summary>
	private void OnDestroy() {
		DestroyRig();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Evaluates helmet/lenses power state, fades the optical HUD, and updates inertia, compass, and telemetry.
	/// </summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode) return;
		if (GameManager.GameState != GameState.Running) {
			if (_ui != null) {
				ResetSessionState();
			}
			return;
		}

		bool isTutorial = GameManager.IsTutorial || GameManager.IsNewTutorial;
		bool thirdPerson = CameraController.Instance?.ThirdController?.enabled == true;
		Human human = InventoryManager.ParentHuman;
		Interlocked.Exchange(ref _localEquippedSuitId, human?.Suit?.AsThing != null ? human.Suit.AsThing.ReferenceId : 0);

		bool allowHud = !isTutorial && !thirdPerson && human != null && DiegeticsConfig.ShouldShowVisorHud;

		ISuit suit = allowHud ? human.Suit : null;
		GasMask closedEvaHelmet = allowHud ? PlayerStateHelper.GetClosedEvaHelmet(human) : null;
		SensorLenses lenses = null;
		bool hasPoweredLenses = allowHud && PlayerStateHelper.TryGetPoweredSensorLenses(human, out lenses);

		bool isRobot = allowHud && human.SpeciesClass == SpeciesClass.Robot;
		bool robotOnCapacitor = isRobot && PlayerStateHelper.IsDroidOnReserveCapacitor(human);
		bool robotHudActive = isRobot && (PlayerStateHelper.HasPoweredSuit(human) || robotOnCapacitor);
		bool helmetActive = allowHud && closedEvaHelmet != null && PlayerStateHelper.IsSuitPowered(suit);
		bool biometricsActive = hasPoweredLenses && BiometricsSensorPrefabBuilder.IsBiometricsChip(lenses.Sensor);

		bool systemsActive = helmetActive || robotHudActive;
		bool anyActive = systemsActive || biometricsActive;

		// Track unpowered -> powered transitions on the same worn suit (or Droid) before _ui early-out
		long currentPowerSourceId = isRobot
			? (human != null ? human.ReferenceId : 0)
			: (suit?.AsThing != null ? suit.AsThing.ReferenceId : 0);
		bool currentSourcePowered = isRobot
			? PlayerStateHelper.HasPoweredSuit(human)
			: PlayerStateHelper.IsSuitPowered(suit);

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

		if (justPoweredUpFromCold) {
			if (systemsActive) {
				StartColdBootSequence(human, suit, isRobot);
			} else {
				_pendingColdBootUntil = Time.unscaledTime + ColdBootPendingWindowSeconds;
			}
		}

		if (anyActive) {
			EnsureRigMounted();
		}

		if (_ui == null || !_ui.Host.IsValid) {
			return;
		}

		bool altPeek = MouseModeController.AltKeyDown;
		bool modeChanged = systemsActive != _wasHelmetActive || biometricsActive != _wasBiometricsActive || altPeek != _wasAltPeek;
		if (systemsActive && !_wasHelmetActive && _pendingColdBootUntil > Time.unscaledTime && currentSourcePowered) {
			StartColdBootSequence(human, suit, isRobot);
		} else if (anyActive && !_wasAnyActive && !_coldBootActive) {
			_bootElapsed = 0f;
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
		_wasAltPeek = altPeek;

		if (modeChanged) {
			_nextTelemetryTime = 0f;
		}

		if (!WorldManager.IsGamePaused) {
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

		float stunRatio = human?.DamageState != null ? Mathf.Clamp01(human.DamageState.Stun / 100f) : 0f;
		float capDim = robotOnCapacitor && !helmetActive ? Mathf.Lerp(0.74f, 0.30f, stunRatio) : 1f;
		float targetAlpha = anyActive ? GetConfiguredOpacity() * capDim : 0f;
		_powerAlpha = Mathf.MoveTowards(_powerAlpha, targetAlpha, Time.unscaledDeltaTime * PowerFadeSpeed);

		if (_powerAlpha <= 0.001f) {
			_ui.Host.SetActive(false);
			return;
		}

		_ui.Host.SetActive(true);
		ApplyHelmetVisorProfile(closedEvaHelmet);

		bool solarStorm = false;
		float windIntensity = 0f;
		float emIntensity = 0f;
		bool exposedToStorm = systemsActive && PlayerStateHelper.TryGetStormExposure(human, suit, out solarStorm, out windIntensity, out emIntensity);

		BatteryCell primaryBat = isRobot ? human.RobotBattery : (helmetActive ? suit?.Battery : null);
		float cellDamage = isRobot ? PlayerStateHelper.GetDroidBatteryDamageRatio(human) : 0f;
		float lowBatFlicker = ComputeLowBatteryFlicker(primaryBat, biometricsActive ? lenses?.Battery : null, robotOnCapacitor, cellDamage);
		float phosphorFlicker = ComputePhosphorFlicker(_powerAlpha, targetAlpha, exposedToStorm && solarStorm ? emIntensity : 0f);
		_ui.Host.SetAlpha(_powerAlpha * lowBatFlicker * phosphorFlicker);
		ApplyBootSweepAlpha();
		UpdateColdBootOverlay();

		_ui.Host.UpdateTransformAndInertia();
		ApplyStormVisorInterference(exposedToStorm, solarStorm ? emIntensity : 0f, windIntensity);
		UpdateHumanVelocity(human);
		UpdateCompass(human);
		UpdateCompassBanner(human, suit, systemsActive);
		UpdateCommsPanel(systemsActive);
		UpdateFlightTelemetry(human, systemsActive);
		UpdateJetpackEmptyAttempt(human, systemsActive);
		UpdateEcgMonitor(human, exposedToStorm && solarStorm ? emIntensity : 0f);

		if (anyActive && Time.unscaledTime >= _nextTelemetryTime) {
			_nextTelemetryTime = Time.unscaledTime + TelemetryPollInterval;
			_ui.SuitGroup.SetActive(helmetActive);
			_ui.BiometricsGroup.SetActive(true);
			_ui.WarningsContainer.SetActive(systemsActive);

			if (helmetActive) {
				UpdateSuitTelemetry(suit);
			}
			if (systemsActive) {
				UpdateActiveWarnings();
			}
			ApplySpeciesIcons(human);
			UpdateBiometricsTelemetry(human);
			UpdateExternalTelemetry(human, suit, closedEvaHelmet);
		}

		if (systemsActive) {
			UpdateWarningBadgeAnimations();
		}

		UpdateCrtEffects(exposedToStorm && solarStorm ? emIntensity : 0f, lowBatFlicker);
	}

	/// <summary>
	/// Initialises the 2.15 s cold-boot POST sequence when a worn suit or Droid powers up from empty.
	/// </summary>
	private void StartColdBootSequence(Human human, ISuit suit, bool isRobot) {
		_coldBootActive = true;
		_coldBootElapsed = 0f;
		_pendingColdBootUntil = 0f;
		_coldBootLastStage = -1;
		_coldBootIsRobot = isRobot;
		_coldBootUsingAux = isRobot && PlayerStateHelper.IsUsingHandheldAuxBattery(human);
		_coldBootBatPct = Mathf.RoundToInt(PlayerStateHelper.GetPrimaryPowerRatio(human) * 100f);
		_coldBootOsLabel = isRobot
			? "DROID-OS // COLD BOOT"
			: suit is HARMSuit
				? "HARM-OS v4.2 // COLD BOOT"
				: suit is HardSuit
					? "HARDSUIT-OS // COLD BOOT"
					: "EVA-OS v4.2 // COLD BOOT";
		_bootElapsed = BootSweepTotalDuration;
	}

	/// <summary>
	/// Updates the centre-upper cold-boot POST readout, expanding ignition rule, and progress bar.
	/// </summary>
	private void UpdateColdBootOverlay() {
		if (_ui?.ColdBootRoot == null || _ui.ColdBootGroup == null) return;

		if (!_coldBootActive) {
			if (_ui.ColdBootRoot.activeSelf) {
				_ui.ColdBootRoot.SetActive(false);
			}
			_ui.ColdBootGroup.alpha = 0f;
			return;
		}

		if (!_ui.ColdBootRoot.activeSelf) {
			_ui.ColdBootRoot.SetActive(true);
		}

		float t = _coldBootElapsed;
		float fadeIn = Mathf.Clamp01(t / 0.16f);
		float fadeOut = t < 1.68f ? 1f : Mathf.Clamp01(1f - (t - 1.68f) / (ColdBootTotalDuration - 1.68f));
		_ui.ColdBootGroup.alpha = fadeIn * fadeOut;

		if (_ui.ColdBootTitle != null) {
			_ui.ColdBootTitle.text = _coldBootOsLabel;
		}

		if (_ui.ColdBootRuleRect != null) {
			float ruleScale = Mathf.Clamp01(t / 0.24f);
			float eased = 1f - (1f - ruleScale) * (1f - ruleScale);
			_ui.ColdBootRuleRect.localScale = new Vector3(eased, 1f, 1f);
		}

		if (_ui.ColdBootBarFill != null) {
			float progress = Mathf.Clamp01((t - 0.18f) / 1.28f);
			_ui.ColdBootBarFill.anchorMax = new Vector2(progress, 1f);
		}

		int stage = t >= 1.28f ? 4 : t >= 0.92f ? 3 : t >= 0.56f ? 2 : t >= 0.20f ? 1 : 0;
		if (stage != _coldBootLastStage && _ui.ColdBootBody != null) {
			_coldBootLastStage = stage;
			string pwrLine = _coldBootUsingAux
				? $"AUX CELL ........ OK  ({_coldBootBatPct}%)"
				: $"PWR BUS ......... OK  ({_coldBootBatPct}%)";
			string sysLine = _coldBootIsRobot
				? "ACTUATOR BUS .... OK"
				: "LIFE SUPPORT .... OK";
			string bioLine = _coldBootIsRobot
				? "DIAGNOSTICS ..... ONLINE"
				: "BIO TELEMETRY ... ONLINE";

			_ui.ColdBootBody.text = stage switch {
				1 => pwrLine,
				2 => $"{pwrLine}\nEXT SENSORS ..... SYNC",
				3 => $"{pwrLine}\nEXT SENSORS ..... SYNC\n{sysLine}",
				4 => $"{pwrLine}\nEXT SENSORS ..... SYNC\n{sysLine}\n{bioLine}",
				_ => string.Empty
			};
		}
	}

	/// <summary>
	/// Applies staggered per-zone boot-up alpha multipliers when the visor powers on:
	/// uses the extended hardware bring-up during a cold boot, or the snappy 0.56 s wink-in otherwise.
	/// </summary>
	private void ApplyBootSweepAlpha() {
		bool allowBlink = !DiegeticsConfig.EffectiveSensoryVisuals || DiegeticsConfig.EffectiveSensoryRadiationFlashes;
		if (_coldBootActive) {
			float t = _coldBootElapsed;
			if (_ui.CornersGroup != null) _ui.CornersGroup.alpha = EvalBootWindow(t, 0.04f, 0.26f, allowBlink);
			if (_ui.CompassGroup != null) _ui.CompassGroup.alpha = EvalBootWindow(t, 0.54f, 0.78f, allowBlink);
			if (_ui.ExternalGroup != null) _ui.ExternalGroup.alpha = EvalBootWindow(t, 0.62f, 0.88f, allowBlink);
			if (_ui.SuitCanvasGroup != null) _ui.SuitCanvasGroup.alpha = EvalBootWindow(t, 0.92f, 1.18f, allowBlink);
			if (_ui.BiometricsCanvasGroup != null) _ui.BiometricsCanvasGroup.alpha = EvalBootWindow(t, 1.24f, 1.50f, allowBlink);
			return;
		}

		float b = _bootElapsed;
		if (_ui.CornersGroup != null) _ui.CornersGroup.alpha = EvalBootWindow(b, 0.00f, 0.14f, allowBlink);
		if (_ui.CompassGroup != null) _ui.CompassGroup.alpha = EvalBootWindow(b, 0.10f, 0.28f, allowBlink);
		if (_ui.ExternalGroup != null) _ui.ExternalGroup.alpha = EvalBootWindow(b, 0.20f, 0.38f, allowBlink);
		if (_ui.SuitCanvasGroup != null) _ui.SuitCanvasGroup.alpha = EvalBootWindow(b, 0.26f, 0.44f, allowBlink);
		if (_ui.BiometricsCanvasGroup != null) _ui.BiometricsCanvasGroup.alpha = EvalBootWindow(b, 0.34f, 0.52f, allowBlink);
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
		// Crisp single-blip CRT wink-in
		if (u < 0.28f) return Mathf.Lerp(0f, 0.85f, u / 0.28f);
		if (u < 0.44f) return 0.35f;
		return Mathf.Lerp(0.55f, 1f, (u - 0.44f) / 0.56f);
	}

	/// <summary>
	/// Applies subtle, readable visor jitter when exposed outdoors during a storm:
	/// smooth wind-buffet micro-tremor for dust/ash storms, and brief horizontal EM glitch ticks for solar storms.
	/// </summary>
	private void ApplyStormVisorInterference(bool exposed, float emIntensity, float windIntensity) {
		if (_ui?.Host?.CanvasRect == null) return;
		if (!exposed || WorldManager.IsGamePaused) {
			_ui.Host.CanvasRect.anchoredPosition = Vector2.zero;
			return;
		}

		float t = Time.unscaledTime;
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

		_ui.Host.CanvasRect.anchoredPosition = new Vector2(ox, oy);
	}

	/// <summary>
	/// Modulates only the HUD's own <see cref="UnityEngine.UI.Graphic"/> elements via
	/// <see cref="CanvasRenderer.SetColor"/> as an invisible CRT electron beam sweeps downward across
	/// the visor canvas—exciting each line of text, icon, and rule in turn with zero background tint
	/// or empty-glass streaks.
	/// </summary>
	private void UpdateCrtEffects(float solarEmIntensity, float lowBatFlicker) {
		if (_ui?.CrtSweepGraphics == null || _ui.Host?.CanvasRect == null) return;

		bool booting = _coldBootActive || _bootElapsed < BootSweepTotalDuration;
		if (!WorldManager.IsGamePaused) {
			float dt = Time.unscaledDeltaTime;
			float sweepSpeed = booting ? 1.85f : (0.36f + solarEmIntensity * 0.40f);
			_crtSweepPhase = Mathf.Repeat(_crtSweepPhase + dt * sweepSpeed, 1f);
		}

		// Sweep runs top (+0.55) to bottom (-0.55) in normalised canvas height space.
		Transform canvasTf = _ui.Host.CanvasRect;
		float refHeight = Mathf.Max(1f, _ui.Host.ReferenceHeight);
		float beamNormY = Mathf.Lerp(0.56f, -0.56f, _crtSweepPhase);
		float baseLevel = lowBatFlicker < 0.92f ? 0.78f : 0.84f;
		float boostAmp = (booting ? 0.22f : 0.16f) + solarEmIntensity * 0.08f;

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
			if (delta >= -0.025f && delta <= 0.16f) {
				if (delta < 0f) {
					excite = 1f - (-delta / 0.025f);
				} else {
					excite = Mathf.Exp(-delta * 18f);
				}
			}

			float mult = Mathf.Clamp01(baseLevel + excite * boostAmp);
			cr.SetColor(new Color(mult, mult, mult, 1f));
		}
	}

	/// <summary>
	/// Tracks smoothed 3D player velocity each frame for both the EVA flight HUD and ECG exertion response.
	/// </summary>
	private void UpdateHumanVelocity(Human human) {
		if (human == null) {
			_hasLastHumanPos = false;
			_smoothedVelocity = Vector3.zero;
			return;
		}
		Vector3 pos = human.transform.position;
		float dt = Time.deltaTime;
		if (_hasLastHumanPos && dt > 0.0001f && !WorldManager.IsGamePaused) {
			Vector3 rawVel = (pos - _lastHumanPos) / dt;
			_smoothedVelocity = Vector3.Lerp(_smoothedVelocity, rawVel, 1f - Mathf.Exp(-10f * dt));
		}
		_lastHumanPos = pos;
		_hasLastHumanPos = true;
	}

	/// <summary>
	/// Ensures the visor <see cref="VisorOverlayHost"/> is built and mounted under the active helmet overlay.
	/// </summary>
	private void EnsureRigMounted() {
		if (_ui != null && _ui.Host.IsMountedUnderCurrentOverlay()) {
			return;
		}

		DestroyRig();
		_ui = VisorHudBuilder.Build();
		_appliedSpecies = SpeciesClass.None;
		_appliedProfile = VisorHudBuilder.VisorProfile.None;
		_nextTelemetryTime = 0f;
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
	/// Returns a subtle amber-phosphor micro-shimmer with occasional brief refresh dips, plus a crisp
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
		bool allowFlicker = !DiegeticsConfig.EffectiveSensoryVisuals || DiegeticsConfig.EffectiveSensoryRadiationFlashes;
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
			if (ReferenceEquals(su, mgr.MoodWarning) || ReferenceEquals(su, mgr.MoodCritical)) return "MOOD";
			if (ReferenceEquals(su, mgr.HealthWarning) || ReferenceEquals(su, mgr.HealthCritical)) return "HEALTH";
			if (ReferenceEquals(su, mgr.StunWarning) || ReferenceEquals(su, mgr.StunCritical)) return "STUN";
		}
		return su.DisplayName;
	}

	/// <summary>
	/// Returns an uppercase localised alert label for <paramref name="su"/>.
	/// </summary>
	private static string FormatAlertLabel(StatusUpdate su) {
		string raw = su.GetDisplayName();
		return string.IsNullOrWhiteSpace(raw) ? su.DisplayName.ToUpperInvariant() : raw.ToUpperInvariant();
	}

	/// <summary>
	/// Destroys the visor rig and resets all per-session telemetry and alert state.
	/// </summary>
	private void ResetSessionState() {
		DestroyRig();
		_lastAlertSeverity.Clear();
		_currentAlertSeverity.Clear();
		_activeAlertUpdates.Clear();
		_lastAlertLabel.Clear();
		_alertAnimElapsed.Clear();
		_exitingAlerts.Clear();
		_commsEntries.Clear();
		_lastBioStatusSeverity.Clear();
		_powerAlpha = 0f;
		_bootElapsed = BootSweepTotalDuration;
		_coldBootActive = false;
		_coldBootElapsed = ColdBootTotalDuration;
		_pendingColdBootUntil = 0f;
		_trackedPowerSourceId = 0;
		_wasTrackedSourceUnpowered = false;
		_coldBootLastStage = -1;
		_crtSweepPhase = 0f;
		_flightAlpha = 0f;
		_currentBpm = 70f;
		_jetpackEmptyWarnTimer = 0f;
		_bioCycleTimer = 0f;
		_bioCycleIndex = 0;
		_bannerAnimProgress = 0f;
		_bannerStripePhase = 0f;
		_activeSuitAlert = SoundAlert.None;
		_suitAlertRemainingTime = 0f;
		Interlocked.Exchange(ref _localEquippedSuitId, 0);
		lock (SoundAlertLock) {
			_pendingSoundAlertSuitId = 0;
			_pendingSoundAlertCode = 0;
		}
		_bannerText = string.Empty;
		_bannerAnimated = false;
		_bannerCritical = false;
		_nextTelemetryTime = 0f;
		_helmetActiveElapsedTime = 0f;
		_lastHeadingDeg = -1;
		_wasAnyActive = false;
		_wasHelmetActive = false;
		_wasBiometricsActive = false;
		_wasAltPeek = false;
		_appliedSpecies = SpeciesClass.None;
		_appliedProfile = VisorHudBuilder.VisorProfile.None;
		_hasLastHumanPos = false;
		_smoothedVelocity = Vector3.zero;
	}

	/// <summary>
	/// Destroys the mounted <see cref="VisorOverlayHost"/>, ECG texture, and clears UI references.
	/// </summary>
	private void DestroyRig() {
		_ui?.EcgMonitor?.Dispose();
		_ui?.Host?.Destroy();
		_ui = null;
	}
}
