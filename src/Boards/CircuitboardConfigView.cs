// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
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
			ScreenListBuilder.CreateMultiColumnGrid(
				_listContent,
				candidates,
				columns: 2,
				rowPrefix: "DevicePair",
				rowHeight: 32f,
				spacing: 6f,
				renderCell: (parent, device) => CreateDeviceRow(parent, device, isEnslaved, trackObject: false),
				createdRows: _rowObjects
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
