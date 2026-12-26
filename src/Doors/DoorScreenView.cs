// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DelightfulDiegetics.Airlocks;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Portrait WorldSpace door display switching cleanly between standalone controls,
/// <see cref="DoorAirlockSubView"/>, and <see cref="DoorPermissionsSubView"/>.
/// </summary>
internal sealed class DoorScreenView {
	private readonly Door _door;
	private readonly int _sideIndex;
	private readonly bool _isBackLabelSide;
	private readonly Action _onStateChanged;

	private readonly GameObject _normalPage;
	private readonly TextMeshProUGUI _normalHeader;
	private readonly Button _openCloseBtn;
	private readonly Button _lockBtn;
	private readonly DoorIconGraphic _lockIcon;
	private readonly Button _normalPermsBtn;
	private readonly DoorIconGraphic _normalPermsIcon;

	private readonly DoorAirlockSubView _airlockSubView;
	private readonly DoorPermissionsSubView _permsSubView;

	private bool _showingPerms;
	private float _feedbackUntil;
	private string _feedbackMessage;

	/// <summary>Constructs a portrait door display view inside <paramref name="content"/>.</summary>
	public DoorScreenView(
		RectTransform content,
		Door door,
		int sideIndex,
		bool isBackLabelSide,
		Action onStateChanged
	) {
		_door = door;
		_sideIndex = sideIndex;
		_isBackLabelSide = isBackLabelSide;
		_onStateChanged = onStateChanged;

		_normalPage = DoorUiFactory.CreatePageRoot(content, "DoorNormalPage", spacing: 8f);
		_normalHeader = DoorUiFactory.CreateDoorHeader(_normalPage.transform, "DOOR");
		_openCloseBtn = DoorButtonFactory.CreatePrimaryActionPad(
			_normalPage.transform, "OPEN", OnOpenCloseClicked, ScreenVariant.Light);

		GameObject iconRow = DoorIconRowFactory.CreateIconRow(_normalPage.transform, height: 74f);
		(_lockBtn, _lockIcon) = DoorIconRowFactory.CreateIconButton(
			iconRow.transform, "Btn_Lock", DoorIconKind.Unlocked, OnLockClicked, ScreenVariant.Neutral);
		(_normalPermsBtn, _normalPermsIcon) = DoorIconRowFactory.CreateIconButton(
			iconRow.transform, "Btn_Perms", DoorIconKind.Permissions, OnOpenPermsClicked, ScreenVariant.Neutral);

		_normalPage.SetActive(false);

		_airlockSubView = new DoorAirlockSubView(content, door, sideIndex, isBackLabelSide, OnOpenPermsClicked, onStateChanged, ShowFeedback);
		_permsSubView = new DoorPermissionsSubView(content, door, sideIndex, OnClosePermsClicked, onStateChanged);
	}

	/// <summary>Returns <c>true</c> while the in-world permissions sub-view is open.</summary>
	public bool IsShowingPermissions => _showingPerms;

	/// <summary>Closes the permissions sub-view (e.g. when the player walks away).</summary>
	public void ClosePermissions() => _showingPerms = false;

	/// <summary>Refreshes the active page and button states from live door and airlock state.</summary>
	public void Refresh() {
		if (!ThingLifetime.IsAlive(_door)) {
			return;
		}

		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(_door, out bool isExteriorDoor);
		bool hasPower = HasEffectivePower(airlock);
		if (!hasPower) {
			_showingPerms = false;
		}

		_normalPage.SetActive(!_showingPerms && airlock == null);
		_airlockSubView.SetActive(!_showingPerms && airlock != null);
		_permsSubView.SetActive(_showingPerms);

		string feedback = Time.unscaledTime < _feedbackUntil ? _feedbackMessage : null;
		if (_showingPerms) {
			_permsSubView.Refresh(airlock);
		} else if (airlock != null) {
			_airlockSubView.Refresh(airlock, isExteriorDoor, hasPower, feedback);
		} else {
			RefreshNormalPage(hasPower, feedback);
		}
	}

	/// <summary>Returns whether this door display has power from the door itself or its governing airlock controller.</summary>
	private bool HasEffectivePower(IDiegeticAirlockController airlock) =>
		_door.UnPowered
		|| (_door.Powered && _door.OnOff)
		|| (airlock != null && airlock.IsControllerPowered);

	private void RefreshNormalPage(bool hasPower, string feedback) {
		DoorPermissionSettings perms = DoorPermissionsStore.GetDoor(_door.ReferenceId);
		UpdateNormalHeader(hasPower);
		UpdateNormalOpenButton(perms, hasPower, feedback);
		UpdateNormalIconRow(perms, hasPower);
	}

	/// <summary>Updates the top title bar with this side's door label.</summary>
	private void UpdateNormalHeader(bool hasPower) {
		_normalHeader.text = DoorUiFactory.ResolveSideTitle(_door, _isBackLabelSide, "DOOR");
		_normalHeader.color = hasPower ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	/// <summary>Updates the standalone open/close primary action pad, flashing denied feedback when active.</summary>
	private void UpdateNormalOpenButton(DoorPermissionSettings perms, bool hasPower, string feedback) {
		if (!string.IsNullOrEmpty(feedback)) {
			_openCloseBtn.interactable = true;
			DoorButtonFactory.SetPrimaryActionPadState(_openCloseBtn, ScreenVariant.Danger, feedback, DoorIconKind.Forbidden);
			return;
		}

		// Keep powered locked doors clickable so third-party Door.InteractWith hooks (e.g. custom airlocks)
		// still receive presses on click without polling InteractWith every refresh.
		_openCloseBtn.interactable = hasPower;

		var (title, variant, icon) = DescribeNormalOpenPad(perms, hasPower);
		DoorButtonFactory.SetPrimaryActionPadState(_openCloseBtn, variant, title, icon);
	}

	private (string Title, ScreenVariant Variant, DoorIconKind? Icon) DescribeNormalOpenPad(
		DoorPermissionSettings perms,
		bool hasPower
	) {
		if (!hasPower) {
			return ("OFF", ScreenVariant.Neutral, null);
		}
		if (_door.IsLocked) {
			return ("LOCKED", ScreenVariant.Neutral, DoorIconKind.Locked);
		}
		if (_door.IsOpen) {
			return ("CLOSE", ScreenVariant.Neutral, null);
		}
		if (perms.AccessMode == DoorAccessMode.Restricted) {
			return ("RESTRICTED", ScreenVariant.Accent, DoorIconKind.Locked);
		}
		return ("OPEN", ScreenVariant.Light, null);
	}

	/// <summary>Updates the horizontal icon row (Lock and Permissions) for this door side.</summary>
	private void UpdateNormalIconRow(DoorPermissionSettings perms, bool hasPower) {
		bool sideAllowsLock = perms.CanLockFromSide(_sideIndex);
		bool canToggleLock = hasPower && sideAllowsLock;
		DoorIconKind lockKind = _door.IsLocked ? DoorIconKind.Locked : DoorIconKind.Unlocked;
		ScreenVariant lockVariant = _door.IsLocked ? ScreenVariant.Warning : ScreenVariant.Neutral;

		DoorIconRowFactory.SetIconButtonState(_lockBtn, _lockIcon, lockKind, lockVariant, canToggleLock);
		DoorIconRowFactory.SetIconButtonState(_normalPermsBtn, _normalPermsIcon, DoorIconKind.Permissions, ScreenVariant.Neutral, hasPower);
	}

	private void OnOpenCloseClicked() {
		if (DoorScreenActions.TryToggleOpen(_door, out string denied)) {
			_onStateChanged?.Invoke();
		} else if (!string.IsNullOrEmpty(denied)) {
			ShowFeedback(denied);
		}
	}

	/// <summary>Handles clicks on the standalone door lock/unlock icon button.</summary>
	private void OnLockClicked() {
		if (DoorScreenActions.TryToggleLock(_door, _sideIndex, out string denied)) {
			_onStateChanged?.Invoke();
		} else if (!string.IsNullOrEmpty(denied)) {
			ShowFeedback(denied);
		}
	}

	/// <summary>Opens the permissions sub-view when the local player has sufficient clearance.</summary>
	private void OnOpenPermsClicked() {
		if (!DoorScreenActions.CanOpenPermissions(_door, out string denied)) {
			if (!string.IsNullOrEmpty(denied)) {
				ShowFeedback(denied);
			}
			return;
		}
		_showingPerms = true;
		_onStateChanged?.Invoke();
	}

	/// <summary>Closes the permissions sub-view and requests an immediate refresh.</summary>
	private void OnClosePermsClicked() {
		_showingPerms = false;
		_onStateChanged?.Invoke();
	}

	/// <summary>Shows a brief error message in the door display header.</summary>
	private void ShowFeedback(string message) {
		_feedbackMessage = message;
		_feedbackUntil = Time.unscaledTime + 1.8f;
		_onStateChanged?.Invoke();
	}
}
