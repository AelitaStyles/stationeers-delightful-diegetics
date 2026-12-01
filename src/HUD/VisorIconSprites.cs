// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Provides crisp monochrome white-on-transparent icons for the Helmet Visor HUD,
/// combining embedded Signage vector PNGs (Battery, Filter, LogicChip) with
/// full-bleed procedural <see cref="ProceduralIconCanvas"/> glyphs for food, water,
/// gases, jetpack, and avionics flight-path markers.
/// </summary>
internal static class VisorIconSprites {
	private const string ResourcePrefix = "DelightfulDiegetics.Assets.Icons.";

	private static readonly Dictionary<string, Sprite> _cache = new();
	private static Texture2D _hazardLeft;
	private static Texture2D _hazardRight;

	/// <summary>Fading diagonal hazard stripes tapering off to the left.</summary>
	public static Texture2D HazardLeft => _hazardLeft != null ? _hazardLeft : (_hazardLeft = CreateHazardTexture(fadeLeft: true));

	/// <summary>Fading diagonal hazard stripes tapering off to the right.</summary>
	public static Texture2D HazardRight => _hazardRight != null ? _hazardRight : (_hazardRight = CreateHazardTexture(fadeLeft: false));

	/// <summary>Fork-and-knife nutrition icon tuned for small-scale visor legibility.</summary>
	public static Sprite Food => GetProcedural("Food", 36, 36, DrawFood);

	/// <summary>Smooth monochrome water droplet for hydration.</summary>
	public static Sprite Water => GetProcedural("Water", 36, 36, DrawWater);

	/// <summary>Battery cell with bolt icon (tight-cropped).</summary>
	public static Sprite Battery => GetEmbedded("Icon_Battery.png");

	/// <summary>Wide bold O2 glyph for Human breathing air supply.</summary>
	public static Sprite AirO2 => GetProcedural("AirO2", 44, 32, DrawO2);

	/// <summary>Wide bold H2 glyph for Zrilian volatiles breathing supply.</summary>
	public static Sprite AirH2 => GetProcedural("AirH2", 44, 32, DrawH2);

	/// <summary>Solid rounded exhaust canister with negative-space arrow cutout for Human waste tank.</summary>
	public static Sprite WasteCO2 => GetProcedural("WasteCO2", 36, 36, DrawWasteCanister);

	/// <summary>Wide 3-character bold N2O glyph for Zrilian waste tank.</summary>
	public static Sprite WasteN2O => GetProcedural("WasteN2O", 56, 32, DrawN2O);

	/// <summary>Logic / CPU diagnostics icon for Droids (tight-cropped).</summary>
	public static Sprite LogicChip => GetEmbedded("Icon_LogicChip.png");

	/// <summary>Atmospherics fan / filter icon (tight-cropped).</summary>
	public static Sprite Filter => GetEmbedded("Icon_Atmospherics.png");

	/// <summary>Crisp 6-branch cryo crystal icon for HARM suit coolant tank.</summary>
	public static Sprite Coolant => GetProcedural("Coolant", 38, 38, DrawCoolant);

	/// <summary>Crisp monochrome thruster / jetpack silhouette.</summary>
	public static Sprite Thruster => GetProcedural("Thruster", 36, 36, DrawJetpack);

	/// <summary>Avionics prograde flight-path vector marker (circle with left, right, and top wings).</summary>
	public static Sprite Prograde => GetProcedural("Prograde", 36, 36, DrawPrograde);

	/// <summary>Avionics retrograde flight-path vector marker (circle with internal cross).</summary>
	public static Sprite Retrograde => GetProcedural("Retrograde", 36, 36, DrawRetrograde);

	/// <summary>
	/// Releases all cached embedded and procedural icon textures and sprites.
	/// </summary>
	public static void Reset() {
		foreach (Sprite sprite in _cache.Values) {
			if (sprite == null) continue;
			Texture2D tex = sprite.texture;
			UnityEngine.Object.Destroy(sprite);
			if (tex != null) {
				UnityEngine.Object.Destroy(tex);
			}
		}
		_cache.Clear();
		if (_hazardLeft != null) {
			UnityEngine.Object.Destroy(_hazardLeft);
			_hazardLeft = null;
		}
		if (_hazardRight != null) {
			UnityEngine.Object.Destroy(_hazardRight);
			_hazardRight = null;
		}
	}

	/// <summary>
	/// Generates a seamlessly tiling 16×16 diagonal hazard-stripe texture (<see cref="TextureWrapMode.Repeat"/>)
	/// so <see cref="UnityEngine.UI.RawImage.uvRect"/> can scroll the chevrons smoothly while a vertex
	/// alpha gradient fades the outer tips to transparent.
	/// </summary>
	private static Texture2D CreateHazardTexture(bool fadeLeft) {
		const int size = 16;
		const float barHalf = 3.2f;

		Color32[] px = new Color32[size * size];
		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				// 45° diagonal stripe that tiles cleanly every 16 px horizontally and vertically
				float diag = fadeLeft ? (x + y) : ((size - 1 - x) + y);
				float mod = Mathf.Repeat(diag, size);
				float dist = Mathf.Abs(mod - size * 0.5f);
				float stripe = Mathf.Clamp01(barHalf - dist + 0.65f);
				if (stripe <= 0f) continue;

				float vFade = Mathf.Clamp01(Mathf.Min(y + 0.5f, size - 0.5f - y) * 0.9f);
				byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(stripe * vFade * 225f), 0, 255);
				px[y * size + x] = new Color32(255, 255, 255, a);
			}
		}

		Texture2D tex = new(size, size, TextureFormat.RGBA32, mipChain: false) {
			name = fadeLeft ? "DD_VisorHazardLeft" : "DD_VisorHazardRight",
			wrapMode = TextureWrapMode.Repeat,
			filterMode = FilterMode.Bilinear
		};
		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}

	/// <summary>
	/// Loads, tight-crops transparent padding from, and caches an embedded white-on-transparent PNG resource.
	/// </summary>
	private static Sprite GetEmbedded(string fileName) {
		if (_cache.TryGetValue(fileName, out Sprite existing) && existing != null) {
			return existing;
		}

		Assembly asm = typeof(VisorIconSprites).Assembly;
		using Stream stream = asm.GetManifestResourceStream(ResourcePrefix + fileName);
		if (stream == null) return null;

		byte[] bytes = new byte[stream.Length];
		int read = 0;
		while (read < bytes.Length) {
			int n = stream.Read(bytes, read, bytes.Length - read);
			if (n <= 0) break;
			read += n;
		}

		Texture2D tex = new(2, 2, TextureFormat.RGBA32, mipChain: true) {
			name = $"DD_VisorIcon_{fileName}",
			wrapMode = TextureWrapMode.Clamp,
			filterMode = FilterMode.Trilinear
		};
		if (!tex.LoadImage(bytes, markNonReadable: false)) {
			UnityEngine.Object.Destroy(tex);
			return null;
		}

		Color32[] pixels = tex.GetPixels32();
		Rect tightRect = ProceduralIconCanvas.ComputeTightPixelRect(pixels, tex.width, tex.height, alphaThreshold: 16, padPixels: 4);
		tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);

		Sprite sprite = Sprite.Create(tex, tightRect, new Vector2(0.5f, 0.5f), Mathf.Max(tightRect.width, tightRect.height));
		sprite.name = tex.name;
		_cache[fileName] = sprite;
		return sprite;
	}

	/// <summary>
	/// Returns a cached tight-cropped procedural sprite rasterised via <see cref="ProceduralIconCanvas"/>.
	/// </summary>
	private static Sprite GetProcedural(string key, int width, int height, Action<ProceduralIconCanvas> draw) {
		if (_cache.TryGetValue(key, out Sprite existing) && existing != null) {
			return existing;
		}

		Sprite sprite = ProceduralIconCanvas.Create(
			$"DD_VisorIcon_{key}",
			width,
			height,
			draw,
			trimWhitespace: true,
			padPixels: 1
		);
		_cache[key] = sprite;
		return sprite;
	}

	/// <summary>Draws a bold 3-tine fork and curved knife tuned so every tine resolves cleanly at 15 px.</summary>
	private static void DrawFood(ProceduralIconCanvas c) {
		// Left utensil: 3-tine fork (x: 4..16)
		c.DrawSegment(5.2f, 22.0f, 5.2f, 32.5f, 1.35f);
		c.DrawSegment(10.0f, 22.0f, 10.0f, 32.5f, 1.35f);
		c.DrawSegment(14.8f, 22.0f, 14.8f, 32.5f, 1.35f);
		// Fork bowl + stem
		c.FillCircle(10.0f, 21.0f, 5.8f);
		c.FillRect(4, 21, 16, 23);
		ClearRectInteriorGap(c, 6.7f, 23.0f, 8.5f, 33.5f);
		ClearRectInteriorGap(c, 11.5f, 23.0f, 13.3f, 33.5f);
		c.DrawSegment(10.0f, 17.0f, 10.0f, 4.0f, 2.0f);

		// Right utensil: bold knife (x: 22..30)
		for (int y = 16; y <= 33; y++) {
			float t = Mathf.Clamp01((y - 16f) / 17f);
			float leftX = Mathf.Lerp(22.5f, 28.0f, Mathf.Pow(t, 2.2f));
			for (int x = 21; x <= 31; x++) {
				float px = x + 0.5f;
				float covL = Mathf.Clamp01(px - leftX + 0.6f);
				float covR = Mathf.Clamp01(30.2f - px + 0.6f);
				float cov = Mathf.Min(covL, covR);
				if (cov > 0f) c.Blend(x, y, cov);
			}
		}
		c.DrawSegment(28.0f, 16.5f, 28.0f, 4.0f, 2.0f);
	}

	/// <summary>Clears a vertical tine slot cleanly via <see cref="ProceduralIconCanvas.ClearSegment"/>.</summary>
	private static void ClearRectInteriorGap(ProceduralIconCanvas c, float xMin, float yMin, float xMax, float yMax) {
		float cx = (xMin + xMax) * 0.5f;
		float hw = (xMax - xMin) * 0.5f;
		c.ClearSegment(cx, yMin, cx, yMax, hw);
	}

	/// <summary>Draws a smooth monochrome water droplet silhouette.</summary>
	private static void DrawWater(ProceduralIconCanvas c) {
		c.FillCircle(18.0f, 13.0f, 9.2f);
		for (int y = 14; y <= 32; y++) {
			float t = Mathf.Clamp01((y - 14f) / 17.5f);
			float halfW = Mathf.Lerp(9.1f, 0.5f, Mathf.Pow(t, 0.85f));
			for (int x = 0; x < c.Width; x++) {
				float dx = Mathf.Abs((x + 0.5f) - 18.0f);
				float cov = Mathf.Clamp01(halfW - dx + 0.6f);
				if (cov > 0f) c.Blend(x, y, cov);
			}
		}
		c.ClearCircle(14.6f, 11.8f, 2.5f);
	}

	/// <summary>Draws a wide, bold O2 glyph with a clearly legible subscript 2.</summary>
	private static void DrawO2(ProceduralIconCanvas c) {
		c.DrawRing(13.5f, 17.5f, 9.2f, 3.8f);
		DrawBoldSubscript2(c, 27.5f, 4.5f, width: 11.0f, height: 14.5f, halfStroke: 1.75f);
	}

	/// <summary>Draws a wide, bold H2 glyph with a clearly legible subscript 2.</summary>
	private static void DrawH2(ProceduralIconCanvas c) {
		c.DrawSegment(5.5f, 8.5f, 5.5f, 27.0f, 2.1f);
		c.DrawSegment(20.0f, 8.5f, 20.0f, 27.0f, 2.1f);
		c.DrawSegment(5.5f, 17.8f, 20.0f, 17.8f, 1.9f);
		DrawBoldSubscript2(c, 27.0f, 4.5f, width: 11.0f, height: 14.5f, halfStroke: 1.75f);
	}

	/// <summary>Draws a crisp bold '2' starting at (<paramref name="ox"/>, <paramref name="oy"/>).</summary>
	private static void DrawBoldSubscript2(ProceduralIconCanvas c, float ox, float oy, float width, float height, float halfStroke) {
		float midY = oy + height * 0.50f;
		float topY = oy + height;
		c.DrawSegment(ox + 0.5f, topY - 1.2f, ox + width - 1.0f, topY, halfStroke);
		c.DrawSegment(ox + width, topY - 0.5f, ox + width, midY + 0.5f, halfStroke);
		c.DrawSegment(ox + width, midY, ox + 0.5f, oy + 0.8f, halfStroke);
		c.DrawSegment(ox, oy, ox + width + 0.5f, oy, halfStroke);
	}

	/// <summary>
	/// Draws a solid rounded waste gas cylinder with a negative-space downward exhaust arrow cutout,
	/// matching the solid-with-cutout visual weight of the Battery icon.
	/// </summary>
	private static void DrawWasteCanister(ProceduralIconCanvas c) {
		// Valve cap & neck
		c.FillRect(13, 29, 23, 33);
		c.FillRect(15, 26, 21, 30);
		// Solid rounded tank body (x: 7..29, y: 4..27)
		c.FillRect(7, 8, 29, 23);
		c.FillRect(11, 4, 25, 27);
		c.FillCircle(11.0f, 23.0f, 4.0f);
		c.FillCircle(25.0f, 23.0f, 4.0f);
		c.FillCircle(11.0f, 8.0f, 4.0f);
		c.FillCircle(25.0f, 8.0f, 4.0f);
		// Bold negative-space downward arrow cutout
		c.ClearSegment(18.0f, 22.0f, 18.0f, 9.5f, 1.9f);
		c.ClearSegment(12.2f, 14.8f, 18.0f, 9.0f, 1.85f);
		c.ClearSegment(23.8f, 14.8f, 18.0f, 9.0f, 1.85f);
	}

	/// <summary>Draws a wide 3-character N2O glyph with uncrowded proportions.</summary>
	private static void DrawN2O(ProceduralIconCanvas c) {
		// Bold 'N' (x: 4..18, y: 8.5..27)
		c.DrawSegment(4.5f, 8.5f, 4.5f, 27.0f, 1.95f);
		c.DrawSegment(4.5f, 26.5f, 17.5f, 9.0f, 1.80f);
		c.DrawSegment(17.5f, 8.5f, 17.5f, 27.0f, 1.95f);
		// Bold subscript '2' (x: 22..31, y: 4..16.5)
		DrawBoldSubscript2(c, 22.0f, 4.5f, width: 9.0f, height: 12.5f, halfStroke: 1.55f);
		// Bold 'O' (cx: 43, cy: 17.8)
		c.DrawRing(43.0f, 17.8f, 8.6f, 3.6f);
	}

	/// <summary>Draws a crisp 6-branch cryo snowflake with tip chevrons and an open hex core.</summary>
	private static void DrawCoolant(ProceduralIconCanvas c) {
		const float cx = 19.0f;
		const float cy = 19.0f;
		const float r = 15.0f;
		for (int i = 0; i < 6; i++) {
			float ang = (i * 60f + 30f) * Mathf.Deg2Rad;
			float ux = Mathf.Cos(ang);
			float uy = Mathf.Sin(ang);
			c.DrawSegment(cx + ux * 4.2f, cy + uy * 4.2f, cx + ux * r, cy + uy * r, 1.55f);

			// Crisp outward V-chevron near each branch tip
			float bx = cx + ux * 9.6f;
			float by = cy + uy * 9.6f;
			float bAng1 = ang + 48f * Mathf.Deg2Rad;
			float bAng2 = ang - 48f * Mathf.Deg2Rad;
			c.DrawSegment(bx, by, bx + Mathf.Cos(bAng1) * 4.4f, by + Mathf.Sin(bAng1) * 4.4f, 1.25f);
			c.DrawSegment(bx, by, bx + Mathf.Cos(bAng2) * 4.4f, by + Mathf.Sin(bAng2) * 4.4f, 1.25f);
		}
		c.DrawRing(cx, cy, 4.2f, 2.2f);
	}

	/// <summary>Draws a crisp monochrome twin-pack jetpack / thruster silhouette.</summary>
	private static void DrawJetpack(ProceduralIconCanvas c) {
		c.FillRect(7, 12, 15, 28);
		c.FillRect(21, 12, 29, 28);
		c.FillCircle(11.0f, 28.0f, 4.0f);
		c.FillCircle(25.0f, 28.0f, 4.0f);
		c.FillRect(14, 18, 22, 23);
		c.DrawSegment(11.0f, 9.5f, 9.2f, 3.5f, 1.55f);
		c.DrawSegment(25.0f, 9.5f, 26.8f, 3.5f, 1.55f);
		c.DrawSegment(11.0f, 9.5f, 12.4f, 5.2f, 1.25f);
		c.DrawSegment(25.0f, 9.5f, 23.6f, 5.2f, 1.25f);
	}

	/// <summary>Draws a classic avionics prograde flight-path marker (ring + 3 wings).</summary>
	private static void DrawPrograde(ProceduralIconCanvas c) {
		c.DrawRing(18.0f, 18.0f, 7.0f, 2.3f);
		c.DrawSegment(3.0f, 18.0f, 10.5f, 18.0f, 1.3f);
		c.DrawSegment(25.5f, 18.0f, 33.0f, 18.0f, 1.3f);
		c.DrawSegment(18.0f, 25.5f, 18.0f, 33.0f, 1.3f);
	}

	/// <summary>Draws a classic avionics retrograde flight-path marker (ring + diagonal cross).</summary>
	private static void DrawRetrograde(ProceduralIconCanvas c) {
		c.DrawRing(18.0f, 18.0f, 7.2f, 2.3f);
		c.DrawSegment(13.0f, 13.0f, 23.0f, 23.0f, 1.2f);
		c.DrawSegment(23.0f, 13.0f, 13.0f, 23.0f, 1.2f);
		c.DrawSegment(4.5f, 4.5f, 10.8f, 10.8f, 1.2f);
		c.DrawSegment(31.5f, 4.5f, 25.2f, 10.8f, 1.2f);
		c.DrawSegment(18.0f, 25.8f, 18.0f, 32.5f, 1.2f);
	}
}
