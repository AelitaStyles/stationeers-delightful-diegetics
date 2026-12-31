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
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UI.Motherboard;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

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
