// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Pre-allocated UI row for rendering one unhelmeted subtitle line.
/// </summary>
internal sealed class UnhelmetedSubtitleSlot {
	public GameObject Root;
	public CanvasGroup Group;
	public TextMeshProUGUI Text;
}

/// <summary>
/// Holds the generated UI hierarchy and cloned font material for <see cref="UnhelmetedCommsOverlay"/>.
/// </summary>
internal sealed class UnhelmetedCommsUiState {
	public readonly OwnedUnityResourceBag Resources = new();
	public GameObject CanvasRoot;
	public CanvasGroup RootGroup;
	public GameObject ComposeRoot;
	public TextMeshProUGUI ComposeText;
	public List<UnhelmetedSubtitleSlot> Slots;

	/// <summary>
	/// Destroys the overlay canvas and instanced subtitle font material.
	/// </summary>
	public void DestroyResources() {
		Slots?.Clear();
		Resources.DestroyAll();
		CanvasRoot = null;
		RootGroup = null;
		ComposeRoot = null;
		ComposeText = null;
	}
}

/// <summary>
/// Builds the borderless bottom-centre ScreenSpace subtitle stack for <see cref="UnhelmetedCommsOverlay"/>.
/// </summary>
internal static class UnhelmetedCommsUiBuilder {
	/// <summary>
	/// Constructs the subtitle canvas, underlay material, rolling line slots, and compose row.
	/// </summary>
	public static UnhelmetedCommsUiState Build(Transform parent, int maxLines) {
		GameObject canvasRoot = new("DD_UnhelmetedSubtitlesCanvas");
		canvasRoot.transform.SetParent(parent, worldPositionStays: false);

		Canvas canvas = canvasRoot.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = -40;

		CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		CanvasGroup rootGroup = canvasRoot.AddComponent<CanvasGroup>();
		rootGroup.interactable = false;
		rootGroup.blocksRaycasts = false;
		rootGroup.alpha = 0f;

		GameObject stack = CreateStackContainer(canvasRoot.transform);
		TMP_FontAsset font = UiAssets.Font;
		Material fontMat = CreateUnderlayMaterial(font);

		List<UnhelmetedSubtitleSlot> slots = new(maxLines);
		for (int i = 0; i < maxLines; i++) {
			slots.Add(CreateSubtitleSlot(stack.transform, i, font, fontMat));
		}

		GameObject composeRow = CreateComposeRow(stack.transform, font, fontMat, out TextMeshProUGUI composeText);
		canvasRoot.SetActive(false);

		UnhelmetedCommsUiState state = new() {
			CanvasRoot = canvasRoot,
			RootGroup = rootGroup,
			ComposeRoot = composeRow,
			ComposeText = composeText,
			Slots = slots
		};
		// Track material first so reverse-order teardown destroys the canvas before the shared font material.
		state.Resources.Track(fontMat);
		state.Resources.Track(canvasRoot);
		return state;
	}

	private static GameObject CreateStackContainer(Transform parent) {
		GameObject stack = UiPrimitives.CreateChild(
			parent,
			"SubtitleStack",
			typeof(RectTransform),
			typeof(VerticalLayoutGroup)
		);
		RectTransform stackRect = stack.GetComponent<RectTransform>();
		stackRect.anchorMin = new Vector2(0.5f, 0f);
		stackRect.anchorMax = new Vector2(0.5f, 0f);
		stackRect.pivot = new Vector2(0.5f, 0f);
		stackRect.anchoredPosition = new Vector2(0f, 148f);
		stackRect.sizeDelta = new Vector2(760f, 120f);

		UiPrimitives.ConfigureVerticalLayout(
			stack.GetComponent<VerticalLayoutGroup>(),
			spacing: 4f,
			alignment: TextAnchor.LowerCenter
		);
		return stack;
	}

	private static Material CreateUnderlayMaterial(TMP_FontAsset font) {
		if (font == null || font.material == null) return null;
		Material mat = new(font.material) { name = "DD_SubtitleUnderlayMat" };
		mat.EnableKeyword("UNDERLAY_ON");
		mat.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.88f));
		mat.SetFloat("_UnderlayOffsetX", 0.65f);
		mat.SetFloat("_UnderlayOffsetY", -0.65f);
		mat.SetFloat("_UnderlayDilate", 0.35f);
		mat.SetFloat("_UnderlaySoftness", 0.25f);
		return mat;
	}

	private static UnhelmetedSubtitleSlot CreateSubtitleSlot(
		Transform parent,
		int index,
		TMP_FontAsset font,
		Material fontMat
	) {
		GameObject row = UiPrimitives.CreateChild(
			parent,
			$"Sub_{index}",
			typeof(RectTransform),
			typeof(CanvasGroup),
			typeof(LayoutElement)
		);
		TextMeshProUGUI lbl = ConfigureSubtitleLabel(row, font, fontMat, alpha: 0.96f);
		row.SetActive(false);
		return new UnhelmetedSubtitleSlot {
			Root = row,
			Group = row.GetComponent<CanvasGroup>(),
			Text = lbl
		};
	}

	private static GameObject CreateComposeRow(
		Transform parent,
		TMP_FontAsset font,
		Material fontMat,
		out TextMeshProUGUI composeText
	) {
		GameObject composeRow = UiPrimitives.CreateChild(
			parent,
			"Sub_Compose",
			typeof(RectTransform),
			typeof(LayoutElement)
		);
		composeText = ConfigureSubtitleLabel(composeRow, font, fontMat, alpha: 0.98f);
		composeRow.SetActive(false);
		return composeRow;
	}

	private static TextMeshProUGUI ConfigureSubtitleLabel(
		GameObject row,
		TMP_FontAsset font,
		Material fontMat,
		float alpha
	) {
		TextMeshProUGUI lbl = row.AddComponent<TextMeshProUGUI>();
		if (font != null) lbl.font = font;
		if (fontMat != null) lbl.fontSharedMaterial = fontMat;
		lbl.fontSize = 18f;
		lbl.color = new Color(0.95f, 0.96f, 0.98f, alpha);
		lbl.alignment = TextAlignmentOptions.Center;
		lbl.enableWordWrapping = true;
		lbl.overflowMode = TextOverflowModes.Truncate;
		lbl.raycastTarget = false;
		return lbl;
	}
}
