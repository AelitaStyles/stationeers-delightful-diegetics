// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Embedded clinical icon sprites for <see cref="MedicalCartridgeAdapter"/>:
/// a 5-tier Pictogrammers MDI mood smiley scale and an ISO 7010 E003 medical cross.
/// </summary>
internal static class MedicalMonitorIcons {
	private const string MedicalCrossResourceName = "Icon_IsoE003.png";

	private static readonly string[] MoodFaceResourceNames = [
		"Icon_MdiEmoticonCryOutline.png",
		"Icon_MdiEmoticonSadOutline.png",
		"Icon_MdiEmoticonNeutralOutline.png",
		"Icon_MdiEmoticonHappyOutline.png",
		"Icon_MdiEmoticonExcitedOutline.png"
	];

	/// <summary>
	/// Returns one of five clinical mood face sprites (0 = miserable, 4 = cheerful) for <paramref name="moodRatio"/>.
	/// </summary>
	public static Sprite GetMoodFace(float moodRatio) {
		return OreElementIcons.GetNamedSprite(MoodFaceResourceNames[ClassifyMoodTier(moodRatio)]);
	}

	/// <summary>Returns the ISO 7010 E003 medical cross sprite for the monitor header.</summary>
	public static Sprite GetMedicalCross() {
		return OreElementIcons.GetNamedSprite(MedicalCrossResourceName);
	}

	/// <summary>Releases cached medical monitor icon sprites on plugin shutdown.</summary>
	public static void Clear() {
		OreElementIcons.Clear();
	}

	private static int ClassifyMoodTier(float moodRatio) {
		if (moodRatio >= 0.80f) return 4;
		if (moodRatio >= 0.60f) return 3;
		if (moodRatio >= 0.40f) return 2;
		if (moodRatio >= 0.20f) return 1;
		return 0;
	}
}
