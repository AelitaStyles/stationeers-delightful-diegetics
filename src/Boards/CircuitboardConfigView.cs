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
	private Button _filterButton;
	private ScreenInlineInput _filterInlineInput;
	private Button _clearFilterButton;
	private RectTransform _listContent;
	private TextMeshProUGUI _emptyLabel;

	private readonly List<GameObject> _rowObjects = new();
	private readonly List<Device> _candidates = new();
	private readonly HashSet<Device> _seenDevices = new();
	private readonly StringBuilder _signatureBuilder = new();
	private string _lastSignature = string.Empty;

	/// <summary>
	/// Creates a configuration view bound to <paramref name="board"/> and its <paramref name="adapter"/>.
	/// </summary>
	public CircuitboardConfigView(Circuitboard board, ConsoleBoardAdapter adapter) {
		_board = board;
		_adapter = adapter;
	}

	/// <summary>
	/// Builds the configuration view inside <paramref name="content"/>.
	/// </summary>
	public void Build(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _linkedCountBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, "CONFIG", "0 linked", height: 28f, titleSize: 16f, badgeSize: 13f, rowName: "ConfigHeader");

		// Enslaved notice banner (shown only when controlled by a master console).
		_slaveBanner = UiPrimitives.CreateChild(
			content, "SlaveBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(
			_slaveBanner.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.VariantWarning, raycastTarget: false);
		UiPrimitives.SetFixedHeight(_slaveBanner.GetComponent<LayoutElement>(), 30f, flexibleWidth: 1f);
		_slaveBannerText = UiPrimitives.CreateCenteredLabel(
			_slaveBanner.transform, string.Empty, 13f, ScreenTheme.TextDark, paddingX: 8f, paddingY: 2f, style: FontStyles.Bold);
		_slaveBanner.SetActive(false);

		// Optional board-specific settings container (for example GasDisplay mode or PowerControl lock/mode).
		_extrasRow = ScreenBuilder.CreateRow(content, "BoardExtras", height: 34f, spacing: 6f);
		RectTransform extrasRect = _extrasRow.GetComponent<RectTransform>();
		_adapter.BuildConfigExtras(extrasRect);
		_hasExtras = extrasRect.childCount > 0;
		if (!_hasExtras) {
			_extrasRow.SetActive(false);
		}

		// Filter bar.
		_filterRow = ScreenBuilder.CreateRow(content, "FilterRow", height: 32f, spacing: 6f);
		(_filterButton, _) = ScreenInputBuilder.CreatePrompt(
			_filterRow.transform,
			promptTitle: "Filter Devices",
			placeholder: "Filter devices...",
			initialValue: _board.FilterString ?? string.Empty,
			onSubmitted: OnFilterSubmitted,
			height: 32f
		);
		_filterInlineInput = _filterButton != null ? _filterButton.GetComponent<ScreenInlineInput>() : null;

		_clearFilterButton = ScreenButtonBuilder.Create(
			_filterRow.transform,
			"Clear",
			OnClearFilter,
			height: 32f,
			width: 64f,
			variant: ScreenVariant.Neutral
		);

		// Device list.
		var (listScroll, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		_listFrame = listScroll.transform.parent.gameObject;
		_listContent = listContent;

		_emptyLabel = UiPrimitives.CreateLabel(
			_listContent, "No devices", 13f, ScreenTheme.TextMuted);
		_emptyLabel.alignment = TextAlignmentOptions.Center;
		_emptyLabel.enableWordWrapping = true;
		_emptyLabel.raycastTarget = false;
		LayoutElement emptyLe = _emptyLabel.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 48f;
		_emptyLabel.gameObject.SetActive(false);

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

		bool isWide = ScreenViewportScaler.ClassifyAspect(virtualSize) == ScreenAspectLayout.Wide;
		bool layoutChanged = isWide != _isWideLayout;
		_isWideLayout = isWide;

		bool useCombinedToolbar = isWide && _hasExtras;
		_wideToolbar.SetActive(useCombinedToolbar);

		LayoutElement extrasLe = _extrasRow.GetComponent<LayoutElement>();
		LayoutElement filterLe = _filterRow.GetComponent<LayoutElement>();

		if (useCombinedToolbar) {
			ScreenLayoutBuilder.ReparentInOrder(_wideToolbar.transform, 0, _extrasRow.transform, _filterRow.transform);
			ScreenLayoutBuilder.ReparentInOrder(
				_contentRoot, 1, _slaveBanner.transform, _wideToolbar.transform, _listFrame.transform);
			if (extrasLe != null) {
				extrasLe.flexibleWidth = 1.15f;
			}
			if (filterLe != null) {
				filterLe.flexibleWidth = 0.85f;
			}
		} else {
			ScreenLayoutBuilder.ReparentInOrder(
				_contentRoot, 1, _slaveBanner.transform, _extrasRow.transform, _filterRow.transform, _listFrame.transform);
			if (extrasLe != null) {
				extrasLe.flexibleWidth = 1f;
			}
			if (filterLe != null) {
				filterLe.flexibleWidth = 1f;
			}
		}

		if (layoutChanged) {
			Invalidate();
		}
	}

	/// <summary>Releases keyboard focus on the inline filter input if currently active.</summary>
	public void BlurInputs() {
		if (_filterInlineInput != null && _filterInlineInput.IsFocused) {
			_filterInlineInput.Blur(submit: false, silent: true);
		}
	}

	/// <summary>
	/// Forces the device list to rebuild on the next <see cref="Refresh"/> call.
	/// </summary>
	public void Invalidate() {
		_lastSignature = string.Empty;
	}

	/// <summary>
	/// Synchronises the configuration UI with the board's current network, linked devices, and filter state.
	/// </summary>
	public void Refresh() {
		if (_board == null) {
			return;
		}

		string customTitle = ScreenBuilder.GetCustomThingTitle(_board.ParentComputer?.AsThing());
		_headerTitle.text = string.IsNullOrEmpty(customTitle)
			? "CONFIG"
			: $"{customTitle} : CONFIG";

		bool isEnslaved = _board.MasterMotherboard != null;
		_slaveBanner.SetActive(isEnslaved);
		if (isEnslaved) {
			string masterName = _board.MasterMotherboard.ParentComputer?.AsThing()?.DisplayName ?? "Master Console";
			_slaveBannerText.text = $"Controlled by {masterName}";
		}

		int linkedCount = _board.LinkedDevices != null ? _board.LinkedDevices.Count : 0;
		_linkedCountBadge.text = linkedCount == 1 ? "1 linked" : $"{linkedCount} linked";

		string filter = _board.FilterString ?? string.Empty;
		bool hasFilter = !string.IsNullOrEmpty(filter);
		if (isEnslaved && _filterInlineInput != null && _filterInlineInput.IsFocused) {
			_filterInlineInput.Blur(submit: false, silent: true);
		}
		if (_filterButton != null) {
			bool isEditingInline = _filterInlineInput != null && _filterInlineInput.IsFocused;
			if (!isEditingInline && !string.Equals(ScreenInputBuilder.GetPromptValue(_filterButton), filter, StringComparison.Ordinal)) {
				ScreenInputBuilder.SetPromptValue(_filterButton, filter);
			}
			_filterButton.interactable = !isEnslaved;
		}
		if (_clearFilterButton != null) {
			_clearFilterButton.gameObject.SetActive(hasFilter);
			_clearFilterButton.interactable = !isEnslaved;
		}

		if (_extrasRow != null && _extrasRow.activeSelf) {
			_adapter.RefreshConfigExtras();
		}

		RebuildDeviceListIfChanged(filter, isEnslaved);
	}

	/// <summary>Sends a vanilla filter-string update to the board and all multiplayer peers.</summary>
	private void OnFilterSubmitted(string value) {
		if (_board == null) {
			return;
		}
		string cleaned = (value ?? string.Empty).Trim().ToLowerInvariant();
		if (string.IsNullOrEmpty(cleaned)) {
			OnClearFilter();
			return;
		}
		Motherboard.UseComputer(16, _board.ReferenceId, _board.ReferenceId, -1, sendToAll: true, cleaned);
	}

	/// <summary>Clears the board's active device filter string.</summary>
	private void OnClearFilter() {
		if (_board == null) {
			return;
		}
		Motherboard.UseComputer(17, _board.ReferenceId, _board.ReferenceId, -1, sendToAll: true);
	}

	/// <summary>Rebuilds the device list rows only when candidates, names, or link states changed.</summary>
	private void RebuildDeviceListIfChanged(string filter, bool isEnslaved) {
		CollectCandidateDevices(filter, isEnslaved);

		// Build a compact state signature to avoid churning UI objects when nothing changed.
		_signatureBuilder.Clear();
		_signatureBuilder.Append(isEnslaved ? 'S' : 'M').Append('|').Append(filter).Append('|');
		for (int i = 0; i < _candidates.Count; i++) {
			Device d = _candidates[i];
			ConfigDeviceBadge? badge = _adapter.DescribeConfigDevice(d);
			_signatureBuilder.Append(d.ReferenceId).Append(':')
				.Append(d.DisplayName).Append(':')
				.Append(GetDeviceStateTag(d));
			if (badge.HasValue) {
				_signatureBuilder.Append(':').Append(badge.Value.RoleText).Append(':').Append(badge.Value.CanInteract ? '1' : '0');
			}
			_signatureBuilder.Append(';');
		}
		string signature = _signatureBuilder.ToString();
		if (signature == _lastSignature) {
			return;
		}
		_lastSignature = signature;

		for (int i = 0; i < _rowObjects.Count; i++) {
			if (_rowObjects[i] != null) {
				UnityEngine.Object.Destroy(_rowObjects[i]);
			}
		}
		_rowObjects.Clear();

		bool hasAny = _candidates.Count > 0;
		_emptyLabel.gameObject.SetActive(!hasAny);
		if (!hasAny) {
			_emptyLabel.text = string.IsNullOrEmpty(filter)
				? "No devices"
				: $"No match for \"{filter}\".";
			return;
		}

		if (_isWideLayout) {
			ScreenListBuilder.PopulateTwoColumn(
				_listContent,
				_candidates,
				(parent, device) => CreateDeviceRow(parent, device, isEnslaved, trackObject: false),
				_rowObjects,
				rowHeight: 32f,
				spacing: 6f,
				rowPrefix: "DevicePair"
			);
		} else {
			for (int i = 0; i < _candidates.Count; i++) {
				CreateDeviceRow(_listContent, _candidates[i], isEnslaved, trackObject: true);
			}
		}
	}

	/// <summary>Populates <see cref="_candidates"/> with sorted network and linked devices matching <paramref name="filter"/>.</summary>
	private void CollectCandidateDevices(string filter, bool isEnslaved) {
		_candidates.Clear();
		if (_board.ParentComputer == null) {
			return;
		}

		Device selfDevice = _board.ParentComputer.AsDevice();

		if (isEnslaved) {
			Device masterDevice = _board.MasterMotherboard?.ParentComputer?.AsDevice();
			if (masterDevice != null && masterDevice != selfDevice) {
				_candidates.Add(masterDevice);
			}
			return;
		}

		_seenDevices.Clear();
		if (_board.ParentComputer.DataCable != null && _board.ParentComputer.DataCable.CableNetwork != null) {
			var networkDevices = _board.ParentComputer.DataCable.CableNetwork.DataDeviceList;
			for (int i = 0; i < networkDevices.Count; i++) {
				TryAddCandidate(networkDevices[i], selfDevice, filter);
			}
		}

		if (_board.LinkedDevices != null) {
			for (int i = 0; i < _board.LinkedDevices.Count; i++) {
				TryAddCandidate(_board.LinkedDevices[i], selfDevice, filter);
			}
		}

		_candidates.Sort((a, b) => {
			bool aLinked = IsDeviceHighlighted(a);
			bool bLinked = IsDeviceHighlighted(b);
			if (aLinked != bLinked) {
				return aLinked ? -1 : 1;
			}
			return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
		});
	}

	/// <summary>Adds <paramref name="device"/> to <see cref="_candidates"/> if compatible, unique, and matching the filter.</summary>
	private void TryAddCandidate(Device device, Device selfDevice, string filter) {
		if (device == null || device == selfDevice || !_seenDevices.Add(device)) {
			return;
		}

		bool isLinked = _board.LinkedDevices != null && _board.LinkedDevices.Contains(device);
		bool isEnslaveable = device is Console console && _board.IsEnslaveable(console);
		if (!isLinked && !isEnslaveable && !_board.CanDeviceLink(device)) {
			return;
		}

		if (!string.IsNullOrEmpty(filter)) {
			string name = device.DisplayName ?? string.Empty;
			if (name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) {
				return;
			}
		}

		_candidates.Add(device);
	}

	/// <summary>Returns <c>true</c> if <paramref name="device"/> is currently linked, master, or enslaved to this board.</summary>
	private bool IsDeviceHighlighted(Device device) {
		if (_board.LinkedDevices != null && _board.LinkedDevices.Contains(device)) {
			return true;
		}
		if (device is Console console && console.CurrentMotherboard != null) {
			return console.CurrentMotherboard == _board.MasterMotherboard
				|| console.CurrentMotherboard.MasterMotherboard == _board;
		}
		return false;
	}

	/// <summary>Returns a compact status tag describing how <paramref name="device"/> relates to this board.</summary>
	private string GetDeviceStateTag(Device device) {
		if (device is Console console && _board.IsEnslaveable(console)) {
			Motherboard other = console.CurrentMotherboard;
			if (other != null) {
				if (other == _board.MasterMotherboard) {
					return "MASTER";
				}
				if (other.MasterMotherboard == _board) {
					return "SLAVE";
				}
				if (other.Slaves != null && other.Slaves.Count > 0) {
					return "BUSY_MASTER";
				}
				if (other.MasterMotherboard != null) {
					return "BUSY_SLAVE";
				}
				return "MAKE_SLAVE";
			}
		}

		bool linked = _board.LinkedDevices != null && _board.LinkedDevices.Contains(device);
		if (!linked) {
			return "AVAIL";
		}
		return _board.IsDeviceConnected(device) ? "LINKED" : "OFFLINE";
	}

	/// <summary>Instantiates a single interactive device row in the scrollable list.</summary>
	private void CreateDeviceRow(Transform parent, Device device, bool isEnslaved, bool trackObject) {
		string tag = GetDeviceStateTag(device);
		bool isConsoleLinkTag = tag is "MASTER" or "SLAVE" or "BUSY_MASTER" or "BUSY_SLAVE" or "MAKE_SLAVE";
		ConfigDeviceBadge? badge = isConsoleLinkTag ? null : _adapter.DescribeConfigDevice(device);
		bool interactable = !isEnslaved
			&& tag is not ("MASTER" or "BUSY_MASTER" or "BUSY_SLAVE")
			&& (!badge.HasValue || badge.Value.CanInteract);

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

		GameObject rowGo = UiPrimitives.CreateChild(
			parent, $"Device_{device.ReferenceId}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 32f, flexibleWidth: 1f);

		ColorBlock colors = ScreenTheme.InteractiveColors(ScreenVariant.Neutral);
		colors.normalColor = rowTint;
		colors.highlightedColor = Color.Lerp(rowTint, ScreenTheme.RowHoverFill, 0.55f);
		colors.pressedColor = Color.Lerp(rowTint, Color.black, 0.2f);
		colors.selectedColor = rowTint;

		Device captured = device;
		Button button = UiPrimitives.ConfigureButton(rowGo.GetComponent<Button>(), bg, colors, () => OnDeviceRowClicked(captured));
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

		if (trackObject) {
			_rowObjects.Add(rowGo);
		}
	}

	/// <summary>Toggles linking or master/slave binding for <paramref name="device"/> via vanilla commands.</summary>
	private void OnDeviceRowClicked(Device device) {
		if (_board == null || device == null) {
			return;
		}

		// Route slave links through vanilla AddSlave (7) / RemoveSlave (8) without adding the slave console
		// into LinkedDevices (which would otherwise let PowerControl toggle its own slave console).
		if (device is Console console && _board.IsEnslaveable(console)) {
			if (console.CurrentMotherboard != null && _board == console.CurrentMotherboard.MasterMotherboard) {
				Motherboard.UseComputer(8, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
				if (_board.LinkedDevices != null && _board.LinkedDevices.Contains(device)) {
					Motherboard.UseComputer(2, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
				}
			} else {
				Motherboard.UseComputer(7, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
			}
			_lastSignature = string.Empty;
			ConsoleBoardHost.NotifyDirty(_board);
			ConsoleBoardHost.NotifyDirty(console.CurrentMotherboard);
			return;
		}

		if (_board.LinkedDevices != null && _board.LinkedDevices.Contains(device)) {
			Motherboard.UseComputer(2, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
		} else {
			Motherboard.UseComputer(1, _board.ReferenceId, device.ReferenceId, -1, sendToAll: true);
		}
		_lastSignature = string.Empty;
		ConsoleBoardHost.NotifyDirty(_board);
	}
}
