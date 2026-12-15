// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using Assets.Scripts.UI.HelperHints;
using DelightfulDiegetics.Tools;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Non-destructively masks configured vanilla HUD panels via <see cref="CanvasGroup"/> so vanilla
/// coroutines, <see cref="StatusUpdates"/> voice alerts, and third-party HUD mods stay intact.
/// Also drives Contextual HUD fade-in/out for the Hands and Clothing strips.
/// </summary>
internal sealed partial class DiegeticHudController : MonoBehaviour {
	/// <summary>
	/// Tracks a single HUD <see cref="GameObject"/> and its original <see cref="CanvasGroup"/> state
	/// so masking can be reversed cleanly.
	/// </summary>
	private sealed class HudMaskSlot {
		public readonly GameObject Target;
		public readonly CanvasGroup Group;
		public readonly float OriginalAlpha;
		public readonly bool OriginalInteractable;
		public readonly bool OriginalBlocksRaycasts;
		public bool IsMasked;

		/// <summary>
		/// Captures or attaches a <see cref="CanvasGroup"/> on <paramref name="target"/> and records its original state.
		/// </summary>
		public HudMaskSlot(GameObject target) {
			Target = target;
			Group = target.GetComponent<CanvasGroup>();
			if (Group == null) {
				Group = target.AddComponent<CanvasGroup>();
				OriginalAlpha = 1f;
				OriginalInteractable = true;
				OriginalBlocksRaycasts = true;
			} else {
				OriginalAlpha = Group.alpha;
				OriginalInteractable = Group.interactable;
				OriginalBlocksRaycasts = Group.blocksRaycasts;
			}
		}

		/// <summary>
		/// Hides the target via zero alpha and disabled raycasts, or restores its original state.
		/// </summary>
		public void SetHidden(bool hidden) {
			if (Group == null) return;
			if (hidden) {
				Group.alpha = 0f;
				Group.interactable = false;
				Group.blocksRaycasts = false;
				IsMasked = true;
			} else {
				Restore();
			}
		}

		/// <summary>
		/// Applies a contextual fade opacity to the target, disabling interaction once mostly transparent.
		/// </summary>
		public void SetContextualAlpha(float alpha) {
			if (Group == null) return;
			bool interactive = alpha > 0.15f;
			Group.alpha = alpha;
			Group.interactable = interactive && OriginalInteractable;
			Group.blocksRaycasts = interactive && OriginalBlocksRaycasts;
			IsMasked = alpha < 0.999f;
		}

		/// <summary>
		/// Restores the target's original <see cref="CanvasGroup"/> state if currently masked.
		/// </summary>
		public void Restore() {
			if (Group == null || !IsMasked) return;
			Group.alpha = OriginalAlpha;
			Group.interactable = OriginalInteractable;
			Group.blocksRaycasts = OriginalBlocksRaycasts;
			IsMasked = false;
		}
	}

	/// <summary>
	/// Tracks a sibling <see cref="RectTransform"/> shifted right to fill the portrait gap when
	/// the bottom-right HUD container does not use a <see cref="LayoutGroup"/>.
	/// </summary>
	private sealed class PortraitShiftTarget {
		public readonly RectTransform Rect;
		public readonly Vector2 OriginalAnchoredPos;

		/// <summary>
		/// Records <paramref name="rect"/> and its original anchored position for portrait reflow.
		/// </summary>
		public PortraitShiftTarget(RectTransform rect) {
			Rect = rect;
			OriginalAnchoredPos = rect.anchoredPosition;
		}
	}

	/// <summary>
	/// Tracks a graphic, its owning <see cref="UiComponentRenderer"/>, original colour, and optional
	/// text alignment so tooltip styling respects component visibility and restores cleanly.
	/// </summary>
	private sealed class GraphicColorRecord {
		public readonly Graphic Graphic;
		public readonly UiComponentRenderer Owner;
		public readonly Color OriginalColor;
		public readonly TextMeshProUGUI Text;
		public readonly TextAlignmentOptions OriginalTextAlignment;

		/// <summary>
		/// Captures <paramref name="graphic"/>'s original colour and text alignment along with its owning renderer.
		/// </summary>
		public GraphicColorRecord(Graphic graphic, UiComponentRenderer owner) {
			Graphic = graphic;
			Owner = owner;
			OriginalColor = graphic.color;
			Text = graphic as TextMeshProUGUI;
			OriginalTextAlignment = Text != null ? Text.alignment : TextAlignmentOptions.TopLeft;
		}
	}

	/// <summary>
	/// Tracks a <see cref="VerticalLayoutGroup"/> and its original child alignment for tooltip centring.
	/// </summary>
	private sealed class LayoutAlignmentRecord {
		public readonly VerticalLayoutGroup Group;
		public readonly TextAnchor OriginalAlignment;

		/// <summary>
		/// Captures <paramref name="group"/> and its original child alignment.
		/// </summary>
		public LayoutAlignmentRecord(VerticalLayoutGroup group) {
			Group = group;
			OriginalAlignment = group.childAlignment;
		}
	}

	private const float ContextualFadeSpeed = 6f;
	private const float CrosshairTooltipOffsetY = -28f;

	private static DiegeticHudController _instance;

	private readonly List<HudMaskSlot> _portraitSlots = new();
	private readonly List<HudMaskSlot> _metaHintSlots = new();
	private readonly List<HudMaskSlot> _vitalsWorldSlots = new();
	private readonly List<HudMaskSlot> _suitAlertSlots = new();
	private readonly List<HudMaskSlot> _hoverTooltipSlots = new();
	private readonly List<HudMaskSlot> _contextualSlots = new();
	private readonly List<HudMaskSlot> _inventoryWindowSlots = new();
	private readonly List<PortraitShiftTarget> _portraitShiftTargets = new();
	private readonly List<PortraitShiftTarget> _clothingShiftTargets = new();
	private readonly List<GraphicColorRecord> _tooltipBgGraphics = new();
	private readonly List<GraphicColorRecord> _tooltipTextGraphics = new();
	private readonly List<LayoutAlignmentRecord> _tooltipLayoutGroups = new();
	private readonly List<GraphicColorRecord> _crosshairGraphics = new();

	private Tooltip _tooltipRef;
	private Vector2 _tooltipOriginalOffset;
	private LayoutElement _tooltipHotkeysLayoutElement;
	private bool _tooltipHotkeysOriginalIgnoreLayout;
	private bool _tooltipStyled;
	private bool _crosshairTinted;

	private LayoutElement _portraitLayoutElement;
	private bool _portraitOriginalIgnoreLayout;
	private RectTransform _portraitLayoutParent;
	private float _portraitShiftX;
	private bool _portraitSpaceCollapsed;
	private float _clothingShiftX;
	private bool _clothingShiftedLeft;

	private bool _resolvedForWorld;
	private float _nextResolveAttemptTime;
	private float _contextualAlpha = 1f;
	private float _contextualRemainingTime;
	private Slot _lastActiveHandSlot;
	private Thing _lastLeftHandThing;
	private Thing _lastRightHandThing;

	/// <summary>
	/// Ensures the persistent HUD controller runner exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_HudController");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<DiegeticHudController>();
	}

	/// <summary>
	/// Restores all masked HUD elements and destroys the controller on plugin unload.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) return;
		_instance.RestoreAll();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>
	/// Clears cached HUD references when tearing down a world so they re-resolve cleanly on next load.
	/// </summary>
	public static void ClearSessionState() {
		_instance?.ResetSessionState();
	}

	/// <summary>Returns the configured Contextual HUD fade delay clamped to <c>0.5..15</c> seconds.</summary>
	private static float GetClampedContextualFadeDelay() =>
		DiegeticsConfig.ContextualHudFadeDelay != null
			? Mathf.Clamp(DiegeticsConfig.ContextualHudFadeDelay.Value, 0.5f, 15f)
			: 3f;

	/// <summary>
	/// Immediately wakes the Contextual HUD Hands and Clothing strips (e.g. on a blocked pickup attempt).
	/// </summary>
	public static void WakeContextualHud() {
		if (GameManager.IsBatchMode || _instance == null) return;
		_instance._contextualRemainingTime = GetClampedContextualFadeDelay();
		_instance._contextualAlpha = Mathf.Max(_instance._contextualAlpha, 0.45f);
	}

	/// <summary>
	/// Restores all masked panels and clears the singleton reference on destruction.
	/// </summary>
	private void OnDestroy() {
		RestoreAll();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Resolves HUD targets once in-world and applies configured visibility and contextual fades each frame.
	/// </summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode) return;
		if (GameManager.GameState != GameState.Running) {
			if (_resolvedForWorld) {
				ResetSessionState();
			}
			return;
		}

		if (_resolvedForWorld && HasDestroyedTargets()) {
			RestoreAll();
			ClearSlotLists();
			_resolvedForWorld = false;
			_nextResolveAttemptTime = 0f;
		}

		if (!_resolvedForWorld && Time.unscaledTime >= _nextResolveAttemptTime) {
			_nextResolveAttemptTime = Time.unscaledTime + 0.5f;
			TryResolveHudTargets();
		}

		if (!_resolvedForWorld) return;

		bool isTutorial = GameManager.IsTutorial || GameManager.IsNewTutorial;
		bool hidePortrait = DiegeticsConfig.ShouldHidePortrait;
		bool hideMetaHints = DiegeticsConfig.ShouldHideMetaHints && !isTutorial;

		ApplyGroup(_portraitSlots, hidePortrait);
		ApplyPortraitCollapse(hidePortrait);
		ApplyGroup(_metaHintSlots, hideMetaHints);
		ApplyClothingLeftShift(hideMetaHints);
		ApplyGroup(_vitalsWorldSlots, DiegeticsConfig.ShouldHideVitalsAndWorld && !isTutorial);
		ApplyGroup(_suitAlertSlots, DiegeticsConfig.ShouldHideSuitAlerts && !isTutorial);
		bool hideHover = (DiegeticsConfig.ShouldHideHoverTooltip && !isTutorial) || LabellerScreenController.IsAnyEditing;
		ApplyGroup(_hoverTooltipSlots, hideHover);
		UpdateCrosshairTooltip(enableSubtle: ShouldEnableSubtleTooltip(isTutorial));
		UpdateCrosshairTint(HelmetVisorHudController.IsOpticalHudActive && !isTutorial);

		UpdateContextualHud();
	}

	/// <summary>
	/// Restores masked panels and resets per-world tracking fields.
	/// </summary>
	private void ResetSessionState() {
		RestoreAll();
		ClearSlotLists();
		_resolvedForWorld = false;
		_nextResolveAttemptTime = 0f;
		_contextualAlpha = 1f;
		_contextualRemainingTime = 0f;
		_lastActiveHandSlot = null;
		_lastLeftHandThing = null;
		_lastRightHandThing = null;
	}

	/// <summary>
	/// Updates the fade timer and opacity for the Hands and Clothing strips when Contextual HUD is active.
	/// </summary>
	private void UpdateContextualHud() {
		bool enabled = DiegeticsConfig.ContextualHud != null && DiegeticsConfig.ContextualHud.Value;
		if (!enabled) {
			_contextualAlpha = 1f;
			RestoreGroup(_contextualSlots);
			RestoreGroup(_inventoryWindowSlots);
			_inventoryWindowSlots.Clear();
			return;
		}

		SyncInventoryWindowSlots();

		float delay = GetClampedContextualFadeDelay();

		bool pinned = MouseModeController.AltKeyDown;
		bool activity = DetectContextualActivity();

		if (pinned || activity) {
			// Fade delay begins once Alt is released.
			_contextualRemainingTime = delay;
		} else if (_contextualRemainingTime > 0f && !WorldManager.IsGamePaused) {
			_contextualRemainingTime = Mathf.Max(0f, _contextualRemainingTime - Time.unscaledDeltaTime);
		}

		float targetAlpha = (pinned || _contextualRemainingTime > 0f) ? 1f : 0f;
		_contextualAlpha = Mathf.MoveTowards(_contextualAlpha, targetAlpha, Time.unscaledDeltaTime * ContextualFadeSpeed);

		for (int i = 0; i < _contextualSlots.Count; i++) {
			_contextualSlots[i].SetContextualAlpha(_contextualAlpha);
		}
		for (int i = 0; i < _inventoryWindowSlots.Count; i++) {
			_inventoryWindowSlots[i].SetContextualAlpha(_contextualAlpha);
		}
	}

	/// <summary>
	/// Synchronises docked and undocked <see cref="InventoryWindow"/> instances in
	/// <see cref="_inventoryWindowSlots"/> and prunes destroyed windows without forcing a full HUD re-resolve.
	/// </summary>
	private void SyncInventoryWindowSlots() {
		PruneDestroyedSlots(_inventoryWindowSlots);

		InventoryWindowManager mgr = InventoryWindowManager.Instance;
		if (mgr == null) return;

		AddUniqueSlot(_inventoryWindowSlots, mgr.CloseAllButton);
		AddInventoryWindowList(mgr.Windows);
		AddInventoryWindowList(mgr.UndockedWindows);
	}

	/// <summary>
	/// Adds each non-null <see cref="InventoryWindow"/> in <paramref name="windows"/> to <see cref="_inventoryWindowSlots"/>.
	/// </summary>
	private void AddInventoryWindowList(List<InventoryWindow> windows) {
		if (windows == null) return;
		for (int i = 0; i < windows.Count; i++) {
			InventoryWindow w = windows[i];
			if (w != null) {
				AddUniqueSlot(_inventoryWindowSlots, w.gameObject);
			}
		}
	}

	/// <summary>
	/// Removes slots whose Unity target or <see cref="CanvasGroup"/> has been destroyed.
	/// </summary>
	private static void PruneDestroyedSlots(List<HudMaskSlot> slots) {
		for (int i = slots.Count - 1; i >= 0; i--) {
			if (slots[i].Target == null || slots[i].Group == null) {
				slots.RemoveAt(i);
			}
		}
	}

	/// <summary>
	/// Returns <c>true</c> if the player swapped hands, changed held items, or pressed a slot hotkey this frame.
	/// </summary>
	private bool DetectContextualActivity() {
		bool triggered = false;

		Slot activeSlot = InventoryManager.ActiveHandSlot;
		if (activeSlot != _lastActiveHandSlot) {
			_lastActiveHandSlot = activeSlot;
			triggered = true;
		}

		var human = InventoryManager.ParentHuman;
		if (human != null) {
			Thing left = human.LeftHandSlot?.Get();
			Thing right = human.RightHandSlot?.Get();
			if (left != _lastLeftHandThing || right != _lastRightHandThing) {
				_lastLeftHandThing = left;
				_lastRightHandThing = right;
				triggered = true;
			}
		}

		if (KeyManager.InputState != KeyInputState.Typing && IsContextualTriggerKeyDown()) {
			triggered = true;
		}

		return triggered;
	}

	/// <summary>
	/// Returns <c>true</c> if any rebound inventory, slot, or hand-action key in <see cref="KeyMap"/> was pressed this frame.
	/// </summary>
	private static bool IsContextualTriggerKeyDown() {
		return IsMappedKeyDown(KeyMap.HelmetSlot)
			|| IsMappedKeyDown(KeyMap.GlassesSlot)
			|| IsMappedKeyDown(KeyMap.SuitSlot)
			|| IsMappedKeyDown(KeyMap.BackSlot)
			|| IsMappedKeyDown(KeyMap.UniformSlot)
			|| IsMappedKeyDown(KeyMap.ToolBeltSlot)
			|| IsMappedKeyDown(KeyMap.ActiveHandSlot)
			|| IsMappedKeyDown(KeyMap.SwapHands)
			|| IsMappedKeyDown(KeyMap.SmartStow)
			|| IsMappedKeyDown(KeyMap.ToggleHandPower)
			|| IsMappedKeyDown(KeyMap.Grab);
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="key"/> is bound and was pressed down on this frame.
	/// </summary>
	private static bool IsMappedKeyDown(KeyCode key) {
		return key != KeyCode.None && Input.GetKeyDown(key);
	}

	/// <summary>
	/// Locates vanilla HUD GameObjects for the current world and populates the mask slot groups.
	/// </summary>
	private void TryResolveHudTargets() {
		PlayerStateWindow stateWin = PlayerStateWindow.Instance;
		InventoryManager invMgr = InventoryManager.Instance;
		if (stateWin == null || invMgr == null) {
			return;
		}

		RestoreAll();
		ClearSlotLists();

		if (stateWin.InfoExternalDays != null) {
			GameObject portraitCard = ResolvePortraitCard(stateWin.InfoExternalDays.transform, stateWin);
			AddUniqueSlot(_portraitSlots, portraitCard);
		}

		HelperHintsTextController hintsCtrl = HelperHintsTextController._instance
			?? FindObjectOfType<HelperHintsTextController>(includeInactive: true);
		if (hintsCtrl != null) {
			AddUniqueSlot(_metaHintSlots, hintsCtrl._mainPanelGameObject);

			// Walk siblings in the top-left hints container so F1/F2 prompt bars are masked alongside Helper Hints.
			Transform hintsParent = hintsCtrl.transform.parent;
			if (hintsParent != null) {
				for (int i = 0; i < hintsParent.childCount; i++) {
					Transform sibling = hintsParent.GetChild(i);
					if (sibling == null) continue;
					string n = sibling.name;
					if (n.IndexOf("Help", StringComparison.OrdinalIgnoreCase) >= 0
						|| n.IndexOf("Hint", StringComparison.OrdinalIgnoreCase) >= 0
						|| n.IndexOf("Pedia", StringComparison.OrdinalIgnoreCase) >= 0
						|| n.IndexOf("F1", StringComparison.OrdinalIgnoreCase) >= 0
						|| n.IndexOf("F2", StringComparison.OrdinalIgnoreCase) >= 0
						|| n.IndexOf("Instruction", StringComparison.OrdinalIgnoreCase) >= 0) {
						AddUniqueSlot(_metaHintSlots, sibling.gameObject);
					}
				}
			}
		}

		AddUniqueSlot(_vitalsWorldSlots, stateWin.InfoHealth);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.InfoExternal);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.InfoInternal);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.InfoJetpack);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.InfoJetpackPressureDeltaPanel);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.InfoJetpackPowerPanel);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.VitalsObject);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.HelmetPanel);
		AddUniqueSlot(_vitalsWorldSlots, stateWin.LightPanel);
		AddUniqueSlot(_vitalsWorldSlots, ResolveMovementPanel(stateWin.NavigationText, stateWin));
		AddUniqueSlot(_vitalsWorldSlots, ResolveMovementPanel(stateWin.InfoExternalVelocity, stateWin));

		// Mask only visual status/alert icons so StatusUpdates voice audio and pause-menu settings stay untouched.
		AddUniqueSlot(_suitAlertSlots, invMgr.StatusPanel);
		AddUniqueSlot(_suitAlertSlots, stateWin.IconJetpackPressureDeltaLow);
		AddUniqueSlot(_suitAlertSlots, stateWin.IconJetpackPowerLow);
		StatusUpdates statusUpdates = StatusUpdates.Instance ?? FindObjectOfType<StatusUpdates>(includeInactive: true);
		if (statusUpdates != null) {
			AddUniqueSlot(_suitAlertSlots, statusUpdates.StatusClimbing);
			AddUniqueSlot(_suitAlertSlots, statusUpdates.StatusState);
			AddUniqueSlot(_suitAlertSlots, statusUpdates.StatusInSlot);
			if (StatusUpdates.AllStatusUpdates != null) {
				for (int i = 0; i < StatusUpdates.AllStatusUpdates.Count; i++) {
					StatusUpdate su = StatusUpdates.AllStatusUpdates[i];
					if (su == null) continue;
					if (su.ConnectedIcon != null) {
						AddUniqueSlot(_suitAlertSlots, su.ConnectedIcon.gameObject);
						CollectControlHints(su.ConnectedIcon.gameObject);
					}
					if (su.Image != null) {
						AddUniqueSlot(_suitAlertSlots, su.Image.gameObject);
						CollectControlHints(su.Image.gameObject);
					}
				}
			}
		}

		AddUniqueSlot(_contextualSlots, invMgr.PanelHandsGameObject);
		AddUniqueSlot(_contextualSlots, invMgr.ClothingPanel);

		CollectControlHints(invMgr.PanelHandsGameObject, includeParentPill: true);
		if (invMgr.ClothingPanel != null) {
			CollectControlHints(invMgr.ClothingPanel.gameObject);
		}
		CollectControlHints(invMgr.StatusPanel);
		CollectControlHints(stateWin.gameObject);

		if (invMgr.TooltipRef != null) {
			AddUniqueSlot(_metaHintSlots, invMgr.TooltipRef.FullToolTipHotKeys);
			AddUniqueSlot(_metaHintSlots, invMgr.TooltipRef.ActionRotateObject);
			AddUniqueSlot(_metaHintSlots, invMgr.TooltipRef.ActionScrollCycle);
			AddUniqueSlot(_metaHintSlots, invMgr.TooltipRef.ActionConstructionRotate);
			AddUniqueSlot(_metaHintSlots, invMgr.TooltipRef.ActionBuildObject);
			AddUniqueSlot(_hoverTooltipSlots, invMgr.TooltipRef.gameObject);
		}

		ResolvePortraitReflow();
		ResolveClothingLeftShift(invMgr);
		ResolveTooltipStyling(invMgr);
		ResolveCrosshairTint(invMgr);
		_resolvedForWorld = true;
	}

	/// <summary>
	/// Walks up from a compass or velocity readout inside <paramref name="stateWin"/> to find its enclosing
	/// movement box without ascending into shared columns or <see cref="PlayerStateWindow.InfoExternal"/>.
	/// </summary>
	private static GameObject ResolveMovementPanel(Component readout, PlayerStateWindow stateWin) {
		if (readout == null) return null;
		Transform stateWinRoot = stateWin.transform;
		Transform externalTransform = stateWin.InfoExternal != null ? stateWin.InfoExternal.transform : null;
		Transform current = readout.transform;
		while (current != null && current.parent != null && current.parent != stateWinRoot) {
			Transform parent = current.parent;
			if (IsSharedVitalsPanel(parent.gameObject, stateWin)
				|| (externalTransform != null && externalTransform.IsChildOf(parent))
				|| parent.name.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0
				|| parent.name.IndexOf("Canvas", StringComparison.OrdinalIgnoreCase) >= 0
				|| parent.name.IndexOf("PlayerState", StringComparison.OrdinalIgnoreCase) >= 0) {
				break;
			}
			current = parent;
		}
		return current != null ? current.gameObject : readout.gameObject;
	}

	/// <summary>
	/// Walks up from <paramref name="daysTransform"/> to find the enclosing portrait card container
	/// without ascending into shared status or vitals/world panels.
	/// </summary>
	private static GameObject ResolvePortraitCard(Transform daysTransform, PlayerStateWindow stateWin) {
		Transform stateWinRoot = stateWin.transform;
		Transform current = daysTransform;
		while (current != null && current.parent != null && current.parent != stateWinRoot) {
			Transform parent = current.parent;
			if (IsSharedVitalsPanel(parent.gameObject, stateWin)
				|| parent.name.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0
				|| parent.name.IndexOf("Canvas", StringComparison.OrdinalIgnoreCase) >= 0
				|| parent.name.IndexOf("PlayerState", StringComparison.OrdinalIgnoreCase) >= 0) {
				break;
			}
			current = parent;
		}
		return current != null ? current.gameObject : daysTransform.gameObject;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="go"/> is one of the shared vitals or world telemetry panels.
	/// </summary>
	private static bool IsSharedVitalsPanel(GameObject go, PlayerStateWindow stateWin) {
		return (stateWin.InfoExternal != null && go == stateWin.InfoExternal.gameObject)
			|| (stateWin.InfoInternal != null && go == stateWin.InfoInternal.gameObject)
			|| (stateWin.InfoHealth != null && go == stateWin.InfoHealth.gameObject)
			|| (stateWin.InfoJetpack != null && go == stateWin.InfoJetpack.gameObject)
			|| go == stateWin.VitalsObject
			|| go == stateWin.HelmetPanel
			|| go == stateWin.LightPanel;
	}

	/// <summary>
	/// Returns <c>true</c> if any tracked HUD target or its <see cref="CanvasGroup"/> has been destroyed.
	/// </summary>
	private bool HasDestroyedTargets() {
		return HasDestroyedSlot(_portraitSlots)
			|| HasDestroyedSlot(_metaHintSlots)
			|| HasDestroyedSlot(_vitalsWorldSlots)
			|| HasDestroyedSlot(_suitAlertSlots)
			|| HasDestroyedSlot(_hoverTooltipSlots)
			|| HasDestroyedSlot(_contextualSlots);
	}

	/// <summary>
	/// Returns <c>true</c> if any slot in <paramref name="slots"/> references a destroyed Unity object.
	/// </summary>
	private static bool HasDestroyedSlot(List<HudMaskSlot> slots) {
		for (int i = 0; i < slots.Count; i++) {
			if (slots[i].Target == null || slots[i].Group == null) {
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Adds the <see cref="GameObject"/> of <paramref name="target"/> to <paramref name="list"/> if non-null and not already tracked.
	/// </summary>
	private static void AddUniqueSlot(List<HudMaskSlot> list, Component target) {
		if (target != null) {
			AddUniqueSlot(list, target.gameObject);
		}
	}

	/// <summary>
	/// Adds <paramref name="target"/> to <paramref name="list"/> if non-null and not already tracked.
	/// </summary>
	private static void AddUniqueSlot(List<HudMaskSlot> list, GameObject target) {
		if (target == null) return;
		for (int i = 0; i < list.Count; i++) {
			if (ReferenceEquals(list[i].Target, target)) {
				return;
			}
		}
		list.Add(new HudMaskSlot(target));
	}

	/// <summary>
	/// Applies the requested hidden state to every slot in <paramref name="slots"/>.
	/// </summary>
	private static void ApplyGroup(List<HudMaskSlot> slots, bool hide) {
		for (int i = 0; i < slots.Count; i++) {
			slots[i].SetHidden(hide);
		}
	}

	/// <summary>
	/// Restores every slot in <paramref name="slots"/> to its original visibility.
	/// </summary>
	private static void RestoreGroup(List<HudMaskSlot> slots) {
		for (int i = 0; i < slots.Count; i++) {
			slots[i].Restore();
		}
	}

	/// <summary>
	/// Restores all tracked HUD groups to their original visibility and layout positions.
	/// </summary>
	private void RestoreAll() {
		ApplyPortraitCollapse(false);
		ApplyClothingLeftShift(false);
		RestoreTooltipStyling();
		UpdateCrosshairTint(false);
		RestoreGroup(_portraitSlots);
		RestoreGroup(_metaHintSlots);
		RestoreGroup(_vitalsWorldSlots);
		RestoreGroup(_suitAlertSlots);
		RestoreGroup(_hoverTooltipSlots);
		RestoreGroup(_contextualSlots);
		RestoreGroup(_inventoryWindowSlots);
	}

	/// <summary>
	/// Empties all tracked HUD slot lists and portrait reflow references.
	/// </summary>
	private void ClearSlotLists() {
		_portraitSlots.Clear();
		_metaHintSlots.Clear();
		_vitalsWorldSlots.Clear();
		_suitAlertSlots.Clear();
		_hoverTooltipSlots.Clear();
		_contextualSlots.Clear();
		_inventoryWindowSlots.Clear();
		_portraitShiftTargets.Clear();
		_clothingShiftTargets.Clear();
		_tooltipBgGraphics.Clear();
		_tooltipTextGraphics.Clear();
		_tooltipLayoutGroups.Clear();
		_crosshairGraphics.Clear();
		_tooltipRef = null;
		_tooltipHotkeysLayoutElement = null;
		_tooltipStyled = false;
		_crosshairTinted = false;
		_portraitLayoutElement = null;
		_portraitLayoutParent = null;
		_portraitShiftX = 0f;
		_portraitSpaceCollapsed = false;
		_clothingShiftX = 0f;
		_clothingShiftedLeft = false;
	}
}
