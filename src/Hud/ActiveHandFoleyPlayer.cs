// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Sound;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;
using UnityEngine.Audio;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Plays stereo-panned vanilla handling foley for <see cref="ActiveHandReminderController"/>,
/// routing through the occluded mixer group when helmeted or in vacuum.
/// </summary>
internal sealed class ActiveHandFoleyPlayer {
	private readonly AudioSource _foleySource;

	/// <summary>
	/// Creates a dedicated 2D stereo-panned <see cref="AudioSource"/> on <paramref name="host"/>.
	/// </summary>
	public ActiveHandFoleyPlayer(GameObject host) {
		_foleySource = host.AddComponent<AudioSource>();
		_foleySource.playOnAwake = false;
		_foleySource.loop = false;
		_foleySource.spatialBlend = 0f;
		_foleySource.bypassReverbZones = true;
		_foleySource.volume = 1f;
	}

	/// <summary>
	/// Stops any playing foley clip and clears mixer references on world teardown.
	/// </summary>
	public void ClearSessionState() {
		if (_foleySource == null) return;
		if (_foleySource.isPlaying) {
			_foleySource.Stop();
		}
		_foleySource.outputAudioMixerGroup = null;
	}

	/// <summary>
	/// Plays the held item's own vanilla <c>EquipSoundHash</c> (falling back to <c>SFX_UI_ObjectIntoHand</c>)
	/// panned to the active hand's ear, muffled appropriately when helmeted or in vacuum.
	/// </summary>
	public void PlayHeldItemFoley(Human human, DynamicThing held, bool isLeft) {
		if (_foleySource == null) return;
		AudioClip clip = ResolveFoleyClip(held);
		if (clip == null) return;

		bool inVacuum = IsInVacuum(human);
		bool muffled = inVacuum || PlayerStateHelper.GetClosedEvaHelmet(human) != null;
		ApplyMixerGroup(muffled);

		_foleySource.panStereo = isLeft ? -0.58f : 0.58f;
		_foleySource.pitch = Random.Range(0.95f, 1.05f);
		_foleySource.PlayOneShot(clip, inVacuum ? 0.36f : 0.52f);
	}

	private void ApplyMixerGroup(bool muffled) {
		AudioMixerGroup targetGroup = muffled && AudioMixerHelper.Occluded != null
			? AudioMixerHelper.Occluded
			: AudioMixerHelper.Sfx;
		if (targetGroup != null) {
			_foleySource.outputAudioMixerGroup = targetGroup;
		}
	}

	private static bool IsInVacuum(Human human) =>
		human.WorldAtmosphere == null || human.WorldAtmosphere.PressureGassesAndLiquids.ToFloat() < 3f;

	private static AudioClip ResolveFoleyClip(DynamicThing held) {
		AudioManager audioMgr = Singleton<AudioManager>.Instance;
		if (audioMgr == null) return null;

		AudioClip clip = TryPickVanillaClip(audioMgr, held.EquipSoundHash);
		return clip != null ? clip : TryPickVanillaClip(audioMgr, UIAudioManager.UiObjectIntoHandHash);
	}

	/// <summary>
	/// Resolves a random <see cref="AudioClip"/> from vanilla <see cref="AudioManager.GetClipData"/> for <paramref name="hash"/>.
	/// </summary>
	private static AudioClip TryPickVanillaClip(AudioManager audioMgr, int hash) {
		if (hash == 0 || hash == -1) return null;
		GameAudioClipsData data = audioMgr.GetClipData(hash);
		List<AudioClip> clips = data?.Clips;
		if (clips == null || clips.Count == 0) return null;
		return clips[Random.Range(0, clips.Count)];
	}
}
