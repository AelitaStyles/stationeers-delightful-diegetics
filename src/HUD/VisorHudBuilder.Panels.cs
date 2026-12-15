// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Visor HUD panel, card, and readout construction partial for <see cref="VisorHudBuilder"/>.
/// </summary>
internal static partial class VisorHudBuilder {
	/// <summary>
	/// Draws subtle hairline L-brackets at the four visor corners, angled inward along the visor dome.
	/// </summary>
	private static void BuildCornerBrackets(RectTransform root, HudElements ui) {
		const float margin = 24f;
		const float len = 18f;
		const float thick = 1.5f;

		GameObject container = UiPrimitives.CreateChild(root, "CornerBrackets", typeof(RectTransform), typeof(CanvasGroup));
		UiPrimitives.StretchFull(container.GetComponent<RectTransform>());
		ui.CornersGroup = container.GetComponent<CanvasGroup>();

		ui.CornerTL = AddCornerL(container.transform, new Vector2(0f, 1f), new Vector2(margin, -margin), 1f, -1f, len, thick, new Vector3(-6f, -16f, 0f));
		ui.CornerTR = AddCornerL(container.transform, new Vector2(1f, 1f), new Vector2(-margin, -margin), -1f, -1f, len, thick, new Vector3(-6f, 16f, 0f));
		ui.CornerBL = AddCornerL(container.transform, new Vector2(0f, 0f), new Vector2(margin, margin), 1f, 1f, len, thick, new Vector3(7f, -16f, 0f));
		ui.CornerBR = AddCornerL(container.transform, new Vector2(1f, 0f), new Vector2(-margin, margin), -1f, 1f, len, thick, new Vector3(7f, 16f, 0f));
	}

	/// <summary>
	/// Creates a single angled L-shaped corner bracket positioned closer along <c>-Z</c> to follow the visor curve.
	/// </summary>
	private static RectTransform AddCornerL(
		Transform parent,
		Vector2 anchor,
		Vector2 pos,
		float dirX,
		float dirY,
		float len,
		float thick,
		Vector3 curveEuler
	) {
		GameObject group = UiPrimitives.CreateChild(parent, "CornerBracket", typeof(RectTransform));
		RectTransform rect = group.GetComponent<RectTransform>();
		rect.anchorMin = anchor;
		rect.anchorMax = anchor;
		rect.pivot = anchor;
		rect.anchoredPosition = pos;
		rect.sizeDelta = Vector2.zero;
		ApplyVisorCurve(rect, curveEuler, zPullForward: 38f);

		CreateLine(group.transform, "CornerH", anchor, new Vector2(dirX * len * 0.5f, 0f), new Vector2(len, thick), AmberDim);
		CreateLine(group.transform, "CornerV", anchor, new Vector2(0f, dirY * len * 0.5f), new Vector2(thick, len), AmberDim);
		return rect;
	}

	/// <summary>
	/// Builds the top-centre sliding compass tape (24 markers at 15° intervals) and numeric heading readout,
	/// angled along the upper visor dome.
	/// </summary>
	private static void BuildCompass(RectTransform root, HudElements ui) {
		string[] cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

		GameObject box = UiPrimitives.CreateChild(root, "Compass", typeof(RectTransform), typeof(CanvasGroup));
		ui.CompassGroup = box.GetComponent<CanvasGroup>();
		RectTransform rect = box.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0.5f, 1f);
		rect.anchorMax = new Vector2(0.5f, 1f);
		rect.pivot = new Vector2(0.5f, 1f);
		rect.anchoredPosition = new Vector2(0f, -18f);
		rect.sizeDelta = new Vector2(CompassTapeHalfWidth * 2f + 20f, 48f);
		ApplyVisorCurve(rect, new Vector3(-8f, 0f, 0f), zPullForward: 16f);
		ui.CompassRect = rect;

		CreateLine(box.transform, "CompassRule", new Vector2(0.5f, 1f), new Vector2(0f, -19f), new Vector2(CompassTapeHalfWidth * 2f, 1.5f), AmberDim);
		CreateLine(box.transform, "CompassCaret", new Vector2(0.5f, 1f), new Vector2(0f, -21.5f), new Vector2(2f, 4.5f), AmberPrimary);

		GameObject viewport = UiPrimitives.CreateChild(box.transform, "TapeViewport", typeof(RectTransform), typeof(RectMask2D));
		RectTransform vpRect = viewport.GetComponent<RectTransform>();
		vpRect.anchorMin = new Vector2(0.5f, 1f);
		vpRect.anchorMax = new Vector2(0.5f, 1f);
		vpRect.pivot = new Vector2(0.5f, 1f);
		vpRect.anchoredPosition = Vector2.zero;
		vpRect.sizeDelta = new Vector2(CompassTapeHalfWidth * 2f, 18f);

		for (int i = 0; i < CompassMarkerCount; i++) {
			float deg = i * (360f / CompassMarkerCount);
			bool isCardinal = i % 3 == 0;
			if (isCardinal) {
				string labelText = cardinals[i / 3];
				bool isMajor = (i % 6) == 0;
				Color baseCol = isMajor ? AmberPrimary : AmberSecondary;
				TextMeshProUGUI lbl = CreateVisorText(viewport.transform, $"Dir_{labelText}", labelText, isMajor ? FontSecondary : FontHeader, baseCol, FontStyles.Bold, TextAlignmentOptions.Center);
				RectTransform mr = lbl.rectTransform;
				mr.anchorMin = new Vector2(0.5f, 0.5f);
				mr.anchorMax = new Vector2(0.5f, 0.5f);
				mr.pivot = new Vector2(0.5f, 0.5f);
				mr.sizeDelta = new Vector2(30f, 18f);
				ui.CompassMarkers.Add(new CompassMarkerSlot {
					Degrees = deg,
					Rect = mr,
					Graphic = lbl,
					BaseColor = baseCol
				});
			} else {
				Image tick = CreateLine(viewport.transform, $"Tick_{i}", new Vector2(0.5f, 0.5f), new Vector2(0f, -3.5f), new Vector2(1.5f, 5f), AmberDim);
				ui.CompassMarkers.Add(new CompassMarkerSlot {
					Degrees = deg,
					Rect = tick.rectTransform,
					Graphic = tick,
					BaseColor = AmberDim
				});
			}
		}

		ui.CompassHeading = CreateVisorText(box.transform, "Heading", "000°", FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		ui.CompassHeading.characterSpacing = 1.5f;
		RectTransform headRect = ui.CompassHeading.rectTransform;
		headRect.anchorMin = new Vector2(0.5f, 1f);
		headRect.anchorMax = new Vector2(0.5f, 1f);
		headRect.pivot = new Vector2(0.5f, 1f);
		headRect.anchoredPosition = new Vector2(0f, -26f);
		headRect.sizeDelta = new Vector2(88f, 20f);

		// Drop-down alert banner clipped directly at CompassRule (y = -20), sliding down to rest cleanly below the heading
		GameObject bannerVp = UiPrimitives.CreateChild(box.transform, "BannerViewport", typeof(RectTransform), typeof(RectMask2D));
		RectTransform bannerVpRect = bannerVp.GetComponent<RectTransform>();
		bannerVpRect.anchorMin = new Vector2(0.5f, 1f);
		bannerVpRect.anchorMax = new Vector2(0.5f, 1f);
		bannerVpRect.pivot = new Vector2(0.5f, 1f);
		bannerVpRect.anchoredPosition = new Vector2(0f, -20f);
		bannerVpRect.sizeDelta = new Vector2(340f, 56f);
		ui.CompassBannerRoot = bannerVp;
		// Keep numeric heading rendered in front as the banner glides down past it
		headRect.SetAsLastSibling();

		GameObject bannerContent = UiPrimitives.CreateChild(
			bannerVp.transform, "BannerContent", typeof(RectTransform), typeof(CanvasGroup), typeof(HorizontalLayoutGroup));
		RectTransform contentRect = bannerContent.GetComponent<RectTransform>();
		contentRect.anchorMin = new Vector2(0.5f, 0.5f);
		contentRect.anchorMax = new Vector2(0.5f, 0.5f);
		contentRect.pivot = new Vector2(0.5f, 0.5f);
		contentRect.anchoredPosition = new Vector2(0f, 40f);
		contentRect.sizeDelta = new Vector2(340f, 22f);
		ui.CompassBannerContent = contentRect;
		ui.CompassBannerGroup = bannerContent.GetComponent<CanvasGroup>();
		ui.CompassBannerGroup.alpha = 0f;

		HorizontalLayoutGroup bannerHlg = bannerContent.GetComponent<HorizontalLayoutGroup>();
		bannerHlg.spacing = 10f;
		bannerHlg.childControlWidth = true;
		bannerHlg.childControlHeight = false;
		bannerHlg.childForceExpandWidth = false;
		bannerHlg.childForceExpandHeight = false;
		bannerHlg.childAlignment = TextAnchor.MiddleCenter;

		GameObject leftStripeGo = UiPrimitives.CreateChild(bannerContent.transform, "HazardLeft", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
		RectTransform lsRect = leftStripeGo.GetComponent<RectTransform>();
		lsRect.sizeDelta = new Vector2(62f, 11f);
		lsRect.pivot = new Vector2(1f, 0.5f);
		LayoutElement lsLe = leftStripeGo.GetComponent<LayoutElement>();
		lsLe.minWidth = 62f;
		lsLe.preferredWidth = 62f;
		lsLe.flexibleWidth = 0f;
		lsLe.minHeight = 11f;
		lsLe.preferredHeight = 11f;
		RawImage lsImg = leftStripeGo.GetComponent<RawImage>();
		lsImg.texture = VisorIconSprites.HazardLeft;
		lsImg.uvRect = new Rect(0f, 0f, 5.5f, 1f);
		lsImg.color = AmberPrimary;
		lsImg.raycastTarget = false;
		HorizontalEdgeFadeEffect lsFade = leftStripeGo.AddComponent<HorizontalEdgeFadeEffect>();
		lsFade.FadeLeftEdge = true;
		ui.CompassStripeLeftRect = lsRect;
		ui.CompassStripeLeft = lsImg;

		TextMeshProUGUI bannerLbl = CreateVisorText(bannerContent.transform, "BannerLabel", string.Empty, FontSecondary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		bannerLbl.characterSpacing = 2.0f;
		bannerLbl.rectTransform.sizeDelta = new Vector2(130f, 20f);
		ContentSizeFitter lblCsf = bannerLbl.gameObject.AddComponent<ContentSizeFitter>();
		lblCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		lblCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
		ui.CompassBannerLabel = bannerLbl;

		GameObject rightStripeGo = UiPrimitives.CreateChild(bannerContent.transform, "HazardRight", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
		RectTransform rsRect = rightStripeGo.GetComponent<RectTransform>();
		rsRect.sizeDelta = new Vector2(62f, 11f);
		rsRect.pivot = new Vector2(0f, 0.5f);
		LayoutElement rsLe = rightStripeGo.GetComponent<LayoutElement>();
		rsLe.minWidth = 62f;
		rsLe.preferredWidth = 62f;
		rsLe.flexibleWidth = 0f;
		rsLe.minHeight = 11f;
		rsLe.preferredHeight = 11f;
		RawImage rsImg = rightStripeGo.GetComponent<RawImage>();
		rsImg.texture = VisorIconSprites.HazardRight;
		rsImg.uvRect = new Rect(0f, 0f, 5.5f, 1f);
		rsImg.color = AmberPrimary;
		rsImg.raycastTarget = false;
		HorizontalEdgeFadeEffect rsFade = rightStripeGo.AddComponent<HorizontalEdgeFadeEffect>();
		rsFade.FadeLeftEdge = false;
		ui.CompassStripeRightRect = rsRect;
		ui.CompassStripeRight = rsImg;

		bannerVp.SetActive(false);
	}

	/// <summary>
	/// Builds the top-left contextual visor <c>COMMS</c> feed (hidden when idle), angled inward along the
	/// left visor dome symmetrically opposite the top-right warnings strip.
	/// </summary>
	private static void BuildCommsPanel(RectTransform root, HudElements ui) {
		GameObject container = UiPrimitives.CreateChild(
			root, "Comms", typeof(RectTransform), typeof(CanvasGroup), typeof(VerticalLayoutGroup));
		RectTransform rect = container.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0f, 1f);
		rect.anchorMax = new Vector2(0f, 1f);
		rect.pivot = new Vector2(0f, 1f);
		rect.anchoredPosition = new Vector2(38f, -38f);
		rect.sizeDelta = new Vector2(CommsPanelWidth, 168f);
		ApplyVisorCurve(rect, new Vector3(-5f, -16f, 0f), zPullForward: 32f);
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

		// Header row: COMMS on left, optional Player Communications VOX mode on right
		GameObject hdrRow = UiPrimitives.CreateChild(
			container.transform, "CommsHeader", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(hdrRow.GetComponent<LayoutElement>(), 14f);
		HorizontalLayoutGroup hdrHlg = hdrRow.GetComponent<HorizontalLayoutGroup>();
		hdrHlg.spacing = 6f;
		hdrHlg.childControlWidth = true;
		hdrHlg.childControlHeight = true;
		hdrHlg.childForceExpandWidth = true;
		hdrHlg.childForceExpandHeight = true;

		TextMeshProUGUI title = CreateVisorText(hdrRow.transform, "Title", "COMMS", FontHeader, AmberHeader, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		title.characterSpacing = 1.6f;

		TextMeshProUGUI vox = CreateVisorText(hdrRow.transform, "VoxMode", string.Empty, FontSubUnit, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		vox.characterSpacing = 1.1f;
		ui.CommsVoiceLabel = vox;

		// 1px amber hairline rule
		GameObject ruleGo = UiPrimitives.CreateChild(container.transform, "CommsRule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(ruleGo.GetComponent<LayoutElement>(), 1f);
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = AmberDim;
		ruleImg.raycastTarget = false;

		for (int i = 0; i < MaxCommsMessages; i++) {
			GameObject row = UiPrimitives.CreateChild(
				container.transform, $"CommsMsg_{i}",
				typeof(RectTransform), typeof(CanvasGroup), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
			HorizontalLayoutGroup rowHlg = row.GetComponent<HorizontalLayoutGroup>();
			rowHlg.spacing = 6f;
			rowHlg.padding = new RectOffset(0, 0, 1, 1);
			rowHlg.childControlWidth = true;
			rowHlg.childControlHeight = true;
			rowHlg.childForceExpandWidth = false;
			rowHlg.childForceExpandHeight = false;
			rowHlg.childAlignment = TextAnchor.UpperLeft;

			GameObject pipGo = UiPrimitives.CreateChild(row.transform, "Pip", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
			LayoutElement pipLe = pipGo.GetComponent<LayoutElement>();
			UiPrimitives.SetFixedSize(pipLe, 2.5f, 13f);
			Image pip = pipGo.GetComponent<Image>();
			pip.color = AmberPrimary;
			pip.raycastTarget = false;

			TextMeshProUGUI msgTxt = CreateVisorText(row.transform, "Text", string.Empty, 11.5f, AmberPrimary, FontStyles.Normal, TextAlignmentOptions.TopLeft);
			msgTxt.enableWordWrapping = true;
			msgTxt.overflowMode = TextOverflowModes.Truncate;
			LayoutElement txtLe = msgTxt.gameObject.AddComponent<LayoutElement>();
			txtLe.flexibleWidth = 1f;
			txtLe.preferredWidth = CommsPanelWidth - 10f;

			row.SetActive(false);
			ui.CommsSlots.Add(new CommsMessageSlot {
				Root = row,
				Group = row.GetComponent<CanvasGroup>(),
				Pip = pip,
				Text = msgTxt
			});
		}

		// Live inline chat compose row (shown only while typing via InlineCommsInputController)
		GameObject composeRow = UiPrimitives.CreateChild(
			container.transform, "CommsCompose",
			typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		HorizontalLayoutGroup compHlg = composeRow.GetComponent<HorizontalLayoutGroup>();
		compHlg.spacing = 6f;
		compHlg.padding = new RectOffset(0, 0, 2, 1);
		compHlg.childControlWidth = true;
		compHlg.childControlHeight = true;
		compHlg.childForceExpandWidth = false;
		compHlg.childForceExpandHeight = false;
		compHlg.childAlignment = TextAnchor.UpperLeft;

		GameObject compPipGo = UiPrimitives.CreateChild(composeRow.transform, "Pip", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(compPipGo.GetComponent<LayoutElement>(), 2.5f, 13f);
		Image compPip = compPipGo.GetComponent<Image>();
		compPip.color = AmberPrimary;
		compPip.raycastTarget = false;

		TextMeshProUGUI compTxt = CreateVisorText(composeRow.transform, "ComposeText", string.Empty, 11.5f, AmberPrimary, FontStyles.Normal, TextAlignmentOptions.TopLeft);
		compTxt.enableWordWrapping = true;
		compTxt.overflowMode = TextOverflowModes.Truncate;
		LayoutElement compTxtLe = compTxt.gameObject.AddComponent<LayoutElement>();
		compTxtLe.flexibleWidth = 1f;
		compTxtLe.preferredWidth = CommsPanelWidth - 10f;

		composeRow.SetActive(false);
		ui.CommsComposeRoot = composeRow;
		ui.CommsComposeText = compTxt;

		container.SetActive(false);
	}

	/// <summary>
	/// Builds the top-right contextual warning badge stack (hidden when nominal), angled inward along the right visor curve.
	/// Each badge slides in as a solid coloured bar before retracting into a compact right-edge pip.
	/// </summary>
	private static void BuildWarningsStrip(RectTransform root, HudElements ui) {
		GameObject container = UiPrimitives.CreateChild(
			root, "Warnings", typeof(RectTransform), typeof(VerticalLayoutGroup));
		RectTransform rect = container.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(1f, 1f);
		rect.anchorMax = new Vector2(1f, 1f);
		rect.pivot = new Vector2(1f, 1f);
		rect.anchoredPosition = new Vector2(-38f, -38f);
		rect.sizeDelta = new Vector2(WarningRowWidth, 170f);
		ApplyVisorCurve(rect, new Vector3(-5f, 16f, 0f), zPullForward: 32f);
		ui.WarningsRect = rect;

		VerticalLayoutGroup layout = container.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperRight;

		ui.WarningsContainer = container;

		for (int i = 0; i < MaxWarningBadges; i++) {
			GameObject row = UiPrimitives.CreateChild(
				container.transform, $"Warn_{i}",
				typeof(RectTransform), typeof(RectMask2D), typeof(CanvasGroup), typeof(LayoutElement));
			UiPrimitives.SetFixedHeight(row.GetComponent<LayoutElement>(), WarningRowHeight);

			GameObject content = UiPrimitives.CreateChild(row.transform, "Content", typeof(RectTransform));
			RectTransform contentRect = content.GetComponent<RectTransform>();
			contentRect.anchorMin = new Vector2(0.5f, 0.5f);
			contentRect.anchorMax = new Vector2(0.5f, 0.5f);
			contentRect.pivot = new Vector2(0.5f, 0.5f);
			contentRect.anchoredPosition = Vector2.zero;
			contentRect.sizeDelta = new Vector2(WarningRowWidth, WarningRowHeight);

			// Solid notification bar anchored to the right edge; smoothly shrinks into a 3x14 pip.
			GameObject barGo = UiPrimitives.CreateChild(content.transform, "Bar", typeof(RectTransform), typeof(Image));
			RectTransform barRect = barGo.GetComponent<RectTransform>();
			barRect.anchorMin = new Vector2(1f, 0.5f);
			barRect.anchorMax = new Vector2(1f, 0.5f);
			barRect.pivot = new Vector2(1f, 0.5f);
			barRect.anchoredPosition = Vector2.zero;
			barRect.sizeDelta = new Vector2(WarningPipWidth, WarningPipHeight);
			Image bar = barGo.GetComponent<Image>();
			bar.color = WarningOrange;
			bar.raycastTarget = false;

			TextMeshProUGUI label = CreateVisorText(content.transform, "Text", string.Empty, FontSecondary, WarningOrange, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
			label.characterSpacing = 1.2f;
			UiPrimitives.StretchFull(label.rectTransform, new Vector2(8f, 0f), new Vector2(-11f, 0f));

			row.SetActive(false);
			ui.WarningBadges.Add(new WarningBadgeSlot {
				Root = row,
				ContentRect = contentRect,
				Group = row.GetComponent<CanvasGroup>(),
				BarRect = barRect,
				AccentBar = bar,
				Label = label
			});
		}
	}
}
