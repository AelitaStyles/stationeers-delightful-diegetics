// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Prefabs;
using Stationeers.SensoryKit;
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
using Stationeers.ModKit;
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
	private const float ColdBootTotalDuration = 2.95f;
	private const float ColdBootCompassLockTime = 1.12f;
	private const float ColdBootPostLockTime = 1.38f;
	private const float ColdBootBannerEndTime = 2.55f;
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
	private static readonly int EmergencyHelmetHash = Animator.StringToHash("ItemEmergencySpaceHelmet");

	/// <summary>
	/// Tracks a recently cleared alert swiping off the right edge of the visor.
	/// </summary>
	private sealed class ExitingAlert {
		public string Key;
		public string Label;
		public bool IsCritical;
		public float Elapsed;
	}

	/// <summary>
	/// Tracks a single formatted chat transmission in the visor <c>COMMS</c> buffer.
	/// </summary>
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
	private bool _coldBootIsRobot;
	private float _crtSweepPhase;
	private float _flightAlpha;
	private float _currentBpm = 70f;
	private float _jetpackEmptyWarnTimer;
	private float _bioCycleTimer;
	private int _bioCycleIndex;
	private int _lastDisplayedBpm = -1;
	private string _lastDisplayedBpmText = string.Empty;
	private string _lastComposeText;
	private int _lastComposeCaret = -1;
	private bool _lastComposeCaretVisible;
	private string _lastCommsVoiceLabel;
	private float _nextTelemetryTime;
	private float _helmetActiveElapsedTime;
	private int _lastHeadingDeg = -1;
	private bool _wasAnyActive;
	private bool _wasHelmetActive;
	private bool _wasBiometricsActive;
	private bool _latchedBudgetSuitMode;
	private SpeciesClass _appliedSpecies;
	private VisorHudBuilder.VisorProfile _appliedProfile;
	private bool _hasLastHumanPos;
	private Human _lastTrackedHuman;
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
	public static bool IsOpticalHudActive => _instance != null && InventoryManager.ShowUi && _instance._powerAlpha > 0.15f;

	/// <summary>
	/// <c>true</c> while the 3D helmet/Droid visor systems (including the top-left <c>COMMS</c> feed) are active.
	/// </summary>
	public static bool IsCommsHudActive => _instance != null && InventoryManager.ShowUi && _instance._wasHelmetActive && _instance._powerAlpha > 0.15f;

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
		bool thirdPerson = CameraController.IsThirdPerson;
		Human human = InventoryManager.ParentHuman;
		bool humanAlive = human.IsAlive();
		ISuit liveSuit = humanAlive && human.Suit != null && human.Suit.AsThing.IsAlive() ? human.Suit : null;
		Interlocked.Exchange(ref _localEquippedSuitId, liveSuit != null ? liveSuit.AsThing.ReferenceId : 0);

		bool allowHud = !isTutorial && !thirdPerson && humanAlive && DiegeticsConfig.ShouldShowVisorHud;

		ISuit suit = allowHud ? liveSuit : null;
		GasMask closedEvaHelmet = allowHud ? PlayerStateHelper.GetClosedEvaHelmet(human) : null;
		SensorLenses lenses = null;
		bool hasPoweredLenses = allowHud && PlayerStateHelper.TryGetPoweredSensorLenses(human, out lenses);

		bool isRobot = allowHud && human.SpeciesClass == SpeciesClass.Robot;
		bool isEmergencySuit = allowHud && PlayerStateHelper.IsEmergencySuit(suit);
		bool robotOnCapacitor = isRobot && PlayerStateHelper.IsDroidOnReserveCapacitor(human);
		bool robotHudActive = isRobot && (PlayerStateHelper.HasPoweredSuit(human) || robotOnCapacitor);
		bool helmetActive = allowHud && closedEvaHelmet != null && (PlayerStateHelper.IsSuitPowered(suit) || isEmergencySuit);
		bool biometricsActive = hasPoweredLenses && BiometricsSensorPrefabBuilder.IsBiometricsChip(lenses.Sensor);

		bool systemsActive = helmetActive || robotHudActive;
		bool anyActive = systemsActive || biometricsActive;

		// Track unpowered -> powered transitions on the same worn suit (or Droid) before _ui early-out
		long currentPowerSourceId = isRobot
			? (human != null ? human.ReferenceId : 0)
			: (suit?.AsThing != null ? suit.AsThing.ReferenceId : 0);
		bool currentSourcePowered = isRobot
			? PlayerStateHelper.HasPoweredSuit(human)
			: (PlayerStateHelper.IsSuitPowered(suit) || isEmergencySuit);
		TrackPowerSourceColdBoot(currentPowerSourceId, currentSourcePowered, systemsActive, isRobot, isEmergencySuit);

		if (anyActive) {
			EnsureRigMounted();
		}

		// Age rolling chat entries even while unhelmeted or HUD-hidden so stale messages expire naturally.
		AgeCommsEntries();
		if (!systemsActive) {
			DrainPendingSoundAlert();
		}

		if (_ui == null || !_ui.Host.IsValid) {
			return;
		}

		// Respect vanilla's Hide HUD toggle (KeyMap.ToggleUi / '*') instantly without resetting boot state.
		if (!InventoryManager.ShowUi) {
			_ui.Host.SetActive(false);
			return;
		}

		AdvanceBootAndTimers(anyActive, systemsActive, biometricsActive, currentSourcePowered, isRobot, isEmergencySuit);

		float stunRatio = human?.DamageState != null ? Mathf.Clamp01(human.DamageState.Stun / 100f) : 0f;
		float capDim = robotOnCapacitor && !helmetActive ? Mathf.Lerp(0.74f, 0.30f, stunRatio) : 1f;
		if (anyActive) {
			_latchedBudgetSuitMode = helmetActive && !isRobot && !biometricsActive && isEmergencySuit;
		}
		bool budgetSuitMode = _latchedBudgetSuitMode;
		float targetAlpha = anyActive ? GetConfiguredOpacity() * capDim : 0f;
		_powerAlpha = Mathf.MoveTowards(_powerAlpha, targetAlpha, Time.unscaledDeltaTime * PowerFadeSpeed);

		if (_powerAlpha <= 0.001f) {
			_ui.Host.SetActive(false);
			return;
		}

		_ui.Host.SetActive(true);
		if (anyActive) {
			ApplyHelmetVisorProfile(closedEvaHelmet);
		}
		ApplyBudgetSuitMode(budgetSuitMode);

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

		_ui.Host.UpdateTransformAndInertia();
		float suitWearRatio = suit?.AsThing?.DamageState != null ? Mathf.Clamp01(suit.AsThing.DamageState.TotalRatio) : 0f;
		ApplyStormVisorInterference(exposedToStorm, solarStorm ? emIntensity : 0f, windIntensity, budgetSuitMode, suitWearRatio);
		UpdateHumanVelocity(human);
		if (!budgetSuitMode) {
			UpdateCompass(human);
		}
		UpdateCompassBanner(human, suit, systemsActive && !budgetSuitMode);
		UpdateCommsPanel(systemsActive);
		UpdateFlightTelemetry(human, systemsActive && !budgetSuitMode);
		UpdateJetpackEmptyAttempt(human, systemsActive && !budgetSuitMode);
		if (!budgetSuitMode) {
			UpdateEcgMonitor(human, exposedToStorm && solarStorm ? emIntensity : 0f);
		}

		UpdateTelemetryPoll(human, suit, closedEvaHelmet, anyActive, helmetActive, systemsActive, budgetSuitMode);

		if (systemsActive && !IsColdBootCalibrating) {
			UpdateWarningBadgeAnimations();
		}

		UpdateCrtEffects(exposedToStorm && solarStorm ? emIntensity : 0f, lowBatFlicker, budgetSuitMode, suitWearRatio);
	}

	/// <summary>
	/// Runs the throttled suit, warning, biometrics, and external atmosphere telemetry refresh.
	/// </summary>
	private void UpdateTelemetryPoll(
		Human human,
		ISuit suit,
		GasMask closedEvaHelmet,
		bool anyActive,
		bool helmetActive,
		bool systemsActive,
		bool budgetSuitMode
	) {
		bool coldBootStreaming = _coldBootActive && _coldBootElapsed < 1.55f;
		if (!anyActive || (!coldBootStreaming && Time.unscaledTime < _nextTelemetryTime)) return;

		_nextTelemetryTime = coldBootStreaming ? 0f : Time.unscaledTime + TelemetryPollInterval;
		_ui.SuitGroup.SetActive(helmetActive);
		_ui.BiometricsGroup.SetActive(!budgetSuitMode);
		bool showWarnings = systemsActive && !IsColdBootCalibrating;
		_ui.WarningsContainer.SetActive(showWarnings);

		ApplySpeciesIcons(human);
		if (helmetActive) {
			UpdateSuitTelemetry(suit, budgetSuitMode);
		}
		if (showWarnings) {
			UpdateActiveWarnings(suit);
		}
		if (!budgetSuitMode) {
			UpdateBiometricsTelemetry(human);
			UpdateExternalTelemetry(human, suit, closedEvaHelmet);
		}
	}

	/// <summary>
	/// <c>true</c> while cold-boot ADCs, 5-pip lamp tests, and the 1 mV ECG reference pulse are running prior to POST lock.
	/// </summary>
	private bool IsColdBootCalibrating => _coldBootActive && _coldBootElapsed < ColdBootPostLockTime;

	/// <summary>
	/// Returns the 0..1 full-scale 5-pip lamp-test sweep ratio prior to <see cref="ColdBootPostLockTime"/>.
	/// </summary>
	private float ColdBootLampTestRatio {
		get {
			if (_coldBootElapsed < 0.56f) return 0f;
			if (_coldBootElapsed < 1.08f) return Mathf.Clamp01((_coldBootElapsed - 0.56f) / 0.52f);
			return 1f;
		}
	}

	/// <summary>
	/// Tracks smoothed 3D player velocity each frame for both the EVA flight HUD and ECG exertion response.
	/// </summary>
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
		_lastCommsVoiceLabel = null;
		_nextTelemetryTime = 0f;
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
		_coldBootIsRobot = false;
		_coldBootElapsed = ColdBootTotalDuration;
		_pendingColdBootUntil = 0f;
		_trackedPowerSourceId = 0;
		_wasTrackedSourceUnpowered = false;
		_crtSweepPhase = 0f;
		_flightAlpha = 0f;
		_currentBpm = 70f;
		_jetpackEmptyWarnTimer = 0f;
		_bioCycleTimer = 0f;
		_bioCycleIndex = 0;
		_lastDisplayedBpm = -1;
		_lastDisplayedBpmText = string.Empty;
		_lastComposeText = null;
		_lastComposeCaret = -1;
		_lastComposeCaretVisible = false;
		_lastCommsVoiceLabel = null;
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
		_latchedBudgetSuitMode = false;
		_appliedSpecies = SpeciesClass.None;
		_appliedProfile = VisorHudBuilder.VisorProfile.None;
		_hasLastHumanPos = false;
		_lastTrackedHuman = null;
		_smoothedVelocity = Vector3.zero;
	}

	/// <summary>
	/// Destroys the mounted <see cref="VisorOverlayHost"/>, ECG texture, and clears UI references.
	/// </summary>
	private void DestroyRig() {
		_ui?.EcgGraphic?.ClearTrace();
		_ui?.Host?.Destroy();
		_ui = null;
	}
}
