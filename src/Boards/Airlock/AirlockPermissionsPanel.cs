// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Doors;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// In-world permissions sub-view and config-toolbar trigger button mounted inside
/// <see cref="AirlockBoardAdapterBase"/> configuration screens (<c>Screens[1]</c>).
/// </summary>
internal sealed class AirlockPermissionsPanel {
	private readonly GameObject _root;
	private readonly Button _triggerButton;
	private readonly Button _normalBtn;
	private readonly Button _restrictedBtn;
	private readonly Button _oosBtn;
	private readonly Button _exitOnlyBtn;
	private readonly Button _entryOnlyBtn;
	private readonly Button _accessBtn;
	private readonly Button _clearanceBtn;
	private readonly DoorAccessCodeSubView _codeSubView;
	private readonly Func<AirlockControlBase> _getEffective;
	private readonly Action _onChanged;
	private float _deniedUntil;
	private string _deniedLabel;

	/// <summary>Initialises the permissions panel with its pre-built UI controls and board callbacks.</summary>
	internal AirlockPermissionsPanel(
		GameObject root,
		Button triggerButton,
		Button normalBtn,
		Button restrictedBtn,
		Button oosBtn,
		Button exitOnlyBtn,
		Button entryOnlyBtn,
		Button accessBtn,
		Button clearanceBtn,
		DoorAccessCodeSubView codeSubView,
		Func<AirlockControlBase> getEffective,
		Action onChanged
	) {
		_root = root;
		_triggerButton = triggerButton;
		_normalBtn = normalBtn;
		_restrictedBtn = restrictedBtn;
		_oosBtn = oosBtn;
		_exitOnlyBtn = exitOnlyBtn;
		_entryOnlyBtn = entryOnlyBtn;
		_accessBtn = accessBtn;
		_clearanceBtn = clearanceBtn;
		_codeSubView = codeSubView;
		_getEffective = getEffective;
		_onChanged = onChanged;
	}

	/// <summary><c>true</c> while this in-world permissions panel is currently visible.</summary>
	public bool IsVisible => _root != null && _root.activeSelf;

	/// <summary>Closes the permissions sub-view and any nested diegetic access-code editor.</summary>
	public void Close() {
		_codeSubView?.SetActive(false);
		_root?.SetActive(false);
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

	/// <summary>Builds the config-toolbar trigger button and full-panel permissions overlay inside the config screen.</summary>
	public static AirlockPermissionsPanel CreateInConfig(
		RectTransform extrasContainer,
		RectTransform configRoot,
		AirlockControlBase board,
		bool compactTrigger,
		Action onChanged
	) => AirlockPermissionsPanelBuilder.CreateInConfig(
		extrasContainer,
		configRoot,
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

	/// <summary>Updates trigger button feedback and (when open) the permissions overlay buttons.</summary>
	public void Refresh() {
		RefreshTriggerButton();
		if (!IsVisible) {
			return;
		}
		AirlockControlBase effective = _getEffective();
		if (effective == null) {
			return;
		}
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		Human actor = InventoryManager.ParentHuman;
		bool canAdmin = DiegeticAccessApi.CanAdminister(effective, actor);
		bool canToggleLock = canAdmin || DiegeticAccessApi.CanUseLock(effective, actor, perms.LockClearance);

		UpdateModeButton(_normalBtn, perms.LockMode == AirlockLockMode.Open, ScreenVariant.Light, canToggleLock);
		UpdateModeButton(_restrictedBtn, perms.LockMode == AirlockLockMode.Restricted, ScreenVariant.Accent, canToggleLock);
		UpdateModeButton(_exitOnlyBtn, perms.LockMode == AirlockLockMode.InteriorOnly, ScreenVariant.Warning, canToggleLock);
		UpdateModeButton(_entryOnlyBtn, perms.LockMode == AirlockLockMode.ExteriorOnly, ScreenVariant.Warning, canToggleLock);
		UpdateModeButton(_oosBtn, perms.LockMode == AirlockLockMode.OutOfService, ScreenVariant.Danger, canToggleLock);

		bool hasEditor = DiegeticAccessApi.HasMaskEditor;
		_accessBtn.gameObject.SetActive(hasEditor);
		if (hasEditor) {
			_accessBtn.interactable = canAdmin;
			string summary = DiegeticAccessApi.DescribeAccessSummary(effective);
			bool hasLock = DiegeticAccessApi.HasAdminLock(effective);
			string label = hasLock && !string.IsNullOrEmpty(summary) ? "ACCESS: " + summary : "ACCESS";
			ScreenButtonBuilder.SetLabel(_accessBtn, label);
			ScreenButtonBuilder.SetVariant(_accessBtn, ScreenVariant.Neutral);
		}

		bool hasAdmin = DiegeticAccessApi.HasAdminSystem;
		_clearanceBtn.gameObject.SetActive(hasAdmin);
		if (hasAdmin) {
			_clearanceBtn.interactable = canAdmin;
			ScreenButtonBuilder.SetLabel(_clearanceBtn, "LOCK: " + DoorPermissionsFormatting.FormatClearance(perms.LockClearance));
			ScreenButtonBuilder.SetVariant(_clearanceBtn, ScreenVariant.Neutral);
		}
	}

	/// <summary>Opens the permissions panel if the local player has Admin or lock-toggle clearance.</summary>
	internal void OnOpenClicked() {
		AirlockControlBase effective = _getEffective();
		if (effective == null) {
			return;
		}
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		Human actor = InventoryManager.ParentHuman;
		bool allowed = DiegeticAccessApi.CanAdminister(effective, actor)
			|| DiegeticAccessApi.CanUseLock(effective, actor, perms.LockClearance);
		if (!allowed) {
			_deniedLabel = perms.LockClearance == DoorLockClearance.AdminOnly ? "ADMIN ONLY" : "DENIED";
			_deniedUntil = Time.unscaledTime + 1.8f;
			RefreshTriggerButton();
			return;
		}
		_root?.transform.SetAsLastSibling();
		_root?.SetActive(true);
		Refresh();
		_onChanged?.Invoke();
	}

	/// <summary>Updates the airlock operational lock mode when the local player has lock-toggle clearance.</summary>
	internal void SetMode(AirlockLockMode mode) {
		AirlockControlBase effective = _getEffective();
		if (effective == null) {
			return;
		}
		AirlockPermissionSettings current = DoorPermissionsStore.GetAirlock(effective.ReferenceId);
		Human actor = InventoryManager.ParentHuman;
		if (!DiegeticAccessApi.CanAdminister(effective, actor)
			&& !DiegeticAccessApi.CanUseLock(effective, actor, current.LockClearance)) {
			return;
		}
		DoorPermissionsStore.SetAirlock(effective.ReferenceId, current.WithLockMode(mode));
		Refresh();
		_onChanged?.Invoke();
	}

	/// <summary>Opens the diegetic in-world access-code editor for this airlock console when the player is an admin.</summary>
	internal void OpenAccessEditor() {
		AirlockControlBase effective = _getEffective();
		if (effective == null || !DiegeticAccessApi.HasMaskEditor || _codeSubView == null) {
			return;
		}
		if (!DiegeticAccessApi.CanAdminister(effective, InventoryManager.ParentHuman)) {
			return;
		}
		_codeSubView.Open();
	}

	/// <summary>Cycles the lock clearance requirement when an external admin system is active and the player is an admin.</summary>
	internal void CycleClearance() {
		AirlockControlBase effective = _getEffective();
		if (effective == null || !DiegeticAccessApi.HasAdminSystem) {
			return;
		}
		if (!DiegeticAccessApi.CanAdminister(effective, InventoryManager.ParentHuman)) {
			return;
		}
		DoorPermissionsStore.SetAirlock(effective.ReferenceId, DoorPermissionsStore.GetAirlock(effective.ReferenceId).WithNextClearance());
		Refresh();
		_onChanged?.Invoke();
	}

	/// <summary>Applies active variant and interactable state to a lock-mode selector button.</summary>
	private static void UpdateModeButton(Button btn, bool isSelected, ScreenVariant activeVariant, bool interactable) {
		btn.interactable = interactable;
		ScreenButtonBuilder.SetVariant(btn, isSelected ? activeVariant : ScreenVariant.Neutral);
	}

	/// <summary>Refreshes the config-toolbar trigger button label and transient access-denied highlight.</summary>
	private void RefreshTriggerButton() {
		if (_triggerButton == null) {
			return;
		}
		bool denied = Time.unscaledTime < _deniedUntil;
		string label = denied ? (_deniedLabel ?? "ADMIN ONLY") : "PERMS";
		ScreenButtonBuilder.SetLabel(_triggerButton, label);
		ScreenButtonBuilder.SetVariant(_triggerButton, denied ? ScreenVariant.Danger : ScreenVariant.Neutral);
	}
}

/// <summary>Builds the config-screen UI hierarchy for <see cref="AirlockPermissionsPanel"/>.</summary>
internal static class AirlockPermissionsPanelBuilder {
	/// <summary>Constructs the config-toolbar trigger button and full-bleed permissions overlay inside <paramref name="configRoot"/>.</summary>
	public static AirlockPermissionsPanel CreateInConfig(
		RectTransform extrasContainer,
		RectTransform configRoot,
		Func<AirlockControlBase> getEffective,
		bool compactTrigger,
		Action onChanged
	) {
		AirlockPermissionsPanel panel = null;
		float triggerWidth = compactTrigger ? 84f : 112f;
		Button triggerBtn = ScreenButtonBuilder.Create(
			extrasContainer, "PERMS", () => panel?.OnOpenClicked(),
			height: 32f, width: triggerWidth, variant: ScreenVariant.Neutral);

		GameObject root = CreateOverlayRoot(configRoot);
		var (normalBtn, restrictedBtn, exitBtn, entryBtn, oosBtn) = CreateModeButtons(root.transform, mode => panel?.SetMode(mode));
		Button accessBtn = ScreenButtonBuilder.Create(root.transform, "ACCESS", () => panel?.OpenAccessEditor(), height: 30f);
		Button clearanceBtn = ScreenButtonBuilder.Create(root.transform, "LOCK: PUBLIC", () => panel?.CycleClearance(), height: 30f);
		AddOverlayFooter(root.transform, () => CloseOverlay(panel, onChanged));

		DoorAccessCodeSubView codeSubView = new(configRoot, () => getEffective(), () => panel?.Refresh(), onChanged, fullOverlay: true);
		root.SetActive(false);
		panel = new AirlockPermissionsPanel(
			root, triggerBtn, normalBtn, restrictedBtn, oosBtn, exitBtn, entryBtn, accessBtn, clearanceBtn, codeSubView, getEffective, onChanged);
		return panel;
	}

	private static (Button Normal, Button Restricted, Button Exit, Button Entry, Button Oos) CreateModeButtons(
		Transform root,
		Action<AirlockLockMode> setMode
	) => (
		ScreenButtonBuilder.Create(root, "NORMAL", () => setMode(AirlockLockMode.Open), height: 30f),
		ScreenButtonBuilder.Create(root, "RESTRICTED", () => setMode(AirlockLockMode.Restricted), height: 30f),
		ScreenButtonBuilder.Create(root, "EXIT ONLY", () => setMode(AirlockLockMode.InteriorOnly), height: 30f),
		ScreenButtonBuilder.Create(root, "ENTRY ONLY", () => setMode(AirlockLockMode.ExteriorOnly), height: 30f),
		ScreenButtonBuilder.Create(root, "OUT OF SERVICE", () => setMode(AirlockLockMode.OutOfService), height: 30f)
	);

	private static void CloseOverlay(AirlockPermissionsPanel panel, Action onChanged) {
		panel?.Close();
		onChanged?.Invoke();
	}

	private static GameObject CreateOverlayRoot(RectTransform configRoot) {
		GameObject root = DoorUiFactory.CreateFullOverlay(configRoot, "AirlockPermsOverlay", spacing: 6f);
		TextMeshProUGUI title = UiPrimitives.CreateLabel(root.transform, "PERMISSIONS", 16f, ScreenTheme.TextPrimary, FontStyles.Bold);
		title.alignment = TextAlignmentOptions.Center;
		title.raycastTarget = false;
		UiPrimitives.SetFixedHeight(title.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 1f);
		return root;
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
