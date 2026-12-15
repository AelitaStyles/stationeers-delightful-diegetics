// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using Trading;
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

	/// <summary>Forwards scroll, drag-to-pan, and click-to-pin pointer events on the map viewport.</summary>
	private sealed class MapInteractionForwarder : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IPointerClickHandler {
		public MapMotherboardAdapter Owner;
		private Vector2 _dragStartPos;
		private bool _dragged;

		/// <inheritdoc />
		public void OnScroll(PointerEventData eventData) {
			if (Owner == null || eventData == null || Mathf.Abs(eventData.scrollDelta.y) < 0.01f) {
				return;
			}
			Owner.AdjustZoom(eventData.scrollDelta.y > 0f ? ZoomStep : -ZoomStep);
		}

		/// <inheritdoc />
		public void OnBeginDrag(PointerEventData eventData) {
			if (eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
			_dragStartPos = eventData.position;
			_dragged = false;
		}

		/// <inheritdoc />
		public void OnDrag(PointerEventData eventData) {
			if (Owner == null || eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
			if ((eventData.position - _dragStartPos).sqrMagnitude > 25f) {
				_dragged = true;
			}
			Owner.PanByScreenDelta(eventData);
		}

		/// <inheritdoc />
		public void OnPointerClick(PointerEventData eventData) {
			if (Owner == null || eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
			if (_dragged) {
				_dragged = false;
				return;
			}
			Owner.OnMapClicked(eventData);
		}
	}

	private readonly MapMotherboard _mapBoard;
	private readonly List<GameObject> _markerPool = new();
	private readonly StringBuilder _inspectSb = new(192);
	private readonly StringBuilder _beaconSigSb = new(128);

	private TextMeshProUGUI _titleLabel;
	private Button _deepOresToggleBtn;
	private Toggle _beaconsCheckbox;

	private RectTransform _mapViewport;
	private RectTransform _mapTransform;
	private RawImage _terrainImage;
	private RawImage _minablesImage;
	private RawImage _fogMaskImage;
	private MapGraticuleGraphic _graticuleGraphic;
	private RectTransform _baseLabelRect;
	private RectTransform _markersContainer;
	private RectTransform _scaleBarLine;
	private TextMeshProUGUI _scaleBarLabel;

	private TextMeshProUGUI _zoomLabel;

	// Right-pane inspector widgets
	private TextMeshProUGUI _coverageLabel;
	private RectTransform _coverageFillRect;
	private TextMeshProUGUI _zeroScanHintLabel;
	private TextMeshProUGUI _pinCoordsLabel;
	private TextMeshProUGUI _pinBearingLabel;
	private TextMeshProUGUI _pinRegionLabel;
	private TextMeshProUGUI _pinResourcesLabel;
	private RectTransform _beaconListContent;

	private float _zoom = 1f;
	private Vector2 _panOffset;
	private float _lastAppliedMapSize;
	private float _nextCoveragePollTime;
	private float _cachedCoverage01;
	private bool _hasPin;
	private Vector2 _pinNorm;
	private int _pinWorldX;
	private int _pinWorldZ;
	private string _lastBeaconListSig = string.Empty;
	private bool _suppressBeaconCheckbox;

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
		var (headerRow, titleLbl) = ScreenBuilder.CreateHeader(content, "MAP");
		_titleLabel = titleLbl;

		_deepOresToggleBtn = ScreenButtonBuilder.CreateCompactButton(
			headerRow.transform, "DEEP ORES", ToggleDeepMinables, width: 88f, height: 26f);
		_deepOresToggleBtn.gameObject.SetActive(false);

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			content,
			leftWeight: 0.63f,
			leftMinWidth: 275f,
			leftPreferredWidth: 375f,
			rightMinWidth: 175f,
			rightPreferredWidth: 220f
		);

		// Left pane: flat dark planetary map viewport (no nested double border) + clean zoom bar
		GameObject vpGo = UiPrimitives.CreateChild(
			leftPanel, "MapViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(LayoutElement));
		vpGo.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		LayoutElement vpLe = vpGo.GetComponent<LayoutElement>();
		vpLe.flexibleWidth = 1f;
		vpLe.flexibleHeight = 1f;
		_mapViewport = vpGo.GetComponent<RectTransform>();

		MapInteractionForwarder forwarder = vpGo.AddComponent<MapInteractionForwarder>();
		forwarder.Owner = this;

		GameObject mapRoot = UiPrimitives.CreateChild(_mapViewport, "MapTransform", typeof(RectTransform));
		_mapTransform = mapRoot.GetComponent<RectTransform>();
		_mapTransform.anchorMin = new Vector2(0.5f, 0.5f);
		_mapTransform.anchorMax = new Vector2(0.5f, 0.5f);
		_mapTransform.pivot = new Vector2(0.5f, 0.5f);
		_mapTransform.anchoredPosition = Vector2.zero;
		_mapTransform.sizeDelta = new Vector2(320f, 320f);

		_terrainImage = CreateMapLayer(_mapTransform, "TerrainLayer");
		_minablesImage = CreateMapLayer(_mapTransform, "MinablesLayer");
		_fogMaskImage = CreateMapLayer(_mapTransform, "FogMaskLayer");

		GameObject gratGo = UiPrimitives.CreateChild(_mapTransform, "GraticuleLayer", typeof(RectTransform), typeof(MapGraticuleGraphic));
		UiPrimitives.StretchFull(gratGo.GetComponent<RectTransform>());
		_graticuleGraphic = gratGo.GetComponent<MapGraticuleGraphic>();
		_graticuleGraphic.raycastTarget = false;

		// Crisp BASE label anchored beside the console home diamond
		TextMeshProUGUI baseLbl = UiPrimitives.CreateLabel(_mapTransform, "BASE", 9.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		baseLbl.alignment = TextAlignmentOptions.MidlineLeft;
		baseLbl.enableWordWrapping = false;
		baseLbl.raycastTarget = false;
		_baseLabelRect = baseLbl.rectTransform;
		_baseLabelRect.anchorMin = new Vector2(0.5f, 0.5f);
		_baseLabelRect.anchorMax = new Vector2(0.5f, 0.5f);
		_baseLabelRect.pivot = new Vector2(0f, 0.5f);
		_baseLabelRect.sizeDelta = new Vector2(44f, 14f);
		_baseLabelRect.gameObject.SetActive(false);

		GameObject markersGo = UiPrimitives.CreateChild(_mapTransform, "TrackableMarkers", typeof(RectTransform));
		_markersContainer = UiPrimitives.StretchFull(markersGo.GetComponent<RectTransform>());

		// Cardinal North indicator at top-centre of the map viewport
		TextMeshProUGUI northLbl = UiPrimitives.CreateLabel(_mapViewport, "N", 10.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		northLbl.alignment = TextAlignmentOptions.Top;
		northLbl.raycastTarget = false;
		RectTransform nRt = northLbl.rectTransform;
		nRt.anchorMin = new Vector2(0.5f, 1f);
		nRt.anchorMax = new Vector2(0.5f, 1f);
		nRt.pivot = new Vector2(0.5f, 1f);
		nRt.anchoredPosition = new Vector2(0f, -4f);
		nRt.sizeDelta = new Vector2(24f, 16f);

		// Physical distance scale bar in bottom-left corner of the map viewport
		BuildScaleBar(_mapViewport);

		// Clean bottom bar: drag map to pan, buttons for zoom / reset / base
		GameObject navRow = ScreenBuilder.CreateRow(leftPanel, "MapNavRow", height: 24f, spacing: 4f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "-", () => AdjustZoom(-ZoomStep), width: 28f, height: 22f);
		_zoomLabel = UiPrimitives.CreateLabel(navRow.transform, "100%", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		_zoomLabel.alignment = TextAlignmentOptions.Center;
		_zoomLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(_zoomLabel.gameObject.AddComponent<LayoutElement>(), 42f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "+", () => AdjustZoom(ZoomStep), width: 28f, height: 22f);
		UiPrimitives.AddFlexSpacer(navRow.transform, "NavSpacer");
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "RESET", ResetView, width: 56f, height: 22f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "BASE", FocusHome, width: 52f, height: 22f);

		BuildInspectorPane(rightPanel);
	}

	/// <summary>Builds the physical scale bar overlay anchored to the bottom-left of the map viewport.</summary>
	private void BuildScaleBar(RectTransform viewport) {
		GameObject container = UiPrimitives.CreateChild(viewport, "ScaleBar", typeof(RectTransform));
		RectTransform crt = container.GetComponent<RectTransform>();
		crt.anchorMin = new Vector2(0f, 0f);
		crt.anchorMax = new Vector2(0f, 0f);
		crt.pivot = new Vector2(0f, 0f);
		crt.anchoredPosition = new Vector2(8f, 6f);
		crt.sizeDelta = new Vector2(96f, 20f);

		_scaleBarLabel = UiPrimitives.CreateLabel(container.transform, "1 km", 9.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		_scaleBarLabel.alignment = TextAlignmentOptions.BottomLeft;
		_scaleBarLabel.raycastTarget = false;
		RectTransform lrt = _scaleBarLabel.rectTransform;
		lrt.anchorMin = new Vector2(0f, 0f);
		lrt.anchorMax = new Vector2(1f, 1f);
		lrt.offsetMin = new Vector2(0f, 5f);
		lrt.offsetMax = Vector2.zero;

		GameObject lineGo = UiPrimitives.CreateChild(container.transform, "Line", typeof(RectTransform), typeof(Image));
		UiPrimitives.ConfigureSlicedImage(lineGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextMuted, raycastTarget: false);
		_scaleBarLine = lineGo.GetComponent<RectTransform>();
		_scaleBarLine.anchorMin = new Vector2(0f, 0f);
		_scaleBarLine.anchorMax = new Vector2(0f, 0f);
		_scaleBarLine.pivot = new Vector2(0f, 0f);
		_scaleBarLine.anchoredPosition = Vector2.zero;
		_scaleBarLine.sizeDelta = new Vector2(48f, 2f);
	}

	/// <summary>Builds the right-hand Orbital Scan coverage, Sector Inspector, and Beacons list.</summary>
	private void BuildInspectorPane(Transform rightPanel) {
		GameObject covRow = ScreenBuilder.CreateRow(rightPanel, "CoverageHeader", height: 16f, spacing: 4f);
		TextMeshProUGUI covTitle = UiPrimitives.CreateLabel(covRow.transform, "ORBITAL SCAN", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		covTitle.raycastTarget = false;
		covTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_coverageLabel = UiPrimitives.CreateLabel(covRow.transform, "0%", 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_coverageLabel.alignment = TextAlignmentOptions.MidlineRight;
		_coverageLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(_coverageLabel.gameObject.AddComponent<LayoutElement>(), 42f);

		GameObject covTrack = UiPrimitives.CreateChild(rightPanel, "CovTrack", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(covTrack.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.SetFixedHeight(covTrack.GetComponent<LayoutElement>(), 6f, flexibleWidth: 1f);
		GameObject covFill = UiPrimitives.CreateChild(covTrack.transform, "Fill", typeof(RectTransform), typeof(Image));
		UiPrimitives.ConfigureSlicedImage(covFill.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextPrimary, raycastTarget: false);
		_coverageFillRect = covFill.GetComponent<RectTransform>();
		_coverageFillRect.anchorMin = Vector2.zero;
		_coverageFillRect.anchorMax = new Vector2(0f, 1f);
		_coverageFillRect.offsetMin = Vector2.zero;
		_coverageFillRect.offsetMax = Vector2.zero;

		_zeroScanHintLabel = UiPrimitives.CreateLabel(
			rightPanel,
			"Requires Rocket Surface Scanner in Low Orbit.",
			10.5f,
			ScreenTheme.TextMuted,
			FontStyles.Normal
		);
		_zeroScanHintLabel.enableWordWrapping = true;
		_zeroScanHintLabel.raycastTarget = false;
		LayoutElement zLe = _zeroScanHintLabel.gameObject.AddComponent<LayoutElement>();
		zLe.preferredHeight = 28f;
		zLe.flexibleWidth = 1f;

		ScreenBuilder.CreateDivider(rightPanel);
		ScreenBuilder.CreateSectionHeader(rightPanel, "SECTOR");

		_pinCoordsLabel = UiPrimitives.CreateLabel(rightPanel, "Select a sector", 11.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_pinCoordsLabel.enableWordWrapping = false;
		_pinCoordsLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_pinCoordsLabel.gameObject.AddComponent<LayoutElement>(), 17f, flexibleWidth: 1f);

		_pinBearingLabel = UiPrimitives.CreateLabel(rightPanel, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		_pinBearingLabel.enableWordWrapping = false;
		_pinBearingLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_pinBearingLabel.gameObject.AddComponent<LayoutElement>(), 14f, flexibleWidth: 1f);

		_pinRegionLabel = UiPrimitives.CreateLabel(rightPanel, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_pinRegionLabel.enableWordWrapping = false;
		_pinRegionLabel.overflowMode = TextOverflowModes.Ellipsis;
		_pinRegionLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_pinRegionLabel.gameObject.AddComponent<LayoutElement>(), 16f, flexibleWidth: 1f);

		_pinResourcesLabel = UiPrimitives.CreateLabel(rightPanel, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		_pinResourcesLabel.enableWordWrapping = true;
		_pinResourcesLabel.alignment = TextAlignmentOptions.TopLeft;
		_pinResourcesLabel.raycastTarget = false;
		LayoutElement resLe = _pinResourcesLabel.gameObject.AddComponent<LayoutElement>();
		resLe.minHeight = 16f;
		resLe.preferredHeight = 46f;
		resLe.flexibleWidth = 1f;

		ScreenBuilder.CreateDivider(rightPanel);

		GameObject bHeader = ScreenBuilder.CreateRow(rightPanel, "BeaconsHeader", height: 20f, spacing: 4f);
		TextMeshProUGUI bTitle = UiPrimitives.CreateLabel(bHeader.transform, "BEACONS", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		bTitle.raycastTarget = false;
		bTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_beaconsCheckbox = ScreenButtonBuilder.CreateCheckbox(
			bHeader.transform, "SHOW", false, OnBeaconsCheckboxChanged, width: 64f, height: 20f, fontSize: 10f);

		var (_, beaconContent, _, _) = ScreenListBuilder.Create(
			rightPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		_beaconListContent = beaconContent;
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_mapBoard == null) return;

		string title = GetCustomConsoleTitle() ?? "MAP";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		MapMotherboardPanel panel = _mapBoard._panel;
		if (panel == null) return;

		SyncTextures(panel);
		SyncToggleVisuals(panel);
		UpdateMapRectSize();
		ApplyMapTransform();
		RefreshCoverage(panel);
		RefreshGraticule();
		RefreshTrackableMarkers(panel);
		if (_hasPin) {
			RefreshPinInspector(panel);
		}
	}

	/// <summary>Synchronises the terrain, minables, and fog-of-war textures from vanilla's hidden panel.</summary>
	private void SyncTextures(MapMotherboardPanel panel) {
		if (_terrainImage != null && panel._mapImage != null && _terrainImage.texture != panel._mapImage.texture) {
			_terrainImage.texture = panel._mapImage.texture;
			_terrainImage.enabled = _terrainImage.texture != null;
		}
		if (_minablesImage != null) {
			Texture minTex = panel._deepMinablesImage != null ? panel._deepMinablesImage.texture : null;
			if (_minablesImage.texture != minTex) {
				_minablesImage.texture = minTex;
			}
			if (panel._deepMinablesImage != null) {
				_minablesImage.color = panel._deepMinablesImage.color;
			}
			bool showMinables = panel.DeepMinablesToggle != null && panel.DeepMinablesToggle.On && _minablesImage.texture != null;
			if (_minablesImage.enabled != showMinables) {
				_minablesImage.enabled = showMinables;
			}
		}
		if (_fogMaskImage != null) {
			Texture maskTex = panel._maskTexture != null
				? panel._maskTexture
				: (panel._mapMask != null ? panel._mapMask.texture : null);
			if (_fogMaskImage.texture != maskTex) {
				_fogMaskImage.texture = maskTex;
			}
			_fogMaskImage.color = ScreenTheme.LcdBlack;
			bool showFog = maskTex != null;
			if (_fogMaskImage.enabled != showFog) {
				_fogMaskImage.enabled = showFog;
			}
		}
	}

	/// <summary>Samples the 64x64 fog mask periodically to compute orbital scan coverage.</summary>
	private void RefreshCoverage(MapMotherboardPanel panel) {
		float now = Time.unscaledTime;
		if (now >= _nextCoveragePollTime) {
			_nextCoveragePollTime = now + 2f;
			Texture2D tex = panel._maskTexture;
			if (tex != null) {
				int revealed = 0;
				const int size = MapMotherboardPanel.MASK_TEX_SIZE;
				for (int y = 0; y < size; y++) {
					for (int x = 0; x < size; x++) {
						if (tex.GetPixel(x, y).a < 0.5f) revealed++;
					}
				}
				_cachedCoverage01 = revealed / (float)(size * size);
			}
		}

		bool hasAnyScan = _cachedCoverage01 > 0.0001f;
		if (_coverageLabel != null) {
			string pct = HeavyMotherboardFormatting.FormatPercent(_cachedCoverage01);
			if (_coverageLabel.text != pct) _coverageLabel.text = pct;
		}
		if (_coverageFillRect != null) {
			_coverageFillRect.anchorMax = new Vector2(_cachedCoverage01, 1f);
		}
		if (_zeroScanHintLabel != null && _zeroScanHintLabel.gameObject.activeSelf == hasAnyScan) {
			_zeroScanHintLabel.gameObject.SetActive(!hasAnyScan);
		}
		if (_deepOresToggleBtn != null && _deepOresToggleBtn.gameObject.activeSelf != hasAnyScan) {
			_deepOresToggleBtn.gameObject.SetActive(hasAnyScan);
		}
	}

	/// <summary>Updates the graticule's console home marker, BASE label, and clicked sector pin.</summary>
	private void RefreshGraticule() {
		if (_graticuleGraphic == null) return;
		bool hasHome = TryGetConsoleWorldPos(out Vector3 homePos);
		float worldOffset = Mathf.Max(1f, VoxelConstants.Offset);
		Vector2 homeNorm = hasHome
			? new Vector2(homePos.x / worldOffset, homePos.z / worldOffset)
			: Vector2.zero;
		_graticuleGraphic.SetMarkers(hasHome, homeNorm, _hasPin, _pinNorm, _zoom);

		if (_baseLabelRect != null) {
			if (_baseLabelRect.gameObject.activeSelf != hasHome) {
				_baseLabelRect.gameObject.SetActive(hasHome);
			}
			if (hasHome) {
				float halfSide = _lastAppliedMapSize * 0.5f;
				float invScale = 1f / Mathf.Max(0.5f, _zoom);
				_baseLabelRect.anchoredPosition = new Vector2(
					Mathf.Clamp(homeNorm.x, -1f, 1f) * halfSide + 9f * invScale,
					Mathf.Clamp(homeNorm.y, -1f, 1f) * halfSide
				);
				_baseLabelRect.localScale = Vector3.one * invScale;
			}
		}
	}

	/// <summary>Pans the map smoothly in response to a pointer drag across the viewport.</summary>
	private void PanByScreenDelta(PointerEventData eventData) {
		if (_mapViewport == null) return;
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_mapViewport, eventData.position, cam, out Vector2 curr)
			&& RectTransformUtility.ScreenPointToLocalPointInRectangle(_mapViewport, eventData.position - eventData.delta, cam, out Vector2 prev)) {
			_panOffset += curr - prev;
			ApplyMapTransform();
		}
	}

	/// <summary>Handles a pointer click on the planetary map to drop a pin and inspect that sector.</summary>
	private void OnMapClicked(PointerEventData eventData) {
		if (_mapTransform == null || _mapBoard?._panel == null) return;
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_mapTransform, eventData.position, cam, out Vector2 localPoint)) {
			return;
		}
		Rect r = _mapTransform.rect;
		if (r.width <= 1f || r.height <= 1f) return;

		float normX = Mathf.Clamp(localPoint.x / (r.width * 0.5f), -1f, 1f);
		float normZ = Mathf.Clamp(localPoint.y / (r.height * 0.5f), -1f, 1f);
		InspectNormalisedPoint(normX, normZ);
	}

	/// <summary>Sets the active inspection pin at normalised map coordinates (<c>-1..+1</c>) and refreshes details.</summary>
	private void InspectNormalisedPoint(float normX, float normZ) {
		_hasPin = true;
		_pinNorm = new Vector2(normX, normZ);
		float halfWorld = VoxelConstants.Size * 0.5f;
		_pinWorldX = Mathf.RoundToInt(normX * halfWorld);
		_pinWorldZ = Mathf.RoundToInt(normZ * halfWorld);
		RefreshGraticule();
		if (_mapBoard?._panel != null) {
			RefreshPinInspector(_mapBoard._panel);
		}
	}

	/// <summary>Populates the right-pane sector inspector for the active pin, gating region and ores behind orbital scan.</summary>
	private void RefreshPinInspector(MapMotherboardPanel panel) {
		if (_pinCoordsLabel != null) {
			string coords = $"GPS  X {_pinWorldX}, Z {_pinWorldZ}";
			if (_pinCoordsLabel.text != coords) _pinCoordsLabel.text = coords;
		}

		if (_pinBearingLabel != null) {
			string bearing = TryGetConsoleWorldPos(out Vector3 homePos)
				? HeavyMotherboardFormatting.FormatDistanceAndBearing(_pinWorldX - homePos.x, _pinWorldZ - homePos.z) + " of base"
				: string.Empty;
			if (_pinBearingLabel.text != bearing) _pinBearingLabel.text = bearing;
		}

		int maskX = Mathf.Clamp(Mathf.RoundToInt((_pinNorm.x * 0.5f + 0.5f) * MapMotherboardPanel.MASK_TEX_SIZE), 0, MapMotherboardPanel.MASK_TEX_SIZE - 1);
		int maskY = Mathf.Clamp(Mathf.RoundToInt((_pinNorm.y * 0.5f + 0.5f) * MapMotherboardPanel.MASK_TEX_SIZE), 0, MapMotherboardPanel.MASK_TEX_SIZE - 1);
		bool isRevealed = panel._maskTexture != null && panel.ReadMask(maskX, maskY).a < 0.5f;

		if (!isRevealed) {
			if (_pinRegionLabel != null) {
				_pinRegionLabel.text = "Unscanned sector";
				_pinRegionLabel.color = ScreenTheme.TextMuted;
			}
			if (_pinResourcesLabel != null && _pinResourcesLabel.text != string.Empty) {
				_pinResourcesLabel.text = string.Empty;
			}
			return;
		}

		string regionName = "Charted sector";
		GeographicRegionData geoData = WorldSetting.Current?.Data?.GeographicRegionData;
		if (geoData != null && RegionManager.TryGetRegionAtWorldPosition(geoData.RegionSet, new Vector3(_pinWorldX, 0f, _pinWorldZ), out var region)) {
			regionName = region.Name;
		}
		if (_pinRegionLabel != null) {
			_pinRegionLabel.text = regionName;
			_pinRegionLabel.color = ScreenTheme.TextPrimary;
		}

		_inspectSb.Clear();
		List<DeepMinablesGenerationData> deepData = WorldSetting.Current?.Data?.DeepMinablesData;
		if (deepData != null) {
			EvaluablePosition evalPos = new(_pinWorldX, 0f, _pinWorldZ);
			for (int i = 0; i < deepData.Count; i++) {
				if (deepData[i].Evaluate(evalPos)) {
					deepData[i].ReagentAction.ToolTip(_inspectSb, 0);
				}
			}
		}
		string resText = _inspectSb.Length > 0 ? _inspectSb.ToString().Trim() : "No deposits";
		if (_pinResourcesLabel != null && _pinResourcesLabel.text != resText) {
			_pinResourcesLabel.text = resText;
		}
	}

	/// <summary>Updates layer button and checkbox states to match vanilla's map layer flags.</summary>
	private void SyncToggleVisuals(MapMotherboardPanel panel) {
		bool minablesOn = panel.DeepMinablesToggle != null && panel.DeepMinablesToggle.On;
		bool beaconsOn = panel.TrackablesToggle != null && panel.TrackablesToggle.On;

		if (_deepOresToggleBtn != null) {
			ScreenButtonBuilder.SetVariant(_deepOresToggleBtn, minablesOn ? ScreenVariant.Light : ScreenVariant.Neutral);
		}
		if (_beaconsCheckbox != null && _beaconsCheckbox.isOn != beaconsOn) {
			_suppressBeaconCheckbox = true;
			_beaconsCheckbox.isOn = beaconsOn;
			_suppressBeaconCheckbox = false;
		}
	}

	/// <summary>Sizes the map content rect to a square matching the viewport's smaller dimension.</summary>
	private void UpdateMapRectSize() {
		if (_mapViewport == null || _mapTransform == null) return;
		Rect r = _mapViewport.rect;
		float side = Mathf.Max(120f, Mathf.Min(r.width, r.height));
		if (Mathf.Abs(side - _lastAppliedMapSize) > 0.5f) {
			_lastAppliedMapSize = side;
			_mapTransform.sizeDelta = new Vector2(side, side);
		}
	}

	/// <summary>Clamps and applies current pan, zoom, and physical distance scale bar.</summary>
	private void ApplyMapTransform() {
		if (_mapTransform == null) return;
		float maxPan = _lastAppliedMapSize * 0.5f * Mathf.Max(0f, _zoom - 0.5f);
		var (cx, cy) = HeavyMotherboardFormatting.ClampMapPan(_panOffset.x, _panOffset.y, maxPan);
		_panOffset = new Vector2(cx, cy);
		_mapTransform.localScale = Vector3.one * _zoom;
		_mapTransform.anchoredPosition = _panOffset;

		if (_zoomLabel != null) {
			_zoomLabel.text = HeavyMotherboardFormatting.FormatZoomPercent(_zoom);
		}

		// Update physical distance scale bar (choose a clean 250m / 500m / 1km length fitting ~35-80 UI px).
		if (_scaleBarLine != null && _scaleBarLabel != null && _lastAppliedMapSize > 10f) {
			float pxPerMetre = (_lastAppliedMapSize * _zoom) / Mathf.Max(1f, VoxelConstants.Size);
			float[] choices = [250f, 500f, 1000f, 2000f];
			float chosenMetres = 1000f;
			for (int i = 0; i < choices.Length; i++) {
				float px = choices[i] * pxPerMetre;
				if (px >= 32f && px <= 84f) {
					chosenMetres = choices[i];
					break;
				}
			}
			float barPx = Mathf.Clamp(chosenMetres * pxPerMetre, 20f, 92f);
			_scaleBarLine.sizeDelta = new Vector2(barPx, 2f);
			string label = chosenMetres >= 1000f ? $"{chosenMetres / 1000f:0.#} km" : $"{chosenMetres:0} m";
			if (_scaleBarLabel.text != label) _scaleBarLabel.text = label;
		}
	}

	/// <summary>Updates pooled beacon markers on the map and the clickable right-pane Beacons list.</summary>
	private void RefreshTrackableMarkers(MapMotherboardPanel panel) {
		bool showOnMap = panel.TrackablesToggle != null && panel.TrackablesToggle.On;
		float halfSide = _lastAppliedMapSize * 0.5f;
		float worldOffset = Mathf.Max(1f, VoxelConstants.Offset);
		float invScale = 1f / Mathf.Max(0.5f, _zoom);

		List<(long id, string name, Vector3 pos, Color col)> activeBeacons = new();
		_beaconSigSb.Clear();

		foreach (ITrackable trackable in ITrackable.Trackables) {
			if (trackable is Beacon { ParentSlot: null, OnOff: true, Powered: true } beacon && beacon.IsAlive()) {
				Color col = beacon.CustomColor?.Color ?? ScreenTheme.VariantSuccess;
				activeBeacons.Add((beacon.ReferenceId, beacon.DisplayName ?? "Beacon", beacon.Transform.position, col));
				_beaconSigSb.Append(beacon.ReferenceId).Append(':').Append(beacon.DisplayName).Append(';');
			} else if (trackable is FixedBeacon { OnOff: true, Powered: true } fixedBeacon && fixedBeacon.IsAlive()) {
				Color col = fixedBeacon.CustomColor?.Color ?? ScreenTheme.VariantSuccess;
				activeBeacons.Add((fixedBeacon.ReferenceId, fixedBeacon.DisplayName ?? "Beacon", fixedBeacon.Transform.position, col));
				_beaconSigSb.Append(fixedBeacon.ReferenceId).Append(':').Append(fixedBeacon.DisplayName).Append(';');
			}
		}

		int shown = 0;
		if (showOnMap && _markersContainer != null) {
			for (int i = 0; i < activeBeacons.Count; i++) {
				var (_, name, pos, col) = activeBeacons[i];
				GameObject marker = GetOrCreateMarker(shown++);
				marker.SetActive(true);
				RectTransform rt = marker.GetComponent<RectTransform>();
				rt.anchoredPosition = new Vector2((pos.x / worldOffset) * halfSide, (pos.z / worldOffset) * halfSide);
				rt.localScale = Vector3.one * invScale;

				Image dot = marker.GetComponent<Image>();
				if (dot != null) dot.color = col;
				TextMeshProUGUI lbl = marker.GetComponentInChildren<TextMeshProUGUI>();
				if (lbl != null && lbl.text != name) lbl.text = name;
			}
		}
		HideUnusedMarkers(shown);

		string sig = _beaconSigSb.ToString();
		if (_beaconListContent != null && (sig != _lastBeaconListSig || _beaconListContent.childCount == 0)) {
			_lastBeaconListSig = sig;
			UiPrimitives.ClearChildren(_beaconListContent);
			if (activeBeacons.Count == 0) {
				CreateMutedHint(_beaconListContent, "None active");
			} else {
				for (int i = 0; i < activeBeacons.Count; i++) {
					var (_, name, pos, _) = activeBeacons[i];
					Vector3 capturedPos = pos;
					ScreenListBuilder.CreateItem(
						_beaconListContent,
						name,
						() => FocusWorldPosition(capturedPos),
						selected: false,
						height: 26f
					);
				}
			}
		}
	}

	/// <summary>Centres the map on <paramref name="worldPos"/> and inspects its sector.</summary>
	private void FocusWorldPosition(Vector3 worldPos) {
		float worldOffset = Mathf.Max(1f, VoxelConstants.Offset);
		float normX = Mathf.Clamp(worldPos.x / worldOffset, -1f, 1f);
		float normZ = Mathf.Clamp(worldPos.z / worldOffset, -1f, 1f);
		float halfSide = _lastAppliedMapSize * 0.5f;
		_panOffset = new Vector2(-normX * halfSide * _zoom, -normZ * halfSide * _zoom);
		ApplyMapTransform();
		InspectNormalisedPoint(normX, normZ);
	}

	/// <summary>Centres the map on the host console's world position and inspects its sector.</summary>
	private void FocusHome() {
		if (TryGetConsoleWorldPos(out Vector3 homePos)) {
			FocusWorldPosition(homePos);
		}
	}

	/// <summary>Returns the world position of the host computer or console containing this map motherboard.</summary>
	private bool TryGetConsoleWorldPos(out Vector3 pos) {
		Thing hostThing = _mapBoard?.ParentComputer?.AsThing();
		if (hostThing != null && hostThing.Transform != null) {
			pos = hostThing.Transform.position;
			return true;
		}
		pos = Vector3.zero;
		return false;
	}

	/// <summary>Returns a pooled marker object at <paramref name="index"/>, creating one if needed.</summary>
	private GameObject GetOrCreateMarker(int index) {
		while (_markerPool.Count <= index) {
			GameObject dot = UiPrimitives.CreateChild(
				_markersContainer, $"Beacon_{_markerPool.Count}", typeof(RectTransform), typeof(Image));
			RectTransform rt = dot.GetComponent<RectTransform>();
			rt.anchorMin = new Vector2(0.5f, 0.5f);
			rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot = new Vector2(0.5f, 0.5f);
			rt.sizeDelta = new Vector2(8f, 8f);

			Image img = dot.GetComponent<Image>();
			img.sprite = ScreenAssets.CircleFill;
			img.raycastTarget = false;

			TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
				dot.transform, string.Empty, 10f, ScreenTheme.TextPrimary, FontStyles.Bold);
			lbl.enableWordWrapping = false;
			lbl.alignment = TextAlignmentOptions.MidlineLeft;
			lbl.raycastTarget = false;
			RectTransform lrt = lbl.rectTransform;
			lrt.anchorMin = new Vector2(1f, 0.5f);
			lrt.anchorMax = new Vector2(1f, 0.5f);
			lrt.pivot = new Vector2(0f, 0.5f);
			lrt.anchoredPosition = new Vector2(4f, 0f);
			lrt.sizeDelta = new Vector2(96f, 16f);

			_markerPool.Add(dot);
		}
		return _markerPool[index];
	}

	/// <summary>Deactivates excess pooled markers beyond <paramref name="usedCount"/>.</summary>
	private void HideUnusedMarkers(int usedCount) {
		for (int i = usedCount; i < _markerPool.Count; i++) {
			if (_markerPool[i] != null && _markerPool[i].activeSelf) {
				_markerPool[i].SetActive(false);
			}
		}
	}

	/// <summary>Toggles the deep minables overlay via vanilla's hidden map panel.</summary>
	private void ToggleDeepMinables() {
		MapMotherboardPanel panel = _mapBoard?._panel;
		if (panel?.DeepMinablesToggle == null) return;
		panel.DeepMinablesToggle.Set(!panel.DeepMinablesToggle.On);
		panel.ToggleDeepMinables();
		ConsoleBoardHost.NotifyDirty(_mapBoard);
	}

	/// <summary>Toggles beacon map markers from the sidebar checkbox.</summary>
	private void OnBeaconsCheckboxChanged(bool enabled) {
		if (_suppressBeaconCheckbox) return;
		MapMotherboardPanel panel = _mapBoard?._panel;
		if (panel?.TrackablesToggle == null) return;
		panel.TrackablesToggle.Set(enabled);
		panel.UpdateTrackables();
		ConsoleBoardHost.NotifyDirty(_mapBoard);
	}

	/// <summary>Adjusts the map zoom level within configured min/max bounds.</summary>
	private void AdjustZoom(float delta) {
		_zoom = HeavyMotherboardFormatting.ClampMapZoom(_zoom + delta, MinZoom, MaxZoom);
		ApplyMapTransform();
		RefreshGraticule();
		if (_mapBoard?._panel != null) {
			RefreshTrackableMarkers(_mapBoard._panel);
		}
	}

	/// <summary>Resets map pan and zoom to the default centred overview.</summary>
	private void ResetView() {
		_zoom = 1f;
		_panOffset = Vector2.zero;
		ApplyMapTransform();
		RefreshGraticule();
		if (_mapBoard?._panel != null) {
			RefreshTrackableMarkers(_mapBoard._panel);
		}
	}

	/// <summary>Creates a stretched <see cref="RawImage"/> overlay layer inside the map stage.</summary>
	private static RawImage CreateMapLayer(Transform parent, string name) {
		GameObject go = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(go.GetComponent<RectTransform>());
		RawImage img = go.GetComponent<RawImage>();
		img.raycastTarget = false;
		img.enabled = false;
		return img;
	}
}
