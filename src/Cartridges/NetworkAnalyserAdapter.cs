// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards;
using Stationeers.ScreenKit;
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

/// <summary>Compact status category for a connected cable network device.</summary>
internal enum NetworkDeviceStatusKind : byte {
	Error,
	Off,
	Supply,
	NoPower,
	Load,
	Open,
	Closed,
	Idle
}

/// <summary>Immutable numeric snapshot of one connected device's power status.</summary>
internal readonly struct NetworkDeviceEntry {
	public readonly string Name;
	public readonly NetworkDeviceStatusKind StatusKind;
	public readonly float PowerWatts;
	public readonly bool IsSupply;
	public readonly bool IsLoad;
	public readonly bool IsAlert;

	public NetworkDeviceEntry(
		string name,
		NetworkDeviceStatusKind statusKind,
		float powerWatts,
		bool isSupply,
		bool isLoad,
		bool isAlert
	) {
		Name = name;
		StatusKind = statusKind;
		PowerWatts = powerWatts;
		IsSupply = isSupply;
		IsLoad = isLoad;
		IsAlert = isAlert;
	}
}

/// <summary>
/// UIKit screen adapter for vanilla <see cref="NetworkAnalyser"/> Tablet Cartridges.
/// Features a landscape 3-card power summary, interactive category filter tabs, sort toggle,
/// target HOLD freeze, accurate generator output (+W), OFF vs NO POWER status, and a
/// virtualised scroll list so megabase cable networks render in constant UI cost.
/// </summary>
internal sealed class NetworkAnalyserAdapter : CartridgeScreenAdapter {
	private static readonly Comparison<NetworkDeviceEntry> WattsComparer = CompareByWattsThenName;
	private static readonly Comparison<NetworkDeviceEntry> NameComparer = CompareByNameOnly;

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

	private int _cachedActualKey = int.MinValue;
	private int _cachedRequiredKey = int.MinValue;
	private int _cachedPotentialKey = int.MinValue;
	private string _cachedActualText = "0 W";
	private string _cachedRequiredText = "0 W";
	private string _cachedPotentialText = "0 W";

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public NetworkAnalyserAdapter(NetworkAnalyser cartridge) : base(cartridge) {
		_network = cartridge;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.25f;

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
			return new NetworkDeviceEntry(name, NetworkDeviceStatusKind.Error, Mathf.Max(used, generated), generated > 0.5f, used > 0.5f, isAlert: true);
		}
		if (d.HasOnOffState && !d.OnOff) {
			return new NetworkDeviceEntry(name, NetworkDeviceStatusKind.Off, 0f, d.IsPowerProvider, !d.IsPowerProvider, isAlert: false);
		}
		if (generated > 0.5f) {
			return new NetworkDeviceEntry(name, NetworkDeviceStatusKind.Supply, generated, isSupply: true, isLoad: false, isAlert: false);
		}
		return ClassifyNonGeneratingDevice(d, name, used);
	}

	private static NetworkDeviceEntry ClassifyNonGeneratingDevice(Device d, string name, float used) {
		if (d.HasPowerState && !d.Powered) {
			return new NetworkDeviceEntry(name, NetworkDeviceStatusKind.NoPower, used, d.IsPowerProvider, !d.IsPowerProvider, isAlert: true);
		}
		if (d.HasPowerState) {
			return new NetworkDeviceEntry(
				name,
				NetworkDeviceStatusKind.Load,
				used,
				isSupply: d.IsPowerProvider,
				isLoad: !d.IsPowerProvider || used > 0.5f,
				isAlert: false
			);
		}
		if (d.HasOpenState) {
			return new NetworkDeviceEntry(
				name,
				d.IsOpen ? NetworkDeviceStatusKind.Open : NetworkDeviceStatusKind.Closed,
				0f,
				false,
				false,
				false
			);
		}
		return new NetworkDeviceEntry(name, NetworkDeviceStatusKind.Idle, 0f, d.IsPowerProvider, false, false);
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
			FormatCachedWatts(_snapActual, ref _cachedActualKey, ref _cachedActualText),
			FormatCachedWatts(_snapRequired, ref _cachedRequiredKey, ref _cachedRequiredText),
			FormatCachedWatts(_snapPotential, ref _cachedPotentialKey, ref _cachedPotentialText),
			overloaded,
			fill,
			variant,
			_filteredEntries,
			GetEmptyFilterLabel(_filter)
		);
	}

	private static string FormatCachedWatts(float watts, ref int cachedKey, ref string cachedText) {
		int key = Mathf.RoundToInt(watts * 10f);
		if (key != cachedKey) {
			cachedKey = key;
			cachedText = ControlBoardFormatting.FormatPowerWatts(watts);
		}
		return cachedText;
	}

	private void PopulateAndSortFilteredEntries() {
		_filteredEntries.Clear();
		for (int i = 0; i < _allEntries.Count; i++) {
			NetworkDeviceEntry e = _allEntries[i];
			if (MatchesFilter(e)) {
				_filteredEntries.Add(e);
			}
		}

		_filteredEntries.Sort(_sortByWatts ? WattsComparer : NameComparer);
	}

	private bool MatchesFilter(NetworkDeviceEntry e) => _filter switch {
		NetworkDeviceFilter.Load => e.IsLoad,
		NetworkDeviceFilter.Supply => e.IsSupply,
		NetworkDeviceFilter.Alerts => e.IsAlert,
		_ => true
	};

	private static int CompareByWattsThenName(NetworkDeviceEntry a, NetworkDeviceEntry b) {
		int cmp = b.PowerWatts.CompareTo(a.PowerWatts);
		return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
	}

	private static int CompareByNameOnly(NetworkDeviceEntry a, NetworkDeviceEntry b) =>
		string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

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

/// <summary>
/// Pooled, layout-group-free row widget for a single visible cable network device.
/// Formats power text lazily only when the bound device's status or wattage changes.
/// </summary>
internal sealed class NetworkDeviceRow {
	public const float RowHeight = 24f;

	private bool _isActive = true;
	private int _boundIndex = -1;
	private string _boundName;
	private NetworkDeviceStatusKind _boundKind = (NetworkDeviceStatusKind)255;
	private int _boundWattsKey = int.MinValue;

	public GameObject Root;
	public RectTransform RootRect;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI StatusLabel;

	/// <summary>Creates a new recycled network device row under <paramref name="parent"/>.</summary>
	public static NetworkDeviceRow Create(Transform parent) {
		GameObject rowGo = UiPrimitives.CreateChild(parent, "NetDeviceRow", typeof(RectTransform), typeof(Image));
		RectTransform rowRt = UiPrimitives.AnchorTopStretch(rowGo.GetComponent<RectTransform>(), RowHeight);
		UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 12f, ScreenTheme.TextPrimary);
		nameLbl.alignment = TextAlignmentOptions.MidlineLeft;
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		UiPrimitives.StretchFull(nameLbl.rectTransform, new Vector2(8f, 2f), new Vector2(-88f, -2f));

		TextMeshProUGUI statusLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		statusLbl.alignment = TextAlignmentOptions.MidlineRight;
		statusLbl.enableWordWrapping = false;
		statusLbl.overflowMode = TextOverflowModes.Ellipsis;
		statusLbl.raycastTarget = false;
		RectTransform statusRt = statusLbl.rectTransform;
		statusRt.anchorMin = new Vector2(1f, 0f);
		statusRt.anchorMax = new Vector2(1f, 1f);
		statusRt.pivot = new Vector2(1f, 0.5f);
		statusRt.anchoredPosition = new Vector2(-8f, 0f);
		statusRt.sizeDelta = new Vector2(76f, 0f);

		return new NetworkDeviceRow {
			Root = rowGo,
			RootRect = rowRt,
			NameLabel = nameLbl,
			StatusLabel = statusLbl
		};
	}

	/// <summary>Positions and binds this row to <paramref name="entry"/> at <paramref name="itemIndex"/>.</summary>
	public void Bind(int itemIndex, NetworkDeviceEntry entry, float stride) {
		if (!_isActive) {
			Root.SetActive(true);
			_isActive = true;
		}
		if (_boundIndex != itemIndex) {
			_boundIndex = itemIndex;
			RootRect.anchoredPosition = new Vector2(0f, -itemIndex * stride);
		}
		if (!string.Equals(_boundName, entry.Name, StringComparison.Ordinal)) {
			_boundName = entry.Name;
			NameLabel.text = entry.Name;
		}

		int wattsKey = NeedsWattText(entry.StatusKind) ? Mathf.RoundToInt(entry.PowerWatts * 10f) : 0;
		if (_boundKind != entry.StatusKind || _boundWattsKey != wattsKey) {
			_boundKind = entry.StatusKind;
			_boundWattsKey = wattsKey;
			(string statusText, Color statusColor) = FormatStatus(entry.StatusKind, entry.PowerWatts);
			CartridgeUiHelpers.SetTextIfChanged(StatusLabel, statusText);
			CartridgeUiHelpers.SetColorIfChanged(StatusLabel, statusColor);
		}
	}

	/// <summary>Deactivates this recycled row when unused.</summary>
	public void Hide() {
		if (_isActive) {
			Root.SetActive(false);
			_isActive = false;
			_boundIndex = -1;
		}
	}

	private static bool NeedsWattText(NetworkDeviceStatusKind kind) =>
		kind is NetworkDeviceStatusKind.Supply or NetworkDeviceStatusKind.Load;

	private static (string Text, Color Color) FormatStatus(NetworkDeviceStatusKind kind, float watts) => kind switch {
		NetworkDeviceStatusKind.Error => ("ERROR", ScreenTheme.VariantDanger),
		NetworkDeviceStatusKind.Off => ("OFF", ScreenTheme.TextMuted),
		NetworkDeviceStatusKind.Supply => ("+" + ControlBoardFormatting.FormatPowerWatts(watts), ScreenTheme.VariantSuccess),
		NetworkDeviceStatusKind.NoPower => ("NO POWER", ScreenTheme.VariantWarning),
		NetworkDeviceStatusKind.Load => (
			ControlBoardFormatting.FormatPowerWatts(watts),
			watts > 0.5f ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted
		),
		NetworkDeviceStatusKind.Open => ("OPEN", ScreenTheme.TextMuted),
		NetworkDeviceStatusKind.Closed => ("CLOSED", ScreenTheme.TextMuted),
		_ => ("IDLE", ScreenTheme.TextMuted)
	};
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

/// <summary>
/// Manages the virtualised <see cref="ScrollRect"/> device list for <see cref="NetworkAnalyserView"/>,
/// recycling only enough <see cref="NetworkDeviceRow"/> widgets to cover the visible viewport.
/// </summary>
internal sealed class NetworkDeviceVirtualList {
	private const float RowSpacing = 4f;
	private const float RowStride = NetworkDeviceRow.RowHeight + RowSpacing;
	private const int OverscanRows = 1;
	private const float EmptyStateHeight = 48f;

	private readonly List<NetworkDeviceRow> _rowPool = new();
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _emptyLabel;

	private IReadOnlyList<NetworkDeviceEntry> _entries;
	private float _lastContentHeight = -1f;

	/// <summary>Scroll container hosting the virtualised device rows.</summary>
	public ScrollRect ScrollRect { get; }

	/// <summary>Builds the virtualised scroll list inside <paramref name="content"/>.</summary>
	public NetworkDeviceVirtualList(RectTransform content) {
		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollRect = scrollRect;
		_listContent = listContent;
		DisableAutomaticListLayout(_listContent);

		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "Aim at a cable", fontSize: 13f, height: EmptyStateHeight);
		UiPrimitives.AnchorTopStretch(_emptyLabel.rectTransform, EmptyStateHeight);
		SetContentHeight(EmptyStateHeight);

		ScrollRect.onValueChanged.AddListener(_ => RenderVisibleRows());
	}

	/// <summary>Scrolls the device list back to the top.</summary>
	public void ResetScroll() {
		if (ScrollRect != null) {
			ScrollRect.verticalNormalizedPosition = 1f;
		}
		if (_listContent != null) {
			_listContent.anchoredPosition = new Vector2(_listContent.anchoredPosition.x, 0f);
		}
	}

	/// <summary>Shows a centred empty-state prompt and hides all pooled device rows.</summary>
	public void ShowEmpty(string message) {
		_entries = null;
		CartridgeUiHelpers.SetActiveIfChanged(_emptyLabel.gameObject, true);
		CartridgeUiHelpers.SetTextIfChanged(_emptyLabel, message);
		SetContentHeight(EmptyStateHeight);
		HideAllRows();
	}

	/// <summary>Binds the virtualised scroll viewport to <paramref name="entries"/>.</summary>
	public void ShowEntries(IReadOnlyList<NetworkDeviceEntry> entries) {
		CartridgeUiHelpers.SetActiveIfChanged(_emptyLabel.gameObject, false);
		_entries = entries;
		RenderVisibleRows();
	}

	private void RenderVisibleRows() {
		if (_entries == null || _entries.Count == 0) {
			HideAllRows();
			return;
		}

		float viewportHeight = ScrollRect.viewport != null ? ScrollRect.viewport.rect.height : 0f;
		float scrollTop = _listContent.anchoredPosition.y;
		CartridgeFormatting.ComputeVirtualListWindow(
			scrollTop,
			viewportHeight,
			_entries.Count,
			NetworkDeviceRow.RowHeight,
			RowSpacing,
			OverscanRows,
			out int firstIndex,
			out int visibleCount,
			out float totalHeight
		);

		SetContentHeight(totalHeight);
		if (ClampScrollOverflow(scrollTop, viewportHeight, totalHeight, out float clampedScroll)) {
			CartridgeFormatting.ComputeVirtualListWindow(
				clampedScroll,
				viewportHeight,
				_entries.Count,
				NetworkDeviceRow.RowHeight,
				RowSpacing,
				OverscanRows,
				out firstIndex,
				out visibleCount,
				out _
			);
		}

		BindRowWindow(firstIndex, visibleCount);
	}

	private bool ClampScrollOverflow(float scrollTop, float viewportHeight, float totalHeight, out float clampedScroll) {
		if (viewportHeight <= 1f) {
			clampedScroll = scrollTop;
			return false;
		}
		float maxScroll = Mathf.Max(0f, totalHeight - viewportHeight);
		if (scrollTop <= maxScroll + 0.5f) {
			clampedScroll = scrollTop;
			return false;
		}
		clampedScroll = maxScroll;
		_listContent.anchoredPosition = new Vector2(_listContent.anchoredPosition.x, maxScroll);
		return true;
	}

	private void BindRowWindow(int firstIndex, int visibleCount) {
		while (_rowPool.Count < visibleCount) {
			_rowPool.Add(NetworkDeviceRow.Create(_listContent));
		}

		for (int i = 0; i < visibleCount; i++) {
			int itemIndex = firstIndex + i;
			_rowPool[i].Bind(itemIndex, _entries[itemIndex], RowStride);
		}
		for (int i = visibleCount; i < _rowPool.Count; i++) {
			_rowPool[i].Hide();
		}
	}

	private void SetContentHeight(float height) {
		if (Mathf.Abs(height - _lastContentHeight) <= 0.5f) {
			return;
		}
		_lastContentHeight = height;
		_listContent.sizeDelta = new Vector2(_listContent.sizeDelta.x, height);
	}

	private void HideAllRows() {
		for (int i = 0; i < _rowPool.Count; i++) {
			_rowPool[i].Hide();
		}
	}

	private static void DisableAutomaticListLayout(RectTransform listContent) {
		VerticalLayoutGroup vlg = listContent.GetComponent<VerticalLayoutGroup>();
		if (vlg != null) {
			vlg.enabled = false;
		}
		ContentSizeFitter fitter = listContent.GetComponent<ContentSizeFitter>();
		if (fitter != null) {
			fitter.enabled = false;
		}
	}
}

/// <summary>UIKit view hierarchy for <see cref="NetworkAnalyserAdapter"/> with virtualised device rows.</summary>
internal sealed class NetworkAnalyserView {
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
	private readonly NetworkDeviceVirtualList _deviceList;

	private int _lastTotalDeviceCount = -1;
	private string _lastCountBadgeText = string.Empty;

	/// <summary>Scroll view for the connected device list.</summary>
	public ScrollRect ScrollRect => _deviceList.ScrollRect;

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
		_deviceList = new NetworkDeviceVirtualList(content);
	}

	/// <summary>Scrolls the device list back to the top.</summary>
	public void ResetScroll() => _deviceList.ResetScroll();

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
		CartridgeUiHelpers.SetTextIfChanged(_headerTitle, "CABLE NETWORK");
		CartridgeUiHelpers.SetActiveIfChanged(_deviceCountBadge.gameObject, false);
		CartridgeUiHelpers.SetActiveIfChanged(_summaryWell, false);
		CartridgeUiHelpers.SetActiveIfChanged(_filterBar, false);
		_deviceList.ShowEmpty("Aim at a cable");
	}

	/// <summary>Displays the network summary cards, load gauge, and visible window of filtered device rows.</summary>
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
		CartridgeUiHelpers.SetTextIfChanged(_headerTitle, "CABLE NETWORK");
		CartridgeUiHelpers.SetActiveIfChanged(_deviceCountBadge.gameObject, true);
		CartridgeUiHelpers.SetTextIfChanged(_deviceCountBadge, FormatDeviceCountBadge(totalDeviceCount));

		CartridgeUiHelpers.SetActiveIfChanged(_summaryWell, true);
		CartridgeUiHelpers.SetActiveIfChanged(_filterBar, true);

		CartridgeUiHelpers.SetTextIfChanged(_usedValue, actualText);
		CartridgeUiHelpers.SetTextIfChanged(_requiredValue, requiredText);
		CartridgeUiHelpers.SetTextIfChanged(_potentialValue, potentialText);
		CartridgeUiHelpers.SetColorIfChanged(_requiredValue, overloaded ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary);

		_loadGauge.SetValue(loadFill);
		_loadGauge.SetVariant(loadVariant);

		if (entries.Count == 0) {
			_deviceList.ShowEmpty(emptyLabel);
			return;
		}

		_deviceList.ShowEntries(entries);
	}

	private string FormatDeviceCountBadge(int totalDeviceCount) {
		if (totalDeviceCount != _lastTotalDeviceCount) {
			_lastTotalDeviceCount = totalDeviceCount;
			_lastCountBadgeText = totalDeviceCount == 1 ? "1 device" : $"{totalDeviceCount} devices";
		}
		return _lastCountBadgeText;
	}
}
