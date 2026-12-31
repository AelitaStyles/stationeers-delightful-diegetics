// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Boards;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DelightfulDiegetics.Airlocks;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Unified portrait airlock control page shown exclusively on doors governed by an airlock controller.
/// </summary>
internal sealed class DoorAirlockSubView {
	private readonly Door _door;
	private readonly int _sideIndex;
	private readonly bool _isBackLabelSide;
	private readonly Action _onStateChanged;
	private readonly Action<string> _showFeedback;

	private readonly GameObject _root;
	private readonly TextMeshProUGUI _header;
	private readonly TextMeshProUGUI _stateLabel;
	private readonly TextMeshProUGUI _pressureText;
	private readonly ScreenGauge _gauge;
	private readonly GameObject _hazardBox;
	private readonly TextMeshProUGUI _hazardLabel;
	private readonly Button _cycleBtn;
	private readonly Button _auxBtn;
	private readonly DoorIconGraphic _auxIcon;
	private readonly Button _permsBtn;
	private readonly DoorIconGraphic _permsIcon;
	private readonly TextMeshProUGUI _footer;

	private bool _auxActsAsOverride;

	/// <summary>Constructs the portrait airlock control sub-view inside <paramref name="parent"/>.</summary>
	public DoorAirlockSubView(
		RectTransform parent,
		Door door,
		int sideIndex,
		bool isBackLabelSide,
		Action onOpenPerms,
		Action onStateChanged,
		Action<string> showFeedback
	) {
		_door = door;
		_sideIndex = sideIndex;
		_isBackLabelSide = isBackLabelSide;
		_onStateChanged = onStateChanged;
		_showFeedback = showFeedback;

		_root = DoorUiFactory.CreatePageRoot(parent, "DoorAirlockPage", spacing: 8f);
		_header = DoorUiFactory.CreateDoorHeader(_root.transform, "AIRLOCK");
		(_stateLabel, _pressureText, _gauge) = DoorUiFactory.CreateCompactPressureWell(_root.transform);
		(_hazardBox, _hazardLabel) = DoorUiFactory.CreateHazardStrip(_root.transform);

		_cycleBtn = DoorButtonFactory.CreatePrimaryActionPad(
			_root.transform, "CYCLE", OnCycleClicked, ScreenVariant.Light);

		GameObject iconRow = DoorIconRowFactory.CreateIconRow(_root.transform, height: 70f);
		(_auxBtn, _auxIcon) = DoorIconRowFactory.CreateIconButton(
			iconRow.transform, "Btn_AirlockAux", DoorIconKind.Unlocked, OnAuxClicked, ScreenVariant.Neutral);
		(_permsBtn, _permsIcon) = DoorIconRowFactory.CreateIconButton(
			iconRow.transform, "Btn_Perms", DoorIconKind.Permissions, onOpenPerms, ScreenVariant.Neutral);

		_footer = DoorUiFactory.CreateFooterStrip(_root.transform, string.Empty);
		_footer.gameObject.SetActive(false);
		_root.SetActive(false);
	}

	/// <summary>Shows or hides the airlock sub-view root.</summary>
	public void SetActive(bool active) => _root.SetActive(active);

	/// <summary>Refreshes chamber telemetry, hazard alerts, and cycle/icon buttons from live airlock state.</summary>
	public void Refresh(IDiegeticAirlockController airlock, bool isExteriorDoor, bool hasPower, string feedback) {
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(airlock.ControllerId);
		AirlockChamberSnapshot snap = airlock.SampleChamber();

		UpdateHeader(hasPower);
		_stateLabel.text = airlock.StateCaption;
		_stateLabel.color = airlock.IsInTransit ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
		_pressureText.text = snap.HasSensors ? snap.FormattedPressure : "-";
		_gauge.SetValue(snap.GaugeFill);
		_gauge.SetVariant(snap.GaugeVariant);
		UpdateHazard(snap.HazardText);
		UpdatePrimaryButton(airlock, perms, isExteriorDoor, hasPower, feedback);
		UpdateIconRow(airlock, perms, hasPower);
		UpdateFooter(airlock, perms, hasPower);
	}

	/// <summary>Handles clicks on the primary cycle or safe-cancel button.</summary>
	private void OnCycleClicked() {
		if (DoorScreenActions.TryCycleAirlock(_door, _sideIndex, out string denied)) {
			_onStateChanged?.Invoke();
		} else if (!string.IsNullOrEmpty(denied)) {
			_showFeedback(denied);
		}
	}

	/// <summary>Handles clicks on the left icon button (Emergency Override while in transit, Lock Mode while idle).</summary>
	private void OnAuxClicked() {
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(_door, out _);
		if (airlock == null) {
			return;
		}
		if (_auxActsAsOverride) {
			if (airlock.IsInTransit) {
				airlock.TriggerEmergencyOverride();
				_onStateChanged?.Invoke();
			}
			return;
		}
		if (DoorScreenActions.TryToggleAirlockDoorLock(_door, airlock, out string denied)) {
			_onStateChanged?.Invoke();
		} else if (!string.IsNullOrEmpty(denied)) {
			_showFeedback(denied);
		}
	}

	/// <summary>Updates the top door title.</summary>
	private void UpdateHeader(bool hasPower) {
		_header.text = DoorUiFactory.ResolveSideTitle(_door, _isBackLabelSide, "AIRLOCK");
		_header.color = hasPower ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	/// <summary>Shows or hides the hazard strip with the current chamber alert text.</summary>
	private void UpdateHazard(string hazardText) {
		bool showHazard = !string.IsNullOrEmpty(hazardText);
		_hazardBox.SetActive(showHazard);
		if (showHazard) {
			_hazardLabel.text = hazardText;
		}
	}

	/// <summary>Updates the primary cycle/cancel action pad state, flashing denied feedback when active.</summary>
	private void UpdatePrimaryButton(
		IDiegeticAirlockController airlock,
		AirlockPermissionSettings perms,
		bool isExteriorDoor,
		bool hasPower,
		string feedback
	) {
		if (!string.IsNullOrEmpty(feedback)) {
			_cycleBtn.interactable = true;
			DoorButtonFactory.SetPrimaryActionPadState(_cycleBtn, ScreenVariant.Danger, feedback, DoorIconKind.Forbidden);
			return;
		}
		DoorPrimaryPadState state = DoorScreenActions.DescribeAirlockPrimaryPad(
			_door, _sideIndex, airlock, perms, isExteriorDoor, hasPower);
		_cycleBtn.interactable = state.Interactable;
		DoorButtonFactory.SetPrimaryActionPadState(_cycleBtn, state);
	}

	/// <summary>Updates the horizontal icon row (Lock Mode or Emergency Override + Permissions).</summary>
	private void UpdateIconRow(IDiegeticAirlockController airlock, AirlockPermissionSettings perms, bool hasPower) {
		bool showOverride = hasPower && airlock.IsInTransit && DiegeticsConfig.IsSafeAirlockCancelEnabled;
		_auxActsAsOverride = showOverride;

		if (showOverride) {
			DoorIconRowFactory.SetIconButtonState(_auxBtn, _auxIcon, DoorIconKind.Override, ScreenVariant.Danger, interactable: true);
		} else {
			bool lockedShut = perms.LockMode == AirlockLockMode.OutOfService && !_door.IsOpen;
			DoorIconKind lockKind = lockedShut ? DoorIconKind.Locked : DoorIconKind.Unlocked;
			ScreenVariant lockVariant = ResolveLockButtonVariant(perms.LockMode, _door.IsOpen);
			DoorIconRowFactory.SetIconButtonState(_auxBtn, _auxIcon, lockKind, lockVariant, hasPower && !airlock.IsInTransit);
		}

		DoorIconRowFactory.SetIconButtonState(_permsBtn, _permsIcon, DoorIconKind.Permissions, ScreenVariant.Neutral, hasPower);
	}

	private void UpdateFooter(IDiegeticAirlockController airlock, AirlockPermissionSettings perms, bool hasPower) {
		bool showModeFooter = hasPower
			&& !airlock.IsInTransit
			&& perms.LockMode is AirlockLockMode.InteriorOnly or AirlockLockMode.ExteriorOnly or AirlockLockMode.Restricted;
		_footer.gameObject.SetActive(showModeFooter);
		if (showModeFooter) {
			_footer.text = DoorPermissionsFormatting.FormatAirlockLockMode(perms.LockMode);
			_footer.color = perms.LockMode == AirlockLockMode.Restricted
				? ScreenTheme.VariantAccent
				: ScreenTheme.VariantWarning;
		}
	}

	private static ScreenVariant ResolveLockButtonVariant(AirlockLockMode mode, bool isDoorOpen) {
		if (mode == AirlockLockMode.OutOfService) {
			return isDoorOpen ? ScreenVariant.Warning : ScreenVariant.Danger;
		}
		return ScreenVariant.Neutral;
	}
}
