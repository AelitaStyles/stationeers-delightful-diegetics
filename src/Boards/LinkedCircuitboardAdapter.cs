// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Reusable UIKit adapter base for <see cref="LinkedCircuitboard"/> subclasses
/// (<see cref="PowerControl"/>, <see cref="DoorControl"/>, and <see cref="ModeControl"/>).
/// </summary>
internal abstract class LinkedCircuitboardAdapter : ConsoleBoardAdapter {
	/// <summary>Underlying <see cref="LinkedCircuitboard"/> instance.</summary>
	protected readonly LinkedCircuitboard LinkedBoard;

	private RectTransform _contentRoot;
	private GameObject _wideBody;
	private GameObject _wideActionCol;
	private GameObject _wideSummaryWell;
	private TextMeshProUGUI _wideSummaryCaption;
	private TextMeshProUGUI _wideSummaryValue;
	private TextMeshProUGUI _wideSummarySubtitle;
	private bool _isWideLayout;

	private LinkedDeviceListPanel _deviceListPanel;

	private GameObject _headerRow;
	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _modeBadge;
	private Button _actionPad;
	private TextMeshProUGUI _footerLabel;

	private Button _configModeButton;
	private Button _configLockButton;

	/// <summary>Initialises the adapter for the given <see cref="LinkedCircuitboard"/>.</summary>
	protected LinkedCircuitboardAdapter(LinkedCircuitboard board) : base(board) {
		LinkedBoard = board;
	}

	/// <summary>Fallback header title when the host console has no custom name.</summary>
	protected abstract string DefaultTitle { get; }

	/// <summary>Returns the primary action pad label and colour variant for the current state.</summary>
	protected abstract (string title, ScreenVariant variant) DescribePrimaryAction();

	/// <summary>Returns a concise footer summary of linked device states (for example "3 / 4 on").</summary>
	protected abstract string DescribeDeviceSummary();

	/// <summary>Returns a bold headline stat for the wide (2x1) summary well above the action pad.</summary>
	protected abstract (string caption, string value, Color valueColor) DescribeWideHeadline();

	/// <summary>Returns a short live status label and colour for a single linked device on expanded consoles.</summary>
	protected abstract (string text, Color color) DescribeLinkedDeviceState(Device device);

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _modeBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, string.Empty, height: 26f, titleSize: 15f, badgeSize: 12f);
		_headerRow = _headerTitle.transform.parent.gameObject;
		_headerRow.SetActive(false);

		_actionPad = ScreenButtonBuilder.CreateActionPad(
			content,
			title: DefaultTitle,
			onClick: OnPrimaryActionClicked,
			variant: ScreenVariant.Neutral,
			height: -1f
		);

		_deviceListPanel = LinkedDeviceListPanel.Create(content);

		// Two-column container activated on wide (2x1) consoles: summary well + proportional pad left, device list right.
		_wideBody = ScreenLayoutBuilder.CreateWideRow(content, "LinkedWideBody");
		_wideActionCol = ScreenLayoutBuilder.CreateFlexColumn(_wideBody.transform, "LinkedWideActionCol", flexibleWidth: 0.9f);
		(_wideSummaryWell, _wideSummaryCaption, _wideSummaryValue, _wideSummarySubtitle) =
			LinkedDeviceListPanel.CreateWideSummaryWell(_wideActionCol.transform);

		_footerLabel = ScreenLayoutBuilder.CreateFooterLabel(content, string.Empty);
		_footerLabel.gameObject.SetActive(false);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_wideBody == null || _actionPad == null || _deviceListPanel == null) {
			return;
		}

		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		_isWideLayout = isWide;
		_wideBody.SetActive(isWide);
		_wideSummaryWell.SetActive(isWide);
		_deviceListPanel.SetActive(isWide || isTall);

		LayoutElement padLe = _actionPad.GetComponent<LayoutElement>();
		LayoutElement listLe = _deviceListPanel.FrameLayout;
		LayoutElement summaryLe = _wideSummaryWell.GetComponent<LayoutElement>();

		if (isWide) {
			ScreenLayoutBuilder.ReparentInOrder(_wideActionCol.transform, 0, _wideSummaryWell.transform, _actionPad.transform);
			ScreenLayoutBuilder.ReparentInOrder(_wideBody.transform, 0, _wideActionCol.transform, _deviceListPanel.FrameTransform);
			ScreenLayoutBuilder.SetFlexibleLayout(summaryLe, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(padLe, 136f, flexibleWidth: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(listLe, flexibleWidth: 1.15f);
			_footerLabel.gameObject.SetActive(false);
		} else {
			ScreenLayoutBuilder.ReparentInOrder(_contentRoot, 1, _actionPad.transform, _deviceListPanel.FrameTransform, _footerLabel.transform);
			if (isTall) {
				UiPrimitives.SetFixedHeight(padLe, 128f, flexibleWidth: 1f);
				ScreenLayoutBuilder.SetFlexibleLayout(listLe, flexibleWidth: 1f);
			} else {
				ScreenLayoutBuilder.SetFlexibleLayout(padLe, flexibleWidth: 1f);
			}
		}
	}

	/// <summary>
	/// Returns the authoritative board for live telemetry (resolving <see cref="Motherboard.MasterMotherboard"/>
	/// on enslaved consoles so they display live state and allow toggling).
	/// </summary>
	protected LinkedCircuitboard EffectiveBoard =>
		LinkedBoard != null && LinkedBoard.MasterMotherboard is LinkedCircuitboard master && master != null
			? master
			: LinkedBoard;

	/// <inheritdoc />
	public override void RefreshLive() {
		if (LinkedBoard == null) {
			return;
		}

		LinkedCircuitboard effective = EffectiveBoard;
		UpdateHeader(effective);
		_actionPad.interactable = effective.IsOperable && CanInteractLinkedDevices();

		if (!effective.IsOperable) {
			ApplyInoperableState();
			return;
		}

		var (padTitle, variant) = DescribePrimaryAction();
		ScreenButtonBuilder.SetActionPadState(_actionPad, variant, padTitle);
		UpdateSummaryDisplay(DescribeDeviceSummary());
		_deviceListPanel?.Refresh(effective, DescribeLinkedDeviceState);
	}

	private void UpdateHeader(LinkedCircuitboard effective) {
		string customTitle = GetCustomConsoleTitle();
		bool showLocked = effective.IsLockedMode;
		bool showHeader = !string.IsNullOrEmpty(customTitle) || showLocked;
		_headerRow.SetActive(showHeader);
		if (showHeader) {
			_headerTitle.text = customTitle ?? string.Empty;
			_modeBadge.text = showLocked ? "LOCKED" : string.Empty;
			_modeBadge.color = ScreenTheme.TextMuted;
		}
	}

	private void ApplyInoperableState() {
		ScreenButtonBuilder.SetActionPadState(_actionPad, ScreenVariant.Neutral, "NOT SET UP");
		_footerLabel.gameObject.SetActive(false);
		if (_isWideLayout && _wideSummaryWell != null) {
			_wideSummaryCaption.text = DefaultTitle;
			_wideSummaryValue.text = "-";
			_wideSummaryValue.color = ScreenTheme.TextMuted;
			_wideSummarySubtitle.gameObject.SetActive(true);
			_wideSummarySubtitle.text = "No devices linked";
		}
		_deviceListPanel?.Refresh(null, DescribeLinkedDeviceState);
	}

	private void UpdateSummaryDisplay(string summary) {
		bool hasSummary = !string.IsNullOrEmpty(summary);
		if (_isWideLayout && _wideSummaryWell != null) {
			_footerLabel.gameObject.SetActive(false);
			var (caption, headlineVal, headlineCol) = DescribeWideHeadline();
			_wideSummaryCaption.text = caption;
			_wideSummaryValue.text = headlineVal;
			_wideSummaryValue.color = headlineCol;
			_wideSummarySubtitle.gameObject.SetActive(hasSummary);
			_wideSummarySubtitle.text = summary ?? string.Empty;
			return;
		}

		_footerLabel.gameObject.SetActive(hasSummary);
		if (hasSummary) {
			_footerLabel.text = summary;
			_footerLabel.color = ScreenTheme.TextMuted;
		}
	}

	/// <inheritdoc />
	public override void BuildConfigExtras(RectTransform extrasContainer) {
		_configModeButton = ScreenButtonBuilder.Create(
			extrasContainer,
			"Mode: Toggle",
			() => { if (LinkedBoard != null) LinkedBoard.ButtonToggleMode(); },
			height: 34f,
			width: -1f,
			variant: ScreenVariant.Neutral
		);

		_configLockButton = ScreenButtonBuilder.Create(
			extrasContainer,
			"Manual: Enabled",
			() => { if (LinkedBoard != null) LinkedBoard.ButtonToggleLock(); },
			height: 34f,
			width: -1f,
			variant: ScreenVariant.Neutral
		);
	}

	/// <inheritdoc />
	public override void RefreshConfigExtras() {
		if (LinkedBoard == null) {
			return;
		}

		bool editable = LinkedBoard.MasterMotherboard == null;

		if (_configModeButton != null) {
			ScreenButtonBuilder.SetLabel(_configModeButton, LinkedBoard.IsLinkedMode ? "Mode: Linked" : "Mode: Toggle");
			ScreenButtonBuilder.SetVariant(_configModeButton, ScreenVariant.Neutral);
			_configModeButton.interactable = editable;
		}

		if (_configLockButton != null) {
			ScreenButtonBuilder.SetLabel(_configLockButton, LinkedBoard.IsLockedMode ? "Manual: Locked" : "Manual: Enabled");
			ScreenButtonBuilder.SetVariant(_configLockButton, ScreenVariant.Neutral);
			_configLockButton.interactable = editable;
		}
	}

	/// <summary>Returns <c>true</c> when at least one device is linked and all linked devices allow interaction.</summary>
	private bool CanInteractLinkedDevices() {
		LinkedCircuitboard effective = EffectiveBoard;
		if (effective == null || effective.LinkedDevices == null || effective.LinkedDevices.Count == 0) {
			return false;
		}
		for (int i = 0; i < effective.LinkedDevices.Count; i++) {
			Device d = effective.LinkedDevices[i];
			if (d != null && !d.AllowInteraction) {
				return false;
			}
		}
		return true;
	}

	/// <summary>Forwards the primary action pad click to the underlying board toggle command.</summary>
	private void OnPrimaryActionClicked() {
		if (LinkedBoard != null) LinkedBoard.ButtonToggle();
	}
}

/// <summary>
/// Pooled per-device status list and wide summary well builder for <see cref="LinkedCircuitboardAdapter"/>.
/// </summary>
internal sealed class LinkedDeviceListPanel {
	private readonly GameObject _frame;
	private readonly RectTransform _content;
	private readonly TextMeshProUGUI _emptyLabel;
	private readonly List<(GameObject Row, TextMeshProUGUI Name, TextMeshProUGUI Status)> _rows = new();

	private LinkedDeviceListPanel(GameObject frame, RectTransform content, TextMeshProUGUI emptyLabel) {
		_frame = frame;
		_content = content;
		_emptyLabel = emptyLabel;
	}

	public Transform FrameTransform => _frame.transform;

	public LayoutElement FrameLayout => _frame.GetComponent<LayoutElement>();

	/// <summary>Shows or hides the linked device list panel frame.</summary>
	public void SetActive(bool active) => _frame?.SetActive(active);

	/// <summary>Creates the scrollable per-device live state list (hidden until wide or tall layout).</summary>
	public static LinkedDeviceListPanel Create(RectTransform content) {
		var (listScroll, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		GameObject frame = listScroll.transform.parent.gameObject;

		TextMeshProUGUI emptyLabel = UiPrimitives.CreateLabel(listContent, "No devices linked", 14f, ScreenTheme.TextMuted);
		emptyLabel.alignment = TextAlignmentOptions.Center;
		emptyLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(emptyLabel.gameObject.AddComponent<LayoutElement>(), 48f, flexibleWidth: 1f);
		emptyLabel.gameObject.SetActive(false);
		frame.SetActive(false);

		return new LinkedDeviceListPanel(frame, listContent, emptyLabel);
	}

	/// <summary>Creates the wide-layout summary well above the primary action pad.</summary>
	public static (GameObject Well, TextMeshProUGUI Caption, TextMeshProUGUI Value, TextMeshProUGUI Subtitle)
		CreateWideSummaryWell(Transform parent) {
		GameObject well = ScreenLayoutBuilder.CreateWell(parent, "LinkedWideSummaryWell", verticalLayout: true, padding: 14, spacing: 4f);
		well.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

		TextMeshProUGUI caption = UiPrimitives.CreateLabel(well.transform, string.Empty, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		caption.alignment = TextAlignmentOptions.Center;
		caption.characterSpacing = 1f;
		caption.enableWordWrapping = false;
		caption.raycastTarget = false;
		UiPrimitives.SetFixedHeight(caption.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);

		TextMeshProUGUI value = UiPrimitives.CreateLabel(well.transform, "-", 44f, ScreenTheme.TextPrimary, FontStyles.Bold);
		value.alignment = TextAlignmentOptions.Center;
		value.enableWordWrapping = false;
		value.enableAutoSizing = true;
		value.fontSizeMin = 20f;
		value.fontSizeMax = 44f;
		value.raycastTarget = false;
		UiPrimitives.SetFixedHeight(value.gameObject.AddComponent<LayoutElement>(), 54f, flexibleWidth: 1f);

		TextMeshProUGUI subtitle = UiPrimitives.CreateLabel(well.transform, string.Empty, 14f, ScreenTheme.TextMuted);
		subtitle.alignment = TextAlignmentOptions.Center;
		subtitle.enableWordWrapping = false;
		subtitle.overflowMode = TextOverflowModes.Ellipsis;
		subtitle.raycastTarget = false;
		UiPrimitives.SetFixedHeight(subtitle.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		return (well, caption, value, subtitle);
	}

	/// <summary>Updates pooled per-device status rows from <paramref name="board"/>'s linked devices.</summary>
	public void Refresh(LinkedCircuitboard board, Func<Device, (string text, Color color)> describeState) {
		if (_frame == null || !_frame.activeSelf || _content == null) {
			return;
		}

		int rowIndex = PopulateRows(board, describeState);
		for (int i = rowIndex; i < _rows.Count; i++) {
			_rows[i].Row.SetActive(false);
		}
		if (_emptyLabel != null) {
			_emptyLabel.gameObject.SetActive(rowIndex == 0);
		}
	}

	private int PopulateRows(LinkedCircuitboard board, Func<Device, (string text, Color color)> describeState) {
		var devices = board?.LinkedDevices;
		if (devices == null) {
			return 0;
		}

		int rowIndex = 0;
		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			if (d == null) {
				continue;
			}
			UpdateDeviceRow(rowIndex, board, d, describeState);
			rowIndex++;
		}
		return rowIndex;
	}

	private void UpdateDeviceRow(
		int rowIndex,
		LinkedCircuitboard board,
		Device device,
		Func<Device, (string text, Color color)> describeState
	) {
		EnsureRow(rowIndex);
		var (row, nameLabel, statusLabel) = _rows[rowIndex];
		row.SetActive(true);
		nameLabel.text = string.IsNullOrWhiteSpace(device.DisplayName) ? device.PrefabName : device.DisplayName;
		var (statusText, statusColor) = board.IsDeviceConnected(device)
			? describeState(device)
			: ("Offline", ScreenTheme.VariantDanger);
		statusLabel.text = statusText;
		statusLabel.color = statusColor;
	}

	private void EnsureRow(int index) {
		while (_rows.Count <= index) {
			var (nameLabel, statusLabel) = ScreenDisplayBuilder.CreateMetricRow(
				_content, string.Empty, string.Empty, height: 24f);
			nameLabel.color = ScreenTheme.TextPrimary;
			_rows.Add((nameLabel.transform.parent.gameObject, nameLabel, statusLabel));
		}
	}
}
