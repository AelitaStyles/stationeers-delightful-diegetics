// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Shared compact UIKit builders and world-region helpers for handheld Tablet utility cartridge screens:
/// headers with optional <c>HOLD</c> freeze buttons, segmented toggles, coordinate strips, and stat cards.
/// </summary>
internal static class CartridgeUiHelpers {
	/// <summary>
	/// Creates a compact header row with a left-aligned uppercase title, an optional status badge,
	/// and an optional right-aligned <c>HOLD</c> / <c>LIVE</c> toggle button.
	/// </summary>
	public static (TextMeshProUGUI Title, TextMeshProUGUI Badge, Button HoldButton) CreateHeader(
		Transform parent,
		string initialTitle,
		Action onToggleHold = null,
		float height = 26f
	) {
		var (title, badge) = ScreenLayoutBuilder.CreateBadgedHeader(
			parent, initialTitle, string.Empty, height, titleSize: 14f, badgeSize: 11f, rowName: "CartridgeHeader");
		badge.gameObject.SetActive(false);

		Button holdBtn = onToggleHold != null
			? ScreenButtonBuilder.CreateCompactButton(title.transform.parent, "LIVE", onToggleHold, width: 52f, height: 22f, fontSize: 10f)
			: null;

		return (title, badge, holdBtn);
	}

	/// <summary>Updates a <c>HOLD</c> / <c>LIVE</c> button's label and colour variant.</summary>
	public static void SetHoldState(Button holdButton, bool held) {
		if (holdButton == null) {
			return;
		}
		ScreenButtonBuilder.SetLabel(holdButton, held ? "HOLD" : "LIVE");
		ScreenButtonBuilder.SetVariant(holdButton, held ? ScreenVariant.Light : ScreenVariant.Neutral);
	}

	/// <summary>
	/// Creates a compact flat terminal button suitable for tablet toolbars, tabs, and unit toggles.
	/// </summary>
	public static Button CreateCompactButton(
		Transform parent,
		string text,
		Action onClick,
		float width = -1f,
		float height = 22f,
		float fontSize = 11f,
		ScreenVariant variant = ScreenVariant.Neutral
	) => ScreenButtonBuilder.CreateCompactButton(parent, text, onClick, width, height, fontSize, variant);

	/// <summary>Updates a segmented filter/tab button's active visual state.</summary>
	public static void SetSegmentedActive(Button button, bool active) =>
		ScreenButtonBuilder.SetSegmentedActive(button, active);

	/// <summary>
	/// Creates a compact landscape stat card with a muted caption above a bold auto-sized value.
	/// </summary>
	public static TextMeshProUGUI CreateStatCard(
		Transform parent,
		string caption,
		string initialValue = "-",
		float height = 42f,
		TextAlignmentOptions alignment = TextAlignmentOptions.Left
	) => ScreenDisplayBuilder.CreateStatCard(parent, caption, initialValue, height, alignment);

	/// <summary>
	/// Creates a prominent 3-column <c>X / Y / Z</c> world-coordinate hero strip shared by GPS and Deep Miner cartridges.
	/// </summary>
	public static (TextMeshProUGUI X, TextMeshProUGUI Y, TextMeshProUGUI Z) CreateHeroCoordsWell(Transform parent) =>
		CartridgeHeroCoordsBuilder.Create(parent);

	/// <summary>
	/// Resolves the geographic region name at <paramref name="worldPos"/> in the current world,
	/// returning <paramref name="fallback"/> when none is defined.
	/// </summary>
	public static string ResolveRegionName(Vector3 worldPos, string fallback = "") =>
		CartridgeWorldRegions.Resolve(worldPos, fallback);

	/// <summary>Assigns <paramref name="text"/> to <paramref name="label"/> only when the string changed.</summary>
	public static void SetTextIfChanged(TextMeshProUGUI label, string text) {
		if (label == null) {
			return;
		}
		string value = text ?? string.Empty;
		if (!string.Equals(label.text, value, StringComparison.Ordinal)) {
			label.text = value;
		}
	}

	/// <summary>Assigns <paramref name="color"/> to <paramref name="graphic"/> only when it changed.</summary>
	public static void SetColorIfChanged(Graphic graphic, Color color) {
		if (graphic != null && graphic.color != color) {
			graphic.color = color;
		}
	}

	/// <summary>Toggles <paramref name="go"/> active state only when it differs from <paramref name="active"/>.</summary>
	public static void SetActiveIfChanged(GameObject go, bool active) {
		if (go != null && go.activeSelf != active) {
			go.SetActive(active);
		}
	}
}

/// <summary>Builds the 3-column X/Y/Z coordinate strip for GPS and Deep Miner cartridges.</summary>
internal static class CartridgeHeroCoordsBuilder {
	/// <summary>Creates a framed 3-axis hero coordinate well under <paramref name="parent"/>.</summary>
	public static (TextMeshProUGUI X, TextMeshProUGUI Y, TextMeshProUGUI Z) Create(Transform parent) {
		GameObject coordWell = UiPrimitives.CreateChild(
			parent, "HeroCoordsWell", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(coordWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			coordWell.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(8, 8, 6, 6));
		UiPrimitives.SetFixedHeight(coordWell.GetComponent<LayoutElement>(), 56f, flexibleWidth: 1f);

		return (
			CreateAxisCell(coordWell.transform, "X"),
			CreateAxisCell(coordWell.transform, "Y"),
			CreateAxisCell(coordWell.transform, "Z")
		);
	}

	private static TextMeshProUGUI CreateAxisCell(Transform parent, string axis) {
		GameObject cell = UiPrimitives.CreateChild(
			parent, $"Hero_{axis}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(cell.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			cell.GetComponent<VerticalLayoutGroup>(), spacing: 0f, padding: new RectOffset(8, 8, 4, 4), alignment: TextAnchor.MiddleCenter);
		LayoutElement le = cell.GetComponent<LayoutElement>();
		le.flexibleWidth = 1f;
		le.flexibleHeight = 1f;

		TextMeshProUGUI axisLbl = UiPrimitives.CreateLabel(cell.transform, axis, 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		axisLbl.alignment = TextAlignmentOptions.Center;
		axisLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(axisLbl.gameObject.AddComponent<LayoutElement>(), 13f, flexibleWidth: 1f);

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(cell.transform, "0", 21f, ScreenTheme.TextPrimary, FontStyles.Bold);
		valLbl.alignment = TextAlignmentOptions.Center;
		valLbl.enableWordWrapping = false;
		valLbl.enableAutoSizing = true;
		valLbl.fontSizeMin = 13f;
		valLbl.fontSizeMax = 22f;
		valLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(valLbl.gameObject.AddComponent<LayoutElement>(), 25f, flexibleWidth: 1f);

		return valLbl;
	}
}

/// <summary>Resolves geographic region names from world positions.</summary>
internal static class CartridgeWorldRegions {
	/// <summary>Returns the region name at <paramref name="worldPos"/>, or <paramref name="fallback"/> if none.</summary>
	public static string Resolve(Vector3 worldPos, string fallback = "") {
		GeographicRegionData geo = WorldSetting.Current?.Data?.GeographicRegionData;
		if (geo == null) {
			return fallback;
		}
		string name = !string.IsNullOrEmpty(geo.DefaultRegionName) ? geo.DefaultRegionName : fallback;
		if (RegionManager.TryGetRegionAtWorldPosition(geo.RegionSet, worldPos, out Region region)
			&& region != null
			&& !string.IsNullOrEmpty(region.Name)) {
			name = region.Name;
		}
		return name;
	}
}
