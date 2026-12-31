// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Api;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;
using DelightfulDiegetics.Airlocks;

namespace DelightfulDiegetics.Doors;

/// <summary>Built widget references for <see cref="DoorPermissionsSubView"/>.</summary>
internal readonly struct DoorSettingsPageWidgets {
	public readonly GameObject Root;
	public readonly GameObject StandaloneLockSection;
	public readonly Toggle LockThisSideToggle;
	public readonly Toggle LockOtherSideToggle;
	public readonly GameObject PanelSideSection;
	public readonly Button InsideBtn;
	public readonly Button OutsideBtn;
	public readonly GameObject ModeSection;
	public readonly DoorStepperRow ModeStepper;
	public readonly GameObject AutoCloseSection;
	public readonly DoorStepperRow AutoCloseStepper;
	public readonly GameObject ClearanceSection;
	public readonly DoorStepperRow ClearanceStepper;
	public readonly GameObject SecuritySection;
	public readonly DoorNavButton AccessNavBtn;

	public DoorSettingsPageWidgets(
		GameObject root,
		GameObject standaloneLockSection,
		Toggle lockThisSideToggle,
		Toggle lockOtherSideToggle,
		GameObject panelSideSection,
		Button insideBtn,
		Button outsideBtn,
		GameObject modeSection,
		DoorStepperRow modeStepper,
		GameObject autoCloseSection,
		DoorStepperRow autoCloseStepper,
		GameObject clearanceSection,
		DoorStepperRow clearanceStepper,
		GameObject securitySection,
		DoorNavButton accessNavBtn
	) {
		Root = root;
		StandaloneLockSection = standaloneLockSection;
		LockThisSideToggle = lockThisSideToggle;
		LockOtherSideToggle = lockOtherSideToggle;
		PanelSideSection = panelSideSection;
		InsideBtn = insideBtn;
		OutsideBtn = outsideBtn;
		ModeSection = modeSection;
		ModeStepper = modeStepper;
		AutoCloseSection = autoCloseSection;
		AutoCloseStepper = autoCloseStepper;
		ClearanceSection = clearanceSection;
		ClearanceStepper = clearanceStepper;
		SecuritySection = securitySection;
		AccessNavBtn = accessNavBtn;
	}
}

/// <summary>
/// Grouped in-world settings page shown inside a portrait door display, using UIKit checkboxes,
/// segmented controls, ISO-arrow steppers, and sub-page navigation into access editors.
/// </summary>
internal sealed class DoorPermissionsSubView {
	private readonly Door _door;
	private readonly int _sideIndex;
	private readonly Action _onStateChanged;
	private readonly DoorSettingsPageWidgets _w;
	private readonly DoorAccessColourSubView _colorSubView;
	private readonly DoorAccessCodeSubView _codeSubView;

	private bool _showingColors;
	private bool _showingCodes;

	/// <summary>Constructs the portrait settings sub-view inside <paramref name="parent"/>.</summary>
	public DoorPermissionsSubView(
		RectTransform parent,
		Door door,
		int sideIndex,
		Action onClose,
		Action onStateChanged
	) {
		_door = door;
		_sideIndex = sideIndex;
		_onStateChanged = onStateChanged;

		_w = DoorSettingsPageBuilder.Build(
			parent,
			OnThisSideLockChanged,
			OnOtherSideLockChanged,
			SetPanelSide,
			StepMode,
			StepAutoClose,
			StepClearance,
			OnAccessClicked,
			onClose
		);

		_colorSubView = new DoorAccessColourSubView(parent, door, OnCloseAccessSubView, onStateChanged);
		_codeSubView = new DoorAccessCodeSubView(parent, () => _door, OnCloseAccessSubView, onStateChanged);
	}

	/// <summary>Shows or hides the settings sub-view (and closes any nested access editor when hidden).</summary>
	public void SetActive(bool active) {
		if (!active) {
			_showingColors = false;
			_showingCodes = false;
		}
		_w.Root.SetActive(active && !_showingColors && !_showingCodes);
		_colorSubView.SetActive(active && _showingColors);
		_codeSubView.SetActive(active && _showingCodes);
	}

	/// <summary>Refreshes all settings widgets for a standalone, airlock, or custom-controlled door.</summary>
	public void Refresh(IDiegeticAirlockController airlock, bool isCustomControlled = false) {
		if (_showingColors) {
			_colorSubView.Refresh();
			return;
		}
		if (_showingCodes) {
			return;
		}

		DoorSettingsSnapshot snap = DoorScreenActions.DescribeSettings(_door, _sideIndex, airlock, isCustomControlled);
		RefreshStandaloneSection(snap);
		RefreshAirlockSections(snap);
		RefreshSharedSections(snap, airlock);
	}

	private void RefreshStandaloneSection(DoorSettingsSnapshot snap) {
		bool isStandalone = !snap.IsAirlock && !snap.IsCustomControlled;
		_w.StandaloneLockSection.SetActive(isStandalone);
		_w.AutoCloseSection.SetActive(isStandalone);
		if (!isStandalone) {
			return;
		}
		_w.LockThisSideToggle.SetIsOnWithoutNotify(snap.LockThisSide);
		_w.LockThisSideToggle.interactable = snap.CanAdmin;
		_w.LockOtherSideToggle.SetIsOnWithoutNotify(snap.LockOtherSide);
		_w.LockOtherSideToggle.interactable = snap.CanAdmin;

		Color autoCloseColor = snap.AutoClose == DoorAutoCloseDelay.Off
			? ScreenTheme.TextPrimary
			: ScreenTheme.VariantAccent;
		_w.AutoCloseStepper.SetState(
			DoorPermissionsFormatting.FormatAutoClose(snap.AutoClose),
			autoCloseColor,
			snap.CanAdmin
		);
	}

	private void RefreshAirlockSections(DoorSettingsSnapshot snap) {
		bool showPanelSide = snap.IsAirlock || snap.IsCustomControlled;
		_w.PanelSideSection.SetActive(showPanelSide);
		if (showPanelSide) {
			DoorButtonFactory.SetCompactButton(
				_w.InsideBtn, "INSIDE", snap.ThisSideInside ? ScreenVariant.Light : ScreenVariant.Neutral, snap.CanAdmin);
			DoorButtonFactory.SetCompactButton(
				_w.OutsideBtn, "OUTSIDE", !snap.ThisSideInside ? ScreenVariant.Light : ScreenVariant.Neutral, snap.CanAdmin);
		}

		_w.ModeSection.SetActive(!snap.IsCustomControlled);
		if (snap.IsCustomControlled) {
			return;
		}
		string modeLabel = snap.IsAirlock
			? DoorPermissionsFormatting.FormatAirlockLockMode(snap.AirlockMode)
			: DoorPermissionsFormatting.FormatDoorAccessMode(snap.DoorMode);
		Color modeColor = snap.IsAirlock
			? ResolveModeColor(snap.AirlockMode)
			: ResolveDoorModeColor(snap.DoorMode);
		_w.ModeStepper.SetState(modeLabel, modeColor, snap.CanToggleMode);
	}

	private void RefreshSharedSections(DoorSettingsSnapshot snap, IDiegeticAirlockController airlock) {
		_w.ClearanceSection.SetActive(snap.ShowClearance && !snap.IsCustomControlled);
		if (snap.ShowClearance && !snap.IsCustomControlled) {
			_w.ClearanceStepper.SetState(snap.ClearanceText, ScreenTheme.TextPrimary, snap.CanAdmin);
		}

		var access = DoorScreenActions.DescribeAccessButton(_door, airlock);
		bool showAccess = access.Visible && !snap.IsCustomControlled;
		_w.SecuritySection.SetActive(showAccess);
		if (showAccess) {
			_w.AccessNavBtn.SetState(access.Label, access.Variant, access.Interactable);
		}
	}

	private static Color ResolveModeColor(AirlockLockMode mode) {
		return mode switch {
			AirlockLockMode.OutOfService => ScreenTheme.VariantDanger,
			AirlockLockMode.Restricted => ScreenTheme.VariantAccent,
			AirlockLockMode.Open => ScreenTheme.TextPrimary,
			_ => ScreenTheme.VariantWarning
		};
	}

	private static Color ResolveDoorModeColor(DoorAccessMode mode) =>
		mode == DoorAccessMode.Restricted ? ScreenTheme.VariantAccent : ScreenTheme.TextPrimary;

	private void OnThisSideLockChanged(bool enabled) {
		DoorScreenActions.SetSideLockEnabled(_door, _sideIndex, enabled);
		_onStateChanged?.Invoke();
	}

	private void OnOtherSideLockChanged(bool enabled) {
		DoorScreenActions.SetSideLockEnabled(_door, 1 - _sideIndex, enabled);
		_onStateChanged?.Invoke();
	}

	private void SetPanelSide(bool thisSideInside) {
		DoorScreenActions.SetAirlockChamberSide(_door, _sideIndex, thisSideInside);
		_onStateChanged?.Invoke();
	}

	private void StepMode(int delta) {
		DoorScreenActions.StepMode(_door, delta);
		_onStateChanged?.Invoke();
	}

	private void StepAutoClose(int delta) {
		DoorScreenActions.StepAutoClose(_door, delta);
		_onStateChanged?.Invoke();
	}

	private void StepClearance(int delta) {
		DoorScreenActions.StepLockClearance(_door, delta);
		_onStateChanged?.Invoke();
	}

	private void OnAccessClicked() {
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(_door, out _);
		if (!DoorScreenActions.CanEditAccess(_door, airlock)) {
			return;
		}
		if (DiegeticAccessApi.HasMaskEditor) {
			_showingCodes = true;
			_w.Root.SetActive(false);
			_codeSubView.Open();
			_onStateChanged?.Invoke();
			return;
		}
		_showingColors = true;
		_w.Root.SetActive(false);
		_colorSubView.SetActive(true);
		_colorSubView.Refresh();
		_onStateChanged?.Invoke();
	}

	private void OnCloseAccessSubView() {
		_showingColors = false;
		_showingCodes = false;
		_colorSubView.SetActive(false);
		_codeSubView.SetActive(false);
		_w.Root.SetActive(true);
		_onStateChanged?.Invoke();
	}
}

/// <summary>Builds the uGUI layout for <see cref="DoorPermissionsSubView"/>.</summary>
internal static class DoorSettingsPageBuilder {
	/// <summary>Builds the portrait door and airlock settings page widgets under <paramref name="parent"/>.</summary>
	public static DoorSettingsPageWidgets Build(
		RectTransform parent,
		Action<bool> onThisSideLockChanged,
		Action<bool> onOtherSideLockChanged,
		Action<bool> onSetPanelSide,
		Action<int> onStepMode,
		Action<int> onStepAutoClose,
		Action<int> onStepClearance,
		Action onOpenAccess,
		Action onClose
	) {
		GameObject root = DoorUiFactory.CreatePageRoot(parent, "DoorSettingsPage", spacing: 8f);
		DoorUiFactory.CreateDoorHeader(root.transform, "SETTINGS");

		GameObject standaloneLockSection = DoorSettingsWidgets.CreateSection(root.transform, "LockButtonSection", "LOCK BUTTON");
		Toggle lockThisSide = DoorSettingsWidgets.CreateCheckboxRow(standaloneLockSection.transform, "THIS SIDE", onThisSideLockChanged);
		Toggle lockOtherSide = DoorSettingsWidgets.CreateCheckboxRow(standaloneLockSection.transform, "OTHER SIDE", onOtherSideLockChanged);

		GameObject panelSideSection = DoorSettingsWidgets.CreateSection(root.transform, "PanelSideSection", "PANEL SIDE");
		var (_, insideBtn, outsideBtn) = DoorSettingsWidgets.CreateSegmentedPair(
			panelSideSection.transform, "INSIDE", "OUTSIDE", () => onSetPanelSide(true), () => onSetPanelSide(false));

		GameObject modeSection = DoorSettingsWidgets.CreateSection(root.transform, "ModeSection", "MODE");
		DoorStepperRow modeStepper = DoorSettingsNavBuilder.CreateStepperRow(
			modeSection.transform, "ModeStepper", () => onStepMode(-1), () => onStepMode(1));

		GameObject autoCloseSection = DoorSettingsWidgets.CreateSection(root.transform, "AutoCloseSection", "AUTO-CLOSE");
		DoorStepperRow autoCloseStepper = DoorSettingsNavBuilder.CreateStepperRow(
			autoCloseSection.transform, "AutoCloseStepper", () => onStepAutoClose(-1), () => onStepAutoClose(1));

		GameObject clearanceSection = DoorSettingsWidgets.CreateSection(root.transform, "ClearanceSection", "WHO CAN LOCK");
		DoorStepperRow clearanceStepper = DoorSettingsNavBuilder.CreateStepperRow(
			clearanceSection.transform, "ClearanceStepper", () => onStepClearance(-1), () => onStepClearance(1));

		GameObject securitySection = DoorSettingsWidgets.CreateSection(root.transform, "SecuritySection", "SECURITY");
		DoorNavButton accessNavBtn = DoorSettingsNavBuilder.CreateNavButton(securitySection.transform, "ACCESS", onOpenAccess);

		GameObject spacer = UiPrimitives.CreateChild(root.transform, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		ScreenLayoutBuilder.SetFlexibleLayout(spacer.GetComponent<LayoutElement>(), 1f, 1f);

		ScreenButtonBuilder.Create(root.transform, "BACK", onClose, height: 44f, variant: ScreenVariant.Neutral);
		root.SetActive(false);

		return new DoorSettingsPageWidgets(
			root,
			standaloneLockSection,
			lockThisSide,
			lockOtherSide,
			panelSideSection,
			insideBtn,
			outsideBtn,
			modeSection,
			modeStepper,
			autoCloseSection,
			autoCloseStepper,
			clearanceSection,
			clearanceStepper,
			securitySection,
			accessNavBtn
		);
	}
}
