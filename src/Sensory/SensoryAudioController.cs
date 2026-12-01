// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Sound;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using CharacterCustomisation;
using DelightfulDiegetics.Networking;
using DelightfulDiegetics.Networking.Messages;
using UnityEngine;
using UnityEngine.Audio;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Arbitrates progressive sensory audio across four non-competing anatomical/hardware channels:
/// <list type="number">
/// <item><description>Single Vocal Tract / Airway (strictly 1 sound at a time: breath, cough, shiver, impact grunt, last breath)</description></item>
/// <item><description>Internal Visceral / Bone-Conducted (BPM heartbeat, stomach rumble, opt-in tinnitus)</description></item>
/// <item><description>Physical Surface Contact (blunt body thud, burn sizzle)</description></item>
/// <item><description>Suit / Optics / Droid Electronics (Geiger clicks, CRT/comms static, Droid hum/servo/faults)</description></item>
/// </list>
/// Also models source-to-listener atmospheric pressure, vacuum gaps, helmet visor muffling, and wall/room
/// occlusion for 3D multiplayer cues.
/// </summary>
internal sealed partial class SensoryAudioController {
	private static readonly int BreathOutJumpLandHash = Animator.StringToHash("BreathOut_JumpLand");
	private static readonly int FemaleBreathOutJumpLandHash = Animator.StringToHash("FemaleBreathOut_JumpLand");
	private static readonly int BreathOutLastBreathHash = Animator.StringToHash("BreathOutLastBreath");

	private static readonly int SfxMixerHash = Animator.StringToHash("SFX");
	private static readonly int MasterMixerHash = Animator.StringToHash("Master");
	private static readonly int ExternalMixerHash = Animator.StringToHash("External");
	private static readonly int OccludedMixerHash = Animator.StringToHash("Occluded");

	private const float RemoteMaxAudibleRange = 18f;
	private const float RemoteMaxAudibleRangeSq = RemoteMaxAudibleRange * RemoteMaxAudibleRange;
	private const float FullAtmosPressureKpa = 3.0f;
	private const float VacuumCutoffKpa = 0.20f;
	private const float MinSharedVocalGapSeconds = 9.5f;

	private GameObject _host;
	private AudioSource _vocalSource;
	private AudioSource _heartbeatSource;
	private AudioSource _oneShot;
	private AudioSource _pitchedOneShot;
	private AudioSource _visorStaticLoop;
	private AudioSource _commsStaticLoop;
	private AudioSource _droidHumLoop;
	private AudioSource _tinnitusLoop;
	private GameObject _remote3DHost;
	private AudioSource _remote3DSource;

	private AudioMixerGroup _sfxGroup;
	private AudioMixerGroup _externalGroup;
	private AudioMixerGroup _occludedGroup;

	// Cached clips (bundle + procedural fallbacks)
	private AudioClip _hbS1;
	private AudioClip _hbS2;
	private AudioClip _stomachRumble;
	private AudioClip _coldShiver;
	private AudioClip[] _coughFemClips;
	private AudioClip[] _coughMascClips;
	private AudioClip[] _burnClips;
	private AudioClip[] _bruteClips;
	private AudioClip _droidServo;
	private AudioClip _geigerClick;
	private AudioClip _tinnitusClip;

	private bool _clipsLoaded;
	private bool _mixerAssigned;
	private float _hungerTimer = 18f;
	private float _thirstTimer = 22f;
	private float _coldTimer = 10f;
	private float _sharedVocalCooldown;
	private bool _lastVocalWasCough;
	private float _burnCooldown;
	private float _bruteCooldown;
	private float _droidServoTimer = 14f;
	private float _droidFaultCooldown;
	private float _geigerTimer = 0.2f;
	private float _tinnitusLevel;
	private float _commsCrackleTimer;
	private float _submersionCrackleTimer = 4f;
	private bool _pendingCough;
	private bool _pendingShiver;
	private float _pendingCoughVol;
	private float _pendingShiverVol;
	private bool _pendingIsFemale;
	private float _pendingMasterVol;

	private static SensoryAudioController _activeInstance;
	private static float _suppressBreathUntil;

	/// <summary>
	/// Returns <c>true</c> while a Channel 1 vocal cue (cough, shiver, winded impact grunt, or dying breath)
	/// or its post-cue recovery gap owns the airway so vanilla <c>Human.PlayBreathAudio</c> waits cleanly.
	/// </summary>
	internal static bool ShouldHoldBreathAudio => Time.unscaledTime < _suppressBreathUntil;

	/// <summary>
	/// Invoked from <c>Human.PlayBreathAudio</c> when a vanilla breath clip finishes, handing the airway
	/// to any queued cough or shiver reflex once an exhale cycle has completed.
	/// </summary>
	internal static bool TryConsumePendingVocalCue(Human human) {
		if (_activeInstance == null || human == null) return false;
		return _activeInstance.TryFirePendingVocalCue(human);
	}

	/// <summary>
	/// Ensures the audio host, 2D anatomical/hardware sources, and 3D remote source exist.
	/// </summary>
	public void Initialize(Transform parent) {
		if (GameManager.IsBatchMode || _host != null) return;

		_host = new GameObject("DD_SensoryAudio");
		_host.transform.SetParent(parent, worldPositionStays: false);
		_activeInstance = this;

		_vocalSource = Create2DSource(_host, loop: false);
		_heartbeatSource = Create2DSource(_host, loop: false);
		_oneShot = Create2DSource(_host, loop: false);
		_pitchedOneShot = Create2DSource(_host, loop: false);
		_visorStaticLoop = Create2DSource(_host, loop: true);
		_commsStaticLoop = Create2DSource(_host, loop: true);
		_droidHumLoop = Create2DSource(_host, loop: true);
		_tinnitusLoop = Create2DSource(_host, loop: true);

		_remote3DHost = new GameObject("DD_SensoryRemote3DAudio");
		_remote3DHost.transform.SetParent(_host.transform, worldPositionStays: false);
		_remote3DSource = _remote3DHost.AddComponent<AudioSource>();
		_remote3DSource.playOnAwake = false;
		_remote3DSource.loop = false;
		_remote3DSource.spatialBlend = 1f;
		_remote3DSource.minDistance = 1.2f;
		_remote3DSource.maxDistance = RemoteMaxAudibleRange;
		_remote3DSource.rolloffMode = AudioRolloffMode.Logarithmic;

		EnsureClipsLoaded();
	}

	/// <summary>
	/// Triggers a brief walkie-talkie comms crackle burst (e.g. behind a suit AI voice alert
	/// during a solar storm, liquid short, or low battery).
	/// </summary>
	public void TriggerCommsCrackle(float durationSeconds = 0.85f) {
		if (GameManager.IsBatchMode || !DiegeticsConfig.EffectiveSensoryAudio) return;
		_commsCrackleTimer = Mathf.Max(_commsCrackleTimer, durationSeconds);
	}

	/// <summary>
	/// Updates all four audio channels for the current frame.
	/// </summary>
	public void Tick(Human human, in SensorySnapshot snap, float dt) {
		if (GameManager.IsBatchMode || _host == null) return;

		float masterVol = DiegeticsConfig.EffectiveSensoryAudioVolume;
		if (!snap.Valid || masterVol <= 0.001f || WorldManager.IsGamePaused) {
			SilenceLoops(dt);
			return;
		}

		EnsureClipsLoaded();
		EnsureMixerAssigned();
		float clampedDt = Mathf.Min(dt, 0.1f);

		_sharedVocalCooldown = Mathf.Max(0f, _sharedVocalCooldown - clampedDt);
		_burnCooldown = Mathf.Max(0f, _burnCooldown - clampedDt);
		_bruteCooldown = Mathf.Max(0f, _bruteCooldown - clampedDt);
		_droidFaultCooldown = Mathf.Max(0f, _droidFaultCooldown - clampedDt);
		_commsCrackleTimer = Mathf.Max(0f, _commsCrackleTimer - clampedDt);

		bool voiceAlertSpeaking = StatusUpdates.Instance?.Audio != null && StatusUpdates.Instance.Audio.isPlaying;
		float calloutDuck = voiceAlertSpeaking ? 0.62f : 1.0f;

		if (!snap.IsRobot) {
			SyncVocalMixerToBreathChannel(human);
			TickOrganicAudio(human, in snap, clampedDt, masterVol);
		} else {
			_pendingCough = false;
			_pendingShiver = false;
			TickDroidAudio(human, in snap, clampedDt, masterVol, calloutDuck);
		}

		TickRadiationAndStaticAudio(in snap, clampedDt, masterVol, calloutDuck);
		TickTinnitusAudio(in snap, clampedDt, masterVol);
	}

	/// <summary>
	/// Stops all looping sources and resets airway/cooldown state on world unload.
	/// </summary>
	public void ClearSessionState() {
		StopLoop(_visorStaticLoop);
		StopLoop(_commsStaticLoop);
		StopLoop(_droidHumLoop);
		StopLoop(_tinnitusLoop);
		if (_vocalSource != null && _vocalSource.isPlaying) _vocalSource.Stop();
		if (_heartbeatSource != null && _heartbeatSource.isPlaying) _heartbeatSource.Stop();
		if (_oneShot != null && _oneShot.isPlaying) _oneShot.Stop();
		if (_pitchedOneShot != null && _pitchedOneShot.isPlaying) _pitchedOneShot.Stop();
		if (_remote3DSource != null && _remote3DSource.isPlaying) _remote3DSource.Stop();

		_mixerAssigned = false;
		_hungerTimer = 18f;
		_thirstTimer = 22f;
		_coldTimer = 10f;
		_sharedVocalCooldown = 0f;
		_lastVocalWasCough = false;
		_burnCooldown = 0f;
		_bruteCooldown = 0f;
		_droidServoTimer = 14f;
		_droidFaultCooldown = 0f;
		_geigerTimer = 0.2f;
		_tinnitusLevel = 0f;
		_commsCrackleTimer = 0f;
		_submersionCrackleTimer = 4f;
		_pendingCough = false;
		_pendingShiver = false;
		_suppressBreathUntil = 0f;
	}

	/// <summary>
	/// Releases procedural <see cref="AudioClip"/> instances and destroys the audio host on shutdown.
	/// </summary>
	public void Dispose() {
		ClearSessionState();
		DestroyProceduralClip(ref _geigerClick);
		DestroyProceduralClip(ref _tinnitusClip);
		if (_hbS1 != null && _hbS1.name.StartsWith("DD_Proc_")) DestroyProceduralClip(ref _hbS1);
		if (_hbS2 != null && _hbS2.name.StartsWith("DD_Proc_")) DestroyProceduralClip(ref _hbS2);
		_hbS1 = null;
		_hbS2 = null;
		_stomachRumble = null;
		_coldShiver = null;
		_droidServo = null;
		_coughFemClips = null;
		_coughMascClips = null;
		_burnClips = null;
		_bruteClips = null;

		if (_host != null) {
			Object.Destroy(_host);
			_host = null;
		}
		_vocalSource = null;
		_heartbeatSource = null;
		_oneShot = null;
		_pitchedOneShot = null;
		_visorStaticLoop = null;
		_commsStaticLoop = null;
		_droidHumLoop = null;
		_tinnitusLoop = null;
		_remote3DHost = null;
		_remote3DSource = null;
		_sfxGroup = null;
		_externalGroup = null;
		_occludedGroup = null;
		if (ReferenceEquals(_activeInstance, this)) {
			_activeInstance = null;
		}
		_clipsLoaded = false;
		_mixerAssigned = false;
	}

	/// <summary>
	/// Drives organic cues across Channel 1 (vocal tract), Channel 2 (visceral), and Channel 3 (surface hits).
	/// </summary>
	private void TickOrganicAudio(Human human, in SensorySnapshot snap, float dt, float masterVol) {
		StopLoop(_droidHumLoop);

		// Tier 0 (Channel 1): Death — preempts the vocal tract permanently
		if (snap.JustDied && human != null) {
			_pendingCough = false;
			_pendingShiver = false;
			StopActiveBreathClip(human);
			if (_vocalSource != null && _vocalSource.isPlaying) _vocalSource.Stop();
			HoldBreathAudio(3.0f);
			if (HasBreathableMedium(human)) {
				human.PlaySound(BreathOutLastBreathHash, 0.85f * masterVol, 1f);
			}
		}
		if (snap.IsDead) {
			_pendingCough = false;
			_pendingShiver = false;
			return;
		}

		// Channel 2 (Visceral): Live BPM-synced Heartbeat (trauma, severe hypoxia, critical heat, or deep Zrilian torpor)
		float torporPulse = snap.IsZrilian ? Mathf.InverseLerp(0.55f, 1.0f, snap.Hypothermia) * 0.55f : 0f;
		float hbSeverity = Mathf.Max(
			Mathf.Max(snap.Trauma, torporPulse),
			Mathf.Max(
				Mathf.InverseLerp(0.45f, 0.95f, snap.Hypoxia) * 0.85f,
				Mathf.InverseLerp(0.55f, 1.0f, snap.Hyperthermia) * 0.70f
			)
		);
		if (hbSeverity > 0.08f && _heartbeatSource != null) {
			float hbVol = Mathf.Lerp(0.14f, 0.62f, hbSeverity) * masterVol;
			_heartbeatSource.pitch = snap.IsZrilian ? 0.82f : 1.0f;
			if (snap.BeatS1Triggered && _hbS1 != null) {
				_heartbeatSource.PlayOneShot(_hbS1, hbVol);
			}
			if (snap.BeatS2Triggered && _hbS2 != null) {
				_heartbeatSource.PlayOneShot(_hbS2, hbVol * 0.82f);
			}
		}

		// Channel 3 (Surface) + Tier 1 (Channel 1): Sudden Brute Trauma (body thud + winded vocal exhale)
		if (snap.BruteHitIntensity > 0f && _bruteCooldown <= 0f) {
			_bruteCooldown = 0.35f;
			float baseVol = Mathf.Lerp(0.28f, 0.68f, snap.BruteHitIntensity);
			if (PlayRandomPitched(_pitchedOneShot, _bruteClips, baseVol * masterVol, 0.94f, 1.06f, out byte variant, out float pitch, out _)
				&& HasAudibleWorldAtmosphere(human)) {
				DiegeticsNetwork.SendSensoryAudio(human.ReferenceId, SensoryCueKind.BruteHit, variant, pitch, baseVol);
			}
			if (human != null && !snap.IsUnconscious && HasBreathableMedium(human) && human.BreathingState != BreathingState.NoAir) {
				StopActiveBreathClip(human);
				if (_vocalSource != null && _vocalSource.isPlaying) _vocalSource.Stop();
				human._breathIn = false; // Next regular breath after getting winded will naturally be an inhale
				HoldBreathAudio(0.90f);
				int breathHash = snap.IsFemale ? FemaleBreathOutJumpLandHash : BreathOutJumpLandHash;
				human.PlaySound(breathHash, Mathf.Lerp(0.35f, 0.75f, snap.BruteHitIntensity) * masterVol, GetHeliumPitch(human));
			}
		}

		// Channel 3 (Surface): Active Burn Sizzle
		if (snap.BurnTickIntensity > 0f && _burnCooldown <= 0f) {
			_burnCooldown = 2.2f;
			float baseVol = Mathf.Lerp(0.20f, 0.48f, snap.BurnTickIntensity);
			if (PlayRandomPitched(_pitchedOneShot, _burnClips, baseVol * masterVol, 0.95f, 1.06f, out byte variant, out float pitch, out _)
				&& HasAudibleWorldAtmosphere(human)) {
				DiegeticsNetwork.SendSensoryAudio(human.ReferenceId, SensoryCueKind.BurnSizzle, variant, pitch, baseVol);
			}
		}

		if (snap.IsUnconscious) {
			_pendingCough = false;
			_pendingShiver = false;
			return;
		}

		// Channel 2 (Visceral): Hunger stomach rumble — ducked during life-threatening trauma/hypoxia crisis
		float crisisLevel = Mathf.Max(snap.Trauma, snap.Hypoxia);
		if (snap.Hunger > 0.05f && crisisLevel < 0.80f && _stomachRumble != null) {
			_hungerTimer -= dt;
			if (_hungerTimer <= 0f) {
				float crisisDuck = Mathf.Lerp(1.0f, 0.30f, Mathf.InverseLerp(0.45f, 0.80f, crisisLevel));
				float vol = Mathf.Lerp(0.22f, 0.42f, snap.Hunger) * crisisDuck * masterVol;
				_pitchedOneShot.pitch = Random.Range(0.95f, 1.05f);
				_pitchedOneShot.PlayOneShot(_stomachRumble, vol);
				_hungerTimer = Mathf.Lerp(82f, 36f, snap.Hunger) * Random.Range(0.85f, 1.15f);
			}
		} else {
			_hungerTimer = Mathf.Min(_hungerTimer, 18f);
		}

		// Tier 3 (Channel 1 — Single Vocal Tract Arbiter): yield completely during vacuum or emergency suffocation
		if (!CanUseVocalTractForReflex(human)) {
			_pendingCough = false;
			_pendingShiver = false;
			return;
		}

		// 5. Thirst — gender-matched dry cough (< 30% hydration)
		AudioClip[] coughPool = GetCoughPool(snap.IsFemale);
		if (snap.Thirst > 0.05f && coughPool != null && coughPool.Length > 0) {
			_thirstTimer -= dt;
			if (_thirstTimer <= 0f) {
				_pendingCough = true;
				_pendingCoughVol = Mathf.Lerp(0.22f, 0.44f, snap.Thirst);
				_pendingIsFemale = snap.IsFemale;
				_pendingMasterVol = masterVol;
			}
		} else {
			_pendingCough = false;
			_thirstTimer = Mathf.Min(_thirstTimer, 18f);
		}

		// 6. Cold — mammalian shiver (< 8 °C; ectothermic Zrilians enter silent brumation instead)
		if (!snap.IsZrilian && !snap.SuppressShiver && snap.Hypothermia > 0.14f && _coldShiver != null) {
			_coldTimer -= dt;
			if (_coldTimer <= 0f) {
				_pendingShiver = true;
				_pendingShiverVol = Mathf.Lerp(0.18f, 0.44f, snap.Hypothermia);
				_pendingIsFemale = snap.IsFemale;
				_pendingMasterVol = masterVol;
			}
		} else {
			_pendingShiver = false;
			_coldTimer = Mathf.Min(_coldTimer, 10f);
		}

		if ((_pendingCough || _pendingShiver) && !ShouldHoldBreathAudio && !IsBreathAudioPlaying(human)) {
			TryFirePendingVocalCue(human);
		}
	}

	/// <summary>
	/// Drives Channel 4 synthetic Droid cues: pitch-modulated electronics/thermal hum, cryo/load servo whine,
	/// cell voltage ripple, liquid shorting crackle, and electrical faults.
	/// </summary>
	private void TickDroidAudio(Human human, in SensorySnapshot snap, float dt, float masterVol, float calloutDuck) {
		if (snap.IsDead) {
			StopLoop(_droidHumLoop);
			return;
		}

		float strain = Mathf.Max(
			Mathf.Max(snap.DroidPowerStrain, snap.DroidHullDamage),
			Mathf.Max(snap.DroidCellDamage * 0.80f, Mathf.Max(snap.DroidHeatStrain * 0.85f, snap.DroidCryoStrain * 0.55f))
		);

		float targetHum = strain > 0.05f ? Mathf.Lerp(0.05f, 0.25f, strain) * calloutDuck * masterVol : 0f;
		if (_droidHumLoop != null && targetHum > 0.002f) {
			float sagPitch = Mathf.Lerp(1.0f, 0.78f, Mathf.Max(snap.DroidPowerStrain, snap.DroidCryoStrain * 0.65f));
			float heatPitch = snap.DroidHeatStrain * 0.09f;
			float cellWarble = snap.DroidCellDamage > 0.05f
				? (Mathf.PerlinNoise(Time.unscaledTime * 14f, 9.3f) - 0.5f) * 0.12f * snap.DroidCellDamage
				: 0f;
			_droidHumLoop.pitch = Mathf.Clamp(sagPitch + heatPitch + cellWarble, 0.70f, 1.18f);
		}
		UpdateLoopVolume(_droidHumLoop, targetHum, dt, fadeSpeed: 2.5f);

		float cryoMoveStrain = snap.DroidCryoStrain * (0.35f + snap.Exertion01 * 0.65f);
		float servoDrive = Mathf.Max(Mathf.Max(snap.DroidPowerStrain, snap.DroidHullDamage), cryoMoveStrain);
		if (servoDrive > 0.28f && _droidServo != null) {
			_droidServoTimer -= dt;
			if (_droidServoTimer <= 0f) {
				float baseVol = Mathf.Lerp(0.16f, 0.38f, servoDrive);
				float pitch = Mathf.Lerp(1.0f, 0.78f, Mathf.Max(snap.DroidPowerStrain, snap.DroidCryoStrain * 0.85f));
				_pitchedOneShot.pitch = pitch;
				_pitchedOneShot.PlayOneShot(_droidServo, baseVol * masterVol);
				if (HasAudibleWorldAtmosphere(human)) {
					DiegeticsNetwork.SendSensoryAudio(human.ReferenceId, SensoryCueKind.DroidServo, 0, pitch, baseVol);
				}
				_droidServoTimer = Mathf.Lerp(26f, 9f, servoDrive) * Random.Range(0.8f, 1.2f);
			}
		} else {
			_droidServoTimer = Mathf.Min(_droidServoTimer, 12f);
		}

		float shortDrive = Mathf.Max(snap.DroidSubmersion, snap.DroidOnCapacitor ? Mathf.Clamp01(snap.StunRatio + 0.35f) : 0f);
		if (shortDrive > 0.12f) {
			_submersionCrackleTimer -= dt;
			if (_submersionCrackleTimer <= 0f) {
				TriggerCommsCrackle(Random.Range(0.22f, 0.50f));
				_submersionCrackleTimer = Mathf.Lerp(7.5f, 2.2f, shortDrive) * Random.Range(0.75f, 1.25f);
			}
		} else {
			_submersionCrackleTimer = Mathf.Min(_submersionCrackleTimer, 3.5f);
		}

		if (snap.DroidFaultIntensity > 0.20f && _droidFaultCooldown <= 0f) {
			_droidFaultCooldown = 1.6f;
			float baseVol = Mathf.Lerp(0.30f, 0.65f, snap.DroidFaultIntensity);
			if (human != null) {
				human.PlaySound(Defines.Sounds.ElectricalFailure, baseVol * masterVol, 1f);
				if (HasAudibleWorldAtmosphere(human)) {
					DiegeticsNetwork.SendSensoryAudio(human.ReferenceId, SensoryCueKind.DroidFault, 0, 1f, baseVol);
				}
			}
			TriggerCommsCrackle(0.55f);
		}
	}

	/// <summary>
	/// Drives Channel 4 Poisson Geiger clicks, CRT visor static bed (ducked during suit voice alerts),
	/// and walkie-talkie comms crackle bursts.
	/// </summary>
	private void TickRadiationAndStaticAudio(in SensorySnapshot snap, float dt, float masterVol, float calloutDuck) {
		if (snap.IsDead) {
			UpdateLoopVolume(_visorStaticLoop, 0f, dt, 4f);
			UpdateLoopVolume(_commsStaticLoop, 0f, dt, 6f);
			return;
		}

		bool hasElectronics = snap.HasPoweredOptics || snap.HasPoweredSuit || snap.IsRobot;
		if (hasElectronics && snap.Radiation > 0.04f && _geigerClick != null) {
			_geigerTimer -= dt;
			if (_geigerTimer <= 0f) {
				float rate = Mathf.Lerp(3.5f, 36f, snap.Radiation * snap.Radiation);
				float u = Mathf.Clamp(Random.value, 0.001f, 0.999f);
				_geigerTimer = -Mathf.Log(u) / rate;

				float vol = Mathf.Lerp(0.14f, 0.42f, snap.Radiation) * masterVol * Random.Range(0.7f, 1.1f);
				_oneShot.PlayOneShot(_geigerClick, vol);
			}
		} else {
			_geigerTimer = Mathf.Min(_geigerTimer, 0.15f);
		}

		float droidShortStatic = snap.IsRobot
			? Mathf.Max(snap.DroidSubmersion * 0.65f, snap.DroidOnCapacitor ? 0.50f : 0f)
			: 0f;
		float visorStaticDrive = snap.HasPoweredOptics
			? Mathf.Max(
				Mathf.Max(snap.SolarStormExposure * 0.85f, Mathf.InverseLerp(0.25f, 1.0f, snap.Radiation) * 0.70f),
				droidShortStatic
			)
			: 0f;
		float targetVisorVol = visorStaticDrive > 0.04f
			? Mathf.Lerp(0.03f, 0.16f, visorStaticDrive) * calloutDuck * masterVol
			: 0f;
		UpdateLoopVolume(_visorStaticLoop, targetVisorVol, dt, fadeSpeed: 3.0f);

		float targetCommsVol = _commsCrackleTimer > 0f ? 0.18f * masterVol : 0f;
		UpdateLoopVolume(_commsStaticLoop, targetCommsVol, dt, fadeSpeed: 8.0f);
	}

	/// <summary>
	/// Drives Channel 2 opt-in concussion tinnitus on heavy stun spikes, fading smoothly as stun recovers.
	/// </summary>
	private void TickTinnitusAudio(in SensorySnapshot snap, float dt, float masterVol) {
		if (!DiegeticsConfig.EffectiveSensoryTinnitus || snap.IsDead || snap.IsRobot) {
			_tinnitusLevel = 0f;
			UpdateLoopVolume(_tinnitusLoop, 0f, dt, fadeSpeed: 5f);
			return;
		}

		if (snap.StunSpikeIntensity > 0.25f) {
			_tinnitusLevel = Mathf.Max(_tinnitusLevel, snap.StunSpikeIntensity);
		}
		if (snap.StunRatio > 0.50f) {
			_tinnitusLevel = Mathf.Max(_tinnitusLevel, Mathf.InverseLerp(0.50f, 0.95f, snap.StunRatio) * 0.75f);
		}

		_tinnitusLevel = Mathf.MoveTowards(_tinnitusLevel, 0f, dt * 0.18f);
		float targetVol = _tinnitusLevel > 0.02f ? _tinnitusLevel * 0.30f * masterVol : 0f;
		UpdateLoopVolume(_tinnitusLoop, targetVol, dt, fadeSpeed: 3.5f);
	}

	/// <summary>
	/// Smoothly fades out all continuous loops and clears queued vocal cues when paused or disabled.
	/// </summary>
	private void SilenceLoops(float dt) {
		float clampedDt = Mathf.Min(dt, 0.1f);
		UpdateLoopVolume(_visorStaticLoop, 0f, clampedDt, 6f);
		UpdateLoopVolume(_commsStaticLoop, 0f, clampedDt, 8f);
		UpdateLoopVolume(_droidHumLoop, 0f, clampedDt, 6f);
		UpdateLoopVolume(_tinnitusLoop, 0f, clampedDt, 6f);
		_pendingCough = false;
		_pendingShiver = false;
	}

	/// <summary>
	/// Loads all bundle clips once and creates procedural clips as needed.
	/// </summary>
	private void EnsureClipsLoaded() {
		if (_clipsLoaded) return;
		_clipsLoaded = true;

		_hbS1 = DiegeticsAudioBundle.GetClip("heartbeat_s1") ?? SensoryProceduralAudio.CreateFallbackHeartbeatS1();
		_hbS2 = DiegeticsAudioBundle.GetClip("heartbeat_s2") ?? SensoryProceduralAudio.CreateFallbackHeartbeatS2();
		_stomachRumble = DiegeticsAudioBundle.GetClip("stomach_rumble");
		_coldShiver = DiegeticsAudioBundle.GetClip("cold_shiver");
		_droidServo = DiegeticsAudioBundle.GetClip("droid_servo_stress");

		_coughFemClips = CollectNonNull(
			DiegeticsAudioBundle.GetClip("cough_fem")
		);
		_coughMascClips = CollectNonNull(
			DiegeticsAudioBundle.GetClip("cough_masc_1"),
			DiegeticsAudioBundle.GetClip("cough_masc_2")
		);
		_burnClips = CollectNonNull(
			DiegeticsAudioBundle.GetClip("burn_sizzle_1"),
			DiegeticsAudioBundle.GetClip("burn_sizzle_2")
		);
		_bruteClips = CollectNonNull(
			DiegeticsAudioBundle.GetClip("brute_hit_1"),
			DiegeticsAudioBundle.GetClip("brute_hit_2"),
			DiegeticsAudioBundle.GetClip("brute_hit_3"),
			DiegeticsAudioBundle.GetClip("brute_hit_4")
		);

		_geigerClick = SensoryProceduralAudio.CreateGeigerClick();
		_tinnitusClip = SensoryProceduralAudio.CreateTinnitusLoop();

		if (_visorStaticLoop != null) _visorStaticLoop.clip = DiegeticsAudioBundle.GetClip("visor_static_loop");
		if (_commsStaticLoop != null) _commsStaticLoop.clip = DiegeticsAudioBundle.GetClip("comms_static_loop");
		if (_droidHumLoop != null) _droidHumLoop.clip = DiegeticsAudioBundle.GetClip("droid_hum_loop");
		if (_tinnitusLoop != null) _tinnitusLoop.clip = _tinnitusClip;
	}

	/// <summary>
	/// Plays a random clip from <paramref name="clips"/> on <paramref name="source"/> with pitch variation,
	/// reporting the chosen variant index, pitch, and effective duration.
	/// </summary>
	private static bool PlayRandomPitched(
		AudioSource source,
		AudioClip[] clips,
		float volume,
		float minPitch,
		float maxPitch,
		out byte variant,
		out float pitch,
		out float duration
	) {
		variant = 0;
		pitch = 1f;
		duration = 0f;
		if (clips == null || clips.Length == 0 || source == null) return false;

		int idx = Random.Range(0, clips.Length);
		AudioClip clip = clips[idx];
		if (clip == null) return false;

		variant = (byte)idx;
		pitch = Mathf.Clamp(Random.Range(minPitch, maxPitch), 0.5f, 1.6f);
		duration = clip.length / Mathf.Max(0.5f, pitch);
		source.pitch = pitch;
		source.PlayOneShot(clip, volume);
		return true;
	}

	/// <summary>
	/// Resolves Stationeers' <c>SFX</c>, <c>External</c>, and <c>Occluded</c> <see cref="AudioMixerGroup"/>s
	/// and assigns them to sensory sources so volume sliders and <see cref="ListenerEffectManager"/> apply cleanly.
	/// </summary>
	private void EnsureMixerAssigned() {
		if (_mixerAssigned) return;

		AudioManager audioMgr = Singleton<AudioManager>.Instance;
		if (audioMgr != null && audioMgr.MixerGroups != null) {
			if (!audioMgr.MixerGroups.TryGetValue(SfxMixerHash, out _sfxGroup)) {
				audioMgr.MixerGroups.TryGetValue(MasterMixerHash, out _sfxGroup);
			}
			audioMgr.MixerGroups.TryGetValue(ExternalMixerHash, out _externalGroup);
			audioMgr.MixerGroups.TryGetValue(OccludedMixerHash, out _occludedGroup);
		}
		if (_sfxGroup == null) {
			_sfxGroup = StatusUpdates.Instance?.Audio?.outputAudioMixerGroup;
		}
		if (_sfxGroup == null) return;

		AssignMixer(_vocalSource, _sfxGroup);
		AssignMixer(_heartbeatSource, _sfxGroup);
		AssignMixer(_oneShot, _sfxGroup);
		AssignMixer(_pitchedOneShot, _sfxGroup);
		AssignMixer(_visorStaticLoop, _sfxGroup);
		AssignMixer(_commsStaticLoop, _sfxGroup);
		AssignMixer(_droidHumLoop, _sfxGroup);
		AssignMixer(_tinnitusLoop, _sfxGroup);
		AssignMixer(_remote3DSource, _externalGroup ?? _sfxGroup);
		_mixerAssigned = true;
	}

	/// <summary>
	/// Assigns <paramref name="group"/> to <paramref name="source"/> when non-null.
	/// </summary>
	private static void AssignMixer(AudioSource source, AudioMixerGroup group) {
		if (source != null) {
			source.outputAudioMixerGroup = group;
		}
	}

	/// <summary>
	/// Creates a non-spatial 2D <see cref="AudioSource"/> attached to <paramref name="host"/>.
	/// </summary>
	private static AudioSource Create2DSource(GameObject host, bool loop) {
		AudioSource src = host.AddComponent<AudioSource>();
		src.playOnAwake = false;
		src.loop = loop;
		src.spatialBlend = 0f;
		src.bypassReverbZones = true;
		src.volume = loop ? 0f : 1f;
		return src;
	}

	/// <summary>
	/// Smoothly fades a looping <see cref="AudioSource"/> towards <paramref name="targetVol"/>,
	/// starting and stopping playback cleanly to avoid idle DSP cost.
	/// </summary>
	private static void UpdateLoopVolume(AudioSource src, float targetVol, float dt, float fadeSpeed) {
		if (src == null || src.clip == null) return;
		if (targetVol > 0.002f) {
			if (!src.isPlaying) {
				src.volume = 0f;
				src.Play();
			}
			src.volume = Mathf.MoveTowards(src.volume, targetVol, dt * fadeSpeed);
		} else if (src.isPlaying) {
			src.volume = Mathf.MoveTowards(src.volume, 0f, dt * fadeSpeed);
			if (src.volume <= 0.001f) {
				src.Stop();
			}
		}
	}

	/// <summary>
	/// Immediately stops a looping <see cref="AudioSource"/>.
	/// </summary>
	private static void StopLoop(AudioSource src) {
		if (src == null) return;
		if (src.isPlaying) src.Stop();
		src.volume = 0f;
	}

	/// <summary>
	/// Filters out <c>null</c> entries from a candidate clip list.
	/// </summary>
	private static AudioClip[] CollectNonNull(params AudioClip[] candidates) {
		int count = 0;
		for (int i = 0; i < candidates.Length; i++) {
			if (candidates[i] != null) count++;
		}
		AudioClip[] result = new AudioClip[count];
		int idx = 0;
		for (int i = 0; i < candidates.Length; i++) {
			if (candidates[i] != null) result[idx++] = candidates[i];
		}
		return result;
	}

	/// <summary>
	/// Destroys a procedurally generated <see cref="AudioClip"/> and clears the reference.
	/// </summary>
	private static void DestroyProceduralClip(ref AudioClip clip) {
		if (clip != null) {
			Object.Destroy(clip);
			clip = null;
		}
	}
}
