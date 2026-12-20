// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using DelightfulDiegetics.Tools;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Non-destructively masks configured vanilla HUD panels via <see cref="CanvasGroup"/> so vanilla
/// coroutines, <see cref="StatusUpdates"/> voice alerts, and third-party HUD mods stay intact.
/// Also coordinates Contextual HUD fade-in/out for the Hands and Clothing strips.
/// </summary>
internal sealed class DiegeticHudController : MonoBehaviour {
	private static DiegeticHudController _instance;

	private readonly DiegeticHudSlotGroups _slots = new();
	private readonly DiegeticTooltipStyler _tooltipStyler = new();
	private readonly DiegeticHudReflowController _reflow = new();
	private readonly ContextualHudController _contextual = new();

	private bool _resolvedForWorld;
	private float _nextResolveAttemptTime;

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
		if (_instance != null) _instance.ResetSessionState();
	}

	/// <summary>
	/// Immediately wakes the Contextual HUD Hands and Clothing strips (e.g. on a blocked pickup attempt).
	/// </summary>
	public static void WakeContextualHud() {
		if (GameManager.IsBatchMode || _instance == null) return;
		_instance._contextual.Wake();
	}

	/// <summary>
	/// Returns <c>true</c> when the hover tooltip should render with centred subtle styling.
	/// </summary>
	internal static bool ShouldEnableSubtleTooltip(bool isTutorial) {
		bool hideMetaHints = DiegeticsConfig.ShouldHideMetaHints && !isTutorial;
		bool hideHover = (DiegeticsConfig.ShouldHideHoverTooltip && !isTutorial) || LabellerScreenController.IsAnyEditing;
		return hideMetaHints && !hideHover;
	}

	/// <summary>
	/// Immediately applies subtle crosshair tooltip styling and centring right after
	/// <see cref="Tooltip"/> updates its layout, preventing a one-frame jump on first appearance.
	/// </summary>
	internal static void OnTooltipUpdated(Tooltip tooltip) {
		if (GameManager.IsBatchMode || _instance == null || !_instance._resolvedForWorld) return;
		if (!_instance._tooltipStyler.IsTrackedTooltip(tooltip)) return;

		bool isTutorial = GameManager.IsTutorial || GameManager.IsNewTutorial;
		_instance._tooltipStyler.UpdateCrosshairTooltip(enableSubtle: ShouldEnableSubtleTooltip(isTutorial));
	}

	/// <summary>
	/// Restores all masked panels and clears the singleton reference on destruction.
	/// </summary>
	private void OnDestroy() {
		RestoreAll();
		ClearInstanceIfCurrent(this);
	}

	private static void ClearInstanceIfCurrent(DiegeticHudController candidate) {
		if (ReferenceEquals(_instance, candidate)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Resolves HUD targets once in-world and applies configured visibility and contextual fades each frame.
	/// </summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode) return;
		if (GameManager.GameState != GameState.Running) {
			if (_resolvedForWorld) ResetSessionState();
			return;
		}

		EnsureTargetsResolved();
		if (!_resolvedForWorld) return;

		ApplyConfiguredHudState();
		_contextual.Update(_slots);
	}

	private void EnsureTargetsResolved() {
		if (_resolvedForWorld && _slots.HasDestroyedTargets()) {
			RestoreAll();
			ClearSlotLists();
			_resolvedForWorld = false;
			_nextResolveAttemptTime = 0f;
		}

		if (!_resolvedForWorld && Time.unscaledTime >= _nextResolveAttemptTime) {
			_nextResolveAttemptTime = Time.unscaledTime + 0.5f;
			TryResolveHudTargets();
		}
	}

	private void ApplyConfiguredHudState() {
		bool isTutorial = GameManager.IsTutorial || GameManager.IsNewTutorial;
		bool hidePortrait = DiegeticsConfig.ShouldHidePortrait;
		bool hideMetaHints = DiegeticsConfig.ShouldHideMetaHints && !isTutorial;

		DiegeticHudSlotGroups.ApplyGroup(_slots.Portrait, hidePortrait);
		_reflow.ApplyPortraitCollapse(hidePortrait);
		DiegeticHudSlotGroups.ApplyGroup(_slots.MetaHints, hideMetaHints);
		_reflow.ApplyClothingLeftShift(hideMetaHints);
		DiegeticHudSlotGroups.ApplyGroup(_slots.VitalsWorld, DiegeticsConfig.ShouldHideVitalsAndWorld && !isTutorial);
		DiegeticHudSlotGroups.ApplyGroup(_slots.SuitAlerts, DiegeticsConfig.ShouldHideSuitAlerts && !isTutorial);

		bool hideHover = (DiegeticsConfig.ShouldHideHoverTooltip && !isTutorial) || LabellerScreenController.IsAnyEditing;
		DiegeticHudSlotGroups.ApplyGroup(_slots.HoverTooltip, hideHover);
		_tooltipStyler.UpdateCrosshairTooltip(enableSubtle: ShouldEnableSubtleTooltip(isTutorial));
		_tooltipStyler.UpdateCrosshairTint(HelmetVisorHudController.IsOpticalHudActive && !isTutorial);
	}

	/// <summary>
	/// Restores masked panels and resets per-world tracking fields.
	/// </summary>
	private void ResetSessionState() {
		RestoreAll();
		ClearSlotLists();
		_resolvedForWorld = false;
		_nextResolveAttemptTime = 0f;
		_contextual.Reset();
	}

	private void TryResolveHudTargets() {
		PlayerStateWindow stateWin = PlayerStateWindow.Instance;
		InventoryManager invMgr = InventoryManager.Instance;
		if (stateWin == null || invMgr == null) return;

		RestoreAll();
		ClearSlotLists();

		DiegeticHudTargetResolver.Populate(_slots, stateWin, invMgr);
		_reflow.ResolvePortraitReflow(_slots.Portrait, _slots.VitalsWorld);
		_reflow.ResolveClothingLeftShift(invMgr);
		_tooltipStyler.Resolve(invMgr);
		_resolvedForWorld = true;
	}

	private void RestoreAll() {
		_reflow.RestoreAll();
		_tooltipStyler.RestoreAll();
		_slots.RestoreAll();
	}

	private void ClearSlotLists() {
		_slots.ClearAll();
		_reflow.Clear();
		_tooltipStyler.Clear();
	}
}
