// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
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

	private GameObject _deviceListFrame;
	private RectTransform _deviceListContent;
	private TextMeshProUGUI _emptyDevicesLabel;
	private readonly List<(GameObject Row, TextMeshProUGUI Name, TextMeshProUGUI Status)> _deviceRows = new();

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

		// Scrollable per-device live state list shown only on wide (2x1) and tall (1x2) consoles.
		var (listScroll, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		_deviceListFrame = listScroll.transform.parent.gameObject;
		_deviceListContent = listContent;
		_emptyDevicesLabel = UiPrimitives.CreateLabel(
			_deviceListContent, "No devices linked", 14f, ScreenTheme.TextMuted);
		_emptyDevicesLabel.alignment = TextAlignmentOptions.Center;
		_emptyDevicesLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_emptyDevicesLabel.gameObject.AddComponent<LayoutElement>(), 48f, flexibleWidth: 1f);
		_emptyDevicesLabel.gameObject.SetActive(false);
		_deviceListFrame.SetActive(false);

		// Two-column container activated on wide (2x1) consoles: summary well + proportional pad left, device list right.
		_wideBody = ScreenLayoutBuilder.CreateWideRow(content, "LinkedWideBody");
		_wideActionCol = ScreenLayoutBuilder.CreateFlexColumn(_wideBody.transform, "LinkedWideActionCol", flexibleWidth: 0.9f);

		_wideSummaryWell = ScreenLayoutBuilder.CreateWell(
			_wideActionCol.transform, "LinkedWideSummaryWell", verticalLayout: true, padding: 14, spacing: 4f);
		_wideSummaryWell.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

		_wideSummaryCaption = UiPrimitives.CreateLabel(
			_wideSummaryWell.transform, string.Empty, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		_wideSummaryCaption.alignment = TextAlignmentOptions.Center;
		_wideSummaryCaption.characterSpacing = 1f;
		_wideSummaryCaption.enableWordWrapping = false;
		_wideSummaryCaption.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_wideSummaryCaption.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);

		_wideSummaryValue = UiPrimitives.CreateLabel(
			_wideSummaryWell.transform, "-", 44f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_wideSummaryValue.alignment = TextAlignmentOptions.Center;
		_wideSummaryValue.enableWordWrapping = false;
		_wideSummaryValue.enableAutoSizing = true;
		_wideSummaryValue.fontSizeMin = 20f;
		_wideSummaryValue.fontSizeMax = 44f;
		_wideSummaryValue.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_wideSummaryValue.gameObject.AddComponent<LayoutElement>(), 54f, flexibleWidth: 1f);

		_wideSummarySubtitle = UiPrimitives.CreateLabel(
			_wideSummaryWell.transform, string.Empty, 14f, ScreenTheme.TextMuted);
		_wideSummarySubtitle.alignment = TextAlignmentOptions.Center;
		_wideSummarySubtitle.enableWordWrapping = false;
		_wideSummarySubtitle.overflowMode = TextOverflowModes.Ellipsis;
		_wideSummarySubtitle.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_wideSummarySubtitle.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		_footerLabel = ScreenLayoutBuilder.CreateFooterLabel(content, string.Empty);
		_footerLabel.gameObject.SetActive(false);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_wideBody == null || _actionPad == null || _deviceListFrame == null) {
			return;
		}

		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		_isWideLayout = isWide;
		_wideBody.SetActive(isWide);
		_wideSummaryWell.SetActive(isWide);
		_deviceListFrame.SetActive(isWide || isTall);

		LayoutElement padLe = _actionPad.GetComponent<LayoutElement>();
		LayoutElement listLe = _deviceListFrame.GetComponent<LayoutElement>();
		LayoutElement summaryLe = _wideSummaryWell.GetComponent<LayoutElement>();

		if (isWide) {
			ScreenLayoutBuilder.ReparentInOrder(_wideActionCol.transform, 0, _wideSummaryWell.transform, _actionPad.transform);
			ScreenLayoutBuilder.ReparentInOrder(_wideBody.transform, 0, _wideActionCol.transform, _deviceListFrame.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(summaryLe, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(padLe, 136f, flexibleWidth: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(listLe, flexibleWidth: 1.15f);
			_footerLabel.gameObject.SetActive(false);
		} else {
			ScreenLayoutBuilder.ReparentInOrder(_contentRoot, 1, _actionPad.transform, _deviceListFrame.transform, _footerLabel.transform);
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
	protected LinkedCircuitboard EffectiveBoard => LinkedBoard?.MasterMotherboard as LinkedCircuitboard ?? LinkedBoard;

	/// <inheritdoc />
	public override void RefreshLive() {
		if (LinkedBoard == null) {
			return;
		}
		LinkedCircuitboard effective = EffectiveBoard;

		string customTitle = GetCustomConsoleTitle();
		bool showLocked = effective.IsLockedMode;
		bool showHeader = !string.IsNullOrEmpty(customTitle) || showLocked;
		_headerRow.SetActive(showHeader);
		if (showHeader) {
			_headerTitle.text = customTitle ?? string.Empty;
			_modeBadge.text = showLocked ? "LOCKED" : string.Empty;
			_modeBadge.color = ScreenTheme.TextMuted;
		}

		bool operable = effective.IsOperable && CanInteractLinkedDevices();
		_actionPad.interactable = operable;

		if (!effective.IsOperable) {
			ScreenButtonBuilder.SetActionPadState(_actionPad, ScreenVariant.Neutral, "NOT SET UP");
			_footerLabel.gameObject.SetActive(false);
			if (_isWideLayout && _wideSummaryWell != null) {
				_wideSummaryCaption.text = DefaultTitle;
				_wideSummaryValue.text = "-";
				_wideSummaryValue.color = ScreenTheme.TextMuted;
				_wideSummarySubtitle.gameObject.SetActive(true);
				_wideSummarySubtitle.text = "No devices linked";
			}
			RefreshDeviceList(null);
			return;
		}

		var (padTitle, variant) = DescribePrimaryAction();
		ScreenButtonBuilder.SetActionPadState(_actionPad, variant, padTitle);

		string summary = DescribeDeviceSummary();
		bool hasSummary = !string.IsNullOrEmpty(summary);
		if (_isWideLayout && _wideSummaryWell != null) {
			_footerLabel.gameObject.SetActive(false);
			var (caption, headlineVal, headlineCol) = DescribeWideHeadline();
			_wideSummaryCaption.text = caption;
			_wideSummaryValue.text = headlineVal;
			_wideSummaryValue.color = headlineCol;
			_wideSummarySubtitle.gameObject.SetActive(hasSummary);
			_wideSummarySubtitle.text = summary ?? string.Empty;
		} else {
			_footerLabel.gameObject.SetActive(hasSummary);
			if (hasSummary) {
				_footerLabel.text = summary;
				_footerLabel.color = ScreenTheme.TextMuted;
			}
		}

		RefreshDeviceList(effective.LinkedDevices);
	}

	/// <summary>Updates the expanded per-device status rows for wide and tall consoles.</summary>
	private void RefreshDeviceList(List<Device> devices) {
		if (_deviceListFrame == null || !_deviceListFrame.activeSelf || _deviceListContent == null) {
			return;
		}

		int rowIndex = 0;
		if (devices != null) {
			for (int i = 0; i < devices.Count; i++) {
				Device d = devices[i];
				if (d == null) {
					continue;
				}
				EnsureDeviceRow(rowIndex);
				var (row, nameLabel, statusLabel) = _deviceRows[rowIndex];
				row.SetActive(true);
				nameLabel.text = string.IsNullOrWhiteSpace(d.DisplayName) ? d.PrefabName : d.DisplayName;
				var (statusText, statusColor) = EffectiveBoard.IsDeviceConnected(d)
					? DescribeLinkedDeviceState(d)
					: ("Offline", ScreenTheme.VariantDanger);
				statusLabel.text = statusText;
				statusLabel.color = statusColor;
				rowIndex++;
			}
		}

		for (int i = rowIndex; i < _deviceRows.Count; i++) {
			_deviceRows[i].Row.SetActive(false);
		}
		if (_emptyDevicesLabel != null) {
			_emptyDevicesLabel.gameObject.SetActive(rowIndex == 0);
		}
	}

	/// <summary>Grows the pooled device-row list until it can hold <paramref name="index"/>.</summary>
	private void EnsureDeviceRow(int index) {
		while (_deviceRows.Count <= index) {
			var (nameLabel, statusLabel) = ScreenDisplayBuilder.CreateMetricRow(
				_deviceListContent, string.Empty, string.Empty, height: 24f);
			nameLabel.color = ScreenTheme.TextPrimary;
			_deviceRows.Add((nameLabel.transform.parent.gameObject, nameLabel, statusLabel));
		}
	}

	/// <inheritdoc />
	public override void BuildConfigExtras(RectTransform extrasContainer) {
		_configModeButton = ScreenButtonBuilder.Create(
			extrasContainer,
			"Mode: Toggle",
			() => LinkedBoard?.ButtonToggleMode(),
			height: 34f,
			width: -1f,
			variant: ScreenVariant.Neutral
		);

		_configLockButton = ScreenButtonBuilder.Create(
			extrasContainer,
			"Manual: Enabled",
			() => LinkedBoard?.ButtonToggleLock(),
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
		LinkedBoard?.ButtonToggle();
	}
}
