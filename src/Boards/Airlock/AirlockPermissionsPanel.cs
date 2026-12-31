// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Doors;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Built widget references for <see cref="AirlockPermissionsPanel"/>.</summary>
internal readonly struct AirlockSettingsWidgets {
	public readonly GameObject Root;
	public readonly Button TriggerButton;
	public readonly DoorIconGraphic TriggerIcon;
	public readonly DoorStepperRow ModeStepper;
	public readonly DoorStepperRow AlertsStepper;
	public readonly GameObject ClearanceSection;
	public readonly DoorStepperRow ClearanceStepper;
	public readonly GameObject SecuritySection;
	public readonly DoorNavButton AccessNavBtn;

	public AirlockSettingsWidgets(
		GameObject root,
		Button triggerButton,
		DoorIconGraphic triggerIcon,
		DoorStepperRow modeStepper,
		DoorStepperRow alertsStepper,
		GameObject clearanceSection,
		DoorStepperRow clearanceStepper,
		GameObject securitySection,
		DoorNavButton accessNavBtn
	) {
		Root = root;
		TriggerButton = triggerButton;
		TriggerIcon = triggerIcon;
		ModeStepper = modeStepper;
		AlertsStepper = alertsStepper;
		ClearanceSection = clearanceSection;
		ClearanceStepper = clearanceStepper;
		SecuritySection = securitySection;
		AccessNavBtn = accessNavBtn;
	}
}

/// <summary>
/// In-world settings and permissions sub-view and config-toolbar cog trigger mounted inside
/// <see cref="AirlockBoardAdapterBase"/> configuration screens (<c>Screens[1]</c>).
/// </summary>
internal sealed class AirlockPermissionsPanel {
	private readonly AirlockSettingsWidgets _w;
	private readonly DoorAccessCodeSubView _codeSubView;
	private readonly AirlockControlBase _board;
	private readonly Func<AirlockControlBase> _getEffective;
	private readonly Action _onChanged;
	private float _deniedUntil;

	/// <summary>Initialises the settings panel with its pre-built UI controls and board callbacks.</summary>
	internal AirlockPermissionsPanel(
		AirlockSettingsWidgets widgets,
		DoorAccessCodeSubView codeSubView,
		AirlockControlBase board,
		Func<AirlockControlBase> getEffective,
		Action onChanged
	) {
		_w = widgets;
		_codeSubView = codeSubView;
		_board = board;
		_getEffective = getEffective;
		_onChanged = onChanged;
	}

	/// <summary><c>true</c> while this in-world settings panel is currently visible.</summary>
	public bool IsVisible => _w.Root != null && _w.Root.activeSelf;

	/// <summary>Closes the settings sub-view and any nested diegetic access-code editor.</summary>
	public void Close() {
		_codeSubView?.SetActive(false);
		_w.Root?.SetActive(false);
	}

	/// <summary>
	/// Validates console cycle access for the local player, updating <paramref name="deniedUntil"/>
	/// when access is rejected in Restricted mode.
	/// </summary>
	public static bool TryAuthorizeConsoleCycle(AirlockControlBase effective, ref float deniedUntil) {
		if (effective == null) {
			return false;
		}
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		if (perms.IsCycleBlockedFromConsole()) {
			return false;
		}
		if (perms.LockMode == AirlockLockMode.Restricted
			&& !DiegeticAccessApi.CanOperate(effective, InventoryManager.ParentHuman)) {
			deniedUntil = Time.unscaledTime + 1.8f;
			return false;
		}
		return true;
	}

	/// <summary>Creates a compact status icon inside <paramref name="headerRow"/> for Exit/Entry Only and Out of Service badges.</summary>
	public static void AttachHeaderStatusIcon(Transform headerRow, int beforeBadgeIndex) =>
		AirlockLiveRestrictionHelper.AttachHeaderStatusIcon(headerRow, beforeBadgeIndex);

	/// <summary>Builds the config-toolbar cog button and full-panel settings overlay inside the config screen.</summary>
	public static AirlockPermissionsPanel CreateInConfig(
		RectTransform extrasContainer,
		RectTransform configRoot,
		AirlockControlBase board,
		bool compactTrigger,
		Action onChanged
	) => AirlockPermissionsPanelBuilder.CreateInConfig(
		extrasContainer,
		configRoot,
		board,
		() => board != null && board.MasterMotherboard is AirlockControlBase m && m != null ? m : board,
		compactTrigger,
		onChanged
	);

	/// <summary>Applies airlock lock-mode badges, header icons, and denied feedback to the live cycle pad.</summary>
	public static void ApplyLiveOverlay(
		AirlockControlBase effective,
		GameObject headerRow,
		TextMeshProUGUI headerTitle,
		TextMeshProUGUI headerBadge,
		string customTitle,
		bool isTransit,
		float deniedUntil,
		ref string title,
		ref ScreenVariant variant,
		ref bool interactable,
		ref string stateCaption
	) => AirlockLiveRestrictionHelper.ApplyLiveOverlay(
		effective, headerRow, headerTitle, headerBadge, customTitle, isTransit, deniedUntil,
		ref title, ref variant, ref interactable, ref stateCaption);

	/// <summary>Updates trigger button feedback and (when open) the settings overlay controls.</summary>
	public void Refresh() {
		AirlockSettingsPresenter.RefreshTrigger(_w, Time.unscaledTime < _deniedUntil);
		if (!IsVisible) {
			return;
		}
		AirlockSettingsPresenter.RefreshOverlay(_w, _board, _getEffective());
	}

	/// <summary>Opens the settings panel if the local player has Admin or lock-toggle clearance.</summary>
	internal void OnOpenClicked() {
		AirlockControlBase effective = _getEffective();
		if (effective == null) {
			return;
		}
		if (!AirlockSettingsPresenter.CanToggleLock(effective)) {
			_deniedUntil = Time.unscaledTime + 1.8f;
			AirlockSettingsPresenter.RefreshTrigger(_w, denied: true);
			return;
		}
		_w.Root?.transform.SetAsLastSibling();
		_w.Root?.SetActive(true);
		Refresh();
		_onChanged?.Invoke();
	}

	/// <summary>Steps the airlock operational lock mode by <paramref name="delta"/> when allowed.</summary>
	internal void StepMode(int delta) {
		if (!AirlockSettingsPresenter.TryStepMode(_getEffective(), delta)) {
			return;
		}
		Refresh();
		_onChanged?.Invoke();
	}

	/// <summary>Steps the crew alert physiology preset by <paramref name="delta"/> when the board is not enslaved.</summary>
	internal void StepAlerts(int delta) {
		if (!AirlockSettingsPresenter.TryStepAlerts(_board, delta)) {
			return;
		}
		Refresh();
		_onChanged?.Invoke();
	}

	/// <summary>Opens the diegetic in-world access-code editor for this airlock console when the player is an admin.</summary>
	internal void OpenAccessEditor() {
		if (!AirlockSettingsPresenter.CanOpenAccessEditor(_getEffective()) || _codeSubView == null) {
			return;
		}
		_codeSubView.Open();
	}

	/// <summary>Steps the lock clearance requirement by <paramref name="delta"/> when an external admin system is active.</summary>
	internal void StepClearance(int delta) {
		if (!AirlockSettingsPresenter.TryStepClearance(_getEffective(), delta)) {
			return;
		}
		Refresh();
		_onChanged?.Invoke();
	}
}

/// <summary>State queries, mutations, and widget formatting for <see cref="AirlockPermissionsPanel"/>.</summary>
internal static class AirlockSettingsPresenter {
	/// <summary>Updates the settings cog trigger button and transient access-denied highlight.</summary>
	public static void RefreshTrigger(AirlockSettingsWidgets w, bool denied) {
		if (w.TriggerButton == null) {
			return;
		}
		DoorIconKind kind = denied ? DoorIconKind.Forbidden : DoorIconKind.Permissions;
		ScreenVariant variant = denied ? ScreenVariant.Danger : ScreenVariant.Neutral;
		DoorIconRowFactory.SetIconButtonState(w.TriggerButton, w.TriggerIcon, kind, variant, interactable: true);
	}

	/// <summary>Refreshes all settings overlay sections for <paramref name="effective"/>.</summary>
	public static void RefreshOverlay(AirlockSettingsWidgets w, AirlockControlBase board, AirlockControlBase effective) {
		if (effective == null) {
			return;
		}
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		Human actor = InventoryManager.ParentHuman;
		bool canAdmin = DiegeticAccessApi.CanAdminister(effective, actor);
		bool canToggleLock = canAdmin || DiegeticAccessApi.CanUseLock(effective, actor, perms.LockClearance);

		w.ModeStepper.SetState(
			DoorPermissionsFormatting.FormatAirlockLockMode(perms.LockMode),
			ResolveModeColor(perms.LockMode),
			canToggleLock
		);

		AirlockCrewPreset preset = AirlockCrewPresets.Get(effective.ReferenceId);
		bool canEditAlerts = board != null && board.MasterMotherboard == null;
		w.AlertsStepper.SetState(
			ControlBoardFormatting.FormatCrewPresetName(preset).ToUpperInvariant(),
			preset == AirlockCrewPreset.Off ? ScreenTheme.TextMuted : ScreenTheme.TextPrimary,
			canEditAlerts
		);

		RefreshAdminSections(w, effective, perms, canAdmin);
	}

	/// <summary>Returns whether the local player has Admin or lock-toggle clearance on <paramref name="effective"/>.</summary>
	public static bool CanToggleLock(AirlockControlBase effective) {
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		Human actor = InventoryManager.ParentHuman;
		return DiegeticAccessApi.CanAdminister(effective, actor)
			|| DiegeticAccessApi.CanUseLock(effective, actor, perms.LockClearance);
	}

	/// <summary>Steps the airlock operational lock mode by <paramref name="delta"/> when allowed.</summary>
	public static bool TryStepMode(AirlockControlBase effective, int delta) {
		if (effective == null || !CanToggleLock(effective)) {
			return false;
		}
		AirlockPermissionSettings current = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		DoorPermissionsStore.SetAirlock(effective.ReferenceId, current.WithLockModeStep(delta));
		return true;
	}

	/// <summary>Steps the crew alert physiology preset by <paramref name="delta"/> when the board is not enslaved.</summary>
	public static bool TryStepAlerts(AirlockControlBase board, int delta) {
		if (board == null || board.MasterMotherboard != null) {
			return false;
		}
		AirlockCrewPresets.Step(board, delta);
		return true;
	}

	/// <summary>Returns whether the local player can open the diegetic access-code editor.</summary>
	public static bool CanOpenAccessEditor(AirlockControlBase effective) =>
		effective != null
		&& DiegeticAccessApi.HasMaskEditor
		&& DiegeticAccessApi.CanAdminister(effective, InventoryManager.ParentHuman);

	/// <summary>Steps the lock clearance requirement by <paramref name="delta"/> when an external admin system is active.</summary>
	public static bool TryStepClearance(AirlockControlBase effective, int delta) {
		if (effective == null || !DiegeticAccessApi.HasAdminSystem
			|| !DiegeticAccessApi.CanAdminister(effective, InventoryManager.ParentHuman)) {
			return false;
		}
		AirlockPermissionSettings current = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		DoorPermissionsStore.SetAirlock(effective.ReferenceId, current.WithClearanceStep(delta));
		return true;
	}

	private static void RefreshAdminSections(
		AirlockSettingsWidgets w,
		AirlockControlBase effective,
		AirlockPermissionSettings perms,
		bool canAdmin
	) {
		bool hasAdmin = DiegeticAccessApi.HasAdminSystem;
		w.ClearanceSection.SetActive(hasAdmin);
		if (hasAdmin) {
			w.ClearanceStepper.SetState(
				DoorPermissionsFormatting.FormatClearance(perms.LockClearance),
				ScreenTheme.TextPrimary,
				canAdmin
			);
		}

		bool hasEditor = DiegeticAccessApi.HasMaskEditor;
		w.SecuritySection.SetActive(hasEditor);
		if (hasEditor) {
			string summary = DiegeticAccessApi.DescribeAccessSummary(effective);
			bool hasLock = DiegeticAccessApi.HasAdminLock(effective);
			string label = hasLock && !string.IsNullOrEmpty(summary) ? summary : "ACCESS";
			w.AccessNavBtn.SetState(label, ScreenVariant.Neutral, canAdmin);
		}
	}

	private static Color ResolveModeColor(AirlockLockMode mode) => mode switch {
		AirlockLockMode.OutOfService => ScreenTheme.VariantDanger,
		AirlockLockMode.Restricted => ScreenTheme.VariantAccent,
		AirlockLockMode.Open => ScreenTheme.TextPrimary,
		_ => ScreenTheme.VariantWarning
	};
}

/// <summary>Builds the config-screen UI hierarchy for <see cref="AirlockPermissionsPanel"/>.</summary>
internal static class AirlockPermissionsPanelBuilder {
	/// <summary>Constructs the config-toolbar cog button and full-bleed settings overlay inside <paramref name="configRoot"/>.</summary>
	public static AirlockPermissionsPanel CreateInConfig(
		RectTransform extrasContainer,
		RectTransform configRoot,
		AirlockControlBase board,
		Func<AirlockControlBase> getEffective,
		bool compactTrigger,
		Action onChanged
	) {
		AirlockPermissionsPanel panel = null;
		float triggerWidth = compactTrigger ? 34f : -1f;
		var (triggerBtn, triggerIcon) = DoorIconRowFactory.CreateCompactIconButton(
			extrasContainer, "Btn_Settings", DoorIconKind.Permissions, () => panel.OnOpenClicked(),
			ScreenVariant.Neutral, width: triggerWidth, height: 32f);

		AirlockSettingsWidgets widgets = BuildOverlayWidgets(configRoot, triggerBtn, triggerIcon, () => panel, onChanged);
		DoorAccessCodeSubView codeSubView = new(configRoot, getEffective, () => panel.Refresh(), onChanged, fullOverlay: true);
		widgets.Root.SetActive(false);

		panel = new AirlockPermissionsPanel(widgets, codeSubView, board, getEffective, onChanged);
		return panel;
	}

	private static AirlockSettingsWidgets BuildOverlayWidgets(
		RectTransform configRoot,
		Button triggerBtn,
		DoorIconGraphic triggerIcon,
		Func<AirlockPermissionsPanel> getPanel,
		Action onChanged
	) {
		GameObject root = DoorUiFactory.CreateFullOverlay(configRoot, "AirlockPermsOverlay", spacing: 6f);
		DoorUiFactory.CreateDoorHeader(root.transform, "SETTINGS");

		GameObject modeSection = DoorSettingsWidgets.CreateSection(root.transform, "ModeSection", "MODE");
		DoorStepperRow modeStepper = DoorSettingsNavBuilder.CreateStepperRow(
			modeSection.transform, "ModeStepper", () => getPanel().StepMode(-1), () => getPanel().StepMode(1));

		GameObject alertsSection = DoorSettingsWidgets.CreateSection(root.transform, "AlertsSection", "ALERTS");
		DoorStepperRow alertsStepper = DoorSettingsNavBuilder.CreateStepperRow(
			alertsSection.transform, "AlertsStepper", () => getPanel().StepAlerts(-1), () => getPanel().StepAlerts(1));

		GameObject clearanceSection = DoorSettingsWidgets.CreateSection(root.transform, "ClearanceSection", "WHO CAN LOCK");
		DoorStepperRow clearanceStepper = DoorSettingsNavBuilder.CreateStepperRow(
			clearanceSection.transform, "ClearanceStepper", () => getPanel().StepClearance(-1), () => getPanel().StepClearance(1));

		GameObject securitySection = DoorSettingsWidgets.CreateSection(root.transform, "SecuritySection", "SECURITY");
		DoorNavButton accessNavBtn = DoorSettingsNavBuilder.CreateNavButton(
			securitySection.transform, "ACCESS", () => getPanel().OpenAccessEditor());

		AddOverlayFooter(root.transform, () => CloseOverlay(getPanel(), onChanged));
		return new AirlockSettingsWidgets(
			root, triggerBtn, triggerIcon, modeStepper, alertsStepper, clearanceSection, clearanceStepper, securitySection, accessNavBtn);
	}

	private static void CloseOverlay(AirlockPermissionsPanel panel, Action onChanged) {
		panel?.Close();
		onChanged?.Invoke();
	}

	private static void AddOverlayFooter(Transform root, Action onBack) {
		GameObject spacer = UiPrimitives.CreateChild(root, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		ScreenLayoutBuilder.SetFlexibleLayout(spacer.GetComponent<LayoutElement>(), 1f, 1f);
		ScreenButtonBuilder.Create(root, "BACK", onBack, height: 38f, variant: ScreenVariant.Neutral);
	}
}

/// <summary>Live console header restriction badge and icon helper for <see cref="AirlockBoardAdapterBase"/>.</summary>
internal static class AirlockLiveRestrictionHelper {
	/// <summary>Inserts a prohibition status icon into the airlock header bar ahead of the mode badge.</summary>
	public static void AttachHeaderStatusIcon(Transform headerRow, int beforeBadgeIndex) {
		GameObject iconGo = UiPrimitives.CreateChild(headerRow, "RestrictionIcon", typeof(RectTransform), typeof(DoorIconGraphic), typeof(LayoutElement));
		iconGo.transform.SetSiblingIndex(beforeBadgeIndex);
		UiPrimitives.SetFixedSize(iconGo.GetComponent<LayoutElement>(), width: 18f, height: 18f);
		DoorIconGraphic icon = iconGo.GetComponent<DoorIconGraphic>();
		icon.Kind = DoorIconKind.Forbidden;
		icon.raycastTarget = false;
		iconGo.SetActive(false);
	}

	/// <summary>Applies airlock lock-mode badges, header icons, and denied feedback to the live cycle pad.</summary>
	public static void ApplyLiveOverlay(
		AirlockControlBase effective,
		GameObject headerRow,
		TextMeshProUGUI headerTitle,
		TextMeshProUGUI headerBadge,
		string customTitle,
		bool isTransit,
		float deniedUntil,
		ref string title,
		ref ScreenVariant variant,
		ref bool interactable,
		ref string stateCaption
	) {
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		bool hasRestriction = perms.LockMode != AirlockLockMode.Open;
		bool showHeader = !string.IsNullOrEmpty(customTitle) || hasRestriction;
		headerRow.SetActive(showHeader);
		if (showHeader) {
			headerTitle.text = string.IsNullOrEmpty(customTitle) ? "AIRLOCK" : customTitle;
			Color badgeColor = perms.LockMode switch {
				AirlockLockMode.OutOfService => ScreenTheme.VariantDanger,
				AirlockLockMode.Restricted => ScreenTheme.VariantAccent,
				_ => ScreenTheme.VariantWarning
			};
			headerBadge.text = hasRestriction ? DoorPermissionsFormatting.FormatAirlockLockMode(perms.LockMode) : string.Empty;
			headerBadge.color = badgeColor;
			Transform iconTf = headerRow.transform.Find("RestrictionIcon");
			UpdateHeaderIcon(iconTf != null ? iconTf.GetComponent<DoorIconGraphic>() : null, perms.LockMode, badgeColor);
		}

		if (Time.unscaledTime < deniedUntil) {
			title = "DENIED";
			variant = ScreenVariant.Danger;
			interactable = true;
			return;
		}
		if (!isTransit && perms.IsCycleBlockedFromConsole()) {
			title = DoorPermissionsFormatting.FormatAirlockLockMode(perms.LockMode);
			variant = ScreenVariant.Danger;
			interactable = false;
			stateCaption = "LOCKED";
		}
	}

	private static void UpdateHeaderIcon(DoorIconGraphic icon, AirlockLockMode mode, Color color) {
		if (icon == null) {
			return;
		}
		bool show = mode != AirlockLockMode.Open;
		if (icon.gameObject.activeSelf != show) {
			icon.gameObject.SetActive(show);
		}
		if (show) {
			icon.Kind = mode switch {
				AirlockLockMode.OutOfService => DoorIconKind.Override,
				AirlockLockMode.Restricted => DoorIconKind.Locked,
				_ => DoorIconKind.Forbidden
			};
			icon.color = color;
		}
	}
}
