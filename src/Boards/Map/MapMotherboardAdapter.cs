// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using UI.Motherboard;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Hybrid 3D WorldSpace <see cref="ScreenStyle.Terminal"/> cartography console for
/// <see cref="MapMotherboard"/> (<c>MotherboardMap</c>). Combines vanilla's planetary terrain,
/// deep-minables, and orbital fog-of-war layers with drag-to-pan, scroll-to-zoom, a live scale bar,
/// cardinal orientation, base marker, click-to-inspect GPS/region/ore queries, and a beacon list.
/// </summary>
internal sealed class MapMotherboardAdapter : ConsoleBoardAdapter {
	private const float MinZoom = 0.9f;
	private const float MaxZoom = 3.0f;
	private const float ZoomStep = 0.25f;

	private readonly MapMotherboard _mapBoard;
	private readonly List<MapBeaconEntry> _activeBeacons = new();
	private readonly StringBuilder _beaconSigSb = new(128);

	private TextMeshProUGUI _titleLabel;
	private Button _deepOresToggleBtn;
	private MapViewportPanel _viewportPanel;
	private MapInspectorPanel _inspectorPanel;

	private float _zoom = 1f;
	private Vector2 _panOffset;
	private float _nextCoveragePollTime;
	private float _cachedCoverage01;
	private bool _hasPin;
	private Vector2 _pinNorm;
	private int _pinWorldX;
	private int _pinWorldZ;

	/// <inheritdoc />
	public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	public override int LiveScreenIndex => 0;

	/// <inheritdoc />
	public override float LiveReferenceSize => 480f;

	/// <inheritdoc />
	public override bool HasConfigScreen => false;

	/// <inheritdoc />
	public override float RefreshInterval => 0.25f;

	/// <summary>Creates a UIKit live screen adapter for <paramref name="board"/>.</summary>
	public MapMotherboardAdapter(MapMotherboard board) : base(board) {
		_mapBoard = board;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		(_titleLabel, _deepOresToggleBtn, RectTransform leftPanel, RectTransform rightPanel) =
			MapShellAndListBuilder.BuildMainShell(content, ToggleDeepMinables);

		_viewportPanel = new MapViewportPanel(
			leftPanel,
			onZoomStep: dir => AdjustZoom(dir * ZoomStep),
			onPanDrag: PanByScreenDelta,
			onClick: OnMapClicked,
			onResetView: ResetView,
			onFocusHome: FocusHome
		);
		_inspectorPanel = new MapInspectorPanel(rightPanel, OnBeaconsCheckboxChanged);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_mapBoard == null) {
			return;
		}

		string title = GetCustomConsoleTitle() ?? "MAP";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		MapMotherboardPanel panel = _mapBoard._panel;
		if (panel == null) {
			return;
		}

		_viewportPanel.SyncTextures(panel);
		SyncToggleVisuals(panel);
		_viewportPanel.UpdateMapRectSize();
		_panOffset = _viewportPanel.ApplyTransform(_zoom, _panOffset);
		RefreshCoverage(panel);
		RefreshGraticule();
		RefreshTrackableMarkers(panel);
		if (_hasPin) {
			RefreshPinInspector(panel);
		}
	}

	private void RefreshCoverage(MapMotherboardPanel panel) {
		float now = Time.unscaledTime;
		if (now >= _nextCoveragePollTime) {
			_nextCoveragePollTime = now + 2f;
			_cachedCoverage01 = MapWorldQuery.SampleCoverage01(panel._maskTexture);
		}
		_inspectorPanel.UpdateCoverage(_cachedCoverage01, _deepOresToggleBtn);
	}

	private void RefreshGraticule() {
		bool hasHome = MapBoardControlHelper.TryGetConsoleWorldPos(_mapBoard, out Vector3 homePos);
		Vector2 homeNorm = hasHome ? MapBoardControlHelper.WorldToNormalised(homePos) : Vector2.zero;
		_viewportPanel.RefreshGraticule(hasHome, homeNorm, _hasPin, _pinNorm, _zoom);
	}

	private void RefreshTrackableMarkers(MapMotherboardPanel panel) {
		bool showOnMap = panel.TrackablesToggle != null && panel.TrackablesToggle.On;
		string sig = MapWorldQuery.CollectActiveBeacons(_activeBeacons, _beaconSigSb);
		_viewportPanel.UpdateBeaconMarkers(showOnMap, _activeBeacons, _zoom);
		_inspectorPanel.RefreshBeaconList(sig, _activeBeacons, FocusWorldPosition);
	}

	private void RefreshPinInspector(MapMotherboardPanel panel) {
		bool hasHome = MapBoardControlHelper.TryGetConsoleWorldPos(_mapBoard, out Vector3 homePos);
		_inspectorPanel.RefreshPinInspector(panel, _pinNorm, _pinWorldX, _pinWorldZ, hasHome, homePos);
	}

	private void SyncToggleVisuals(MapMotherboardPanel panel) {
		bool minablesOn = panel.DeepMinablesToggle != null && panel.DeepMinablesToggle.On;
		bool beaconsOn = panel.TrackablesToggle != null && panel.TrackablesToggle.On;
		MapShellAndListBuilder.SyncDeepOresButton(_deepOresToggleBtn, minablesOn);
		_inspectorPanel.SyncBeaconsCheckbox(beaconsOn);
	}

	private void PanByScreenDelta(PointerEventData eventData) {
		if (_viewportPanel.TryComputePanDelta(eventData, out Vector2 delta)) {
			_panOffset = _viewportPanel.ApplyTransform(_zoom, _panOffset + delta);
		}
	}

	private void OnMapClicked(PointerEventData eventData) {
		if (_mapBoard == null || _mapBoard._panel == null) {
			return;
		}
		if (_viewportPanel.TryClickToNormalised(eventData, out float normX, out float normZ)) {
			InspectNormalisedPoint(normX, normZ);
		}
	}

	private void InspectNormalisedPoint(float normX, float normZ) {
		_hasPin = true;
		_pinNorm = new Vector2(normX, normZ);
		(_pinWorldX, _pinWorldZ) = MapBoardControlHelper.NormalisedToWorldXZ(normX, normZ);
		RefreshGraticule();
		if (_mapBoard != null && _mapBoard._panel != null) {
			RefreshPinInspector(_mapBoard._panel);
		}
	}

	private void FocusWorldPosition(Vector3 worldPos) {
		Vector2 norm = MapBoardControlHelper.WorldToNormalised(worldPos);
		float halfSide = _viewportPanel.LastAppliedMapSize * 0.5f;
		_panOffset = _viewportPanel.ApplyTransform(_zoom, new Vector2(-norm.x * halfSide * _zoom, -norm.y * halfSide * _zoom));
		InspectNormalisedPoint(norm.x, norm.y);
	}

	private void FocusHome() {
		if (MapBoardControlHelper.TryGetConsoleWorldPos(_mapBoard, out Vector3 homePos)) {
			FocusWorldPosition(homePos);
		}
	}

	private void ToggleDeepMinables() {
		if (MapBoardControlHelper.TryToggleDeepMinables(_mapBoard)) {
			ConsoleBoardHost.NotifyDirty(_mapBoard);
		}
	}

	private void OnBeaconsCheckboxChanged(bool enabled) {
		if (MapBoardControlHelper.TrySetTrackables(_mapBoard, enabled)) {
			ConsoleBoardHost.NotifyDirty(_mapBoard);
		}
	}

	private void AdjustZoom(float delta) {
		_zoom = HeavyMotherboardFormatting.ClampMapZoom(_zoom + delta, MinZoom, MaxZoom);
		_panOffset = _viewportPanel.ApplyTransform(_zoom, _panOffset);
		RefreshGraticule();
		if (_mapBoard != null && _mapBoard._panel != null) {
			RefreshTrackableMarkers(_mapBoard._panel);
		}
	}

	private void ResetView() {
		_zoom = 1f;
		_panOffset = _viewportPanel.ApplyTransform(_zoom, Vector2.zero);
		RefreshGraticule();
		if (_mapBoard != null && _mapBoard._panel != null) {
			RefreshTrackableMarkers(_mapBoard._panel);
		}
	}
}
