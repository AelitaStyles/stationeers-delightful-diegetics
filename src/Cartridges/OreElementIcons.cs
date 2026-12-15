// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Voxel;
using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Lazy-loaded cache of chemical element icon sprites (Fe, Cu, Au, O2, CO2, etc.) embedded from
/// <c>Assets/Icons/Icon_Chem*.png</c> for Ore Scanner, Deep Miner, and Pipe Analyser screens.
/// </summary>
internal static class OreElementIcons {
	private const string ResourcePrefix = "DelightfulDiegetics.Assets.Icons.";

	private static readonly Dictionary<MinableType, string> MinableResourceNames = new() {
		[MinableType.Iron] = "Icon_ChemFe.png",
		[MinableType.Ice] = "Icon_ChemH2O.png",
		[MinableType.Gold] = "Icon_ChemAu.png",
		[MinableType.Coal] = "Icon_ChemC.png",
		[MinableType.Copper] = "Icon_ChemCu.png",
		[MinableType.Uranium] = "Icon_ChemU.png",
		[MinableType.Nickel] = "Icon_ChemNi.png",
		[MinableType.Lead] = "Icon_ChemPb.png",
		[MinableType.Silver] = "Icon_ChemAg.png",
		[MinableType.Silicon] = "Icon_ChemSi.png",
		[MinableType.Oxite] = "Icon_ChemO2.png",
		[MinableType.Volatiles] = "Icon_ChemCH4.png",
		[MinableType.GeyserHydrogen] = "Icon_ChemH2.png",
		[MinableType.Cobalt] = "Icon_ChemCo.png",
		[MinableType.Nitrice] = "Icon_ChemN2O.png"
	};

	private static readonly (string Keyword, string Resource)[] NameKeywordMap = [
		("iron", "Icon_ChemFe.png"),
		("copper", "Icon_ChemCu.png"),
		("gold", "Icon_ChemAu.png"),
		("silicon", "Icon_ChemSi.png"),
		("silver", "Icon_ChemAg.png"),
		("nickel", "Icon_ChemNi.png"),
		("lead", "Icon_ChemPb.png"),
		("cobalt", "Icon_ChemCo.png"),
		("uranium", "Icon_ChemU.png"),
		("coal", "Icon_ChemC.png"),
		("carbon", "Icon_ChemC.png"),
		("oxite", "Icon_ChemO2.png"),
		("volatile", "Icon_ChemCH4.png"),
		("nitrice", "Icon_ChemN2O.png"),
		("hydrogen", "Icon_ChemH2.png"),
		("ice", "Icon_ChemH2O.png"),
		("water", "Icon_ChemH2O.png")
	];

	private static readonly Dictionary<string, string> GasResourceNames = new(StringComparer.OrdinalIgnoreCase) {
		["Oxygen"] = "Icon_ChemO2.png",
		["LiquidOxygen"] = "Icon_ChemO2.png",
		["Nitrogen"] = "Icon_ChemN2.png",
		["LiquidNitrogen"] = "Icon_ChemN2.png",
		["CarbonDioxide"] = "Icon_ChemCO2.png",
		["LiquidCarbonDioxide"] = "Icon_ChemCO2.png",
		["Volatiles"] = "Icon_ChemCH4.png",
		["LiquidVolatiles"] = "Icon_ChemCH4.png",
		["Pollutant"] = "Icon_ChemX.png",
		["LiquidPollutant"] = "Icon_ChemX.png",
		["NitrousOxide"] = "Icon_ChemN2O.png",
		["LiquidNitrousOxide"] = "Icon_ChemN2O.png",
		["Water"] = "Icon_ChemH2O.png",
		["Steam"] = "Icon_ChemH2O.png",
		["PollutedWater"] = "Icon_ChemPW.png",
		["Hydrogen"] = "Icon_ChemH2.png",
		["LiquidHydrogen"] = "Icon_ChemH2.png",
		["Methane"] = "Icon_ChemCH4.png",
		["LiquidMethane"] = "Icon_ChemCH4.png",
		["Helium"] = "Icon_ChemHe.png",
		["Hydrazine"] = "Icon_ChemN2H4.png",
		["Ozone"] = "Icon_ChemO3.png",
		["LiquidOzone"] = "Icon_ChemO3.png",
		["Silanol"] = "Icon_ChemSil.png",
		["HydrochloricAcid"] = "Icon_ChemHCl.png",
		["LiquidHydrochloricAcid"] = "Icon_ChemHCl.png",
		["Alcohol"] = "Icon_ChemAlc.png"
	};

	private static readonly Dictionary<string, Sprite> SpriteCache = new(StringComparer.Ordinal);
	private static readonly List<Texture2D> OwnedTextures = new();

	/// <summary>Returns the chemical element icon sprite for <paramref name="type"/>, or <c>null</c> if unmapped.</summary>
	public static Sprite GetSprite(MinableType type) {
		if (GameManager.IsBatchMode || !MinableResourceNames.TryGetValue(type, out string resName)) {
			return null;
		}
		return LoadOrGet(resName);
	}

	/// <summary>Returns the chemical element icon sprite matching an ore display name (e.g. Deep Miner rows).</summary>
	public static Sprite GetSpriteByName(string oreName) {
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(oreName)) {
			return null;
		}
		for (int i = 0; i < NameKeywordMap.Length; i++) {
			if (oreName.IndexOf(NameKeywordMap[i].Keyword, StringComparison.OrdinalIgnoreCase) >= 0) {
				return LoadOrGet(NameKeywordMap[i].Resource);
			}
		}
		return null;
	}

	/// <summary>Returns the chemical element icon sprite for a <c>Chemistry.GasType</c> enum name (falls back to <c>Icon_ChemGas.png</c>).</summary>
	public static Sprite GetGasSprite(string gasTypeName) {
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(gasTypeName)) {
			return null;
		}
		if (GasResourceNames.TryGetValue(gasTypeName, out string resName)) {
			return LoadOrGet(resName);
		}
		return LoadOrGet("Icon_ChemGas.png");
	}

	/// <summary>Returns an embedded icon sprite by file name (e.g. <c>Icon_Food.png</c>).</summary>
	public static Sprite GetNamedSprite(string fileName) {
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(fileName)) {
			return null;
		}
		return LoadOrGet(fileName);
	}

	/// <summary>Destroys cached textures and sprites on shutdown.</summary>
	public static void Clear() {
		foreach (Sprite sprite in SpriteCache.Values) {
			if (sprite != null) {
				UnityEngine.Object.Destroy(sprite);
			}
		}
		SpriteCache.Clear();

		for (int i = 0; i < OwnedTextures.Count; i++) {
			if (OwnedTextures[i] != null) {
				UnityEngine.Object.Destroy(OwnedTextures[i]);
			}
		}
		OwnedTextures.Clear();
	}

	/// <summary>Loads an embedded PNG icon resource by <paramref name="fileName"/> and caches its <see cref="Sprite"/>.</summary>
	private static Sprite LoadOrGet(string fileName) {
		if (SpriteCache.TryGetValue(fileName, out Sprite cached)) {
			return cached;
		}

		byte[] bytes = Stationeers.PrefabKit.EmbeddedBundleLoader.ReadEmbeddedResource(
			typeof(OreElementIcons).Assembly,
			ResourcePrefix + fileName
		);
		Sprite sprite = Stationeers.PrefabKit.PrefabTextureHelper.LoadMonochromeIconSprite(bytes, fileName);
		if (sprite != null && sprite.texture != null) {
			OwnedTextures.Add(sprite.texture);
		}
		SpriteCache[fileName] = sprite;
		return sprite;
	}
}
