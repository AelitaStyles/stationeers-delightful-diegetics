// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Sound;
using Assets.Scripts.Util;
using CharacterCustomisation;
using DelightfulDiegetics.Networking;
using DelightfulDiegetics.Networking.Messages;
using UnityEngine;
using UnityEngine.Audio;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Vocal reflex arbitration and 3D multiplayer remote-cue playback partial for <see cref="SensoryAudioController"/>.
/// </summary>
internal sealed partial class SensoryAudioController {
	/// <summary>
	/// Plays a broadcast external sensory cue at <paramref name="sourceHuman"/>'s world position in 3D space,
	/// evaluating source medium pressure, listener medium pressure, intermediate vacuum gaps across rooms/space,
	/// closed source helmet muffling, and room/wall line-of-sight occlusion.
	/// </summary>
	public void PlayRemoteCue(Human sourceHuman, SensoryCueKind cueKind, byte variant, float pitch, float volume) {
		if (GameManager.IsBatchMode || _remote3DSource == null || sourceHuman == null || sourceHuman.BeingDestroyed || WorldManager.IsGamePaused) return;

		float masterVol = DiegeticsConfig.EffectiveSensoryAudioVolume;
		if (masterVol <= 0.001f) return;

		Human localHuman = InventoryManager.ParentHuman;
		if (localHuman == null || localHuman.BeingDestroyed || ReferenceEquals(localHuman, sourceHuman)) return;

		Vector3 sourcePos = sourceHuman.Position + Vector3.up * 1.3f;
		Vector3 listenerPos = CameraController.Instance != null
			? CameraController.Instance.MainCameraPosition
			: localHuman.Position + Vector3.up * 1.5f;
		float sqrDist = (sourcePos - listenerPos).sqrMagnitude;
		if (sqrDist > RemoteMaxAudibleRangeSq) return;

		// 1. Both source exterior and listener exterior must contain gas (sound cannot enter or cross vacuum).
		float sourceKpa = GetAtmospherePressureKpa(sourceHuman.WorldAtmosphere);
		float listenerKpa = GetAtmospherePressureKpa(localHuman.WorldAtmosphere);
		if (sourceKpa < VacuumCutoffKpa || listenerKpa < VacuumCutoffKpa) return;

		// Vocal cues also require breathable gas inside the source player's airway/helmet.
		bool isVocalCue = cueKind is SensoryCueKind.DryCough or SensoryCueKind.ColdShiver;
		if (isVocalCue && GetAtmospherePressureKpa(sourceHuman.BreathingAtmosphere) < 0.5f) {
			return;
		}

		float minPathKpa = Mathf.Min(sourceKpa, listenerKpa);
		bool roomSeparated = sourceHuman.Room != localHuman.Room;

		// 2. When source and listener are not in the same enclosed room, verify there is no vacuum gap
		// (e.g. evacuated airlock or open space between two pressurised habitats) along the acoustic path.
		if (roomSeparated) {
			AtmosphericsController atmosCtrl = GridController.World?.AtmosphericsController;
			if (atmosCtrl != null) {
				for (int step = 1; step <= 3; step++) {
					Vector3 samplePos = Vector3.Lerp(sourcePos, listenerPos, step * 0.25f);
					Atmosphere midAtmos = atmosCtrl.SampleGlobalAtmosphere(new WorldGrid(samplePos));
					float midKpa = GetAtmospherePressureKpa(midAtmos);
					if (midKpa < VacuumCutoffKpa) {
						return;
					}
					minPathKpa = Mathf.Min(minPathKpa, midKpa);
				}
			}
		}

		EnsureClipsLoaded();
		EnsureMixerAssigned();

		// 3. Thin-atmosphere density attenuation (< 3 kPa, e.g. Mars) + closed source helmet + wall/room occlusion.
		float atmosGain = Mathf.Clamp01(minPathKpa / FullAtmosPressureKpa);
		bool sourceHelmetMuffled = isVocalCue && PlayerStateHelper.GetClosedEvaHelmet(sourceHuman) != null;
		bool wallOccluded = roomSeparated || IsLineOfSightOccluded(listenerPos, sourcePos, sourceHuman, localHuman);

		float muffleGain = 1.0f;
		if (sourceHelmetMuffled) muffleGain *= 0.42f;
		if (wallOccluded) muffleGain *= 0.48f;

		float finalGain = Mathf.Clamp01(volume) * atmosGain * muffleGain * masterVol;
		if (finalGain <= 0.002f) return;

		if (cueKind == SensoryCueKind.DroidFault) {
			sourceHuman.PlaySound(Defines.Sounds.ElectricalFailure, finalGain, 1f);
			return;
		}

		AudioClip clip = ResolveRemoteClip(sourceHuman, cueKind, variant);
		if (clip == null) return;

		// Route through Stationeers' External or Occluded mixer so ListenerEffectManager applies the
		// local listener's own closed-helmet / underwater EQ automatically.
		bool useOccludedMixer = wallOccluded || sourceHelmetMuffled;
		AudioMixerGroup targetMixer = useOccludedMixer
			? (_occludedGroup ?? _externalGroup ?? _sfxGroup)
			: (_externalGroup ?? _sfxGroup);
		if (targetMixer != null && _remote3DSource.outputAudioMixerGroup != targetMixer) {
			_remote3DSource.outputAudioMixerGroup = targetMixer;
		}

		_remote3DHost.transform.position = sourcePos;
		_remote3DSource.pitch = Mathf.Clamp(pitch, 0.5f, 1.6f);
		_remote3DSource.PlayOneShot(clip, finalGain);
	}

	/// <summary>
	/// Resolves the <see cref="AudioClip"/> matching a broadcast <see cref="SensoryCueKind"/> and variant index.
	/// </summary>
	private AudioClip ResolveRemoteClip(Human sourceHuman, SensoryCueKind cueKind, byte variant) {
		return cueKind switch {
			SensoryCueKind.DryCough => PickVariant(GetCoughPool(sourceHuman.Gender == Gender.Female), variant),
			SensoryCueKind.ColdShiver => _coldShiver,
			SensoryCueKind.BruteHit => PickVariant(_bruteClips, variant),
			SensoryCueKind.BurnSizzle => PickVariant(_burnClips, variant),
			SensoryCueKind.DroidServo => _droidServo,
			_ => null
		};
	}

	/// <summary>
	/// Returns the gender-matched dry cough clip pool with mutual fallback.
	/// </summary>
	private AudioClip[] GetCoughPool(bool isFemale) => isFemale
		? (_coughFemClips != null && _coughFemClips.Length > 0 ? _coughFemClips : _coughMascClips)
		: (_coughMascClips != null && _coughMascClips.Length > 0 ? _coughMascClips : _coughFemClips);

	/// <summary>
	/// Returns the clip at <paramref name="variant"/> (clamped to array bounds), or <c>null</c> if empty.
	/// </summary>
	private static AudioClip PickVariant(AudioClip[] clips, byte variant) {
		if (clips == null || clips.Length == 0) return null;
		return clips[variant % clips.Length];
	}

	/// <summary>
	/// Arbitrates queued Channel 1 episodic reflexes (<c>DryCough</c> vs <c>ColdShiver</c>):
	/// waits for an exhale cycle to finish, enforces a shared airway gap so Cold + Thirst alternate
	/// naturally across separate breath cycles, applies helmet/helium acoustics, and broadcasts in MP
	/// only when the player's exterior medium can carry sound.
	/// </summary>
	private bool TryFirePendingVocalCue(Human human) {
		if (!DiegeticsConfig.EffectiveSensoryAudio || human == null || _vocalSource == null) {
			_pendingCough = false;
			_pendingShiver = false;
			return false;
		}
		if (!CanUseVocalTractForReflex(human)) {
			_pendingCough = false;
			_pendingShiver = false;
			return false;
		}
		if (ShouldHoldBreathAudio || _sharedVocalCooldown > 0f || human._breathIn) {
			return false;
		}

		bool wantCough = _pendingCough;
		bool wantShiver = _pendingShiver && _coldShiver != null && !SensoryFeedbackController.CurrentSnapshot.IsZrilian;
		if (!wantCough && !wantShiver) {
			_pendingShiver = false;
			return false;
		}

		// When both Cold and Thirst are active together, alternate cleanly across separate breath windows.
		bool fireCough = wantCough && (!wantShiver || !_lastVocalWasCough);
		float helmetScale = ListenerEffectManager.HelmetClosed ? 1.0f : 0.62f;
		float heliumMult = GetHeliumPitch(human);

		if (fireCough) {
			_pendingCough = false;
			_lastVocalWasCough = true;
			AudioClip[] coughPool = GetCoughPool(_pendingIsFemale);
			float thirstSeverity = Mathf.Clamp01(SensoryFeedbackController.CurrentSnapshot.Thirst);
			_thirstTimer = Mathf.Lerp(62f, 15f, thirstSeverity) * Random.Range(0.85f, 1.15f);

			float localVol = _pendingCoughVol * helmetScale * _pendingMasterVol;
			if (PlayRandomPitched(_vocalSource, coughPool, localVol, 0.96f * heliumMult, 1.05f * heliumMult, out byte variant, out float pitch, out float duration)) {
				_sharedVocalCooldown = MinSharedVocalGapSeconds;
				HoldBreathAudio(duration + 0.45f);
				if (HasAudibleWorldAtmosphere(human)) {
					DiegeticsNetwork.SendSensoryAudio(human.ReferenceId, SensoryCueKind.DryCough, variant, pitch, _pendingCoughVol);
				}
				return true;
			}
		} else if (wantShiver) {
			_pendingShiver = false;
			_lastVocalWasCough = false;
			float coldSeverity = Mathf.Clamp01(SensoryFeedbackController.CurrentSnapshot.Hypothermia);
			_coldTimer = Mathf.Lerp(32f, 16f, coldSeverity) * Random.Range(0.85f, 1.15f);

			float pitch = Mathf.Clamp(Random.Range(0.96f, 1.04f) * Mathf.Lerp(1f, 1.18f, heliumMult - 1f), 0.7f, 1.4f);
			float localVol = _pendingShiverVol * helmetScale * _pendingMasterVol;
			_vocalSource.pitch = pitch;
			_vocalSource.PlayOneShot(_coldShiver, localVol);
			_sharedVocalCooldown = MinSharedVocalGapSeconds;
			HoldBreathAudio(_coldShiver.length / Mathf.Max(0.5f, pitch) + 0.45f);
			if (HasAudibleWorldAtmosphere(human)) {
				DiegeticsNetwork.SendSensoryAudio(human.ReferenceId, SensoryCueKind.ColdShiver, 0, pitch, _pendingShiverVol);
			}
			return true;
		}

		return false;
	}

	/// <summary>
	/// Mirrors the local player's active <c>_breathAudioSource</c> mixer group onto <c>_vocalSource</c>
	/// so coughs and shivers inherit vanilla's closed-helmet vs open-helmet EQ automatically.
	/// </summary>
	private void SyncVocalMixerToBreathChannel(Human human) {
		if (_vocalSource == null) return;
		AudioMixerGroup breathMixer = human?._breathAudioSource?.AudioSource != null
			? human._breathAudioSource.AudioSource.outputAudioMixerGroup
			: null;
		AudioMixerGroup target = breathMixer ?? _sfxGroup;
		if (target != null && _vocalSource.outputAudioMixerGroup != target) {
			_vocalSource.outputAudioMixerGroup = target;
		}
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="human"/> has breathable gas pressure (&gt;= 0.5 kPa)
	/// and is not in an emergency airway state (<c>NoAir</c>, <c>FirstBreath</c>, <c>Toxin</c>, <c>LowPressure</c>).
	/// </summary>
	private static bool CanUseVocalTractForReflex(Human human) {
		if (!HasBreathableMedium(human) || human.State != EntityState.Alive) return false;
		return human.BreathingState is not (
			BreathingState.NoAir
			or BreathingState.FirstBreath
			or BreathingState.Toxin
			or BreathingState.LowPressure
		);
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="human"/>'s breathing atmosphere has at least 0.5 kPa of gas.
	/// </summary>
	private static bool HasBreathableMedium(Human human) =>
		human != null && GetAtmospherePressureKpa(human.BreathingAtmosphere) >= 0.5f;

	/// <summary>
	/// Returns <c>true</c> when <paramref name="human"/>'s exterior world atmosphere has enough gas
	/// (&gt;= 0.2 kPa) to radiate airborne sound to nearby multiplayer peers.
	/// </summary>
	private static bool HasAudibleWorldAtmosphere(Human human) =>
		human != null && GetAtmospherePressureKpa(human.WorldAtmosphere) >= VacuumCutoffKpa;

	/// <summary>
	/// Reads gas + liquid pressure in kPa for <paramref name="atmos"/>, or 0 when <c>null</c>.
	/// </summary>
	private static float GetAtmospherePressureKpa(Atmosphere atmos) =>
		atmos != null ? atmos.PressureGassesAndLiquids.ToFloat() : 0f;

	/// <summary>
	/// Returns a helium voice pitch multiplier when breathing &gt; 1 kPa of Helium, matching vanilla breathing.
	/// </summary>
	private static float GetHeliumPitch(Human human) =>
		human?.BreathingAtmosphere != null && human.BreathingAtmosphere.PartialPressureHelium.ToFloat() > 1.0f
			? 1.32f
			: 1.0f;

	/// <summary>
	/// Checks whether solid geometry on <see cref="GameAudioSource.OcclusionLayerMask"/> blocks direct line-of-sight
	/// between <paramref name="listenerPos"/> and <paramref name="sourcePos"/>.
	/// </summary>
	private static bool IsLineOfSightOccluded(Vector3 listenerPos, Vector3 sourcePos, Human sourceHuman, Human localHuman) {
		Vector3 delta = sourcePos - listenerPos;
		float dist = delta.magnitude;
		if (dist <= 0.25f) return false;

		int mask = GameAudioSource.OcclusionLayerMask.value;
		if (mask == 0) return false;

		if (!Physics.Raycast(listenerPos, delta / dist, out RaycastHit hit, dist - 0.05f, mask, QueryTriggerInteraction.Ignore)) {
			return false;
		}
		Thing hitThing = Thing.Find(hit.collider);
		return hitThing == null || (!ReferenceEquals(hitThing, sourceHuman) && !ReferenceEquals(hitThing, localHuman));
	}

	/// <summary>
	/// Stops any mid-clip breath on <paramref name="human"/>'s vanilla breathing channel before a Tier 0/1 preemption.
	/// </summary>
	private static void StopActiveBreathClip(Human human) {
		AudioSource src = human?._breathAudioSource?.AudioSource;
		if (src != null && src.isPlaying) {
			src.Stop();
		}
	}

	/// <summary>
	/// Returns <c>true</c> while <paramref name="human"/>'s vanilla breathing audio source is mid-clip.
	/// </summary>
	private static bool IsBreathAudioPlaying(Human human) =>
		human != null && human._breathAudioSource != null && human._breathAudioSource.isPlaying;

	/// <summary>
	/// Holds off vanilla breathing audio for <paramref name="holdSeconds"/>.
	/// </summary>
	private static void HoldBreathAudio(float holdSeconds) {
		float until = Time.unscaledTime + Mathf.Max(0.25f, holdSeconds);
		if (until > _suppressBreathUntil) {
			_suppressBreathUntil = until;
		}
	}
}
