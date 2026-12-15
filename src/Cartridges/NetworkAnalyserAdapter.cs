// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// UIKit screen adapter for vanilla <see cref="NetworkAnalyser"/> Tablet Cartridges.
/// Features a landscape 3-card power summary, interactive category filter tabs, sort toggle,
/// target HOLD freeze, accurate generator output (+W), and OFF vs NO POWER status.
/// </summary>
internal sealed class NetworkAnalyserAdapter : CartridgeScreenAdapter {
	/// <summary>Device filter mode for the cable network device list.</summary>
	private enum FilterMode {
		All,
		Load,
		Supply,
		Alerts
	}

	/// <summary>UI row widgets for a single connected cable network device.</summary>
	private sealed class DeviceRow {
		public GameObject Root;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI StatusLabel;
	}

	/// <summary>Immutable snapshot of one connected device's power status.</summary>
	private readonly struct DeviceEntry {
		public readonly string Name;
		public readonly string StatusText;
		public readonly Color StatusColor;
		public readonly float SortWatts;
		public readonly bool IsSupply;
		public readonly bool IsLoad;
		public readonly bool IsAlert;

		public DeviceEntry(
			string name,
			string statusText,
			Color statusColor,
			float sortWatts,
			bool isSupply,
			bool isLoad,
			bool isAlert
		) {
			Name = name;
			StatusText = statusText;
			StatusColor = statusColor;
			SortWatts = sortWatts;
			IsSupply = isSupply;
			IsLoad = isLoad;
			IsAlert = isAlert;
		}
	}

	private readonly NetworkAnalyser _network;
	private readonly List<DeviceEntry> _allEntries = new();
	private readonly List<DeviceEntry> _filteredEntries = new();
	private readonly List<DeviceRow> _rowPool = new();

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _deviceCountBadge;
	private Button _holdButton;

	private GameObject _summaryWell;
	private TextMeshProUGUI _usedValue;
	private TextMeshProUGUI _requiredValue;
	private TextMeshProUGUI _potentialValue;
	private ScreenGauge _loadGauge;

	private GameObject _filterBar;
	private Button _allTab;
	private Button _loadTab;
	private Button _supplyTab;
	private Button _alertsTab;
	private Button _sortButton;

	private RectTransform _listContent;
	private TextMeshProUGUI _emptyLabel;
	private CableNetwork _lastNetwork;

	private bool _held;
	private FilterMode _filter = FilterMode.All;
	private bool _sortByWatts = true;

	private bool _snapHasNetwork;
	private float _snapActual;
	private float _snapRequired;
	private float _snapPotential;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public NetworkAnalyserAdapter(NetworkAnalyser cartridge) : base(cartridge) {
		_network = cartridge;
	}

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(_headerTitle, _deviceCountBadge, _holdButton) = CartridgeUiHelpers.CreateHeader(content, "CABLE NETWORK", ToggleHold);

		// Compact landscape 3-card power summary + load bar.
		_summaryWell = UiPrimitives.CreateChild(
			content, "PowerSummaryWell", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(_summaryWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			_summaryWell.GetComponent<VerticalLayoutGroup>(), spacing: 5f, padding: new RectOffset(8, 8, 6, 6));
		UiPrimitives.SetFixedHeight(_summaryWell.GetComponent<LayoutElement>(), 66f, flexibleWidth: 1f);

		GameObject cardsRow = ScreenBuilder.CreateRow(_summaryWell.transform, "PowerCards", height: 38f, spacing: 5f);
		_usedValue = CartridgeUiHelpers.CreateStatCard(cardsRow.transform, "Actual", "0 W", height: 38f);
		_requiredValue = CartridgeUiHelpers.CreateStatCard(cardsRow.transform, "Required", "0 W", height: 38f);
		_potentialValue = CartridgeUiHelpers.CreateStatCard(cardsRow.transform, "Potential", "0 W", height: 38f);

		_loadGauge = ScreenDisplayBuilder.CreateGauge(
			_summaryWell.transform, initialValue: 0f, variant: ScreenVariant.Success, vertical: false, thickness: 10f);

		// Filter tabs + sort button.
		_filterBar = ScreenBuilder.CreateRow(content, "FilterBar", height: 22f, spacing: 4f);
		_allTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "All", () => SetFilter(FilterMode.All));
		_loadTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "Load", () => SetFilter(FilterMode.Load));
		_supplyTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "Supply", () => SetFilter(FilterMode.Supply));
		_alertsTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "Alerts", () => SetFilter(FilterMode.Alerts));
		_sortButton = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "W", ToggleSort, width: 38f);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollView = scrollRect;
		_listContent = listContent;

		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "Aim at a cable", fontSize: 13f, height: 48f);
		UpdateToolbarVisuals();
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_network == null) {
			return;
		}

		if (!_held) {
			CaptureSnapshot();
		}
		RenderSnapshot();
	}

	/// <summary>Samples the targeted cable network's power totals and connected device list.</summary>
	private void CaptureSnapshot() {
		CableNetwork net = _network._scannedNetwork;
		if (net != _lastNetwork) {
			_lastNetwork = net;
			if (ScrollView != null) {
				ScrollView.verticalNormalizedPosition = 1f;
			}
		}

		_allEntries.Clear();
		if (net == null) {
			_snapHasNetwork = false;
			return;
		}

		_snapHasNetwork = true;
		_snapActual = net.CurrentLoad;
		_snapRequired = net.RequiredLoad;
		_snapPotential = net.PotentialLoad;

		if (net.DeviceList == null) {
			return;
		}

		for (int i = 0; i < net.DeviceList.Count; i++) {
			Device d = net.DeviceList[i];
			if (d == null) {
				continue;
			}
			_allEntries.Add(ClassifyDevice(d, net));
		}
	}

	/// <summary>Classifies a connected device's power role, wattage draw/generation, and error state.</summary>
	private static DeviceEntry ClassifyDevice(Device d, CableNetwork net) {
		string name = d.DisplayName ?? d.PrefabName ?? "Device";
		float generated = d.GetGeneratedPower(net);
		float used = d.HasPowerState ? d.GetUsedPower(net) : 0f;

		if (d.HasErrorState && d.Error >= 1) {
			return new DeviceEntry(name, "ERROR", ScreenTheme.VariantDanger, Mathf.Max(used, generated), generated > 0.5f, used > 0.5f, isAlert: true);
		}
		if (d.HasOnOffState && !d.OnOff) {
			return new DeviceEntry(name, "OFF", ScreenTheme.TextMuted, 0f, d.IsPowerProvider, !d.IsPowerProvider, isAlert: false);
		}
		if (generated > 0.5f) {
			return new DeviceEntry(
				name,
				"+" + ControlBoardFormatting.FormatPowerWatts(generated),
				ScreenTheme.VariantSuccess,
				generated,
				isSupply: true,
				isLoad: false,
				isAlert: false
			);
		}
		if (d.HasPowerState && !d.Powered) {
			return new DeviceEntry(name, "NO POWER", ScreenTheme.VariantWarning, used, d.IsPowerProvider, !d.IsPowerProvider, isAlert: true);
		}
		if (d.HasPowerState) {
			return new DeviceEntry(
				name,
				ControlBoardFormatting.FormatPowerWatts(used),
				used > 0.5f ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted,
				used,
				isSupply: d.IsPowerProvider,
				isLoad: !d.IsPowerProvider || used > 0.5f,
				isAlert: false
			);
		}
		if (d.HasOpenState) {
			return new DeviceEntry(name, d.IsOpen ? "OPEN" : "CLOSED", ScreenTheme.TextMuted, 0f, false, false, false);
		}
		return new DeviceEntry(name, "IDLE", ScreenTheme.TextMuted, 0f, d.IsPowerProvider, false, false);
	}

	/// <summary>Applies the cached cable network snapshot to the summary header and filtered device rows.</summary>
	private void RenderSnapshot() {
		if (!_snapHasNetwork) {
			_headerTitle.text = "CABLE NETWORK";
			_deviceCountBadge.gameObject.SetActive(false);
			_summaryWell.SetActive(false);
			_filterBar.SetActive(false);
			_emptyLabel.gameObject.SetActive(true);
			_emptyLabel.text = "Aim at a cable";
			HideAllRows();
			return;
		}

		_headerTitle.text = "CABLE NETWORK";
		int totalCount = _allEntries.Count;
		_deviceCountBadge.gameObject.SetActive(true);
		_deviceCountBadge.text = totalCount == 1 ? "1 device" : $"{totalCount} devices";

		_summaryWell.SetActive(true);
		_filterBar.SetActive(true);

		_usedValue.text = ControlBoardFormatting.FormatPowerWatts(_snapActual);
		_requiredValue.text = ControlBoardFormatting.FormatPowerWatts(_snapRequired);
		_potentialValue.text = ControlBoardFormatting.FormatPowerWatts(_snapPotential);

		bool overloaded = _snapRequired > _snapPotential + 0.5f && _snapRequired > 0.5f;
		_requiredValue.color = overloaded ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;

		float fill = _snapPotential > 0.5f
			? Mathf.Clamp01(_snapActual / _snapPotential)
			: (overloaded || _snapActual > 0.5f ? 1f : 0f);
		_loadGauge.SetValue(fill);
		_loadGauge.SetVariant(overloaded ? ScreenVariant.Danger : (fill > 0.85f ? ScreenVariant.Warning : ScreenVariant.Success));

		_filteredEntries.Clear();
		for (int i = 0; i < _allEntries.Count; i++) {
			DeviceEntry e = _allEntries[i];
			bool include = _filter switch {
				FilterMode.Load => e.IsLoad,
				FilterMode.Supply => e.IsSupply,
				FilterMode.Alerts => e.IsAlert,
				_ => true
			};
			if (include) {
				_filteredEntries.Add(e);
			}
		}

		if (_sortByWatts) {
			_filteredEntries.Sort((a, b) => {
				int cmp = b.SortWatts.CompareTo(a.SortWatts);
				return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
			});
		} else {
			_filteredEntries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
		}

		bool isEmpty = _filteredEntries.Count == 0;
		_emptyLabel.gameObject.SetActive(isEmpty);
		if (isEmpty) {
			_emptyLabel.text = _filter switch {
				FilterMode.Alerts => "No alerts",
				FilterMode.Supply => "No generators",
				FilterMode.Load => "No loads",
				_ => "No devices"
			};
			HideAllRows();
			return;
		}

		while (_rowPool.Count < _filteredEntries.Count) {
			_rowPool.Add(CreateDeviceRow());
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			DeviceRow row = _rowPool[i];
			if (i >= _filteredEntries.Count) {
				row.Root.SetActive(false);
				continue;
			}
			DeviceEntry e = _filteredEntries[i];
			row.Root.SetActive(true);
			row.NameLabel.text = e.Name;
			row.StatusLabel.text = e.StatusText;
			row.StatusLabel.color = e.StatusColor;
		}
	}

	/// <summary>Toggles reading freeze so the player can inspect a network snapshot after looking away.</summary>
	private void ToggleHold() {
		_held = !_held;
		CartridgeUiHelpers.SetHoldState(_holdButton, _held);
		if (!_held) {
			CaptureSnapshot();
			RenderSnapshot();
		}
	}

	/// <summary>Switches the active device filter (All / Loads / Generators / Faults).</summary>
	private void SetFilter(FilterMode mode) {
		_filter = mode;
		if (ScrollView != null) {
			ScrollView.verticalNormalizedPosition = 1f;
		}
		UpdateToolbarVisuals();
		RenderSnapshot();
	}

	/// <summary>Toggles device list sorting between power draw and alphabetical order.</summary>
	private void ToggleSort() {
		_sortByWatts = !_sortByWatts;
		UpdateToolbarVisuals();
		RenderSnapshot();
	}

	/// <summary>Synchronises filter and sort toolbar button labels and highlights.</summary>
	private void UpdateToolbarVisuals() {
		CartridgeUiHelpers.SetSegmentedActive(_allTab, _filter == FilterMode.All);
		CartridgeUiHelpers.SetSegmentedActive(_loadTab, _filter == FilterMode.Load);
		CartridgeUiHelpers.SetSegmentedActive(_supplyTab, _filter == FilterMode.Supply);
		CartridgeUiHelpers.SetSegmentedActive(_alertsTab, _filter == FilterMode.Alerts);
		ScreenButtonBuilder.SetLabel(_sortButton, _sortByWatts ? "W" : "A-Z");
	}

	/// <summary>Deactivates all pooled network device rows before repopulating.</summary>
	private void HideAllRows() {
		for (int i = 0; i < _rowPool.Count; i++) {
			_rowPool[i].Root.SetActive(false);
		}
	}

	/// <summary>Creates a pooled network device telemetry row widget.</summary>
	private DeviceRow CreateDeviceRow() {
		GameObject rowGo = UiPrimitives.CreateChild(
			_listContent, "NetDeviceRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			rowGo.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(8, 8, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 24f, flexibleWidth: 1f);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 12f, ScreenTheme.TextPrimary);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 20f;

		TextMeshProUGUI statusLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		statusLbl.alignment = TextAlignmentOptions.MidlineRight;
		statusLbl.enableWordWrapping = false;
		statusLbl.raycastTarget = false;
		statusLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

		return new DeviceRow {
			Root = rowGo,
			NameLabel = nameLbl,
			StatusLabel = statusLbl
		};
	}
}
