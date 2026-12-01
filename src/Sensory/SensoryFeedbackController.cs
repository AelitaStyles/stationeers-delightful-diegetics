// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using DelightfulDiegetics.Networking.Messages;
using UnityEngine;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Persistent runtime coordinator for progressive 3-stage sensory health and damage feedback.
/// Orchestrates <see cref="SensoryStateTracker"/>, <see cref="SensoryAudioController"/>, and
/// <see cref="SensoryVisualOverlay"/> while respecting headless server mode, pause states,
/// and world teardown.
/// </summary>
[DefaultExecutionOrder(250)]
internal sealed class SensoryFeedbackController : MonoBehaviour {
	private static SensoryFeedbackController _instance;

	private readonly SensoryStateTracker _tracker = new();
	private readonly SensoryAudioController _audio = new();
	private readonly SensoryVisualOverlay _visuals = new();
	private SensorySnapshot _lastSnapshot;

	/// <summary>Most recent frame's smoothed physiological/robotic snapshot.</summary>
	public static SensorySnapshot CurrentSnapshot => _instance != null ? _instance._lastSnapshot : default;

	/// <summary>
	/// Creates the persistent sensory feedback host on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_SensoryHost");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<SensoryFeedbackController>();
	}

	/// <summary>
	/// Triggers a brief walkie-talkie comms crackle if a suit voice alert plays during a solar storm
	/// or when suit/Droid battery is critically low.
	/// </summary>
	public static void NotifySuitVoiceAlertPlaying() {
		if (GameManager.IsBatchMode || _instance == null) return;
		if (!DiegeticsConfig.EffectiveSensoryAudio) return;

		SensorySnapshot snap = _instance._lastSnapshot;
		if (!snap.Valid) return;

		if (snap.SolarStormExposure > 0.15f || snap.Radiation > 0.35f || snap.SuitBatteryRatio < 0.15f) {
			_instance._audio.TriggerCommsCrackle(0.85f);
		}
	}

	/// <summary>
	/// Triggers a brief radio squelch pip when an incoming multiplayer chat transmission arrives
	/// while wearing powered helmet/Droid optics.
	/// </summary>
	public static void NotifyIncomingCommsPip() {
		if (GameManager.IsBatchMode || _instance == null) return;
		if (!DiegeticsConfig.EffectiveSensoryAudio) return;

		SensorySnapshot snap = _instance._lastSnapshot;
		if (!snap.Valid || !snap.HasPoweredOptics) return;

		_instance._audio.TriggerCommsCrackle(0.16f);
	}

	/// <summary>
	/// Plays an external sensory audio cue from a remote multiplayer player in 3D space.
	/// </summary>
	public static void PlayRemoteCue(Human sourceHuman, SensoryCueKind cueKind, byte variant, float pitch, float volume) {
		if (GameManager.IsBatchMode || _instance == null) return;
		_instance._audio.PlayRemoteCue(sourceHuman, cueKind, variant, pitch, volume);
	}

	/// <summary>
	/// Resets tracked physiological state, stops looping audio, and hides overlays on world unload.
	/// </summary>
	public static void ClearSessionState() {
		SensoryAudioMessage.ClearSessionState();
		if (_instance == null) return;
		_instance._tracker.Reset();
		_instance._audio.ClearSessionState();
		_instance._visuals.ClearSessionState();
		_instance._lastSnapshot = default;
	}

	/// <summary>
	/// Releases procedural audio clips, textures, AudioBundle, and destroys the host on plugin teardown.
	/// </summary>
	public static void Shutdown() {
		SensoryAudioMessage.ClearSessionState();
		if (_instance != null) {
			_instance._audio.Dispose();
			_instance._visuals.Dispose();
			Destroy(_instance.gameObject);
			_instance = null;
		}
		DiegeticsAudioBundle.Unload();
	}

	/// <summary>
	/// Initialises sensory audio and visual subsystems on non-headless builds.
	/// </summary>
	private void Awake() {
		if (GameManager.IsBatchMode) return;
		_audio.Initialize(transform);
		_visuals.Initialize(transform);
	}

	/// <summary>
	/// Samples player state and drives sensory audio and overlay updates each frame.
	/// </summary>
	private void Update() {
		if (GameManager.IsBatchMode) return;

		bool enabled = !SensoryApi.IsYieldedToExternalHost
			&& (DiegeticsConfig.EffectiveSensoryAudio || DiegeticsConfig.EffectiveSensoryVisuals);
		if (!enabled
			|| GameManager.GameState != GameState.Running
			|| WorldManager.IsGamePaused
			|| GameManager.IsTutorial
			|| GameManager.IsNewTutorial) {
			_lastSnapshot = default;
			_audio.Tick(null, in _lastSnapshot, Time.unscaledDeltaTime);
			_visuals.ClearVisuals();
			return;
		}

		Human human = InventoryManager.ParentHuman;
		if (human == null) {
			_lastSnapshot = default;
			_audio.Tick(null, in _lastSnapshot, Time.unscaledDeltaTime);
			_visuals.ClearVisuals();
			return;
		}

		float dt = Time.deltaTime;
		_lastSnapshot = _tracker.Sample(human, dt);
		_audio.Tick(human, in _lastSnapshot, dt);
		_visuals.Tick(in _lastSnapshot, dt);
	}

	/// <summary>
	/// Applies camera post-processing and micro-motion after vanilla camera updates.
	/// </summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode || !_lastSnapshot.Valid) return;
		_visuals.ApplyCameraLateUpdate(in _lastSnapshot);
	}

	/// <summary>
	/// Releases sensory audio and visual resources when the host object is destroyed.
	/// </summary>
	private void OnDestroy() {
		_audio.Dispose();
		_visuals.Dispose();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}
}
