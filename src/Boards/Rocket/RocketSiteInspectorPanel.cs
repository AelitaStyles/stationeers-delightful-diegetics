// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Serialization;
using Objects.Rockets;
using Objects.Rockets.Mining;
using Objects.Rockets.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Pure site query, capability, and route formatting helpers for <see cref="RocketSiteInspectorPanel"/>.
/// </summary>
internal static class RocketSiteQueryHelper {
	/// <summary>Formats the site subtitle line describing node type and rocket/destination status.</summary>
	public static string FormatSiteSubtitle(SpaceMapNode node, bool isHere, bool isTarget) {
		string typeStr = HeavyMotherboardFormatting.FormatNodeType(node.NodeType.ToString());
		if (isHere) return $"{typeStr} | Rocket here";
		if (isTarget) return $"{typeStr} | Destination";
		return node.IsCharted ? typeStr : "Uncharted";
	}

	/// <summary>Formats the destination button label for the inspected node.</summary>
	public static string FormatSetDestLabel(SpaceMapNode node, bool isHere, bool isTarget) {
		if (isHere) return "CURRENT SITE";
		if (isTarget) return "DESTINATION";
		return node.IsCharted ? "SET DEST" : "UNCHARTED";
	}

	/// <summary>Returns whether <paramref name="node"/> structurally supports <paramref name="mode"/>.</summary>
	public static bool DoesNodeSupportMode(SpaceMapNode node, RocketMode mode) {
		return mode switch {
			RocketMode.Chart => node.ChartData != null,
			RocketMode.Survey => node.SurveyData != null || node.Deposit != null,
			RocketMode.Discover => node.DiscoverData != null,
			RocketMode.Mine => node.MineData != null || node.Deposit != null,
			RocketMode.Deploy => node.DeployData != null,
			RocketMode.SurfaceScan => node.SurfaceScanData != null,
			RocketMode.Transfer => node.NodeType != NodeType.LaunchPad && node.NodeType != NodeType.LowOrbitLaunchPad && node.IsActionAvailable(RocketMode.Transfer),
			_ => false
		};
	}

	/// <summary>Formats a multi-hop route distance string between two nodes, or returns <c>null</c> if unreachable.</summary>
	public static string TryFormatRouteDistance(SpaceMapNode from, SpaceMapNode to) {
		if (from == null || to == null) return null;
		if (!SpaceMapPathFinder.GetPath(from, to, out List<NodeTransit> path) || path == null || path.Count == 0) {
			return null;
		}
		float totalDist = 0f;
		for (int i = 0; i < path.Count; i++) {
			totalDist += path[i].GetDistance();
		}
		string hopSuffix = path.Count == 1 ? "" : "s";
		return $"{path.Count} hop{hopSuffix} ({Mathf.RoundToInt(totalDist)} dist)";
	}

	/// <summary>Collects valid parent and child neighbour nodes connected to <paramref name="node"/>.</summary>
	public static List<SpaceMapNode> CollectNeighbourNodes(SpaceMapNode node) {
		List<SpaceMapNode> neighbours = new();
		SpaceMapNode parent = node.ParentConnection?.Parent;
		if (parent != null && !parent.BeingDestroyed) {
			neighbours.Add(parent);
		}
		if (node.ChildConnections != null) {
			for (int i = 0; i < node.ChildConnections.Count; i++) {
				SpaceMapNode child = node.ChildConnections[i]?.Child;
				if (child != null && !child.BeingDestroyed && !neighbours.Contains(child)) {
					neighbours.Add(child);
				}
			}
		}
		return neighbours;
	}
}

/// <summary>
/// Deposit composition and survey telemetry builder for <see cref="RocketSiteInspectorPanel"/>.
/// </summary>
internal static class RocketSiteDepositHelper {
	/// <summary>Appends survey progress, deposit attributes, composition, and mined yield for a resource node.</summary>
	public static void AppendDepositDetails(Transform parent, SpaceMapNode node, int mined, int estTotal, bool isHere) {
		MineableDeposit dep = node.Deposit;
		float surveyRatio = Mathf.Clamp01(node.SurveyPercent / SpaceMapNode.MAX_SURVEY_PERCENT);
		RocketUiHelpers.CreateStaticGaugeRow(
			parent, "SURVEY", HeavyMotherboardFormatting.FormatPercent(surveyRatio), surveyRatio, ScreenTheme.TextPrimary);

		string depType = dep.TargetReached(SurveyTarget.Composition)
			? LocalizedEnumCollections.MineableDepositTypes.GetDisplayName(dep.DepositType)
			: "Survey required";
		RocketUiHelpers.CreateTelemetryRow(parent, "DEPOSIT", depType);

		string sizeStr = dep.TargetReached(SurveyTarget.Size) ? dep.Size.ToString() : "?";
		string densStr = dep.TargetReached(SurveyTarget.Density) ? dep.Density.ToString() : "?";
		string richStr = dep.TargetReached(SurveyTarget.Richness) ? dep.Richness.ToString() : "?";
		RocketUiHelpers.CreateTelemetryRow(parent, "SIZE / DENS / RICH", $"{sizeStr} / {densStr} / {richStr}");

		string comp = FormatDepositComposition(dep);
		if (comp.Length > 0) {
			RocketUiHelpers.CreateWrappedHint(parent, comp, ScreenTheme.TextPrimary);
		}

		if (isHere && (estTotal > 0 || mined > 0)) {
			float minedRatio = estTotal > 0 ? Mathf.Clamp01(mined / (float)estTotal) : 1f;
			RocketUiHelpers.CreateStaticGaugeRow(parent, "MINED", $"{mined} / {estTotal}", minedRatio, ScreenTheme.VariantWarning);
		}
	}

	private static string FormatDepositComposition(MineableDeposit dep) {
		if (!dep.TargetReached(SurveyTarget.Composition) || dep.DepositComposition == null) {
			return string.Empty;
		}
		StringBuilder sb = new(128);
		foreach (DepositMaterialReagentMix mix in dep.DepositComposition.ReagentMixes) {
			sb.AppendLine(mix.Mixture.ToString());
		}
		foreach (DepositMaterialGas frozen in dep.DepositComposition.FrozenGasses) {
			frozen.AppendToString(ref sb, asAtmosphere: false);
		}
		foreach (DepositMaterialGas gas in dep.DepositComposition.Gasses) {
			gas.AppendToString(ref sb, asAtmosphere: true);
		}
		return sb.ToString().Trim();
	}
}

/// <summary>Orbital action buttons builder for <see cref="RocketSiteInspectorPanel"/>.</summary>
internal static class RocketSiteActionsBuilder {
	private static readonly (RocketMode Mode, string Label)[] SiteActionModes = [
		(RocketMode.Chart, "CHART"),
		(RocketMode.Survey, "SURVEY"),
		(RocketMode.Discover, "DISCOVER"),
		(RocketMode.Mine, "MINE"),
		(RocketMode.Deploy, "DEPLOY"),
		(RocketMode.SurfaceScan, "SCAN"),
		(RocketMode.Transfer, "TRANSFER")
	];

	/// <summary>Renders context-aware orbital action buttons (Chart, Survey, Mine, etc.) supported by <paramref name="node"/>.</summary>
	public static void RenderOrbitalActions(
		RectTransform detailsContent,
		SpaceMapNode node,
		Rocket rocket,
		bool inSpaceAtNode,
		Action<RocketMode> onModeClicked
	) {
		List<(RocketMode mode, string label)> validActions = CollectSupportedActions(node);
		if (validActions.Count == 0) return;

		ScreenBuilder.CreateSectionHeader(detailsContent, "ORBITAL ACTIONS");
		GameObject actRow = null;
		for (int i = 0; i < validActions.Count; i++) {
			if (i % 2 == 0) {
				actRow = ScreenBuilder.CreateRow(detailsContent, $"ActRow_{i}", height: 24f, spacing: 4f);
			}
			var (mode, label) = validActions[i];
			CreateOrbitalActionButton(actRow.transform, node, rocket, inSpaceAtNode, mode, label, onModeClicked);
		}

		bool hasActiveMode = inSpaceAtNode && rocket.RocketMode != RocketMode.None && rocket.RocketMode != RocketMode.Invalid;
		if (hasActiveMode) {
			Button stopBtn = ScreenButtonBuilder.Create(
				detailsContent, "STOP ACTION", () => onModeClicked(RocketMode.None), height: 22f, variant: ScreenVariant.Neutral);
			RocketUiHelpers.SetCompactButtonFont(stopBtn, 10.5f);
		} else if (!inSpaceAtNode) {
			RocketUiHelpers.CreateWrappedHint(detailsContent, "Orbit here to run actions.");
		}
	}

	private static List<(RocketMode mode, string label)> CollectSupportedActions(SpaceMapNode node) {
		List<(RocketMode mode, string label)> validActions = new();
		for (int i = 0; i < SiteActionModes.Length; i++) {
			var entry = SiteActionModes[i];
			if (RocketSiteQueryHelper.DoesNodeSupportMode(node, entry.Mode)) {
				validActions.Add(entry);
			}
		}
		return validActions;
	}

	private static void CreateOrbitalActionButton(
		Transform parent,
		SpaceMapNode node,
		Rocket rocket,
		bool inSpaceAtNode,
		RocketMode mode,
		string label,
		Action<RocketMode> onModeClicked
	) {
		RocketMode captured = mode;
		bool active = inSpaceAtNode && rocket.RocketMode == mode;
		bool avail = inSpaceAtNode && node.IsActionAvailable(mode);
		Button btn = ScreenButtonBuilder.Create(
			parent, label, () => onModeClicked(captured), height: 24f,
			variant: active ? ScreenVariant.Light : ScreenVariant.Neutral);
		RocketUiHelpers.SetCompactButtonFont(btn, 10.5f);
		btn.interactable = avail;
	}
}

/// <summary>Pane header and destination controls builder for <see cref="RocketSiteInspectorPanel"/>.</summary>
internal static class RocketSitePaneBuilder {
	/// <summary>Builds the site inspector header, destination controls, and scrollable details pane.</summary>
	public static (TextMeshProUGUI NameLabel, TextMeshProUGUI SubLabel, Button SetDestBtn, Button ClearDestBtn, RectTransform DetailsContent)
		BuildPane(Transform rightPanel, Action onSetDest, Action onClearDest) {
		TextMeshProUGUI nameLabel = RocketUiHelpers.CreateHeaderLabel(rightPanel, "Select a site", 13.5f, ScreenTheme.TextPrimary, 18f);
		TextMeshProUGUI subLabel = RocketUiHelpers.CreateHeaderLabel(rightPanel, string.Empty, 10.5f, ScreenTheme.TextMuted, 14f);

		GameObject destRow = ScreenBuilder.CreateRow(rightPanel, "DestRow", height: 24f, spacing: 4f);
		Button setDestBtn = ScreenButtonBuilder.Create(destRow.transform, "SET DEST", onSetDest, height: 24f, variant: ScreenVariant.Neutral);
		RocketUiHelpers.SetCompactButtonFont(setDestBtn, 11f);
		Button clearDestBtn = ScreenButtonBuilder.CreateCompactButton(destRow.transform, "CLEAR", onClearDest, width: 54f, height: 24f);

		ScreenBuilder.CreateDivider(rightPanel);

		var (_, detailsContent, _, _) = ScreenListBuilder.Create(
			rightPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		return (nameLabel, subLabel, setDestBtn, clearDestBtn, detailsContent);
	}
}

/// <summary>
/// Site details list renderer for <see cref="RocketSiteInspectorPanel"/>.
/// </summary>
internal static class RocketSiteInspectorBuilder {
	/// <summary>Renders the empty prompt shown when no orbital site is selected.</summary>
	public static void RenderEmptyHint(RectTransform detailsContent) {
		UiPrimitives.ClearChildren(detailsContent);
		RocketUiHelpers.CreateMutedHint(detailsContent, "Select a site on the map");
	}

	/// <summary>Renders the locked hint and optional parent-route jump button for an uncharted site.</summary>
	public static void RenderUnchartedHint(RectTransform detailsContent, SpaceMapNode node, Action<SpaceMapNode> onSelectNode) {
		UiPrimitives.ClearChildren(detailsContent);
		SpaceMapNode parentNode = node.ParentConnection?.Parent;
		string parentName = parentNode != null ? HeavyMotherboardFormatting.FormatNodeName(parentNode.DisplayName) : string.Empty;
		bool parentCharted = parentNode != null && parentNode.IsCharted;
		string unlockMsg = parentCharted ? $"Chart from {parentName} to reveal." : "Chart parent route to reveal.";
		RocketUiHelpers.CreateWrappedHint(detailsContent, unlockMsg);
		if (parentCharted) {
			AddNodeJumpButton(detailsContent, $"Go to {parentName}", parentNode, onSelectNode);
		}
	}

	/// <summary>Renders route distance, orbital actions, exploration gauges, deposit telemetry, and neighbour links.</summary>
	public static void RenderChartedDetails(
		RectTransform detailsContent,
		SpaceMapNode node,
		SpaceMapNode currentNode,
		Rocket rocket,
		bool isHere,
		bool inSpaceAtNode,
		int chartedNav,
		int totalNav,
		int dynamicCount,
		int mined,
		int estTotal,
		Action<RocketMode> onModeClicked,
		Action<SpaceMapNode> onSelectNode
	) {
		UiPrimitives.ClearChildren(detailsContent);

		if (!isHere) {
			string routeStr = RocketSiteQueryHelper.TryFormatRouteDistance(currentNode, node);
			if (routeStr != null) {
				RocketUiHelpers.CreateTelemetryRow(detailsContent, "ROUTE", routeStr);
			}
		}

		RocketSiteActionsBuilder.RenderOrbitalActions(detailsContent, node, rocket, inSpaceAtNode, onModeClicked);
		RenderExplorationGauges(detailsContent, node, chartedNav, totalNav, dynamicCount);

		if (node.Deposit != null) {
			RocketSiteDepositHelper.AppendDepositDetails(detailsContent, node, mined, estTotal, isHere);
		}

		RenderNeighbourRoutes(detailsContent, node, onSelectNode);
	}

	private static void RenderExplorationGauges(RectTransform detailsContent, SpaceMapNode node, int chartedNav, int totalNav, int dynamicCount) {
		if (node.ChartData != null && totalNav > 0) {
			float navRatio = Mathf.Clamp01(chartedNav / (float)totalNav);
			RocketUiHelpers.CreateStaticGaugeRow(detailsContent, "NAV POINTS", $"{chartedNav} / {totalNav}", navRatio, ScreenTheme.TextPrimary);
		}
		if (node.DiscoverData != null && node.DynamicNodeCapacity > 0) {
			float discRatio = Mathf.Clamp01(dynamicCount / (float)node.DynamicNodeCapacity);
			RocketUiHelpers.CreateStaticGaugeRow(detailsContent, "SITES", $"{dynamicCount} / {node.DynamicNodeCapacity}", discRatio, ScreenTheme.TextPrimary);
		}
	}

	private static void RenderNeighbourRoutes(RectTransform detailsContent, SpaceMapNode node, Action<SpaceMapNode> onSelectNode) {
		List<SpaceMapNode> neighbours = RocketSiteQueryHelper.CollectNeighbourNodes(node);
		if (neighbours.Count == 0) return;

		if (detailsContent.childCount > 0) {
			ScreenBuilder.CreateDivider(detailsContent);
		}
		ScreenBuilder.CreateSectionHeader(detailsContent, "ROUTES");
		for (int i = 0; i < neighbours.Count; i++) {
			AddNodeJumpButton(detailsContent, HeavyMotherboardFormatting.FormatNodeName(neighbours[i].DisplayName), neighbours[i], onSelectNode);
		}
	}

	private static void AddNodeJumpButton(Transform parent, string label, SpaceMapNode target, Action<SpaceMapNode> onSelectNode) {
		SpaceMapNode captured = target;
		Button row = ScreenListBuilder.CreateItem(parent, label ?? "Site", () => onSelectNode(captured), selected: false, height: 24f);
		if (!target.IsCharted) {
			ScreenListBuilder.AttachRightTag(row, "UNCHARTED", selected: false, tagWidth: 70f);
		}
	}
}

/// <summary>
/// Right-pane orbital site inspector, destination controls, deposit breakdown, and
/// context-aware orbital commands for the unified <c>MAP</c> tab of <see cref="RocketMotherboardAdapter"/>.
/// </summary>
internal sealed class RocketSiteInspectorPanel {
	private readonly IRocketControlBackend _backend;
	private readonly Action<SpaceMapNode> _onSelectNode;
	private readonly Action _onSetDest;
	private readonly Action _onClearDest;
	private readonly StringBuilder _sigBuilder = new(256);

	private TextMeshProUGUI _siteNameLabel;
	private TextMeshProUGUI _siteSubLabel;
	private Button _siteSetDestBtn;
	private Button _siteClearDestBtn;
	private RectTransform _siteDetailsContent;
	private string _lastLocationSig = string.Empty;

	/// <summary>Creates a site inspector panel bound to <paramref name="backend"/>.</summary>
	public RocketSiteInspectorPanel(
		IRocketControlBackend backend,
		Action<SpaceMapNode> onSelectNode,
		Action onSetDest,
		Action onClearDest
	) {
		_backend = backend;
		_onSelectNode = onSelectNode;
		_onSetDest = onSetDest;
		_onClearDest = onClearDest;
	}

	/// <summary>Builds the right-hand Site Inspector pane mounted inside the unified Map tab.</summary>
	public void Build(Transform rightPanel) {
		(_siteNameLabel, _siteSubLabel, _siteSetDestBtn, _siteClearDestBtn, _siteDetailsContent) =
			RocketSitePaneBuilder.BuildPane(rightPanel, _onSetDest, _onClearDest);
	}

	/// <summary>Invalidates the cached site signature so the next refresh rebuilds details.</summary>
	public void Invalidate() {
		_lastLocationSig = string.Empty;
	}

	/// <summary>Refreshes destination buttons, site capabilities, deposit composition, and valid orbital commands.</summary>
	public void Refresh(RocketAvionicsDevice avionics, SpaceMapNode selectedMapNode) {
		Rocket rocket = avionics?.Rocket;
		if (avionics == null || rocket == null || _siteDetailsContent == null) return;

		SpaceMapNode currentNode = avionics.GetCurrentNode();
		SpaceMapNode targetNode = avionics.GetTarget();
		SpaceMapNode node = ResolveInspectedNode(selectedMapNode, currentNode);
		if (node == null) {
			RenderEmptyState();
			return;
		}

		bool isHere = node == currentNode;
		bool isTarget = node == targetNode;
		UpdateHeaderLabels(node, isHere, isTarget);
		UpdateDestinationButtons(node, targetNode, rocket, isHere, isTarget);
		RefreshDetailsIfChanged(avionics, rocket, node, currentNode, targetNode, isHere);
	}

	private static SpaceMapNode ResolveInspectedNode(SpaceMapNode selected, SpaceMapNode current) =>
		selected != null && !selected.BeingDestroyed ? selected : current;

	private void RenderEmptyState() {
		if (_siteNameLabel != null) _siteNameLabel.text = "Select a site";
		if (_siteSubLabel != null) _siteSubLabel.text = string.Empty;
		if (_siteSetDestBtn != null) _siteSetDestBtn.interactable = false;
		if (_siteClearDestBtn != null) _siteClearDestBtn.gameObject.SetActive(false);
		if (_lastLocationSig != "NONE") {
			_lastLocationSig = "NONE";
			RocketSiteInspectorBuilder.RenderEmptyHint(_siteDetailsContent);
		}
	}

	private void UpdateHeaderLabels(SpaceMapNode node, bool isHere, bool isTarget) {
		string displayName = HeavyMotherboardFormatting.FormatNodeName(node.DisplayName);
		if (_siteNameLabel != null && _siteNameLabel.text != displayName) {
			_siteNameLabel.text = displayName;
		}
		if (_siteSubLabel != null) {
			string sub = RocketSiteQueryHelper.FormatSiteSubtitle(node, isHere, isTarget);
			if (_siteSubLabel.text != sub) _siteSubLabel.text = sub;
		}
	}

	private void UpdateDestinationButtons(SpaceMapNode node, SpaceMapNode targetNode, Rocket rocket, bool isHere, bool isTarget) {
		bool isMannedInvalid = rocket.IsManned && !Rocket.IsValidMannedTarget(node);
		bool canSetDest = node.IsCharted && !isHere && !isTarget && !isMannedInvalid;
		if (_siteSetDestBtn != null) {
			ScreenButtonBuilder.SetLabel(_siteSetDestBtn, RocketSiteQueryHelper.FormatSetDestLabel(node, isHere, isTarget));
			_siteSetDestBtn.interactable = canSetDest;
			ScreenButtonBuilder.SetVariant(_siteSetDestBtn, canSetDest ? ScreenVariant.Light : ScreenVariant.Neutral);
		}
		if (_siteClearDestBtn != null) {
			bool showClear = targetNode != null;
			if (_siteClearDestBtn.gameObject.activeSelf != showClear) {
				_siteClearDestBtn.gameObject.SetActive(showClear);
			}
		}
	}

	private void RefreshDetailsIfChanged(
		RocketAvionicsDevice avionics,
		Rocket rocket,
		SpaceMapNode node,
		SpaceMapNode currentNode,
		SpaceMapNode targetNode,
		bool isHere
	) {
		bool inSpaceAtNode = isHere && rocket.RocketState == RocketState.InSpace && Mathf.Approximately(rocket.Progress, 0f);
		var (chartedNav, totalNav) = node.GetChartedNavPointCount();
		int mined = isHere ? avionics.GetTargetMinedQuantity() : 0;
		int estTotal = isHere ? avionics.GetTargetEstimatedTotalQuantity() : 0;
		int dynamicCount = node.DynamicNodeCount();

		string sig = BuildSiteSignature(node, currentNode, targetNode, rocket, inSpaceAtNode, chartedNav, totalNav, dynamicCount, mined, estTotal);
		if (sig == _lastLocationSig) return;
		_lastLocationSig = sig;

		if (!node.IsCharted) {
			RocketSiteInspectorBuilder.RenderUnchartedHint(_siteDetailsContent, node, _onSelectNode);
			return;
		}

		RocketSiteInspectorBuilder.RenderChartedDetails(
			_siteDetailsContent, node, currentNode, rocket, isHere, inSpaceAtNode,
			chartedNav, totalNav, dynamicCount, mined, estTotal, OnLocationModeClicked, _onSelectNode);
	}

	private string BuildSiteSignature(
		SpaceMapNode node,
		SpaceMapNode currentNode,
		SpaceMapNode targetNode,
		Rocket rocket,
		bool inSpaceAtNode,
		int chartedNav,
		int totalNav,
		int dynamicCount,
		int mined,
		int estTotal
	) {
		_sigBuilder.Clear();
		_sigBuilder.Append(node.ReferenceId).Append('|')
			.Append(currentNode?.ReferenceId ?? -1L).Append('|')
			.Append(targetNode?.ReferenceId ?? -1L).Append('|')
			.Append(node.IsCharted ? '1' : '0').Append('|')
			.Append(inSpaceAtNode ? '1' : '0').Append('|')
			.Append((int)rocket.RocketMode).Append('|')
			.Append(node.SurveyPoints).Append('|')
			.Append(node.DiscoverPoints).Append('|')
			.Append(chartedNav).Append('/').Append(totalNav).Append('|')
			.Append(dynamicCount).Append('|')
			.Append(mined).Append('/').Append(estTotal).Append('|')
			.Append(node.ChildConnections?.Count ?? 0);
		return _sigBuilder.ToString();
	}

	private void OnLocationModeClicked(RocketMode mode) {
		RocketAvionicsDevice avionics = _backend.GetSelectedAvionics();
		if (avionics == null) return;
		avionics.SetRocketMode(mode);
		_lastLocationSig = string.Empty;
		_backend.NotifyDirty();
	}
}
