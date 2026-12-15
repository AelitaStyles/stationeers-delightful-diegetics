// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Objects.Rockets;
using Objects.Rockets.Log;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Rocket telemetry, autopilot, devices, pins, and log tab partial for <see cref="RocketMotherboardAdapter"/>.</summary>
internal sealed partial class RocketMotherboardAdapter {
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

	private Button _autoShutOffBtn;
	private Button _autoLandBtn;
	private TMP_Dropdown _reEntryDropdown;
	private GameObject _confidenceRow;
	private TextMeshProUGUI _confidenceLabel;
	private RectTransform _confidenceBarFill;
	private Image _confidenceBarImg;
	private Button _abandonBtn;
	private bool _abandonConfirmArmed;

	private ScreenTabBar _rightSubTabBar;
	private GameObject _devicesSubRoot;
	private GameObject _devicesListPage;
	private GameObject _deviceInspectorPage;
	private TextMeshProUGUI _inspectedDeviceTitle;
	private bool _inspectingDevice;
	private GameObject _pinsSubRoot;
	private GameObject _logSubRoot;

	private RectTransform _deviceListContent;
	private RectTransform _logicValuesContent;
	private RectTransform _pinsListContent;
	private TextMeshProUGUI _rocketLogLabel;
	private ScrollRect _rocketLogScroll;

	/// <summary>Cached UI controls for a single logic value row on the selected rocket device.</summary>
	private sealed class LogicValueRow {
		public LogicType Type;
		public ScreenInlineInput Input;
		public TextMeshProUGUI ValueLabel;
		public Button PinButton;
		public bool Pinned;
	}

	private readonly List<ScreenInlineInput> _logicInputs = new();
	private readonly List<LogicValueRow> _logicRows = new();
	private string _lastDevicesSig = string.Empty;
	private string _lastLogicValuesSig = string.Empty;
	private string _lastPinsSig = string.Empty;
	private string _lastRocketLogText = string.Empty;

	/// <summary>Builds the Rocket tab with left-hand telemetry/controls and right-hand Devices/Pins/Log sub-tabs.</summary>
	private void BuildRocketTab(Transform parent) {
		_rocketTabRoot = ScreenBuilder.CreatePage(parent, "RocketTab", spacing: 6f);
		LayoutElement rootLe = _rocketTabRoot.GetComponent<LayoutElement>();
		rootLe.flexibleHeight = 1f;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			_rocketTabRoot.transform,
			leftWeight: 0.42f,
			leftMinWidth: 210f,
			leftPreferredWidth: 245f,
			rightMinWidth: 260f,
			rightPreferredWidth: 340f
		);

		// Left column: Seamless Flight Profile Strip + progressive Telemetry + Gauges + Autopilot
		GameObject profWrap = UiPrimitives.CreateChild(leftPanel, "FlightProfileStrip", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(profWrap.GetComponent<VerticalLayoutGroup>(), spacing: 2f, padding: new RectOffset(2, 2, 2, 2));
		UiPrimitives.SetFixedHeight(profWrap.GetComponent<LayoutElement>(), 38f, flexibleWidth: 1f);

		GameObject profGo = UiPrimitives.CreateChild(profWrap.transform, "ProfileGraphic", typeof(RectTransform), typeof(RocketFlightProfileGraphic), typeof(LayoutElement));
		LayoutElement profLe = profGo.GetComponent<LayoutElement>();
		profLe.flexibleWidth = 1f;
		profLe.flexibleHeight = 1f;
		_flightProfileGraphic = profGo.GetComponent<RocketFlightProfileGraphic>();
		_flightProfileGraphic.raycastTarget = false;

		GameObject stageLabels = ScreenBuilder.CreateRow(profWrap.transform, "StageLabels", height: 11f, spacing: 0f);
		string[] stages = ["PAD", "ATMOS", "ORBIT", "TRANSIT", "TARGET"];
		for (int i = 0; i < stages.Length; i++) {
			TextMeshProUGUI st = UiPrimitives.CreateLabel(stageLabels.transform, stages[i], 8.5f, ScreenTheme.TextMuted, FontStyles.Bold);
			st.alignment = i == 0 ? TextAlignmentOptions.Left : i == stages.Length - 1 ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;
			st.raycastTarget = false;
			st.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		}

		ScreenBuilder.CreateDivider(leftPanel);

		_stateVal = CreateTelemetryRow(leftPanel, "STATE");
		_routeVal = CreateTelemetryRow(leftPanel, "ROUTE");
		_altitudeVal = CreateTelemetryRow(leftPanel, "ALTITUDE");
		_altitudeRow = _altitudeVal.transform.parent.gameObject;
		_velocityVal = CreateTelemetryRow(leftPanel, "VELOCITY");
		_velocityRow = _velocityVal.transform.parent.gameObject;
		_massVal = CreateTelemetryRow(leftPanel, "MASS");

		(_, _fuelVal, _fuelBarFill, _fuelBarImg) = CreateGaugeRow(leftPanel, "FUEL");
		(_, _batteryVal, _batteryBarFill, _batteryBarImg) = CreateGaugeRow(leftPanel, "BATTERY");

		ScreenBuilder.CreateDivider(leftPanel);
		ScreenBuilder.CreateSectionHeader(leftPanel, "FLIGHT CONTROL");

		GameObject toggleRow = ScreenBuilder.CreateRow(leftPanel, "AutopilotRow", height: 26f, spacing: 4f);
		_autoShutOffBtn = ScreenButtonBuilder.Create(
			toggleRow.transform, "SHUTOFF", OnAutoShutOffClicked, height: 26f, variant: ScreenVariant.Neutral);
		SetCompactButtonFont(_autoShutOffBtn, 11f);
		_autoLandBtn = ScreenButtonBuilder.Create(
			toggleRow.transform, "AUTOLAND", OnAutoLandClicked, height: 26f, variant: ScreenVariant.Neutral);
		SetCompactButtonFont(_autoLandBtn, 11f);

		List<string> profiles = BuildReEntryProfileLabels();
		_reEntryDropdown = ScreenInputBuilder.CreateDropdown(
			leftPanel, profiles, OnReEntryProfileChanged, height: 26f, fontSize: 11.5f);

		(_confidenceRow, _confidenceLabel, _confidenceBarFill, _confidenceBarImg) = CreateGaugeRow(leftPanel, "CONFIDENCE");

		GameObject spacer = new("Spacer", typeof(RectTransform), typeof(LayoutElement));
		spacer.transform.SetParent(leftPanel, false);
		spacer.GetComponent<LayoutElement>().flexibleHeight = 1f;

		_abandonBtn = ScreenButtonBuilder.Create(
			leftPanel, "ABANDON ROCKET", OnAbandonClicked, height: 26f, variant: ScreenVariant.Neutral);
		SetCompactButtonFont(_abandonBtn, 11.5f);

		// Right column: Sub-tabs (PINS first as default curated view, then DEVICES and LOG)
		GameObject subHeader = ScreenBuilder.CreateRow(rightPanel, "SubTabHeader", height: 26f, spacing: 4f);
		_rightSubTabBar = ScreenTabBar.Create(
			subHeader.transform,
			new[] { "PINS", "DEVICES", "LOG" },
			onSelected: OnRightSubTabSelected,
			height: 24f,
			tabWidth: 72f
		);

		// Pins sub-tab (default)
		_pinsSubRoot = ScreenBuilder.CreatePage(rightPanel, "PinsSubTab", spacing: 4f);
		_pinsSubRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (_, pinContent, _, _) = ScreenListBuilder.Create(
			_pinsSubRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_pinsListContent = pinContent;

		// Devices sub-tab: clean master-detail (Device List -> full-height Logic Inspector with BACK)
		_devicesSubRoot = ScreenBuilder.CreatePage(rightPanel, "DevicesSubTab", spacing: 4f);
		_devicesSubRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		_devicesListPage = ScreenBuilder.CreatePage(_devicesSubRoot.transform, "DevicesListPage", spacing: 4f);
		_devicesListPage.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (_, devContent, _, _) = ScreenListBuilder.Create(
			_devicesListPage.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_deviceListContent = devContent;

		_deviceInspectorPage = ScreenBuilder.CreatePage(_devicesSubRoot.transform, "DeviceInspectorPage", spacing: 4f);
		_deviceInspectorPage.GetComponent<LayoutElement>().flexibleHeight = 1f;
		GameObject inspHeader = ScreenBuilder.CreateRow(_deviceInspectorPage.transform, "InspectorHeader", height: 26f, spacing: 6f);
		_inspectedDeviceTitle = UiPrimitives.CreateLabel(inspHeader.transform, "DEVICE", 12.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_inspectedDeviceTitle.enableWordWrapping = false;
		_inspectedDeviceTitle.overflowMode = TextOverflowModes.Ellipsis;
		_inspectedDeviceTitle.raycastTarget = false;
		LayoutElement idtLe = _inspectedDeviceTitle.gameObject.AddComponent<LayoutElement>();
		idtLe.preferredWidth = 0f;
		idtLe.flexibleWidth = 1f;

		ScreenButtonBuilder.CreateCompactButton(inspHeader.transform, "BACK", () => {
			_inspectingDevice = false;
			BlurRocketTabInputs();
			_devicesListPage?.SetActive(true);
			_deviceInspectorPage?.SetActive(false);
		}, width: 56f, height: 24f);

		var (_, valContent, _, _) = ScreenListBuilder.Create(
			_deviceInspectorPage.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_logicValuesContent = valContent;
		_deviceInspectorPage.SetActive(false);

		// Log sub-tab
		_logSubRoot = ScreenBuilder.CreatePage(rightPanel, "LogSubTab", spacing: 4f);
		_logSubRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (logScroll, logContent, _, _) = ScreenListBuilder.Create(
			_logSubRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_rocketLogScroll = logScroll;
		_rocketLogLabel = UiPrimitives.CreateLabel(
			logContent, "No log entries", 11.5f, ScreenTheme.TextPrimary, FontStyles.Normal);
		_rocketLogLabel.enableWordWrapping = true;
		_rocketLogLabel.alignment = TextAlignmentOptions.TopLeft;
		_rocketLogLabel.raycastTarget = false;
		_rocketLogLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_rightSubTabBar.BindPanels(_pinsSubRoot, _devicesSubRoot, _logSubRoot);
	}

	/// <summary>Refreshes rocket flight telemetry, toggles, and whichever right-hand sub-tab is active.</summary>
	private void RefreshRocketTab(ConnectedRocketInfo info) {
		RocketAvionicsDevice avionics = info.Avionics;
		Rocket rocket = avionics?.Rocket;
		if (avionics == null || rocket == null) return;

		if (_stateVal != null) {
			_stateVal.text = HeavyMotherboardFormatting.FormatRocketState(rocket.RocketState.ToString(), rocket.RocketMode.ToString());
		}
		if (_flightProfileGraphic != null) {
			float stagePos = ComputeFlightProfileProgress(rocket);
			Color accent = (rocket.RocketState == RocketState.Launching || rocket.RocketState == RocketState.Landing)
				? ScreenTheme.VariantWarning
				: ScreenTheme.TextPrimary;
			_flightProfileGraphic.SetFlightState(stagePos, avionics.GetVelocity(), accent);
		}
		if (_routeVal != null) {
			SpaceMapNode cur = avionics.GetCurrentNode();
			string loc = cur != null ? HeavyMotherboardFormatting.FormatNodeName(cur.DisplayName) : "Uncharted";
			SpaceMapNode target = avionics.GetTarget();
			_routeVal.text = target != null ? $"{loc} -> {HeavyMotherboardFormatting.FormatNodeName(target.DisplayName)}" : loc;
		}
		bool showFlightMetrics = rocket.RocketState != RocketState.OnLaunchMount;
		if (_altitudeRow != null && _altitudeRow.activeSelf != showFlightMetrics) _altitudeRow.SetActive(showFlightMetrics);
		if (_velocityRow != null && _velocityRow.activeSelf != showFlightMetrics) _velocityRow.SetActive(showFlightMetrics);
		if (showFlightMetrics) {
			if (_altitudeVal != null) {
				_altitudeVal.text = HeavyMotherboardFormatting.FormatAltitude(rocket.GetAltitude());
			}
			if (_velocityVal != null) {
				_velocityVal.text = HeavyMotherboardFormatting.FormatMetricValue(avionics.GetVelocity(), "m/s", 1);
			}
		}
		if (_fuelVal != null) {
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
		if (_massVal != null) {
			_massVal.text = HeavyMotherboardFormatting.FormatMetricValue(avionics.GetMass(), "kg", 0);
		}
		if (_batteryVal != null) {
			int pct = avionics.GetBatteryPercentage();
			_batteryVal.text = $"{pct}%";
			if (_batteryBarFill != null && _batteryBarImg != null) {
				float battFill = Mathf.Clamp01(pct / 100f);
				_batteryBarFill.anchorMax = new Vector2(battFill, 1f);
				_batteryBarImg.color = pct <= 15 ? ScreenTheme.VariantDanger : pct <= 35 ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;
			}
		}

		bool autoShutOff = avionics.GetIsAutoShutOff();
		bool autoLand = avionics.GetIsAutoLand();
		if (_autoShutOffBtn != null) {
			ScreenButtonBuilder.SetVariant(_autoShutOffBtn, autoShutOff ? ScreenVariant.Light : ScreenVariant.Neutral);
		}
		if (_autoLandBtn != null) {
			ScreenButtonBuilder.SetVariant(_autoLandBtn, autoLand ? ScreenVariant.Light : ScreenVariant.Neutral);
		}

		if (_reEntryDropdown != null) {
			if (_reEntryDropdown.gameObject.activeSelf != autoLand) {
				_reEntryDropdown.gameObject.SetActive(autoLand);
			}
			if (autoLand && !_reEntryDropdown.IsExpanded) {
				int profileIdx = Mathf.Max(0, (int)avionics.GetRocketReEntryProfile() - 1);
				if (profileIdx < _reEntryDropdown.options.Count && _reEntryDropdown.value != profileIdx) {
					_reEntryDropdown.SetValueWithoutNotify(profileIdx);
					_reEntryDropdown.RefreshShownValue();
				}
			}
		}

		if (_confidenceRow != null && _confidenceRow.activeSelf != autoLand) {
			_confidenceRow.SetActive(autoLand);
		}
		if (autoLand && _confidenceLabel != null) {
			float ratio = avionics.GetAutoLandConfidenceRatio(out _, out _);
			_confidenceLabel.text = Rocket.AutoLandConfidenceString(ratio);
			_confidenceLabel.color = ScreenTheme.TextPrimary;
			if (_confidenceBarFill != null && _confidenceBarImg != null) {
				_confidenceBarFill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
				_confidenceBarImg.color = ratio >= 0.8f
					? ScreenTheme.VariantSuccess
					: ratio > 0.35f ? ScreenTheme.VariantWarning : ScreenTheme.VariantDanger;
			}
		}

		if (_abandonBtn != null) {
			ScreenButtonBuilder.SetLabel(_abandonBtn, _abandonConfirmArmed ? "CONFIRM ABANDON" : "ABANDON ROCKET");
			ScreenButtonBuilder.SetVariant(_abandonBtn, _abandonConfirmArmed ? ScreenVariant.Danger : ScreenVariant.Neutral);
		}

		int subTab = _rightSubTabBar != null ? _rightSubTabBar.SelectedIndex : 0;
		if (subTab == 0) {
			RefreshPinsSubTab();
		} else if (subTab == 1) {
			RefreshDevicesSubTab(info);
		} else {
			RefreshRocketLogSubTab();
		}
	}

	/// <summary>Rebuilds the rocket onboard device list and refreshes the selected device's logic inspector.</summary>
	private void RefreshDevicesSubTab(ConnectedRocketInfo info) {
		if (IsAnyLogicInputFocused()) return;

		List<IReceiveDataNetworkDevices> devices = info.DownLink?.ConnectedDataNetReceivers;
		ILogicable selected = _rocketBoard.SelectedLogicable();
		long selectedId = selected is Thing selThing ? selThing.ReferenceId : -1L;

		_sigBuilder.Clear();
		_sigBuilder.Append(selectedId).Append('|');
		if (devices != null) {
			for (int i = 0; i < devices.Count; i++) {
				if (devices[i] is not Device d || d == null) continue;
				_sigBuilder.Append(d.ReferenceId).Append(':').Append(d.DisplayName).Append(':')
					.Append(_rocketBoard.IsDevicePinned(d) ? '1' : '0').Append(';');
			}
		}
		string devSig = _sigBuilder.ToString();
		if (devSig != _lastDevicesSig) {
			_lastDevicesSig = devSig;
			UiPrimitives.ClearChildren(_deviceListContent);
			if (devices == null || devices.Count == 0) {
				CreateMutedHint(_deviceListContent, "No rocket devices");
			} else {
				int added = 0;
				for (int i = 0; i < devices.Count; i++) {
					if (devices[i] is not Device d || d == null) continue;
					added++;
					long refId = d.ReferenceId;
					bool isSel = refId == selectedId;
					bool pinned = _rocketBoard.IsDevicePinned(d);

					GameObject row = ScreenBuilder.CreateRow(_deviceListContent, $"Dev_{refId}", height: 28f, spacing: 4f);
					Button selBtn = ScreenListBuilder.CreateItem(
						row.transform,
						d.DisplayName,
						() => {
							_rocketBoard.DeviceSelected(refId);
							_inspectingDevice = true;
							_devicesListPage?.SetActive(false);
							_deviceInspectorPage?.SetActive(true);
							_lastDevicesSig = string.Empty;
							_lastLogicValuesSig = string.Empty;
							ConsoleBoardHost.NotifyDirty(_rocketBoard);
						},
						selected: isSel,
						height: 26f
					);
					LayoutElement selLe = selBtn.GetComponent<LayoutElement>();
					selLe.preferredWidth = 0f;
					selLe.flexibleWidth = 1f;

					Button pinBtn = ScreenButtonBuilder.CreateCompactButton(
						row.transform,
						pinned ? "UNPIN" : "PIN",
						() => {
							_rocketBoard.ToggleDevicePinState(refId);
							_lastDevicesSig = string.Empty;
							_lastPinsSig = string.Empty;
							ConsoleBoardHost.NotifyDirty(_rocketBoard);
						},
						width: 58f,
						height: 26f
					);
					if (pinned) {
						ScreenButtonBuilder.SetVariant(pinBtn, ScreenVariant.Light);
					}
				}
				if (added == 0) {
					CreateMutedHint(_deviceListContent, "No rocket devices");
				}
			}
		}

		if (_devicesListPage != null && _devicesListPage.activeSelf == _inspectingDevice) {
			_devicesListPage.SetActive(!_inspectingDevice);
		}
		if (_deviceInspectorPage != null && _deviceInspectorPage.activeSelf != _inspectingDevice) {
			_deviceInspectorPage.SetActive(_inspectingDevice);
		}
		if (_inspectingDevice) {
			if (_inspectedDeviceTitle != null && selected is Thing st) {
				if (_inspectedDeviceTitle.text != st.DisplayName) _inspectedDeviceTitle.text = st.DisplayName;
			}
			RefreshSelectedDeviceLogicValues(selected);
		}
	}

	/// <summary>Populates readable and writable logic rows for the selected onboard rocket device.</summary>
	private void RefreshSelectedDeviceLogicValues(ILogicable selected) {
		if (_logicValuesContent == null) return;
		if (selected is not Thing selectedThing) {
			if (_lastLogicValuesSig != "NONE") {
				_lastLogicValuesSig = "NONE";
				_logicInputs.Clear();
				_logicRows.Clear();
				UiPrimitives.ClearChildren(_logicValuesContent);
				CreateMutedHint(_logicValuesContent, "Select a device");
			}
			return;
		}

		long devId = selectedThing.ReferenceId;
		_sigBuilder.Clear();
		_sigBuilder.Append(devId).Append('|');

		List<(LogicType type, double value, bool writable, bool pinned)> entries = new();
		LogicType[] allTypes = EnumCollections.LogicTypes.Values;
		for (int i = 0; i < allTypes.Length; i++) {
			LogicType lt = allTypes[i];
			if (lt == LogicType.None) continue;
			bool readable = selected.CanLogicRead(lt);
			bool writable = selected.CanLogicWrite(lt);
			if (!readable && !writable) continue;

			double val = readable && _rocketBoard.SelectedDeviceLogicValues.TryGetValue((int)lt, out double cached)
				? cached
				: (readable ? selected.GetLogicValue(lt) : 0.0);
			bool pinned = _rocketBoard.IsLogicValuePinned(selected, lt);
			entries.Add((lt, val, writable, pinned));
			_sigBuilder.Append((int)lt).Append(writable ? 'W' : 'R').Append(';');
		}

		string structSig = _sigBuilder.ToString();
		if (structSig == _lastLogicValuesSig && _logicRows.Count == entries.Count) {
			for (int i = 0; i < entries.Count; i++) {
				var (_, val, _, pinned) = entries[i];
				LogicValueRow row = _logicRows[i];
				if (row.Input != null) {
					string exactStr = UnitFormatting.FormatLogicValue(val);
					if (!row.Input.IsFocused && row.Input.Value != exactStr) {
						row.Input.SetValue(exactStr, notify: false);
					}
				} else if (row.ValueLabel != null) {
					string compactStr = HeavyMotherboardFormatting.FormatCompactLogicValue(val);
					if (row.ValueLabel.text != compactStr) {
						row.ValueLabel.text = compactStr;
					}
				}
				if (row.Pinned != pinned) {
					row.Pinned = pinned;
					ScreenButtonBuilder.SetLabel(row.PinButton, pinned ? "UNPIN" : "PIN");
					ScreenButtonBuilder.SetVariant(row.PinButton, pinned ? ScreenVariant.Light : ScreenVariant.Neutral);
				}
			}
			return;
		}
		_lastLogicValuesSig = structSig;

		_logicInputs.Clear();
		_logicRows.Clear();
		UiPrimitives.ClearChildren(_logicValuesContent);

		if (entries.Count == 0) {
			CreateMutedHint(_logicValuesContent, "No logic properties");
			return;
		}

		for (int i = 0; i < entries.Count; i++) {
			var (lt, val, writable, pinned) = entries[i];
			GameObject row = ScreenBuilder.CreateRow(_logicValuesContent, $"LV_{lt}", height: 26f, spacing: 4f);

			TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(
				row.transform, HeavyMotherboardFormatting.HumaniseEnumName(lt.ToString()), 11.5f, ScreenTheme.TextPrimary, FontStyles.Normal);
			nameLbl.enableWordWrapping = false;
			nameLbl.overflowMode = TextOverflowModes.Ellipsis;
			nameLbl.raycastTarget = false;
			LayoutElement nLe = nameLbl.gameObject.AddComponent<LayoutElement>();
			nLe.preferredWidth = 0f;
			nLe.flexibleWidth = 1f;

			ScreenInlineInput rowInput = null;
			TextMeshProUGUI rowValLbl = null;
			if (writable) {
				LogicType capturedType = lt;
				rowInput = ScreenInputBuilder.CreateInlineInput(
					row.transform,
					placeholder: "0",
					initialValue: UnitFormatting.FormatLogicValue(val),
					onSubmitted: text => {
						if (MotherboardFormatting.TryParseNumericInput(text, out double parsed)) {
							_rocketBoard.LogicValueChanged((float)parsed, capturedType, devId);
							ConsoleBoardHost.NotifyDirty(_rocketBoard);
						}
					},
					height: 24f,
					fontSize: 11.5f,
					unlockCursorWhenFocused: false
				);
				rowInput.MaxLength = 14;
				rowInput.SubmitOnBlur = true;
				LayoutElement inLe = rowInput.GetComponent<LayoutElement>();
				inLe.minWidth = 64f;
				inLe.preferredWidth = 64f;
				inLe.flexibleWidth = 0f;
				_logicInputs.Add(rowInput);
			} else {
				rowValLbl = UiPrimitives.CreateLabel(
					row.transform, HeavyMotherboardFormatting.FormatCompactLogicValue(val), 11.5f, ScreenTheme.TextMuted, FontStyles.Bold);
				rowValLbl.alignment = TextAlignmentOptions.MidlineRight;
				rowValLbl.raycastTarget = false;
				LayoutElement vLe = rowValLbl.gameObject.AddComponent<LayoutElement>();
				vLe.minWidth = 60f;
				vLe.preferredWidth = 60f;
			}

			LogicType pinType = lt;
			Button pinBtn = ScreenButtonBuilder.CreateCompactButton(
				row.transform,
				pinned ? "UNPIN" : "PIN",
				() => {
					_rocketBoard.ToggleLogicValuePinState(devId, pinType);
					_lastPinsSig = string.Empty;
					ConsoleBoardHost.NotifyDirty(_rocketBoard);
				},
				width: 56f,
				height: 24f
			);
			if (pinned) {
				ScreenButtonBuilder.SetVariant(pinBtn, ScreenVariant.Light);
			}
			_logicRows.Add(new LogicValueRow {
				Type = lt,
				Input = rowInput,
				ValueLabel = rowValLbl,
				PinButton = pinBtn,
				Pinned = pinned
			});
		}
	}

	/// <summary>Rebuilds the pinned devices and logic values list for the selected rocket.</summary>
	private void RefreshPinsSubTab() {
		if (_pinsListContent == null) return;
		List<(long, LogicType)> pins = _rocketBoard._pinnedLogicValues;
		List<long> pinnedDevs = _rocketBoard._pinnedDevices;

		_sigBuilder.Clear();
		if (pinnedDevs != null) {
			for (int i = 0; i < pinnedDevs.Count; i++) {
				_sigBuilder.Append('D').Append(pinnedDevs[i]).Append(';');
			}
		}
		if (pins != null) {
			for (int i = 0; i < pins.Count; i++) {
				var (devId, lt) = pins[i];
				double val = 0.0;
				if (_rocketBoard.GetConnectedDeviceFromCurrentRocket(devId, out Device dev) && dev.CanLogicRead(lt)) {
					val = dev.GetLogicValue(lt);
				}
				_sigBuilder.Append('L').Append(devId).Append(':').Append((int)lt).Append(':')
					.Append(UnitFormatting.FormatLogicValue(val)).Append(';');
			}
		}

		string sig = _sigBuilder.ToString();
		if (sig == _lastPinsSig) return;
		_lastPinsSig = sig;

		UiPrimitives.ClearChildren(_pinsListContent);
		int total = (pinnedDevs?.Count ?? 0) + (pins?.Count ?? 0);
		if (total == 0) {
			CreateMutedHint(_pinsListContent, "Pin devices or values from DEVICES");
			return;
		}

		if (pinnedDevs != null) {
			for (int i = 0; i < pinnedDevs.Count; i++) {
				long devId = pinnedDevs[i];
				string devName = _rocketBoard.GetConnectedDeviceFromCurrentRocket(devId, out Device dev)
					? dev.DisplayName
					: $"Device #{devId}";

				GameObject row = ScreenBuilder.CreateRow(_pinsListContent, $"PinDev_{devId}", height: 26f, spacing: 4f);
				long capturedId = devId;
				Button selectBtn = ScreenListBuilder.CreateItem(
					row.transform, devName, () => {
						_rocketBoard.DeviceSelected(capturedId);
						_inspectingDevice = true;
						_rightSubTabBar?.Select(1);
						_lastDevicesSig = string.Empty;
						_lastLogicValuesSig = string.Empty;
						ConsoleBoardHost.NotifyDirty(_rocketBoard);
					}, selected: false, height: 24f);
				selectBtn.GetComponent<LayoutElement>().flexibleWidth = 1f;

				ScreenButtonBuilder.CreateCompactButton(
					row.transform, "X", () => {
						_rocketBoard.ToggleDevicePinState(capturedId);
						_lastPinsSig = string.Empty;
						_lastDevicesSig = string.Empty;
						ConsoleBoardHost.NotifyDirty(_rocketBoard);
					}, width: 24f, height: 24f);
			}
		}

		if (pins != null) {
			for (int i = 0; i < pins.Count; i++) {
				var (devId, lt) = pins[i];
				string devName = _rocketBoard.GetConnectedDeviceFromCurrentRocket(devId, out Device dev)
					? dev.DisplayName
					: $"Device #{devId}";
				string valStr = dev != null && dev.CanLogicRead(lt)
					? HeavyMotherboardFormatting.FormatCompactLogicValue(dev.GetLogicValue(lt))
					: "-";

				GameObject row = ScreenBuilder.CreateRow(_pinsListContent, $"Pin_{devId}_{lt}", height: 26f, spacing: 4f);
				TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
					row.transform, $"{devName} / {HeavyMotherboardFormatting.HumaniseEnumName(lt.ToString())}", 11.5f, ScreenTheme.TextPrimary, FontStyles.Normal);
				lbl.enableWordWrapping = false;
				lbl.overflowMode = TextOverflowModes.Ellipsis;
				lbl.raycastTarget = false;
				LayoutElement lLe = lbl.gameObject.AddComponent<LayoutElement>();
				lLe.preferredWidth = 0f;
				lLe.flexibleWidth = 1f;

				TextMeshProUGUI vLbl = UiPrimitives.CreateLabel(
					row.transform, valStr, 11.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
				vLbl.alignment = TextAlignmentOptions.MidlineRight;
				vLbl.raycastTarget = false;
				LayoutElement vLe = vLbl.gameObject.AddComponent<LayoutElement>();
				vLe.minWidth = 56f;
				vLe.preferredWidth = 56f;

				long cDev = devId;
				LogicType cType = lt;
				ScreenButtonBuilder.CreateCompactButton(
					row.transform, "X", () => {
						_rocketBoard.ToggleLogicValuePinState(cDev, cType);
						_lastPinsSig = string.Empty;
						ConsoleBoardHost.NotifyDirty(_rocketBoard);
					}, width: 24f, height: 24f);
			}
		}
	}

	/// <summary>Updates the Rocket Log sub-tab text and scrolls to the newest entry when changed.</summary>
	private void RefreshRocketLogSubTab() {
		if (_rocketLogLabel == null) return;
		string text = RocketLog.GetLogText();
		if (string.IsNullOrEmpty(text)) {
			text = "No log entries";
		}
		if (text == _lastRocketLogText) return;
		_lastRocketLogText = text;
		_rocketLogLabel.text = text;
		if (_rocketLogScroll != null) {
			Canvas.ForceUpdateCanvases();
			_rocketLogScroll.verticalNormalizedPosition = 0f;
		}
	}

	/// <summary>Toggles automatic engine shut-off on the selected rocket.</summary>
	private void OnAutoShutOffClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null) return;
		_rocketBoard.OnAutoShutOffToggled(!avionics.GetIsAutoShutOff());
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Toggles automatic landing on the selected rocket.</summary>
	private void OnAutoLandClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null) return;
		_rocketBoard.OnAutoLandToggled(!avionics.GetIsAutoLand());
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Applies the chosen atmospheric re-entry altitude profile to the selected rocket.</summary>
	private void OnReEntryProfileChanged(int index) {
		_rocketBoard.OnLandingProfileSelected(index);
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Arms rocket abandon confirmation on first click and abandons the rocket on second click.</summary>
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

	/// <summary>Invalidates the newly selected right-hand sub-tab cache to force a redraw.</summary>
	private void OnRightSubTabSelected(int index) {
		if (index == 0) _lastDevicesSig = string.Empty;
		else if (index == 1) _lastPinsSig = string.Empty;
		else _lastRocketLogText = string.Empty;
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Returns <c>true</c> while any inline logic value input is focused.</summary>
	private bool IsAnyLogicInputFocused() {
		for (int i = 0; i < _logicInputs.Count; i++) {
			if (_logicInputs[i] != null && _logicInputs[i].IsFocused) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Blurs all inline logic value inputs when leaving the Rocket tab or console.</summary>
	private void BlurRocketTabInputs() {
		for (int i = 0; i < _logicInputs.Count; i++) {
			_logicInputs[i]?.Blur();
		}
	}

	/// <summary>Formats all vanilla re-entry profiles with their target altitudes in kilometres.</summary>
	private static List<string> BuildReEntryProfileLabels() {
		List<string> labels = new();
		for (int i = 1; i < EnumCollections.ReEntryProfile.Names.Length; i++) {
			ReEntryProfile profile = EnumCollections.ReEntryProfile.Values[i];
			string name = EnumCollections.ReEntryProfile.Names[i];
			int km = Rocket.ReEntryProfiles.TryGetValue(profile, out float alt) ? Mathf.RoundToInt(alt / 1000f) : 0;
			labels.Add($"{name} ({km} km)");
		}
		return labels;
	}

	/// <summary>Overrides the label font size on a compact button.</summary>
	private static void SetCompactButtonFont(Button btn, float fontSize) {
		if (btn == null) return;
		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) {
			lbl.fontSize = fontSize;
		}
	}
}
