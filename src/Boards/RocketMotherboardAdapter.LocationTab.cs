// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Serialization;
using Objects.Rockets;
using Objects.Rockets.Mining;
using Objects.Rockets.UI;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Right-pane orbital site inspector, deposit breakdown, destination controls, and
/// context-aware orbital commands for the unified <c>MAP</c> tab of <see cref="RocketMotherboardAdapter"/>.
/// </summary>
internal sealed partial class RocketMotherboardAdapter {
	private TextMeshProUGUI _siteNameLabel;
	private TextMeshProUGUI _siteSubLabel;
	private Button _siteSetDestBtn;
	private Button _siteClearDestBtn;
	private RectTransform _siteDetailsContent;
	private string _lastLocationSig = string.Empty;

	private static readonly (RocketMode Mode, string Label)[] SiteActionModes = [
		(RocketMode.Chart, "CHART"),
		(RocketMode.Survey, "SURVEY"),
		(RocketMode.Discover, "DISCOVER"),
		(RocketMode.Mine, "MINE"),
		(RocketMode.Deploy, "DEPLOY"),
		(RocketMode.SurfaceScan, "SCAN"),
		(RocketMode.Transfer, "TRANSFER")
	];

	/// <summary>Builds the right-hand Site Inspector pane mounted inside the unified Map tab.</summary>
	private void BuildSiteInspectorPane(Transform rightPanel) {
		_siteNameLabel = UiPrimitives.CreateLabel(
			rightPanel, "Select a site", 13.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_siteNameLabel.enableWordWrapping = false;
		_siteNameLabel.overflowMode = TextOverflowModes.Ellipsis;
		_siteNameLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_siteNameLabel.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);

		_siteSubLabel = UiPrimitives.CreateLabel(
			rightPanel, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		_siteSubLabel.enableWordWrapping = false;
		_siteSubLabel.overflowMode = TextOverflowModes.Ellipsis;
		_siteSubLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_siteSubLabel.gameObject.AddComponent<LayoutElement>(), 14f, flexibleWidth: 1f);

		GameObject destRow = ScreenBuilder.CreateRow(rightPanel, "DestRow", height: 24f, spacing: 4f);
		_siteSetDestBtn = ScreenButtonBuilder.Create(
			destRow.transform, "SET DEST", OnSetDestinationClicked, height: 24f, variant: ScreenVariant.Neutral);
		SetCompactButtonFont(_siteSetDestBtn, 11f);
		_siteClearDestBtn = ScreenButtonBuilder.CreateCompactButton(
			destRow.transform, "CLEAR", OnClearDestinationClicked, width: 54f, height: 24f);

		ScreenBuilder.CreateDivider(rightPanel);

		var (_, detailsContent, _, _) = ScreenListBuilder.Create(
			rightPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		_siteDetailsContent = detailsContent;
	}

	/// <summary>Refreshes destination buttons, site capabilities, deposit composition, and valid orbital commands.</summary>
	private void RefreshSiteInspector(ConnectedRocketInfo info) {
		RocketAvionicsDevice avionics = info.Avionics;
		Rocket rocket = avionics?.Rocket;
		if (avionics == null || rocket == null || _siteDetailsContent == null) return;

		SpaceMapNode currentNode = avionics.GetCurrentNode();
		SpaceMapNode targetNode = avionics.GetTarget();
		SpaceMapNode node = _selectedMapNode != null && !_selectedMapNode.BeingDestroyed
			? _selectedMapNode
			: currentNode;

		if (node == null) {
			if (_siteNameLabel != null) _siteNameLabel.text = "Select a site";
			if (_siteSubLabel != null) _siteSubLabel.text = string.Empty;
			if (_siteSetDestBtn != null) _siteSetDestBtn.interactable = false;
			if (_siteClearDestBtn != null) _siteClearDestBtn.gameObject.SetActive(false);
			if (_lastLocationSig != "NONE") {
				_lastLocationSig = "NONE";
				UiPrimitives.ClearChildren(_siteDetailsContent);
				CreateMutedHint(_siteDetailsContent, "Select a site on the map");
			}
			return;
		}

		bool isHere = node == currentNode;
		bool isTarget = node == targetNode;
		bool isMannedInvalid = rocket.IsManned && !Rocket.IsValidMannedTarget(node);
		bool canSetDest = node.IsCharted && !isHere && !isTarget && !isMannedInvalid;

		string displayName = HeavyMotherboardFormatting.FormatNodeName(node.DisplayName);
		if (_siteNameLabel != null && _siteNameLabel.text != displayName) {
			_siteNameLabel.text = displayName;
		}
		if (_siteSubLabel != null) {
			string typeStr = HeavyMotherboardFormatting.FormatNodeType(node.NodeType.ToString());
			string sub = isHere
				? $"{typeStr} | Rocket here"
				: isTarget
					? $"{typeStr} | Destination"
					: node.IsCharted ? typeStr : "Uncharted";
			if (_siteSubLabel.text != sub) _siteSubLabel.text = sub;
		}

		if (_siteSetDestBtn != null) {
			string btnLbl = isHere
				? "CURRENT SITE"
				: isTarget
					? "DESTINATION"
					: !node.IsCharted ? "UNCHARTED" : "SET DEST";
			ScreenButtonBuilder.SetLabel(_siteSetDestBtn, btnLbl);
			_siteSetDestBtn.interactable = canSetDest;
			ScreenButtonBuilder.SetVariant(_siteSetDestBtn, canSetDest ? ScreenVariant.Light : ScreenVariant.Neutral);
		}
		if (_siteClearDestBtn != null) {
			bool showClear = targetNode != null;
			if (_siteClearDestBtn.gameObject.activeSelf != showClear) {
				_siteClearDestBtn.gameObject.SetActive(showClear);
			}
		}

		bool inSpaceAtNode = isHere && rocket.RocketState == RocketState.InSpace && Mathf.Approximately(rocket.Progress, 0f);
		var (chartedNav, totalNav) = node.GetChartedNavPointCount();
		int mined = isHere ? avionics.GetTargetMinedQuantity() : 0;
		int estTotal = isHere ? avionics.GetTargetEstimatedTotalQuantity() : 0;
		int dynamicCount = node.DynamicNodeCount();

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

		string sig = _sigBuilder.ToString();
		if (sig == _lastLocationSig) return;
		_lastLocationSig = sig;

		UiPrimitives.ClearChildren(_siteDetailsContent);

		// Uncharted node: tell the player directly how to reveal it.
		if (!node.IsCharted) {
			SpaceMapNode parentNode = node.ParentConnection?.Parent;
			string parentName = parentNode != null ? HeavyMotherboardFormatting.FormatNodeName(parentNode.DisplayName) : string.Empty;
			string unlockMsg = parentNode != null && parentNode.IsCharted
				? $"Chart from {parentName} to reveal."
				: "Chart parent route to reveal.";
			CreateWrappedHint(_siteDetailsContent, unlockMsg);
			if (parentNode != null && parentNode.IsCharted) {
				AddNodeJumpButton(_siteDetailsContent, $"Go to {parentName}", parentNode);
			}
			return;
		}

		// Multi-hop distance readout when viewing another reachable node.
		if (!isHere && currentNode != null && SpaceMapPathFinder.GetPath(currentNode, node, out List<NodeTransit> path) && path != null && path.Count > 0) {
			float totalDist = 0f;
			for (int i = 0; i < path.Count; i++) totalDist += path[i].GetDistance();
			CreateTelemetryRow(_siteDetailsContent, "ROUTE", $"{path.Count} hop{(path.Count == 1 ? "" : "s")} ({Mathf.RoundToInt(totalDist)} dist)");
		}

		// Site-specific orbital actions (only actions this node actually supports).
		List<(RocketMode mode, string label)> validActions = new();
		for (int i = 0; i < SiteActionModes.Length; i++) {
			var entry = SiteActionModes[i];
			if (DoesNodeSupportMode(node, entry.Mode)) {
				validActions.Add(entry);
			}
		}

		if (validActions.Count > 0) {
			ScreenBuilder.CreateSectionHeader(_siteDetailsContent, "ORBITAL ACTIONS");
			GameObject actRow = null;
			for (int i = 0; i < validActions.Count; i++) {
				if (i % 2 == 0) {
					actRow = ScreenBuilder.CreateRow(_siteDetailsContent, $"ActRow_{i}", height: 24f, spacing: 4f);
				}
				var (mode, label) = validActions[i];
				RocketMode captured = mode;
				bool active = inSpaceAtNode && rocket.RocketMode == mode;
				bool avail = inSpaceAtNode && node.IsActionAvailable(mode);
				Button btn = ScreenButtonBuilder.Create(
					actRow.transform, label, () => OnLocationModeClicked(captured), height: 24f,
					variant: active ? ScreenVariant.Light : ScreenVariant.Neutral);
				SetCompactButtonFont(btn, 10.5f);
				btn.interactable = avail;
			}
			if (inSpaceAtNode && rocket.RocketMode != RocketMode.None && rocket.RocketMode != RocketMode.Invalid) {
				Button stopBtn = ScreenButtonBuilder.Create(
					_siteDetailsContent, "STOP ACTION", () => OnLocationModeClicked(RocketMode.None), height: 22f, variant: ScreenVariant.Neutral);
				SetCompactButtonFont(stopBtn, 10.5f);
			} else if (!inSpaceAtNode) {
				CreateWrappedHint(_siteDetailsContent, "Orbit here to run actions.");
			}
		}

		// Exploration progress gauges (only for tracks this node actually has).
		if (node.ChartData != null && totalNav > 0) {
			float navRatio = Mathf.Clamp01(chartedNav / (float)totalNav);
			CreateStaticGaugeRow(_siteDetailsContent, "NAV POINTS", $"{chartedNav} / {totalNav}", navRatio, ScreenTheme.TextPrimary);
		}
		if (node.DiscoverData != null && node.DynamicNodeCapacity > 0) {
			float discRatio = Mathf.Clamp01(dynamicCount / (float)node.DynamicNodeCapacity);
			CreateStaticGaugeRow(_siteDetailsContent, "SITES", $"{dynamicCount} / {node.DynamicNodeCapacity}", discRatio, ScreenTheme.TextPrimary);
		}

		// Resource deposit details (revealed progressively by SURVEY).
		if (node.Deposit != null) {
			AppendDepositDetails(node, mined, estTotal, isHere);
		}

		// Connected neighbours (both ParentConnection and ChildConnections so Launch Pad links to Low Orbit!).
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
		if (neighbours.Count > 0) {
			if (_siteDetailsContent.childCount > 0) {
				ScreenBuilder.CreateDivider(_siteDetailsContent);
			}
			ScreenBuilder.CreateSectionHeader(_siteDetailsContent, "ROUTES");
			for (int i = 0; i < neighbours.Count; i++) {
				AddNodeJumpButton(_siteDetailsContent, HeavyMotherboardFormatting.FormatNodeName(neighbours[i].DisplayName), neighbours[i]);
			}
		}
	}

	/// <summary>Appends survey progress, deposit attributes, and mined yield for a resource node.</summary>
	private void AppendDepositDetails(SpaceMapNode node, int mined, int estTotal, bool isHere) {
		MineableDeposit dep = node.Deposit;
		float surveyRatio = Mathf.Clamp01(node.SurveyPercent / SpaceMapNode.MAX_SURVEY_PERCENT);
		CreateStaticGaugeRow(_siteDetailsContent, "SURVEY", HeavyMotherboardFormatting.FormatPercent(surveyRatio), surveyRatio, ScreenTheme.TextPrimary);

		string depType = dep.TargetReached(SurveyTarget.Composition)
			? LocalizedEnumCollections.MineableDepositTypes.GetDisplayName(dep.DepositType)
			: "Survey required";
		CreateTelemetryRow(_siteDetailsContent, "DEPOSIT", depType);

		string sizeStr = dep.TargetReached(SurveyTarget.Size) ? dep.Size.ToString() : "?";
		string densStr = dep.TargetReached(SurveyTarget.Density) ? dep.Density.ToString() : "?";
		string richStr = dep.TargetReached(SurveyTarget.Richness) ? dep.Richness.ToString() : "?";
		CreateTelemetryRow(_siteDetailsContent, "SIZE / DENS / RICH", $"{sizeStr} / {densStr} / {richStr}");

		if (dep.TargetReached(SurveyTarget.Composition) && dep.DepositComposition != null) {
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
			string comp = sb.ToString().Trim();
			if (comp.Length > 0) {
				CreateWrappedHint(_siteDetailsContent, comp, ScreenTheme.TextPrimary);
			}
		}

		if (isHere && (estTotal > 0 || mined > 0)) {
			float minedRatio = estTotal > 0 ? Mathf.Clamp01(mined / (float)estTotal) : 1f;
			CreateStaticGaugeRow(_siteDetailsContent, "MINED", $"{mined} / {estTotal}", minedRatio, ScreenTheme.VariantWarning);
		}
	}

	/// <summary>Returns whether <paramref name="node"/> structurally supports <paramref name="mode"/>.</summary>
	private static bool DoesNodeSupportMode(SpaceMapNode node, RocketMode mode) {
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

	/// <summary>Adds a clickable route button that selects <paramref name="target"/> on the star map.</summary>
	private void AddNodeJumpButton(Transform parent, string label, SpaceMapNode target) {
		SpaceMapNode captured = target;
		Button row = ScreenListBuilder.CreateItem(
			parent,
			label ?? "Site",
			() => {
				_selectedMapNode = captured;
				_lastMapGraphSig = string.Empty;
				_lastLocationSig = string.Empty;
				ConsoleBoardHost.NotifyDirty(_rocketBoard);
			},
			selected: false,
			height: 24f
		);
		if (!target.IsCharted) {
			ScreenListBuilder.AttachRightTag(row, "UNCHARTED", selected: false, tagWidth: 70f);
		}
	}

	/// <summary>Creates a compact word-wrapped info label inside the inspector list.</summary>
	private static void CreateWrappedHint(Transform parent, string text, Color? color = null) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, 10.5f, color ?? ScreenTheme.TextMuted, FontStyles.Normal);
		lbl.enableWordWrapping = true;
		lbl.alignment = TextAlignmentOptions.TopLeft;
		lbl.raycastTarget = false;
		lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
	}

	/// <summary>Sends the selected orbital <paramref name="mode"/> command to the rocket avionics.</summary>
	private void OnLocationModeClicked(RocketMode mode) {
		RocketAvionicsDevice avionics = _rocketBoard.SelectedRocket()?.Avionics;
		if (avionics == null) return;
		avionics.SetRocketMode(mode);
		_lastLocationSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}
}
