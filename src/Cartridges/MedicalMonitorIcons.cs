// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Procedural anti-aliased clinical icon sprites for <see cref="MedicalCartridgeAdapter"/>:
/// a 5-tier hospital mood smiley scale and a medical cross.
/// </summary>
internal static class MedicalMonitorIcons {
	private const int Size = 64;

	private static readonly Sprite[] MoodFaces = new Sprite[5];
	private static Sprite _medicalCross;

	/// <summary>
	/// Returns one of five clinical mood face sprites (0 = miserable, 4 = cheerful) for <paramref name="moodRatio"/>.
	/// </summary>
	public static Sprite GetMoodFace(float moodRatio) {
		if (GameManager.IsBatchMode) return null;
		int tier = moodRatio >= 0.80f ? 4
			: moodRatio >= 0.60f ? 3
			: moodRatio >= 0.40f ? 2
			: moodRatio >= 0.20f ? 1
			: 0;
		return MoodFaces[tier] ??= BuildMoodFaceSprite(tier);
	}

	/// <summary>Returns a crisp clinical medical cross sprite for the monitor header.</summary>
	public static Sprite GetMedicalCross() {
		if (GameManager.IsBatchMode) return null;
		return _medicalCross ??= BuildMedicalCrossSprite();
	}

	/// <summary>Destroys cached procedural textures and sprites on plugin shutdown.</summary>
	public static void Clear() {
		for (int i = 0; i < MoodFaces.Length; i++) {
			DestroySpriteAndTexture(ref MoodFaces[i]);
		}
		DestroySpriteAndTexture(ref _medicalCross);
	}

	/// <summary>Rasters a procedural monochrome mood face icon for the given mood <paramref name="tier"/> (0..4).</summary>
	private static Sprite BuildMoodFaceSprite(int tier) {
		return ProceduralIconCanvas.Create($"DD_MoodFace_{tier}", Size, canvas => {
			float c = Size * 0.5f;
			float outerR = Size * 0.44f;

			canvas.DrawRing(c, c, outerR, thickness: 4.8f);
			canvas.FillCircle(c - 8.5f, c + 6.5f, 3.0f);
			canvas.FillCircle(c + 8.5f, c + 6.5f, 3.0f);

			// Mouth curvature across tiers: 4 = big grin, 3 = mild smile, 2 = deadpan flat, 1 = frown, 0 = deep frown.
			float curve = tier switch {
				4 => 6.8f,
				3 => 3.6f,
				2 => 0.0f,
				1 => -3.6f,
				_ => -6.8f
			};
			float mouthY = tier switch {
				4 => c - 6.0f,
				3 => c - 7.5f,
				2 => c - 9.0f,
				1 => c - 10.5f,
				_ => c - 11.5f
			};
			float mouthHalfW = tier == 2 ? 10.0f : 11.5f;

			for (int y = 0; y < Size; y++) {
				for (int x = 0; x < Size; x++) {
					float dx = (x + 0.5f) - c;
					if (Mathf.Abs(dx) > mouthHalfW + 3.0f) continue;

					float t = Mathf.Clamp(dx / mouthHalfW, -1f, 1f);
					float targetY = mouthY - curve * (1f - t * t);
					float endCapDist = Mathf.Abs(dx) > mouthHalfW ? Mathf.Abs(dx) - mouthHalfW : 0f;
					float dist = Mathf.Sqrt(((y + 0.5f) - targetY) * ((y + 0.5f) - targetY) + endCapDist * endCapDist);
					float cov = Mathf.Clamp01(2.2f + 0.75f - dist);
					if (cov > 0f) canvas.Blend(x, y, cov);
				}
			}
		});
	}

	/// <summary>Rasters a procedural crisp medical cross icon sprite.</summary>
	private static Sprite BuildMedicalCrossSprite() {
		return ProceduralIconCanvas.Create("DD_MedicalCross", Size, canvas => {
			int c = Size / 2;
			int armHalf = Mathf.RoundToInt(Size * 0.16f);
			int lenHalf = Mathf.RoundToInt(Size * 0.42f);
			canvas.FillRect(c - armHalf, c - lenHalf, c + armHalf, c + lenHalf);
			canvas.FillRect(c - lenHalf, c - armHalf, c + lenHalf, c + armHalf);
		});
	}

	/// <summary>Destroys a cached procedural sprite and its backing texture.</summary>
	private static void DestroySpriteAndTexture(ref Sprite sprite) {
		if (sprite == null) return;
		Texture2D tex = sprite.texture;
		Object.Destroy(sprite);
		if (tex != null) Object.Destroy(tex);
		sprite = null;
	}
}
