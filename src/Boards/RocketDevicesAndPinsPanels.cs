// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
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

/// <summary>Snapshot of a single readable or writable logic property on an onboard rocket device.</summary>
internal readonly struct RocketDeviceLogicEntry {
	public readonly LogicType Type;
	public readonly double Value;
	public readonly bool Writable;
	public readonly bool Pinned;

	/// <summary>Creates a logic property snapshot.</summary>
	public RocketDeviceLogicEntry(LogicType type, double value, bool writable, bool pinned) {
		Type = type;
		Value = value;
		Writable = writable;
		Pinned = pinned;
	}
}

/// <summary>
/// Pure query and mutation helpers for reading and updating onboard rocket device logic properties.
/// </summary>
internal static class RocketDeviceLogicQuery {
	/// <summary>Collects all readable/writable logic properties of <paramref name="selected"/> and appends their structure signature.</summary>
	public static void CollectEntries(
		RocketMotherboard board,
		ILogicable selected,
		StringBuilder sigBuilder,
		List<RocketDeviceLogicEntry> entries
	) {
		LogicType[] allTypes = EnumCollections.LogicTypes.Values;
		for (int i = 0; i < allTypes.Length; i++) {
			LogicType lt = allTypes[i];
			if (lt == LogicType.None) continue;
			bool readable = selected.CanLogicRead(lt);
			bool writable = selected.CanLogicWrite(lt);
			if (!readable && !writable) continue;

			double val = ResolveLogicValue(board, selected, lt, readable);
			bool pinned = board.IsLogicValuePinned(selected, lt);
			entries.Add(new RocketDeviceLogicEntry(lt, val, writable, pinned));
			sigBuilder.Append((int)lt).Append(writable ? 'W' : 'R').Append(';');
		}
	}

	/// <summary>Parses a numeric text input and writes it to the target rocket device logic property.</summary>
	public static void TryApplyValue(RocketMotherboard board, long devId, LogicType type, string text) {
		if (!MotherboardFormatting.TryParseNumericInput(text, out double parsed)) return;
		board.LogicValueChanged((float)parsed, type, devId);
		ConsoleBoardHost.NotifyDirty(board);
	}

	private static double ResolveLogicValue(RocketMotherboard board, ILogicable selected, LogicType type, bool readable) {
		if (!readable) return 0.0;
		if (board.SelectedDeviceLogicValues.TryGetValue((int)type, out double cached)) {
			return cached;
		}
		return selected.GetLogicValue(type);
	}
}

/// <summary>Cached widget references for a single logic value row.</summary>
internal sealed class RocketLogicValueRow {
	public ScreenInlineInput Input;
	public TextMeshProUGUI ValueLabel;
	public Button PinButton;
	public bool Pinned;
}

/// <summary>Page shell builder for <see cref="RocketLogicInspectorPanel"/>.</summary>
internal static class RocketLogicPageBuilder {
	public static (GameObject PageRoot, TextMeshProUGUI TitleLabel, RectTransform ValuesContent)
		BuildPage(Transform parent, Action onBackClicked) {
		GameObject pageRoot = ScreenBuilder.CreatePage(parent, "DeviceInspectorPage", spacing: 4f);
		pageRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		GameObject inspHeader = ScreenBuilder.CreateRow(pageRoot.transform, "InspectorHeader", height: 26f, spacing: 6f);
		TextMeshProUGUI titleLabel = RocketUiHelpers.CreateFlexEllipsisLabel(inspHeader.transform, "DEVICE", 12.5f, ScreenTheme.TextPrimary, bold: true);
		ScreenButtonBuilder.CreateCompactButton(inspHeader.transform, "BACK", onBackClicked, width: 56f, height: 24f);

		var (_, valContent, _, _) = ScreenListBuilder.Create(
			pageRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		pageRoot.SetActive(false);
		return (pageRoot, titleLabel, valContent);
	}
}

/// <summary>Logic value row builder for <see cref="RocketLogicInspectorPanel"/>.</summary>
internal static class RocketLogicInspectorBuilder {
	/// <summary>Creates a single logic-value readout or inline-edit row for <paramref name="entry"/>.</summary>
	public static RocketLogicValueRow CreateRow(
		RectTransform valuesContent,
		RocketMotherboard board,
		long devId,
		RocketDeviceLogicEntry entry,
		Action onPinsChanged,
		List<ScreenInlineInput> logicInputs
	) {
		GameObject row = ScreenBuilder.CreateRow(valuesContent, $"LV_{entry.Type}", height: 26f, spacing: 4f);
		RocketUiHelpers.CreateFlexEllipsisLabel(
			row.transform, HeavyMotherboardFormatting.HumaniseEnumName(entry.Type.ToString()), 11.5f, ScreenTheme.TextPrimary);

		ScreenInlineInput rowInput = null;
		TextMeshProUGUI rowValLbl = null;
		if (entry.Writable) {
			rowInput = CreateWritableInput(row.transform, board, devId, entry.Type, entry.Value, logicInputs);
		} else {
			rowValLbl = RocketUiHelpers.CreateRightValueLabel(
				row.transform, HeavyMotherboardFormatting.FormatCompactLogicValue(entry.Value), 11.5f, ScreenTheme.TextMuted, 60f);
		}

		Button pinBtn = CreatePinButton(row.transform, board, devId, entry.Type, entry.Pinned, onPinsChanged);
		return new RocketLogicValueRow {
			Input = rowInput,
			ValueLabel = rowValLbl,
			PinButton = pinBtn,
			Pinned = entry.Pinned
		};
	}

	private static ScreenInlineInput CreateWritableInput(
		Transform parent,
		RocketMotherboard board,
		long devId,
		LogicType type,
		double value,
		List<ScreenInlineInput> logicInputs
	) {
		LogicType capturedType = type;
		ScreenInlineInput input = ScreenInputBuilder.CreateInlineInput(
			parent,
			placeholder: "0",
			initialValue: UnitFormatting.FormatLogicValue(value),
			onSubmitted: text => RocketDeviceLogicQuery.TryApplyValue(board, devId, capturedType, text),
			height: 24f,
			fontSize: 11.5f,
			unlockCursorWhenFocused: false
		);
		input.MaxLength = 14;
		input.SubmitOnBlur = true;
		LayoutElement inLe = input.GetComponent<LayoutElement>();
		inLe.minWidth = 64f;
		inLe.preferredWidth = 64f;
		inLe.flexibleWidth = 0f;
		logicInputs.Add(input);
		return input;
	}

	private static Button CreatePinButton(
		Transform parent,
		RocketMotherboard board,
		long devId,
		LogicType type,
		bool pinned,
		Action onPinsChanged
	) {
		LogicType pinType = type;
		Button pinBtn = ScreenButtonBuilder.CreateCompactButton(
			parent,
			pinned ? "UNPIN" : "PIN",
			() => {
				board.ToggleLogicValuePinState(devId, pinType);
				onPinsChanged();
				ConsoleBoardHost.NotifyDirty(board);
			},
			width: 56f,
			height: 24f
		);
		if (pinned) {
			ScreenButtonBuilder.SetVariant(pinBtn, ScreenVariant.Light);
		}
		return pinBtn;
	}
}

/// <summary>
/// Inspector page showing readable and writable logic rows for the currently selected onboard rocket device.
/// </summary>
internal sealed class RocketLogicInspectorPanel {
	private readonly RocketMotherboard _rocketBoard;
	private readonly Action _onBackClicked;
	private readonly Action _onPinsChanged;
	private readonly StringBuilder _sigBuilder = new(256);
	private readonly List<ScreenInlineInput> _logicInputs = new();
	private readonly List<RocketLogicValueRow> _logicRows = new();

	private GameObject _pageRoot;
	private TextMeshProUGUI _deviceTitleLabel;
	private RectTransform _valuesContent;
	private string _lastSig = string.Empty;

	/// <summary>Root page GameObject for the device logic inspector.</summary>
	public GameObject PageRoot => _pageRoot;

	/// <summary>Creates a device logic inspector bound to <paramref name="board"/>.</summary>
	public RocketLogicInspectorPanel(RocketMotherboard board, Action onBackClicked, Action onPinsChanged) {
		_rocketBoard = board;
		_onBackClicked = onBackClicked;
		_onPinsChanged = onPinsChanged;
	}

	/// <summary>Builds the logic inspector page inside <paramref name="parent"/>.</summary>
	public void Build(Transform parent) {
		(_pageRoot, _deviceTitleLabel, _valuesContent) = RocketLogicPageBuilder.BuildPage(parent, _onBackClicked);
	}

	/// <summary>Invalidates the cached logic structure signature.</summary>
	public void Invalidate() {
		_lastSig = string.Empty;
	}

	/// <summary>Returns <c>true</c> while any inline logic value input is focused.</summary>
	public bool IsAnyInputFocused() {
		for (int i = 0; i < _logicInputs.Count; i++) {
			if (_logicInputs[i] != null && _logicInputs[i].IsFocused) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Blurs all inline logic value inputs.</summary>
	public void BlurInputs() {
		for (int i = 0; i < _logicInputs.Count; i++) {
			_logicInputs[i]?.Blur();
		}
	}

	/// <summary>Refreshes the title and logic rows for <paramref name="selected"/>.</summary>
	public void Refresh(ILogicable selected) {
		if (_valuesContent == null) return;
		if (selected is not Thing selectedThing) {
			RenderNoDeviceSelected();
			return;
		}

		if (_deviceTitleLabel != null && _deviceTitleLabel.text != selectedThing.DisplayName) {
			_deviceTitleLabel.text = selectedThing.DisplayName;
		}

		long devId = selectedThing.ReferenceId;
		_sigBuilder.Clear();
		_sigBuilder.Append(devId).Append('|');

		List<RocketDeviceLogicEntry> entries = new();
		RocketDeviceLogicQuery.CollectEntries(_rocketBoard, selected, _sigBuilder, entries);

		string structSig = _sigBuilder.ToString();
		if (structSig == _lastSig && _logicRows.Count == entries.Count) {
			UpdateExistingRows(entries);
			return;
		}

		_lastSig = structSig;
		RebuildRows(devId, entries);
	}

	private void RenderNoDeviceSelected() {
		if (_lastSig == "NONE") return;
		_lastSig = "NONE";
		_logicInputs.Clear();
		_logicRows.Clear();
		UiPrimitives.ClearChildren(_valuesContent);
		RocketUiHelpers.CreateMutedHint(_valuesContent, "Select a device");
	}

	private void UpdateExistingRows(List<RocketDeviceLogicEntry> entries) {
		for (int i = 0; i < entries.Count; i++) {
			RocketDeviceLogicEntry entry = entries[i];
			RocketLogicValueRow row = _logicRows[i];
			UpdateRowValue(row, entry.Value);
			UpdateRowPinState(row, entry.Pinned);
		}
	}

	private static void UpdateRowValue(RocketLogicValueRow row, double val) {
		if (row.Input != null) {
			string exactStr = UnitFormatting.FormatLogicValue(val);
			if (!row.Input.IsFocused && row.Input.Value != exactStr) {
				row.Input.SetValue(exactStr, notify: false);
			}
			return;
		}
		if (row.ValueLabel != null) {
			string compactStr = HeavyMotherboardFormatting.FormatCompactLogicValue(val);
			if (row.ValueLabel.text != compactStr) {
				row.ValueLabel.text = compactStr;
			}
		}
	}

	private static void UpdateRowPinState(RocketLogicValueRow row, bool pinned) {
		if (row.Pinned == pinned) return;
		row.Pinned = pinned;
		ScreenButtonBuilder.SetLabel(row.PinButton, pinned ? "UNPIN" : "PIN");
		ScreenButtonBuilder.SetVariant(row.PinButton, pinned ? ScreenVariant.Light : ScreenVariant.Neutral);
	}

	private void RebuildRows(long devId, List<RocketDeviceLogicEntry> entries) {
		_logicInputs.Clear();
		_logicRows.Clear();
		UiPrimitives.ClearChildren(_valuesContent);

		if (entries.Count == 0) {
			RocketUiHelpers.CreateMutedHint(_valuesContent, "No logic properties");
			return;
		}

		for (int i = 0; i < entries.Count; i++) {
			_logicRows.Add(RocketLogicInspectorBuilder.CreateRow(
				_valuesContent, _rocketBoard, devId, entries[i], _onPinsChanged, _logicInputs));
		}
	}
}

/// <summary>
/// Master-detail <c>DEVICES</c> sub-tab listing onboard rocket devices and opening
/// <see cref="RocketLogicInspectorPanel"/> on selection.
/// </summary>
internal sealed class RocketDevicesPanel {
	private readonly RocketMotherboard _rocketBoard;
	private readonly Action _onPinsChanged;
	private readonly StringBuilder _sigBuilder = new(256);
	private readonly List<Device> _sortedDevices = new();
	private readonly RocketLogicInspectorPanel _inspector;

	private GameObject _root;
	private GameObject _listPage;
	private RectTransform _listContent;
	private bool _inspectingDevice;
	private string _lastDevicesSig = string.Empty;

	/// <summary>Root GameObject for the Devices sub-tab.</summary>
	public GameObject Root => _root;

	/// <summary>Creates a devices sub-tab panel bound to <paramref name="board"/>.</summary>
	public RocketDevicesPanel(RocketMotherboard board, Action onPinsChanged) {
		_rocketBoard = board;
		_onPinsChanged = onPinsChanged;
		_inspector = new RocketLogicInspectorPanel(board, ExitInspector, onPinsChanged);
	}

	/// <summary>Builds the Devices sub-tab master-detail pages inside <paramref name="parent"/>.</summary>
	public void Build(Transform parent) {
		_root = ScreenBuilder.CreatePage(parent, "DevicesSubTab", spacing: 4f);
		_root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		_listPage = ScreenBuilder.CreatePage(_root.transform, "DevicesListPage", spacing: 4f);
		_listPage.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (_, devContent, _, _) = ScreenListBuilder.Create(
			_listPage.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_listContent = devContent;

		_inspector.Build(_root.transform);
	}

	/// <summary>Invalidates cached device list and logic inspector signatures.</summary>
	public void Invalidate() {
		_lastDevicesSig = string.Empty;
		_inspector.Invalidate();
	}

	/// <summary>Selects <paramref name="deviceId"/> and opens the logic inspector page.</summary>
	public void OpenDeviceInspector(long deviceId) {
		_rocketBoard.DeviceSelected(deviceId);
		_inspectingDevice = true;
		SyncPageVisibility();
		Invalidate();
	}

	/// <summary>Blurs any focused logic input in the inspector.</summary>
	public void BlurInputs() {
		_inspector.BlurInputs();
	}

	/// <summary>Refreshes the onboard device list and, when inspecting, the logic inspector.</summary>
	public void Refresh(ConnectedRocketInfo info) {
		if (_inspector.IsAnyInputFocused()) return;

		CollectSortedDevices(info.DownLink?.DataCableNetwork?.DeviceList);
		ILogicable selected = _rocketBoard.SelectedLogicable();
		long selectedId = selected is Thing selThing ? selThing.ReferenceId : -1L;

		string devSig = BuildDevicesSignature(_sortedDevices, selectedId);
		if (devSig != _lastDevicesSig) {
			_lastDevicesSig = devSig;
			RebuildDeviceList(_sortedDevices, selectedId);
		}

		SyncPageVisibility();
		if (_inspectingDevice) {
			_inspector.Refresh(selected);
		}
	}

	private void CollectSortedDevices(List<Device> rawDevices) {
		_sortedDevices.Clear();
		if (rawDevices == null) return;
		for (int i = 0; i < rawDevices.Count; i++) {
			Device d = rawDevices[i];
			if (d != null) {
				_sortedDevices.Add(d);
			}
		}
		_sortedDevices.Sort(CompareRocketDevices);
	}

	private int CompareRocketDevices(Device a, Device b) {
		bool aPinned = _rocketBoard.IsDevicePinned(a);
		bool bPinned = _rocketBoard.IsDevicePinned(b);
		if (aPinned != bPinned) return aPinned ? -1 : 1;
		if (a.PrefabHash != b.PrefabHash) return a.PrefabHash.CompareTo(b.PrefabHash);
		return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
	}

	private void ExitInspector() {
		_inspectingDevice = false;
		_inspector.BlurInputs();
		SyncPageVisibility();
	}

	private void SyncPageVisibility() {
		if (_listPage != null && _listPage.activeSelf == _inspectingDevice) {
			_listPage.SetActive(!_inspectingDevice);
		}
		if (_inspector.PageRoot != null && _inspector.PageRoot.activeSelf != _inspectingDevice) {
			_inspector.PageRoot.SetActive(_inspectingDevice);
		}
	}

	private string BuildDevicesSignature(List<Device> devices, long selectedId) {
		_sigBuilder.Clear();
		_sigBuilder.Append(selectedId).Append('|');
		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			_sigBuilder.Append(d.ReferenceId).Append(':').Append(d.DisplayName).Append(':')
				.Append(_rocketBoard.IsDevicePinned(d) ? '1' : '0')
				.Append(d.CanLogicWrite(LogicType.On) ? 'W' : 'R')
				.Append(d.OnOff ? '1' : '0')
				.Append(d.Powered ? '1' : '0')
				.Append(d.Error != 0 ? 'E' : '0').Append(';');
		}
		return _sigBuilder.ToString();
	}

	private void RebuildDeviceList(List<Device> devices, long selectedId) {
		UiPrimitives.ClearChildren(_listContent);
		if (devices.Count == 0) {
			RocketUiHelpers.CreateMutedHint(_listContent, "No rocket devices");
			return;
		}
		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			CreateDeviceRow(d, d.ReferenceId == selectedId);
		}
	}

	private void CreateDeviceRow(Device device, bool isSelected) {
		long refId = device.ReferenceId;
		bool pinned = _rocketBoard.IsDevicePinned(device);

		GameObject row = ScreenBuilder.CreateRow(_listContent, $"Dev_{refId}", height: 28f, spacing: 4f);
		Button selBtn = ScreenListBuilder.CreateItem(
			row.transform,
			device.DisplayName,
			() => {
				OpenDeviceInspector(refId);
				ConsoleBoardHost.NotifyDirty(_rocketBoard);
			},
			selected: isSelected,
			height: 26f
		);
		LayoutElement selLe = selBtn.GetComponent<LayoutElement>();
		selLe.preferredWidth = 0f;
		selLe.flexibleWidth = 1f;

		if (device.CanLogicWrite(LogicType.On)) {
			CreatePowerToggleButton(row.transform, device, refId);
		}

		Button pinBtn = ScreenButtonBuilder.CreateCompactButton(
			row.transform,
			pinned ? "UNPIN" : "PIN",
			() => {
				_rocketBoard.ToggleDevicePinState(refId);
				_lastDevicesSig = string.Empty;
				_onPinsChanged();
				ConsoleBoardHost.NotifyDirty(_rocketBoard);
			},
			width: 52f,
			height: 26f
		);
		if (pinned) {
			ScreenButtonBuilder.SetVariant(pinBtn, ScreenVariant.Light);
		}
	}

	private void CreatePowerToggleButton(Transform parent, Device device, long refId) {
		bool isOn = device.OnOff;
		string label = ResolvePowerLabel(device);
		Button powerBtn = ScreenButtonBuilder.CreateCompactButton(
			parent,
			label,
			() => {
				_rocketBoard.LogicValueChanged(isOn ? 0f : 1f, LogicType.On, refId);
				_lastDevicesSig = string.Empty;
				ConsoleBoardHost.NotifyDirty(_rocketBoard);
			},
			width: 42f,
			height: 26f
		);
		ScreenButtonBuilder.SetVariant(powerBtn, ResolvePowerVariant(device));
	}

	private static string ResolvePowerLabel(Device device) {
		if (!device.OnOff) return "OFF";
		return device.Error != 0 ? "ERR" : "ON";
	}

	private static ScreenVariant ResolvePowerVariant(Device device) {
		if (!device.OnOff) return ScreenVariant.Neutral;
		if (device.HasPowerState && !device.Powered) return ScreenVariant.Warning;
		return device.Error != 0 ? ScreenVariant.Danger : ScreenVariant.Success;
	}
}

/// <summary>
/// Curated <c>PINS</c> sub-tab listing pinned rocket devices and pinned live logic values.
/// </summary>
internal sealed class RocketPinsPanel {
	private readonly RocketMotherboard _rocketBoard;
	private readonly Action<long> _onOpenDevice;
	private readonly Action _onDevicesChanged;
	private readonly StringBuilder _sigBuilder = new(256);

	private GameObject _root;
	private RectTransform _listContent;
	private string _lastPinsSig = string.Empty;

	/// <summary>Root GameObject for the Pins sub-tab.</summary>
	public GameObject Root => _root;

	/// <summary>Creates a pins sub-tab panel bound to <paramref name="board"/>.</summary>
	public RocketPinsPanel(RocketMotherboard board, Action<long> onOpenDevice, Action onDevicesChanged) {
		_rocketBoard = board;
		_onOpenDevice = onOpenDevice;
		_onDevicesChanged = onDevicesChanged;
	}

	/// <summary>Builds the Pins sub-tab page inside <paramref name="parent"/>.</summary>
	public void Build(Transform parent) {
		_root = ScreenBuilder.CreatePage(parent, "PinsSubTab", spacing: 4f);
		_root.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (_, pinContent, _, _) = ScreenListBuilder.Create(
			_root.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_listContent = pinContent;
	}

	/// <summary>Invalidates the cached pins signature so the next refresh rebuilds rows.</summary>
	public void Invalidate() {
		_lastPinsSig = string.Empty;
	}

	/// <summary>Rebuilds the pinned devices and logic values list for the selected rocket.</summary>
	public void Refresh() {
		if (_listContent == null) return;
		List<long> pinnedDevs = _rocketBoard._pinnedDevices;
		List<(long, LogicType)> pins = _rocketBoard._pinnedLogicValues;

		string sig = BuildPinsSignature(pinnedDevs, pins);
		if (sig == _lastPinsSig) return;
		_lastPinsSig = sig;

		UiPrimitives.ClearChildren(_listContent);
		int total = (pinnedDevs?.Count ?? 0) + (pins?.Count ?? 0);
		if (total == 0) {
			RocketUiHelpers.CreateMutedHint(_listContent, "Pin devices or values from DEVICES");
			return;
		}

		PopulatePinnedDevices(pinnedDevs);
		PopulatePinnedValues(pins);
	}

	private string BuildPinsSignature(List<long> pinnedDevs, List<(long, LogicType)> pins) {
		_sigBuilder.Clear();
		if (pinnedDevs != null) {
			for (int i = 0; i < pinnedDevs.Count; i++) {
				_sigBuilder.Append('D').Append(pinnedDevs[i]).Append(';');
			}
		}
		if (pins != null) {
			for (int i = 0; i < pins.Count; i++) {
				var (devId, lt) = pins[i];
				double val = ReadPinnedValue(devId, lt);
				_sigBuilder.Append('L').Append(devId).Append(':').Append((int)lt).Append(':')
					.Append(UnitFormatting.FormatLogicValue(val)).Append(';');
			}
		}
		return _sigBuilder.ToString();
	}

	private double ReadPinnedValue(long devId, LogicType type) {
		if (_rocketBoard.GetConnectedDeviceFromCurrentRocket(devId, out Device dev) && dev.CanLogicRead(type)) {
			return dev.GetLogicValue(type);
		}
		return 0.0;
	}

	private void PopulatePinnedDevices(List<long> pinnedDevs) {
		if (pinnedDevs == null) return;
		for (int i = 0; i < pinnedDevs.Count; i++) {
			long devId = pinnedDevs[i];
			string devName = ResolveDeviceName(devId, out _);

			GameObject row = ScreenBuilder.CreateRow(_listContent, $"PinDev_{devId}", height: 26f, spacing: 4f);
			long capturedId = devId;
			Button selectBtn = ScreenListBuilder.CreateItem(
				row.transform, devName, () => _onOpenDevice(capturedId), selected: false, height: 24f);
			selectBtn.GetComponent<LayoutElement>().flexibleWidth = 1f;

			ScreenButtonBuilder.CreateCompactButton(
				row.transform, "X", () => {
					_rocketBoard.ToggleDevicePinState(capturedId);
					_lastPinsSig = string.Empty;
					_onDevicesChanged();
					ConsoleBoardHost.NotifyDirty(_rocketBoard);
				}, width: 24f, height: 24f);
		}
	}

	private void PopulatePinnedValues(List<(long, LogicType)> pins) {
		if (pins == null) return;
		for (int i = 0; i < pins.Count; i++) {
			var (devId, lt) = pins[i];
			string devName = ResolveDeviceName(devId, out Device dev);
			string valStr = dev != null && dev.CanLogicRead(lt)
				? HeavyMotherboardFormatting.FormatCompactLogicValue(dev.GetLogicValue(lt))
				: "-";

			GameObject row = ScreenBuilder.CreateRow(_listContent, $"Pin_{devId}_{lt}", height: 26f, spacing: 4f);
			RocketUiHelpers.CreateFlexEllipsisLabel(
				row.transform, $"{devName} / {HeavyMotherboardFormatting.HumaniseEnumName(lt.ToString())}", 11.5f, ScreenTheme.TextPrimary);
			RocketUiHelpers.CreateRightValueLabel(row.transform, valStr, 11.5f, ScreenTheme.TextPrimary, 56f);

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

	private string ResolveDeviceName(long devId, out Device device) {
		if (_rocketBoard.GetConnectedDeviceFromCurrentRocket(devId, out device)) {
			return device.DisplayName;
		}
		return $"Device #{devId}";
	}
}

/// <summary>
/// Scrollable <c>LOG</c> sub-tab displaying live <see cref="RocketLog"/> entries.
/// </summary>
internal sealed class RocketLogSubTab {
	private GameObject _root;
	private TextMeshProUGUI _logLabel;
	private ScrollRect _logScroll;
	private string _lastLogText = string.Empty;

	/// <summary>Root GameObject for the Log sub-tab.</summary>
	public GameObject Root => _root;

	/// <summary>Builds the Log sub-tab page inside <paramref name="parent"/>.</summary>
	public void Build(Transform parent) {
		_root = ScreenBuilder.CreatePage(parent, "LogSubTab", spacing: 4f);
		_root.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (logScroll, logContent, _, _) = ScreenListBuilder.Create(
			_root.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_logScroll = logScroll;
		_logLabel = UiPrimitives.CreateLabel(
			logContent, "No log entries", 11.5f, ScreenTheme.TextPrimary, FontStyles.Normal);
		_logLabel.enableWordWrapping = true;
		_logLabel.alignment = TextAlignmentOptions.TopLeft;
		_logLabel.raycastTarget = false;
		_logLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
	}

	/// <summary>Invalidates the cached log string so the next refresh updates the label.</summary>
	public void Invalidate() {
		_lastLogText = string.Empty;
	}

	/// <summary>Updates the Rocket Log sub-tab text and scrolls to the newest entry when changed.</summary>
	public void Refresh() {
		if (_logLabel == null) return;
		string text = RocketLog.GetLogText();
		if (string.IsNullOrEmpty(text)) {
			text = "No log entries";
		}
		if (text == _lastLogText) return;
		_lastLogText = text;
		_logLabel.text = text;
		if (_logScroll != null) {
			Canvas.ForceUpdateCanvases();
			_logScroll.verticalNormalizedPosition = 0f;
		}
	}
}
