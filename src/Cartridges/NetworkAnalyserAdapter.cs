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

/// <summary>Device filter mode for the cable network device list.</summary>
internal enum NetworkDeviceFilter {
	All,
	Load,
	Supply,
	Alerts
}

/// <summary>Immutable snapshot of one connected device's power status.</summary>
internal readonly struct NetworkDeviceEntry {
	public readonly string Name;
	public readonly string StatusText;
	public readonly Color StatusColor;
	public readonly float SortWatts;
	public readonly bool IsSupply;
	public readonly bool IsLoad;
	public readonly bool IsAlert;

	public NetworkDeviceEntry(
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

/// <summary>
/// UIKit screen adapter for vanilla <see cref="NetworkAnalyser"/> Tablet Cartridges.
/// Features a landscape 3-card power summary, interactive category filter tabs, sort toggle,
/// target HOLD freeze, accurate generator output (+W), and OFF vs NO POWER status.
/// </summary>
internal sealed class NetworkAnalyserAdapter : CartridgeScreenAdapter {
	private readonly NetworkAnalyser _network;
	private readonly List<NetworkDeviceEntry> _allEntries = new();
	private readonly List<NetworkDeviceEntry> _filteredEntries = new();

	private NetworkAnalyserView _view;
	private CableNetwork _lastNetwork;

	private bool _held;
	private NetworkDeviceFilter _filter = NetworkDeviceFilter.All;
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
		_view = new NetworkAnalyserView(
			content,
			onToggleHold: ToggleHold,
			onSetFilter: SetFilter,
			onToggleSort: ToggleSort
		);
		ScrollView = _view.ScrollRect;
		_view.UpdateToolbarVisuals(_filter, _sortByWatts);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_network == null || _view == null) {
			return;
		}

		if (!_held) {
			CaptureSnapshot();
		}
		RenderSnapshot();
	}

	private void CaptureSnapshot() {
		CableNetwork net = _network._scannedNetwork;
		if (net != _lastNetwork) {
			_lastNetwork = net;
			_view.ResetScroll();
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
			if (d != null) {
				_allEntries.Add(ClassifyDevice(d, net));
			}
		}
	}

	private static NetworkDeviceEntry ClassifyDevice(Device d, CableNetwork net) {
		string name = d.DisplayName ?? d.PrefabName ?? "Device";
		float generated = d.GetGeneratedPower(net);
		float used = d.HasPowerState ? d.GetUsedPower(net) : 0f;

		if (d.HasErrorState && d.Error >= 1) {
			return new NetworkDeviceEntry(name, "ERROR", ScreenTheme.VariantDanger, Mathf.Max(used, generated), generated > 0.5f, used > 0.5f, isAlert: true);
		}
		if (d.HasOnOffState && !d.OnOff) {
			return new NetworkDeviceEntry(name, "OFF", ScreenTheme.TextMuted, 0f, d.IsPowerProvider, !d.IsPowerProvider, isAlert: false);
		}
		if (generated > 0.5f) {
			return new NetworkDeviceEntry(name, "+" + ControlBoardFormatting.FormatPowerWatts(generated), ScreenTheme.VariantSuccess, generated, isSupply: true, isLoad: false, isAlert: false);
		}
		return ClassifyNonGeneratingDevice(d, name, used);
	}

	private static NetworkDeviceEntry ClassifyNonGeneratingDevice(Device d, string name, float used) {
		if (d.HasPowerState && !d.Powered) {
			return new NetworkDeviceEntry(name, "NO POWER", ScreenTheme.VariantWarning, used, d.IsPowerProvider, !d.IsPowerProvider, isAlert: true);
		}
		if (d.HasPowerState) {
			return new NetworkDeviceEntry(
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
			return new NetworkDeviceEntry(name, d.IsOpen ? "OPEN" : "CLOSED", ScreenTheme.TextMuted, 0f, false, false, false);
		}
		return new NetworkDeviceEntry(name, "IDLE", ScreenTheme.TextMuted, 0f, d.IsPowerProvider, false, false);
	}

	private void RenderSnapshot() {
		if (!_snapHasNetwork) {
			_view.ShowIdle();
			return;
		}

		bool overloaded = _snapRequired > _snapPotential + 0.5f && _snapRequired > 0.5f;
		float fill = ComputeLoadFill(_snapActual, _snapPotential, overloaded);
		ScreenVariant variant = ClassifyLoadVariant(overloaded, fill);

		PopulateAndSortFilteredEntries();
		_view.ShowNetwork(
			_allEntries.Count,
			ControlBoardFormatting.FormatPowerWatts(_snapActual),
			ControlBoardFormatting.FormatPowerWatts(_snapRequired),
			ControlBoardFormatting.FormatPowerWatts(_snapPotential),
			overloaded,
			fill,
			variant,
			_filteredEntries,
			GetEmptyFilterLabel(_filter)
		);
	}

	private void PopulateAndSortFilteredEntries() {
		_filteredEntries.Clear();
		for (int i = 0; i < _allEntries.Count; i++) {
			NetworkDeviceEntry e = _allEntries[i];
			if (MatchesFilter(e)) {
				_filteredEntries.Add(e);
			}
		}

		if (_sortByWatts) {
			_filteredEntries.Sort(CompareByWattsThenName);
		} else {
			_filteredEntries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
		}
	}

	private bool MatchesFilter(NetworkDeviceEntry e) => _filter switch {
		NetworkDeviceFilter.Load => e.IsLoad,
		NetworkDeviceFilter.Supply => e.IsSupply,
		NetworkDeviceFilter.Alerts => e.IsAlert,
		_ => true
	};

	private static int CompareByWattsThenName(NetworkDeviceEntry a, NetworkDeviceEntry b) {
		int cmp = b.SortWatts.CompareTo(a.SortWatts);
		return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
	}

	private static float ComputeLoadFill(float actual, float potential, bool overloaded) {
		if (potential > 0.5f) {
			return Mathf.Clamp01(actual / potential);
		}
		return overloaded || actual > 0.5f ? 1f : 0f;
	}

	private static ScreenVariant ClassifyLoadVariant(bool overloaded, float fill) {
		if (overloaded) return ScreenVariant.Danger;
		return fill > 0.85f ? ScreenVariant.Warning : ScreenVariant.Success;
	}

	private static string GetEmptyFilterLabel(NetworkDeviceFilter filter) => filter switch {
		NetworkDeviceFilter.Alerts => "No alerts",
		NetworkDeviceFilter.Supply => "No generators",
		NetworkDeviceFilter.Load => "No loads",
		_ => "No devices"
	};

	private void ToggleHold() {
		_held = !_held;
		_view.SetHoldState(_held);
		if (!_held) {
			CaptureSnapshot();
			RenderSnapshot();
		}
	}

	private void SetFilter(NetworkDeviceFilter mode) {
		_filter = mode;
		_view.ResetScroll();
		_view.UpdateToolbarVisuals(_filter, _sortByWatts);
		RenderSnapshot();
	}

	private void ToggleSort() {
		_sortByWatts = !_sortByWatts;
		_view.UpdateToolbarVisuals(_filter, _sortByWatts);
		RenderSnapshot();
	}
}

/// <summary>Pooled UI row widgets for a single connected cable network device.</summary>
internal sealed class NetworkDeviceRow {
	public GameObject Root;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI StatusLabel;

	/// <summary>Creates a new pooled network device row under <paramref name="parent"/>.</summary>
	public static NetworkDeviceRow Create(Transform parent) {
		GameObject rowGo = UiPrimitives.CreateChild(
			parent, "NetDeviceRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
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

		return new NetworkDeviceRow {
			Root = rowGo,
			NameLabel = nameLbl,
			StatusLabel = statusLbl
		};
	}

	/// <summary>Binds this row to <paramref name="entry"/>.</summary>
	public void Bind(NetworkDeviceEntry entry) {
		Root.SetActive(true);
		NameLabel.text = entry.Name;
		StatusLabel.text = entry.StatusText;
		StatusLabel.color = entry.StatusColor;
	}
}

/// <summary>Builds static layout panels for <see cref="NetworkAnalyserView"/>.</summary>
internal static class NetworkAnalyserLayout {
	/// <summary>Creates the 3-card power summary well and load bar.</summary>
	public static (GameObject Well, TextMeshProUGUI Used, TextMeshProUGUI Required, TextMeshProUGUI Potential, ScreenGauge Gauge) BuildSummaryWell(
		RectTransform content
	) {
		GameObject summaryWell = UiPrimitives.CreateChild(
			content, "PowerSummaryWell", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(summaryWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			summaryWell.GetComponent<VerticalLayoutGroup>(), spacing: 5f, padding: new RectOffset(8, 8, 6, 6));
		UiPrimitives.SetFixedHeight(summaryWell.GetComponent<LayoutElement>(), 66f, flexibleWidth: 1f);

		GameObject cardsRow = ScreenBuilder.CreateRow(summaryWell.transform, "PowerCards", height: 38f, spacing: 5f);
		TextMeshProUGUI used = CartridgeUiHelpers.CreateStatCard(cardsRow.transform, "Actual", "0 W", height: 38f);
		TextMeshProUGUI req = CartridgeUiHelpers.CreateStatCard(cardsRow.transform, "Required", "0 W", height: 38f);
		TextMeshProUGUI pot = CartridgeUiHelpers.CreateStatCard(cardsRow.transform, "Potential", "0 W", height: 38f);
		ScreenGauge gauge = ScreenDisplayBuilder.CreateGauge(
			summaryWell.transform, initialValue: 0f, variant: ScreenVariant.Success, vertical: false, thickness: 10f);
		return (summaryWell, used, req, pot, gauge);
	}

	/// <summary>Creates the device category filter tabs and sort toggle row.</summary>
	public static (GameObject Bar, Button AllTab, Button LoadTab, Button SupplyTab, Button AlertsTab, Button SortBtn) BuildFilterBar(
		RectTransform content,
		Action<NetworkDeviceFilter> onSetFilter,
		Action onToggleSort
	) {
		GameObject bar = ScreenBuilder.CreateRow(content, "FilterBar", height: 22f, spacing: 4f);
		Button allTab = CartridgeUiHelpers.CreateCompactButton(bar.transform, "All", () => onSetFilter(NetworkDeviceFilter.All));
		Button loadTab = CartridgeUiHelpers.CreateCompactButton(bar.transform, "Load", () => onSetFilter(NetworkDeviceFilter.Load));
		Button supplyTab = CartridgeUiHelpers.CreateCompactButton(bar.transform, "Supply", () => onSetFilter(NetworkDeviceFilter.Supply));
		Button alertsTab = CartridgeUiHelpers.CreateCompactButton(bar.transform, "Alerts", () => onSetFilter(NetworkDeviceFilter.Alerts));
		Button sortBtn = CartridgeUiHelpers.CreateCompactButton(bar.transform, "W", onToggleSort, width: 38f);
		return (bar, allTab, loadTab, supplyTab, alertsTab, sortBtn);
	}
}

/// <summary>UIKit view hierarchy for <see cref="NetworkAnalyserAdapter"/>.</summary>
internal sealed class NetworkAnalyserView {
	private readonly List<NetworkDeviceRow> _rowPool = new();
	private readonly TextMeshProUGUI _headerTitle;
	private readonly TextMeshProUGUI _deviceCountBadge;
	private readonly Button _holdButton;
	private readonly GameObject _summaryWell;
	private readonly TextMeshProUGUI _usedValue;
	private readonly TextMeshProUGUI _requiredValue;
	private readonly TextMeshProUGUI _potentialValue;
	private readonly ScreenGauge _loadGauge;
	private readonly GameObject _filterBar;
	private readonly Button _allTab;
	private readonly Button _loadTab;
	private readonly Button _supplyTab;
	private readonly Button _alertsTab;
	private readonly Button _sortButton;
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _emptyLabel;

	/// <summary>Scroll view for the connected device list.</summary>
	public ScrollRect ScrollRect { get; }

	/// <summary>Builds the Network Analyser screen inside <paramref name="content"/>.</summary>
	public NetworkAnalyserView(
		RectTransform content,
		Action onToggleHold,
		Action<NetworkDeviceFilter> onSetFilter,
		Action onToggleSort
	) {
		(_headerTitle, _deviceCountBadge, _holdButton) = CartridgeUiHelpers.CreateHeader(content, "CABLE NETWORK", onToggleHold);
		(_summaryWell, _usedValue, _requiredValue, _potentialValue, _loadGauge) = NetworkAnalyserLayout.BuildSummaryWell(content);
		(_filterBar, _allTab, _loadTab, _supplyTab, _alertsTab, _sortButton) = NetworkAnalyserLayout.BuildFilterBar(content, onSetFilter, onToggleSort);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollRect = scrollRect;
		_listContent = listContent;
		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "Aim at a cable", fontSize: 13f, height: 48f);
	}

	/// <summary>Scrolls the device list back to the top.</summary>
	public void ResetScroll() {
		if (ScrollRect != null) {
			ScrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Updates the HOLD/LIVE button visual state.</summary>
	public void SetHoldState(bool held) => CartridgeUiHelpers.SetHoldState(_holdButton, held);

	/// <summary>Synchronises filter and sort toolbar button labels and highlights.</summary>
	public void UpdateToolbarVisuals(NetworkDeviceFilter filter, bool sortByWatts) {
		CartridgeUiHelpers.SetSegmentedActive(_allTab, filter == NetworkDeviceFilter.All);
		CartridgeUiHelpers.SetSegmentedActive(_loadTab, filter == NetworkDeviceFilter.Load);
		CartridgeUiHelpers.SetSegmentedActive(_supplyTab, filter == NetworkDeviceFilter.Supply);
		CartridgeUiHelpers.SetSegmentedActive(_alertsTab, filter == NetworkDeviceFilter.Alerts);
		ScreenButtonBuilder.SetLabel(_sortButton, sortByWatts ? "W" : "A-Z");
	}

	/// <summary>Shows the idle prompt when no cable network is targeted.</summary>
	public void ShowIdle() {
		_headerTitle.text = "CABLE NETWORK";
		_deviceCountBadge.gameObject.SetActive(false);
		_summaryWell.SetActive(false);
		_filterBar.SetActive(false);
		_emptyLabel.gameObject.SetActive(true);
		_emptyLabel.text = "Aim at a cable";
		HideAllRows();
	}

	/// <summary>Displays the network summary cards, load gauge, and filtered device rows.</summary>
	public void ShowNetwork(
		int totalDeviceCount,
		string actualText,
		string requiredText,
		string potentialText,
		bool overloaded,
		float loadFill,
		ScreenVariant loadVariant,
		List<NetworkDeviceEntry> entries,
		string emptyLabel
	) {
		_headerTitle.text = "CABLE NETWORK";
		_deviceCountBadge.gameObject.SetActive(true);
		_deviceCountBadge.text = totalDeviceCount == 1 ? "1 device" : $"{totalDeviceCount} devices";

		_summaryWell.SetActive(true);
		_filterBar.SetActive(true);

		_usedValue.text = actualText;
		_requiredValue.text = requiredText;
		_potentialValue.text = potentialText;
		_requiredValue.color = overloaded ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;

		_loadGauge.SetValue(loadFill);
		_loadGauge.SetVariant(loadVariant);

		if (entries.Count == 0) {
			_emptyLabel.gameObject.SetActive(true);
			_emptyLabel.text = emptyLabel;
			HideAllRows();
			return;
		}

		_emptyLabel.gameObject.SetActive(false);
		RenderRows(entries);
	}

	private void RenderRows(List<NetworkDeviceEntry> entries) {
		while (_rowPool.Count < entries.Count) {
			_rowPool.Add(NetworkDeviceRow.Create(_listContent));
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			if (i >= entries.Count) {
				_rowPool[i].Root.SetActive(false);
			} else {
				_rowPool[i].Bind(entries[i]);
			}
		}
	}

	private void HideAllRows() {
		for (int i = 0; i < _rowPool.Count; i++) {
			_rowPool[i].Root.SetActive(false);
		}
	}
}
