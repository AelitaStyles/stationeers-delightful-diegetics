// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Util;
using Stationeers.PrefabKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live and config adapter for vanilla <see cref="GraphDisplay"/> circuitboards.
/// Renders the board's 60-sample <see cref="CircularArray{T}"/> into a 2D texture chart
/// with gridlines, zero axis, area fill, and console colour accenting.
/// </summary>
internal sealed class GraphDisplayAdapter : ConsoleBoardAdapter {
	private const int DefaultChartWidth = 256;
	private const int DefaultChartHeight = 160;
	private const int WideChartWidth = 512;
	private const int TallChartHeight = 224;

	private readonly GraphDisplay _graph;
	private readonly GraphChartRenderer _renderer = new();

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _currentValueLabel;
	private TextMeshProUGUI _maxLabel;
	private TextMeshProUGUI _minLabel;
	private GameObject _tallStatsWell;
	private TextMeshProUGUI _tallCurrentValue;
	private TextMeshProUGUI _tallMaxValue;
	private TextMeshProUGUI _tallMinValue;
	private TextMeshProUGUI _tallDeltaValue;
	private GameObject _wideStatsWell;
	private TextMeshProUGUI _wideCurrentValue;
	private TextMeshProUGUI _wideMaxValue;
	private TextMeshProUGUI _wideMinValue;
	private TextMeshProUGUI _wideDeltaValue;
	private TextMeshProUGUI _footerLabel;

	private double[] _samples = new double[64];

	/// <inheritdoc />
	public override float RefreshInterval => 0.25f;

	/// <summary>Creates a UIKit adapter for the given <see cref="GraphDisplay"/> board.</summary>
	public GraphDisplayAdapter(GraphDisplay board) : base(board) {
		_graph = board;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_renderer.Dispose();

		(_headerTitle, _currentValueLabel) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, "-", height: 26f, titleSize: 15f, badgeSize: 16f, badgeColor: ScreenTheme.TextPrimary);

		GameObject well = ScreenLayoutBuilder.CreateWell(content, "ChartWell");
		_renderer.AttachImage(well.transform, DefaultChartWidth, DefaultChartHeight);
		_maxLabel = CreateAxisOverlayLabel(well.transform, "MaxLabel", top: true);
		_minLabel = CreateAxisOverlayLabel(well.transform, "MinLabel", top: false);

		BuildTallStatsWell(content);
		BuildWideStatsWell(content);

		_footerLabel = ScreenLayoutBuilder.CreateFooterLabel(content, string.Empty, fontSize: 12f, height: 20f);
		_footerLabel.gameObject.SetActive(false);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		int targetW = layout == ScreenAspectLayout.Wide ? WideChartWidth : DefaultChartWidth;
		int targetH = layout == ScreenAspectLayout.Tall ? TallChartHeight : DefaultChartHeight;
		_renderer.EnsureTexture(targetW, targetH);

		if (_tallStatsWell != null) {
			_tallStatsWell.SetActive(layout == ScreenAspectLayout.Tall);
		}
		if (_wideStatsWell != null) {
			_wideStatsWell.SetActive(layout == ScreenAspectLayout.Wide);
		}
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_graph == null || !_renderer.HasTexture) {
			return;
		}

		GraphDisplay effective = _graph.MasterMotherboard as GraphDisplay ?? _graph;
		_headerTitle.text = GetCustomConsoleTitle() ?? string.Empty;

		int linked = effective.SetableDevices != null ? effective.SetableDevices.Count : 0;
		_footerLabel.gameObject.SetActive(linked == 0);
		if (linked == 0) {
			_footerLabel.text = "Not set up";
		}

		CircularArray<double> values = effective._values;
		int count = values != null ? values.Count : 0;
		if (linked == 0 || count == 0) {
			ApplyEmptyChart();
			return;
		}

		var stats = ExtractSamples(values, count);
		double latest = _samples[count - 1];
		double delta = latest - _samples[0];
		_currentValueLabel.text = FormatCompact(latest);
		_maxLabel.text = FormatCompact(stats.AxisMax);
		_minLabel.text = FormatCompact(stats.AxisMin);

		Color accent = ResolveLineAccent();
		_currentValueLabel.color = accent;
		UpdateTallStats(hasData: true, latest, stats.SeriesMax, stats.SeriesMin, delta, accent);

		_renderer.RenderSeries(_samples, count, stats.AxisMin, stats.AxisMax, accent);
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing) {
		if (disposing) {
			_renderer.Dispose();
		}
	}

	private void BuildTallStatsWell(RectTransform content) {
		_tallStatsWell = ScreenLayoutBuilder.CreateWell(content, "GraphStatsWell", verticalLayout: true, padding: 14, spacing: 6f);
		UiPrimitives.SetFixedHeight(_tallStatsWell.GetComponent<LayoutElement>(), 132f, flexibleWidth: 1f);
		(_, _tallCurrentValue) = ScreenDisplayBuilder.CreateMetricRow(_tallStatsWell.transform, "Current", "-", height: 24f);
		(_, _tallMaxValue) = ScreenDisplayBuilder.CreateMetricRow(_tallStatsWell.transform, "Max", "-", height: 24f);
		(_, _tallMinValue) = ScreenDisplayBuilder.CreateMetricRow(_tallStatsWell.transform, "Min", "-", height: 24f);
		(_, _tallDeltaValue) = ScreenDisplayBuilder.CreateMetricRow(_tallStatsWell.transform, "Change", "-", height: 24f);
		_tallStatsWell.SetActive(false);
	}

	private void BuildWideStatsWell(RectTransform content) {
		_wideStatsWell = ScreenLayoutBuilder.CreateStatStrip(content, "GraphWideStatsWell", height: 56f, spacing: 10f, paddingX: 16, paddingY: 6);
		(_, _wideCurrentValue) = ScreenDisplayBuilder.CreateStatTile(
			_wideStatsWell.transform, "CurrentTile", "Current", "-", TextAlignmentOptions.Left,
			captionSize: 11f, valueMinSize: 12f, valueMaxSize: 18f, captionHeight: 14f, valueHeight: 22f);
		(_, _wideMaxValue) = ScreenDisplayBuilder.CreateStatTile(
			_wideStatsWell.transform, "MaxTile", "Max", "-", TextAlignmentOptions.Center,
			captionSize: 11f, valueMinSize: 12f, valueMaxSize: 18f, captionHeight: 14f, valueHeight: 22f);
		(_, _wideMinValue) = ScreenDisplayBuilder.CreateStatTile(
			_wideStatsWell.transform, "MinTile", "Min", "-", TextAlignmentOptions.Center,
			captionSize: 11f, valueMinSize: 12f, valueMaxSize: 18f, captionHeight: 14f, valueHeight: 22f);
		(_, _wideDeltaValue) = ScreenDisplayBuilder.CreateStatTile(
			_wideStatsWell.transform, "DeltaTile", "Change", "-", TextAlignmentOptions.Right,
			captionSize: 11f, valueMinSize: 12f, valueMaxSize: 18f, captionHeight: 14f, valueHeight: 22f);
		_wideStatsWell.SetActive(false);
	}

	private void ApplyEmptyChart() {
		_currentValueLabel.text = "-";
		_maxLabel.text = string.Empty;
		_minLabel.text = string.Empty;
		UpdateTallStats(hasData: false, 0.0, 0.0, 0.0, 0.0, ScreenTheme.TextMuted);
		_renderer.ClearAndApply();
	}

	private (double AxisMin, double AxisMax, double SeriesMin, double SeriesMax) ExtractSamples(CircularArray<double> values, int count) {
		if (_samples.Length < count) {
			_samples = new double[count];
		}

		double axisMin = 0.0;
		double axisMax = 0.0;
		double seriesMin = double.PositiveInfinity;
		double seriesMax = double.NegativeInfinity;
		for (int i = 0; i < count; i++) {
			double v = SanitiseSample(values[i]);
			_samples[i] = v;
			axisMax = Math.Max(axisMax, v);
			axisMin = Math.Min(axisMin, v);
			seriesMax = Math.Max(seriesMax, v);
			seriesMin = Math.Min(seriesMin, v);
		}

		if (Math.Abs(axisMax - axisMin) < 1e-6) {
			axisMax = axisMin + 1.0;
			axisMin -= 1.0;
		}
		return (axisMin, axisMax, seriesMin, seriesMax);
	}

	private static double SanitiseSample(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : v;

	/// <summary>Creates a top-left or bottom-left axis scale label overlaid on the chart well.</summary>
	private static TextMeshProUGUI CreateAxisOverlayLabel(Transform parent, string name, bool top) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, string.Empty, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.gameObject.name = name;
		RectTransform rt = label.rectTransform;
		rt.anchorMin = new Vector2(0f, top ? 1f : 0f);
		rt.anchorMax = new Vector2(0.5f, top ? 1f : 0f);
		rt.pivot = new Vector2(0f, top ? 1f : 0f);
		rt.anchoredPosition = new Vector2(12f, top ? -10f : 10f);
		rt.sizeDelta = new Vector2(0f, 20f);
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.enableWordWrapping = false;
		label.raycastTarget = false;
		return label;
	}

	/// <summary>Updates the extra summary metric wells shown on tall (1x2) and wide (2x1) consoles.</summary>
	private void UpdateTallStats(bool hasData, double current, double maxVal, double minVal, double delta, Color accent) {
		bool showTall = _tallStatsWell != null && _tallStatsWell.activeSelf;
		bool showWide = _wideStatsWell != null && _wideStatsWell.activeSelf;
		if (!showTall && !showWide) {
			return;
		}

		string curText = FormatMetricOrDash(hasData, current);
		Color curColor = hasData ? accent : ScreenTheme.TextMuted;
		string maxText = FormatMetricOrDash(hasData, maxVal);
		string minText = FormatMetricOrDash(hasData, minVal);
		string deltaText = FormatDelta(hasData, delta);

		if (showTall) {
			ApplyStatLabels(_tallCurrentValue, _tallMaxValue, _tallMinValue, _tallDeltaValue, curText, curColor, maxText, minText, deltaText);
		}
		if (showWide) {
			ApplyStatLabels(_wideCurrentValue, _wideMaxValue, _wideMinValue, _wideDeltaValue, curText, curColor, maxText, minText, deltaText);
		}
	}

	private static string FormatMetricOrDash(bool hasData, double value) =>
		hasData ? FormatCompact(value) : "-";

	private static void ApplyStatLabels(
		TextMeshProUGUI current,
		TextMeshProUGUI max,
		TextMeshProUGUI min,
		TextMeshProUGUI delta,
		string curText,
		Color curColor,
		string maxText,
		string minText,
		string deltaText
	) {
		current.text = curText;
		current.color = curColor;
		max.text = maxText;
		min.text = minText;
		delta.text = deltaText;
	}

	private static string FormatDelta(bool hasData, double delta) {
		if (!hasData) {
			return "-";
		}
		return delta >= 0.0 ? $"+{FormatCompact(delta)}" : FormatCompact(delta);
	}

	/// <summary>Resolves the series line colour from the host console's paint swatch, lifting very dark paints for legibility.</summary>
	private Color ResolveLineAccent() {
		var customColor = _graph.ParentComputer?.AsThing()?.CustomColor;
		if (customColor != null && customColor.Color.a > 0.05f) {
			Color c = customColor.Color;
			// Keep very dark console paint legible against the dark chart well.
			float lum = PrefabTextureHelper.GetLuminance(c);
			return lum < 0.25f ? Color.Lerp(c, Color.white, 0.5f) : c;
		}
		return ScreenTheme.VariantAccent;
	}

	/// <summary>Formats a numeric chart value using compact SI suffixes for header and axis labels.</summary>
	private static string FormatCompact(double value) {
		double abs = Math.Abs(value);
		if (abs >= 1_000_000.0) return $"{value / 1_000_000.0:0.##}M";
		if (abs >= 10_000.0) return $"{value / 1_000.0:0.#}k";
		if (abs >= 100.0) return $"{value:0.#}";
		return $"{value:0.##}";
	}
}

/// <summary>
/// Offscreen 2D <see cref="Texture2D"/> rasteriser for <see cref="GraphDisplayAdapter"/>.
/// </summary>
internal sealed class GraphChartRenderer : IDisposable {
	private const int DefaultChartWidth = 256;

	private static readonly Color32 BgColor = new(16, 18, 22, 255);
	private static readonly Color32 GridColor = new(34, 38, 44, 255);
	private static readonly Color32 ZeroAxisColor = new(96, 102, 114, 255);

	private RawImage _chartImage;
	private Texture2D _chartTexture;
	private Color32[] _pixels;
	private int _chartWidth;
	private int _chartHeight;

	public bool HasTexture => _chartTexture != null;

	/// <summary>Creates the chart <see cref="RawImage"/> child and allocates the initial texture.</summary>
	public void AttachImage(Transform parent, int width, int height) {
		GameObject imgGo = UiPrimitives.CreateChild(parent, "ChartTexture", typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(imgGo.GetComponent<RectTransform>(), new Vector2(6f, 6f), new Vector2(-6f, -6f));
		_chartImage = imgGo.GetComponent<RawImage>();
		_chartImage.raycastTarget = false;
		EnsureTexture(width, height);
	}

	/// <summary>Allocates or resizes the 2D chart texture when the viewport aspect changes.</summary>
	public void EnsureTexture(int width, int height) {
		if (_chartTexture != null && _chartWidth == width && _chartHeight == height) {
			return;
		}
		if (_chartTexture != null) {
			UnityEngine.Object.Destroy(_chartTexture);
		}
		_chartWidth = width;
		_chartHeight = height;
		_chartTexture = new Texture2D(_chartWidth, _chartHeight, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		_pixels = new Color32[_chartWidth * _chartHeight];
		if (_chartImage != null) {
			_chartImage.texture = _chartTexture;
		}
	}

	/// <summary>Clears the chart to gridlines + centre zero-axis and uploads to the GPU.</summary>
	public void ClearAndApply() {
		ClearChart(zeroY: _chartHeight / 2);
		ApplyPixels();
	}

	/// <summary>Rasterises the sample history with translucent area fill, zero axis, and anti-aliased stroke.</summary>
	public void RenderSeries(double[] samples, int count, double minVal, double maxVal, Color accent) {
		const int padY = 10;
		const float strokeRadius = 1.15f;
		int plotHeight = _chartHeight - padY * 2;
		double span = maxVal - minVal;

		int zeroY = padY + (int)Math.Round(((0.0 - minVal) / span) * plotHeight);
		ClearChart(zeroY, drawZeroAxis: false);

		int clampedZeroY = Mathf.Clamp(zeroY, padY, _chartHeight - padY - 1);
		int firstY = SampleToY(samples[0], minVal, span, padY, plotHeight);

		if (count == 1) {
			FillColumnSpan(0, _chartWidth - 1, firstY, firstY, clampedZeroY, accent, includeStart: true);
			DrawZeroAxis(zeroY);
			PixelDrawing.DrawThickLine(
				_pixels, _chartWidth, _chartHeight, new Vector2(0f, firstY), new Vector2(_chartWidth - 1, firstY), strokeRadius, accent);
			ApplyPixels();
			return;
		}

		// Pass 1: tint area fill towards the zero axis (preserving underlying gridlines).
		int prevX = 0;
		int prevY = firstY;
		for (int i = 1; i < count; i++) {
			int x = (int)Math.Round((double)i / (count - 1) * (_chartWidth - 1));
			int y = SampleToY(samples[i], minVal, span, padY, plotHeight);
			FillColumnSpan(prevX, x, prevY, y, clampedZeroY, accent, includeStart: i == 1);
			prevX = x;
			prevY = y;
		}

		// Draw zero axis crisply above the area fill, then stroke anti-aliased series segments on top.
		DrawZeroAxis(zeroY);

		prevX = 0;
		prevY = firstY;
		for (int i = 1; i < count; i++) {
			int x = (int)Math.Round((double)i / (count - 1) * (_chartWidth - 1));
			int y = SampleToY(samples[i], minVal, span, padY, plotHeight);
			PixelDrawing.DrawThickLine(
				_pixels, _chartWidth, _chartHeight, new Vector2(prevX, prevY), new Vector2(x, y), strokeRadius, accent);
			prevX = x;
			prevY = y;
		}
		ApplyPixels();
	}

	/// <inheritdoc />
	public void Dispose() {
		if (_chartImage != null) {
			_chartImage.texture = null;
		}
		if (_chartTexture != null) {
			UnityEngine.Object.Destroy(_chartTexture);
			_chartTexture = null;
		}
	}

	private void ApplyPixels() {
		_chartTexture.SetPixels32(_pixels);
		_chartTexture.Apply(updateMipmaps: false);
	}

	private void ClearChart(int zeroY, bool drawZeroAxis = true) {
		PixelDrawing.Fill(_pixels, BgColor);

		int verticalDivisions = _chartWidth > DefaultChartWidth ? 12 : 6;
		for (int gx = 1; gx < verticalDivisions; gx++) {
			int x = gx * _chartWidth / verticalDivisions;
			for (int y = 0; y < _chartHeight; y++) {
				_pixels[y * _chartWidth + x] = GridColor;
			}
		}
		for (int gy = 1; gy < 4; gy++) {
			int y = gy * _chartHeight / 4;
			int row = y * _chartWidth;
			for (int x = 0; x < _chartWidth; x++) {
				_pixels[row + x] = GridColor;
			}
		}

		if (drawZeroAxis) {
			DrawZeroAxis(zeroY);
		}
	}

	private void DrawZeroAxis(int zeroY) {
		if (zeroY < 0 || zeroY >= _chartHeight) {
			return;
		}
		int row = zeroY * _chartWidth;
		for (int x = 0; x < _chartWidth; x++) {
			_pixels[row + x] = ZeroAxisColor;
		}
	}

	private void FillColumnSpan(int x0, int x1, int y0, int y1, int clampedZeroY, Color accent, bool includeStart) {
		int spanX = x1 - x0;
		if (spanX <= 0 && !includeStart) {
			return;
		}
		int steps = Math.Max(1, spanX);
		int start = includeStart ? 0 : 1;
		for (int s = start; s <= spanX; s++) {
			int fx = x0 + s;
			if (fx < 0 || fx >= _chartWidth) {
				continue;
			}
			float t = (float)s / steps;
			int fy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
			int yLo = Math.Max(0, Math.Min(fy, clampedZeroY));
			int yHi = Math.Min(_chartHeight - 1, Math.Max(fy, clampedZeroY));
			for (int py = yLo; py <= yHi; py++) {
				PixelDrawing.BlendPixel(_pixels, py * _chartWidth + fx, accent, 0.25f);
			}
		}
	}

	private int SampleToY(double value, double minVal, double span, int padY, int plotHeight) {
		double norm = (value - minVal) / span;
		return Mathf.Clamp(padY + (int)Math.Round(norm * plotHeight), padY, _chartHeight - padY - 1);
	}
}
