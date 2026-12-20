// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Serialization;
using Objects.Rockets;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Builds the procedural-sprite legend strip beneath the orbital star chart.
/// </summary>
internal static class RocketSpaceMapLegendBuilder {
	/// <summary>Builds the sprite legend strip beneath the orbital star chart.</summary>
	public static void BuildLegendRow(Transform parent) {
		GameObject legendRow = ScreenBuilder.CreateRow(parent, "SpaceMapLegend", height: 14f, spacing: 10f);
		HorizontalLayoutGroup legHlg = legendRow.GetComponent<HorizontalLayoutGroup>();
		legHlg.childAlignment = TextAnchor.MiddleCenter;
		legHlg.childForceExpandWidth = false;
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleFill, ScreenTheme.VariantSuccess, "Rocket");
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleRing, ScreenTheme.VariantWarning, "Destination");
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleFill, ScreenTheme.TextPrimary, "Charted");
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleRing, ScreenTheme.TextMuted, "Uncharted");
	}

	private static void AddLegendEntry(Transform parent, Sprite glyph, Color color, string text) {
		GameObject item = UiPrimitives.CreateChild(
			parent, $"Legend_{text}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
		HorizontalLayoutGroup hlg = item.GetComponent<HorizontalLayoutGroup>();
		UiPrimitives.ConfigureHorizontalLayout(hlg, spacing: 3f, padding: new RectOffset(0, 0, 0, 0));
		hlg.childAlignment = TextAnchor.MiddleLeft;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;
		item.GetComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

		GameObject dot = UiPrimitives.CreateChild(item.transform, "Glyph", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image img = dot.GetComponent<Image>();
		img.sprite = glyph;
		img.color = color;
		img.preserveAspect = true;
		img.raycastTarget = false;
		UiPrimitives.SetFixedSize(dot.GetComponent<LayoutElement>(), 7f, 7f);

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(item.transform, text, 9.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		lbl.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
	}
}

/// <summary>
/// Builds clickable space-map node overlay buttons for <see cref="RocketSpaceMapRenderer"/>.
/// </summary>
internal static class RocketSpaceMapOverlay {
	/// <summary>Creates a clickable space map node button at <paramref name="pos"/> with an optional label.</summary>
	public static void CreateSpaceNodeButton(
		RectTransform buttonsRoot,
		SpaceMapNode node,
		Vector2 pos,
		bool showLabel,
		bool labelAbove,
		Action<SpaceMapNode> onSelected
	) {
		GameObject go = UiPrimitives.CreateChild(
			buttonsRoot, $"Node_{node.ReferenceId}", typeof(RectTransform), typeof(Image), typeof(Button));
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.anchoredPosition = pos;
		rt.sizeDelta = new Vector2(22f, 22f);

		Image hit = go.GetComponent<Image>();
		hit.color = Color.clear;
		hit.raycastTarget = true;

		SpaceMapNode captured = node;
		UiPrimitives.ConfigureButton(
			go.GetComponent<Button>(),
			hit,
			UiTheme.CreateColorBlock(Color.clear, new Color(1f, 1f, 1f, 0.12f), new Color(1f, 1f, 1f, 0.22f), Color.clear),
			() => onSelected(captured)
		);
		ScreenAudio.Attach(go);

		if (showLabel) {
			AttachNodeLabel(go.transform, node.DisplayName, labelAbove);
		}
	}

	private static void AttachNodeLabel(Transform parent, string displayName, bool labelAbove) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
			parent, HeavyMotherboardFormatting.FormatNodeName(displayName), 10f, ScreenTheme.TextPrimary, FontStyles.Bold);
		lbl.enableWordWrapping = false;
		lbl.alignment = labelAbove ? TextAlignmentOptions.Bottom : TextAlignmentOptions.Top;
		lbl.raycastTarget = false;
		RectTransform lrt = lbl.rectTransform;
		lrt.anchorMin = new Vector2(0.5f, labelAbove ? 1f : 0f);
		lrt.anchorMax = new Vector2(0.5f, labelAbove ? 1f : 0f);
		lrt.pivot = new Vector2(0.5f, labelAbove ? 0f : 1f);
		lrt.anchoredPosition = new Vector2(0f, labelAbove ? 3f : -3f);
		lrt.sizeDelta = new Vector2(110f, 14f);
	}
}

/// <summary>
/// Projects orbital space map nodes, highlights active multi-hop routes, and draws vector
/// primitives onto a <see cref="VectorMapCanvas"/>.
/// </summary>
internal sealed class RocketSpaceMapRenderer {
	private static readonly Vector2[] NudgeOffsets = [
		new Vector2(0f, -24f),
		new Vector2(24f, 0f),
		new Vector2(0f, 24f),
		new Vector2(-24f, 0f),
		new Vector2(20f, -20f),
		new Vector2(-20f, -20f)
	];

	private static readonly Color EdgeColor = new(0.45f, 0.48f, 0.54f, 0.48f);

	private readonly VectorMapCanvas _graphic;
	private readonly RectTransform _buttonsRoot;
	private readonly Action<SpaceMapNode> _onNodeClicked;
	private readonly Dictionary<SpaceMapNode, Vector2> _nodePositions = new();
	private readonly HashSet<(long, long)> _activeRouteEdges = new();

	/// <summary>Creates a renderer bound to <paramref name="graphic"/> and <paramref name="buttonsRoot"/>.</summary>
	public RocketSpaceMapRenderer(
		VectorMapCanvas graphic,
		RectTransform buttonsRoot,
		Action<SpaceMapNode> onNodeClicked
	) {
		_graphic = graphic;
		_buttonsRoot = buttonsRoot;
		_onNodeClicked = onNodeClicked;
	}

	/// <summary>Looks up the projected 2D position of <paramref name="node"/> from the last rebuild.</summary>
	public bool TryGetNodePosition(SpaceMapNode node, out Vector2 pos) {
		return _nodePositions.TryGetValue(node, out pos);
	}

	/// <summary>Rebuilds space map edges, multi-hop route highlights, node glyphs, and clickable overlays.</summary>
	public void Rebuild(
		List<SpaceMapNode> nodes,
		SpaceMapNode currentNode,
		SpaceMapNode targetNode,
		SpaceMapNode selectedNode,
		float transitProgress,
		float vpW,
		float vpH
	) {
		_nodePositions.Clear();
		_activeRouteEdges.Clear();
		_graphic.ClearPrimitives();
		UiPrimitives.ClearChildren(_buttonsRoot);

		if (nodes == null || nodes.Count == 0 || !TryComputeNodeBounds(nodes, out float minX, out float maxX, out float minY, out float maxY)) {
			_graphic.Commit();
			return;
		}

		PopulateActiveRouteEdges(currentNode, targetNode, selectedNode);
		ProjectNodePositions(nodes, minX, maxX, minY, maxY, vpW, vpH);
		DrawOrbitalEdges(targetNode);
		DrawNodesAndButtons(currentNode, targetNode, selectedNode);
		DrawTransitMarker(currentNode, targetNode, transitProgress);
		_graphic.Commit();
	}

	private void PopulateActiveRouteEdges(SpaceMapNode currentNode, SpaceMapNode targetNode, SpaceMapNode selectedNode) {
		SpaceMapNode routeGoal = ResolveRouteGoal(targetNode, selectedNode);
		if (currentNode == null || routeGoal == null || currentNode == routeGoal) return;
		if (!SpaceMapPathFinder.GetPath(currentNode, routeGoal, out List<NodeTransit> path) || path == null) return;

		for (int i = 0; i < path.Count; i++) {
			AddRouteEdge(path[i]);
		}
	}

	private void AddRouteEdge(NodeTransit transit) {
		long aId = transit.From != null ? transit.From.ReferenceId : -1L;
		long bId = transit.Destination != null ? transit.Destination.ReferenceId : -1L;
		if (aId >= 0 && bId >= 0) {
			_activeRouteEdges.Add((Math.Min(aId, bId), Math.Max(aId, bId)));
		}
	}

	private static SpaceMapNode ResolveRouteGoal(SpaceMapNode targetNode, SpaceMapNode selectedNode) {
		if (targetNode != null) return targetNode;
		if (selectedNode != null && selectedNode.IsCharted) return selectedNode;
		return null;
	}

	private static bool TryComputeNodeBounds(
		List<SpaceMapNode> nodes,
		out float minX,
		out float maxX,
		out float minY,
		out float maxY
	) {
		minX = float.MaxValue;
		maxX = float.MinValue;
		minY = float.MaxValue;
		maxY = float.MinValue;
		for (int i = 0; i < nodes.Count; i++) {
			SpaceMapNode n = nodes[i];
			if (n == null || n.BeingDestroyed || n.MapDisplayData == null) continue;
			Vector3 pos = n.MapDisplayData.Position;
			if (pos.x < minX) minX = pos.x;
			if (pos.x > maxX) maxX = pos.x;
			if (pos.y < minY) minY = pos.y;
			if (pos.y > maxY) maxY = pos.y;
		}
		return minX <= maxX;
	}

	private void ProjectNodePositions(
		List<SpaceMapNode> nodes,
		float minX,
		float maxX,
		float minY,
		float maxY,
		float vpW,
		float vpH
	) {
		for (int i = 0; i < nodes.Count; i++) {
			SpaceMapNode n = nodes[i];
			if (n == null || n.BeingDestroyed || n.MapDisplayData == null) continue;
			Vector3 pos = n.MapDisplayData.Position;
			var (px, py) = HeavyMotherboardFormatting.ProjectSpaceNode(
				pos.x, pos.y, minX, maxX, minY, maxY, vpW, vpH, padding: 26f);
			_nodePositions[n] = ResolveOverlap(new Vector2(px, py));
		}
	}

	private Vector2 ResolveOverlap(Vector2 candidate) {
		if (!OverlapsExistingNode(candidate)) return candidate;
		for (int o = 0; o < NudgeOffsets.Length; o++) {
			Vector2 shifted = candidate + NudgeOffsets[o];
			if (!OverlapsExistingNode(shifted)) {
				return shifted;
			}
		}
		return candidate;
	}

	private bool OverlapsExistingNode(Vector2 candidate) {
		foreach (var kvp in _nodePositions) {
			if ((kvp.Value - candidate).sqrMagnitude < 196f) {
				return true;
			}
		}
		return false;
	}

	private void DrawOrbitalEdges(SpaceMapNode targetNode) {
		Color routeColor = targetNode != null ? ScreenTheme.VariantLight : ScreenTheme.VariantWarning;
		foreach (var kvp in _nodePositions) {
			DrawChildEdges(kvp.Key, kvp.Value, routeColor);
		}
	}

	private void DrawChildEdges(SpaceMapNode node, Vector2 fromPos, Color routeColor) {
		if (node.ChildConnections == null) return;
		for (int c = 0; c < node.ChildConnections.Count; c++) {
			SpaceMapNode child = node.ChildConnections[c]?.Child;
			if (child == null || !_nodePositions.TryGetValue(child, out Vector2 toPos)) continue;
			long k0 = Math.Min(node.ReferenceId, child.ReferenceId);
			long k1 = Math.Max(node.ReferenceId, child.ReferenceId);
			bool isRoute = _activeRouteEdges.Contains((k0, k1));
			_graphic.AddLine(
				fromPos,
				toPos,
				thickness: isRoute ? 2.2f : 1.3f,
				color: isRoute ? routeColor : EdgeColor,
				dashed: isRoute
			);
		}
	}

	private void DrawNodesAndButtons(SpaceMapNode currentNode, SpaceMapNode targetNode, SpaceMapNode selectedNode) {
		foreach (var kvp in _nodePositions) {
			SpaceMapNode node = kvp.Key;
			Vector2 pos = kvp.Value;
			bool isCurrent = node == currentNode;
			bool isTarget = node == targetNode;
			bool isSelected = node == selectedNode;

			Color col = ResolveNodeColor(node, isCurrent, isTarget);
			DrawNodeGlyph(node, pos, col);
			if (isSelected) {
				_graphic.AddRing(pos, 12.0f, 1.8f, ScreenTheme.VariantLight);
			}

			bool showLabel = isSelected || isCurrent || isTarget;
			bool labelAbove = isTarget || (node.NodeType == NodeType.LowOrbitHub && !isCurrent);
			RocketSpaceMapOverlay.CreateSpaceNodeButton(_buttonsRoot, node, pos, showLabel, labelAbove, _onNodeClicked);
		}
	}

	private static Color ResolveNodeColor(SpaceMapNode node, bool isCurrent, bool isTarget) {
		if (isCurrent) return ScreenTheme.VariantSuccess;
		if (isTarget) return ScreenTheme.VariantWarning;
		return node.IsCharted ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	private void DrawNodeGlyph(SpaceMapNode node, Vector2 pos, Color col) {
		if (node.NodeType == NodeType.LaunchPad || node.NodeType == NodeType.LowOrbitLaunchPad) {
			_graphic.AddRing(pos, 9.0f, 1.4f, UiTheme.WithAlpha(col, 0.72f));
			_graphic.AddDisc(pos, 5.0f, col);
			return;
		}
		if (node.NodeType == NodeType.LowOrbitHub) {
			_graphic.AddRing(pos, 7.5f, 1.3f, col);
			_graphic.AddDisc(pos, 3.0f, col);
			return;
		}
		if (!node.IsCharted) {
			_graphic.AddRing(pos, 4.5f, 1.3f, col);
			return;
		}
		const float d = 5.5f;
		Vector2 top = pos + new Vector2(0f, d);
		Vector2 right = pos + new Vector2(d, 0f);
		Vector2 bot = pos + new Vector2(0f, -d);
		Vector2 left = pos + new Vector2(-d, 0f);
		_graphic.AddLine(top, right, 1.6f, col);
		_graphic.AddLine(right, bot, 1.6f, col);
		_graphic.AddLine(bot, left, 1.6f, col);
		_graphic.AddLine(left, top, 1.6f, col);
		_graphic.AddDisc(pos, 2.4f, col);
	}

	private void DrawTransitMarker(SpaceMapNode currentNode, SpaceMapNode targetNode, float transitProgress) {
		if (transitProgress <= 0.01f || currentNode == null || targetNode == null) return;
		if (!_nodePositions.TryGetValue(currentNode, out Vector2 fromPos) || !_nodePositions.TryGetValue(targetNode, out Vector2 toPos)) {
			return;
		}
		Vector2 shipPos = Vector2.Lerp(fromPos, toPos, transitProgress);
		_graphic.AddDisc(shipPos, 4.8f, ScreenTheme.VariantWarning);
		_graphic.AddRing(shipPos, 8.0f, 1.4f, ScreenTheme.TextPrimary);
	}
}

/// <summary>Handles mouse-wheel zoom and left-drag panning directly on the orbital star chart.</summary>
internal sealed class SpaceMapInputHandler : MonoBehaviour, IScrollHandler, IDragHandler {
	public Action<float> OnZoomDelta;
	public Action<PointerEventData> OnPanDrag;

	/// <inheritdoc />
	public void OnScroll(PointerEventData eventData) {
		if (eventData == null || Mathf.Abs(eventData.scrollDelta.y) < 0.01f) return;
		OnZoomDelta?.Invoke(eventData.scrollDelta.y > 0f ? 0.25f : -0.25f);
	}

	/// <inheritdoc />
	public void OnDrag(PointerEventData eventData) {
		if (eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
		OnPanDrag?.Invoke(eventData);
	}
}

/// <summary>UI construction helper for <see cref="RocketMapTabView"/>.</summary>
internal static class RocketMapTabBuilder {
	public static (
		GameObject Root,
		RectTransform Viewport,
		RectTransform Content,
		RocketSpaceMapRenderer Renderer,
		Transform RightPanel
	) Build(
		Transform parent,
		Action<float> onZoom,
		Action<PointerEventData> onPanDrag,
		Action onReset,
		Action onLocate,
		Action<SpaceMapNode> onSelectNode
	) {
		GameObject root = ScreenBuilder.CreatePage(parent, "MapTab", spacing: 6f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			root.transform,
			leftWeight: 0.60f,
			leftMinWidth: 270f,
			leftPreferredWidth: 360f,
			rightMinWidth: 195f,
			rightPreferredWidth: 235f
		);

		GameObject vpGo = UiPrimitives.CreateChild(
			leftPanel, "SpaceMapViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(LayoutElement));
		vpGo.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		LayoutElement vpLe = vpGo.GetComponent<LayoutElement>();
		vpLe.flexibleWidth = 1f;
		vpLe.flexibleHeight = 1f;
		RectTransform viewport = vpGo.GetComponent<RectTransform>();
		SpaceMapInputHandler inputHandler = vpGo.AddComponent<SpaceMapInputHandler>();
		inputHandler.OnZoomDelta = onZoom;
		inputHandler.OnPanDrag = onPanDrag;

		GameObject contentGo = UiPrimitives.CreateChild(viewport, "SpaceMapContent", typeof(RectTransform));
		RectTransform content = UiPrimitives.StretchFull(contentGo.GetComponent<RectTransform>());

		GameObject graphicGo = UiPrimitives.CreateChild(content, "OrbitLines", typeof(RectTransform), typeof(VectorMapCanvas));
		UiPrimitives.StretchFull(graphicGo.GetComponent<RectTransform>());
		VectorMapCanvas graphic = graphicGo.GetComponent<VectorMapCanvas>();
		graphic.raycastTarget = false;

		GameObject buttonsGo = UiPrimitives.CreateChild(content, "NodeButtons", typeof(RectTransform));
		RectTransform buttonsRoot = UiPrimitives.StretchFull(buttonsGo.GetComponent<RectTransform>());
		RocketSpaceMapRenderer renderer = new(graphic, buttonsRoot, onSelectNode);

		RocketSpaceMapLegendBuilder.BuildLegendRow(leftPanel);

		GameObject navRow = ScreenBuilder.CreateRow(leftPanel, "SpaceMapNav", height: 24f, spacing: 4f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "-", () => onZoom(-0.25f), width: 28f, height: 22f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "+", () => onZoom(0.25f), width: 28f, height: 22f);
		UiPrimitives.AddFlexSpacer(navRow.transform, "NavSpacer");
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "RESET", onReset, width: 58f, height: 22f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "LOCATE", onLocate, width: 68f, height: 22f);

		return (root, viewport, content, renderer, rightPanel);
	}
}

/// <summary>
/// Unified split-pane orbital star map and site inspector tab view for
/// <see cref="RocketMotherboardAdapter"/>.
/// </summary>
internal sealed class RocketMapTabView {
	private readonly RocketMotherboard _rocketBoard;
	private readonly StringBuilder _sigBuilder = new(512);
	private readonly RocketSiteInspectorPanel _inspector;

	private GameObject _root;
	private RectTransform _spaceMapViewport;
	private RectTransform _spaceMapContent;
	private RocketSpaceMapRenderer _renderer;
	private SpaceMapNode _selectedMapNode;
	private float _spaceMapZoom = 1f;
	private Vector2 _spaceMapPan;
	private string _lastMapGraphSig = string.Empty;

	/// <summary>Root page GameObject bound to the main tab bar.</summary>
	public GameObject Root => _root;

	/// <summary>Creates a map tab view bound to <paramref name="board"/>.</summary>
	public RocketMapTabView(RocketMotherboard board) {
		_rocketBoard = board;
		_inspector = new RocketSiteInspectorPanel(board, SelectNode, OnSetDestinationClicked, OnClearDestinationClicked);
	}

	/// <summary>Builds the unified split-pane Map tab with interactive star chart and site inspector.</summary>
	public void Build(Transform parent) {
		Transform rightPanel;
		(_root, _spaceMapViewport, _spaceMapContent, _renderer, rightPanel) = RocketMapTabBuilder.Build(
			parent, ZoomSpaceMap, PanSpaceMapByScreenDelta, ResetSpaceMapView, FocusCurrentRocketOnMap, SelectNode);
		_inspector.Build(rightPanel);
	}

	/// <summary>Invalidates cached map graph and site inspector signatures.</summary>
	public void Invalidate() {
		_lastMapGraphSig = string.Empty;
		_inspector.Invalidate();
	}

	/// <summary>Clears the selected map node and invalidates cached signatures.</summary>
	public void ResetSelection() {
		_selectedMapNode = null;
		Invalidate();
	}

	/// <summary>Refreshes both the orbital star map graph and the right-hand site inspector.</summary>
	public void Refresh(ConnectedRocketInfo info) {
		RocketAvionicsDevice avionics = info.Avionics;
		if (avionics == null || _spaceMapViewport == null || _renderer == null) return;

		SpaceMapNode currentNode = avionics.GetCurrentNode();
		SpaceMapNode targetNode = avionics.GetTarget();
		if (_selectedMapNode == null || _selectedMapNode.BeingDestroyed) {
			_selectedMapNode = targetNode ?? currentNode;
		}

		List<SpaceMapNode> nodes = SpaceMapNode.AllSpaceMapNodes;
		if (nodes == null) return;

		Rect vpRect = _spaceMapViewport.rect;
		float vpW = Mathf.Max(160f, vpRect.width);
		float vpH = Mathf.Max(120f, vpRect.height);
		float transitProgress = avionics.Rocket != null ? Mathf.Clamp01(avionics.Rocket.Progress) : 0f;

		string sig = BuildMapSignature(nodes, currentNode, targetNode, transitProgress, vpW, vpH);
		if (sig != _lastMapGraphSig) {
			_lastMapGraphSig = sig;
			_renderer.Rebuild(nodes, currentNode, targetNode, _selectedMapNode, transitProgress, vpW, vpH);
		}

		ApplySpaceMapTransform();
		_inspector.Refresh(info, _selectedMapNode);
	}

	private string BuildMapSignature(
		List<SpaceMapNode> nodes,
		SpaceMapNode currentNode,
		SpaceMapNode targetNode,
		float transitProgress,
		float vpW,
		float vpH
	) {
		_sigBuilder.Clear();
		_sigBuilder.Append(Mathf.RoundToInt(vpW)).Append('x').Append(Mathf.RoundToInt(vpH)).Append('|')
			.Append(NodeIdOrNone(currentNode)).Append('|')
			.Append(NodeIdOrNone(targetNode)).Append('|')
			.Append(NodeIdOrNone(_selectedMapNode)).Append('|')
			.Append(Mathf.RoundToInt(transitProgress * 20f)).Append('|')
			.Append(nodes.Count).Append('|');
		AppendNodeChartedStates(nodes);
		return _sigBuilder.ToString();
	}

	private void AppendNodeChartedStates(List<SpaceMapNode> nodes) {
		for (int i = 0; i < nodes.Count; i++) {
			SpaceMapNode n = nodes[i];
			if (n == null || n.BeingDestroyed) continue;
			_sigBuilder.Append(n.ReferenceId).Append(n.IsCharted ? 'C' : 'U').Append(',');
		}
	}

	private static long NodeIdOrNone(SpaceMapNode node) => node != null ? node.ReferenceId : -1L;

	private void SelectNode(SpaceMapNode node) {
		_selectedMapNode = node;
		Invalidate();
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void OnSetDestinationClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null || _selectedMapNode == null || !_selectedMapNode.IsCharted) return;
		avionics.SetTargetDestination(_selectedMapNode);
		Invalidate();
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void OnClearDestinationClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null) return;
		avionics.SetTargetDestination(null);
		Invalidate();
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void PanSpaceMapByScreenDelta(PointerEventData eventData) {
		if (_spaceMapViewport == null) return;
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_spaceMapViewport, eventData.position, cam, out Vector2 curr)
			&& RectTransformUtility.ScreenPointToLocalPointInRectangle(_spaceMapViewport, eventData.position - eventData.delta, cam, out Vector2 prev)) {
			_spaceMapPan += curr - prev;
			ApplySpaceMapTransform();
		}
	}

	private void ZoomSpaceMap(float delta) {
		_spaceMapZoom = HeavyMotherboardFormatting.ClampMapZoom(_spaceMapZoom + delta, 0.8f, 3.0f);
		ApplySpaceMapTransform();
	}

	private void ResetSpaceMapView() {
		_spaceMapZoom = 1f;
		_spaceMapPan = Vector2.zero;
		ApplySpaceMapTransform();
	}

	private void FocusCurrentRocketOnMap() {
		SpaceMapNode current = _rocketBoard.SelectedRocket()?.Avionics?.GetCurrentNode();
		if (current != null && _renderer != null && _renderer.TryGetNodePosition(current, out Vector2 pos)) {
			_spaceMapPan = -pos * _spaceMapZoom;
			_selectedMapNode = current;
			Invalidate();
			ApplySpaceMapTransform();
		}
	}

	private void ApplySpaceMapTransform() {
		if (_spaceMapContent == null) return;
		var (cx, cy) = HeavyMotherboardFormatting.ClampMapPan(_spaceMapPan.x, _spaceMapPan.y, 260f * _spaceMapZoom);
		_spaceMapPan = new Vector2(cx, cy);
		_spaceMapContent.localScale = Vector3.one * _spaceMapZoom;
		_spaceMapContent.anchoredPosition = _spaceMapPan;
	}
}
