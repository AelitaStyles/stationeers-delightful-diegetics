// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Solves and restores the subtle damped forearm/hand heft applied on top of vanilla
/// <c>IkSolveHand</c> strictly for <c>PrecisionIk</c> tools.
/// </summary>
internal sealed class ActiveHandHeftSolver {
	/// <summary>Length of the tool heft animation in seconds.</summary>
	private const float ToolHeftDuration = 0.38f;

	/// <summary>Hand slot whose held tool the heft is tracking.</summary>
	private Slot _activeReminderSlot;
	/// <summary>Seconds elapsed in the current heft animation.</summary>
	private float _heftElapsed = ToolHeftDuration;
	/// <summary>Whether a heft animation is currently running.</summary>
	private bool _toolHeftActive;

	/// <summary>Forearm bone whose rotation was changed this frame.</summary>
	private Transform _savedLowerArm;
	/// <summary>Hand bone whose rotation was changed this frame.</summary>
	private Transform _savedHand;
	/// <summary>Forearm local rotation before the heft offset was applied.</summary>
	private Quaternion _savedLowerLocalRot;
	/// <summary>Hand local rotation before the heft offset was applied.</summary>
	private Quaternion _savedHandLocalRot;
	/// <summary>Whether an arm pose is waiting to be restored.</summary>
	private bool _hasSavedArmPose;

	/// <summary>
	/// <c>true</c> while a first-person tool heft animation is in progress.
	/// </summary>
	public bool IsActive => _toolHeftActive;

	/// <summary>
	/// Starts a tool heft animation if <paramref name="held"/> uses <c>PrecisionIk</c>.
	/// </summary>
	public void StartIfSupported(Slot activeSlot, DynamicThing held) {
		_activeReminderSlot = activeSlot;
		bool hasProperToolGrip = held is Item { PrecisionIk: true };
		_toolHeftActive = hasProperToolGrip;
		_heftElapsed = hasProperToolGrip ? 0f : ToolHeftDuration;
	}

	/// <summary>
	/// Restores saved bone poses and cancels any active heft animation.
	/// </summary>
	public void ClearSessionState() {
		RestoreSavedArmPose();
		_toolHeftActive = false;
		_activeReminderSlot = null;
		_heftElapsed = ToolHeftDuration;
	}

	/// <summary>
	/// Restores forearm and hand rotations modified during the previous frame's <c>LateUpdate</c>.
	/// </summary>
	public void RestoreSavedArmPose() {
		if (!_hasSavedArmPose) return;
		if (_savedLowerArm != null) _savedLowerArm.localRotation = _savedLowerLocalRot;
		if (_savedHand != null) _savedHand.localRotation = _savedHandLocalRot;
		_savedLowerArm = null;
		_savedHand = null;
		_hasSavedArmPose = false;
	}

	/// <summary>
	/// Advances the heft timer and applies the subtle damped forearm/hand rotation offset.
	/// </summary>
	public void TickAndSolve(Human human) {
		if (!CanContinueHeft() || !AdvanceHeftTimer()) {
			_toolHeftActive = false;
			return;
		}

		if (ShouldSkipFirstPersonIk(human)) return;

		bool isLeft = _activeReminderSlot == human.LeftHandSlot;
		if (!TryResolveHeftBones(human, isLeft, out Transform lowerArm, out Transform hand, out Camera cam)) {
			return;
		}

		ApplyHeftRotations(lowerArm, hand, cam.transform, isLeft);
	}

	/// <summary>Whether the heft is enabled in config and not suppressed by sensory motion settings.</summary>
	private static bool CanContinueHeft() {
		if (DiegeticsConfig.ActiveHandReminder != null && !DiegeticsConfig.ActiveHandReminder.Value) {
			return false;
		}
		return !SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryMotionEffects;
	}

	/// <summary>Advances the heft timer, returning false once it finishes or the tool is no longer held.</summary>
	private bool AdvanceHeftTimer() {
		if (WorldManager.IsGamePaused) return true;
		if (InventoryManager.ActiveHandSlot != _activeReminderSlot
			|| !(_activeReminderSlot?.Get() is Item { PrecisionIk: true })) {
			return false;
		}
		_heftElapsed += Time.unscaledDeltaTime;
		return _heftElapsed < ToolHeftDuration;
	}

	/// <summary>Whether first-person arm adjustments should be skipped, such as in third person or cinematic mode.</summary>
	private static bool ShouldSkipFirstPersonIk(Human human) =>
		CameraController.IsThirdPerson || CameraController.CinematicMode || human.DisableIks() || human.Animator == null;

	/// <summary>Looks up the forearm, hand and camera needed for the heft, returning false if any is missing.</summary>
	private static bool TryResolveHeftBones(
		Human human,
		bool isLeft,
		out Transform lowerArm,
		out Transform hand,
		out Camera cam
	) {
		lowerArm = human.Animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
		hand = human.Animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
		cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		return lowerArm != null && hand != null && cam != null;
	}

	/// <summary>Applies the damped lift and wobble to the forearm and hand, saving their original poses first.</summary>
	private void ApplyHeftRotations(Transform lowerArm, Transform hand, Transform camTf, bool isLeft) {
		float u = Mathf.Clamp01(_heftElapsed / ToolHeftDuration);
		// Quick rise + gentle damped second settle right around vanilla's existing PrecisionIk pose
		float liftEnv = Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-1.8f * u) * 1.45f;
		float heftWobble = Mathf.Sin(u * Mathf.PI * 2.5f) * (1f - u);

		_savedLowerArm = lowerArm;
		_savedHand = hand;
		_savedLowerLocalRot = lowerArm.localRotation;
		_savedHandLocalRot = hand.localRotation;
		_hasSavedArmPose = true;

		float sideSign = isLeft ? -1f : 1f;
		Quaternion forearmPitch = Quaternion.AngleAxis(-(9.5f * liftEnv + 3.0f * heftWobble), camTf.right);
		Quaternion forearmInward = Quaternion.AngleAxis(-sideSign * (4.5f * liftEnv), camTf.up);
		lowerArm.rotation = forearmInward * forearmPitch * lowerArm.rotation;

		Quaternion handNod = Quaternion.AngleAxis(-(6.0f * liftEnv + 4.0f * heftWobble), camTf.right);
		hand.rotation = handNod * hand.rotation;
	}
}
