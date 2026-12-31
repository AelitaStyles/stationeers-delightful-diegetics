// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Shared UI layout and typography primitives for constructing the 3D Helmet Visor HUD.
/// </summary>
internal static class VisorHudUiPrimitives {
	/// <summary>
	/// Tilts <paramref name="rect"/> inward and pulls it closer along <c>-Z</c> so peripheral
	/// panels wrap naturally around the curved 3D helmet visor dome.
	/// </summary>
	public static void ApplyVisorCurve(RectTransform rect, Vector3 localEuler, float zPullForward) {
		rect.localRotation = Quaternion.Euler(localEuler);
		Vector3 pos = rect.localPosition;
		pos.z = -zPullForward;
		rect.localPosition = pos;
	}

	/// <summary>
	/// Creates a fixed-width horizontal container spanning <paramref name="width"/> so inline items
	/// and flexible spacers fill the entire section box cleanly from edge to edge.
	/// </summary>
	public static GameObject CreateFullWidthStrip(Transform parent, string name, float width, float height, float spacing) {
		GameObject strip = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		strip.GetComponent<RectTransform>().sizeDelta = new Vector2(width, height);
		LayoutElement le = strip.GetComponent<LayoutElement>();
		le.minWidth = width;
		le.preferredWidth = width;
		le.flexibleWidth = 0f;
		le.minHeight = height;
		le.preferredHeight = height;

		HorizontalLayoutGroup hlg = strip.GetComponent<HorizontalLayoutGroup>();
		hlg.spacing = spacing;
		hlg.childControlWidth = true;
		hlg.childControlHeight = false;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;
		hlg.childAlignment = TextAnchor.MiddleLeft;
		return strip;
	}

	/// <summary>
	/// Inserts an invisible flexible horizontal spacer into a full-width strip to justify elements cleanly.
	/// </summary>
	public static void AddFlexibleSpacer(Transform parent) {
		GameObject spacer = UiPrimitives.CreateChild(parent, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
	}

	/// <summary>
	/// Appends an inline status item (aspect-true tight-cropped monochrome icon + 5 vertical phosphor pips or numeric text).
	/// </summary>
	public static VisorHudBuilder.VisorInlineMetric AddInlineMetric(
		Transform parent,
		string name,
		Sprite iconSprite,
		float opticalHeight = 15f,
		float minSlotWidth = 0f,
		float pipWidth = 3.5f,
		float pipHeight = 8f,
		float rowHeight = 16f,
		float valueFontSize = 11.5f
	) {
		GameObject item = CreateInlineMetricContainer(parent, name, rowHeight);
		CreateIconSlot(item.transform, out RectTransform slotRect, out LayoutElement slotLe, out Image iconImg);
		CreatePipsContainer(item.transform, pipWidth, pipHeight, out GameObject pipsGo, out Image[] pips);
		TextMeshProUGUI valueLbl = CreateMetricValueLabel(item.transform, rowHeight, valueFontSize);

		VisorHudBuilder.VisorInlineMetric metric = new() {
			Root = item,
			IconSlot = slotRect,
			IconSlotLayout = slotLe,
			Icon = iconImg,
			PipsRoot = pipsGo,
			Pips = pips,
			Value = valueLbl
		};
		metric.SetIcon(iconSprite, opticalHeight, minSlotWidth);
		return metric;
	}

	/// <summary>
	/// Creates a left-aligned vertical telemetry section with an uppercase header and hairline divider.
	/// </summary>
	public static GameObject CreateTelemetryBlock(
		Transform parent,
		string name,
		string title,
		out TextMeshProUGUI headerLabel,
		out Image ruleImage,
		float ruleWidth = 235f
	) {
		GameObject group = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(VerticalLayoutGroup));
		VerticalLayoutGroup layout = group.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4.5f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerLeft;

		headerLabel = AddSectionHeader(group.transform, title, TextAlignmentOptions.MidlineLeft, out ruleImage, ruleWidth);
		return group;
	}

	/// <summary>
	/// Appends a compact 17.5 px header+rule block (15 px header + 1px top pad + 1.5 px rule) matching EXTERIOR's exact header height.
	/// </summary>
	public static TextMeshProUGUI AddSectionHeader(
		Transform parent,
		string title,
		TextAlignmentOptions alignment,
		out Image ruleImage,
		float ruleWidth = 0f
	) {
		GameObject hdrBlock = UiPrimitives.CreateChild(parent, "HeaderBlock", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		ConfigureHeaderBlockLayout(hdrBlock, ruleWidth);

		TextMeshProUGUI header = CreateVisorText(hdrBlock.transform, "Header", title, VisorHudBuilder.FontHeader, VisorHudBuilder.AmberHeader, FontStyles.Bold, alignment);
		header.characterSpacing = 2.2f;
		UiPrimitives.SetFixedHeight(header.gameObject.AddComponent<LayoutElement>(), 15f, flexibleWidth: 1f);

		ruleImage = CreateHeaderRule(hdrBlock.transform, ruleWidth);
		return header;
	}

	/// <summary>
	/// Creates a non-raycasted <see cref="TextMeshProUGUI"/> label configured with the Stationeers UI font.
	/// </summary>
	public static TextMeshProUGUI CreateVisorText(
		Transform parent,
		string name,
		string text,
		float fontSize,
		Color color,
		FontStyles style,
		TextAlignmentOptions alignment
	) {
		GameObject child = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(TextMeshProUGUI));
		TextMeshProUGUI label = child.GetComponent<TextMeshProUGUI>();
		UiAssets.ApplyFont(label);
		label.text = text;
		label.fontSize = fontSize;
		label.color = color;
		label.fontStyle = style;
		label.alignment = alignment;
		label.enableWordWrapping = false;
		label.overflowMode = TextOverflowModes.Overflow;
		label.raycastTarget = false;
		return label;
	}

	/// <summary>
	/// Creates an anchored solid-colour hairline <see cref="Image"/> with raycasts disabled.
	/// </summary>
	public static Image CreateLine(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color) {
		GameObject go = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image));
		RectTransform rect = go.GetComponent<RectTransform>();
		rect.anchorMin = anchor;
		rect.anchorMax = anchor;
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.anchoredPosition = pos;
		rect.sizeDelta = size;

		Image img = go.GetComponent<Image>();
		img.color = color;
		img.raycastTarget = false;
		return img;
	}

	private static GameObject CreateInlineMetricContainer(Transform parent, string name, float rowHeight) {
		GameObject item = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
		item.GetComponent<RectTransform>().sizeDelta = new Vector2(42f, rowHeight);
		LayoutElement itemLe = item.GetComponent<LayoutElement>();
		itemLe.minHeight = rowHeight;
		itemLe.preferredHeight = rowHeight;
		itemLe.flexibleWidth = 0f;

		HorizontalLayoutGroup hlg = item.GetComponent<HorizontalLayoutGroup>();
		hlg.spacing = 5f;
		hlg.childControlWidth = true;
		hlg.childControlHeight = false;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;
		hlg.childAlignment = TextAnchor.MiddleLeft;

		ContentSizeFitter csf = item.GetComponent<ContentSizeFitter>();
		csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
		return item;
	}

	private static void CreateIconSlot(
		Transform parent,
		out RectTransform slotRect,
		out LayoutElement slotLe,
		out Image iconImg
	) {
		GameObject slotGo = UiPrimitives.CreateChild(parent, "IconSlot", typeof(RectTransform), typeof(LayoutElement));
		slotRect = slotGo.GetComponent<RectTransform>();
		slotLe = slotGo.GetComponent<LayoutElement>();
		slotLe.flexibleWidth = 0f;

		GameObject iconGo = UiPrimitives.CreateChild(slotGo.transform, "Icon", typeof(RectTransform), typeof(Image));
		RectTransform iconRect = iconGo.GetComponent<RectTransform>();
		iconRect.anchorMin = new Vector2(0.5f, 0.5f);
		iconRect.anchorMax = new Vector2(0.5f, 0.5f);
		iconRect.pivot = new Vector2(0.5f, 0.5f);
		iconRect.anchoredPosition = Vector2.zero;
		iconImg = iconGo.GetComponent<Image>();
		iconImg.preserveAspect = true;
		iconImg.color = VisorHudBuilder.AmberPrimary;
		iconImg.raycastTarget = false;
	}

	private static void CreatePipsContainer(
		Transform parent,
		float pipWidth,
		float pipHeight,
		out GameObject pipsGo,
		out Image[] pips
	) {
		int count = VisorHudBuilder.InlinePipCount;
		float pipsWidth = count * pipWidth + (count - 1) * 2f;
		pipsGo = UiPrimitives.CreateChild(
			parent, "Pips", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		pipsGo.GetComponent<RectTransform>().sizeDelta = new Vector2(pipsWidth, pipHeight);
		LayoutElement pipsLe = pipsGo.GetComponent<LayoutElement>();
		pipsLe.minWidth = pipsWidth;
		pipsLe.preferredWidth = pipsWidth;
		pipsLe.flexibleWidth = 0f;
		pipsLe.minHeight = pipHeight;
		pipsLe.preferredHeight = pipHeight;

		HorizontalLayoutGroup pipsLayout = pipsGo.GetComponent<HorizontalLayoutGroup>();
		pipsLayout.spacing = 2f;
		pipsLayout.childControlWidth = true;
		pipsLayout.childControlHeight = true;
		pipsLayout.childForceExpandWidth = true;
		pipsLayout.childForceExpandHeight = true;
		pipsLayout.childAlignment = TextAnchor.MiddleLeft;

		pips = new Image[count];
		for (int i = 0; i < count; i++) {
			GameObject pip = UiPrimitives.CreateChild(pipsGo.transform, $"Pip_{i}", typeof(RectTransform), typeof(Image));
			Image pipImg = pip.GetComponent<Image>();
			pipImg.color = VisorHudBuilder.AmberUnlit;
			pipImg.raycastTarget = false;
			pips[i] = pipImg;
		}
	}

	private static TextMeshProUGUI CreateMetricValueLabel(Transform parent, float rowHeight, float valueFontSize) {
		TextMeshProUGUI valueLbl = CreateVisorText(
			parent, "Value", string.Empty, valueFontSize, VisorHudBuilder.AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		valueLbl.rectTransform.sizeDelta = new Vector2(46f, rowHeight);
		ContentSizeFitter valCsf = valueLbl.gameObject.AddComponent<ContentSizeFitter>();
		valCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		valCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
		valueLbl.gameObject.SetActive(false);
		return valueLbl;
	}

	private static void ConfigureHeaderBlockLayout(GameObject hdrBlock, float ruleWidth) {
		LayoutElement blockLe = hdrBlock.GetComponent<LayoutElement>();
		if (ruleWidth > 0f) {
			blockLe.minWidth = ruleWidth;
			blockLe.preferredWidth = ruleWidth;
			blockLe.flexibleWidth = 0f;
		} else {
			blockLe.flexibleWidth = 1f;
		}
		blockLe.minHeight = 17.5f;
		blockLe.preferredHeight = 17.5f;

		VerticalLayoutGroup hdrVlg = hdrBlock.GetComponent<VerticalLayoutGroup>();
		hdrVlg.spacing = 0f;
		hdrVlg.padding = new RectOffset(0, 0, 1, 0);
		hdrVlg.childControlWidth = true;
		hdrVlg.childControlHeight = true;
		hdrVlg.childForceExpandWidth = true;
		hdrVlg.childForceExpandHeight = false;
		hdrVlg.childAlignment = TextAnchor.LowerLeft;
	}

	private static Image CreateHeaderRule(Transform parent, float ruleWidth) {
		GameObject ruleGo = UiPrimitives.CreateChild(parent, "Rule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		LayoutElement ruleLe = ruleGo.GetComponent<LayoutElement>();
		if (ruleWidth > 0f) {
			ruleLe.minWidth = ruleWidth;
			ruleLe.preferredWidth = ruleWidth;
			ruleLe.flexibleWidth = 0f;
			ruleLe.minHeight = 1.5f;
			ruleLe.preferredHeight = 1.5f;
		} else {
			UiPrimitives.SetFixedHeight(ruleLe, 1.5f, flexibleWidth: 1f);
		}
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = VisorHudBuilder.AmberDim;
		ruleImg.raycastTarget = false;
		return ruleImg;
	}
}
