// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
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

/// <summary>Snapshot of one active trackable beacon for map marker and sidebar rendering.</summary>
internal readonly struct MapBeaconEntry {
	/// <summary>Unique reference ID of the beacon.</summary>
	public readonly long Id;
	/// <summary>Display name shown on the map and in the sidebar list.</summary>
	public readonly string Name;
	/// <summary>World position of the beacon.</summary>
	public readonly Vector3 Position;
	/// <summary>Colour used for the beacon marker.</summary>
	public readonly Color Color;

	/// <summary>Creates a snapshot of a beacon.</summary>
	public MapBeaconEntry(long id, string name, Vector3 position, Color color) {
		Id = id;
		Name = name;
		Position = position;
		Color = color;
	}
}

/// <summary>
/// World-state queries for <see cref="MapMotherboardAdapter"/>: fog coverage sampling,
/// sector region/deep-minable inspection, and active beacon discovery.
/// </summary>
internal static class MapWorldQuery {
	/// <summary>Computes revealed planetary fraction (<c>0..1</c>) from vanilla's 64x64 fog mask texture.</summary>
	public static float SampleCoverage01(Texture2D maskTex) {
		if (maskTex == null) {
			return 0f;
		}
		int revealed = 0;
		const int size = MapMotherboardPanel.MASK_TEX_SIZE;
		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				if (maskTex.GetPixel(x, y).a < 0.5f) {
					revealed++;
				}
			}
		}
		return revealed / (float)(size * size);
	}

	/// <summary>Returns <c>true</c> if the normalised map coordinate (<c>-1..+1</c>) has been scanned.</summary>
	public static bool IsSectorRevealed(MapMotherboardPanel panel, Vector2 pinNorm) {
		if (panel?._maskTexture == null) {
			return false;
		}
		int maskX = ToMaskCoord(pinNorm.x);
		int maskY = ToMaskCoord(pinNorm.y);
		return panel.ReadMask(maskX, maskY).a < 0.5f;
	}

	/// <summary>Queries geographic region name and deep-minable deposit summary at the given world XZ coordinate.</summary>
	public static void QuerySectorDetails(int worldX, int worldZ, StringBuilder sb, out string regionName, out string resourcesText) {
		regionName = ResolveRegionName(worldX, worldZ);

		sb.Clear();
		List<DeepMinablesGenerationData> deepData = WorldSetting.Current?.Data?.DeepMinablesData;
		if (deepData != null) {
			EvaluablePosition evalPos = new(worldX, 0f, worldZ);
			for (int i = 0; i < deepData.Count; i++) {
				if (deepData[i].Evaluate(evalPos)) {
					deepData[i].ReagentAction.ToolTip(sb, 0);
				}
			}
		}
		resourcesText = sb.Length > 0 ? sb.ToString().Trim() : "No deposits";
	}

	/// <summary>Looks up the named geographic region at a world XZ position, falling back to a generic label.</summary>
	private static string ResolveRegionName(int worldX, int worldZ) {
		GeographicRegionData geoData = WorldSetting.Current?.Data?.GeographicRegionData;
		if (geoData != null && RegionManager.TryGetRegionAtWorldPosition(geoData.RegionSet, new Vector3(worldX, 0f, worldZ), out var region)) {
			return region.Name;
		}
		return "Charted sector";
	}

	/// <summary>Collects all powered, alive beacons into <paramref name="dest"/> and builds a change-detection signature.</summary>
	public static string CollectActiveBeacons(List<MapBeaconEntry> dest, StringBuilder sigSb) {
		dest.Clear();
		sigSb.Clear();
		foreach (ITrackable trackable in ITrackable.Trackables) {
			if (TryCreateBeaconEntry(trackable, out MapBeaconEntry entry)) {
				dest.Add(entry);
				sigSb.Append(entry.Id).Append(':').Append(entry.Name).Append(';');
			}
		}
		return sigSb.ToString();
	}

	/// <summary>Builds a beacon entry from either a handheld or a fixed beacon, if the trackable is one.</summary>
	private static bool TryCreateBeaconEntry(ITrackable trackable, out MapBeaconEntry entry) {
		if (TryFromHandheldBeacon(trackable, out entry)) {
			return true;
		}
		return TryFromFixedBeacon(trackable, out entry);
	}

	/// <summary>Builds an entry from a powered, switched-on, unheld handheld beacon.</summary>
	private static bool TryFromHandheldBeacon(ITrackable trackable, out MapBeaconEntry entry) {
		if (trackable is Beacon { ParentSlot: null, OnOff: true, Powered: true } beacon && beacon.IsAlive()) {
			entry = new MapBeaconEntry(
				beacon.ReferenceId,
				beacon.DisplayName ?? "Beacon",
				beacon.Transform.position,
				beacon.CustomColor?.Color ?? ScreenTheme.VariantSuccess
			);
			return true;
		}
		entry = default;
		return false;
	}

	/// <summary>Builds an entry from a powered, switched-on fixed beacon.</summary>
	private static bool TryFromFixedBeacon(ITrackable trackable, out MapBeaconEntry entry) {
		if (trackable is FixedBeacon { OnOff: true, Powered: true } fixedBeacon && fixedBeacon.IsAlive()) {
			entry = new MapBeaconEntry(
				fixedBeacon.ReferenceId,
				fixedBeacon.DisplayName ?? "Beacon",
				fixedBeacon.Transform.position,
				fixedBeacon.CustomColor?.Color ?? ScreenTheme.VariantSuccess
			);
			return true;
		}
		entry = default;
		return false;
	}

	/// <summary>Converts a normalised map coordinate into a clamped index within the fog mask texture.</summary>
	private static int ToMaskCoord(float norm) =>
		Mathf.Clamp(Mathf.RoundToInt((norm * 0.5f + 0.5f) * MapMotherboardPanel.MASK_TEX_SIZE), 0, MapMotherboardPanel.MASK_TEX_SIZE - 1);
}

/// <summary>Coordinate projection and vanilla overlay toggle helpers for <see cref="MapMotherboardAdapter"/>.</summary>
internal static class MapBoardControlHelper {
	/// <summary>Returns the world position of the console housing <paramref name="board"/> if available.</summary>
	public static bool TryGetConsoleWorldPos(Assets.Scripts.Objects.Motherboards.MapMotherboard board, out Vector3 pos) {
		Thing hostThing = board?.ParentComputer?.AsThing();
		if (hostThing != null && hostThing.Transform != null) {
			pos = hostThing.Transform.position;
			return true;
		}
		pos = Vector3.zero;
		return false;
	}

	/// <summary>Converts a world XZ position to clamped normalised map coordinates (<c>-1..+1</c>).</summary>
	public static Vector2 WorldToNormalised(Vector3 worldPos) {
		float worldOffset = Mathf.Max(1f, VoxelConstants.Offset);
		return new Vector2(
			Mathf.Clamp(worldPos.x / worldOffset, -1f, 1f),
			Mathf.Clamp(worldPos.z / worldOffset, -1f, 1f)
		);
	}

	/// <summary>Converts normalised map coordinates (<c>-1..+1</c>) into rounded world XZ coordinates.</summary>
	public static (int WorldX, int WorldZ) NormalisedToWorldXZ(float normX, float normZ) {
		float halfWorld = VoxelConstants.Size * 0.5f;
		return (Mathf.RoundToInt(normX * halfWorld), Mathf.RoundToInt(normZ * halfWorld));
	}

	/// <summary>Toggles vanilla's deep minables overlay on <paramref name="board"/>.</summary>
	public static bool TryToggleDeepMinables(Assets.Scripts.Objects.Motherboards.MapMotherboard board) {
		MapMotherboardPanel panel = board?._panel;
		if (panel?.DeepMinablesToggle == null) {
			return false;
		}
		panel.DeepMinablesToggle.Set(!panel.DeepMinablesToggle.On);
		panel.ToggleDeepMinables();
		return true;
	}

	/// <summary>Sets vanilla's trackables overlay toggle on <paramref name="board"/>.</summary>
	public static bool TrySetTrackables(Assets.Scripts.Objects.Motherboards.MapMotherboard board, bool enabled) {
		MapMotherboardPanel panel = board?._panel;
		if (panel?.TrackablesToggle == null) {
			return false;
		}
		panel.TrackablesToggle.Set(enabled);
		panel.UpdateTrackables();
		return true;
	}

	/// <summary>Positions and styles a pooled beacon marker dot on the planetary map.</summary>
	public static void UpdateBeaconMarker(GameObject marker, MapBeaconEntry entry, float halfSide, float worldOffset, float invScale) {
		marker.SetActive(true);
		RectTransform rt = marker.GetComponent<RectTransform>();
		rt.anchoredPosition = new Vector2((entry.Position.x / worldOffset) * halfSide, (entry.Position.z / worldOffset) * halfSide);
		rt.localScale = Vector3.one * invScale;

		Image dot = marker.GetComponent<Image>();
		if (dot != null) {
			dot.color = entry.Color;
		}
		TextMeshProUGUI lbl = marker.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null && lbl.text != entry.Name) {
			lbl.text = entry.Name;
		}
	}

	/// <summary>Converts a pointer drag event into a local viewport pan delta.</summary>
	public static bool TryComputePanDelta(RectTransform viewport, PointerEventData eventData, out Vector2 delta) {
		delta = Vector2.zero;
		if (viewport == null) {
			return false;
		}
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position, cam, out Vector2 curr)
			&& RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position - eventData.delta, cam, out Vector2 prev)) {
			delta = curr - prev;
			return true;
		}
		return false;
	}

	/// <summary>Converts a pointer click on the planetary map into normalised (<c>-1..+1</c>) coordinates.</summary>
	public static bool TryClickToNormalised(RectTransform mapTransform, PointerEventData eventData, out float normX, out float normZ) {
		normX = 0f;
		normZ = 0f;
		if (mapTransform == null) {
			return false;
		}
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapTransform, eventData.position, cam, out Vector2 localPoint)) {
			return false;
		}
		Rect r = mapTransform.rect;
		if (r.width <= 1f || r.height <= 1f) {
			return false;
		}
		normX = Mathf.Clamp(localPoint.x / (r.width * 0.5f), -1f, 1f);
		normZ = Mathf.Clamp(localPoint.y / (r.height * 0.5f), -1f, 1f);
		return true;
	}
}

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

/// <summary>
/// Right-pane Orbital Scan coverage, Sector Inspector, and Beacons sidebar for <see cref="MapMotherboardAdapter"/>.
/// </summary>
internal sealed class MapInspectorPanel {
	/// <summary>Scratch builder reused for sector resource text.</summary>
	private readonly StringBuilder _inspectSb = new(192);
	/// <summary>Percentage text for orbital scan coverage.</summary>
	private readonly TextMeshProUGUI _coverageLabel;
	/// <summary>Fill bar showing scan coverage.</summary>
	private readonly RectTransform _coverageFillRect;
	/// <summary>Hint shown before any scan has been done.</summary>
	private readonly TextMeshProUGUI _zeroScanHintLabel;
	/// <summary>Coordinates of the pinned sector.</summary>
	private readonly TextMeshProUGUI _pinCoordsLabel;
	/// <summary>Distance and bearing from base to the pin.</summary>
	private readonly TextMeshProUGUI _pinBearingLabel;
	/// <summary>Region name of the pinned sector.</summary>
	private readonly TextMeshProUGUI _pinRegionLabel;
	/// <summary>Deep deposits found in the pinned sector.</summary>
	private readonly TextMeshProUGUI _pinResourcesLabel;
	/// <summary>Checkbox for showing beacons on the map.</summary>
	private readonly Toggle _beaconsCheckbox;
	/// <summary>Container for the beacon list rows.</summary>
	private readonly RectTransform _beaconListContent;

	/// <summary>Signature of the beacon list last built, used to skip redundant rebuilds.</summary>
	private string _lastBeaconListSig = string.Empty;
	/// <summary>Set while the checkbox is changed in code so it does not raise the toggle callback.</summary>
	private bool _suppressBeaconCheckbox;

	/// <summary>Builds the inspector widgets in the right-hand pane.</summary>
	public MapInspectorPanel(Transform rightPanel, Action<bool> onBeaconsToggled) {
		(_coverageLabel, _coverageFillRect, _zeroScanHintLabel, _pinCoordsLabel, _pinBearingLabel, _pinRegionLabel, _pinResourcesLabel, _beaconsCheckbox, _beaconListContent) =
			MapInspectorBuilder.BuildInspectorPane(rightPanel, enabled => {
				if (!_suppressBeaconCheckbox) {
					onBeaconsToggled(enabled);
				}
			});
	}

	/// <summary>Updates the coverage readout and shows the deep ores button once any scanning has happened.</summary>
	public void UpdateCoverage(float coverage01, Button deepOresToggleBtn) {
		bool hasAnyScan = coverage01 > 0.0001f;
		if (_coverageLabel != null) {
			string pct = HeavyMotherboardFormatting.FormatPercent(coverage01);
			if (_coverageLabel.text != pct) {
				_coverageLabel.text = pct;
			}
		}
		if (_coverageFillRect != null) {
			_coverageFillRect.anchorMax = new Vector2(coverage01, 1f);
		}
		if (_zeroScanHintLabel != null && _zeroScanHintLabel.gameObject.activeSelf == hasAnyScan) {
			_zeroScanHintLabel.gameObject.SetActive(!hasAnyScan);
		}
		if (deepOresToggleBtn != null && deepOresToggleBtn.gameObject.activeSelf != hasAnyScan) {
			deepOresToggleBtn.gameObject.SetActive(hasAnyScan);
		}
	}

	/// <summary>Updates the beacons checkbox without raising its callback.</summary>
	public void SyncBeaconsCheckbox(bool beaconsOn) {
		if (_beaconsCheckbox != null && _beaconsCheckbox.isOn != beaconsOn) {
			_suppressBeaconCheckbox = true;
			_beaconsCheckbox.isOn = beaconsOn;
			_suppressBeaconCheckbox = false;
		}
	}

	/// <summary>Refreshes the pinned sector's coordinates, bearing, region and resources.</summary>
	public void RefreshPinInspector(
		MapMotherboardPanel panel,
		Vector2 pinNorm,
		int pinWorldX,
		int pinWorldZ,
		bool hasHome,
		Vector3 homePos
	) {
		SetLabelIfChanged(_pinCoordsLabel, $"GPS  X {pinWorldX}, Z {pinWorldZ}");
		string bearing = hasHome
			? HeavyMotherboardFormatting.FormatDistanceAndBearing(pinWorldX - homePos.x, pinWorldZ - homePos.z) + " of base"
			: string.Empty;
		SetLabelIfChanged(_pinBearingLabel, bearing);

		if (!MapWorldQuery.IsSectorRevealed(panel, pinNorm)) {
			SetRegionLabel("Unscanned sector", ScreenTheme.TextMuted);
			SetLabelIfChanged(_pinResourcesLabel, string.Empty);
			return;
		}

		MapWorldQuery.QuerySectorDetails(pinWorldX, pinWorldZ, _inspectSb, out string regionName, out string resText);
		SetRegionLabel(regionName, ScreenTheme.TextPrimary);
		SetLabelIfChanged(_pinResourcesLabel, resText);
	}

	/// <summary>Rebuilds the beacon list only when its signature has changed.</summary>
	public void RefreshBeaconList(string sig, List<MapBeaconEntry> activeBeacons, Action<Vector3> onFocusBeacon) {
		if (_beaconListContent == null || (sig == _lastBeaconListSig && _beaconListContent.childCount > 0)) {
			return;
		}
		_lastBeaconListSig = sig;
		MapShellAndListBuilder.RebuildBeaconList(_beaconListContent, activeBeacons, onFocusBeacon);
	}

	/// <summary>Sets the region label text and colour.</summary>
	private void SetRegionLabel(string text, Color color) {
		if (_pinRegionLabel != null) {
			_pinRegionLabel.text = text;
			_pinRegionLabel.color = color;
		}
	}

	/// <summary>Assigns label text only when it differs, avoiding needless layout work.</summary>
	private static void SetLabelIfChanged(TextMeshProUGUI label, string text) {
		if (label != null && label.text != text) {
			label.text = text;
		}
	}
}

/// <summary>Main shell and beacon list builders for <see cref="MapMotherboardAdapter"/>.</summary>
internal static class MapShellAndListBuilder {
	/// <summary>Builds the header, deep ores button and split left and right panes.</summary>
	public static (TextMeshProUGUI Title, Button DeepOresButton, RectTransform LeftPanel, RectTransform RightPanel)
		BuildMainShell(RectTransform content, Action onToggleDeepOres) {
		var (headerRow, titleLbl) = ScreenBuilder.CreateHeader(content, "MAP");
		Button deepOresBtn = ScreenButtonBuilder.CreateCompactButton(
			headerRow.transform, "DEEP ORES", onToggleDeepOres, width: 88f, height: 26f);
		deepOresBtn.gameObject.SetActive(false);

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			content,
			leftWeight: 0.63f,
			leftMinWidth: 275f,
			leftPreferredWidth: 375f,
			rightMinWidth: 175f,
			rightPreferredWidth: 220f
		);
		return (titleLbl, deepOresBtn, leftPanel, rightPanel);
	}

	/// <summary>Highlights the deep ores button while the overlay is on.</summary>
	public static void SyncDeepOresButton(Button button, bool minablesOn) {
		if (button != null) {
			ScreenButtonBuilder.SetVariant(button, minablesOn ? ScreenVariant.Light : ScreenVariant.Neutral);
		}
	}

	/// <summary>Replaces the list rows with one clickable row per active beacon.</summary>
	public static void RebuildBeaconList(
		RectTransform listContent,
		List<MapBeaconEntry> activeBeacons,
		Action<Vector3> onFocusBeacon
	) {
		UiPrimitives.ClearChildren(listContent);
		if (activeBeacons.Count == 0) {
			TextMeshProUGUI lbl = UiPrimitives.CreateLabel(listContent, "None active", 12f, ScreenTheme.TextMuted);
			lbl.alignment = TextAlignmentOptions.Center;
			lbl.raycastTarget = false;
			UiPrimitives.SetFixedHeight(lbl.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 1f);
			return;
		}

		for (int i = 0; i < activeBeacons.Count; i++) {
			MapBeaconEntry entry = activeBeacons[i];
			Vector3 pos = entry.Position;
			ScreenListBuilder.CreateItem(listContent, entry.Name, () => onFocusBeacon(pos), selected: false, height: 26f);
		}
	}
}

/// <summary>UI construction helpers for <see cref="MapInspectorPanel"/>.</summary>
internal static class MapInspectorBuilder {
	/// <summary>Builds the coverage, sector and beacons sections of the inspector.</summary>
	public static (
		TextMeshProUGUI CoverageLabel,
		RectTransform CoverageFillRect,
		TextMeshProUGUI ZeroHint,
		TextMeshProUGUI Coords,
		TextMeshProUGUI Bearing,
		TextMeshProUGUI Region,
		TextMeshProUGUI Resources,
		Toggle BeaconsCheckbox,
		RectTransform BeaconListContent
	) BuildInspectorPane(Transform rightPanel, Action<bool> onBeaconsToggled) {
		var (covLabel, covFill, zeroHint) = BuildCoverageSection(rightPanel);
		ScreenBuilder.CreateDivider(rightPanel);
		ScreenBuilder.CreateSectionHeader(rightPanel, "SECTOR");
		var (coords, bearing, region, resources) = BuildSectorSection(rightPanel);
		ScreenBuilder.CreateDivider(rightPanel);
		var (checkbox, beaconContent) = BuildBeaconsSection(rightPanel, onBeaconsToggled);
		return (covLabel, covFill, zeroHint, coords, bearing, region, resources, checkbox, beaconContent);
	}

	/// <summary>Builds the coverage header, progress bar and zero-scan hint.</summary>
	private static (TextMeshProUGUI Label, RectTransform FillRect, TextMeshProUGUI ZeroHint) BuildCoverageSection(Transform parent) {
		GameObject covRow = ScreenBuilder.CreateRow(parent, "CoverageHeader", height: 16f, spacing: 4f);
		TextMeshProUGUI covTitle = UiPrimitives.CreateLabel(covRow.transform, "ORBITAL SCAN", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		covTitle.raycastTarget = false;
		covTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI covLabel = UiPrimitives.CreateLabel(covRow.transform, "0%", 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		covLabel.alignment = TextAlignmentOptions.MidlineRight;
		covLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(covLabel.gameObject.AddComponent<LayoutElement>(), 42f);

		GameObject covTrack = UiPrimitives.CreateChild(parent, "CovTrack", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(covTrack.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.SetFixedHeight(covTrack.GetComponent<LayoutElement>(), 6f, flexibleWidth: 1f);
		GameObject covFill = UiPrimitives.CreateChild(covTrack.transform, "Fill", typeof(RectTransform), typeof(Image));
		UiPrimitives.ConfigureSlicedImage(covFill.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextPrimary, raycastTarget: false);
		RectTransform fillRect = covFill.GetComponent<RectTransform>();
		fillRect.anchorMin = Vector2.zero;
		fillRect.anchorMax = new Vector2(0f, 1f);
		fillRect.offsetMin = Vector2.zero;
		fillRect.offsetMax = Vector2.zero;

		TextMeshProUGUI zeroHint = UiPrimitives.CreateLabel(
			parent, "Requires Rocket Surface Scanner in Low Orbit.", 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		zeroHint.enableWordWrapping = true;
		zeroHint.raycastTarget = false;
		LayoutElement zLe = zeroHint.gameObject.AddComponent<LayoutElement>();
		zLe.preferredHeight = 28f;
		zLe.flexibleWidth = 1f;

		return (covLabel, fillRect, zeroHint);
	}

	/// <summary>Builds the labels that describe the pinned sector.</summary>
	private static (TextMeshProUGUI Coords, TextMeshProUGUI Bearing, TextMeshProUGUI Region, TextMeshProUGUI Resources)
		BuildSectorSection(Transform parent) {
		TextMeshProUGUI coords = UiPrimitives.CreateLabel(parent, "Select a sector", 11.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		coords.enableWordWrapping = false;
		coords.raycastTarget = false;
		UiPrimitives.SetFixedHeight(coords.gameObject.AddComponent<LayoutElement>(), 17f, flexibleWidth: 1f);

		TextMeshProUGUI bearing = UiPrimitives.CreateLabel(parent, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		bearing.enableWordWrapping = false;
		bearing.raycastTarget = false;
		UiPrimitives.SetFixedHeight(bearing.gameObject.AddComponent<LayoutElement>(), 14f, flexibleWidth: 1f);

		TextMeshProUGUI region = UiPrimitives.CreateLabel(parent, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		region.enableWordWrapping = false;
		region.overflowMode = TextOverflowModes.Ellipsis;
		region.raycastTarget = false;
		UiPrimitives.SetFixedHeight(region.gameObject.AddComponent<LayoutElement>(), 16f, flexibleWidth: 1f);

		TextMeshProUGUI resources = UiPrimitives.CreateLabel(parent, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		resources.enableWordWrapping = true;
		resources.alignment = TextAlignmentOptions.TopLeft;
		resources.raycastTarget = false;
		LayoutElement resLe = resources.gameObject.AddComponent<LayoutElement>();
		resLe.minHeight = 16f;
		resLe.preferredHeight = 46f;
		resLe.flexibleWidth = 1f;

		return (coords, bearing, region, resources);
	}

	/// <summary>Builds the beacons header with its checkbox, and the list below it.</summary>
	private static (Toggle BeaconsCheckbox, RectTransform BeaconListContent) BuildBeaconsSection(
		Transform parent,
		Action<bool> onBeaconsToggled
	) {
		GameObject bHeader = ScreenBuilder.CreateRow(parent, "BeaconsHeader", height: 20f, spacing: 4f);
		TextMeshProUGUI bTitle = UiPrimitives.CreateLabel(bHeader.transform, "BEACONS", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		bTitle.raycastTarget = false;
		bTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		Toggle checkbox = ScreenButtonBuilder.CreateCheckbox(
			bHeader.transform, "SHOW", false, onBeaconsToggled, width: 64f, height: 20f, fontSize: 10f);

		var (_, beaconContent, _, _) = ScreenListBuilder.Create(
			parent, height: -1f, showFrame: false, autoHideStepButtons: true);
		return (checkbox, beaconContent);
	}
}
