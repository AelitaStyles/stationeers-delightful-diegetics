// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Overlay axis labels attached to a phase-change diagram canvas.</summary>
internal readonly struct PhaseChartOverlayLabels {
	public readonly TextMeshProUGUI PMax;
	public readonly TextMeshProUGUI PMin;
	public readonly TextMeshProUGUI TMin;
	public readonly TextMeshProUGUI TFreeze;
	public readonly TextMeshProUGUI TMax;

	public PhaseChartOverlayLabels(
		TextMeshProUGUI pMax,
		TextMeshProUGUI pMin,
		TextMeshProUGUI tMin,
		TextMeshProUGUI tFreeze,
		TextMeshProUGUI tMax
	) {
		PMax = pMax;
		PMin = pMin;
		TMin = tMin;
		TFreeze = tFreeze;
		TMax = tMax;
	}
}

/// <summary>Builds the UIKit card, legend, and overlay canvas for <see cref="PhaseChangeChartWidget"/>.</summary>
internal static class PhaseChangeChartBuilder {
	private static readonly Color ChartBg = ScreenTheme.LcdBlack;
	private static readonly Color SolidSwatch = UiTheme.Rgb(108, 144, 178);
	private static readonly Color LiquidSwatch = UiTheme.Rgb(62, 156, 138);
	private static readonly Color GasSwatch = UiTheme.Rgb(178, 108, 56);
	private static readonly Color FreezeLineColor = UiTheme.Rgb(196, 218, 238);

	/// <summary>Creates the outer dark chart card container.</summary>
	public static GameObject CreateCardContainer(Transform parent) {
		GameObject card = UiPrimitives.CreateChild(
			parent, "PhaseChangeCard",
			typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(card.GetComponent<Image>(), ScreenAssets.FlatFill, ChartBg, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(card.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(10, 10, 8, 8));
		return card;
	}

	/// <summary>Creates the legend and controls header for wide or compact cards.</summary>
	public static Transform BuildHeader(Transform cardTransform, bool isWide) =>
		isWide ? BuildWideHeader(cardTransform) : BuildCompactHeader(cardTransform);

	/// <summary>Creates the chart RawImage container and axis overlay labels.</summary>
	public static (Texture2D Tex, PhaseChartOverlayLabels Labels) BuildChartCanvas(
		Transform cardTransform,
		int texWidth,
		int texHeight,
		float chartWrapHeight
	) {
		GameObject chartWrap = UiPrimitives.CreateChild(cardTransform, "ChartWrap", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(chartWrap.GetComponent<LayoutElement>(), chartWrapHeight, flexibleWidth: 1f);

		GameObject imgGo = UiPrimitives.CreateChild(
			chartWrap.transform, "ChartImage", typeof(RectTransform), typeof(RawImage), typeof(PhaseChangeTextureDisposer));
		UiPrimitives.StretchFull(imgGo.GetComponent<RectTransform>());
		RawImage rawImg = imgGo.GetComponent<RawImage>();
		rawImg.raycastTarget = false;

		Texture2D tex = PhaseChangeTextureRenderer.CreateTexture(texWidth, texHeight);
		rawImg.texture = tex;
		imgGo.GetComponent<PhaseChangeTextureDisposer>().Texture = tex;

		PhaseChartOverlayLabels labels = new(
			CreateOverlayLabel(chartWrap.transform, "PMax", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -10f), TextAlignmentOptions.TopLeft, ScreenTheme.TextMuted),
			CreateOverlayLabel(chartWrap.transform, "PMin", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 22f), TextAlignmentOptions.BottomLeft, ScreenTheme.TextMuted),
			CreateOverlayLabel(chartWrap.transform, "TMin", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(10f, 3f), TextAlignmentOptions.BottomLeft, ScreenTheme.TextMuted),
			CreateOverlayLabel(chartWrap.transform, "TFreeze", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), TextAlignmentOptions.Bottom, FreezeLineColor),
			CreateOverlayLabel(chartWrap.transform, "TMax", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-10f, 3f), TextAlignmentOptions.BottomRight, ScreenTheme.TextMuted)
		);
		return (tex, labels);
	}

	private static Transform BuildWideHeader(Transform cardTransform) {
		GameObject topRow = ScreenBuilder.CreateRow(cardTransform, "ChartHeader", height: 22f, spacing: 12f);
		GameObject legendGroup = UiPrimitives.CreateChild(
			topRow.transform, "ChartLegend", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		ConfigureLegendLayout(legendGroup.GetComponent<HorizontalLayoutGroup>(), TextAnchor.MiddleLeft, 14f);
		legendGroup.GetComponent<LayoutElement>().flexibleWidth = 1f;
		AddLegendEntries(legendGroup.transform);
		return topRow.transform;
	}

	private static Transform BuildCompactHeader(Transform cardTransform) {
		GameObject ctrlRow = ScreenBuilder.CreateRow(cardTransform, "ChartControls", height: 22f, spacing: 6f);
		GameObject legendRow = ScreenBuilder.CreateRow(cardTransform, "ChartLegend", height: 16f, spacing: 14f);
		ConfigureLegendLayout(legendRow.GetComponent<HorizontalLayoutGroup>(), TextAnchor.MiddleCenter, 14f);
		AddLegendEntries(legendRow.transform);
		return ctrlRow.transform;
	}

	private static void ConfigureLegendLayout(HorizontalLayoutGroup hlg, TextAnchor alignment, float spacing) {
		hlg.spacing = spacing;
		hlg.childAlignment = alignment;
		hlg.childControlWidth = true;
		hlg.childControlHeight = true;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;
	}

	private static void AddLegendEntries(Transform parent) {
		AddLegendEntry(parent, "SOLID", SolidSwatch);
		AddLegendEntry(parent, "LIQUID", LiquidSwatch);
		AddLegendEntry(parent, "GAS", GasSwatch);
	}

	private static void AddLegendEntry(Transform parent, string text, Color swatchColor) {
		GameObject item = UiPrimitives.CreateChild(parent, $"Legend_{text}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		ConfigureLegendLayout(item.GetComponent<HorizontalLayoutGroup>(), TextAnchor.MiddleLeft, 4f);

		GameObject sw = UiPrimitives.CreateChild(item.transform, "Swatch", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(sw.GetComponent<Image>(), ScreenAssets.FlatFill, swatchColor, raycastTarget: false);
		UiPrimitives.SetFixedSize(sw.GetComponent<LayoutElement>(), 8f, 8f);

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(item.transform, text, 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		lbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;
	}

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
}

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
		if (!SupportsGas(gasType) || !PhaseChangeTextureRenderer.TryCreateMole(gasType, out Mole mole)) {
			return;
		}

		int texWidth = isWide ? WideTexWidth : DefaultTexWidth;
		int texHeight = isTall ? TallTexHeight : DefaultTexHeight;
		float chartWrapHeight = ResolveChartHeight(isWide, isTall);

		GameObject card = PhaseChangeChartBuilder.CreateCardContainer(parent);
		Transform ctrlParent = PhaseChangeChartBuilder.BuildHeader(card.transform, isWide);
		(Texture2D tex, PhaseChartOverlayLabels labels) = PhaseChangeChartBuilder.BuildChartCanvas(card.transform, texWidth, texHeight, chartWrapHeight);

		BindInteractiveControls(ctrlParent, isWide, tex, texWidth, texHeight, mole, labels);
	}

	private static void BindInteractiveControls(
		Transform ctrlParent,
		bool isWide,
		Texture2D tex,
		int texWidth,
		int texHeight,
		Mole mole,
		PhaseChartOverlayLabels labels
	) {
		bool useLog = true;
		bool useCelsius = false;
		Button logBtn = null;
		Button unitBtn = null;

		void Redraw() {
			PhaseChangeTextureRenderer.Render(tex, texWidth, texHeight, mole, useLog, out float freezeTempK, out float maxPressureKpa);
			UpdateAxisLabels(labels, maxPressureKpa, freezeTempK, useCelsius);
			UpdateButtonLabels(logBtn, unitBtn, useLog, useCelsius);
		}

		float logBtnW = isWide ? 118f : -1f;
		float unitBtnW = isWide ? 92f : -1f;
		logBtn = ScreenButtonBuilder.Create(ctrlParent, "SCALE: LOG", () => { useLog = !useLog; Redraw(); }, height: 22f, width: logBtnW, variant: ScreenVariant.Neutral);
		unitBtn = ScreenButtonBuilder.Create(ctrlParent, "UNIT: K", () => { useCelsius = !useCelsius; Redraw(); }, height: 22f, width: unitBtnW, variant: ScreenVariant.Neutral);
		SetCompactButtonFont(logBtn);
		SetCompactButtonFont(unitBtn);

		Redraw();
	}

	private static float ResolveChartHeight(bool isWide, bool isTall) {
		if (isTall) return 196f;
		return isWide ? 162f : 148f;
	}

	private static void UpdateAxisLabels(PhaseChartOverlayLabels labels, float maxPressureKpa, float freezeTempK, bool useCelsius) {
		labels.PMax.text = $"{Mathf.CeilToInt(maxPressureKpa)} kPa";
		labels.PMin.text = "0 kPa";

		if (useCelsius) {
			labels.TMin.text = "-273 °C";
			labels.TFreeze.text = $"Freeze: {Mathf.RoundToInt(freezeTempK - 273.15f)} °C";
			labels.TMax.text = $"{Mathf.RoundToInt(PhaseChangeTextureRenderer.MaxGraphTempK - 273.15f)} °C";
		} else {
			labels.TMin.text = "0 K";
			labels.TFreeze.text = $"Freeze: {Mathf.RoundToInt(freezeTempK)} K";
			labels.TMax.text = $"{Mathf.RoundToInt(PhaseChangeTextureRenderer.MaxGraphTempK)} K";
		}
	}

	private static void UpdateButtonLabels(Button logBtn, Button unitBtn, bool useLog, bool useCelsius) {
		if (logBtn != null) ScreenButtonBuilder.SetLabel(logBtn, useLog ? "SCALE: LOG" : "SCALE: LINEAR");
		if (unitBtn != null) ScreenButtonBuilder.SetLabel(unitBtn, useCelsius ? "UNIT: °C" : "UNIT: K");
	}

	private static void SetCompactButtonFont(Button btn) {
		TextMeshProUGUI lbl = btn != null ? btn.GetComponentInChildren<TextMeshProUGUI>() : null;
		if (lbl != null) lbl.fontSize = 11f;
	}
}

/// <summary>Rasterises Stationeers gas phase-change diagrams into a <see cref="Texture2D"/>.</summary>
internal static class PhaseChangeTextureRenderer {
	/// <summary>Maximum temperature plotted along the horizontal axis (Kelvin).</summary>
	public const float MaxGraphTempK = 700f;

	private const int DefaultTexWidth = 320;
	private const int DefaultTexHeight = 160;
	private const float MaxLogPressureKpa = 60000f;
	private const int PadL = 10;
	private const int PadR = 10;
	private const int PadB = 20;
	private const int PadT = 10;

	private static readonly Color ChartBg = ScreenTheme.LcdBlack;
	private static readonly Color GridColor = UiTheme.Rgb(34, 38, 44);
	private static readonly Color AxisColor = UiTheme.Rgb(126, 132, 142);
	private static readonly Color SolidFill = UiTheme.WithAlpha(UiTheme.Rgb(108, 144, 178), 0.34f);
	private static readonly Color LiquidFill = UiTheme.WithAlpha(UiTheme.Rgb(62, 156, 138), 0.30f);
	private static readonly Color GasFill = UiTheme.WithAlpha(UiTheme.Rgb(178, 108, 56), 0.14f);
	private static readonly Color FreezeLineColor = UiTheme.Rgb(196, 218, 238);
	private static readonly Color CurveColor = UiTheme.AccentOrange;

	private static Color32[] _pixelBuffer = new Color32[DefaultTexWidth * DefaultTexHeight];
	private static int[] _curvePyBuffer = new int[DefaultTexWidth];

	/// <summary>Attempts to construct a valid reference <see cref="Mole"/> for <paramref name="gasType"/>.</summary>
	public static bool TryCreateMole(Chemistry.GasType gasType, out Mole mole) {
		mole = new Mole(gasType, MoleQuantity.One, MoleEnergy.Zero);
		float maxLiqP = mole.MinimumLiquidPressureAtMaxTemperature().ToFloat();
		return maxLiqP > 0f && !float.IsNaN(maxLiqP);
	}

	/// <summary>Creates a bilinear clamped RGBA32 texture for phase-change rendering.</summary>
	public static Texture2D CreateTexture(int width, int height) =>
		new(width, height, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};

	/// <summary>Rasterises the phase-change curve, freeze boundary, and shaded phase zones into <paramref name="tex"/>.</summary>
	public static void Render(
		Texture2D tex,
		int texWidth,
		int texHeight,
		Mole mole,
		bool useLog,
		out float freezeTempK,
		out float maxPressureKpa
	) {
		EnsureScratchBuffers(texWidth, texHeight);
		Color32[] pixels = _pixelBuffer;

		int plotW = texWidth - PadL - PadR;
		int plotH = texHeight - PadB - PadT;
		int plotTop = PadB + plotH - 1;
		int plotRight = PadL + plotW - 1;

		freezeTempK = mole.FreezingTemperature().ToFloat();
		float maxLiqTempK = mole.MaxLiquidTemperature().ToFloat();
		float minLiqP = mole.MinLiquidPressure().ToFloat();
		float maxLiqP = mole.MinimumLiquidPressureAtMaxTemperature().ToFloat();
		float armstrongP = Chemistry.ArmstrongLimit.ToFloat();

		maxPressureKpa = useLog ? MaxLogPressureKpa : Mathf.Ceil(maxLiqP + 1000f);
		SampleCurvePixels(texWidth, plotW, plotH, mole, freezeTempK, maxLiqTempK, minLiqP, maxLiqP, armstrongP, maxPressureKpa, useLog);

		int freezePx = PadL + Mathf.RoundToInt(Mathf.Clamp01(freezeTempK / MaxGraphTempK) * (plotW - 1));
		int maxLiqPx = PadL + Mathf.RoundToInt(Mathf.Clamp01(maxLiqTempK / MaxGraphTempK) * (plotW - 1));

		PixelDrawing.Fill(pixels, ChartBg);
		ShadePhaseZones(pixels, texWidth, texHeight, plotTop, plotRight, freezePx, maxLiqPx);
		DrawGridAndAxes(pixels, texWidth, texHeight, plotW, plotH, plotTop, plotRight);
		DrawBoundariesAndCurve(pixels, texWidth, texHeight, plotTop, plotRight, freezePx, maxLiqPx);

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	private static void EnsureScratchBuffers(int texWidth, int texHeight) {
		int totalPixels = texWidth * texHeight;
		if (_pixelBuffer.Length != totalPixels) {
			_pixelBuffer = new Color32[totalPixels];
		}
		if (_curvePyBuffer.Length < texWidth) {
			_curvePyBuffer = new int[texWidth];
		}
	}

	private static void SampleCurvePixels(
		int texWidth,
		int plotW,
		int plotH,
		Mole mole,
		float freezeTempK,
		float maxLiqTempK,
		float minLiqP,
		float maxLiqP,
		float armstrongP,
		float maxPressureKpa,
		bool useLog
	) {
		float logMax = Mathf.Log10(MaxLogPressureKpa);
		for (int px = 0; px < texWidth; px++) {
			float xNorm = Mathf.Clamp01((float)(px - PadL) / (plotW - 1));
			float tempK = MaxGraphTempK * xNorm;
			float yNorm = ComputeNormalisedY(mole, tempK, freezeTempK, maxLiqTempK, minLiqP, maxLiqP, armstrongP, maxPressureKpa, logMax, useLog);
			_curvePyBuffer[px] = PadB + Mathf.RoundToInt(Mathf.Clamp01(yNorm) * (plotH - 1));
		}
	}

	private static void ShadePhaseZones(
		Color32[] pixels,
		int texWidth,
		int texHeight,
		int plotTop,
		int plotRight,
		int freezePx,
		int maxLiqPx
	) {
		for (int px = PadL; px <= plotRight; px++) {
			if (px < freezePx) {
				BlendVSpan(pixels, texWidth, texHeight, px, _curvePyBuffer[px], plotTop, SolidFill);
				BlendVSpan(pixels, texWidth, texHeight, px, PadB, _curvePyBuffer[px] - 1, GasFill);
			} else if (px <= maxLiqPx) {
				BlendVSpan(pixels, texWidth, texHeight, px, _curvePyBuffer[px], plotTop, LiquidFill);
				BlendVSpan(pixels, texWidth, texHeight, px, PadB, _curvePyBuffer[px] - 1, GasFill);
			} else {
				BlendVSpan(pixels, texWidth, texHeight, px, PadB, plotTop, GasFill);
			}
		}
	}

	private static void DrawGridAndAxes(
		Color32[] pixels,
		int texWidth,
		int texHeight,
		int plotW,
		int plotH,
		int plotTop,
		int plotRight
	) {
		int xGridDivisions = texWidth > DefaultTexWidth ? 7 : 4;
		for (int gx = 1; gx < xGridDivisions; gx++) {
			int x = PadL + (plotW * gx) / xGridDivisions;
			PixelDrawing.FillRect(pixels, texWidth, texHeight, x, PadB, 1, plotTop - PadB + 1, GridColor);
		}
		for (int gy = 1; gy <= 2; gy++) {
			int y = PadB + (plotH * gy) / 3;
			PixelDrawing.FillRect(pixels, texWidth, texHeight, PadL, y, plotRight - PadL + 1, 1, GridColor);
		}

		PixelDrawing.FillRect(pixels, texWidth, texHeight, PadL, PadB, 1, plotTop - PadB + 1, AxisColor);
		PixelDrawing.FillRect(pixels, texWidth, texHeight, PadL, PadB, plotRight - PadL + 1, 1, AxisColor);
	}

	private static void DrawBoundariesAndCurve(
		Color32[] pixels,
		int texWidth,
		int texHeight,
		int plotTop,
		int plotRight,
		int freezePx,
		int maxLiqPx
	) {
		if (freezePx >= PadL && freezePx <= plotRight) {
			int y0 = _curvePyBuffer[freezePx];
			PixelDrawing.FillRect(pixels, texWidth, texHeight, freezePx, y0, 2, plotTop - y0 + 1, FreezeLineColor);
		}
		if (maxLiqPx >= PadL && maxLiqPx <= plotRight) {
			int y0 = _curvePyBuffer[maxLiqPx];
			PixelDrawing.FillRect(pixels, texWidth, texHeight, maxLiqPx, y0, 2, plotTop - y0 + 1, CurveColor);
		}

		int prevX = PadL;
		int prevY = _curvePyBuffer[PadL];
		int endX = Mathf.Min(maxLiqPx, plotRight);
		for (int px = PadL + 1; px <= endX; px++) {
			int py = _curvePyBuffer[px];
			PixelDrawing.DrawThickLine(pixels, texWidth, texHeight, new Vector2(prevX, prevY), new Vector2(px, py), 0.75f, CurveColor);
			prevX = px;
			prevY = py;
		}
	}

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

	private static void BlendVSpan(Color32[] pixels, int texWidth, int texHeight, int x, int y0, int y1, Color tint) {
		if (x < 0 || x >= texWidth || y1 < y0) return;
		for (int y = Mathf.Max(0, y0); y <= Mathf.Min(texHeight - 1, y1); y++) {
			PixelDrawing.BlendPixel(pixels, y * texWidth + x, tint, 1f);
		}
	}
}

/// <summary>Destroys the dynamically allocated chart <see cref="Texture2D"/> when the page view is cleared.</summary>
internal sealed class PhaseChangeTextureDisposer : MonoBehaviour {
	/// <summary>Owned chart texture released when this component is destroyed.</summary>
	public Texture2D Texture;

	private void OnDestroy() {
		if (Texture != null) {
			Destroy(Texture);
			Texture = null;
		}
	}
}
