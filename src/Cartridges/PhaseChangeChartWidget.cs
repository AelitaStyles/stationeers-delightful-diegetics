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
	private const int TexWidth = 320;
	private const int TexHeight = 160;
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

	private static readonly Color32[] PixelBuffer = new Color32[TexWidth * TexHeight];
	private static readonly int[] CurvePyBuffer = new int[TexWidth];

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
	public static void Create(Transform parent, Chemistry.GasType gasType) {
		if (!SupportsGas(gasType)) return;

		Mole mole = new(gasType, MoleQuantity.One, MoleEnergy.Zero);
		float maxLiqP = mole.MinimumLiquidPressureAtMaxTemperature().ToFloat();
		if (maxLiqP <= 0f || float.IsNaN(maxLiqP)) return;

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

		GameObject ctrlRow = ScreenBuilder.CreateRow(card.transform, "ChartControls", height: 22f, spacing: 6f);
		Button logBtn = null;
		Button unitBtn = null;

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

		GameObject chartWrap = UiPrimitives.CreateChild(card.transform, "ChartWrap", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(chartWrap.GetComponent<LayoutElement>(), 148f, flexibleWidth: 1f);

		GameObject imgGo = UiPrimitives.CreateChild(chartWrap.transform, "ChartImage", typeof(RectTransform), typeof(RawImage), typeof(TextureDisposer));
		UiPrimitives.StretchFull(imgGo.GetComponent<RectTransform>());
		RawImage rawImg = imgGo.GetComponent<RawImage>();
		rawImg.raycastTarget = false;

		Texture2D tex = new(TexWidth, TexHeight, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		rawImg.texture = tex;
		imgGo.GetComponent<TextureDisposer>().Texture = tex;

		TextMeshProUGUI pMaxLbl = CreateOverlayLabel(chartWrap.transform, "PMax", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -10f), TextAlignmentOptions.TopLeft, ScreenTheme.TextMuted);
		TextMeshProUGUI pMinLbl = CreateOverlayLabel(chartWrap.transform, "PMin", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 22f), TextAlignmentOptions.BottomLeft, ScreenTheme.TextMuted);
		TextMeshProUGUI tMinLbl = CreateOverlayLabel(chartWrap.transform, "TMin", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(10f, 3f), TextAlignmentOptions.BottomLeft, ScreenTheme.TextMuted);
		TextMeshProUGUI tFreezeLbl = CreateOverlayLabel(chartWrap.transform, "TFreeze", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), TextAlignmentOptions.Bottom, FreezeLineColor);
		TextMeshProUGUI tMaxLbl = CreateOverlayLabel(chartWrap.transform, "TMax", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-10f, 3f), TextAlignmentOptions.BottomRight, ScreenTheme.TextMuted);

		void Redraw() {
			RenderTexturePixels(tex, mole, useLog, out float freezeTempK, out float maxPressureKpa);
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

		logBtn = ScreenButtonBuilder.Create(ctrlRow.transform, "SCALE: LOG", () => { useLog = !useLog; Redraw(); }, height: 22f, variant: ScreenVariant.Neutral);
		unitBtn = ScreenButtonBuilder.Create(ctrlRow.transform, "UNIT: K", () => { useCelsius = !useCelsius; Redraw(); }, height: 22f, variant: ScreenVariant.Neutral);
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
		Mole mole,
		bool useLog,
		out float freezeTempK,
		out float maxPressureKpa
	) {
		const int padL = 10;
		const int padR = 10;
		const int padB = 20;
		const int padT = 10;
		int plotW = TexWidth - padL - padR;
		int plotH = TexHeight - padB - padT;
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

		for (int px = 0; px < TexWidth; px++) {
			float xNorm = Mathf.Clamp01((float)(px - padL) / (plotW - 1));
			float tempK = MaxGraphTempK * xNorm;
			float yNorm = ComputeNormalisedY(mole, tempK, freezeTempK, maxLiqTempK, minLiqP, maxLiqP, armstrongP, maxPressureKpa, logMax, useLog);
			CurvePyBuffer[px] = padB + Mathf.RoundToInt(Mathf.Clamp01(yNorm) * (plotH - 1));
		}

		Color32 bg32 = ChartBg;
		for (int i = 0; i < PixelBuffer.Length; i++) PixelBuffer[i] = bg32;

		for (int px = padL; px <= plotRight; px++) {
			if (px < freezePx) {
				BlendVSpan(PixelBuffer, px, CurvePyBuffer[px], plotTop, SolidFill);
				BlendVSpan(PixelBuffer, px, padB, CurvePyBuffer[px] - 1, GasFill);
			} else if (px <= maxLiqPx) {
				BlendVSpan(PixelBuffer, px, CurvePyBuffer[px], plotTop, LiquidFill);
				BlendVSpan(PixelBuffer, px, padB, CurvePyBuffer[px] - 1, GasFill);
			} else {
				BlendVSpan(PixelBuffer, px, padB, plotTop, GasFill);
			}
		}

		for (int gx = 1; gx <= 3; gx++) {
			int x = padL + (plotW * gx) / 4;
			DrawVLine(PixelBuffer, x, padB, plotTop, GridColor);
		}
		for (int gy = 1; gy <= 2; gy++) {
			int y = padB + (plotH * gy) / 3;
			DrawHLine(PixelBuffer, padL, plotRight, y, GridColor);
		}

		DrawVLine(PixelBuffer, padL, padB, plotTop, AxisColor);
		DrawHLine(PixelBuffer, padL, plotRight, padB, AxisColor);

		if (freezePx >= padL && freezePx <= plotRight) {
			DrawThickVLine(PixelBuffer, freezePx, CurvePyBuffer[freezePx], plotTop, FreezeLineColor);
		}

		if (maxLiqPx >= padL && maxLiqPx <= plotRight) {
			DrawThickVLine(PixelBuffer, maxLiqPx, CurvePyBuffer[maxLiqPx], plotTop, CurveColor);
		}

		int prevX = padL;
		int prevY = CurvePyBuffer[padL];
		int endX = Mathf.Min(maxLiqPx, plotRight);
		for (int px = padL + 1; px <= endX; px++) {
			int py = CurvePyBuffer[px];
			DrawThickSegment(PixelBuffer, prevX, prevY, px, py, CurveColor);
			prevX = px;
			prevY = py;
		}

		tex.SetPixels32(PixelBuffer);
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
	/// Draws a 1-pixel horizontal line across <paramref name="pixels"/>.
	/// </summary>
	private static void DrawHLine(Color32[] pixels, int x0, int x1, int y, Color color) {
		if (y < 0 || y >= TexHeight) return;
		Color32 c = color;
		int row = y * TexWidth;
		for (int x = Mathf.Max(0, x0); x <= Mathf.Min(TexWidth - 1, x1); x++) pixels[row + x] = c;
	}

	/// <summary>
	/// Draws a 1-pixel vertical line across <paramref name="pixels"/>.
	/// </summary>
	private static void DrawVLine(Color32[] pixels, int x, int y0, int y1, Color color) {
		if (x < 0 || x >= TexWidth) return;
		Color32 c = color;
		for (int y = Mathf.Max(0, y0); y <= Mathf.Min(TexHeight - 1, y1); y++) pixels[y * TexWidth + x] = c;
	}

	/// <summary>
	/// Draws a 2-pixel-wide vertical line across <paramref name="pixels"/>.
	/// </summary>
	private static void DrawThickVLine(Color32[] pixels, int x, int y0, int y1, Color color) {
		DrawVLine(pixels, x, y0, y1, color);
		DrawVLine(pixels, x + 1, y0, y1, color);
	}

	/// <summary>
	/// Draws a 2-pixel-tall line segment between two points in <paramref name="pixels"/>.
	/// </summary>
	private static void DrawThickSegment(Color32[] pixels, int x0, int y0, int x1, int y1, Color color) {
		int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 1);
		Color32 c = color;
		for (int s = 0; s <= steps; s++) {
			float t = (float)s / steps;
			int px = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
			int py = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
			SetPixelSafe(pixels, px, py, c);
			SetPixelSafe(pixels, px, py + 1, c);
		}
	}

	/// <summary>
	/// Alpha-blends a translucent tint over a vertical column span in <paramref name="pixels"/>.
	/// </summary>
	private static void BlendVSpan(Color32[] pixels, int x, int y0, int y1, Color tint) {
		if (x < 0 || x >= TexWidth || y1 < y0) return;
		float a = tint.a;
		float inv = 1f - a;
		for (int y = Mathf.Max(0, y0); y <= Mathf.Min(TexHeight - 1, y1); y++) {
			int idx = y * TexWidth + x;
			Color32 dst = pixels[idx];
			pixels[idx] = new Color32(
				(byte)Mathf.Clamp(dst.r * inv + tint.r * 255f * a, 0f, 255f),
				(byte)Mathf.Clamp(dst.g * inv + tint.g * 255f * a, 0f, 255f),
				(byte)Mathf.Clamp(dst.b * inv + tint.b * 255f * a, 0f, 255f),
				255
			);
		}
	}

	/// <summary>
	/// Writes a single pixel if its coordinates lie within the chart texture bounds.
	/// </summary>
	private static void SetPixelSafe(Color32[] pixels, int x, int y, Color32 c) {
		if (x >= 0 && x < TexWidth && y >= 0 && y < TexHeight) {
			pixels[y * TexWidth + x] = c;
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
