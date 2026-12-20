// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Motherboards;
using Objects.Rockets;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Builds the flight profile strip and split-pane layout for <see cref="RocketFlightTabView"/>.
/// </summary>
internal static class RocketFlightTabBuilder {
	private static readonly string[] FlightStages = ["PAD", "ATMOS", "ORBIT", "TRANSIT", "TARGET"];

	/// <summary>Creates the Rocket tab root page and its left/right split-pane columns.</summary>
	public static (GameObject root, Transform leftPanel, Transform rightPanel) CreateLayout(Transform parent) {
		GameObject root = ScreenBuilder.CreatePage(parent, "RocketTab", spacing: 6f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			root.transform,
			leftWeight: 0.42f,
			leftMinWidth: 210f,
			leftPreferredWidth: 245f,
			rightMinWidth: 260f,
			rightPreferredWidth: 340f
		);
		return (root, leftPanel, rightPanel);
	}

	/// <summary>Builds the top flight profile progress strip and stage labels.</summary>
	public static RocketFlightProfileGraphic BuildFlightProfileStrip(Transform leftPanel) {
		GameObject profWrap = UiPrimitives.CreateChild(
			leftPanel, "FlightProfileStrip", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(profWrap.GetComponent<VerticalLayoutGroup>(), spacing: 2f, padding: new RectOffset(2, 2, 2, 2));
		UiPrimitives.SetFixedHeight(profWrap.GetComponent<LayoutElement>(), 38f, flexibleWidth: 1f);

		GameObject profGo = UiPrimitives.CreateChild(
			profWrap.transform, "ProfileGraphic", typeof(RectTransform), typeof(RocketFlightProfileGraphic), typeof(LayoutElement));
		LayoutElement profLe = profGo.GetComponent<LayoutElement>();
		profLe.flexibleWidth = 1f;
		profLe.flexibleHeight = 1f;
		RocketFlightProfileGraphic graphic = profGo.GetComponent<RocketFlightProfileGraphic>();
		graphic.raycastTarget = false;

		GameObject stageLabels = ScreenBuilder.CreateRow(profWrap.transform, "StageLabels", height: 11f, spacing: 0f);
		for (int i = 0; i < FlightStages.Length; i++) {
			TextMeshProUGUI st = UiPrimitives.CreateLabel(stageLabels.transform, FlightStages[i], 8.5f, ScreenTheme.TextMuted, FontStyles.Bold);
			st.alignment = ResolveStageAlignment(i, FlightStages.Length);
			st.raycastTarget = false;
			st.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		}
		return graphic;
	}

	private static TextAlignmentOptions ResolveStageAlignment(int index, int count) {
		if (index == 0) return TextAlignmentOptions.Left;
		if (index == count - 1) return TextAlignmentOptions.Right;
		return TextAlignmentOptions.Center;
	}

	/// <summary>Builds the right-hand sub-tab bar header.</summary>
	public static ScreenTabBar BuildSubTabBar(Transform rightPanel, Action<int> onSubTabSelected) {
		GameObject subHeader = ScreenBuilder.CreateRow(rightPanel, "SubTabHeader", height: 26f, spacing: 4f);
		return ScreenTabBar.Create(
			subHeader.transform,
			new[] { "PINS", "DEVICES", "LOG" },
			onSelected: onSubTabSelected,
			height: 24f,
			tabWidth: 72f
		);
	}
}

/// <summary>Autopilot section UI builder for <see cref="RocketAutopilotPanel"/>.</summary>
internal static class RocketAutopilotBuilder {
	/// <summary>Builds the autopilot toggles, re-entry dropdown, confidence bar, and abandon button.</summary>
	public static (
		Button AutoShutOffBtn,
		Button AutoLandBtn,
		TMP_Dropdown ReEntryDropdown,
		GameObject ConfidenceRow,
		TextMeshProUGUI ConfidenceLabel,
		RectTransform ConfidenceBarFill,
		Image ConfidenceBarImg,
		Button AbandonBtn
	) BuildAutopilotSection(
		Transform leftPanel,
		Action onAutoShutOff,
		Action onAutoLand,
		Action<int> onReEntryChanged,
		Action onAbandon
	) {
		ScreenBuilder.CreateDivider(leftPanel);
		ScreenBuilder.CreateSectionHeader(leftPanel, "FLIGHT CONTROL");

		GameObject toggleRow = ScreenBuilder.CreateRow(leftPanel, "AutopilotRow", height: 26f, spacing: 4f);
		Button shutOffBtn = ScreenButtonBuilder.Create(toggleRow.transform, "SHUTOFF", onAutoShutOff, height: 26f, variant: ScreenVariant.Neutral);
		RocketUiHelpers.SetCompactButtonFont(shutOffBtn, 11f);
		Button autoLandBtn = ScreenButtonBuilder.Create(toggleRow.transform, "AUTOLAND", onAutoLand, height: 26f, variant: ScreenVariant.Neutral);
		RocketUiHelpers.SetCompactButtonFont(autoLandBtn, 11f);

		List<string> profiles = RocketUiHelpers.BuildReEntryProfileLabels();
		TMP_Dropdown reEntryDropdown = ScreenInputBuilder.CreateDropdown(leftPanel, profiles, onReEntryChanged, height: 26f, fontSize: 11.5f);

		var (confRow, confLabel, confFill, confImg) = RocketUiHelpers.CreateGaugeRow(leftPanel, "CONFIDENCE");

		GameObject spacer = new("Spacer", typeof(RectTransform), typeof(LayoutElement));
		spacer.transform.SetParent(leftPanel, false);
		spacer.GetComponent<LayoutElement>().flexibleHeight = 1f;

		Button abandonBtn = ScreenButtonBuilder.Create(leftPanel, "ABANDON ROCKET", onAbandon, height: 26f, variant: ScreenVariant.Neutral);
		RocketUiHelpers.SetCompactButtonFont(abandonBtn, 11f);

		return (shutOffBtn, autoLandBtn, reEntryDropdown, confRow, confLabel, confFill, confImg, abandonBtn);
	}
}

/// <summary>
/// Flight control toggles, atmospheric re-entry profile selector, autoland confidence gauge,
/// and two-step abandon confirmation button for <see cref="RocketFlightTabView"/>.
/// </summary>
internal sealed class RocketAutopilotPanel {
	private readonly RocketMotherboard _rocketBoard;

	private Button _autoShutOffBtn;
	private Button _autoLandBtn;
	private TMP_Dropdown _reEntryDropdown;
	private GameObject _confidenceRow;
	private TextMeshProUGUI _confidenceLabel;
	private RectTransform _confidenceBarFill;
	private Image _confidenceBarImg;
	private Button _abandonBtn;
	private bool _abandonConfirmArmed;

	/// <summary>Creates an autopilot control panel bound to <paramref name="board"/>.</summary>
	public RocketAutopilotPanel(RocketMotherboard board) {
		_rocketBoard = board;
	}

	/// <summary>Builds the autopilot toggles, re-entry dropdown, confidence bar, and abandon button.</summary>
	public void Build(Transform leftPanel) {
		(_autoShutOffBtn, _autoLandBtn, _reEntryDropdown, _confidenceRow, _confidenceLabel, _confidenceBarFill, _confidenceBarImg, _abandonBtn) =
			RocketAutopilotBuilder.BuildAutopilotSection(leftPanel, OnAutoShutOffClicked, OnAutoLandClicked, OnReEntryProfileChanged, OnAbandonClicked);
	}

	/// <summary>Disarms the two-step abandon confirmation.</summary>
	public void DisarmAbandon() {
		_abandonConfirmArmed = false;
	}

	/// <summary>Disarms abandon confirmation and closes the re-entry dropdown if expanded.</summary>
	public void OnDeactivated() {
		_abandonConfirmArmed = false;
		if (_reEntryDropdown != null && _reEntryDropdown.IsExpanded) {
			_reEntryDropdown.Hide();
		}
	}

	/// <summary>Synchronises autopilot buttons, re-entry profile dropdown, confidence gauge, and abandon state.</summary>
	public void Refresh(RocketAvionicsDevice avionics) {
		bool autoShutOff = avionics.GetIsAutoShutOff();
		bool autoLand = avionics.GetIsAutoLand();
		if (_autoShutOffBtn != null) {
			ScreenButtonBuilder.SetVariant(_autoShutOffBtn, autoShutOff ? ScreenVariant.Light : ScreenVariant.Neutral);
		}
		if (_autoLandBtn != null) {
			ScreenButtonBuilder.SetVariant(_autoLandBtn, autoLand ? ScreenVariant.Light : ScreenVariant.Neutral);
		}

		RefreshReEntryDropdown(avionics, autoLand);
		RefreshConfidenceGauge(avionics, autoLand);
		RefreshAbandonButton();
	}

	private void RefreshReEntryDropdown(RocketAvionicsDevice avionics, bool autoLand) {
		if (_reEntryDropdown == null) return;
		if (_reEntryDropdown.gameObject.activeSelf != autoLand) {
			_reEntryDropdown.gameObject.SetActive(autoLand);
		}
		if (!autoLand || _reEntryDropdown.IsExpanded) return;

		int profileIdx = Mathf.Max(0, (int)avionics.GetRocketReEntryProfile() - 1);
		if (profileIdx < _reEntryDropdown.options.Count && _reEntryDropdown.value != profileIdx) {
			_reEntryDropdown.SetValueWithoutNotify(profileIdx);
			_reEntryDropdown.RefreshShownValue();
		}
	}

	private void RefreshConfidenceGauge(RocketAvionicsDevice avionics, bool autoLand) {
		if (_confidenceRow != null && _confidenceRow.activeSelf != autoLand) {
			_confidenceRow.SetActive(autoLand);
		}
		if (!autoLand || _confidenceLabel == null) return;

		float ratio = avionics.GetAutoLandConfidenceRatio(out _, out _);
		_confidenceLabel.text = Rocket.AutoLandConfidenceString(ratio);
		_confidenceLabel.color = ScreenTheme.TextPrimary;
		if (_confidenceBarFill != null && _confidenceBarImg != null) {
			_confidenceBarFill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
			_confidenceBarImg.color = ResolveConfidenceColor(ratio);
		}
	}

	private void RefreshAbandonButton() {
		if (_abandonBtn == null) return;
		ScreenButtonBuilder.SetLabel(_abandonBtn, _abandonConfirmArmed ? "CONFIRM ABANDON" : "ABANDON ROCKET");
		ScreenButtonBuilder.SetVariant(_abandonBtn, _abandonConfirmArmed ? ScreenVariant.Danger : ScreenVariant.Neutral);
	}

	private static Color ResolveConfidenceColor(float ratio) {
		if (ratio >= 0.8f) return ScreenTheme.VariantSuccess;
		if (ratio > 0.35f) return ScreenTheme.VariantWarning;
		return ScreenTheme.VariantDanger;
	}

	private void OnAutoShutOffClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null) return;
		_rocketBoard.OnAutoShutOffToggled(!avionics.GetIsAutoShutOff());
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void OnAutoLandClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null) return;
		_rocketBoard.OnAutoLandToggled(!avionics.GetIsAutoLand());
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void OnReEntryProfileChanged(int index) {
		_rocketBoard.OnLandingProfileSelected(index);
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void OnAbandonClicked() {
		if (!_abandonConfirmArmed) {
			_abandonConfirmArmed = true;
			ConsoleBoardHost.NotifyDirty(_rocketBoard);
			return;
		}
		_abandonConfirmArmed = false;
		_rocketBoard.AbandonRocket();
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}
}

/// <summary>
/// Live flight profile, telemetry rows, and fuel/battery gauge presenter for <see cref="RocketFlightTabView"/>.
/// </summary>
internal sealed class RocketTelemetryPanel {
	private RocketFlightProfileGraphic _flightProfileGraphic;
	private TextMeshProUGUI _stateVal;
	private TextMeshProUGUI _routeVal;
	private GameObject _altitudeRow;
	private TextMeshProUGUI _altitudeVal;
	private GameObject _velocityRow;
	private TextMeshProUGUI _velocityVal;
	private TextMeshProUGUI _fuelVal;
	private RectTransform _fuelBarFill;
	private Image _fuelBarImg;
	private TextMeshProUGUI _massVal;
	private TextMeshProUGUI _batteryVal;
	private RectTransform _batteryBarFill;
	private Image _batteryBarImg;

	public void Build(Transform leftPanel) {
		_flightProfileGraphic = RocketFlightTabBuilder.BuildFlightProfileStrip(leftPanel);
		ScreenBuilder.CreateDivider(leftPanel);

		_stateVal = RocketUiHelpers.CreateTelemetryRow(leftPanel, "STATE");
		_routeVal = RocketUiHelpers.CreateTelemetryRow(leftPanel, "ROUTE");
		_altitudeVal = RocketUiHelpers.CreateTelemetryRow(leftPanel, "ALTITUDE");
		_altitudeRow = _altitudeVal.transform.parent.gameObject;
		_velocityVal = RocketUiHelpers.CreateTelemetryRow(leftPanel, "VELOCITY");
		_velocityRow = _velocityVal.transform.parent.gameObject;
		_massVal = RocketUiHelpers.CreateTelemetryRow(leftPanel, "MASS");

		(_, _fuelVal, _fuelBarFill, _fuelBarImg) = RocketUiHelpers.CreateGaugeRow(leftPanel, "FUEL");
		(_, _batteryVal, _batteryBarFill, _batteryBarImg) = RocketUiHelpers.CreateGaugeRow(leftPanel, "BATTERY");
	}

	public void Refresh(RocketAvionicsDevice avionics, Rocket rocket) {
		RefreshFlightSummary(avionics, rocket);
		RefreshFuelGauge(avionics);
		RefreshBatteryGauge(avionics);
	}

	private void RefreshFlightSummary(RocketAvionicsDevice avionics, Rocket rocket) {
		if (_stateVal != null) {
			_stateVal.text = HeavyMotherboardFormatting.FormatRocketState(rocket.RocketState.ToString(), rocket.RocketMode.ToString());
		}
		if (_flightProfileGraphic != null) {
			float stagePos = RocketUiHelpers.ComputeFlightProfileProgress(rocket);
			bool burning = rocket.RocketState == RocketState.Launching || rocket.RocketState == RocketState.Landing;
			Color accent = burning ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;
			_flightProfileGraphic.SetFlightState(stagePos, avionics.GetVelocity(), accent);
		}
		if (_routeVal != null) {
			_routeVal.text = FormatRouteLabel(avionics);
		}
		RefreshAltitudeAndVelocity(avionics, rocket);
		if (_massVal != null) {
			_massVal.text = HeavyMotherboardFormatting.FormatMetricValue(avionics.GetMass(), "kg", 0);
		}
	}

	private static string FormatRouteLabel(RocketAvionicsDevice avionics) {
		SpaceMapNode cur = avionics.GetCurrentNode();
		string loc = cur != null ? HeavyMotherboardFormatting.FormatNodeName(cur.DisplayName) : "Uncharted";
		SpaceMapNode target = avionics.GetTarget();
		return target != null ? $"{loc} -> {HeavyMotherboardFormatting.FormatNodeName(target.DisplayName)}" : loc;
	}

	private void RefreshAltitudeAndVelocity(RocketAvionicsDevice avionics, Rocket rocket) {
		bool showFlightMetrics = rocket.RocketState != RocketState.OnLaunchMount;
		if (_altitudeRow != null && _altitudeRow.activeSelf != showFlightMetrics) _altitudeRow.SetActive(showFlightMetrics);
		if (_velocityRow != null && _velocityRow.activeSelf != showFlightMetrics) _velocityRow.SetActive(showFlightMetrics);
		if (!showFlightMetrics) return;

		if (_altitudeVal != null) {
			_altitudeVal.text = HeavyMotherboardFormatting.FormatAltitude(rocket.GetAltitude());
		}
		if (_velocityVal != null) {
			_velocityVal.text = HeavyMotherboardFormatting.FormatMetricValue(avionics.GetVelocity(), "m/s", 1);
		}
	}

	private void RefreshFuelGauge(RocketAvionicsDevice avionics) {
		if (_fuelVal == null) return;
		float fuelSec = avionics.GetFuelTime();
		float vol = avionics.GetTotalMolesVolatiles();
		float ox = avionics.GetTotalMolesOxidizer();
		_fuelVal.text = fuelSec > 0f
			? HeavyMotherboardFormatting.FormatDuration(fuelSec)
			: HeavyMotherboardFormatting.FormatFuelMoles(vol, ox);
		if (_fuelBarFill != null && _fuelBarImg != null) {
			float fuelFill = fuelSec > 0f ? Mathf.Clamp01(fuelSec / 300f) : Mathf.Clamp01((vol + ox) / 4000f);
			_fuelBarFill.anchorMax = new Vector2(fuelFill, 1f);
			_fuelBarImg.color = fuelFill < 0.15f ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;
		}
	}

	private void RefreshBatteryGauge(RocketAvionicsDevice avionics) {
		if (_batteryVal == null) return;
		int pct = avionics.GetBatteryPercentage();
		_batteryVal.text = $"{pct}%";
		if (_batteryBarFill != null && _batteryBarImg != null) {
			_batteryBarFill.anchorMax = new Vector2(Mathf.Clamp01(pct / 100f), 1f);
			_batteryBarImg.color = ResolveBatteryColor(pct);
		}
	}

	private static Color ResolveBatteryColor(int pct) {
		if (pct <= 15) return ScreenTheme.VariantDanger;
		if (pct <= 35) return ScreenTheme.VariantWarning;
		return ScreenTheme.TextPrimary;
	}
}

/// <summary>
/// Rocket telemetry, flight control, and right-hand Pins/Devices/Log sub-tabs for
/// <see cref="RocketMotherboardAdapter"/>.
/// </summary>
internal sealed class RocketFlightTabView {
	private readonly RocketMotherboard _rocketBoard;
	private readonly RocketTelemetryPanel _telemetry = new();
	private readonly RocketAutopilotPanel _autopilot;
	private readonly RocketDevicesPanel _devicesPanel;
	private readonly RocketPinsPanel _pinsPanel;
	private readonly RocketLogSubTab _logSubTab = new();

	private GameObject _root;
	private ScreenTabBar _rightSubTabBar;

	/// <summary>Root page GameObject bound to the main tab bar.</summary>
	public GameObject Root => _root;

	/// <summary>Creates a rocket flight tab view bound to <paramref name="board"/>.</summary>
	public RocketFlightTabView(RocketMotherboard board) {
		_rocketBoard = board;
		_autopilot = new RocketAutopilotPanel(board);
		_devicesPanel = new RocketDevicesPanel(board, () => _pinsPanel.Invalidate());
		_pinsPanel = new RocketPinsPanel(board, OpenPinnedDevice, () => _devicesPanel.Invalidate());
	}

	/// <summary>Builds the Rocket tab with left-hand telemetry/controls and right-hand sub-tabs.</summary>
	public void Build(Transform parent) {
		var (root, leftPanel, rightPanel) = RocketFlightTabBuilder.CreateLayout(parent);
		_root = root;

		_telemetry.Build(leftPanel);
		_autopilot.Build(leftPanel);
		BuildRightColumn(rightPanel);
	}

	/// <summary>Disarms the two-step abandon confirmation.</summary>
	public void DisarmAbandon() {
		_autopilot.DisarmAbandon();
	}

	/// <summary>Clears transient focus and open dropdown state when the console is deactivated.</summary>
	public void OnDeactivated() {
		_autopilot.OnDeactivated();
		_devicesPanel.BlurInputs();
	}

	/// <summary>Invalidates Devices and Pins sub-tab caches.</summary>
	public void InvalidateSubTabs() {
		_devicesPanel.Invalidate();
		_pinsPanel.Invalidate();
	}

	/// <summary>Refreshes rocket flight telemetry, autopilot controls, and the active right-hand sub-tab.</summary>
	public void Refresh(ConnectedRocketInfo info) {
		RocketAvionicsDevice avionics = info.Avionics;
		Rocket rocket = avionics?.Rocket;
		if (avionics == null || rocket == null) return;

		_telemetry.Refresh(avionics, rocket);
		_autopilot.Refresh(avionics);
		RefreshActiveSubTab(info);
	}

	private void BuildRightColumn(Transform rightPanel) {
		_rightSubTabBar = RocketFlightTabBuilder.BuildSubTabBar(rightPanel, OnRightSubTabSelected);
		_pinsPanel.Build(rightPanel);
		_devicesPanel.Build(rightPanel);
		_logSubTab.Build(rightPanel);
		_rightSubTabBar.BindPanels(_pinsPanel.Root, _devicesPanel.Root, _logSubTab.Root);
	}

	private void RefreshActiveSubTab(ConnectedRocketInfo info) {
		int subTab = _rightSubTabBar != null ? _rightSubTabBar.SelectedIndex : 0;
		if (subTab == 0) {
			_pinsPanel.Refresh();
		} else if (subTab == 1) {
			_devicesPanel.Refresh(info);
		} else {
			_logSubTab.Refresh();
		}
	}

	private void OpenPinnedDevice(long deviceId) {
		_devicesPanel.OpenDeviceInspector(deviceId);
		_rightSubTabBar?.Select(1);
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void OnRightSubTabSelected(int index) {
		if (index == 0) _pinsPanel.Invalidate();
		else if (index == 1) _devicesPanel.Invalidate();
		else _logSubTab.Invalidate();
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}
}
