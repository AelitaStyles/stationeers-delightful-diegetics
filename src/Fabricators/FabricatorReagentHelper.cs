// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using DLC;
using Reagents;

namespace DelightfulDiegetics.Fabricators;

/// <summary>Evaluated recipe detail metrics for a single fabricator product.</summary>
internal readonly struct FabricatorDetailMetrics {
	public readonly bool HasRecipe;
	public readonly bool Craftable;
	public readonly bool Busy;
	public readonly bool CanPrint;
	public readonly float PrintSeconds;

	/// <summary>Initialises evaluated recipe detail metrics.</summary>
	public FabricatorDetailMetrics(bool hasRecipe, bool craftable, bool busy, bool canPrint, float printSeconds) {
		HasRecipe = hasRecipe;
		Craftable = craftable;
		Busy = busy;
		CanPrint = canPrint;
		PrintSeconds = printSeconds;
	}
}

/// <summary>
/// Shared reagent collection, recipe snapshotting, and material shortfall formatting helpers
/// for the diegetic fabricator WorldSpace terminal pages.
/// </summary>
internal static class FabricatorReagentHelper {
	private static readonly Dictionary<SortingClass, string> SortingClassNames = new();

	/// <summary>
	/// Evaluates printability, duration, and reagent requirements for <paramref name="prefab"/> on
	/// <paramref name="fabricator"/>, populating <paramref name="reagents"/>.
	/// </summary>
	public static FabricatorDetailMetrics EvaluateDetail(
		SimpleFabricatorBase fabricator,
		DynamicThing prefab,
		List<FabricatorReagentLine> reagents
	) {
		Recipe recipe = fabricator.GetRecipeSafe(prefab);
		ReagentMixture mixture = fabricator.ReagentMixture;
		bool hasRecipe = !recipe.IsNaN();
		bool craftable = hasRecipe && mixture != null && mixture.Contains(recipe);
		bool busy = fabricator.Activate != 0 || fabricator.IsBusy();
		float mult = Math.Max(0.1f, fabricator.ManufactureTimeMultiplier);
		float printSeconds = hasRecipe ? recipe.Time * mult : 0f;
		bool canPrint = CanPrintRecipe(fabricator, hasRecipe, busy);

		CollectRecipeReagents(recipe, mixture, reagents);
		return new FabricatorDetailMetrics(hasRecipe, craftable, busy, canPrint, printSeconds);
	}

	/// <summary>Returns <c>true</c> when <paramref name="fabricator"/> is idle, powered, unlocked, and fault-free.</summary>
	private static bool CanPrintRecipe(SimpleFabricatorBase fabricator, bool hasRecipe, bool busy) =>
		hasRecipe
		&& !busy
		&& !fabricator.IsLocked
		&& fabricator.Error == 0
		&& fabricator.OnOff
		&& fabricator.Powered;

	/// <summary>
	/// Populates <paramref name="output"/> with all non-zero reagents loaded in <paramref name="mixture"/>,
	/// sorted descending by mass.
	/// </summary>
	public static void CollectLoadedReagents(ReagentMixture mixture, List<FabricatorReagentLine> output) {
		output.Clear();
		if (mixture == null || Reagent.AllReagents == null) {
			return;
		}

		for (int i = 0; i < Reagent.AllReagents.Count; i++) {
			Reagent r = Reagent.AllReagents[i];
			if (r == null) {
				continue;
			}
			double qty = mixture.Get(r.Hash);
			if (qty > 0.0001) {
				output.Add(new FabricatorReagentLine(r.DisplayName, r.TypeNameShort, qty, 0.0, r.Unit));
			}
		}

		output.Sort(static (a, b) => b.Have.CompareTo(a.Have));
	}

	/// <summary>
	/// Populates <paramref name="output"/> with each reagent required by <paramref name="recipe"/>
	/// alongside the quantity currently loaded in <paramref name="mixture"/>.
	/// </summary>
	public static void CollectRecipeReagents(Recipe recipe, ReagentMixture mixture, List<FabricatorReagentLine> output) {
		output.Clear();
		if (recipe.IsNaN() || Reagent.AllReagents == null) {
			return;
		}

		for (int i = 0; i < Reagent.AllReagents.Count; i++) {
			Reagent r = Reagent.AllReagents[i];
			if (r == null) {
				continue;
			}
			double need = recipe.Get(r);
			if (need > 0.0001) {
				double have = mixture != null ? mixture.Get(r.Hash) : 0.0;
				output.Add(new FabricatorReagentLine(r.DisplayName, r.TypeNameShort, have, need, r.Unit));
			}
		}
	}

	/// <summary>
	/// Snapshots available recipes and craftability from <paramref name="fabricator"/> into
	/// <paramref name="recipes"/> and <paramref name="prefabByHash"/>.
	/// </summary>
	public static void SnapshotRecipes(
		SimpleFabricatorBase fabricator,
		List<FabricatorRecipeEntry> recipes,
		Dictionary<int, DynamicThing> prefabByHash
	) {
		recipes.Clear();
		prefabByHash.Clear();

		List<DynamicThing> valid = fabricator.ValidDynamicThings;
		if (valid == null) {
			return;
		}

		ReagentMixture mixture = fabricator.ReagentMixture;
		for (int i = 0; i < valid.Count; i++) {
			DynamicThing item = valid[i];
			if (item == null || !SharedDLCManager.CheckSharedAccess(item.DLCType)) {
				continue;
			}

			Recipe recipe = fabricator.GetRecipeSafe(i);
			bool craftable = !recipe.IsNaN() && mixture != null && mixture.Contains(recipe);

			prefabByHash[item.PrefabHash] = item;
			recipes.Add(new FabricatorRecipeEntry(
				i,
				item.PrefabHash,
				GetDisplayName(item),
				item.PrefabName,
				GetSortingClassName(item.SortingClass),
				craftable
			));
		}
	}

	/// <summary>
	/// Returns a readable display name for <paramref name="thing"/>, replacing missing-localisation
	/// sentinels (e.g. <c>&lt;N:EN:ItemKitLaunchSilo&gt;</c>) with a humanised prefab name.
	/// </summary>
	public static string GetDisplayName(Thing thing) =>
		thing != null
			? FabricatorDisplayNameHelper.ResolveDisplayName(thing.DisplayName, thing.PrefabName)
			: string.Empty;

	/// <summary>
	/// Formats either the concise recipe cost (when <paramref name="stocked"/>) or the missing material shortfall.
	/// </summary>
	public static string FormatIdleMaterialStatus(
		List<FabricatorReagentLine> reagents,
		StringBuilder builder,
		bool stocked
	) {
		if (reagents.Count == 0) {
			return string.Empty;
		}

		builder.Clear();
		return stocked
			? FormatStockedCost(reagents, builder)
			: FormatMissingShortfall(reagents, builder);
	}

	/// <summary>Formats up to two required reagent amounts for a stocked recipe.</summary>
	private static string FormatStockedCost(List<FabricatorReagentLine> reagents, StringBuilder builder) {
		int shown = Math.Min(reagents.Count, 2);
		for (int i = 0; i < shown; i++) {
			if (i > 0) {
				builder.Append(", ");
			}
			FabricatorReagentLine line = reagents[i];
			builder.Append(FabricatorRecipeQuery.FormatAmount(line.Need, line.Unit));
			builder.Append(' ');
			builder.Append(line.ShortName);
		}
		if (reagents.Count > shown) {
			builder.Append(" +");
			builder.Append(reagents.Count - shown);
		}
		return builder.ToString();
	}

	/// <summary>Formats up to two missing reagent deficits for an unstocked recipe.</summary>
	private static string FormatMissingShortfall(List<FabricatorReagentLine> reagents, StringBuilder builder) {
		builder.Append("Need ");
		int missingShown = 0;
		int missingExtra = 0;
		for (int i = 0; i < reagents.Count; i++) {
			FabricatorReagentLine line = reagents[i];
			if (line.IsSatisfied) {
				continue;
			}
			if (missingShown < 2) {
				AppendDeficit(builder, line, missingShown > 0);
				missingShown++;
			} else {
				missingExtra++;
			}
		}
		if (missingExtra > 0) {
			builder.Append(" +");
			builder.Append(missingExtra);
		}
		return builder.ToString();
	}

	/// <summary>Appends a single missing reagent deficit to <paramref name="builder"/>.</summary>
	private static void AppendDeficit(StringBuilder builder, FabricatorReagentLine line, bool prependSeparator) {
		if (prependSeparator) {
			builder.Append(", ");
		}
		double deficit = Math.Max(0.0, line.Need - line.Have);
		builder.Append(FabricatorRecipeQuery.FormatAmount(deficit, line.Unit));
		builder.Append(' ');
		builder.Append(line.ShortName);
	}

	/// <summary>
	/// Returns a cached string name for <paramref name="sortingClass"/> without per-call <c>Enum.ToString()</c> allocations.
	/// </summary>
	private static string GetSortingClassName(SortingClass sortingClass) {
		if (!SortingClassNames.TryGetValue(sortingClass, out string name)) {
			name = sortingClass.ToString();
			SortingClassNames[sortingClass] = name;
		}
		return name;
	}
}
