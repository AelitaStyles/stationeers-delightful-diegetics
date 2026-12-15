// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.SensoryKit;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Sound;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using UnityEngine;
using UnityEngine.Audio;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Reminds the player which hand is active when a pickup is blocked by an already-occupied hand:
/// plays stereo-panned vanilla handling foley for the held item, wakes the Contextual Hands strip
/// with a brief damped rejection shake on the active hand slot, and adds a subtle physical tool
/// heft strictly for <c>PrecisionIk</c> tools that already have proper first-person hand grips.
/// </summary>
[DefaultExecutionOrder(-2000)]
internal sealed class ActiveHandReminderController : MonoBehaviour {
	private const float ToolHeftDuration = 0.38f;
	private const float SlotShakeDuration = 0.34f;
	private const float RetriggerCooldown = 0.28f;

	private static ActiveHandReminderController _instance;

	private AudioSource _foleySource;

	private Slot _activeReminderSlot;
	private float _heftElapsed = ToolHeftDuration;
	private float _slotShakeElapsed = SlotShakeDuration;
	private float _lastTriggerTime = -10f;
	private bool _toolHeftActive;
	private bool _slotShakeActive;

	// Pre-heft bone rotations restored every Update() prior to Animator evaluation.
	private Transform _savedLowerArm;
	private Transform _savedHand;
	private Quaternion _savedLowerLocalRot;
	private Quaternion _savedHandLocalRot;
	private bool _hasSavedArmPose;

	// Pre-shake UI slot transform state restored every Update() prior to UI animation/layout.
	private Transform _savedSlotTransform;
	private Vector3 _savedSlotLocalPos;
	private Vector3 _savedSlotLocalScale;
	private bool _hasSavedSlotPose;

	/// <summary>
	/// Helper component running late in <c>LateUpdate</c> so the UI slot shake applies after UI layout and animations.
	/// </summary>
	[DefaultExecutionOrder(600)]
	private sealed class LateUiShakeDriver : MonoBehaviour {
		public ActiveHandReminderController Owner;

		/// <summary>
		/// Applies the active-slot UI shake after vanilla layout and animations finish.
		/// </summary>
		private void LateUpdate() {
			Owner?.ApplySlotShakeLateUpdate();
		}
	}

	/// <summary>
	/// Ensures the persistent controller and stereo foley <see cref="AudioSource"/> exist on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_ActiveHandReminder");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<ActiveHandReminderController>();
		_instance.InitAudioSource();
		host.AddComponent<LateUiShakeDriver>().Owner = _instance;
	}

	/// <summary>
	/// Resets active reminder state, restores any modified transforms, and clears mixer references on world unload.
	/// </summary>
	public static void ClearSessionState() {
		if (_instance == null) return;
		_instance.RestoreSavedArmPose();
		_instance.RestoreSavedSlotPose();
		_instance._toolHeftActive = false;
		_instance._slotShakeActive = false;
		_instance._activeReminderSlot = null;
		_instance._heftElapsed = ToolHeftDuration;
		_instance._slotShakeElapsed = SlotShakeDuration;
		_instance._lastTriggerTime = -10f;
		if (_instance._foleySource != null) {
			if (_instance._foleySource.isPlaying) {
				_instance._foleySource.Stop();
			}
			_instance._foleySource.outputAudioMixerGroup = null;
		}
	}

	/// <summary>
	/// Destroys the controller host on plugin unload.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) return;
		ClearSessionState();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>
	/// Triggers stereo-panned vanilla item foley, Contextual Hands wake + active-slot shake,
	/// and (for <c>PrecisionIk</c> tools only) a subtle first-person tool heft.
	/// </summary>
	public static void Trigger(Human human, Slot activeSlot) {
		if (GameManager.IsBatchMode || _instance == null || human == null || activeSlot == null) return;
		if (DiegeticsConfig.ActiveHandReminder != null && !DiegeticsConfig.ActiveHandReminder.Value) return;
		_instance.TriggerInternal(human, activeSlot);
	}

	/// <summary>
	/// Applies a subtle damped forearm/hand heft on top of vanilla <c>IkSolveHand</c> strictly when holding
	/// a <c>PrecisionIk</c> tool (which already sits cleanly in first-person view with a proper handle grip).
	/// </summary>
	public static void ApplyFirstPersonHandHeft(Human human) {
		if (GameManager.IsBatchMode || _instance == null || !_instance._toolHeftActive) return;
		if (human == null || human != InventoryManager.ParentHuman) return;
		_instance.TickAndSolveToolHeft(human);
	}

	/// <summary>
	/// Restores pre-offset arm and UI slot transforms at the start of every frame before <c>Animator</c> runs.
	/// </summary>
	private void Update() {
		RestoreSavedArmPose();
		RestoreSavedSlotPose();
	}

	/// <summary>
	/// Restores transforms and clears singleton reference on destruction.
	/// </summary>
	private void OnDestroy() {
		RestoreSavedArmPose();
		RestoreSavedSlotPose();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Creates the dedicated 2D stereo-panned <see cref="AudioSource"/> used for repurposed vanilla item foley.
	/// </summary>
	private void InitAudioSource() {
		_foleySource = gameObject.AddComponent<AudioSource>();
		_foleySource.playOnAwake = false;
		_foleySource.loop = false;
		_foleySource.spatialBlend = 0f;
		_foleySource.bypassReverbZones = true;
		_foleySource.volume = 1f;
	}

	/// <summary>
	/// Restores forearm and hand rotations modified during the previous frame's <c>LateUpdate</c>.
	/// </summary>
	private void RestoreSavedArmPose() {
		if (!_hasSavedArmPose) return;
		if (_savedLowerArm != null) _savedLowerArm.localRotation = _savedLowerLocalRot;
		if (_savedHand != null) _savedHand.localRotation = _savedHandLocalRot;
		_savedLowerArm = null;
		_savedHand = null;
		_hasSavedArmPose = false;
	}

	/// <summary>
	/// Restores active hand slot UI position and scale modified during the previous frame's <c>LateUpdate</c>.
	/// </summary>
	private void RestoreSavedSlotPose() {
		if (!_hasSavedSlotPose) return;
		if (_savedSlotTransform != null) {
			_savedSlotTransform.localPosition = _savedSlotLocalPos;
			_savedSlotTransform.localScale = _savedSlotLocalScale;
		}
		_savedSlotTransform = null;
		_hasSavedSlotPose = false;
	}

	/// <summary>
	/// Starts the reminder cues when off cooldown.
	/// </summary>
	private void TriggerInternal(Human human, Slot activeSlot) {
		DynamicThing held = activeSlot.Get();
		if (held == null) return;

		float now = Time.unscaledTime;
		if (now - _lastTriggerTime < RetriggerCooldown) return;
		_lastTriggerTime = now;

		_activeReminderSlot = activeSlot;
		_slotShakeElapsed = 0f;
		_slotShakeActive = true;

		// Only physically bob items that already use PrecisionIk (tools with proper handle grips in 1st-person).
		bool hasProperToolGrip = held is Item { PrecisionIk: true };
		_toolHeftActive = hasProperToolGrip;
		_heftElapsed = hasProperToolGrip ? 0f : ToolHeftDuration;

		DiegeticHudController.WakeContextualHud();
		activeSlot.Display?.Animate(SlotDisplayState.Highlighted);

		bool isLeft = activeSlot == human.LeftHandSlot;
		PlayHeldItemFoley(human, held, isLeft);
	}

	/// <summary>
	/// Applies a subtle damped upward/inward tool bob on top of vanilla's <c>IkSolveHand</c> pose
	/// without pulling the glove close to the camera or altering finger grip.
	/// </summary>
	private void TickAndSolveToolHeft(Human human) {
		if ((DiegeticsConfig.ActiveHandReminder != null && !DiegeticsConfig.ActiveHandReminder.Value)
			|| (SensoryConfig.EffectiveSensoryVisuals && !SensoryConfig.EffectiveSensoryMotionEffects)) {
			_toolHeftActive = false;
			return;
		}

		if (!WorldManager.IsGamePaused) {
			if (InventoryManager.ActiveHandSlot != _activeReminderSlot
				|| !(_activeReminderSlot?.Get() is Item { PrecisionIk: true })) {
				_toolHeftActive = false;
				return;
			}
			_heftElapsed += Time.unscaledDeltaTime;
			if (_heftElapsed >= ToolHeftDuration) {
				_toolHeftActive = false;
				return;
			}
		}

		if (CameraController.IsThirdPerson || CameraController.CinematicMode || human.DisableIks() || human.Animator == null) {
			return;
		}

		bool isLeft = _activeReminderSlot == human.LeftHandSlot;
		Transform lowerArm = human.Animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
		Transform hand = human.Animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		if (lowerArm == null || hand == null || cam == null) return;

		float u = Mathf.Clamp01(_heftElapsed / ToolHeftDuration);
		// Quick rise + gentle damped second settle right around vanilla's existing PrecisionIk pose
		float liftEnv = Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-1.8f * u) * 1.45f;
		float heftWobble = Mathf.Sin(u * Mathf.PI * 2.5f) * (1f - u);

		_savedLowerArm = lowerArm;
		_savedHand = hand;
		_savedLowerLocalRot = lowerArm.localRotation;
		_savedHandLocalRot = hand.localRotation;
		_hasSavedArmPose = true;

		Transform camTf = cam.transform;
		float sideSign = isLeft ? -1f : 1f;

		Quaternion forearmPitch = Quaternion.AngleAxis(-(9.5f * liftEnv + 3.0f * heftWobble), camTf.right);
		Quaternion forearmInward = Quaternion.AngleAxis(-sideSign * (4.5f * liftEnv), camTf.up);
		lowerArm.rotation = forearmInward * forearmPitch * lowerArm.rotation;

		Quaternion handNod = Quaternion.AngleAxis(-(6.0f * liftEnv + 4.0f * heftWobble), camTf.right);
		hand.rotation = handNod * hand.rotation;
	}

	/// <summary>
	/// Applies a damped horizontal rejection shake and slight scale pulse to the active hand's UI slot card.
	/// </summary>
	private void ApplySlotShakeLateUpdate() {
		if (!_slotShakeActive) return;

		if (GameManager.GameState != GameState.Running
			|| _activeReminderSlot == null
			|| !InventoryManager.ShowUi
			|| (DiegeticsConfig.ActiveHandReminder != null && !DiegeticsConfig.ActiveHandReminder.Value)
			|| (SensoryConfig.EffectiveSensoryVisuals && !SensoryConfig.EffectiveSensoryMotionEffects)) {
			_slotShakeActive = false;
			return;
		}

		if (!WorldManager.IsGamePaused) {
			if (InventoryManager.ActiveHandSlot != _activeReminderSlot || _activeReminderSlot.Get() == null) {
				_slotShakeActive = false;
				return;
			}
			_slotShakeElapsed += Time.unscaledDeltaTime;
			if (_slotShakeElapsed >= SlotShakeDuration) {
				_slotShakeActive = false;
				return;
			}
		}

		Transform targetTf = _activeReminderSlot.Display?.SlotDisplayButton != null
			? _activeReminderSlot.Display.SlotDisplayButton.transform
			: null;
		if (targetTf == null || !targetTf.gameObject.activeInHierarchy) return;

		float u = Mathf.Clamp01(_slotShakeElapsed / SlotShakeDuration);
		float damp = (1f - u) * (1f - u);
		float shakeX = Mathf.Sin(u * Mathf.PI * 6f) * 7.5f * damp;
		float scaleBoost = 1f + 0.065f * Mathf.Sin(Mathf.Clamp01(u / 0.45f) * Mathf.PI) * (u < 0.45f ? 1f : 0f);

		_savedSlotTransform = targetTf;
		_savedSlotLocalPos = targetTf.localPosition;
		_savedSlotLocalScale = targetTf.localScale;
		_hasSavedSlotPose = true;

		targetTf.localPosition = _savedSlotLocalPos + new Vector3(shakeX, 0f, 0f);
		targetTf.localScale = _savedSlotLocalScale * scaleBoost;
	}

	/// <summary>
	/// Plays the held item's own vanilla <c>EquipSoundHash</c> (falling back to <c>SFX_UI_ObjectIntoHand</c>)
	/// panned to the active hand's ear, muffled appropriately when helmeted or in vacuum.
	/// </summary>
	private void PlayHeldItemFoley(Human human, DynamicThing held, bool isLeft) {
		if (_foleySource == null) return;
		AudioManager audioMgr = Singleton<AudioManager>.Instance;
		if (audioMgr == null) return;

		AudioClip clip = TryPickVanillaClip(audioMgr, held.EquipSoundHash)
			?? TryPickVanillaClip(audioMgr, UIAudioManager.UiObjectIntoHandHash);
		if (clip == null) return;

		bool inVacuum = human.WorldAtmosphere == null || human.WorldAtmosphere.PressureGassesAndLiquids.ToFloat() < 3f;
		bool closedHelmet = PlayerStateHelper.GetClosedEvaHelmet(human) != null;
		bool muffled = inVacuum || closedHelmet;

		AudioMixerGroup targetGroup = muffled && SensoryAudioMixers.Occluded != null
			? SensoryAudioMixers.Occluded
			: SensoryAudioMixers.Sfx;
		if (targetGroup != null) {
			_foleySource.outputAudioMixerGroup = targetGroup;
		}

		_foleySource.panStereo = isLeft ? -0.58f : 0.58f;
		_foleySource.pitch = Random.Range(0.95f, 1.05f);
		float gain = inVacuum ? 0.36f : 0.52f;
		_foleySource.PlayOneShot(clip, gain);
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
