// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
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
/// Unified split-pane orbital star map and site inspector tab partial for
/// <see cref="RocketMotherboardAdapter"/>.
/// </summary>
internal sealed partial class RocketMotherboardAdapter {
	/// <summary>Handles mouse-wheel zoom and left-drag panning directly on the orbital star chart.</summary>
	private sealed class SpaceMapInputHandler : MonoBehaviour, IScrollHandler, IDragHandler {
		public RocketMotherboardAdapter Owner;

		/// <inheritdoc />
		public void OnScroll(PointerEventData eventData) {
			if (Owner == null || eventData == null || Mathf.Abs(eventData.scrollDelta.y) < 0.01f) return;
			Owner.ZoomSpaceMap(eventData.scrollDelta.y > 0f ? 0.25f : -0.25f);
		}

		/// <inheritdoc />
		public void OnDrag(PointerEventData eventData) {
			if (Owner == null || eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
			Owner.PanSpaceMapByScreenDelta(eventData);
		}
	}

	private RectTransform _spaceMapViewport;
	private RectTransform _spaceMapContent;
	private VectorMapCanvas _spaceMapGraphic;
	private RectTransform _spaceMapButtonsRoot;

	private readonly Dictionary<SpaceMapNode, Vector2> _nodePositions = new();
	private readonly HashSet<(long, long)> _activeRouteEdges = new();
	private float _spaceMapZoom = 1f;
	private Vector2 _spaceMapPan;
	private string _lastMapGraphSig = string.Empty;

	/// <summary>Builds the unified split-pane Map tab with interactive star chart on the left and site inspector on the right.</summary>
	private void BuildMapTab(Transform parent) {
		_mapTabRoot = ScreenBuilder.CreatePage(parent, "MapTab", spacing: 6f);
		_mapTabRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			_mapTabRoot.transform,
			leftWeight: 0.60f,
			leftMinWidth: 270f,
			leftPreferredWidth: 360f,
			rightMinWidth: 195f,
			rightPreferredWidth: 235f
		);

		// Left pane: flat dark orbital chart (drag to pan, scroll to zoom) + sprite legend + nav bar
		GameObject vpGo = UiPrimitives.CreateChild(
			leftPanel, "SpaceMapViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(LayoutElement));
		vpGo.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		LayoutElement vpLe = vpGo.GetComponent<LayoutElement>();
		vpLe.flexibleWidth = 1f;
		vpLe.flexibleHeight = 1f;
		_spaceMapViewport = vpGo.GetComponent<RectTransform>();
		vpGo.AddComponent<SpaceMapInputHandler>().Owner = this;

		GameObject contentGo = UiPrimitives.CreateChild(_spaceMapViewport, "SpaceMapContent", typeof(RectTransform));
		_spaceMapContent = UiPrimitives.StretchFull(contentGo.GetComponent<RectTransform>());

		GameObject graphicGo = UiPrimitives.CreateChild(_spaceMapContent, "OrbitLines", typeof(RectTransform), typeof(VectorMapCanvas));
		UiPrimitives.StretchFull(graphicGo.GetComponent<RectTransform>());
		_spaceMapGraphic = graphicGo.GetComponent<VectorMapCanvas>();
		_spaceMapGraphic.raycastTarget = false;

		GameObject buttonsGo = UiPrimitives.CreateChild(_spaceMapContent, "NodeButtons", typeof(RectTransform));
		_spaceMapButtonsRoot = UiPrimitives.StretchFull(buttonsGo.GetComponent<RectTransform>());

		// Crisp procedural-sprite legend strip (avoids missing Unicode glyphs in Stationeers' TMP font)
		GameObject legendRow = ScreenBuilder.CreateRow(leftPanel, "SpaceMapLegend", height: 14f, spacing: 10f);
		HorizontalLayoutGroup legHlg = legendRow.GetComponent<HorizontalLayoutGroup>();
		legHlg.childAlignment = TextAnchor.MiddleCenter;
		legHlg.childForceExpandWidth = false;
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleFill, ScreenTheme.VariantSuccess, "Rocket");
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleRing, ScreenTheme.VariantWarning, "Destination");
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleFill, ScreenTheme.TextPrimary, "Charted");
		AddLegendEntry(legendRow.transform, ScreenAssets.CircleRing, ScreenTheme.TextMuted, "Uncharted");

		GameObject navRow = ScreenBuilder.CreateRow(leftPanel, "SpaceMapNav", height: 24f, spacing: 4f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "-", () => ZoomSpaceMap(-0.25f), width: 28f, height: 22f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "+", () => ZoomSpaceMap(0.25f), width: 28f, height: 22f);
		UiPrimitives.AddFlexSpacer(navRow.transform, "NavSpacer");
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "RESET", ResetSpaceMapView, width: 58f, height: 22f);
		ScreenButtonBuilder.CreateCompactButton(navRow.transform, "LOCATE", FocusCurrentRocketOnMap, width: 68f, height: 22f);

		// Right pane: live site inspector, destination controls, deposit breakdown, and orbital commands
		BuildSiteInspectorPane(rightPanel);
	}

	/// <summary>Refreshes both the orbital star map graph and the right-hand site inspector.</summary>
	private void RefreshMapTab(ConnectedRocketInfo info) {
		RocketAvionicsDevice avionics = info.Avionics;
		if (avionics == null || _spaceMapViewport == null || _spaceMapGraphic == null) return;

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

		int transitPct = avionics.Rocket != null ? Mathf.RoundToInt(avionics.Rocket.Progress * 20f) : 0;
		_sigBuilder.Clear();
		_sigBuilder.Append(Mathf.RoundToInt(vpW)).Append('x').Append(Mathf.RoundToInt(vpH)).Append('|')
			.Append(currentNode?.ReferenceId ?? -1L).Append('|')
			.Append(targetNode?.ReferenceId ?? -1L).Append('|')
			.Append(_selectedMapNode?.ReferenceId ?? -1L).Append('|')
			.Append(transitPct).Append('|')
			.Append(nodes.Count).Append('|');
		for (int i = 0; i < nodes.Count; i++) {
			SpaceMapNode n = nodes[i];
			if (n == null || n.BeingDestroyed) continue;
			_sigBuilder.Append(n.ReferenceId).Append(n.IsCharted ? 'C' : 'U').Append(',');
		}

		string sig = _sigBuilder.ToString();
		if (sig != _lastMapGraphSig) {
			_lastMapGraphSig = sig;
			float transitProgress = avionics.Rocket != null ? Mathf.Clamp01(avionics.Rocket.Progress) : 0f;
			RebuildSpaceMapGraph(nodes, currentNode, targetNode, transitProgress, vpW, vpH);
		}

		ApplySpaceMapTransform();
		RefreshSiteInspector(info);
	}

	/// <summary>Rebuilds the space map edges, multi-hop route highlight, distinct node glyphs, and clickable overlays.</summary>
	private void RebuildSpaceMapGraph(
		List<SpaceMapNode> nodes,
		SpaceMapNode currentNode,
		SpaceMapNode targetNode,
		float transitProgress,
		float vpW,
		float vpH
	) {
		_nodePositions.Clear();
		_activeRouteEdges.Clear();
		_spaceMapGraphic.ClearPrimitives();
		UiPrimitives.ClearChildren(_spaceMapButtonsRoot);

		if (nodes == null || nodes.Count == 0) {
			_spaceMapGraphic.Commit();
			return;
		}

		// Precompute multi-hop route edges from currentNode to targetNode (or selected charted node).
		SpaceMapNode routeGoal = targetNode != null ? targetNode : (_selectedMapNode != null && _selectedMapNode.IsCharted ? _selectedMapNode : null);
		if (currentNode != null && routeGoal != null && currentNode != routeGoal
			&& SpaceMapPathFinder.GetPath(currentNode, routeGoal, out List<NodeTransit> path)
			&& path != null) {
			for (int i = 0; i < path.Count; i++) {
				long aId = path[i].From?.ReferenceId ?? -1L;
				long bId = path[i].Destination?.ReferenceId ?? -1L;
				if (aId >= 0 && bId >= 0) {
					_activeRouteEdges.Add((Math.Min(aId, bId), Math.Max(aId, bId)));
				}
			}
		}

		float minX = float.MaxValue, maxX = float.MinValue;
		float minY = float.MaxValue, maxY = float.MinValue;
		for (int i = 0; i < nodes.Count; i++) {
			SpaceMapNode n = nodes[i];
			if (n == null || n.BeingDestroyed || n.MapDisplayData == null) continue;
			Vector3 pos = n.MapDisplayData.Position;
			if (pos.x < minX) minX = pos.x;
			if (pos.x > maxX) maxX = pos.x;
			if (pos.y < minY) minY = pos.y;
			if (pos.y > maxY) maxY = pos.y;
		}
		if (minX > maxX) {
			_spaceMapGraphic.Commit();
			return;
		}

		Vector2[] nudgeOffsets = [
			new Vector2(0f, -24f),
			new Vector2(24f, 0f),
			new Vector2(0f, 24f),
			new Vector2(-24f, 0f),
			new Vector2(20f, -20f),
			new Vector2(-20f, -20f)
		];
		for (int i = 0; i < nodes.Count; i++) {
			SpaceMapNode n = nodes[i];
			if (n == null || n.BeingDestroyed || n.MapDisplayData == null) continue;
			Vector3 pos = n.MapDisplayData.Position;
			var (px, py) = HeavyMotherboardFormatting.ProjectSpaceNode(
				pos.x, pos.y, minX, maxX, minY, maxY, vpW, vpH, padding: 26f);
			Vector2 candidate = new(px, py);
			// Separate nodes that share identical coordinates in vanilla data (e.g. Entry and LowOrbitHub at 0,0).
			if (OverlapsExistingNode(candidate)) {
				for (int o = 0; o < nudgeOffsets.Length; o++) {
					Vector2 shifted = candidate + nudgeOffsets[o];
					if (!OverlapsExistingNode(shifted)) {
						candidate = shifted;
						break;
					}
				}
			}
			_nodePositions[n] = candidate;
		}

		// Draw orbital edges with full multi-hop route highlighting
		Color edgeColor = new(0.45f, 0.48f, 0.54f, 0.48f);
		foreach (var kvp in _nodePositions) {
			SpaceMapNode node = kvp.Key;
			Vector2 a = kvp.Value;
			if (node.ChildConnections == null) continue;
			for (int c = 0; c < node.ChildConnections.Count; c++) {
				SpaceMapNode child = node.ChildConnections[c]?.Child;
				if (child != null && _nodePositions.TryGetValue(child, out Vector2 b)) {
					long k0 = node.ReferenceId < child.ReferenceId ? node.ReferenceId : child.ReferenceId;
					long k1 = node.ReferenceId < child.ReferenceId ? child.ReferenceId : node.ReferenceId;
					bool isRoute = _activeRouteEdges.Contains((k0, k1));
					_spaceMapGraphic.AddLine(
						a,
						b,
						thickness: isRoute ? 2.2f : 1.3f,
						color: isRoute ? (targetNode != null ? ScreenTheme.VariantLight : ScreenTheme.VariantWarning) : edgeColor,
						dashed: isRoute
					);
				}
			}
		}

		// Draw nodes with distinct glyphs by NodeType, plus clickable overlays
		foreach (var kvp in _nodePositions) {
			SpaceMapNode node = kvp.Key;
			Vector2 pos = kvp.Value;
			bool isCurrent = node == currentNode;
			bool isTarget = node == targetNode;
			bool isSelected = node == _selectedMapNode;

			Color col = isCurrent
				? ScreenTheme.VariantSuccess
				: isTarget
					? ScreenTheme.VariantWarning
					: node.IsCharted ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;

			if (node.NodeType == NodeType.LaunchPad || node.NodeType == NodeType.LowOrbitLaunchPad) {
				_spaceMapGraphic.AddRing(pos, 9.0f, 1.4f, UiTheme.WithAlpha(col, 0.72f));
				_spaceMapGraphic.AddDisc(pos, 5.0f, col);
			} else if (node.NodeType == NodeType.LowOrbitHub) {
				_spaceMapGraphic.AddRing(pos, 7.5f, 1.3f, col);
				_spaceMapGraphic.AddDisc(pos, 3.0f, col);
			} else if (!node.IsCharted) {
				_spaceMapGraphic.AddRing(pos, 4.5f, 1.3f, col);
			} else {
				const float d = 5.5f;
				Vector2 top = pos + new Vector2(0f, d);
				Vector2 right = pos + new Vector2(d, 0f);
				Vector2 bot = pos + new Vector2(0f, -d);
				Vector2 left = pos + new Vector2(-d, 0f);
				_spaceMapGraphic.AddLine(top, right, 1.6f, col);
				_spaceMapGraphic.AddLine(right, bot, 1.6f, col);
				_spaceMapGraphic.AddLine(bot, left, 1.6f, col);
				_spaceMapGraphic.AddLine(left, top, 1.6f, col);
				_spaceMapGraphic.AddDisc(pos, 2.4f, col);
			}

			if (isSelected) {
				_spaceMapGraphic.AddRing(pos, 12.0f, 1.8f, ScreenTheme.VariantLight);
			}

			bool showLabel = isSelected || isCurrent || isTarget;
			bool labelAbove = isTarget || (node.NodeType == NodeType.LowOrbitHub && !isCurrent);
			CreateSpaceNodeButton(node, pos, showLabel, labelAbove);
		}

		// Live rocket transit marker along the active route edge when in transit
		if (transitProgress > 0.01f
			&& currentNode != null
			&& targetNode != null
			&& _nodePositions.TryGetValue(currentNode, out Vector2 fromPos)
			&& _nodePositions.TryGetValue(targetNode, out Vector2 toPos)) {
			Vector2 shipPos = Vector2.Lerp(fromPos, toPos, transitProgress);
			_spaceMapGraphic.AddDisc(shipPos, 4.8f, ScreenTheme.VariantWarning);
			_spaceMapGraphic.AddRing(shipPos, 8.0f, 1.4f, ScreenTheme.TextPrimary);
		}

		_spaceMapGraphic.Commit();
	}

	/// <summary>Creates a clickable space map node button at <paramref name="pos"/> with optional name label.</summary>
	private void CreateSpaceNodeButton(SpaceMapNode node, Vector2 pos, bool showLabel, bool labelAbove = false) {
		GameObject go = UiPrimitives.CreateChild(
			_spaceMapButtonsRoot, $"Node_{node.ReferenceId}", typeof(RectTransform), typeof(Image), typeof(Button));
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
		UiPrimitives.ConfigureButton(go.GetComponent<Button>(), hit, UiTheme.CreateColorBlock(Color.clear, new Color(1f, 1f, 1f, 0.12f), new Color(1f, 1f, 1f, 0.22f), Color.clear), () => {
			_selectedMapNode = captured;
			_lastMapGraphSig = string.Empty;
			_lastLocationSig = string.Empty;
			ConsoleBoardHost.NotifyDirty(_rocketBoard);
		});
		ScreenAudio.Attach(go);

		if (showLabel) {
			TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
				go.transform, HeavyMotherboardFormatting.FormatNodeName(node.DisplayName), 10f, ScreenTheme.TextPrimary, FontStyles.Bold);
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

	/// <summary>Sets the selected charted node as the rocket's target destination.</summary>
	private void OnSetDestinationClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null || _selectedMapNode == null || !_selectedMapNode.IsCharted) return;
		avionics.SetTargetDestination(_selectedMapNode);
		_lastMapGraphSig = string.Empty;
		_lastLocationSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Clears the rocket's current target destination.</summary>
	private void OnClearDestinationClicked() {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null) return;
		avionics.SetTargetDestination(null);
		_lastMapGraphSig = string.Empty;
		_lastLocationSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Adds a compact sprite-dot + text legend item inside the map legend strip.</summary>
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

	/// <summary>Converts a screen-space pointer drag delta into local viewport space and pans the orbital chart.</summary>
	private void PanSpaceMapByScreenDelta(PointerEventData eventData) {
		if (_spaceMapViewport == null) return;
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_spaceMapViewport, eventData.position, cam, out Vector2 curr)
			&& RectTransformUtility.ScreenPointToLocalPointInRectangle(_spaceMapViewport, eventData.position - eventData.delta, cam, out Vector2 prev)) {
			_spaceMapPan += curr - prev;
			ApplySpaceMapTransform();
		}
	}

	/// <summary>Adjusts the space map zoom level within valid bounds.</summary>
	private void ZoomSpaceMap(float delta) {
		_spaceMapZoom = HeavyMotherboardFormatting.ClampMapZoom(_spaceMapZoom + delta, 0.8f, 3.0f);
		ApplySpaceMapTransform();
	}

	/// <summary>Resets space map zoom and pan to the default centred view.</summary>
	private void ResetSpaceMapView() {
		_spaceMapZoom = 1f;
		_spaceMapPan = Vector2.zero;
		ApplySpaceMapTransform();
	}

	/// <summary>Centres the space map on the selected rocket's current node.</summary>
	private void FocusCurrentRocketOnMap() {
		SpaceMapNode current = _rocketBoard.SelectedRocket()?.Avionics?.GetCurrentNode();
		if (current != null && _nodePositions.TryGetValue(current, out Vector2 pos)) {
			_spaceMapPan = -pos * _spaceMapZoom;
			_selectedMapNode = current;
			_lastMapGraphSig = string.Empty;
			_lastLocationSig = string.Empty;
			ApplySpaceMapTransform();
		}
	}

	private bool OverlapsExistingNode(Vector2 candidate) {
		foreach (var kvp in _nodePositions) {
			if ((kvp.Value - candidate).sqrMagnitude < 196f) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Clamps and applies current pan and zoom to the space map content rect.</summary>
	private void ApplySpaceMapTransform() {
		if (_spaceMapContent == null) return;
		var (cx, cy) = HeavyMotherboardFormatting.ClampMapPan(_spaceMapPan.x, _spaceMapPan.y, 260f * _spaceMapZoom);
		_spaceMapPan = new Vector2(cx, cy);
		_spaceMapContent.localScale = Vector3.one * _spaceMapZoom;
		_spaceMapContent.anchoredPosition = _spaceMapPan;
	}
}
