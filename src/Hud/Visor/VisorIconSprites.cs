// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using System;
using System.Collections.Generic;
using Stationeers.PrefabKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Monochrome white-on-transparent icons for the Helmet Visor HUD, loading embedded
/// Signage and Pictogrammers Material Design Icon PNGs alongside geometric avionics
/// flight-path reticles and tiling hazard-stripe textures.
/// </summary>
internal static class VisorIconSprites {
	private const string ResourcePrefix = "DelightfulDiegetics.Assets.Icons.";

	private static readonly Dictionary<string, Sprite> _cache = new();
	private static Texture2D _hazardLeft;
	private static Texture2D _hazardRight;

	/// <summary>Fading diagonal hazard stripes tapering off to the left.</summary>
	public static Texture2D HazardLeft {
		get {
			if (_hazardLeft == null) {
				_hazardLeft = CreateHazardTexture(fadeLeft: true);
			}
			return _hazardLeft;
		}
	}

	/// <summary>Fading diagonal hazard stripes tapering off to the right.</summary>
	public static Texture2D HazardRight {
		get {
			if (_hazardRight == null) {
				_hazardRight = CreateHazardTexture(fadeLeft: false);
			}
			return _hazardRight;
		}
	}

	/// <summary>Fork-and-knife nutrition icon (tight-cropped).</summary>
	public static Sprite Food => GetEmbedded("Icon_Food.png");

	/// <summary>Water bottle hydration icon (tight-cropped).</summary>
	public static Sprite Water => GetEmbedded("Icon_WaterBottle.png");

	/// <summary>Battery cell with bolt icon (tight-cropped).</summary>
	public static Sprite Battery => GetEmbedded("Icon_Battery.png");

	/// <summary>Chemical O2 icon for Human breathing air supply (tight-cropped).</summary>
	public static Sprite AirO2 => GetEmbedded("Icon_ChemO2.png");

	/// <summary>Chemical H2 icon for Zrilian volatiles breathing supply (tight-cropped).</summary>
	public static Sprite AirH2 => GetEmbedded("Icon_ChemH2.png");

	/// <summary>Chemical CO2 icon for Human waste tank (tight-cropped).</summary>
	public static Sprite WasteCO2 => GetEmbedded("Icon_ChemCO2.png");

	/// <summary>Chemical N2O icon for Zrilian waste tank (tight-cropped).</summary>
	public static Sprite WasteN2O => GetEmbedded("Icon_ChemN2O.png");

	/// <summary>Logic / CPU diagnostics icon for Droids (tight-cropped).</summary>
	public static Sprite LogicChip => GetEmbedded("Icon_LogicChip.png");

	/// <summary>MDI shipping-pallet icon for fabricator loaded-materials buttons.</summary>
	public static Sprite ShippingPallet => GetEmbedded("Icon_ShippingPallet.png");

	/// <summary>Atmospherics fan / filter icon (tight-cropped).</summary>
	public static Sprite Filter => GetEmbedded("Icon_Atmospherics.png");

	/// <summary>MDI snowflake icon for HARM suit coolant tank (tight-cropped).</summary>
	public static Sprite Coolant => GetEmbedded("Icon_MdiSnowflake.png");

	/// <summary>MDI rocket-launch thruster icon for EVA jetpack flight brackets (tight-cropped).</summary>
	public static Sprite Thruster => GetEmbedded("Icon_MdiRocketLaunch.png");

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

	private static Sprite GetEmbedded(string fileName) {
		if (_cache.TryGetValue(fileName, out Sprite existing) && existing != null) {
			return existing;
		}

		byte[] bytes = EmbeddedAssetPack.ReadEmbeddedResource(
			typeof(VisorIconSprites).Assembly,
			ResourcePrefix + fileName
		);
		if (bytes == null) return null;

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

	private static void DrawPrograde(ProceduralIconCanvas c) {
		c.DrawRing(18.0f, 18.0f, 7.0f, 2.3f);
		c.DrawSegment(3.0f, 18.0f, 10.5f, 18.0f, 1.3f);
		c.DrawSegment(25.5f, 18.0f, 33.0f, 18.0f, 1.3f);
		c.DrawSegment(18.0f, 25.5f, 18.0f, 33.0f, 1.3f);
	}

	private static void DrawRetrograde(ProceduralIconCanvas c) {
		c.DrawRing(18.0f, 18.0f, 7.2f, 2.3f);
		c.DrawSegment(13.0f, 13.0f, 23.0f, 23.0f, 1.2f);
		c.DrawSegment(23.0f, 13.0f, 13.0f, 23.0f, 1.2f);
		c.DrawSegment(4.5f, 4.5f, 10.8f, 10.8f, 1.2f);
		c.DrawSegment(31.5f, 4.5f, 25.2f, 10.8f, 1.2f);
		c.DrawSegment(18.0f, 25.8f, 18.0f, 32.5f, 1.2f);
	}
}
