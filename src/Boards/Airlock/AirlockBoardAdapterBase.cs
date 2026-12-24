// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Shared UIKit live and config adapter base for vanilla <see cref="AirlockControl"/>
/// and <see cref="AdvancedAirlockControl"/> circuitboards.
/// </summary>
internal abstract class AirlockBoardAdapterBase : ConsoleBoardAdapter {
	/// <summary>Underlying <see cref="AirlockControlBase"/> instance.</summary>
	protected readonly AirlockControlBase AirlockBoard;

	private RectTransform _contentRoot;
	private GameObject _wideBody;
	private GameObject _wideActionsCol;

	private GameObject _headerRow;
	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _headerBadge;

	private AirlockPressurePanel _pressurePanel;
	private AirlockHazardBanner _hazardBanner;

	private Button _cycleButton;
	private Button _overrideButton;
	private AirlockPermissionsPanel _permsPanel;
	private Button _presetConfigButton;
	private float _deniedUntil;

	/// <summary>Initialises the adapter for the given <see cref="AirlockControlBase"/>.</summary>
	protected AirlockBoardAdapterBase(AirlockControlBase board) : base(board) {
		AirlockBoard = board;
	}

	/// <inheritdoc />
	public override float RefreshInterval => _hazardBanner != null && _hazardBanner.IsActive ? 0.04f : 0.10f;

	/// <summary>Whether this subtype adds extra controls beside the crew preset button in config mode.</summary>
	protected virtual bool CompactPresetConfigButton => false;

	/// <summary>
	/// Returns the authoritative airlock board (the master board when enslaved, or <see cref="AirlockBoard"/> itself).
	/// </summary>
	protected AirlockControlBase EffectiveAirlock =>
		AirlockBoard != null && AirlockBoard.MasterMotherboard is AirlockControlBase master && master != null
			? master
			: AirlockBoard;

	/// <summary>Releases the procedural hazard-stripe texture on plugin shutdown.</summary>
	public static void ResetStaticAssets() => AirlockHazardBanner.ResetStaticAssets();

	/// <summary>Describes the current cycle action button state and chamber caption.</summary>
	protected abstract (string title, ScreenVariant variant, bool interactable, bool isTransit, string stateCaption) DescribeCycleAction(
		AirlockControlBase effective);

	/// <summary>Optional subtype-specific config role badge for <see cref="IPoweredVent"/> devices.</summary>
	protected abstract ConfigDeviceBadge DescribeVentConfigDevice(IPoweredVent vent, bool isLinked);

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _headerBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, string.Empty, height: 26f, titleSize: 15f, badgeSize: 12f);
		_headerRow = _headerTitle.transform.parent.gameObject;
		AirlockPermissionsPanel.AttachHeaderStatusIcon(_headerRow.transform, _headerBadge.transform.GetSiblingIndex());
		_headerRow.SetActive(false);

		_pressurePanel = AirlockPressurePanel.Create(content);
		_hazardBanner = AirlockHazardBanner.Create(content);

		_cycleButton = ScreenButtonBuilder.CreateActionPad(
			content,
			title: "NOT SET UP",
			onClick: OnCycleClicked,
			variant: ScreenVariant.Neutral,
			height: -1f
		);

		_overrideButton = ScreenButtonBuilder.CreateActionPad(
			content,
			title: "EMERGENCY OVERRIDE",
			onClick: OnEmergencyOverrideClicked,
			variant: ScreenVariant.Danger,
			height: 58f
		);
		_overrideButton.gameObject.SetActive(false);

		(_wideBody, _wideActionsCol) = AirlockBoardLayoutHelper.CreateWideContainers(content);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_wideBody == null || _pressurePanel == null || _cycleButton == null || _overrideButton == null) {
			return;
		}

		bool expanded = layout != ScreenAspectLayout.Square;
		_wideBody.SetActive(layout == ScreenAspectLayout.Wide);
		_hazardBanner.SetExpandedHeight(expanded);
		_pressurePanel.ApplyLayout(layout);
		AirlockBoardLayoutHelper.ApplyLayout(
			_contentRoot, _wideBody, _wideActionsCol, _pressurePanel, _hazardBanner, _cycleButton, _overrideButton, layout);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (AirlockBoard == null) {
			return;
		}

		AirlockControlBase effective = EffectiveAirlock;
		var (title, variant, interactable, isTransit, stateCaption) = DescribeCycleAction(effective);
		AirlockPermissionsPanel.ApplyLiveOverlay(
			effective, _headerRow, _headerTitle, _headerBadge, GetCustomConsoleTitle(),
			isTransit, _deniedUntil, ref title, ref variant, ref interactable, ref stateCaption);

		bool expanded = CurrentLayout != ScreenAspectLayout.Square;
		AirlockChamberSnapshot snapshot = AirlockSensorSampler.Sample(effective, isTransit, stateCaption);
		_pressurePanel.ApplyTelemetry(snapshot, expanded, stateCaption, isTransit);

		bool hazardChanged = _hazardBanner.UpdateState(snapshot.HazardText);
		bool overrideChanged = AirlockBoardLayoutHelper.UpdateActionButtons(
			_cycleButton, _overrideButton, CurrentLayout, title, variant, interactable, isTransit);

		if (expanded) {
			if (hazardChanged || overrideChanged) {
				AirlockBoardLayoutHelper.ForceRebuildLayout(_contentRoot);
			}
			_pressurePanel.SyncArcReadoutPlacement();
		}
	}

	/// <inheritdoc />
	public override void BuildConfigExtras(RectTransform extrasContainer) {
		_presetConfigButton = ScreenButtonBuilder.Create(
			extrasContainer,
			"Alerts: Off",
			OnCyclePresetClicked,
			height: 32f,
			width: CompactPresetConfigButton ? 118f : -1f,
			variant: ScreenVariant.Neutral
		);
		RectTransform configRoot = extrasContainer.parent as RectTransform;
		if (configRoot != null) {
			_permsPanel = AirlockPermissionsPanel.CreateInConfig(
				extrasContainer, configRoot, AirlockBoard, CompactPresetConfigButton, NotifyDirty);
		}
	}

	/// <inheritdoc />
	public override void RefreshConfigExtras() {
		if (AirlockBoard == null || _presetConfigButton == null) {
			return;
		}
		AirlockBoardLayoutHelper.RefreshPresetButton(_presetConfigButton, AirlockBoard, EffectiveAirlock);
		_permsPanel?.Refresh();
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_permsPanel?.Close();
		base.OnDeactivated();
	}

	/// <inheritdoc />
	public override ConfigDeviceBadge? DescribeConfigDevice(Device device) =>
		AirlockSensorSampler.DescribeConfigDevice(AirlockBoard, device, DescribeVentConfigDevice);

	private void NotifyDirty() => ConsoleBoardHost.NotifyDirty(AirlockBoard);

	private void OnCyclePresetClicked() {
		if (!AirlockBoardLayoutHelper.TryCyclePreset(AirlockBoard)) {
			return;
		}
		RefreshConfigExtras();
		ConsoleBoardHost.NotifyDirty(AirlockBoard);
	}

	private void OnCycleClicked() {
		if (AirlockBoard == null) {
			return;
		}
		AirlockControlBase effective = EffectiveAirlock;
		var (_, _, interactable, isTransit, _) = DescribeCycleAction(effective);
		if (!interactable) {
			return;
		}
		if (!isTransit && !AirlockPermissionsPanel.TryAuthorizeConsoleCycle(effective, ref _deniedUntil)) {
			ConsoleBoardHost.NotifyDirty(AirlockBoard);
			return;
		}
		AirlockBoardLayoutHelper.ExecuteCycleAction(AirlockBoard, isTransit);
		ConsoleBoardHost.NotifyDirty(AirlockBoard);
	}

	private void OnEmergencyOverrideClicked() {
		if (AirlockBoard == null) {
			return;
		}
		AirlockBoardLayoutHelper.ExecuteEmergencyOverride(AirlockBoard);
		ConsoleBoardHost.NotifyDirty(AirlockBoard);
	}
}
