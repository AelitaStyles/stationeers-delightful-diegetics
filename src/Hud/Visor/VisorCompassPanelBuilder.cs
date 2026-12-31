// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Constructs the corner brackets and top-centre sliding compass + hazard banner for <see cref="VisorHudBuilder"/>.
/// </summary>
internal static class VisorCompassPanelBuilder {
	/// <summary>
	/// Draws subtle hairline L-brackets at the four visor corners, angled inward along the visor dome.
	/// </summary>
	public static void BuildCornerBrackets(RectTransform root, VisorHudBuilder.HudElements ui) {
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
	/// Builds the top-centre sliding compass tape (24 markers at 15° intervals) and numeric heading readout.
	/// </summary>
	public static void BuildCompass(RectTransform root, VisorHudBuilder.HudElements ui) {
		GameObject box = UiPrimitives.CreateChild(root, "Compass", typeof(RectTransform), typeof(CanvasGroup));
		ui.CompassGroup = box.GetComponent<CanvasGroup>();
		RectTransform rect = box.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0.5f, 1f);
		rect.anchorMax = new Vector2(0.5f, 1f);
		rect.pivot = new Vector2(0.5f, 1f);
		rect.anchoredPosition = new Vector2(0f, -18f);
		rect.sizeDelta = new Vector2(VisorHudBuilder.CompassTapeHalfWidth * 2f + 20f, 48f);
		VisorHudUiPrimitives.ApplyVisorCurve(rect, new Vector3(-8f, 0f, 0f), zPullForward: 16f);
		ui.CompassRect = rect;

		VisorHudUiPrimitives.CreateLine(box.transform, "CompassRule", new Vector2(0.5f, 1f), new Vector2(0f, -19f), new Vector2(VisorHudBuilder.CompassTapeHalfWidth * 2f, 1.5f), VisorHudBuilder.AmberDim);
		VisorHudUiPrimitives.CreateLine(box.transform, "CompassCaret", new Vector2(0.5f, 1f), new Vector2(0f, -21.5f), new Vector2(2f, 4.5f), VisorHudBuilder.AmberPrimary);

		BuildCompassTapeMarkers(box.transform, ui);

		ui.CompassHeading = VisorHudUiPrimitives.CreateVisorText(box.transform, "Heading", "000°", VisorHudBuilder.FontPrimary, VisorHudBuilder.AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		ui.CompassHeading.characterSpacing = 1.5f;
		RectTransform headRect = ui.CompassHeading.rectTransform;
		headRect.anchorMin = new Vector2(0.5f, 1f);
		headRect.anchorMax = new Vector2(0.5f, 1f);
		headRect.pivot = new Vector2(0.5f, 1f);
		headRect.anchoredPosition = new Vector2(0f, -26f);
		headRect.sizeDelta = new Vector2(88f, 20f);

		BuildCompassBanner(box.transform, ui);
		// Keep numeric heading rendered in front as the banner glides down past it
		headRect.SetAsLastSibling();
	}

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
		VisorHudUiPrimitives.ApplyVisorCurve(rect, curveEuler, zPullForward: 38f);

		VisorHudUiPrimitives.CreateLine(group.transform, "CornerH", anchor, new Vector2(dirX * len * 0.5f, 0f), new Vector2(len, thick), VisorHudBuilder.AmberDim);
		VisorHudUiPrimitives.CreateLine(group.transform, "CornerV", anchor, new Vector2(0f, dirY * len * 0.5f), new Vector2(thick, len), VisorHudBuilder.AmberDim);
		return rect;
	}

	private static void BuildCompassTapeMarkers(Transform boxTransform, VisorHudBuilder.HudElements ui) {
		string[] cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
		GameObject viewport = UiPrimitives.CreateChild(boxTransform, "TapeViewport", typeof(RectTransform), typeof(RectMask2D));
		RectTransform vpRect = viewport.GetComponent<RectTransform>();
		vpRect.anchorMin = new Vector2(0.5f, 1f);
		vpRect.anchorMax = new Vector2(0.5f, 1f);
		vpRect.pivot = new Vector2(0.5f, 1f);
		vpRect.anchoredPosition = Vector2.zero;
		vpRect.sizeDelta = new Vector2(VisorHudBuilder.CompassTapeHalfWidth * 2f, 18f);

		for (int i = 0; i < VisorHudBuilder.CompassMarkerCount; i++) {
			float deg = i * (360f / VisorHudBuilder.CompassMarkerCount);
			if (i % 3 == 0) {
				string labelText = cardinals[i / 3];
				bool isMajor = (i % 6) == 0;
				Color baseCol = isMajor ? VisorHudBuilder.AmberPrimary : VisorHudBuilder.AmberSecondary;
				TextMeshProUGUI lbl = VisorHudUiPrimitives.CreateVisorText(viewport.transform, $"Dir_{labelText}", labelText, isMajor ? VisorHudBuilder.FontSecondary : VisorHudBuilder.FontHeader, baseCol, FontStyles.Bold, TextAlignmentOptions.Center);
				RectTransform mr = lbl.rectTransform;
				mr.anchorMin = new Vector2(0.5f, 0.5f);
				mr.anchorMax = new Vector2(0.5f, 0.5f);
				mr.pivot = new Vector2(0.5f, 0.5f);
				mr.sizeDelta = new Vector2(30f, 18f);
				ui.CompassMarkers.Add(new VisorHudBuilder.CompassMarkerSlot {
					Degrees = deg,
					Rect = mr,
					Graphic = lbl,
					BaseColor = baseCol
				});
			} else {
				Image tick = VisorHudUiPrimitives.CreateLine(viewport.transform, $"Tick_{i}", new Vector2(0.5f, 0.5f), new Vector2(0f, -3.5f), new Vector2(1.5f, 5f), VisorHudBuilder.AmberDim);
				ui.CompassMarkers.Add(new VisorHudBuilder.CompassMarkerSlot {
					Degrees = deg,
					Rect = tick.rectTransform,
					Graphic = tick,
					BaseColor = VisorHudBuilder.AmberDim
				});
			}
		}
	}

	private static void BuildCompassBanner(Transform boxTransform, VisorHudBuilder.HudElements ui) {
		GameObject bannerVp = UiPrimitives.CreateChild(boxTransform, "BannerViewport", typeof(RectTransform), typeof(RectMask2D));
		RectTransform bannerVpRect = bannerVp.GetComponent<RectTransform>();
		bannerVpRect.anchorMin = new Vector2(0.5f, 1f);
		bannerVpRect.anchorMax = new Vector2(0.5f, 1f);
		bannerVpRect.pivot = new Vector2(0.5f, 1f);
		bannerVpRect.anchoredPosition = new Vector2(0f, -20f);
		bannerVpRect.sizeDelta = new Vector2(340f, 56f);
		ui.CompassBannerRoot = bannerVp;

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

		CreateHazardStripe(bannerContent.transform, "HazardLeft", fadeLeft: true, out ui.CompassStripeLeftRect, out ui.CompassStripeLeft);

		TextMeshProUGUI bannerLbl = VisorHudUiPrimitives.CreateVisorText(bannerContent.transform, "BannerLabel", string.Empty, VisorHudBuilder.FontSecondary, VisorHudBuilder.AmberPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
		bannerLbl.characterSpacing = 2.0f;
		bannerLbl.rectTransform.sizeDelta = new Vector2(130f, 20f);
		ContentSizeFitter lblCsf = bannerLbl.gameObject.AddComponent<ContentSizeFitter>();
		lblCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		lblCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
		ui.CompassBannerLabel = bannerLbl;

		CreateHazardStripe(bannerContent.transform, "HazardRight", fadeLeft: false, out ui.CompassStripeRightRect, out ui.CompassStripeRight);

		bannerVp.SetActive(false);
	}

	private static void CreateHazardStripe(
		Transform parent,
		string name,
		bool fadeLeft,
		out RectTransform stripeRect,
		out RawImage stripeImg
	) {
		GameObject stripeGo = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
		stripeRect = stripeGo.GetComponent<RectTransform>();
		stripeRect.sizeDelta = new Vector2(62f, 11f);
		stripeRect.pivot = new Vector2(fadeLeft ? 1f : 0f, 0.5f);

		LayoutElement le = stripeGo.GetComponent<LayoutElement>();
		le.minWidth = 62f;
		le.preferredWidth = 62f;
		le.flexibleWidth = 0f;
		le.minHeight = 11f;
		le.preferredHeight = 11f;

		stripeImg = stripeGo.GetComponent<RawImage>();
		stripeImg.texture = fadeLeft ? VisorIconSprites.HazardLeft : VisorIconSprites.HazardRight;
		stripeImg.uvRect = new Rect(0f, 0f, 5.5f, 1f);
		stripeImg.color = VisorHudBuilder.AmberPrimary;
		stripeImg.raycastTarget = false;

		VisorHudBuilder.HorizontalEdgeFadeEffect fade = stripeGo.AddComponent<VisorHudBuilder.HorizontalEdgeFadeEffect>();
		fade.FadeLeftEdge = fadeLeft;
	}
}
