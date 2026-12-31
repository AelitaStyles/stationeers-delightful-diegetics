// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Constructs the top-left comms feed and top-right warning badge strip for <see cref="VisorHudBuilder"/>.
/// </summary>
internal static class VisorHudPanelBuilder {
	/// <summary>
	/// Builds the top-left contextual visor <c>COMMS</c> feed (hidden when idle), angled inward along the
	/// left visor dome symmetrically opposite the top-right warnings strip.
	/// </summary>
	public static void BuildCommsPanel(RectTransform root, VisorHudBuilder.HudElements ui) {
		GameObject container = UiPrimitives.CreateChild(
			root, "Comms", typeof(RectTransform), typeof(CanvasGroup), typeof(VerticalLayoutGroup));
		RectTransform rect = container.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0f, 1f);
		rect.anchorMax = new Vector2(0f, 1f);
		rect.pivot = new Vector2(0f, 1f);
		rect.anchoredPosition = new Vector2(38f, -38f);
		rect.sizeDelta = new Vector2(VisorHudBuilder.CommsPanelWidth, 168f);
		VisorHudUiPrimitives.ApplyVisorCurve(rect, new Vector3(-5f, -16f, 0f), zPullForward: 32f);
		ui.CommsRect = rect;
		ui.CommsContainer = container;
		ui.CommsGroup = container.GetComponent<CanvasGroup>();
		ui.CommsGroup.alpha = 0f;

		VerticalLayoutGroup layout = container.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperLeft;

		BuildCommsHeader(container.transform, ui);
		BuildCommsMessageSlots(container.transform, ui);
		BuildCommsComposeRow(container.transform, ui);

		container.SetActive(false);
	}

	/// <summary>
	/// Builds the top-right contextual warning badge stack (hidden when nominal), angled inward along the right visor curve.
	/// </summary>
	public static void BuildWarningsStrip(RectTransform root, VisorHudBuilder.HudElements ui) {
		GameObject container = UiPrimitives.CreateChild(
			root, "Warnings", typeof(RectTransform), typeof(VerticalLayoutGroup));
		RectTransform rect = container.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(1f, 1f);
		rect.anchorMax = new Vector2(1f, 1f);
		rect.pivot = new Vector2(1f, 1f);
		rect.anchoredPosition = new Vector2(-38f, -38f);
		rect.sizeDelta = new Vector2(VisorHudBuilder.WarningRowWidth, 170f);
		VisorHudUiPrimitives.ApplyVisorCurve(rect, new Vector3(-5f, 16f, 0f), zPullForward: 32f);
		ui.WarningsRect = rect;

		VerticalLayoutGroup layout = container.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperRight;

		ui.WarningsContainer = container;

		for (int i = 0; i < VisorHudBuilder.MaxWarningBadges; i++) {
			ui.WarningBadges.Add(CreateWarningBadgeSlot(container.transform, i));
		}
	}

	private static void BuildCommsHeader(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject hdrRow = UiPrimitives.CreateChild(
			parent, "CommsHeader", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(hdrRow.GetComponent<LayoutElement>(), 14f);
		HorizontalLayoutGroup hdrHlg = hdrRow.GetComponent<HorizontalLayoutGroup>();
		hdrHlg.spacing = 6f;
		hdrHlg.childControlWidth = true;
		hdrHlg.childControlHeight = true;
		hdrHlg.childForceExpandWidth = true;
		hdrHlg.childForceExpandHeight = true;

		TextMeshProUGUI title = VisorHudUiPrimitives.CreateVisorText(hdrRow.transform, "Title", "COMMS", VisorHudBuilder.FontHeader, VisorHudBuilder.AmberHeader, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		title.characterSpacing = 1.6f;

		TextMeshProUGUI vox = VisorHudUiPrimitives.CreateVisorText(hdrRow.transform, "VoxMode", string.Empty, VisorHudBuilder.FontSubUnit, VisorHudBuilder.AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		vox.characterSpacing = 1.1f;
		ui.CommsVoiceLabel = vox;

		GameObject ruleGo = UiPrimitives.CreateChild(parent, "CommsRule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(ruleGo.GetComponent<LayoutElement>(), 1f);
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = VisorHudBuilder.AmberDim;
		ruleImg.raycastTarget = false;
	}

	private static void BuildCommsMessageSlots(Transform parent, VisorHudBuilder.HudElements ui) {
		for (int i = 0; i < VisorHudBuilder.MaxCommsMessages; i++) {
			GameObject row = CreateCommsRow(parent, $"CommsMsg_{i}", topPad: 1, includeCanvasGroup: true, out Image pip, out TextMeshProUGUI msgTxt);
			row.SetActive(false);
			ui.CommsSlots.Add(new VisorHudBuilder.CommsMessageSlot {
				Root = row,
				Group = row.GetComponent<CanvasGroup>(),
				Pip = pip,
				Text = msgTxt
			});
		}
	}

	private static void BuildCommsComposeRow(Transform parent, VisorHudBuilder.HudElements ui) {
		GameObject composeRow = CreateCommsRow(parent, "CommsCompose", topPad: 2, includeCanvasGroup: false, out _, out TextMeshProUGUI compTxt);
		composeRow.SetActive(false);
		ui.CommsComposeRoot = composeRow;
		ui.CommsComposeText = compTxt;
	}

	private static GameObject CreateCommsRow(
		Transform parent,
		string name,
		int topPad,
		bool includeCanvasGroup,
		out Image pip,
		out TextMeshProUGUI text
	) {
		GameObject row = includeCanvasGroup
			? UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(CanvasGroup), typeof(HorizontalLayoutGroup), typeof(LayoutElement))
			: UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));

		HorizontalLayoutGroup rowHlg = row.GetComponent<HorizontalLayoutGroup>();
		rowHlg.spacing = 6f;
		rowHlg.padding = new RectOffset(0, 0, topPad, 1);
		rowHlg.childControlWidth = true;
		rowHlg.childControlHeight = true;
		rowHlg.childForceExpandWidth = false;
		rowHlg.childForceExpandHeight = false;
		rowHlg.childAlignment = TextAnchor.UpperLeft;

		GameObject pipGo = UiPrimitives.CreateChild(row.transform, "Pip", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(pipGo.GetComponent<LayoutElement>(), 2.5f, 13f);
		pip = pipGo.GetComponent<Image>();
		pip.color = VisorHudBuilder.AmberPrimary;
		pip.raycastTarget = false;

		text = VisorHudUiPrimitives.CreateVisorText(row.transform, "Text", string.Empty, 11.5f, VisorHudBuilder.AmberPrimary, FontStyles.Normal, TextAlignmentOptions.TopLeft);
		text.enableWordWrapping = true;
		text.overflowMode = TextOverflowModes.Truncate;
		LayoutElement txtLe = text.gameObject.AddComponent<LayoutElement>();
		txtLe.flexibleWidth = 1f;
		txtLe.preferredWidth = VisorHudBuilder.CommsPanelWidth - 10f;
		return row;
	}

	private static VisorHudBuilder.WarningBadgeSlot CreateWarningBadgeSlot(Transform parent, int index) {
		GameObject row = UiPrimitives.CreateChild(
			parent, $"Warn_{index}",
			typeof(RectTransform), typeof(RectMask2D), typeof(CanvasGroup), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(row.GetComponent<LayoutElement>(), VisorHudBuilder.WarningRowHeight);

		GameObject content = UiPrimitives.CreateChild(row.transform, "Content", typeof(RectTransform));
		RectTransform contentRect = content.GetComponent<RectTransform>();
		contentRect.anchorMin = new Vector2(0.5f, 0.5f);
		contentRect.anchorMax = new Vector2(0.5f, 0.5f);
		contentRect.pivot = new Vector2(0.5f, 0.5f);
		contentRect.anchoredPosition = Vector2.zero;
		contentRect.sizeDelta = new Vector2(VisorHudBuilder.WarningRowWidth, VisorHudBuilder.WarningRowHeight);

		// Solid notification bar anchored to the right edge; smoothly shrinks into a 3x14 pip.
		GameObject barGo = UiPrimitives.CreateChild(content.transform, "Bar", typeof(RectTransform), typeof(Image));
		RectTransform barRect = barGo.GetComponent<RectTransform>();
		barRect.anchorMin = new Vector2(1f, 0.5f);
		barRect.anchorMax = new Vector2(1f, 0.5f);
		barRect.pivot = new Vector2(1f, 0.5f);
		barRect.anchoredPosition = Vector2.zero;
		barRect.sizeDelta = new Vector2(VisorHudBuilder.WarningPipWidth, VisorHudBuilder.WarningPipHeight);
		Image bar = barGo.GetComponent<Image>();
		bar.color = VisorHudBuilder.WarningOrange;
		bar.raycastTarget = false;

		TextMeshProUGUI label = VisorHudUiPrimitives.CreateVisorText(content.transform, "Text", string.Empty, VisorHudBuilder.FontSecondary, VisorHudBuilder.WarningOrange, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		label.characterSpacing = 1.2f;
		UiPrimitives.StretchFull(label.rectTransform, new Vector2(8f, 0f), new Vector2(-11f, 0f));

		row.SetActive(false);
		return new VisorHudBuilder.WarningBadgeSlot {
			Root = row,
			ContentRect = contentRect,
			Group = row.GetComponent<CanvasGroup>(),
			BarRect = barRect,
			AccentBar = bar,
			Label = label
		};
	}
}
