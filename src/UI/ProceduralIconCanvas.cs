// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using UnityEngine;

using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace DelightfulDiegetics.UI;

/// <summary>
/// Lightweight anti-aliased 2D monochrome (white-on-transparent) rasterisation canvas for
/// generating crisp procedural UI icon <see cref="Sprite"/>s at runtime without external assets.
/// Resulting sprites can be tinted to any colour via <see cref="UnityEngine.UI.Graphic.color"/>.
/// </summary>
public sealed class ProceduralIconCanvas {
	private readonly Color32[] _pixels;

	/// <summary>Width of the icon canvas in pixels.</summary>
	public int Width { get; }

	/// <summary>Height of the icon canvas in pixels.</summary>
	public int Height { get; }

	/// <summary>Width of a square icon canvas in pixels (alias for <see cref="Width"/>).</summary>
	public int Size => Width;

	/// <summary>
	/// Allocates a new transparent square icon canvas of <paramref name="size"/>×<paramref name="size"/> pixels.
	/// </summary>
	public ProceduralIconCanvas(int size = 32) : this(size, size) {
	}

	/// <summary>
	/// Allocates a new transparent rectangular icon canvas of <paramref name="width"/>×<paramref name="height"/> pixels.
	/// </summary>
	public ProceduralIconCanvas(int width, int height) {
		Width = Mathf.Max(4, width);
		Height = Mathf.Max(4, height);
		_pixels = new Color32[Width * Height];
	}

	/// <summary>
	/// Convenience helper that allocates a square canvas, invokes <paramref name="draw"/>, and returns the built <see cref="Sprite"/>.
	/// </summary>
	public static Sprite Create(
		string name,
		int size,
		Action<ProceduralIconCanvas> draw,
		FilterMode filterMode = FilterMode.Bilinear
	) {
		return Create(name, size, size, draw, trimWhitespace: false, padPixels: 1, filterMode: filterMode);
	}

	/// <summary>
	/// Convenience helper that allocates a rectangular canvas, invokes <paramref name="draw"/>, and returns the built <see cref="Sprite"/>.
	/// </summary>
	public static Sprite Create(
		string name,
		int width,
		int height,
		Action<ProceduralIconCanvas> draw,
		bool trimWhitespace = false,
		int padPixels = 1,
		FilterMode filterMode = FilterMode.Bilinear
	) {
		if (UiPrimitives.IsHeadless) {
			return null;
		}
		ProceduralIconCanvas canvas = new(width, height);
		draw?.Invoke(canvas);
		return canvas.ToSprite(name, filterMode, trimWhitespace, padPixels);
	}

	/// <summary>
	/// Blends a white pixel at (<paramref name="x"/>, <paramref name="y"/>) using max-alpha coverage.
	/// </summary>
	public void Blend(int x, int y, float alpha) {
		if (x < 0 || x >= Width || y < 0 || y >= Height) return;
		int idx = y * Width + x;
		byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
		if (a > _pixels[idx].a) {
			_pixels[idx] = new Color32(255, 255, 255, a);
		}
	}

	/// <summary>
	/// Draws an anti-aliased hollow ring centred at (<paramref name="cx"/>, <paramref name="cy"/>).
	/// </summary>
	public void DrawRing(float cx, float cy, float radius, float thickness) {
		float half = thickness * 0.5f;
		GetClampedBounds(cx, cy, radius + half + 1.5f, out int x0, out int y0, out int x1, out int y1);
		Vector2 centre = new(cx, cy);
		for (int y = y0; y <= y1; y++) {
			for (int x = x0; x <= x1; x++) {
				float d = Mathf.Abs(Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), centre) - radius);
				float cov = Mathf.Clamp01(half - d + 0.6f);
				if (cov > 0f) Blend(x, y, cov);
			}
		}
	}

	/// <summary>
	/// Draws a round-capped anti-aliased line segment from (<paramref name="x0"/>, <paramref name="y0"/>)
	/// to (<paramref name="x1"/>, <paramref name="y1"/>).
	/// </summary>
	public void DrawSegment(float x0, float y0, float x1, float y1, float halfWidth) {
		Vector2 a = new(x0, y0);
		Vector2 b = new(x1, y1);
		Vector2 ab = b - a;
		float invLenSq = 1f / Mathf.Max(0.0001f, ab.sqrMagnitude);
		GetClampedSegmentBounds(x0, y0, x1, y1, halfWidth + 1.5f, out int minX, out int minY, out int maxX, out int maxY);

		for (int y = minY; y <= maxY; y++) {
			for (int x = minX; x <= maxX; x++) {
				float d = PixelDrawing.DistanceToSegment(new Vector2(x + 0.5f, y + 0.5f), a, ab, invLenSq);
				float cov = Mathf.Clamp01(halfWidth - d + 0.6f);
				if (cov > 0f) Blend(x, y, cov);
			}
		}
	}

	/// <summary>
	/// Fills an axis-aligned pixel rectangle [<paramref name="xMin"/>, <paramref name="xMax"/>) ×
	/// [<paramref name="yMin"/>, <paramref name="yMax"/>).
	/// </summary>
	public void FillRect(int xMin, int yMin, int xMax, int yMax) {
		int clampedX0 = Mathf.Max(0, xMin);
		int clampedY0 = Mathf.Max(0, yMin);
		int clampedX1 = Mathf.Min(Width, xMax);
		int clampedY1 = Mathf.Min(Height, yMax);
		for (int y = clampedY0; y < clampedY1; y++) {
			for (int x = clampedX0; x < clampedX1; x++) {
				Blend(x, y, 1f);
			}
		}
	}

	private void GetClampedBounds(float cx, float cy, float extent, out int x0, out int y0, out int x1, out int y1) {
		x0 = Mathf.Max(0, Mathf.FloorToInt(cx - extent));
		y0 = Mathf.Max(0, Mathf.FloorToInt(cy - extent));
		x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(cx + extent));
		y1 = Mathf.Min(Height - 1, Mathf.CeilToInt(cy + extent));
	}

	private void GetClampedSegmentBounds(
		float ax,
		float ay,
		float bx,
		float by,
		float pad,
		out int x0,
		out int y0,
		out int x1,
		out int y1
	) {
		x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, bx) - pad));
		y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, by) - pad));
		x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(ax, bx) + pad));
		y1 = Mathf.Min(Height - 1, Mathf.CeilToInt(Mathf.Max(ay, by) + pad));
	}

	/// <summary>
	/// Computes the tight non-transparent pixel bounding <see cref="Rect"/> in <paramref name="pixels"/>,
	/// expanded by <paramref name="padPixels"/> so filtered edges never clip.
	/// </summary>
	public static Rect ComputeTightPixelRect(
		Color32[] pixels,
		int width,
		int height,
		byte alphaThreshold = 16,
		int padPixels = 1
	) {
		int minX = width;
		int minY = height;
		int maxX = -1;
		int maxY = -1;

		for (int y = 0; y < height; y++) {
			ScanRowBounds(pixels, y, width, alphaThreshold, ref minX, ref maxX, ref minY, ref maxY);
		}

		if (maxX < minX || maxY < minY) {
			return new Rect(0f, 0f, width, height);
		}

		minX = Mathf.Max(0, minX - padPixels);
		minY = Mathf.Max(0, minY - padPixels);
		maxX = Mathf.Min(width - 1, maxX + padPixels);
		maxY = Mathf.Min(height - 1, maxY + padPixels);
		return new Rect(minX, minY, (maxX - minX) + 1, (maxY - minY) + 1);
	}

	private static void ScanRowBounds(
		Color32[] pixels,
		int y,
		int width,
		byte alphaThreshold,
		ref int minX,
		ref int maxX,
		ref int minY,
		ref int maxY
	) {
		int row = y * width;
		for (int x = 0; x < width; x++) {
			if (pixels[row + x].a < alphaThreshold) continue;
			minX = Mathf.Min(minX, x);
			maxX = Mathf.Max(maxX, x);
			minY = Mathf.Min(minY, y);
			maxY = Mathf.Max(maxY, y);
		}
	}

	/// <summary>
	/// Uploads the rasterised pixels to a non-readable <see cref="Texture2D"/> and wraps it in a <see cref="Sprite"/>.
	/// Caller owns the returned sprite and its backing texture.
	/// </summary>
	public Sprite ToSprite(
		string name,
		FilterMode filterMode = FilterMode.Bilinear,
		bool trimWhitespace = false,
		int padPixels = 1
	) {
		if (UiPrimitives.IsHeadless) {
			return null;
		}
		Rect rect = trimWhitespace
			? ComputeTightPixelRect(_pixels, Width, Height, alphaThreshold: 16, padPixels: padPixels)
			: new Rect(0f, 0f, Width, Height);

		Texture2D tex = new(Width, Height, TextureFormat.RGBA32, mipChain: false) {
			name = name,
			wrapMode = TextureWrapMode.Clamp,
			filterMode = filterMode
		};
		tex.SetPixels32(_pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);

		Sprite sprite = Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), Mathf.Max(rect.width, rect.height));
		sprite.name = name;
		return sprite;
	}
}
