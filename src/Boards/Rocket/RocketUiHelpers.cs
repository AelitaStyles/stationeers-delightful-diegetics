// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Objects.Rockets;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Shared UI widget builders and flight telemetry helpers used across the
/// <see cref="RocketMotherboardAdapter"/> tab views.
/// </summary>
internal static class RocketUiHelpers {
	/// <summary>Creates a key-value telemetry row and returns its right-aligned value label.</summary>
	public static TextMeshProUGUI CreateTelemetryRow(Transform parent, string label, string initialValue = "-") {
		GameObject row = ScreenBuilder.CreateRow(parent, $"Row_{label}", height: 19f, spacing: 6f);
		TextMeshProUGUI keyLbl = UiPrimitives.CreateLabel(row.transform, label, 11.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		keyLbl.enableWordWrapping = false;
		keyLbl.raycastTarget = false;
		LayoutElement kLe = keyLbl.gameObject.AddComponent<LayoutElement>();
		kLe.minWidth = 86f;
		kLe.preferredWidth = 86f;

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(row.transform, initialValue, 12f, ScreenTheme.TextPrimary, FontStyles.Normal);
		valLbl.alignment = TextAlignmentOptions.MidlineRight;
		valLbl.enableWordWrapping = false;
		valLbl.overflowMode = TextOverflowModes.Ellipsis;
		valLbl.raycastTarget = false;
		LayoutElement vLe = valLbl.gameObject.AddComponent<LayoutElement>();
		vLe.preferredWidth = 0f;
		vLe.flexibleWidth = 1f;
		return valLbl;
	}

	/// <summary>Creates a compact labelled horizontal gauge bar with right-aligned value text.</summary>
	public static (GameObject row, TextMeshProUGUI valueLabel, RectTransform fillRect, Image fillImage) CreateGaugeRow(Transform parent, string label) {
		GameObject row = ScreenBuilder.CreateRow(parent, $"Gauge_{label}", height: 19f, spacing: 5f);
		TextMeshProUGUI keyLbl = UiPrimitives.CreateLabel(row.transform, label, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		keyLbl.enableWordWrapping = false;
		keyLbl.raycastTarget = false;
		UiPrimitives.SetFixedWidth(keyLbl.gameObject.AddComponent<LayoutElement>(), 74f);

		GameObject track = UiPrimitives.CreateChild(row.transform, "Track", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(track.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.SetFixedHeight(track.GetComponent<LayoutElement>(), 7f, flexibleWidth: 1f);

		GameObject fill = UiPrimitives.CreateChild(track.transform, "Fill", typeof(RectTransform), typeof(Image));
		Image fillImg = UiPrimitives.ConfigureSlicedImage(fill.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextPrimary, raycastTarget: false);
		RectTransform frt = fill.GetComponent<RectTransform>();
		frt.anchorMin = Vector2.zero;
		frt.anchorMax = new Vector2(0f, 1f);
		frt.offsetMin = Vector2.zero;
		frt.offsetMax = Vector2.zero;

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(row.transform, "-", 11f, ScreenTheme.TextPrimary, FontStyles.Normal);
		valLbl.alignment = TextAlignmentOptions.MidlineRight;
		valLbl.enableWordWrapping = false;
		valLbl.overflowMode = TextOverflowModes.Ellipsis;
		valLbl.raycastTarget = false;
		UiPrimitives.SetFixedWidth(valLbl.gameObject.AddComponent<LayoutElement>(), 74f);
		return (row, valLbl, frt, fillImg);
	}

	/// <summary>Creates a pre-populated static horizontal gauge row (used inside rebuilt detail lists).</summary>
	public static void CreateStaticGaugeRow(Transform parent, string label, string valueText, float ratio01, Color fillColor) {
		var (_, valLbl, fillRect, fillImg) = CreateGaugeRow(parent, label);
		valLbl.text = valueText ?? "-";
		fillRect.anchorMax = new Vector2(Mathf.Clamp01(ratio01), 1f);
		fillImg.color = fillColor;
	}

	/// <summary>Creates a single-line ellipsis-clipped label with fixed height and flexible width.</summary>
	public static TextMeshProUGUI CreateHeaderLabel(Transform parent, string text, float fontSize, Color color, float height) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, fontSize, color, FontStyles.Bold);
		lbl.enableWordWrapping = false;
		lbl.overflowMode = TextOverflowModes.Ellipsis;
		lbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(lbl.gameObject.AddComponent<LayoutElement>(), height, flexibleWidth: 1f);
		return lbl;
	}

	/// <summary>Creates a single-line ellipsis-clipped flexible label inside a horizontal row.</summary>
	public static TextMeshProUGUI CreateFlexEllipsisLabel(Transform parent, string text, float fontSize, Color color, bool bold = false) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, fontSize, color, bold ? FontStyles.Bold : FontStyles.Normal);
		lbl.enableWordWrapping = false;
		lbl.overflowMode = TextOverflowModes.Ellipsis;
		lbl.raycastTarget = false;
		LayoutElement le = lbl.gameObject.AddComponent<LayoutElement>();
		le.preferredWidth = 0f;
		le.flexibleWidth = 1f;
		return lbl;
	}

	/// <summary>Creates a right-aligned fixed-width value label inside a horizontal row.</summary>
	public static TextMeshProUGUI CreateRightValueLabel(Transform parent, string text, float fontSize, Color color, float width) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, fontSize, color, FontStyles.Bold);
		lbl.alignment = TextAlignmentOptions.MidlineRight;
		lbl.raycastTarget = false;
		LayoutElement le = lbl.gameObject.AddComponent<LayoutElement>();
		le.minWidth = width;
		le.preferredWidth = width;
		return lbl;
	}

	/// <summary>Creates a compact word-wrapped info label inside an inspector list.</summary>
	public static void CreateWrappedHint(Transform parent, string text, Color? color = null) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, 10.5f, color ?? ScreenTheme.TextMuted, FontStyles.Normal);
		lbl.enableWordWrapping = true;
		lbl.alignment = TextAlignmentOptions.TopLeft;
		lbl.raycastTarget = false;
		lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
	}

	/// <summary>Creates a centred muted placeholder label inside an empty list.</summary>
	public static void CreateMutedHint(Transform parent, string text) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, 12f, ScreenTheme.TextMuted, FontStyles.Normal);
		lbl.alignment = TextAlignmentOptions.Center;
		lbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(lbl.gameObject.AddComponent<LayoutElement>(), 28f, flexibleWidth: 1f);
	}

	/// <summary>Overrides the label font size on a compact button.</summary>
	public static void SetCompactButtonFont(Button btn, float fontSize) {
		if (btn == null) return;
		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) {
			lbl.fontSize = fontSize;
		}
	}

	/// <summary>Maps live rocket state, altitude, and transit progress to a 0..1 flight profile strip position.</summary>
	public static float ComputeFlightProfileProgress(Rocket rocket) {
		if (rocket == null) return 0f;
		return rocket.RocketState switch {
			RocketState.OnLaunchMount => 0f,
			RocketState.Launching => Mathf.Lerp(0.05f, 0.48f, Mathf.Clamp01(rocket.GetAltitude() / 25000f)),
			RocketState.Landing => Mathf.Lerp(0.05f, 0.48f, Mathf.Clamp01(rocket.GetAltitude() / 25000f)),
			RocketState.InSpace => rocket.Progress > 0.001f ? Mathf.Lerp(0.50f, 1.0f, Mathf.Clamp01(rocket.Progress)) : 0.50f,
			_ => 0f
		};
	}

	/// <summary>Formats all vanilla re-entry profiles with their target altitudes in kilometres.</summary>
	public static List<string> BuildReEntryProfileLabels() {
		List<string> labels = new();
		for (int i = 1; i < EnumCollections.ReEntryProfile.Names.Length; i++) {
			ReEntryProfile profile = EnumCollections.ReEntryProfile.Values[i];
			string name = EnumCollections.ReEntryProfile.Names[i];
			int km = Rocket.ReEntryProfiles.TryGetValue(profile, out float alt) ? Mathf.RoundToInt(alt / 1000f) : 0;
			labels.Add($"{name} ({km} km)");
		}
		return labels;
	}
}
