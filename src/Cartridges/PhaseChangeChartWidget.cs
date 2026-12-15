// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Renders a procedural WorldSpace Phase Change Diagram (Pressure vs Temperature) for a Stationeers
/// <see cref="Chemistry.GasType"/> using the game's exact <see cref="Mole"/> and <see cref="MoleHelper"/>
/// phase-transition curves, with interactive Log/Linear and Kelvin/Celsius toggles.
/// </summary>
internal static class PhaseChangeChartWidget {
	private const int DefaultTexWidth = 320;
	private const int WideTexWidth = 560;
	private const int DefaultTexHeight = 160;
	private const int TallTexHeight = 200;
	private const float MaxGraphTempK = 700f;
	private const float MaxLogPressureKpa = 60000f;

	private static readonly Color ChartBg = ScreenTheme.LcdBlack;
	private static readonly Color GridColor = UiTheme.Rgb(34, 38, 44);
	private static readonly Color AxisColor = UiTheme.Rgb(126, 132, 142);

	private static readonly Color SolidSwatch = UiTheme.Rgb(108, 144, 178);
	private static readonly Color LiquidSwatch = UiTheme.Rgb(62, 156, 138);
	private static readonly Color GasSwatch = UiTheme.Rgb(178, 108, 56);

	private static readonly Color SolidFill = UiTheme.WithAlpha(SolidSwatch, 0.34f);
	private static readonly Color LiquidFill = UiTheme.WithAlpha(LiquidSwatch, 0.30f);
	private static readonly Color GasFill = UiTheme.WithAlpha(GasSwatch, 0.14f);

	private static readonly Color FreezeLineColor = UiTheme.Rgb(196, 218, 238);
	private static readonly Color CurveColor = UiTheme.AccentOrange;

	private static Color32[] _pixelBuffer = new Color32[DefaultTexWidth * DefaultTexHeight];
	private static int[] _curvePyBuffer = new int[DefaultTexWidth];

	/// <summary>
	/// Returns <c>true</c> if <paramref name="gasType"/> has a valid phase-change diagram in Stationeers.
	/// </summary>
	public static bool SupportsGas(Chemistry.GasType gasType) {
		return gasType != Chemistry.GasType.Undefined
			&& gasType != Chemistry.GasType.Fuel
			&& gasType != Chemistry.GasType.Air
			&& gasType != Chemistry.GasType.Helium;
	}

	/// <summary>
	/// Builds the Phase Change Diagram card inside <paramref name="parent"/> for <paramref name="gasType"/>.
	/// </summary>
	public static void Create(Transform parent, Chemistry.GasType gasType, bool isWide = false, bool isTall = false) {
		if (!SupportsGas(gasType)) return;

		Mole mole = new(gasType, MoleQuantity.One, MoleEnergy.Zero);
		float maxLiqP = mole.MinimumLiquidPressureAtMaxTemperature().ToFloat();
		if (maxLiqP <= 0f || float.IsNaN(maxLiqP)) return;

		int texWidth = isWide ? WideTexWidth : DefaultTexWidth;
		int texHeight = isTall ? TallTexHeight : DefaultTexHeight;
		float chartWrapHeight = isTall ? 196f : (isWide ? 162f : 148f);

		bool useLog = true;
		bool useCelsius = false;

		GameObject card = UiPrimitives.CreateChild(
			parent,
			"PhaseChangeCard",
			typeof(RectTransform),
			typeof(Image),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		UiPrimitives.ConfigureSlicedImage(card.GetComponent<Image>(), ScreenAssets.FlatFill, ChartBg, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(card.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(10, 10, 8, 8));

		Button logBtn = null;
		Button unitBtn = null;
		Transform ctrlParent;

		if (isWide) {
			// Combine legend (left) and compact toggle buttons (right) onto a single header row on 2x1 consoles.
			GameObject topRow = ScreenBuilder.CreateRow(card.transform, "ChartHeader", height: 22f, spacing: 12f);
			GameObject legendGroup = UiPrimitives.CreateChild(
				topRow.transform, "ChartLegend", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
			HorizontalLayoutGroup legendHlg = legendGroup.GetComponent<HorizontalLayoutGroup>();
			legendHlg.spacing = 14f;
			legendHlg.childAlignment = TextAnchor.MiddleLeft;
			legendHlg.childControlWidth = true;
			legendHlg.childControlHeight = true;
			legendHlg.childForceExpandWidth = false;
			legendHlg.childForceExpandHeight = false;
			legendGroup.GetComponent<LayoutElement>().flexibleWidth = 1f;
			AddLegendEntry(legendGroup.transform, "SOLID", SolidSwatch);
			AddLegendEntry(legendGroup.transform, "LIQUID", LiquidSwatch);
			AddLegendEntry(legendGroup.transform, "GAS", GasSwatch);
			ctrlParent = topRow.transform;
		} else {
			GameObject ctrlRow = ScreenBuilder.CreateRow(card.transform, "ChartControls", height: 22f, spacing: 6f);
			ctrlParent = ctrlRow.transform;

			GameObject legendRow = ScreenBuilder.CreateRow(card.transform, "ChartLegend", height: 16f, spacing: 14f);
			HorizontalLayoutGroup legendHlg = legendRow.GetComponent<HorizontalLayoutGroup>();
			legendHlg.childAlignment = TextAnchor.MiddleCenter;
			legendHlg.childControlWidth = true;
			legendHlg.childControlHeight = true;
			legendHlg.childForceExpandWidth = false;
			legendHlg.childForceExpandHeight = false;
			AddLegendEntry(legendRow.transform, "SOLID", SolidSwatch);
			AddLegendEntry(legendRow.transform, "LIQUID", LiquidSwatch);
			AddLegendEntry(legendRow.transform, "GAS", GasSwatch);
		}

		GameObject chartWrap = UiPrimitives.CreateChild(card.transform, "ChartWrap", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(chartWrap.GetComponent<LayoutElement>(), chartWrapHeight, flexibleWidth: 1f);

		GameObject imgGo = UiPrimitives.CreateChild(chartWrap.transform, "ChartImage", typeof(RectTransform), typeof(RawImage), typeof(TextureDisposer));
		UiPrimitives.StretchFull(imgGo.GetComponent<RectTransform>());
		RawImage rawImg = imgGo.GetComponent<RawImage>();
		rawImg.raycastTarget = false;

		Texture2D tex = new(texWidth, texHeight, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		rawImg.texture = tex;
		imgGo.GetComponent<TextureDisposer>().Texture = tex;

		TextMeshProUGUI pMaxLbl = CreateOverlayLabel(chartWrap.transform, "PMax", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -10f), TextAlignmentOptions.TopLeft, ScreenTheme.TextMuted);
		TextMeshProUGUI pMinLbl = CreateOverlayLabel(chartWrap.transform, "PMin", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 22f), TextAlignmentOptions.BottomLeft, ScreenTheme.TextMuted);
		TextMeshProUGUI tMinLbl = CreateOverlayLabel(chartWrap.transform, "TMin", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(10f, 3f), TextAlignmentOptions.BottomLeft, ScreenTheme.TextMuted);
		TextMeshProUGUI tFreezeLbl = CreateOverlayLabel(chartWrap.transform, "TFreeze", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), TextAlignmentOptions.Bottom, FreezeLineColor);
		TextMeshProUGUI tMaxLbl = CreateOverlayLabel(chartWrap.transform, "TMax", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-10f, 3f), TextAlignmentOptions.BottomRight, ScreenTheme.TextMuted);

		void Redraw() {
			RenderTexturePixels(tex, texWidth, texHeight, mole, useLog, out float freezeTempK, out float maxPressureKpa);
			pMaxLbl.text = $"{Mathf.CeilToInt(maxPressureKpa)} kPa";
			pMinLbl.text = "0 kPa";

			if (useCelsius) {
				tMinLbl.text = "-273 °C";
				tFreezeLbl.text = $"Freeze: {Mathf.RoundToInt(freezeTempK - 273.15f)} °C";
				tMaxLbl.text = $"{Mathf.RoundToInt(MaxGraphTempK - 273.15f)} °C";
			} else {
				tMinLbl.text = "0 K";
				tFreezeLbl.text = $"Freeze: {Mathf.RoundToInt(freezeTempK)} K";
				tMaxLbl.text = $"{Mathf.RoundToInt(MaxGraphTempK)} K";
			}

			if (logBtn != null) ScreenButtonBuilder.SetLabel(logBtn, useLog ? "SCALE: LOG" : "SCALE: LINEAR");
			if (unitBtn != null) ScreenButtonBuilder.SetLabel(unitBtn, useCelsius ? "UNIT: °C" : "UNIT: K");
		}

		float logBtnW = isWide ? 118f : -1f;
		float unitBtnW = isWide ? 92f : -1f;
		logBtn = ScreenButtonBuilder.Create(ctrlParent, "SCALE: LOG", () => { useLog = !useLog; Redraw(); }, height: 22f, width: logBtnW, variant: ScreenVariant.Neutral);
		unitBtn = ScreenButtonBuilder.Create(ctrlParent, "UNIT: K", () => { useCelsius = !useCelsius; Redraw(); }, height: 22f, width: unitBtnW, variant: ScreenVariant.Neutral);
		SetCompactButtonFont(logBtn);
		SetCompactButtonFont(unitBtn);

		Redraw();
	}

	/// <summary>
	/// Adds a coloured square swatch and label to the chart legend row.
	/// </summary>
	private static void AddLegendEntry(Transform parent, string text, Color swatchColor) {
		GameObject item = UiPrimitives.CreateChild(parent, $"Legend_{text}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		HorizontalLayoutGroup hlg = item.GetComponent<HorizontalLayoutGroup>();
		hlg.spacing = 4f;
		hlg.childAlignment = TextAnchor.MiddleLeft;
		hlg.childControlWidth = true;
		hlg.childControlHeight = true;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;

		GameObject sw = UiPrimitives.CreateChild(item.transform, "Swatch", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(sw.GetComponent<Image>(), ScreenAssets.FlatFill, swatchColor, raycastTarget: false);
		UiPrimitives.SetFixedSize(sw.GetComponent<LayoutElement>(), 8f, 8f);

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(item.transform, text, 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		LayoutElement lblLe = lbl.gameObject.AddComponent<LayoutElement>();
		lblLe.preferredHeight = 14f;
	}

	/// <summary>
	/// Rasterises the phase-change curve, freeze boundary, and shaded phase zones into <paramref name="tex"/>.
	/// </summary>
	private static void RenderTexturePixels(
		Texture2D tex,
		int texWidth,
		int texHeight,
		Mole mole,
		bool useLog,
		out float freezeTempK,
		out float maxPressureKpa
	) {
		int totalPixels = texWidth * texHeight;
		if (_pixelBuffer.Length != totalPixels) {
			_pixelBuffer = new Color32[totalPixels];
		}
		if (_curvePyBuffer.Length < texWidth) {
			_curvePyBuffer = new int[texWidth];
		}
		Color32[] pixels = _pixelBuffer;

		const int padL = 10;
		const int padR = 10;
		const int padB = 20;
		const int padT = 10;
		int plotW = texWidth - padL - padR;
		int plotH = texHeight - padB - padT;
		int plotTop = padB + plotH - 1;
		int plotRight = padL + plotW - 1;

		freezeTempK = mole.FreezingTemperature().ToFloat();
		float maxLiqTempK = mole.MaxLiquidTemperature().ToFloat();
		float minLiqP = mole.MinLiquidPressure().ToFloat();
		float maxLiqP = mole.MinimumLiquidPressureAtMaxTemperature().ToFloat();
		float armstrongP = Chemistry.ArmstrongLimit.ToFloat();

		maxPressureKpa = useLog ? MaxLogPressureKpa : Mathf.Ceil(maxLiqP + 1000f);
		float logMax = Mathf.Log10(MaxLogPressureKpa);

		float freezeXNorm = Mathf.Clamp01(freezeTempK / MaxGraphTempK);
		float maxLiqXNorm = Mathf.Clamp01(maxLiqTempK / MaxGraphTempK);
		int freezePx = padL + Mathf.RoundToInt(freezeXNorm * (plotW - 1));
		int maxLiqPx = padL + Mathf.RoundToInt(maxLiqXNorm * (plotW - 1));

		for (int px = 0; px < texWidth; px++) {
			float xNorm = Mathf.Clamp01((float)(px - padL) / (plotW - 1));
			float tempK = MaxGraphTempK * xNorm;
			float yNorm = ComputeNormalisedY(mole, tempK, freezeTempK, maxLiqTempK, minLiqP, maxLiqP, armstrongP, maxPressureKpa, logMax, useLog);
			_curvePyBuffer[px] = padB + Mathf.RoundToInt(Mathf.Clamp01(yNorm) * (plotH - 1));
		}

		PixelDrawing.Fill(pixels, ChartBg);

		for (int px = padL; px <= plotRight; px++) {
			if (px < freezePx) {
				BlendVSpan(pixels, texWidth, texHeight, px, _curvePyBuffer[px], plotTop, SolidFill);
				BlendVSpan(pixels, texWidth, texHeight, px, padB, _curvePyBuffer[px] - 1, GasFill);
			} else if (px <= maxLiqPx) {
				BlendVSpan(pixels, texWidth, texHeight, px, _curvePyBuffer[px], plotTop, LiquidFill);
				BlendVSpan(pixels, texWidth, texHeight, px, padB, _curvePyBuffer[px] - 1, GasFill);
			} else {
				BlendVSpan(pixels, texWidth, texHeight, px, padB, plotTop, GasFill);
			}
		}

		int xGridDivisions = texWidth > DefaultTexWidth ? 7 : 4;
		for (int gx = 1; gx < xGridDivisions; gx++) {
			int x = padL + (plotW * gx) / xGridDivisions;
			PixelDrawing.FillRect(pixels, texWidth, texHeight, x, padB, 1, plotTop - padB + 1, GridColor);
		}
		for (int gy = 1; gy <= 2; gy++) {
			int y = padB + (plotH * gy) / 3;
			PixelDrawing.FillRect(pixels, texWidth, texHeight, padL, y, plotRight - padL + 1, 1, GridColor);
		}

		PixelDrawing.FillRect(pixels, texWidth, texHeight, padL, padB, 1, plotTop - padB + 1, AxisColor);
		PixelDrawing.FillRect(pixels, texWidth, texHeight, padL, padB, plotRight - padL + 1, 1, AxisColor);

		if (freezePx >= padL && freezePx <= plotRight) {
			int y0 = _curvePyBuffer[freezePx];
			PixelDrawing.FillRect(pixels, texWidth, texHeight, freezePx, y0, 2, plotTop - y0 + 1, FreezeLineColor);
		}

		if (maxLiqPx >= padL && maxLiqPx <= plotRight) {
			int y0 = _curvePyBuffer[maxLiqPx];
			PixelDrawing.FillRect(pixels, texWidth, texHeight, maxLiqPx, y0, 2, plotTop - y0 + 1, CurveColor);
		}

		int prevX = padL;
		int prevY = _curvePyBuffer[padL];
		int endX = Mathf.Min(maxLiqPx, plotRight);
		for (int px = padL + 1; px <= endX; px++) {
			int py = _curvePyBuffer[px];
			PixelDrawing.DrawThickLine(pixels, texWidth, texHeight, new Vector2(prevX, prevY), new Vector2(px, py), 0.75f, CurveColor);
			prevX = px;
			prevY = py;
		}

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>
	/// Computes the normalised vertical plot position (0..1) for the phase boundary at <paramref name="tempK"/>.
	/// </summary>
	private static float ComputeNormalisedY(
		Mole mole,
		float tempK,
		float freezeTempK,
		float maxLiqTempK,
		float minLiqP,
		float maxLiqP,
		float armstrongP,
		float maxPressureKpa,
		float logMax,
		bool useLog
	) {
		float p;
		if (tempK < freezeTempK) {
			p = armstrongP;
		} else if (tempK > maxLiqTempK) {
			return 1f;
		} else {
			TemperatureKelvin tk = new(tempK);
			p = Mathf.Clamp(MoleHelper.EvaporationPressure(mole.Type, tk).ToFloat(), minLiqP, maxLiqP);
		}

		if (useLog) {
			return p <= 1f ? 0f : Mathf.Log10(p) / logMax;
		}
		return p / Mathf.Max(maxPressureKpa, 1f);
	}

	/// <summary>
	/// Alpha-blends a translucent tint over a vertical column span in <paramref name="pixels"/>.
	/// </summary>
	private static void BlendVSpan(Color32[] pixels, int texWidth, int texHeight, int x, int y0, int y1, Color tint) {
		if (x < 0 || x >= texWidth || y1 < y0) return;
		for (int y = Mathf.Max(0, y0); y <= Mathf.Min(texHeight - 1, y1); y++) {
			PixelDrawing.BlendPixel(pixels, y * texWidth + x, tint, 1f);
		}
	}

	/// <summary>
	/// Creates a small bold axis overlay label anchored inside the chart frame.
	/// </summary>
	private static TextMeshProUGUI CreateOverlayLabel(
		Transform parent,
		string name,
		Vector2 anchorMin,
		Vector2 anchorMax,
		Vector2 anchoredPos,
		TextAlignmentOptions alignment,
		Color color
	) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, string.Empty, 10f, color, FontStyles.Bold);
		lbl.gameObject.name = name;
		lbl.alignment = alignment;
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		RectTransform rt = lbl.rectTransform;
		rt.anchorMin = anchorMin;
		rt.anchorMax = anchorMax;
		rt.pivot = anchorMin;
		rt.sizeDelta = new Vector2(120f, 14f);
		rt.anchoredPosition = anchoredPos;
		return lbl;
	}

	/// <summary>
	/// Reduces a toggle button's label font size to fit compact chart control rows.
	/// </summary>
	private static void SetCompactButtonFont(Button btn) {
		TextMeshProUGUI lbl = btn != null ? btn.GetComponentInChildren<TextMeshProUGUI>() : null;
		if (lbl != null) lbl.fontSize = 11f;
	}

	/// <summary>
	/// Destroys the dynamically allocated chart <see cref="Texture2D"/> when the page view is cleared.
	/// </summary>
	private sealed class TextureDisposer : MonoBehaviour {
		public Texture2D Texture;

		/// <summary>
		/// Releases the owned chart texture on component destruction.
		/// </summary>
		private void OnDestroy() {
			if (Texture != null) {
				Destroy(Texture);
				Texture = null;
			}
		}
	}
}
