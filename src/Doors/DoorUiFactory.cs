// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Compat;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Shared layout, header, footer, and telemetry widget helpers for portrait WorldSpace door displays.
/// </summary>
internal static class DoorUiFactory {
	/// <summary>Creates a full-bleed vertical layout page root inside <paramref name="parent"/>.</summary>
	public static GameObject CreatePageRoot(RectTransform parent, string name, float spacing) {
		GameObject go = ScreenLayoutBuilder.CreateVerticalView(parent, name, new RectOffset(0, 0, 0, 0), spacing);
		go.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.UpperCenter;
		ScreenLayoutBuilder.SetFlexibleLayout(go.GetComponent<LayoutElement>(), 1f, 1f);
		return go;
	}

	/// <summary>Creates a full-stretched opaque terminal overlay container ignoring parent layout.</summary>
	public static GameObject CreateFullOverlay(RectTransform parent, string name, float spacing) {
		GameObject root = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		root.GetComponent<LayoutElement>().ignoreLayout = true;
		UiPrimitives.StretchFull(root.GetComponent<RectTransform>());
		UiPrimitives.ConfigureSlicedImage(root.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.GetBackdrop(ScreenStyle.Terminal));
		UiPrimitives.ConfigureVerticalLayout(root.GetComponent<VerticalLayoutGroup>(), spacing: spacing, padding: new RectOffset(14, 14, 14, 14));
		return root;
	}

	/// <summary>Creates the top door-title header bar with an uppercase auto-sizing label and hairline divider.</summary>
	public static TextMeshProUGUI CreateDoorHeader(Transform parent, string initialText) {
		GameObject box = UiPrimitives.CreateChild(
			parent, "Header", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(box.GetComponent<VerticalLayoutGroup>(), spacing: 4f, padding: new RectOffset(2, 2, 0, 0));
		UiPrimitives.SetFixedHeight(box.GetComponent<LayoutElement>(), 34f, flexibleWidth: 1f);

		TextMeshProUGUI label = UiPrimitives.CreateLabel(box.transform, initialText, 15f, ScreenTheme.TextPrimary, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.characterSpacing = 1f;
		label.enableWordWrapping = false;
		label.enableAutoSizing = true;
		label.fontSizeMin = 9f;
		label.fontSizeMax = 15f;
		label.overflowMode = TextOverflowModes.Ellipsis;
		label.raycastTarget = false;
		UiPrimitives.SetFixedHeight(label.gameObject.AddComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		GameObject divider = UiPrimitives.CreateChild(box.transform, "Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(divider.GetComponent<Image>(), ScreenAssets.FlatFill, UiTheme.WithAlpha(ScreenTheme.TextMuted, 0.35f), raycastTarget: false);
		UiPrimitives.SetFixedHeight(divider.GetComponent<LayoutElement>(), 2f, flexibleWidth: 1f);
		return label;
	}

	/// <summary>Creates a compact muted status strip anchored at the bottom of a door page.</summary>
	public static TextMeshProUGUI CreateFooterStrip(Transform parent, string initialText) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, initialText, 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.characterSpacing = 1f;
		label.enableWordWrapping = false;
		label.enableAutoSizing = true;
		label.fontSizeMin = 8f;
		label.fontSizeMax = 10.5f;
		label.overflowMode = TextOverflowModes.Ellipsis;
		label.raycastTarget = false;
		UiPrimitives.SetFixedHeight(label.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);
		return label;
	}

	/// <summary>Creates the framed chamber state, pressure readout, and horizontal bar gauge for airlock doors.</summary>
	public static (TextMeshProUGUI StateLabel, TextMeshProUGUI PressureText, ScreenGauge Gauge) CreateCompactPressureWell(Transform parent) {
		GameObject well = ScreenLayoutBuilder.CreateWell(parent, "PressureWell", verticalLayout: true, padding: 8, spacing: 4f);
		well.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
		UiPrimitives.SetFixedHeight(well.GetComponent<LayoutElement>(), 84f, flexibleWidth: 1f);

		TextMeshProUGUI stateLabel = UiPrimitives.CreateLabel(well.transform, "READY", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		stateLabel.alignment = TextAlignmentOptions.Center;
		stateLabel.enableAutoSizing = true;
		stateLabel.fontSizeMin = 8.5f;
		stateLabel.fontSizeMax = 11f;
		stateLabel.enableWordWrapping = false;
		stateLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(stateLabel.gameObject.AddComponent<LayoutElement>(), 16f, flexibleWidth: 1f);

		TextMeshProUGUI pressureText = UiPrimitives.CreateLabel(well.transform, "0 kPa", 20f, ScreenTheme.TextPrimary, FontStyles.Bold);
		pressureText.alignment = TextAlignmentOptions.Center;
		pressureText.enableAutoSizing = true;
		pressureText.fontSizeMin = 12f;
		pressureText.fontSizeMax = 20f;
		pressureText.enableWordWrapping = false;
		pressureText.raycastTarget = false;
		UiPrimitives.SetFixedHeight(pressureText.gameObject.AddComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		ScreenGauge gauge = ScreenDisplayBuilder.CreateGauge(
			well.transform, initialValue: 0f, variant: ScreenVariant.Neutral, vertical: false, thickness: 10f);
		return (stateLabel, pressureText, gauge);
	}

	/// <summary>Creates the compact red hazard banner shown when chamber crew alerts trigger.</summary>
	public static (GameObject Box, TextMeshProUGUI Label) CreateHazardStrip(Transform parent) {
		GameObject box = UiPrimitives.CreateChild(
			parent, "HazardStrip", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(box.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.VariantDanger, raycastTarget: false);
		UiPrimitives.SetFixedHeight(box.GetComponent<LayoutElement>(), 24f, flexibleWidth: 1f);
		TextMeshProUGUI label = UiPrimitives.CreateCenteredLabel(box.transform, "HAZARD", 11.5f, Color.white);
		label.fontStyle = FontStyles.Bold;
		label.enableAutoSizing = true;
		label.fontSizeMin = 8.5f;
		label.fontSizeMax = 11.5f;
		box.SetActive(false);
		return (box, label);
	}

	/// <summary>
	/// Resolves the uppercase header title for this side of <paramref name="door"/>, honouring Signage's
	/// per-side labels and explicit blank mode before falling back to <see cref="Assets.Scripts.Objects.Thing.DisplayName"/>.
	/// </summary>
	public static string ResolveSideTitle(Door door, bool isBackLabelSide, string fallback) {
		if (door != null && SignageCompat.TryGetDoorSideLabel(door, isBackLabelSide, out string signageText, out bool isBlank)) {
			if (isBlank) {
				return string.Empty;
			}
			if (!string.IsNullOrWhiteSpace(signageText)) {
				return signageText.Trim().ToUpperInvariant();
			}
		}

		string displayName = door?.DisplayName;
		return !string.IsNullOrWhiteSpace(displayName)
			? displayName.Trim().ToUpperInvariant()
			: fallback;
	}
}
