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
		ui.CompassHeadingRect = headRect;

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

		// Crisp 1px amber hairline rule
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

		container.SetActive(false);
	}

	/// <summary>
	/// Builds the centre-upper cold-boot POST readout shown strictly when a worn suit or Droid
	/// transitions from unpowered to powered (hidden at all other times).
	/// </summary>
	private static void BuildColdBootOverlay(RectTransform root, HudElements ui) {
		const float panelWidth = 252f;

		GameObject container = UiPrimitives.CreateChild(
			root, "ColdBootPost", typeof(RectTransform), typeof(CanvasGroup), typeof(VerticalLayoutGroup));
		RectTransform rect = container.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0.5f, 0.5f);
		rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.anchoredPosition = new Vector2(0f, 68f);
		rect.sizeDelta = new Vector2(panelWidth, 94f);
		ui.ColdBootRoot = container;
		ui.ColdBootGroup = container.GetComponent<CanvasGroup>();
		ui.ColdBootGroup.alpha = 0f;

		VerticalLayoutGroup layout = container.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperCenter;

		TextMeshProUGUI title = CreateVisorText(container.transform, "Title", "EVA-OS // COLD BOOT", FontHeader, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		title.characterSpacing = 1.8f;
		UiPrimitives.SetFixedHeight(title.gameObject.AddComponent<LayoutElement>(), 14f);
		ui.ColdBootTitle = title;

		// Expanding ignition hairline
		GameObject ruleGo = UiPrimitives.CreateChild(container.transform, "Rule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(ruleGo.GetComponent<LayoutElement>(), 1.5f);
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = AmberPrimary;
		ruleImg.raycastTarget = false;
		ui.ColdBootRuleRect = ruleGo.GetComponent<RectTransform>();

		TextMeshProUGUI body = CreateVisorText(container.transform, "Body", string.Empty, 11.5f, AmberSecondary, FontStyles.Normal, TextAlignmentOptions.TopLeft);
		body.characterSpacing = 0.6f;
		body.lineSpacing = 3f;
		UiPrimitives.SetFixedHeight(body.gameObject.AddComponent<LayoutElement>(), 58f);
		ui.ColdBootBody = body;

		// Slim 2px phosphor progress bar
		GameObject trackGo = UiPrimitives.CreateChild(container.transform, "BarTrack", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(trackGo.GetComponent<LayoutElement>(), 2f);
		Image trackImg = trackGo.GetComponent<Image>();
		trackImg.color = AmberUnlit;
		trackImg.raycastTarget = false;

		GameObject fillGo = UiPrimitives.CreateChild(trackGo.transform, "BarFill", typeof(RectTransform), typeof(Image));
		RectTransform fillRect = fillGo.GetComponent<RectTransform>();
		fillRect.anchorMin = new Vector2(0f, 0f);
		fillRect.anchorMax = new Vector2(0f, 1f);
		fillRect.pivot = new Vector2(0f, 0.5f);
		fillRect.anchoredPosition = Vector2.zero;
		fillRect.sizeDelta = new Vector2(0f, 0f);
		Image fillImg = fillGo.GetComponent<Image>();
		fillImg.color = AmberPrimary;
		fillImg.raycastTarget = false;
		ui.ColdBootBarFill = fillRect;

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

	/// <summary>
	/// Builds the bottom-left telemetry column containing the Biometrics and Suit blocks, angled along the lower-left visor curve.
	/// </summary>
	private static void BuildBottomLeftTelemetry(RectTransform root, HudElements ui) {
		GameObject col = UiPrimitives.CreateChild(root, "BottomLeft", typeof(RectTransform), typeof(VerticalLayoutGroup));
		RectTransform rect = col.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(0f, 0f);
		rect.pivot = new Vector2(0f, 0f);
		rect.anchoredPosition = new Vector2(38f, 34f);
		rect.sizeDelta = new Vector2(LeftPanelWidth, 162f);
		ApplyVisorCurve(rect, new Vector3(7f, -16f, 0f), zPullForward: 36f);
		ui.BottomLeftRect = rect;

		VerticalLayoutGroup layout = col.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 12f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerLeft;

		// Personal Biometrics: full-width 248 px row (ECG + BPM/status badge + stacked Food/Water pips flush-right)
		GameObject bioGroup = CreateTelemetryBlock(col.transform, "Biometrics", "BIOMETRICS", out TextMeshProUGUI bioHeader, ruleWidth: LeftPanelWidth);
		ui.BiometricsGroup = bioGroup;
		ui.BiometricsHeader = bioHeader;
		ui.BiometricsCanvasGroup = bioGroup.AddComponent<CanvasGroup>();

		BuildBiometricsRow(bioGroup.transform, ui);
		bioGroup.SetActive(false);

		// Suit Hardware: full-width 248 px rows (Row 1: primary kPa + °C + Coolant/Filter; Row 2: Battery, Air, Waste justified)
		GameObject suitGroup = CreateTelemetryBlock(col.transform, "Suit", "SUIT", out _, ruleWidth: LeftPanelWidth);
		ui.SuitGroup = suitGroup;
		ui.SuitCanvasGroup = suitGroup.AddComponent<CanvasGroup>();

		GameObject atmosRow = CreateFullWidthStrip(suitGroup.transform, "SuitAtmosRow", LeftPanelWidth, 23f, 8f);
		ui.SuitPressure = CreateVisorText(atmosRow.transform, "SuitPressure", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		ui.SuitPressure.margin = new Vector4(0f, 0f, 8f, 0f);
		ui.SuitPressure.rectTransform.sizeDelta = new Vector2(78f, 23f);
		ContentSizeFitter pressCsf = ui.SuitPressure.gameObject.AddComponent<ContentSizeFitter>();
		pressCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		pressCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		ui.SuitTemp = CreateVisorText(atmosRow.transform, "SuitTemp", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		ui.SuitTemp.rectTransform.sizeDelta = new Vector2(52f, 23f);
		ContentSizeFitter tempCsf = ui.SuitTemp.gameObject.AddComponent<ContentSizeFitter>();
		tempCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		tempCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		AddFlexibleSpacer(atmosRow.transform);
		ui.CoolantItem = AddInlineMetric(atmosRow.transform, "Coolant", VisorIconSprites.Coolant, opticalHeight: 16.5f, pipHeight: 9f, rowHeight: 20f, valueFontSize: FontSecondary);
		ui.CoolantItem.Root.SetActive(false);
		ui.FilterItem = AddInlineMetric(atmosRow.transform, "Filter", VisorIconSprites.Filter, opticalHeight: 16.5f, pipHeight: 9f, rowHeight: 20f, valueFontSize: FontSecondary);
		ui.FilterItem.Root.SetActive(false);

		GameObject suitStrip = CreateFullWidthStrip(suitGroup.transform, "SuitStrip", LeftPanelWidth, 21f, 0f);
		ui.BatteryItem = AddInlineMetric(suitStrip.transform, "Battery", VisorIconSprites.Battery, opticalHeight: 15.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: FontSecondary);
		AddFlexibleSpacer(suitStrip.transform);
		ui.AirItem = AddInlineMetric(suitStrip.transform, "Air", VisorIconSprites.AirO2, opticalHeight: 15.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: FontSecondary);
		AddFlexibleSpacer(suitStrip.transform);
		ui.WasteItem = AddInlineMetric(suitStrip.transform, "Waste", VisorIconSprites.WasteCO2, opticalHeight: 16.5f, pipWidth: 4f, pipHeight: 10f, rowHeight: 20f, valueFontSize: FontSecondary);
		suitGroup.SetActive(false);
	}

	/// <summary>
	/// Builds the bottom-right external atmosphere readout block as a horizontal baseline mirror of <c>SUIT</c>,
	/// with the continuous solid status tab (<c>NOMINAL</c> / <c>EVA</c> / <c>DANGER</c>) flowing into the rule.
	/// </summary>
	private static void BuildBottomRightExternal(RectTransform root, HudElements ui) {
		GameObject col = UiPrimitives.CreateChild(root, "BottomRight", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(CanvasGroup));
		ui.ExternalGroup = col.GetComponent<CanvasGroup>();
		RectTransform rect = col.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(1f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(1f, 0f);
		rect.anchoredPosition = new Vector2(-38f, 34f);
		rect.sizeDelta = new Vector2(RightPanelWidth, 82f);
		ApplyVisorCurve(rect, new Vector3(7f, 16f, 0f), zPullForward: 36f);
		ui.BottomRightRect = rect;

		VerticalLayoutGroup layout = col.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4.5f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerRight;

		// Continuous header assembly: solid status tab on the left flowing seamlessly into the 1.5 px rule under EXTERIOR
		GameObject headerRow = CreateFullWidthStrip(col.transform, "ExtHeaderRow", RightPanelWidth, 17.5f, 0f);
		HorizontalLayoutGroup hdrHlg = headerRow.GetComponent<HorizontalLayoutGroup>();
		hdrHlg.childControlHeight = false;
		hdrHlg.childAlignment = TextAnchor.LowerLeft;

		// Solid tab whose bottom edge merges directly into the divider rule (level with SUIT's rule)
		GameObject pillGo = UiPrimitives.CreateChild(
			headerRow.transform, "StatusPill", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
		pillGo.GetComponent<RectTransform>().sizeDelta = new Vector2(62f, 17.5f);
		LayoutElement pillLe = pillGo.GetComponent<LayoutElement>();
		pillLe.minHeight = 17.5f;
		pillLe.preferredHeight = 17.5f;
		pillLe.flexibleWidth = 0f;

		HorizontalLayoutGroup pillHlg = pillGo.GetComponent<HorizontalLayoutGroup>();
		pillHlg.padding = new RectOffset(7, 7, 1, 1);
		pillHlg.childControlWidth = true;
		pillHlg.childControlHeight = true;
		pillHlg.childForceExpandWidth = false;
		pillHlg.childForceExpandHeight = false;
		pillHlg.childAlignment = TextAnchor.MiddleCenter;

		ContentSizeFitter pillCsf = pillGo.GetComponent<ContentSizeFitter>();
		pillCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		pillCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		Image pillBg = pillGo.GetComponent<Image>();
		pillBg.color = UiTheme.Rgb(255, 172, 52, 0.72f);
		pillBg.raycastTarget = false;
		ui.ExternalStatusBg = pillBg;

		TextMeshProUGUI pillLbl = CreateVisorText(pillGo.transform, "Label", "NOMINAL", FontSubUnit, DarkInk, FontStyles.Bold, TextAlignmentOptions.Center);
		pillLbl.characterSpacing = 1.2f;
		ui.ExternalStatusLabel = pillLbl;

		// Right-hand column: EXTERIOR baseline-matched to NOMINAL and flush-right with the rule (no trailing characterSpacing offset)
		GameObject rightCol = UiPrimitives.CreateChild(headerRow.transform, "ExtHeaderRight", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		rightCol.GetComponent<RectTransform>().sizeDelta = new Vector2(140f, 17.5f);
		LayoutElement rightColLe = rightCol.GetComponent<LayoutElement>();
		rightColLe.flexibleWidth = 1f;
		rightColLe.minHeight = 17.5f;
		rightColLe.preferredHeight = 17.5f;

		VerticalLayoutGroup rightVlg = rightCol.GetComponent<VerticalLayoutGroup>();
		rightVlg.spacing = 0f;
		rightVlg.padding = new RectOffset(0, 0, 1, 0);
		rightVlg.childControlWidth = true;
		rightVlg.childControlHeight = true;
		rightVlg.childForceExpandWidth = true;
		rightVlg.childForceExpandHeight = false;
		rightVlg.childAlignment = TextAnchor.LowerRight;

		TextMeshProUGUI extHeader = CreateVisorText(rightCol.transform, "Header", "EXTERIOR", FontHeader, AmberHeader, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		extHeader.characterSpacing = 2.2f;
		UiPrimitives.SetFixedHeight(extHeader.gameObject.AddComponent<LayoutElement>(), 15f, flexibleWidth: 1f);

		GameObject ruleGo = UiPrimitives.CreateChild(rightCol.transform, "Rule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(ruleGo.GetComponent<LayoutElement>(), 1.5f, flexibleWidth: 1f);
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = AmberDim;
		ruleImg.raycastTarget = false;
		ui.ExternalRuleLeft = ruleImg;

		// Row 1 (23 px, matching SuitAtmosRow): right-aligned Pressure + Temperature with clear 16 px separation
		GameObject extAtmosRow = CreateFullWidthStrip(col.transform, "ExtAtmosRow", RightPanelWidth, 23f, 16f);
		extAtmosRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
		AddFlexibleSpacer(extAtmosRow.transform);

		ui.ExternalPressure = CreateVisorText(extAtmosRow.transform, "ExtPressure", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		ui.ExternalPressure.rectTransform.sizeDelta = new Vector2(78f, 23f);
		ContentSizeFitter extPressCsf = ui.ExternalPressure.gameObject.AddComponent<ContentSizeFitter>();
		extPressCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		extPressCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		ui.ExternalTemp = CreateVisorText(extAtmosRow.transform, "ExtTemp", string.Empty, FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		ui.ExternalTemp.rectTransform.sizeDelta = new Vector2(52f, 23f);
		ContentSizeFitter extTempCsf = ui.ExternalTemp.gameObject.AddComponent<ContentSizeFitter>();
		extTempCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		extTempCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		// Row 2 (21 px, matching SuitStrip): right-aligned Mission Clock flush-right with zero trailing characterSpacing
		ui.ExternalClock = CreateVisorText(col.transform, "ExtClock", string.Empty, FontSecondary, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		ui.ExternalClock.characterSpacing = 0f;
		LayoutElement clockLe = ui.ExternalClock.gameObject.AddComponent<LayoutElement>();
		clockLe.minWidth = RightPanelWidth;
		clockLe.preferredWidth = RightPanelWidth;
		clockLe.flexibleWidth = 0f;
		clockLe.minHeight = 21f;
		clockLe.preferredHeight = 21f;
	}

	/// <summary>
	/// Builds the contextual EVA jetpack flight brackets flanking the crosshair (hidden until jetpack is active).
	/// Left rail displays vertical climb rate and total velocity; right rail displays thrust and propellant.
	/// </summary>
	private static void BuildFlightHud(RectTransform root, HudElements ui) {
		GameObject container = UiPrimitives.CreateChild(root, "FlightHud", typeof(RectTransform), typeof(CanvasGroup));
		UiPrimitives.StretchFull(container.GetComponent<RectTransform>());
		ui.FlightRoot = container;
		ui.FlightGroup = container.GetComponent<CanvasGroup>();
		ui.FlightGroup.alpha = 0f;

		const float railOffsetX = 128f;
		const float halfRail = FlightRailHeight * 0.5f;

		// Centre flight-path velocity vector marker (prograde / retrograde)
		GameObject fpvGo = UiPrimitives.CreateChild(container.transform, "FlightVector", typeof(RectTransform), typeof(Image));
		RectTransform fpvRect = fpvGo.GetComponent<RectTransform>();
		fpvRect.anchorMin = new Vector2(0.5f, 0.5f);
		fpvRect.anchorMax = new Vector2(0.5f, 0.5f);
		fpvRect.pivot = new Vector2(0.5f, 0.5f);
		fpvRect.anchoredPosition = Vector2.zero;
		fpvRect.sizeDelta = new Vector2(20f, 20f);
		Image fpvImg = fpvGo.GetComponent<Image>();
		fpvImg.sprite = VisorIconSprites.Prograde;
		fpvImg.preserveAspect = true;
		fpvImg.color = Color.clear;
		fpvImg.raycastTarget = false;
		ui.FlightVectorRect = fpvRect;
		ui.FlightVectorIcon = fpvImg;

		// Left bracket: vertical speed rail + velocity readout
		GameObject left = UiPrimitives.CreateChild(container.transform, "FlightLeft", typeof(RectTransform));
		RectTransform leftRect = left.GetComponent<RectTransform>();
		leftRect.anchorMin = new Vector2(0.5f, 0.5f);
		leftRect.anchorMax = new Vector2(0.5f, 0.5f);
		leftRect.pivot = new Vector2(0.5f, 0.5f);
		leftRect.anchoredPosition = new Vector2(-railOffsetX, 0f);
		leftRect.sizeDelta = new Vector2(86f, FlightRailHeight + 16f);
		ApplyVisorCurve(leftRect, new Vector3(0f, -10f, 0f), zPullForward: 14f);
		ui.FlightLeftRect = leftRect;

		CreateLine(left.transform, "VRail", new Vector2(1f, 0.5f), new Vector2(-2f, 0f), new Vector2(1.25f, FlightRailHeight), AmberDim);
		CreateLine(left.transform, "TickTop", new Vector2(1f, 0.5f), new Vector2(-5f, halfRail), new Vector2(6f, 1.25f), AmberDim);
		CreateLine(left.transform, "TickMid", new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(8f, 1.5f), AmberPrimary);
		CreateLine(left.transform, "TickBot", new Vector2(1f, 0.5f), new Vector2(-5f, -halfRail), new Vector2(6f, 1.25f), AmberDim);
		CreateLine(left.transform, "TickQ1", new Vector2(1f, 0.5f), new Vector2(-4f, halfRail * 0.5f), new Vector2(4f, 1f), AmberDim);
		CreateLine(left.transform, "TickQ3", new Vector2(1f, 0.5f), new Vector2(-4f, -halfRail * 0.5f), new Vector2(4f, 1f), AmberDim);

		Image caret = CreateLine(left.transform, "VSpeedCaret", new Vector2(1f, 0.5f), new Vector2(1f, 0f), new Vector2(6f, 2.5f), AmberPrimary);
		ui.FlightVSpeedCaret = caret.rectTransform;

		ui.FlightVSpeedText = CreateVisorText(left.transform, "VSpeed", "0.0", FontSecondary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		RectTransform vsRect = ui.FlightVSpeedText.rectTransform;
		vsRect.anchorMin = new Vector2(1f, 0.5f);
		vsRect.anchorMax = new Vector2(1f, 0.5f);
		vsRect.pivot = new Vector2(1f, 0.5f);
		vsRect.anchoredPosition = new Vector2(-12f, 9f);
		vsRect.sizeDelta = new Vector2(72f, 17f);

		ui.FlightSpeedText = CreateVisorText(left.transform, "Speed", "0.0 m/s", FontHeader, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
		RectTransform spRect = ui.FlightSpeedText.rectTransform;
		spRect.anchorMin = new Vector2(1f, 0.5f);
		spRect.anchorMax = new Vector2(1f, 0.5f);
		spRect.pivot = new Vector2(1f, 0.5f);
		spRect.anchoredPosition = new Vector2(-12f, -9f);
		spRect.sizeDelta = new Vector2(72f, 15f);

		// Right bracket: vertical propellant bar + thrust readout
		GameObject right = UiPrimitives.CreateChild(container.transform, "FlightRight", typeof(RectTransform));
		RectTransform rightRect = right.GetComponent<RectTransform>();
		rightRect.anchorMin = new Vector2(0.5f, 0.5f);
		rightRect.anchorMax = new Vector2(0.5f, 0.5f);
		rightRect.pivot = new Vector2(0.5f, 0.5f);
		rightRect.anchoredPosition = new Vector2(railOffsetX, 0f);
		rightRect.sizeDelta = new Vector2(86f, FlightRailHeight + 16f);
		ApplyVisorCurve(rightRect, new Vector3(0f, 10f, 0f), zPullForward: 14f);
		ui.FlightRightRect = rightRect;

		CreateLine(right.transform, "PropTrack", new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(3.5f, FlightRailHeight), AmberUnlit);
		CreateLine(right.transform, "RTickTop", new Vector2(0f, 0.5f), new Vector2(5f, halfRail), new Vector2(6f, 1.25f), AmberDim);
		CreateLine(right.transform, "RTickBot", new Vector2(0f, 0.5f), new Vector2(5f, -halfRail), new Vector2(6f, 1.25f), AmberDim);

		GameObject fillGo = UiPrimitives.CreateChild(right.transform, "PropFill", typeof(RectTransform), typeof(Image));
		RectTransform fillRect = fillGo.GetComponent<RectTransform>();
		fillRect.anchorMin = new Vector2(0f, 0.5f);
		fillRect.anchorMax = new Vector2(0f, 0.5f);
		fillRect.pivot = new Vector2(0.5f, 0f);
		fillRect.anchoredPosition = new Vector2(2f, -halfRail);
		fillRect.sizeDelta = new Vector2(3.5f, FlightRailHeight);
		Image fillImg = fillGo.GetComponent<Image>();
		fillImg.color = AmberPrimary;
		fillImg.raycastTarget = false;
		ui.FlightPropFill = fillRect;
		ui.FlightPropFillImage = fillImg;

		GameObject iconGo = UiPrimitives.CreateChild(right.transform, "ThrusterIcon", typeof(RectTransform), typeof(Image));
		RectTransform iconRect = iconGo.GetComponent<RectTransform>();
		iconRect.anchorMin = new Vector2(0f, 0.5f);
		iconRect.anchorMax = new Vector2(0f, 0.5f);
		iconRect.pivot = new Vector2(0f, 0.5f);
		iconRect.anchoredPosition = new Vector2(12f, 25f);
		iconRect.sizeDelta = new Vector2(16.5f, 16.5f);
		Image iconImg = iconGo.GetComponent<Image>();
		iconImg.sprite = VisorIconSprites.Thruster;
		iconImg.preserveAspect = true;
		iconImg.color = AmberPrimary;
		iconImg.raycastTarget = false;
		ui.FlightThrusterIcon = iconImg;

		ui.FlightThrustText = CreateVisorText(right.transform, "Thrust", "100%", FontSecondary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		RectTransform thrRect = ui.FlightThrustText.rectTransform;
		thrRect.anchorMin = new Vector2(0f, 0.5f);
		thrRect.anchorMax = new Vector2(0f, 0.5f);
		thrRect.pivot = new Vector2(0f, 0.5f);
		thrRect.anchoredPosition = new Vector2(12f, 5f);
		thrRect.sizeDelta = new Vector2(72f, 17f);

		ui.FlightPropText = CreateVisorText(right.transform, "Prop", "0.0 MPa", FontHeader, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		RectTransform propRect = ui.FlightPropText.rectTransform;
		propRect.anchorMin = new Vector2(0f, 0.5f);
		propRect.anchorMax = new Vector2(0f, 0.5f);
		propRect.pivot = new Vector2(0f, 0.5f);
		propRect.anchoredPosition = new Vector2(12f, -13f);
		propRect.sizeDelta = new Vector2(72f, 15f);

		container.SetActive(false);
	}

	/// <summary>
	/// Builds the full-width Biometrics row: live ECG trace expanding cleanly + BPM pill + flush-right Food/Water pips.
	/// </summary>
	private static void BuildBiometricsRow(Transform parent, HudElements ui) {
		GameObject row = CreateFullWidthStrip(parent, "BiometricsRow", LeftPanelWidth, 32f, 9f);

		ui.EcgMonitor = new VisorEcgMonitor();
		GameObject traceGo = UiPrimitives.CreateChild(row.transform, "EcgTrace", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
		traceGo.GetComponent<RectTransform>().sizeDelta = new Vector2(124f, 29f);
		LayoutElement traceLe = traceGo.GetComponent<LayoutElement>();
		traceLe.minWidth = 96f;
		traceLe.preferredWidth = 124f;
		traceLe.flexibleWidth = 1f;
		traceLe.minHeight = 29f;
		traceLe.preferredHeight = 29f;

		RawImage raw = traceGo.GetComponent<RawImage>();
		raw.texture = ui.EcgMonitor.Texture;
		raw.color = AmberPrimary;
		raw.raycastTarget = false;
		ui.EcgImage = raw;

		GameObject bpmCol = UiPrimitives.CreateChild(row.transform, "BpmCol", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		bpmCol.GetComponent<RectTransform>().sizeDelta = new Vector2(50f, 31f);
		LayoutElement bpmLe = bpmCol.GetComponent<LayoutElement>();
		bpmLe.minWidth = 50f;
		bpmLe.preferredWidth = 50f;
		bpmLe.flexibleWidth = 0f;
		bpmLe.minHeight = 31f;
		bpmLe.preferredHeight = 31f;

		Image bpmBg = bpmCol.GetComponent<Image>();
		bpmBg.color = Color.clear;
		bpmBg.raycastTarget = false;
		ui.EcgBpmBadgeBg = bpmBg;

		VerticalLayoutGroup vlg = bpmCol.GetComponent<VerticalLayoutGroup>();
		vlg.spacing = 0f;
		vlg.padding = new RectOffset(3, 3, 1, 1);
		vlg.childControlWidth = true;
		vlg.childControlHeight = true;
		vlg.childForceExpandWidth = true;
		vlg.childForceExpandHeight = false;
		vlg.childAlignment = TextAnchor.MiddleCenter;

		ui.EcgBpmValue = CreateVisorText(bpmCol.transform, "BpmValue", "70", FontPrimary, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		UiPrimitives.SetFixedHeight(ui.EcgBpmValue.gameObject.AddComponent<LayoutElement>(), 17.5f, flexibleWidth: 1f);

		ui.EcgBpmUnit = CreateVisorText(bpmCol.transform, "BpmUnit", "BPM", FontSubUnit, AmberSecondary, FontStyles.Bold, TextAlignmentOptions.Center);
		ui.EcgBpmUnit.characterSpacing = 1.2f;
		UiPrimitives.SetFixedHeight(ui.EcgBpmUnit.gameObject.AddComponent<LayoutElement>(), 11f, flexibleWidth: 1f);

		// Compact 2-row stack (Food over Water): shared 13 px icon column aligns both 5-pip bars while scaling Food > Water for complexity
		GameObject vitalsStack = UiPrimitives.CreateChild(
			row.transform, "VitalsStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		vitalsStack.GetComponent<RectTransform>().sizeDelta = new Vector2(50f, 32f);
		LayoutElement stackLe = vitalsStack.GetComponent<LayoutElement>();
		stackLe.minWidth = 50f;
		stackLe.preferredWidth = 50f;
		stackLe.flexibleWidth = 0f;
		stackLe.minHeight = 32f;
		stackLe.preferredHeight = 32f;

		VerticalLayoutGroup stackVlg = vitalsStack.GetComponent<VerticalLayoutGroup>();
		stackVlg.spacing = 3f;
		stackVlg.childControlWidth = true;
		stackVlg.childControlHeight = true;
		stackVlg.childForceExpandWidth = false;
		stackVlg.childForceExpandHeight = false;
		stackVlg.childAlignment = TextAnchor.MiddleRight;

		ui.FoodItem = AddInlineMetric(vitalsStack.transform, "Food", VisorIconSprites.Food, opticalHeight: 15.0f, minSlotWidth: 13.0f, pipWidth: 4f, pipHeight: 8.5f, rowHeight: 15f);
		ui.WaterItem = AddInlineMetric(vitalsStack.transform, "Water", VisorIconSprites.Water, opticalHeight: 13.0f, minSlotWidth: 13.0f, pipWidth: 4f, pipHeight: 8.5f, rowHeight: 14f);
	}
}
