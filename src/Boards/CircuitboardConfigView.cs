// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Console = Assets.Scripts.Objects.Electrical.Console;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Shared UIKit configuration screen (<c>Screens[1]</c>) for adapted <see cref="Circuitboard"/> boards.
/// Provides optional board-specific settings controls, filter input, master/slave status, and a scrollable
/// list of linkable devices routed through vanilla multiplayer <see cref="Motherboard.UseComputer"/> commands.
/// </summary>
internal sealed class CircuitboardConfigView {
	private readonly Circuitboard _board;
	private readonly ConsoleBoardAdapter _adapter;
	private readonly CircuitboardConfigDeviceQuery _query;

	private RectTransform _contentRoot;
	private GameObject _wideToolbar;
	private GameObject _filterRow;
	private GameObject _listFrame;
	private bool _hasExtras;
	private bool _isWideLayout;

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _linkedCountBadge;
	private GameObject _slaveBanner;
	private TextMeshProUGUI _slaveBannerText;
	private GameObject _extrasRow;
	private CircuitboardConfigFilterBar _filterBar;
	private RectTransform _listContent;
	private TextMeshProUGUI _emptyLabel;

	private readonly List<GameObject> _rowObjects = new();
	private string _lastSignature = string.Empty;

	/// <summary>
	/// Creates a configuration view bound to <paramref name="board"/> and its <paramref name="adapter"/>.
	/// </summary>
	public CircuitboardConfigView(Circuitboard board, ConsoleBoardAdapter adapter) {
		_board = board;
		_adapter = adapter;
		_query = new CircuitboardConfigDeviceQuery(board, adapter);
	}

	/// <summary>
	/// Builds the configuration view inside <paramref name="content"/>.
	/// </summary>
	public void Build(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _linkedCountBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, "CONFIG", "0 linked", height: 28f, titleSize: 16f, badgeSize: 13f, rowName: "ConfigHeader");

		(_slaveBanner, _slaveBannerText) = CircuitboardConfigLayoutHelper.CreateSlaveBanner(content);
		BuildExtrasRow(content);
		_filterBar = new CircuitboardConfigFilterBar(content, _board.FilterString ?? string.Empty, _query.SubmitFilter, _query.ClearFilter);
		_filterRow = _filterBar.Row;
		(_listFrame, _listContent, _emptyLabel) = CircuitboardConfigLayoutHelper.CreateDeviceList(content);

		// Single horizontal toolbar activated on wide (2x1) consoles when board settings exist:
		// board settings on the left, device filter on the right, above a 2-column device grid.
		_wideToolbar = ScreenBuilder.CreateRow(content, "ConfigWideToolbar", height: 34f, spacing: 10f);
		_wideToolbar.SetActive(false);
	}

	/// <summary>Adapts the config screen layout for wide (2x1) consoles.</summary>
	public void OnViewportResized(Vector2 virtualSize) {
		if (_wideToolbar == null || _listFrame == null || _filterRow == null) {
			return;
		}

		bool isWide = CircuitboardConfigLayoutHelper.IsWideViewport(virtualSize);
		bool layoutChanged = isWide != _isWideLayout;
		_isWideLayout = isWide;

		bool useCombinedToolbar = isWide && _hasExtras;
		_wideToolbar.SetActive(useCombinedToolbar);
		CircuitboardConfigLayoutHelper.ApplyToolbarLayout(
			_contentRoot, _wideToolbar, _slaveBanner, _extrasRow, _filterRow, _listFrame, useCombinedToolbar);

		if (layoutChanged) {
			Invalidate();
		}
	}

	/// <summary>Releases keyboard focus on the inline filter input if currently active.</summary>
	public void BlurInputs() => _filterBar?.BlurInputs();

	/// <summary>Forces the device list to rebuild on the next <see cref="Refresh"/> call.</summary>
	public void Invalidate() => _lastSignature = string.Empty;

	/// <summary>
	/// Synchronises the configuration UI with the board's current network, linked devices, and filter state.
	/// </summary>
	public void Refresh() {
		if (_board == null) {
			return;
		}

		UpdateHeaderAndBanner(out bool isEnslaved);
		string filter = _board.FilterString ?? string.Empty;
		_filterBar?.Refresh(filter, isEnslaved);

		if (_extrasRow != null && _extrasRow.activeSelf) {
			_adapter.RefreshConfigExtras();
		}

		RebuildDeviceListIfChanged(filter, isEnslaved);
	}

	private void BuildExtrasRow(RectTransform content) {
		_extrasRow = ScreenBuilder.CreateRow(content, "BoardExtras", height: 34f, spacing: 6f);
		RectTransform extrasRect = _extrasRow.GetComponent<RectTransform>();
		_adapter.BuildConfigExtras(extrasRect);
		_hasExtras = extrasRect.childCount > 0;
		if (!_hasExtras) {
			_extrasRow.SetActive(false);
		}
	}

	private void UpdateHeaderAndBanner(out bool isEnslaved) {
		string customTitle = ScreenBuilder.GetCustomThingTitle(_board.ParentComputer?.AsThing());
		_headerTitle.text = string.IsNullOrEmpty(customTitle) ? "CONFIG" : $"{customTitle} : CONFIG";

		isEnslaved = _board.MasterMotherboard != null;
		_slaveBanner.SetActive(isEnslaved);
		if (isEnslaved) {
			string masterName = _board.MasterMotherboard.ParentComputer?.AsThing()?.DisplayName ?? "Master Console";
			_slaveBannerText.text = $"Controlled by {masterName}";
		}

		int linkedCount = _board.LinkedDevices != null ? _board.LinkedDevices.Count : 0;
		_linkedCountBadge.text = linkedCount == 1 ? "1 linked" : $"{linkedCount} linked";
	}

	/// <summary>Rebuilds the device list rows only when candidates, names, or link states changed.</summary>
	private void RebuildDeviceListIfChanged(string filter, bool isEnslaved) {
		IReadOnlyList<Device> candidates = _query.CollectCandidates(filter, isEnslaved);
		string signature = _query.BuildSignature(candidates, filter, isEnslaved);
		if (signature == _lastSignature) {
			return;
		}
		_lastSignature = signature;

		CircuitboardConfigLayoutHelper.DestroyRowObjects(_rowObjects);
		if (candidates.Count == 0) {
			_emptyLabel.gameObject.SetActive(true);
			_emptyLabel.text = string.IsNullOrEmpty(filter) ? "No devices" : $"No match for \"{filter}\".";
			return;
		}

		_emptyLabel.gameObject.SetActive(false);
		PopulateDeviceRows(candidates, isEnslaved);
	}

	private void PopulateDeviceRows(IReadOnlyList<Device> candidates, bool isEnslaved) {
		if (_isWideLayout) {
			ScreenListBuilder.PopulateTwoColumn(
				_listContent,
				candidates,
				(parent, device) => CreateDeviceRow(parent, device, isEnslaved, trackObject: false),
				_rowObjects,
				rowHeight: 32f,
				spacing: 6f,
				rowPrefix: "DevicePair"
			);
			return;
		}

		for (int i = 0; i < candidates.Count; i++) {
			CreateDeviceRow(_listContent, candidates[i], isEnslaved, trackObject: true);
		}
	}

	private void CreateDeviceRow(Transform parent, Device device, bool isEnslaved, bool trackObject) {
		string tag = _query.GetDeviceStateTag(device);
		bool isConsoleLinkTag = tag is "MASTER" or "SLAVE" or "BUSY_MASTER" or "BUSY_SLAVE" or "MAKE_SLAVE";
		ConfigDeviceBadge? badge = isConsoleLinkTag ? null : _adapter.DescribeConfigDevice(device);
		GameObject rowGo = CircuitboardConfigRowFactory.CreateDeviceRow(
			parent,
			device,
			tag,
			badge,
			isEnslaved,
			() => {
				_query.ToggleDeviceLink(device);
				Invalidate();
			}
		);
		if (trackObject) {
			_rowObjects.Add(rowGo);
		}
	}
}

/// <summary>
/// Device discovery, state-tag classification, signature generation, and vanilla command dispatch
/// for <see cref="CircuitboardConfigView"/>.
/// </summary>
internal sealed class CircuitboardConfigDeviceQuery {
	private readonly Circuitboard _board;
	private readonly ConsoleBoardAdapter _adapter;
	private readonly List<Device> _candidates = new();
	private readonly HashSet<Device> _seenDevices = new();
	private readonly StringBuilder _signatureBuilder = new();

	public CircuitboardConfigDeviceQuery(Circuitboard board, ConsoleBoardAdapter adapter) {
		_board = board;
		_adapter = adapter;
	}

	/// <summary>Populates and returns sorted network and linked devices matching <paramref name="filter"/>.</summary>
	public IReadOnlyList<Device> CollectCandidates(string filter, bool isEnslaved) {
		_candidates.Clear();
		if (_board.ParentComputer == null) {
			return _candidates;
		}

		Device selfDevice = _board.ParentComputer.AsDevice();
		if (isEnslaved) {
			AddMasterDeviceIfPresent(selfDevice);
			return _candidates;
		}

		_seenDevices.Clear();
		CollectNetworkCandidates(selfDevice, filter);
		CollectLinkedCandidates(selfDevice, filter);
		_candidates.Sort(CompareCandidates);
		return _candidates;
	}

	/// <summary>Builds a compact state signature so UI rows are only rebuilt on real changes.</summary>
	public string BuildSignature(IReadOnlyList<Device> candidates, string filter, bool isEnslaved) {
		_signatureBuilder.Clear();
		_signatureBuilder.Append(isEnslaved ? 'S' : 'M').Append('|').Append(filter).Append('|');
		for (int i = 0; i < candidates.Count; i++) {
			Device d = candidates[i];
			ConfigDeviceBadge? badge = _adapter.DescribeConfigDevice(d);
			_signatureBuilder.Append(d.ReferenceId).Append(':')
				.Append(d.DisplayName).Append(':')
				.Append(GetDeviceStateTag(d));
			if (badge.HasValue) {
				_signatureBuilder.Append(':').Append(badge.Value.RoleText).Append(':').Append(badge.Value.CanInteract ? '1' : '0');
			}
			_signatureBuilder.Append(';');
		}
		return _signatureBuilder.ToString();
	}

	/// <summary>Returns a compact status tag describing how <paramref name="device"/> relates to this board.</summary>
	public string GetDeviceStateTag(Device device) {
		if (device is Console console && _board.IsEnslaveable(console)) {
			string consoleTag = GetConsoleLinkTag(console.CurrentMotherboard);
			if (consoleTag != null) {
				return consoleTag;
			}
		}

		if (!IsLinked(device)) {
			return "AVAIL";
		}
		return _board.IsDeviceConnected(device) ? "LINKED" : "OFFLINE";
	}

	/// <summary>Sends a vanilla filter-string update to the board and all multiplayer peers.</summary>
	public void SubmitFilter(string value) {
		if (_board == null) {
			return;
		}
		string cleaned = (value ?? string.Empty).Trim().ToLowerInvariant();
		if (string.IsNullOrEmpty(cleaned)) {
			ClearFilter();
			return;
		}
		Motherboard.UseComputer(16, _board.ReferenceId, _board.ReferenceId, -1, sendToAll: true, cleaned);
	}

	/// <summary>Clears the board's active device filter string.</summary>
	public void ClearFilter() {
		if (_board != null) {
			Motherboard.UseComputer(17, _board.ReferenceId, _board.ReferenceId, -1, sendToAll: true);
		}
	}

	/// <summary>Toggles linking or master/slave binding for <paramref name="device"/> via vanilla commands.</summary>
	public void ToggleDeviceLink(Device device) {
		if (_board == null || device == null) {
			return;
		}

		// Route slave links through vanilla AddSlave (7) / RemoveSlave (8) without adding the slave console
		// into LinkedDevices (which would otherwise let PowerControl toggle its own slave console).
		if (device is Console console && _board.IsEnslaveable(console)) {
			ToggleSlaveLink(console, device);
			return;
		}

		int command = IsLinked(device) ? 2 : 1;
		Motherboard.UseComputer(command, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
		ConsoleBoardHost.NotifyDirty(_board);
	}

	private void ToggleSlaveLink(Console console, Device device) {
		if (console.CurrentMotherboard != null && _board == console.CurrentMotherboard.MasterMotherboard) {
			Motherboard.UseComputer(8, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
			if (IsLinked(device)) {
				Motherboard.UseComputer(2, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
			}
		} else {
			Motherboard.UseComputer(7, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
		}
		ConsoleBoardHost.NotifyDirty(_board);
		ConsoleBoardHost.NotifyDirty(console.CurrentMotherboard);
	}

	private void AddMasterDeviceIfPresent(Device selfDevice) {
		Device masterDevice = _board.MasterMotherboard?.ParentComputer?.AsDevice();
		if (masterDevice != null && masterDevice != selfDevice) {
			_candidates.Add(masterDevice);
		}
	}

	private void CollectNetworkCandidates(Device selfDevice, string filter) {
		var network = _board.ParentComputer.DataCable?.CableNetwork;
		if (network == null) {
			return;
		}
		var networkDevices = network.DataDeviceList;
		for (int i = 0; i < networkDevices.Count; i++) {
			TryAddCandidate(networkDevices[i], selfDevice, filter);
		}
	}

	private void CollectLinkedCandidates(Device selfDevice, string filter) {
		if (_board.LinkedDevices == null) {
			return;
		}
		for (int i = 0; i < _board.LinkedDevices.Count; i++) {
			TryAddCandidate(_board.LinkedDevices[i], selfDevice, filter);
		}
	}

	private void TryAddCandidate(Device device, Device selfDevice, string filter) {
		if (device == null || device == selfDevice || !_seenDevices.Add(device)) {
			return;
		}
		if (!CanShowCandidate(device) || !MatchesFilter(device, filter)) {
			return;
		}
		_candidates.Add(device);
	}

	private bool CanShowCandidate(Device device) =>
		IsLinked(device)
		|| (device is Console console && _board.IsEnslaveable(console))
		|| _board.CanDeviceLink(device);

	private static bool MatchesFilter(Device device, string filter) {
		if (string.IsNullOrEmpty(filter)) {
			return true;
		}
		string name = device.DisplayName ?? string.Empty;
		return name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private int CompareCandidates(Device a, Device b) {
		bool aLinked = IsDeviceHighlighted(a);
		bool bLinked = IsDeviceHighlighted(b);
		if (aLinked != bLinked) {
			return aLinked ? -1 : 1;
		}
		return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
	}

	private bool IsDeviceHighlighted(Device device) {
		if (IsLinked(device)) {
			return true;
		}
		if (device is Console console && console.CurrentMotherboard != null) {
			return console.CurrentMotherboard == _board.MasterMotherboard
				|| console.CurrentMotherboard.MasterMotherboard == _board;
		}
		return false;
	}

	private bool IsLinked(Device device) =>
		_board.LinkedDevices != null && _board.LinkedDevices.Contains(device);

	private string GetConsoleLinkTag(Motherboard other) {
		if (other == null) {
			return null;
		}
		if (other == _board.MasterMotherboard) {
			return "MASTER";
		}
		if (other.MasterMotherboard == _board) {
			return "SLAVE";
		}
		if (other.Slaves != null && other.Slaves.Count > 0) {
			return "BUSY_MASTER";
		}
		return other.MasterMotherboard != null ? "BUSY_SLAVE" : "MAKE_SLAVE";
	}
}

/// <summary>
/// Layout, banner, and list container helpers for <see cref="CircuitboardConfigView"/>.
/// </summary>
internal static class CircuitboardConfigLayoutHelper {
	/// <summary>Creates the scrollable device list container and its empty-state label.</summary>
	public static (GameObject ListFrame, RectTransform ListContent, TextMeshProUGUI EmptyLabel) CreateDeviceList(RectTransform content) {
		var (listScroll, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		GameObject listFrame = listScroll.transform.parent.gameObject;
		TextMeshProUGUI emptyLabel = CreateEmptyLabel(listContent);
		return (listFrame, listContent, emptyLabel);
	}

	/// <summary>Returns whether <paramref name="virtualSize"/> classifies as a wide (2x1) screen.</summary>
	public static bool IsWideViewport(Vector2 virtualSize) =>
		ScreenViewportScaler.ClassifyAspect(virtualSize) == ScreenAspectLayout.Wide;

	/// <summary>Reparents toolbar rows for wide or stacked config layouts.</summary>
	public static void ApplyToolbarLayout(
		RectTransform contentRoot,
		GameObject wideToolbar,
		GameObject slaveBanner,
		GameObject extrasRow,
		GameObject filterRow,
		GameObject listFrame,
		bool useCombinedToolbar
	) {
		if (useCombinedToolbar) {
			ScreenLayoutBuilder.ReparentInOrder(wideToolbar.transform, 0, extrasRow.transform, filterRow.transform);
			ScreenLayoutBuilder.ReparentInOrder(contentRoot, 1, slaveBanner.transform, wideToolbar.transform, listFrame.transform);
			SetFlexibleWidth(extrasRow, 1.15f);
			SetFlexibleWidth(filterRow, 0.85f);
			return;
		}

		ScreenLayoutBuilder.ReparentInOrder(
			contentRoot, 1, slaveBanner.transform, extrasRow.transform, filterRow.transform, listFrame.transform);
		SetFlexibleWidth(extrasRow, 1f);
		SetFlexibleWidth(filterRow, 1f);
	}

	/// <summary>Destroys all tracked device row objects and clears the list.</summary>
	public static void DestroyRowObjects(List<GameObject> rowObjects) {
		for (int i = 0; i < rowObjects.Count; i++) {
			if (rowObjects[i] != null) {
				UnityEngine.Object.Destroy(rowObjects[i]);
			}
		}
		rowObjects.Clear();
	}

	private static void SetFlexibleWidth(GameObject row, float width) {
		LayoutElement le = row.GetComponent<LayoutElement>();
		if (le != null) {
			le.flexibleWidth = width;
		}
	}

	/// <summary>Creates the enslaved-console notice banner (hidden by default).</summary>
	public static (GameObject Banner, TextMeshProUGUI Label) CreateSlaveBanner(RectTransform content) {
		GameObject banner = UiPrimitives.CreateChild(
			content, "SlaveBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(
			banner.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.VariantWarning, raycastTarget: false);
		UiPrimitives.SetFixedHeight(banner.GetComponent<LayoutElement>(), 30f, flexibleWidth: 1f);
		TextMeshProUGUI label = UiPrimitives.CreateCenteredLabel(
			banner.transform, string.Empty, 13f, ScreenTheme.TextDark, paddingX: 8f, paddingY: 2f, style: FontStyles.Bold);
		banner.SetActive(false);
		return (banner, label);
	}

	private static TextMeshProUGUI CreateEmptyLabel(Transform listContent) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(listContent, "No devices", 13f, ScreenTheme.TextMuted);
		label.alignment = TextAlignmentOptions.Center;
		label.enableWordWrapping = true;
		label.raycastTarget = false;
		LayoutElement emptyLe = label.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 48f;
		label.gameObject.SetActive(false);
		return label;
	}
}

/// <summary>
/// Interactive device row factory for <see cref="CircuitboardConfigView"/>.
/// </summary>
internal static class CircuitboardConfigRowFactory {
	/// <summary>Instantiates a single interactive device row in the scrollable list.</summary>
	public static GameObject CreateDeviceRow(
		Transform parent,
		Device device,
		string tag,
		ConfigDeviceBadge? badge,
		bool isEnslaved,
		Action onClicked
	) {
		bool interactable = !isEnslaved
			&& tag is not ("MASTER" or "BUSY_MASTER" or "BUSY_SLAVE")
			&& (!badge.HasValue || badge.Value.CanInteract);

		(string statusText, Color statusColor, Color rowTint) = ResolveRowVisuals(tag, badge);

		GameObject rowGo = UiPrimitives.CreateChild(
			parent, $"Device_{device.ReferenceId}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 32f, flexibleWidth: 1f);

		ColorBlock colors = ScreenTheme.InteractiveColors(ScreenVariant.Neutral);
		colors.normalColor = rowTint;
		colors.highlightedColor = Color.Lerp(rowTint, ScreenTheme.RowHoverFill, 0.55f);
		colors.pressedColor = Color.Lerp(rowTint, Color.black, 0.2f);
		colors.selectedColor = rowTint;

		Button button = UiPrimitives.ConfigureButton(rowGo.GetComponent<Button>(), bg, colors, () => onClicked());
		button.interactable = interactable;
		ScreenAudio.Attach(rowGo);

		GameObject inner = ScreenBuilder.CreateRow(rowGo.transform, "Inner", height: 32f, spacing: 6f);
		UiPrimitives.StretchFull(inner.GetComponent<RectTransform>(), new Vector2(10f, 0f), new Vector2(-10f, 0f));

		TextMeshProUGUI nameLabel = UiPrimitives.CreateLabel(
			inner.transform, device.DisplayName ?? device.PrefabName, 14f, ScreenTheme.TextPrimary);
		nameLabel.enableWordWrapping = false;
		nameLabel.overflowMode = TextOverflowModes.Ellipsis;
		nameLabel.raycastTarget = false;
		LayoutElement nameLe = nameLabel.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 32f;

		TextMeshProUGUI statusLabel = UiPrimitives.CreateLabel(
			inner.transform, statusText, 12f, statusColor, FontStyles.Bold);
		statusLabel.alignment = TextAlignmentOptions.MidlineRight;
		statusLabel.enableWordWrapping = false;
		statusLabel.raycastTarget = false;
		LayoutElement statusLe = statusLabel.gameObject.AddComponent<LayoutElement>();
		statusLe.preferredHeight = 32f;

		return rowGo;
	}

	private static (string StatusText, Color StatusColor, Color RowTint) ResolveRowVisuals(string tag, ConfigDeviceBadge? badge) {
		(string statusText, Color statusColor, Color rowTint) = tag switch {
			"LINKED" => ("LINKED", ScreenTheme.VariantSuccess, UiTheme.Rgb(42, 68, 46)),
			"OFFLINE" => ("OFFLINE", ScreenTheme.VariantWarning, UiTheme.Rgb(68, 56, 36)),
			"MASTER" => ("MASTER", ScreenTheme.VariantWarning, ScreenTheme.RowFill),
			"SLAVE" => ("SLAVE", ScreenTheme.TextPrimary, UiTheme.Rgb(58, 58, 62)),
			"BUSY_MASTER" => ("MASTER", ScreenTheme.TextMuted, ScreenTheme.RowFill),
			"BUSY_SLAVE" => ("SLAVE", ScreenTheme.TextMuted, ScreenTheme.RowFill),
			"MAKE_SLAVE" => ("LINK SLAVE", ScreenTheme.TextPrimary, ScreenTheme.RowFill),
			_ => ("ADD", ScreenTheme.TextMuted, ScreenTheme.RowFill)
		};

		if (badge.HasValue && !string.IsNullOrEmpty(badge.Value.RoleText)) {
			if (tag == "OFFLINE") {
				statusText = $"{badge.Value.RoleText} | OFFLINE";
				statusColor = ScreenTheme.VariantWarning;
			} else {
				statusText = badge.Value.RoleText;
				statusColor = badge.Value.RoleColor;
			}
		}

		return (statusText, statusColor, rowTint);
	}
}

/// <summary>
/// Inline filter prompt and clear button bar for <see cref="CircuitboardConfigView"/>.
/// </summary>
internal sealed class CircuitboardConfigFilterBar {
	private readonly Button _filterButton;
	private readonly ScreenInlineInput _inlineInput;
	private readonly Button _clearButton;

	/// <summary>Root GameObject for the filter bar row.</summary>
	public GameObject Row { get; }

	/// <summary>Creates the filter bar inside <paramref name="content"/>.</summary>
	public CircuitboardConfigFilterBar(
		RectTransform content,
		string initialFilter,
		Action<string> onSubmitted,
		Action onClear
	) {
		Row = ScreenBuilder.CreateRow(content, "FilterRow", height: 32f, spacing: 6f);
		(_filterButton, _) = ScreenInputBuilder.CreatePrompt(
			Row.transform,
			promptTitle: "Filter Devices",
			placeholder: "Filter devices...",
			initialValue: initialFilter,
			onSubmitted: onSubmitted,
			height: 32f
		);
		_inlineInput = _filterButton != null ? _filterButton.GetComponent<ScreenInlineInput>() : null;
		_clearButton = ScreenButtonBuilder.Create(
			Row.transform, "Clear", onClear, height: 32f, width: 64f, variant: ScreenVariant.Neutral);
	}

	/// <summary>Releases keyboard focus if the inline filter input is active.</summary>
	public void BlurInputs() {
		if (_inlineInput != null && _inlineInput.IsFocused) {
			_inlineInput.Blur(submit: false, silent: true);
		}
	}

	/// <summary>Synchronises the filter text and enabled states with the board.</summary>
	public void Refresh(string filter, bool isEnslaved) {
		if (isEnslaved) {
			BlurInputs();
		}

		if (_filterButton != null) {
			bool isEditingInline = _inlineInput != null && _inlineInput.IsFocused;
			if (!isEditingInline && !string.Equals(ScreenInputBuilder.GetPromptValue(_filterButton), filter, StringComparison.Ordinal)) {
				ScreenInputBuilder.SetPromptValue(_filterButton, filter);
			}
			_filterButton.interactable = !isEnslaved;
		}

		if (_clearButton != null) {
			_clearButton.gameObject.SetActive(!string.IsNullOrEmpty(filter));
			_clearButton.interactable = !isEnslaved;
		}
	}
}
