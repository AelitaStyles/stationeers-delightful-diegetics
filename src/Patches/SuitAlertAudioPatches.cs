// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using DelightfulDiegetics.Hud;
using HarmonyLib;
using Sound;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Gates robotic <see cref="StatusUpdates"/> voice callouts and <c>SFX_UI_Notify_*</c> alert beeps:
/// player-specific alerts (health, hunger, thirst, stun, mood, hygiene, G-load) require wearing a
/// powered suit (or being a powered Droid), while environmental atmospheric alerts (pressure,
/// temperature, toxins, oxygen) can also play in 3D space from a nearby unworn powered suit.
/// Biological sound effects (gasping, coughing, shivering, stomach rumble) remain unaffected.
/// </summary>
internal static class SuitAlertAudioPatches {
	private const float MaxUnwornSuitRangeSq = 22f * 22f;

	private static readonly int NotifyWarningHash = Animator.StringToHash("SFX_UI_Notify_WARNING");
	private static readonly int NotifyNoticeHash = Animator.StringToHash("SFX_UI_Notify_NOTICE");
	private static readonly int NotifyCriticalHash = Animator.StringToHash("SFX_UI_Notify_CRITICAL");
	private static readonly int NotifyCriticalRepeaterHash = Animator.StringToHash("SFX_UI_Notify_CRITICAL_Repeater");

	private static readonly HashSet<ISuit> LiveSuits = new();

	[ThreadStatic]
	private static StatusUpdate _currentStaticStatusUpdate;

	private static GameObject _unwornVoiceHost;
	private static AudioSource _unwornVoiceSource;
	private static SuitVoiceFollower _unwornVoiceFollower;

	/// <summary>
	/// Clears tracked live suits and stops any in-flight unworn suit voice audio on world unload.
	/// </summary>
	internal static void ClearSessionState() {
		LiveSuits.Clear();
		if (_unwornVoiceFollower != null) {
			_unwornVoiceFollower.Target = null;
		}
		if (_unwornVoiceSource != null && _unwornVoiceSource.isPlaying) {
			_unwornVoiceSource.Stop();
		}
	}

	/// <summary>
	/// Destroys the persistent 3D unworn-suit voice host on plugin teardown.
	/// </summary>
	internal static void Shutdown() {
		ClearSessionState();
		if (_unwornVoiceHost != null) {
			UnityEngine.Object.Destroy(_unwornVoiceHost);
			_unwornVoiceHost = null;
			_unwornVoiceSource = null;
			_unwornVoiceFollower = null;
		}
	}

	/// <summary>
	/// Returns <c>true</c> when suit-aware audio gating is active for the current session.
	/// </summary>
	private static bool IsSuitAudioGatingActive() {
		if (GameManager.IsBatchMode || GameManager.GameState != GameState.Running) return false;
		if (GameManager.IsTutorial || GameManager.IsNewTutorial) return false;
		return DiegeticsConfig.ShouldGateSuitAlerts;
	}

	/// <summary>
	/// Searches live suits for the closest powered unworn suit sharing the player's atmosphere (or carried
	/// by the player) within audible range.
	/// </summary>
	private static bool TryFindNearbyPoweredUnwornSuit(out Transform suitTransform, out bool carriedByPlayer) {
		suitTransform = null;
		carriedByPlayer = false;

		Human human = InventoryManager.ParentHuman;
		if (!human.IsAlive()) return false;

		Vector3 playerPos = human.Position;
		Atmosphere playerAtmos = human.WorldAtmosphere;
		float bestDistSq = MaxUnwornSuitRangeSq;
		Thing bestThing = null;
		bool bestCarried = false;

		foreach (ISuit candidate in LiveSuits) {
			if (!TryEvaluateUnwornSuitCandidate(candidate, human, playerPos, playerAtmos, bestDistSq, out Thing anchor, out float distSq, out bool carried)) {
				continue;
			}
			bestDistSq = distSq;
			bestThing = anchor;
			bestCarried = carried;
		}

		if (bestThing == null) return false;
		suitTransform = bestThing.ThingTransform;
		carriedByPlayer = bestCarried;
		return suitTransform != null;
	}

	/// <summary>
	/// Validates a single live suit candidate against range, power, ownership, and shared atmosphere checks.
	/// </summary>
	private static bool TryEvaluateUnwornSuitCandidate(
		ISuit candidate,
		Human human,
		Vector3 playerPos,
		Atmosphere playerAtmos,
		float maxDistSq,
		out Thing anchorThing,
		out float distSq,
		out bool onLocalPlayer
	) {
		anchorThing = null;
		distSq = 0f;
		onLocalPlayer = false;

		if (!IsEligibleUnwornSuit(candidate, human, out DynamicThing suitThing)) return false;

		Thing rootParent = suitThing.RootParent;
		onLocalPlayer = ReferenceEquals(rootParent, human);
		if (!onLocalPlayer && rootParent is Human) return false;

		anchorThing = rootParent != null ? rootParent : suitThing;
		Transform anchor = anchorThing.ThingTransform;
		if (anchor == null) return false;

		distSq = (anchor.position - playerPos).sqrMagnitude;
		return distSq <= maxDistSq && (onLocalPlayer || ReferenceEquals(playerAtmos, suitThing.WorldAtmosphere));
	}

	/// <summary>Returns whether <paramref name="candidate"/> is a live, powered suit other than the one worn by <paramref name="human"/>.</summary>
	private static bool IsEligibleUnwornSuit(ISuit candidate, Human human, out DynamicThing suitThing) {
		suitThing = null;
		if (candidate is UnityEngine.Object unitySuit && unitySuit == null) return false;
		if (!PlayerStateHelper.IsSuitPowered(candidate) || ReferenceEquals(candidate, human.Suit)) return false;
		if (candidate.AsThing is not DynamicThing dynamicSuit || !dynamicSuit.IsAlive()) return false;
		suitThing = dynamicSuit;
		return true;
	}

	/// <summary>
	/// Evaluates <paramref name="predicate"/> across all environmental atmospheric <see cref="StatusUpdate"/> slots.
	/// </summary>
	private static bool TryMatchEnvironmentalUpdate(StatusUpdates mgr, Func<StatusUpdate, bool> predicate, bool criticalOnly = false) {
		if (mgr == null) return false;
		if (MatchesCriticalEnvironmentalUpdate(mgr, predicate)) return true;
		return !criticalOnly && MatchesWarningEnvironmentalUpdate(mgr, predicate);
	}

	/// <summary>Checks critical atmospheric hazard <see cref="StatusUpdate"/> slots against <paramref name="predicate"/>.</summary>
	private static bool MatchesCriticalEnvironmentalUpdate(StatusUpdates mgr, Func<StatusUpdate, bool> predicate) {
		return predicate(mgr.PressureLowCritical)
			|| predicate(mgr.PressureHighCritical)
			|| predicate(mgr.TemperatureLowCritical)
			|| predicate(mgr.TemperatureHighCritical)
			|| predicate(mgr.ToxinsCritical)
			|| predicate(mgr.OxygenCritical);
	}

	/// <summary>Checks warning atmospheric hazard <see cref="StatusUpdate"/> slots against <paramref name="predicate"/>.</summary>
	private static bool MatchesWarningEnvironmentalUpdate(StatusUpdates mgr, Func<StatusUpdate, bool> predicate) {
		return predicate(mgr.PressureLowWarning)
			|| predicate(mgr.PressureHighWarning)
			|| predicate(mgr.TemperatureLowWarning)
			|| predicate(mgr.TemperatureHighWarning)
			|| predicate(mgr.ToxinsWarning)
			|| predicate(mgr.OxygenWarning);
	}

	/// <summary>
	/// Registers live <see cref="SuitBase"/> instances so unworn powered suits can emit environmental alerts.
	/// </summary>
	private static void RegisterLiveSuit(ISuit suit) {
		if (!GameManager.IsBatchMode && suit?.AsThing is Thing thing && thing != null && !thing.IsCursor && thing.gameObject.scene.IsValid()) {
			LiveSuits.Add(suit);
		}
	}

	/// <summary>
	/// Deregisters a destroyed suit from the live suit registry.
	/// </summary>
	private static void UnregisterLiveSuit(ISuit suit) {
		if (suit != null) {
			LiveSuits.Remove(suit);
		}
	}

	/// <summary>
	/// Registers live <see cref="SuitBase"/> instances on spawn.
	/// </summary>
	[HarmonyPatch(typeof(SuitBase), nameof(SuitBase.Awake))]
	private static class SuitBaseAwakePatch {
		/// <summary>Adds the spawned suit to the live suit registry.</summary>
		[HarmonyPostfix]
		private static void Postfix(SuitBase __instance) => RegisterLiveSuit(__instance);
	}

	/// <summary>
	/// Deregisters destroyed <see cref="SuitBase"/> instances.
	/// </summary>
	[HarmonyPatch(typeof(SuitBase), nameof(SuitBase.OnDestroy))]
	private static class SuitBaseOnDestroyPatch {
		/// <summary>Removes the destroyed suit from the live suit registry.</summary>
		[HarmonyPrefix]
		private static void Prefix(SuitBase __instance) => UnregisterLiveSuit(__instance);
	}

	/// <summary>
	/// Registers live <see cref="Suit"/> instances so unworn powered standard/emergency suits can emit environmental alerts.
	/// </summary>
	[HarmonyPatch(typeof(Suit), nameof(Suit.Awake))]
	private static class SuitAwakePatch {
		/// <summary>Adds the spawned suit to the live suit registry.</summary>
		[HarmonyPostfix]
		private static void Postfix(Suit __instance) => RegisterLiveSuit(__instance);
	}

	/// <summary>
	/// Deregisters destroyed <see cref="Suit"/> instances.
	/// </summary>
	[HarmonyPatch(typeof(Suit), nameof(Suit.OnDestroy))]
	private static class SuitOnDestroyPatch {
		/// <summary>Removes the destroyed suit from the live suit registry.</summary>
		[HarmonyPrefix]
		private static void Prefix(Suit __instance) => UnregisterLiveSuit(__instance);
	}

	/// <summary>
	/// Scopes synchronous <see cref="StatusUpdate.RunStaticState(bool, bool)"/> calls so <see cref="UiAudioNotifyPatch"/>
	/// can distinguish environmental warnings from player-specific warnings.
	/// </summary>
	[HarmonyPatch(typeof(StatusUpdate), nameof(StatusUpdate.RunStaticState), typeof(bool), typeof(bool))]
	private static class StatusUpdateRunStaticPairPatch {
		/// <summary>Records the active <see cref="StatusUpdate"/> for the duration of the call.</summary>
		[HarmonyPrefix]
		private static void Prefix(StatusUpdate __instance) => _currentStaticStatusUpdate = __instance;

		/// <summary>Clears the scoped <see cref="StatusUpdate"/> reference.</summary>
		[HarmonyFinalizer]
		private static void Finalizer() => _currentStaticStatusUpdate = null;
	}

	/// <summary>
	/// Scopes synchronous <see cref="StatusUpdate.RunStaticState(bool)"/> calls for notice beeps.
	/// </summary>
	[HarmonyPatch(typeof(StatusUpdate), nameof(StatusUpdate.RunStaticState), typeof(bool))]
	private static class StatusUpdateRunStaticSinglePatch {
		/// <summary>Records the active <see cref="StatusUpdate"/> for the duration of the call.</summary>
		[HarmonyPrefix]
		private static void Prefix(StatusUpdate __instance) => _currentStaticStatusUpdate = __instance;

		/// <summary>Clears the scoped <see cref="StatusUpdate"/> reference.</summary>
		[HarmonyFinalizer]
		private static void Finalizer() => _currentStaticStatusUpdate = null;
	}

	/// <summary>
	/// Gates <see cref="StatusUpdates.PlaySound"/> voice callouts: allows all alerts when wearing a powered
	/// suit, silences player-specific alerts when unsuited, and routes environmental alerts to a nearby
	/// unworn powered suit in 3D space.
	/// </summary>
	[HarmonyPatch(typeof(StatusUpdates), nameof(StatusUpdates.PlaySound))]
	private static class StatusUpdatesPlaySoundPatch {
		/// <summary>Routes or suppresses suit voice callouts based on worn or nearby powered suits.</summary>
		[HarmonyPrefix]
		private static bool Prefix(ref AudioSource audioSource, AudioClip audioClip, bool force) {
			if (GameManager.IsBatchMode) return true;
			bool hasPoweredSuit = PlayerStateHelper.HasPoweredSuit();
			if (force || !IsSuitAudioGatingActive() || hasPoweredSuit) {
				if (audioClip != null && hasPoweredSuit) {
					SensoryFeedbackController.NotifySuitVoiceAlertPlaying();
				}
				return true;
			}

			if (IsEnvironmentalAlertClip(audioClip)
				&& TryFindNearbyPoweredUnwornSuit(out Transform suitTransform, out bool carried)) {
				audioSource = PrepareUnwornSuitVoiceSource(audioSource, suitTransform, carried);
				return true;
			}

			return false;
		}

		/// <summary>Returns <c>true</c> if <paramref name="clip"/> belongs to an environmental atmospheric hazard alert.</summary>
		private static bool IsEnvironmentalAlertClip(AudioClip clip) =>
			clip != null && TryMatchEnvironmentalUpdate(StatusUpdates.Instance, u => u != null && ReferenceEquals(clip, u.AudioAlert));

		/// <summary>
		/// Returns a persistent 3D spatialised <see cref="AudioSource"/> positioned at <paramref name="suitTransform"/>
		/// so unworn powered suits play environmental voice callouts from their physical location.
		/// </summary>
		private static AudioSource PrepareUnwornSuitVoiceSource(AudioSource template2DSource, Transform suitTransform, bool carriedByPlayer) {
			if (_unwornVoiceHost == null) {
				_unwornVoiceHost = new GameObject("DelightfulDiegetics_UnwornSuitVoice");
				UnityEngine.Object.DontDestroyOnLoad(_unwornVoiceHost);
				_unwornVoiceSource = _unwornVoiceHost.AddComponent<AudioSource>();
				_unwornVoiceSource.playOnAwake = false;
				_unwornVoiceSource.rolloffMode = AudioRolloffMode.Linear;
				_unwornVoiceSource.minDistance = 1.6f;
				_unwornVoiceSource.maxDistance = 22f;
				_unwornVoiceSource.dopplerLevel = 0f;
				_unwornVoiceFollower = _unwornVoiceHost.AddComponent<SuitVoiceFollower>();
				_unwornVoiceFollower.Source = _unwornVoiceSource;
			}

			if (template2DSource != null) {
				_unwornVoiceSource.outputAudioMixerGroup = template2DSource.outputAudioMixerGroup;
				_unwornVoiceSource.volume = carriedByPlayer ? template2DSource.volume * 0.78f : template2DSource.volume;
				_unwornVoiceSource.pitch = template2DSource.pitch;
			}

			_unwornVoiceSource.spatialBlend = carriedByPlayer ? 0.35f : 0.92f;
			_unwornVoiceHost.transform.position = suitTransform.position;
			_unwornVoiceFollower.Target = suitTransform;
			return _unwornVoiceSource;
		}
	}

	/// <summary>
	/// Gates <c>SFX_UI_Notify_*</c> robotic alert beeps in <see cref="UIAudioManager.Play"/> so player-specific
	/// beeps require a worn powered suit while environmental beeps also work near an unworn powered suit.
	/// </summary>
	[HarmonyPatch(typeof(UIAudioManager), nameof(UIAudioManager.Play))]
	private static class UiAudioNotifyPatch {
		/// <summary>Suppresses robotic notification beeps when neither worn nor nearby powered suits justify them.</summary>
		[HarmonyPrefix]
		private static bool Prefix(int clipNameHash, ref PooledAudioSource __result) {
			if (GameManager.IsBatchMode) return true;
			if (!IsRoboticNotifyHash(clipNameHash) || !IsSuitAudioGatingActive() || PlayerStateHelper.HasPoweredSuit()) {
				return true;
			}

			bool isCriticalBeep = clipNameHash == NotifyCriticalHash || clipNameHash == NotifyCriticalRepeaterHash;
			bool isEnvAlert = isCriticalBeep
				? HasActiveEnvironmentalCritical()
				: IsEnvironmentalStatusUpdate(_currentStaticStatusUpdate);

			if (isEnvAlert && TryFindNearbyPoweredUnwornSuit(out _, out _)) {
				return true;
			}

			__result = null;
			return false;
		}

		/// <summary>Returns <c>true</c> if <paramref name="update"/> is an environmental atmospheric hazard alert.</summary>
		private static bool IsEnvironmentalStatusUpdate(StatusUpdate update) =>
			update != null && TryMatchEnvironmentalUpdate(StatusUpdates.Instance, u => ReferenceEquals(update, u));

		/// <summary>Returns <c>true</c> if any environmental critical <see cref="StatusUpdate"/> is currently flashing.</summary>
		private static bool HasActiveEnvironmentalCritical() =>
			TryMatchEnvironmentalUpdate(StatusUpdates.Instance, u => u != null && u._lastFlashState, criticalOnly: true);

		/// <summary>Returns <c>true</c> if <paramref name="hash"/> matches one of the vanilla <c>SFX_UI_Notify_*</c> beep clips.</summary>
		private static bool IsRoboticNotifyHash(int hash) =>
			hash == NotifyWarningHash
			|| hash == NotifyNoticeHash
			|| hash == NotifyCriticalHash
			|| hash == NotifyCriticalRepeaterHash;
	}

	/// <summary>
	/// Captures <see cref="SuitBase.SoundAlert"/> writes (HardSuit, HARMSuit, etc.) so the visor HUD
	/// displays matching below-compass alerts even for single-tick IC10 pulses.
	/// </summary>
	[HarmonyPatch(typeof(SuitBase), nameof(SuitBase.SoundAlert), MethodType.Setter)]
	private static class SuitBaseSoundAlertPatch {
		/// <summary>Forwards non-zero <see cref="SuitBase.SoundAlert"/> writes to <see cref="HelmetVisorHudController"/>.</summary>
		[HarmonyPostfix]
		private static void Postfix(SuitBase __instance, byte value) {
			if (GameManager.IsBatchMode || ReferenceEquals(__instance, null) || value == 0) return;
			HelmetVisorHudController.NotifySuitSoundAlert(__instance.ReferenceId, value);
		}
	}

	/// <summary>
	/// Captures legacy <see cref="AdvancedSuit.SoundAlert"/> writes so legacy suits also drive visor alerts.
	/// </summary>
	[HarmonyPatch(typeof(AdvancedSuit), nameof(AdvancedSuit.SoundAlert), MethodType.Setter)]
	private static class AdvancedSuitSoundAlertPatch {
		/// <summary>Forwards non-zero <see cref="AdvancedSuit.SoundAlert"/> writes to <see cref="HelmetVisorHudController"/>.</summary>
		[HarmonyPostfix]
		private static void Postfix(AdvancedSuit __instance, byte value) {
			if (GameManager.IsBatchMode || ReferenceEquals(__instance, null) || value == 0) return;
			HelmetVisorHudController.NotifySuitSoundAlert(__instance.ReferenceId, value);
		}
	}
}

/// <summary>
/// Keeps the 3D unworn-suit voice <see cref="AudioSource"/> positioned on the speaking suit while playing.
/// </summary>
internal sealed class SuitVoiceFollower : MonoBehaviour {
	/// <summary>Transform of the speaking unworn suit.</summary>
	public Transform Target { get; set; }

	/// <summary>Audio source playing the spatialised voice callout.</summary>
	public AudioSource Source { get; set; }

	/// <summary>Tracks the speaking suit's world position while playback is active, then clears the reference.</summary>
	public void LateUpdate() {
		if (Target == null) return;
		if (Source != null && !Source.isPlaying) {
			Target = null;
			return;
		}
		transform.position = Target.position;
	}
}
