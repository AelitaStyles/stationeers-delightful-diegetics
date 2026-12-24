// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using UI.Motherboard;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Forwards scroll, drag-to-pan, and click-to-pin pointer events on the planetary map viewport.</summary>
internal sealed class MapViewportInteraction : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IPointerClickHandler {
	/// <summary>Invoked with +1 or -1 when the user scrolls to zoom.</summary>
	public Action<float> OnZoomDelta;
	/// <summary>Invoked while the user drags to pan the map.</summary>
	public Action<PointerEventData> OnPanDrag;
	/// <summary>Invoked when the user clicks (without dragging) to place a pin.</summary>
	public Action<PointerEventData> OnClick;

	/// <summary>Screen position where the current drag began.</summary>
	private Vector2 _dragStartPos;
	/// <summary>Whether the pointer has moved far enough to count as a drag rather than a click.</summary>
	private bool _dragged;

	/// <inheritdoc />
	public void OnScroll(PointerEventData eventData) {
		if (eventData == null || Mathf.Abs(eventData.scrollDelta.y) < 0.01f) {
			return;
		}
		OnZoomDelta?.Invoke(eventData.scrollDelta.y > 0f ? 1f : -1f);
	}

	/// <inheritdoc />
	public void OnBeginDrag(PointerEventData eventData) {
		if (eventData == null || eventData.button != PointerEventData.InputButton.Left) {
			return;
		}
		_dragStartPos = eventData.position;
		_dragged = false;
	}

	/// <inheritdoc />
	public void OnDrag(PointerEventData eventData) {
		if (eventData == null || eventData.button != PointerEventData.InputButton.Left) {
			return;
		}
		if ((eventData.position - _dragStartPos).sqrMagnitude > 25f) {
			_dragged = true;
		}
		OnPanDrag?.Invoke(eventData);
	}

	/// <inheritdoc />
	public void OnPointerClick(PointerEventData eventData) {
		if (eventData == null || eventData.button != PointerEventData.InputButton.Left) {
			return;
		}
		if (_dragged) {
			_dragged = false;
			return;
		}
		OnClick?.Invoke(eventData);
	}
}

/// <summary>
/// Left-pane planetary map viewport (terrain/minables/fog layers, graticule, scale bar, pooled markers,
/// and zoom/pan controls) for <see cref="MapMotherboardAdapter"/>.
/// </summary>
internal sealed class MapViewportPanel {
	/// <summary>Candidate scale bar lengths in metres.</summary>
	private static readonly float[] ScaleBarChoices = [250f, 500f, 1000f, 2000f];

	/// <summary>Pool of reusable beacon marker objects.</summary>
	private readonly List<GameObject> _markerPool = new();
	/// <summary>Clipping viewport that holds the map.</summary>
	private readonly RectTransform _viewport;
	/// <summary>Panned and zoomed transform that contains all map layers.</summary>
	private readonly RectTransform _mapTransform;
	/// <summary>Terrain layer image.</summary>
	private readonly RawImage _terrainImage;
	/// <summary>Deep minables overlay image.</summary>
	private readonly RawImage _minablesImage;
	/// <summary>Fog of war mask overlay image.</summary>
	private readonly RawImage _fogMaskImage;
	/// <summary>Latitude and longitude grid with home and pin markers.</summary>
	private readonly MapGraticuleGraphic _graticule;
	/// <summary>Label placed beside the home marker.</summary>
	private readonly RectTransform _baseLabelRect;
	/// <summary>Parent of the pooled beacon markers.</summary>
	private readonly RectTransform _markersContainer;
	/// <summary>Line segment of the scale bar.</summary>
	private readonly RectTransform _scaleBarLine;
	/// <summary>Text of the scale bar, such as 500 m.</summary>
	private readonly TextMeshProUGUI _scaleBarLabel;
	/// <summary>Current zoom percentage text.</summary>
	private readonly TextMeshProUGUI _zoomLabel;

	/// <summary>Side length in pixels last applied to the map rectangle.</summary>
	public float LastAppliedMapSize { get; private set; }

	/// <summary>Builds the viewport widgets and wires the navigation callbacks.</summary>
	public MapViewportPanel(
		RectTransform leftPanel,
		Action<float> onZoomStep,
		Action<PointerEventData> onPanDrag,
		Action<PointerEventData> onClick,
		Action onResetView,
		Action onFocusHome
	) {
		var built = MapViewportBuilder.Build(leftPanel, onZoomStep, onPanDrag, onClick, onResetView, onFocusHome);
		_viewport = built.Viewport;
		_mapTransform = built.MapTransform;
		_terrainImage = built.TerrainImage;
		_minablesImage = built.MinablesImage;
		_fogMaskImage = built.FogMaskImage;
		_graticule = built.Graticule;
		_baseLabelRect = built.BaseLabelRect;
		_markersContainer = built.MarkersContainer;
		_scaleBarLine = built.ScaleBarLine;
		_scaleBarLabel = built.ScaleBarLabel;
		_zoomLabel = built.ZoomLabel;
	}

	/// <summary>Copies the terrain, minables and fog textures from the vanilla panel.</summary>
	public void SyncTextures(MapMotherboardPanel panel) {
		SyncTerrainTexture(panel);
		SyncMinablesTexture(panel);
		SyncFogMaskTexture(panel);
	}

	/// <summary>Resizes the map to the largest square that fits the viewport.</summary>
	public void UpdateMapRectSize() {
		if (_viewport == null || _mapTransform == null) {
			return;
		}
		Rect r = _viewport.rect;
		float side = Mathf.Max(120f, Mathf.Min(r.width, r.height));
		if (Mathf.Abs(side - LastAppliedMapSize) > 0.5f) {
			LastAppliedMapSize = side;
			_mapTransform.sizeDelta = new Vector2(side, side);
		}
	}

	/// <summary>Applies zoom and clamped pan to the map, and returns the clamped pan offset.</summary>
	public Vector2 ApplyTransform(float zoom, Vector2 panOffset) {
		if (_mapTransform == null) {
			return panOffset;
		}
		float maxPan = LastAppliedMapSize * 0.5f * Mathf.Max(0f, zoom - 0.5f);
		var (cx, cy) = HeavyMotherboardFormatting.ClampMapPan(panOffset.x, panOffset.y, maxPan);
		Vector2 clamped = new(cx, cy);
		_mapTransform.localScale = Vector3.one * zoom;
		_mapTransform.anchoredPosition = clamped;

		if (_zoomLabel != null) {
			_zoomLabel.text = HeavyMotherboardFormatting.FormatZoomPercent(zoom);
		}

		UpdateScaleBar(zoom);
		return clamped;
	}

	/// <summary>Updates the grid markers and home label.</summary>
	public void RefreshGraticule(bool hasHome, Vector2 homeNorm, bool hasPin, Vector2 pinNorm, float zoom) {
		if (_graticule == null) {
			return;
		}
		_graticule.SetMarkers(hasHome, homeNorm, hasPin, pinNorm, zoom);
		UpdateBaseLabel(hasHome, homeNorm, zoom);
	}

	/// <summary>Converts a pointer drag into a pan delta in viewport space.</summary>
	public bool TryComputePanDelta(PointerEventData eventData, out Vector2 delta) =>
		MapBoardControlHelper.TryComputePanDelta(_viewport, eventData, out delta);

	/// <summary>Converts a pointer click into normalised map coordinates.</summary>
	public bool TryClickToNormalised(PointerEventData eventData, out float normX, out float normZ) =>
		MapBoardControlHelper.TryClickToNormalised(_mapTransform, eventData, out normX, out normZ);

	/// <summary>Shows one marker per active beacon and hides any spare pooled markers.</summary>
	public void UpdateBeaconMarkers(bool showOnMap, List<MapBeaconEntry> activeBeacons, float zoom) {
		int shown = 0;
		if (showOnMap && _markersContainer != null) {
			float halfSide = LastAppliedMapSize * 0.5f;
			float worldOffset = Mathf.Max(1f, VoxelConstants.Offset);
			float invScale = 1f / Mathf.Max(0.5f, zoom);

			for (int i = 0; i < activeBeacons.Count; i++) {
				ApplyBeaconMarker(shown++, activeBeacons[i], halfSide, worldOffset, invScale);
			}
		}
		HideUnusedMarkers(shown);
	}

	/// <summary>Mirrors vanilla's terrain texture onto the terrain layer.</summary>
	private void SyncTerrainTexture(MapMotherboardPanel panel) {
		if (_terrainImage != null && panel._mapImage != null && _terrainImage.texture != panel._mapImage.texture) {
			_terrainImage.texture = panel._mapImage.texture;
			_terrainImage.enabled = _terrainImage.texture != null;
		}
	}

	/// <summary>Mirrors vanilla's deep minables texture and visibility onto the minables layer.</summary>
	private void SyncMinablesTexture(MapMotherboardPanel panel) {
		if (_minablesImage == null) {
			return;
		}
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

	/// <summary>Mirrors vanilla's fog mask onto the fog layer.</summary>
	private void SyncFogMaskTexture(MapMotherboardPanel panel) {
		if (_fogMaskImage == null) {
			return;
		}
		Texture maskTex = ResolveMaskTexture(panel);
		if (_fogMaskImage.texture != maskTex) {
			_fogMaskImage.texture = maskTex;
		}
		_fogMaskImage.color = ScreenTheme.LcdBlack;
		bool showFog = maskTex != null;
		if (_fogMaskImage.enabled != showFog) {
			_fogMaskImage.enabled = showFog;
		}
	}

	/// <summary>Returns the fog mask texture, preferring the generated one over the vanilla image.</summary>
	private static Texture ResolveMaskTexture(MapMotherboardPanel panel) {
		if (panel._maskTexture != null) {
			return panel._maskTexture;
		}
		return panel._mapMask != null ? panel._mapMask.texture : null;
	}

	/// <summary>Resizes and relabels the scale bar for the current zoom.</summary>
	private void UpdateScaleBar(float zoom) {
		if (_scaleBarLine == null || _scaleBarLabel == null || LastAppliedMapSize <= 10f) {
			return;
		}
		float pxPerMetre = (LastAppliedMapSize * zoom) / Mathf.Max(1f, VoxelConstants.Size);
		float chosenMetres = PickScaleBarLength(pxPerMetre);
		float barPx = Mathf.Clamp(chosenMetres * pxPerMetre, 20f, 92f);
		_scaleBarLine.sizeDelta = new Vector2(barPx, 2f);
		string label = chosenMetres >= 1000f ? $"{chosenMetres / 1000f:0.#} km" : $"{chosenMetres:0} m";
		if (_scaleBarLabel.text != label) {
			_scaleBarLabel.text = label;
		}
	}

	/// <summary>Picks the first scale bar length that renders at a comfortable pixel width.</summary>
	private static float PickScaleBarLength(float pxPerMetre) {
		for (int i = 0; i < ScaleBarChoices.Length; i++) {
			float px = ScaleBarChoices[i] * pxPerMetre;
			if (px >= 32f && px <= 84f) {
				return ScaleBarChoices[i];
			}
		}
		return 1000f;
	}

	/// <summary>Shows and positions the home label, counter-scaled so it stays readable when zoomed.</summary>
	private void UpdateBaseLabel(bool hasHome, Vector2 homeNorm, float zoom) {
		if (_baseLabelRect == null) {
			return;
		}
		if (_baseLabelRect.gameObject.activeSelf != hasHome) {
			_baseLabelRect.gameObject.SetActive(hasHome);
		}
		if (!hasHome) {
			return;
		}
		float halfSide = LastAppliedMapSize * 0.5f;
		float invScale = 1f / Mathf.Max(0.5f, zoom);
		_baseLabelRect.anchoredPosition = new Vector2(
			Mathf.Clamp(homeNorm.x, -1f, 1f) * halfSide + 9f * invScale,
			Mathf.Clamp(homeNorm.y, -1f, 1f) * halfSide
		);
		_baseLabelRect.localScale = Vector3.one * invScale;
	}

	/// <summary>Positions one beacon marker, creating it if needed.</summary>
	private void ApplyBeaconMarker(int index, MapBeaconEntry entry, float halfSide, float worldOffset, float invScale) {
		GameObject marker = GetOrCreateMarker(index);
		MapBoardControlHelper.UpdateBeaconMarker(marker, entry, halfSide, worldOffset, invScale);
	}

	/// <summary>Returns the pooled marker at the index, growing the pool as required.</summary>
	private GameObject GetOrCreateMarker(int index) {
		while (_markerPool.Count <= index) {
			_markerPool.Add(MapViewportBuilder.CreateBeaconMarker(_markersContainer, _markerPool.Count));
		}
		return _markerPool[index];
	}

	/// <summary>Hides pooled markers beyond the number currently in use.</summary>
	private void HideUnusedMarkers(int usedCount) {
		for (int i = usedCount; i < _markerPool.Count; i++) {
			if (_markerPool[i] != null && _markerPool[i].activeSelf) {
				_markerPool[i].SetActive(false);
			}
		}
	}
}

/// <summary>Widget construction helper for <see cref="MapViewportPanel"/>.</summary>
internal static class MapViewportBuilder {
	/// <summary>Handles to the widgets produced by building the viewport.</summary>
	public readonly struct BuiltViewport {
		/// <summary>Clipping viewport.</summary>
		public readonly RectTransform Viewport;
		/// <summary>Map container transform.</summary>
		public readonly RectTransform MapTransform;
		/// <summary>Terrain layer.</summary>
		public readonly RawImage TerrainImage;
		/// <summary>Deep minables layer.</summary>
		public readonly RawImage MinablesImage;
		/// <summary>Fog mask layer.</summary>
		public readonly RawImage FogMaskImage;
		/// <summary>Grid graphic.</summary>
		public readonly MapGraticuleGraphic Graticule;
		/// <summary>Home label rectangle.</summary>
		public readonly RectTransform BaseLabelRect;
		/// <summary>Beacon marker container.</summary>
		public readonly RectTransform MarkersContainer;
		/// <summary>Scale bar line.</summary>
		public readonly RectTransform ScaleBarLine;
		/// <summary>Scale bar text.</summary>
		public readonly TextMeshProUGUI ScaleBarLabel;
		/// <summary>Zoom percentage text.</summary>
		public readonly TextMeshProUGUI ZoomLabel;

		/// <summary>Bundles the built widgets.</summary>
		public BuiltViewport(
			RectTransform viewport,
			RectTransform mapTransform,
			RawImage terrainImage,
			RawImage minablesImage,
			RawImage fogMaskImage,
			MapGraticuleGraphic graticule,
			RectTransform baseLabelRect,
			RectTransform markersContainer,
			RectTransform scaleBarLine,
			TextMeshProUGUI scaleBarLabel,
			TextMeshProUGUI zoomLabel
		) {
			Viewport = viewport;
			MapTransform = mapTransform;
			TerrainImage = terrainImage;
			MinablesImage = minablesImage;
			FogMaskImage = fogMaskImage;
			Graticule = graticule;
			BaseLabelRect = baseLabelRect;
			MarkersContainer = markersContainer;
			ScaleBarLine = scaleBarLine;
			ScaleBarLabel = scaleBarLabel;
			ZoomLabel = zoomLabel;
		}
	}

	/// <summary>Builds the viewport, map layers, overlays and navigation row.</summary>
	public static BuiltViewport Build(
		RectTransform leftPanel,
		Action<float> onZoomStep,
		Action<PointerEventData> onPanDrag,
		Action<PointerEventData> onClick,
		Action onResetView,
		Action onFocusHome
	) {
		GameObject vpGo = UiPrimitives.CreateChild(
			leftPanel, "MapViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(LayoutElement));
		vpGo.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		LayoutElement vpLe = vpGo.GetComponent<LayoutElement>();
		vpLe.flexibleWidth = 1f;
		vpLe.flexibleHeight = 1f;
		RectTransform viewport = vpGo.GetComponent<RectTransform>();

		MapViewportInteraction interaction = vpGo.AddComponent<MapViewportInteraction>();
		interaction.OnZoomDelta = onZoomStep;
		interaction.OnPanDrag = onPanDrag;
		interaction.OnClick = onClick;

		RectTransform mapTransform = CreateMapTransform(viewport);
		RawImage terrain = CreateMapLayer(mapTransform, "TerrainLayer");
		RawImage minables = CreateMapLayer(mapTransform, "MinablesLayer");
		RawImage fogMask = CreateMapLayer(mapTransform, "FogMaskLayer");

		GameObject gratGo = UiPrimitives.CreateChild(mapTransform, "GraticuleLayer", typeof(RectTransform), typeof(MapGraticuleGraphic));
		UiPrimitives.StretchFull(gratGo.GetComponent<RectTransform>());
		MapGraticuleGraphic graticule = gratGo.GetComponent<MapGraticuleGraphic>();
		graticule.raycastTarget = false;

		RectTransform baseLabelRect = CreateBaseLabel(mapTransform);
		GameObject markersGo = UiPrimitives.CreateChild(mapTransform, "TrackableMarkers", typeof(RectTransform));
		RectTransform markersContainer = UiPrimitives.StretchFull(markersGo.GetComponent<RectTransform>());

		CreateNorthIndicator(viewport);
		(RectTransform scaleBarLine, TextMeshProUGUI scaleBarLabel) = BuildScaleBar(viewport);
		TextMeshProUGUI zoomLabel = BuildNavBar(leftPanel, onZoomStep, onResetView, onFocusHome);

		return new BuiltViewport(
			viewport, mapTransform, terrain, minables, fogMask, graticule,
			baseLabelRect, markersContainer, scaleBarLine, scaleBarLabel, zoomLabel);
	}

	/// <summary>Creates one beacon marker dot with a text label beside it.</summary>
	public static GameObject CreateBeaconMarker(Transform parent, int index) {
		GameObject dot = UiPrimitives.CreateChild(parent, $"Beacon_{index}", typeof(RectTransform), typeof(Image));
		RectTransform rt = dot.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.sizeDelta = new Vector2(8f, 8f);

		Image img = dot.GetComponent<Image>();
		img.sprite = ScreenAssets.CircleFill;
		img.raycastTarget = false;

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(dot.transform, string.Empty, 10f, ScreenTheme.TextPrimary, FontStyles.Bold);
		lbl.enableWordWrapping = false;
		lbl.alignment = TextAlignmentOptions.MidlineLeft;
		lbl.raycastTarget = false;
		RectTransform lrt = lbl.rectTransform;
		lrt.anchorMin = new Vector2(1f, 0.5f);
		lrt.anchorMax = new Vector2(1f, 0.5f);
		lrt.pivot = new Vector2(0f, 0.5f);
		lrt.anchoredPosition = new Vector2(4f, 0f);
		lrt.sizeDelta = new Vector2(96f, 16f);
		return dot;
	}

	/// <summary>Creates the centred, zoomable map container.</summary>
	private static RectTransform CreateMapTransform(RectTransform viewport) {
		GameObject mapRoot = UiPrimitives.CreateChild(viewport, "MapTransform", typeof(RectTransform));
		RectTransform rt = mapRoot.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.anchoredPosition = Vector2.zero;
		rt.sizeDelta = new Vector2(320f, 320f);
		return rt;
	}

	/// <summary>Creates a full-size, non-interactive raw image layer.</summary>
	private static RawImage CreateMapLayer(Transform parent, string name) {
		GameObject go = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(go.GetComponent<RectTransform>());
		RawImage img = go.GetComponent<RawImage>();
		img.raycastTarget = false;
		img.enabled = false;
		return img;
	}

	/// <summary>Creates the hidden home label.</summary>
	private static RectTransform CreateBaseLabel(Transform parent) {
		TextMeshProUGUI baseLbl = UiPrimitives.CreateLabel(parent, "BASE", 9.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		baseLbl.alignment = TextAlignmentOptions.MidlineLeft;
		baseLbl.enableWordWrapping = false;
		baseLbl.raycastTarget = false;
		RectTransform rt = baseLbl.rectTransform;
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0f, 0.5f);
		rt.sizeDelta = new Vector2(44f, 14f);
		rt.gameObject.SetActive(false);
		return rt;
	}

	/// <summary>Adds the fixed north indicator at the top of the viewport.</summary>
	private static void CreateNorthIndicator(RectTransform viewport) {
		TextMeshProUGUI northLbl = UiPrimitives.CreateLabel(viewport, "N", 10.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		northLbl.alignment = TextAlignmentOptions.Top;
		northLbl.raycastTarget = false;
		RectTransform nRt = northLbl.rectTransform;
		nRt.anchorMin = new Vector2(0.5f, 1f);
		nRt.anchorMax = new Vector2(0.5f, 1f);
		nRt.pivot = new Vector2(0.5f, 1f);
		nRt.anchoredPosition = new Vector2(0f, -4f);
		nRt.sizeDelta = new Vector2(24f, 16f);
	}

	/// <summary>Builds the scale bar container, returning its line and label.</summary>
	private static (RectTransform Line, TextMeshProUGUI Label) BuildScaleBar(RectTransform viewport) {
		GameObject container = UiPrimitives.CreateChild(viewport, "ScaleBar", typeof(RectTransform));
		RectTransform crt = container.GetComponent<RectTransform>();
		crt.anchorMin = Vector2.zero;
		crt.anchorMax = Vector2.zero;
		crt.pivot = Vector2.zero;
		crt.anchoredPosition = new Vector2(8f, 6f);
		crt.sizeDelta = new Vector2(96f, 20f);

		TextMeshProUGUI label = UiPrimitives.CreateLabel(container.transform, "1 km", 9.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.BottomLeft;
		label.raycastTarget = false;
		RectTransform lrt = label.rectTransform;
		lrt.anchorMin = Vector2.zero;
		lrt.anchorMax = Vector2.one;
		lrt.offsetMin = new Vector2(0f, 5f);
		lrt.offsetMax = Vector2.zero;

		GameObject lineGo = UiPrimitives.CreateChild(container.transform, "Line", typeof(RectTransform), typeof(Image));
		UiPrimitives.ConfigureSlicedImage(lineGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextMuted, raycastTarget: false);
		RectTransform line = lineGo.GetComponent<RectTransform>();
		line.anchorMin = Vector2.zero;
		line.anchorMax = Vector2.zero;
		line.pivot = Vector2.zero;
		line.anchoredPosition = Vector2.zero;
		line.sizeDelta = new Vector2(48f, 2f);
		return (line, label);
	}

	/// <summary>Builds the zoom, reset and home buttons, returning the zoom label.</summary>
	private static TextMeshProUGUI BuildNavBar(
		RectTransform leftPanel,
		Action<float> onZoomStep,
		Action onResetView,
		Action onFocusHome
	) {
		GameObject navRow = ScreenBuilder.CreateRow(leftPanel, "MapNavRow", height: 24f, spacing: 4f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "-", () => onZoomStep(-1f), width: 28f, height: 22f);
		TextMeshProUGUI zoomLabel = UiPrimitives.CreateLabel(navRow.transform, "100%", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		zoomLabel.alignment = TextAlignmentOptions.Center;
		zoomLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(zoomLabel.gameObject.AddComponent<LayoutElement>(), 42f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "+", () => onZoomStep(1f), width: 28f, height: 22f);
		UiPrimitives.AddFlexSpacer(navRow.transform, "NavSpacer");
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "RESET", onResetView, width: 56f, height: 22f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "BASE", onFocusHome, width: 52f, height: 22f);
		return zoomLabel;
	}
}
