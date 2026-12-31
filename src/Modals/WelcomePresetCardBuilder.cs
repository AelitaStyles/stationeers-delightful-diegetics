// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Visual state for a single HUD preset card in Page 1 of the setup wizard.
/// </summary>
internal sealed class WelcomePresetCard {
	public HudPreset Preset;
	public Image SelectionBorder;
	public Texture2D PreviewTex;
}

/// <summary>
/// Builds clickable HUD preset cards for <see cref="DiegeticWelcomeModal"/>.
/// </summary>
internal static class WelcomePresetCardBuilder {
	public const int PreviewW = 160;
	public const int PreviewH = 90;

	/// <summary>
	/// Creates a clickable HUD preset card with a live procedural schematic preview.
	/// </summary>
	public static WelcomePresetCard CreateCard(
		Transform parent,
		HudPreset preset,
		string title,
		string description,
		Action<HudPreset> onSelected
	) {
		GameObject cardObj = CreateCardContainer(parent, preset, out Image bg);
		Image selBorder = CreateSelectionBorder(cardObj.transform);
		Texture2D tex = WelcomePresetSchematicRenderer.CreatePreviewImage(cardObj.transform);
		AddCardLabels(cardObj.transform, title, description);

		UiPrimitives.ConfigureButton(cardObj.GetComponent<Button>(), bg, UiTheme.RaisedControlColors, () => onSelected(preset));
		UiAudio.Attach(cardObj);

		return new WelcomePresetCard {
			Preset = preset,
			SelectionBorder = selBorder,
			PreviewTex = tex
		};
	}

	private static GameObject CreateCardContainer(Transform parent, HudPreset preset, out Image bg) {
		GameObject cardObj = UiPrimitives.CreateChild(
			parent,
			$"Preset_{preset}",
			typeof(RectTransform),
			typeof(Image),
			typeof(Button),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		bg = UiPrimitives.ConfigureSlicedImage(cardObj.GetComponent<Image>(), UiAssets.ButtonSurface, Color.white);
		UiPrimitives.ConfigureVerticalLayout(
			cardObj.GetComponent<VerticalLayoutGroup>(),
			spacing: 6f,
			padding: new RectOffset(10, 10, 10, 10)
		);

		LayoutElement cardLe = cardObj.GetComponent<LayoutElement>();
		cardLe.minWidth = 0f;
		cardLe.preferredWidth = 0f;
		cardLe.flexibleWidth = 1f;
		cardLe.preferredHeight = 206f;
		return cardObj;
	}

	private static Image CreateSelectionBorder(Transform cardTransform) {
		Image selBorder = UiPrimitives.CreateStretchedImage(
			cardTransform,
			"SelectedBorder",
			UiAssets.AccentOutline,
			UiTheme.AccentOrange,
			raycastTarget: false,
			sliced: true,
			ignoreLayout: true
		);
		selBorder.enabled = false;
		return selBorder;
	}

	private static void AddCardLabels(Transform cardTransform, string title, string description) {
		TextMeshProUGUI titleLbl = UiPrimitives.CreateLabel(
			cardTransform,
			title.ToUpperInvariant(),
			14f,
			UiTheme.TextPrimary,
			FontStyles.Bold
		);
		titleLbl.alignment = TextAlignmentOptions.MidlineLeft;
		titleLbl.enableWordWrapping = false;
		titleLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(titleLbl.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		TextMeshProUGUI descLbl = UiPrimitives.CreateLabel(cardTransform, description, 12f, UiTheme.TextMuted);
		descLbl.alignment = TextAlignmentOptions.TopLeft;
		descLbl.enableWordWrapping = true;
		descLbl.lineSpacing = 12f;
		descLbl.raycastTarget = false;
		LayoutElement descLe = descLbl.gameObject.AddComponent<LayoutElement>();
		descLe.flexibleWidth = 1f;
		descLe.flexibleHeight = 1f;
	}
}

/// <summary>
/// Creates preview textures and renders miniature HUD wireframe schematics for <see cref="DiegeticWelcomeModal"/> preset cards.
/// </summary>
internal static class WelcomePresetSchematicRenderer {
	/// <summary>Creates a <see cref="RawImage"/> preview slot and allocates its backing <see cref="Texture2D"/>.</summary>
	public static Texture2D CreatePreviewImage(Transform cardTransform) {
		GameObject previewGo = UiPrimitives.CreateChild(
			cardTransform,
			"Preview",
			typeof(RectTransform),
			typeof(RawImage),
			typeof(LayoutElement)
		);
		UiPrimitives.SetFixedHeight(previewGo.GetComponent<LayoutElement>(), 96f, flexibleWidth: 1f);
		RawImage raw = previewGo.GetComponent<RawImage>();
		raw.raycastTarget = false;
		Texture2D tex = new(WelcomePresetCardBuilder.PreviewW, WelcomePresetCardBuilder.PreviewH, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Point,
			wrapMode = TextureWrapMode.Clamp
		};
		raw.texture = tex;
		return tex;
	}

	/// <summary>
	/// Draws a miniature Stationeers HUD wireframe showing which groups stay visible for <paramref name="preset"/>.
	/// </summary>
	public static void Render(Color32[] px, Texture2D tex, HudPreset preset, bool contextualHud) {
		const int w = WelcomePresetCardBuilder.PreviewW;
		const int h = WelcomePresetCardBuilder.PreviewH;

		Color bgColor = UiTheme.Rgb(16, 18, 22);
		Color32 bg = bgColor;
		Color32 border = UiTheme.Rgb(58, 62, 70);
		Color32 active = UiTheme.Rgb(196, 204, 216);
		Color32 accent = UiTheme.AccentOrange;
		Color32 contextual = Color.Lerp(bgColor, UiTheme.AccentOrange, 0.45f);
		Color32 hidden = UiTheme.Rgb(30, 33, 38);

		PixelDrawing.Fill(px, bg);
		PixelDrawing.DrawRectOutline(px, w, h, 0, 0, w, h, border, thickness: 1);
		PixelDrawing.FillRect(px, w, h, w / 2 - 1, h / 2 - 1, 2, 2, active);

		bool showHints = preset == HudPreset.None;
		bool showPortrait = preset == HudPreset.None;
		bool showVitals = preset == HudPreset.None || preset == HudPreset.Basic;
		bool showAlerts = preset != HudPreset.Immersive;

		PixelDrawing.FillRect(px, w, h, 6, h - 12, 42, 6, showHints ? active : hidden);
		PixelDrawing.FillRect(px, w, h, w - 22, h - 12, 16, 6, showAlerts ? accent : hidden);

		Color32 handsClothCol = contextualHud ? contextual : active;
		for (int s = 0; s < 5; s++) {
			PixelDrawing.FillRect(px, w, h, 6, 14 + s * 10, 7, 7, handsClothCol);
		}
		PixelDrawing.FillRect(px, w, h, w / 2 - 13, 6, 11, 11, handsClothCol);
		PixelDrawing.FillRect(px, w, h, w / 2 + 2, 6, 11, 11, handsClothCol);

		if (showPortrait) {
			PixelDrawing.FillRect(px, w, h, w - 44, 6, 20, 14, showVitals ? active : hidden);
			PixelDrawing.FillRect(px, w, h, w - 21, 6, 15, 18, active);
		} else {
			PixelDrawing.FillRect(px, w, h, w - 26, 6, 20, 14, showVitals ? active : hidden);
		}

		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}
}
