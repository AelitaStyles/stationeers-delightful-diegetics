// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Reminds the player which hand is active when a pickup is blocked by an already-occupied hand:
/// plays stereo-panned vanilla handling foley for the held item, wakes the Contextual Hands strip
/// with a brief damped rejection shake on the active hand slot, and adds a subtle physical tool
/// heft strictly for <c>PrecisionIk</c> tools that already have proper first-person hand grips.
/// </summary>
[DefaultExecutionOrder(-2000)]
internal sealed class ActiveHandReminderController : MonoBehaviour {
	private const float SlotShakeDuration = 0.34f;
	private const float RetriggerCooldown = 0.28f;

	private static readonly SingletonHost<ActiveHandReminderController> Host = new("DelightfulDiegetics_ActiveHandReminder");

	private ActiveHandFoleyPlayer _foleyPlayer;
	private readonly ActiveHandHeftSolver _heftSolver = new();

	private Slot _activeReminderSlot;
	private float _slotShakeElapsed = SlotShakeDuration;
	private float _lastTriggerTime = -10f;
	private bool _slotShakeActive;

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
			if (Owner != null) Owner.ApplySlotShakeLateUpdate();
		}
	}

	/// <summary>
	/// Ensures the persistent controller and stereo foley <see cref="AudioSource"/> exist on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (!GameManager.IsBatchMode) {
			Host.GetOrCreate();
		}
	}

	/// <summary>
	/// Resets active reminder state, restores any modified transforms, and clears mixer references on world unload.
	/// </summary>
	public static void ClearSessionState() {
		ActiveHandReminderController inst = Host.Instance;
		if (inst == null) return;
		inst._heftSolver.ClearSessionState();
		inst.RestoreSavedSlotPose();
		inst._slotShakeActive = false;
		inst._activeReminderSlot = null;
		inst._slotShakeElapsed = SlotShakeDuration;
		inst._lastTriggerTime = -10f;
		inst._foleyPlayer?.ClearSessionState();
	}

	/// <summary>
	/// Destroys the controller host on plugin unload.
	/// </summary>
	public static void Shutdown() {
		ClearSessionState();
		Host.Destroy();
	}

	/// <summary>
	/// Triggers stereo-panned vanilla item foley, Contextual Hands wake + active-slot shake,
	/// and (for <c>PrecisionIk</c> tools only) a subtle first-person tool heft.
	/// </summary>
	public static void Trigger(Human human, Slot activeSlot) {
		ActiveHandReminderController inst = Host.Instance;
		if (GameManager.IsBatchMode || inst == null || human == null || activeSlot == null) return;
		if (DiegeticsConfig.ActiveHandReminder != null && !DiegeticsConfig.ActiveHandReminder.Value) return;
		inst.TriggerInternal(human, activeSlot);
	}

	/// <summary>
	/// Applies a subtle damped forearm/hand heft on top of vanilla <c>IkSolveHand</c> strictly when holding
	/// a <c>PrecisionIk</c> tool (which already sits cleanly in first-person view with a proper handle grip).
	/// </summary>
	public static void ApplyFirstPersonHandHeft(Human human) {
		ActiveHandReminderController inst = Host.Instance;
		if (GameManager.IsBatchMode || inst == null || !inst._heftSolver.IsActive) return;
		if (human == null || human != InventoryManager.ParentHuman) return;
		inst._heftSolver.TickAndSolve(human);
	}

	/// <summary>
	/// Attaches the stereo foley player and late-update UI shake driver to the host GameObject.
	/// </summary>
	private void Awake() {
		_foleyPlayer = new ActiveHandFoleyPlayer(gameObject);
		gameObject.AddComponent<LateUiShakeDriver>().Owner = this;
	}

	/// <summary>
	/// Restores pre-offset arm and UI slot transforms at the start of every frame before <c>Animator</c> runs.
	/// </summary>
	private void Update() {
		_heftSolver.RestoreSavedArmPose();
		RestoreSavedSlotPose();
	}

	/// <summary>
	/// Restores transforms and clears singleton reference on destruction.
	/// </summary>
	private void OnDestroy() {
		_heftSolver.RestoreSavedArmPose();
		RestoreSavedSlotPose();
		Host.NotifyDestroyed(this);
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
		_heftSolver.StartIfSupported(activeSlot, held);

		DiegeticHudController.WakeContextualHud();
		if (activeSlot.Display != null) activeSlot.Display.Animate(SlotDisplayState.Highlighted);

		bool isLeft = activeSlot == human.LeftHandSlot;
		_foleyPlayer?.PlayHeldItemFoley(human, held, isLeft);
	}

	/// <summary>
	/// Applies a damped horizontal rejection shake and slight scale pulse to the active hand's UI slot card.
	/// </summary>
	private void ApplySlotShakeLateUpdate() {
		if (!_slotShakeActive) return;

		if (!CanContinueSlotShake() || !AdvanceSlotShakeTimer()) {
			_slotShakeActive = false;
			return;
		}

		if (!TryResolveActiveSlotTransform(out Transform targetTf)) return;

		ApplySlotShakePose(targetTf);
	}

	private bool CanContinueSlotShake() {
		if (GameManager.GameState != GameState.Running || _activeReminderSlot == null || !InventoryManager.ShowUi) {
			return false;
		}
		if (DiegeticsConfig.ActiveHandReminder != null && !DiegeticsConfig.ActiveHandReminder.Value) {
			return false;
		}
		return !SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryMotionEffects;
	}

	private bool AdvanceSlotShakeTimer() {
		if (WorldManager.IsGamePaused) return true;
		if (InventoryManager.ActiveHandSlot != _activeReminderSlot || _activeReminderSlot.Get() == null) {
			return false;
		}
		_slotShakeElapsed += Time.unscaledDeltaTime;
		return _slotShakeElapsed < SlotShakeDuration;
	}

	private bool TryResolveActiveSlotTransform(out Transform targetTf) {
		SlotDisplay display = _activeReminderSlot.Display;
		targetTf = display != null && display.SlotDisplayButton != null
			? display.SlotDisplayButton.transform
			: null;
		return targetTf != null && targetTf.gameObject.activeInHierarchy;
	}

	private void ApplySlotShakePose(Transform targetTf) {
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
}
