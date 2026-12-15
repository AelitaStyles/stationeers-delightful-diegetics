// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Immutable recipe summary used for searching, ranking, and displaying printer recipes
/// without coupling query logic to Unity or Stationeers runtime types.
/// </summary>
internal readonly struct FabricatorRecipeEntry {
	/// <summary>Index inside the printer's <c>ValidDynamicThings</c> list.</summary>
	public readonly int Index;

	/// <summary>Stable prefab hash for matching the printer's active recipe.</summary>
	public readonly int PrefabHash;

	/// <summary>Localised player-facing display name.</summary>
	public readonly string DisplayName;

	/// <summary>Internal prefab name (matched as a secondary search target).</summary>
	public readonly string PrefabName;

	/// <summary>Sorting category label (matched as a tertiary search target).</summary>
	public readonly string Category;

	/// <summary><c>true</c> when the printer currently holds enough reagents to print this recipe.</summary>
	public readonly bool Craftable;

	/// <summary>
	/// Initialises a recipe entry snapshot for search and display.
	/// </summary>
	public FabricatorRecipeEntry(
		int index,
		int prefabHash,
		string displayName,
		string prefabName,
		string category,
		bool craftable
	) {
		Index = index;
		PrefabHash = prefabHash;
		DisplayName = displayName ?? string.Empty;
		PrefabName = prefabName ?? string.Empty;
		Category = category ?? string.Empty;
		Craftable = craftable;
	}
}

/// <summary>
/// Single reagent requirement or loaded reagent entry for a printer display.
/// </summary>
internal readonly struct FabricatorReagentLine {
	/// <summary>Localised reagent display name (e.g. Iron).</summary>
	public readonly string Name;

	/// <summary>Compact short symbol or name (e.g. Fe) for tight summary strips.</summary>
	public readonly string ShortName;

	/// <summary>Amount currently loaded in the printer.</summary>
	public readonly double Have;

	/// <summary>Amount required by the recipe (<c>0</c> for loaded-reagent summaries).</summary>
	public readonly double Need;

	/// <summary>Unit string (typically <c>g</c>).</summary>
	public readonly string Unit;

	/// <summary><c>true</c> when loaded quantity meets or exceeds the recipe requirement.</summary>
	public bool IsSatisfied => Have + 0.0001 >= Need;

	/// <summary>
	/// Initialises a reagent line snapshot.
	/// </summary>
	public FabricatorReagentLine(string name, string shortName, double have, double need, string unit = "g") {
		Name = name ?? string.Empty;
		ShortName = string.IsNullOrEmpty(shortName) ? Name : shortName;
		Have = have;
		Need = need;
		Unit = string.IsNullOrEmpty(unit) ? "g" : unit;
	}
}

/// <summary>
/// Pure C# recipe filtering, relevance ranking, and compact metric formatting for the
/// diegetic fabricator WorldSpace terminal.
/// </summary>
internal static class FabricatorRecipeQuery {
	private static readonly char[] TokenSeparators = { ' ', '\t', '-', '_' };

	[ThreadStatic]
	private static List<(FabricatorRecipeEntry Entry, int Rank)> _scoredScratch;

	/// <summary>
	/// Filters <paramref name="all"/> by <paramref name="searchText"/> and <paramref name="craftableOnly"/>,
	/// writing relevance-ranked matches into <paramref name="results"/>.
	/// </summary>
	public static void FilterAndRank(
		IReadOnlyList<FabricatorRecipeEntry> all,
		string searchText,
		bool craftableOnly,
		List<FabricatorRecipeEntry> results
	) {
		if (results == null) {
			throw new ArgumentNullException(nameof(results));
		}
		results.Clear();
		if (all == null || all.Count == 0) {
			return;
		}

		string trimmed = string.IsNullOrWhiteSpace(searchText) ? string.Empty : searchText.Trim();
		if (trimmed.Length == 0) {
			for (int i = 0; i < all.Count; i++) {
				FabricatorRecipeEntry entry = all[i];
				if (!craftableOnly || entry.Craftable) {
					results.Add(entry);
				}
			}
			results.Sort(CompareAlphabetical);
			return;
		}

		bool singleToken = trimmed.IndexOfAny(TokenSeparators) < 0;
		string[] tokens = singleToken
			? null
			: trimmed.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);

		List<(FabricatorRecipeEntry Entry, int Rank)> scored = _scoredScratch ??= new List<(FabricatorRecipeEntry, int)>(all.Count);
		scored.Clear();
		if (scored.Capacity < all.Count) {
			scored.Capacity = all.Count;
		}

		try {
			for (int i = 0; i < all.Count; i++) {
				FabricatorRecipeEntry entry = all[i];
				if (craftableOnly && !entry.Craftable) {
					continue;
				}

				int rank = singleToken
					? ScoreSingleToken(entry, trimmed)
					: ScoreMultiToken(entry, trimmed, tokens);
				if (rank < 0) {
					continue;
				}
				scored.Add((entry, rank));
			}

			scored.Sort(CompareScored);

			if (results.Capacity < scored.Count) {
				results.Capacity = scored.Count;
			}
			for (int i = 0; i < scored.Count; i++) {
				results.Add(scored[i].Entry);
			}
		} finally {
			scored.Clear();
		}
	}

	/// <summary>
	/// Formats a reagent quantity with human-scaled metric units (switching to <c>kg</c> at 1000 g).
	/// </summary>
	public static string FormatAmount(double amount, string unit = "g") {
		if (double.IsNaN(amount) || double.IsInfinity(amount) || amount <= 0.0001) {
			return $"0{(string.IsNullOrEmpty(unit) ? "g" : unit)}";
		}

		string u = string.IsNullOrEmpty(unit) ? "g" : unit;
		if (string.Equals(u, "g", StringComparison.OrdinalIgnoreCase) && amount >= 1000.0) {
			double kg = amount / 1000.0;
			return kg >= 10.0
				? $"{kg.ToString("0.#", CultureInfo.InvariantCulture)}kg"
				: $"{kg.ToString("0.##", CultureInfo.InvariantCulture)}kg";
		}

		if (amount >= 10.0 || Math.Abs(amount - Math.Round(amount)) < 0.05) {
			return $"{Math.Round(amount).ToString("0", CultureInfo.InvariantCulture)}{u}";
		}
		return $"{amount.ToString("0.#", CultureInfo.InvariantCulture)}{u}";
	}

	/// <summary>
	/// Formats an estimated fabrication duration in seconds as a compact string (e.g. <c>4s</c>, <c>1m 15s</c>).
	/// </summary>
	public static string FormatDuration(float seconds) {
		if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0.05f) {
			return "<1s";
		}
		int totalSec = (int)Math.Ceiling(seconds);
		if (totalSec < 60) {
			return $"{totalSec}s";
		}
		int mins = totalSec / 60;
		int rem = totalSec % 60;
		return rem == 0 ? $"{mins}m" : $"{mins}m {rem}s";
	}

	/// <summary>
	/// Builds a single-line summary of the top loaded reagents (e.g. <c>Fe 120g, Cu 40g (+2)</c>).
	/// </summary>
	public static string FormatLoadedSummary(IReadOnlyList<FabricatorReagentLine> loaded, int maxItems = 3) {
		if (loaded == null || loaded.Count == 0) {
			return "Empty";
		}

		int limit = Math.Max(1, maxItems);
		int shown = Math.Min(loaded.Count, limit);
		StringBuilder sb = new(48);
		for (int i = 0; i < shown; i++) {
			if (i > 0) sb.Append(", ");
			sb.Append(loaded[i].ShortName);
			sb.Append(' ');
			sb.Append(FormatAmount(loaded[i].Have, loaded[i].Unit));
		}
		if (loaded.Count > shown) {
			sb.Append(" (+");
			sb.Append(loaded.Count - shown);
			sb.Append(')');
		}
		return sb.ToString();
	}

	/// <summary>
	/// Compares two recipe entries alphabetically by display name, breaking ties by list index.
	/// </summary>
	private static int CompareAlphabetical(FabricatorRecipeEntry a, FabricatorRecipeEntry b) {
		int cmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
		return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
	}

	/// <summary>
	/// Compares two scored recipe entries by rank, then alphabetically by display name, then by index.
	/// </summary>
	private static int CompareScored((FabricatorRecipeEntry Entry, int Rank) a, (FabricatorRecipeEntry Entry, int Rank) b) {
		int cmp = a.Rank.CompareTo(b.Rank);
		return cmp != 0 ? cmp : CompareAlphabetical(a.Entry, b.Entry);
	}

	/// <summary>
	/// Scores a single-token search query without allocating a token array.
	/// </summary>
	private static int ScoreSingleToken(FabricatorRecipeEntry entry, string token) {
		int rank = ScoreToken(entry.DisplayName, entry.PrefabName, entry.Category, token);
		return rank == 1 ? 0 : rank;
	}

	/// <summary>
	/// Returns a non-negative relevance rank (lower is better) if <paramref name="entry"/> matches all
	/// search <paramref name="tokens"/>, or <c>-1</c> if excluded.
	/// </summary>
	private static int ScoreMultiToken(FabricatorRecipeEntry entry, string fullQuery, string[] tokens) {
		if (tokens.Length == 0) {
			return 0;
		}

		string display = entry.DisplayName;
		string prefab = entry.PrefabName;
		string category = entry.Category;

		int worstRank = 0;
		for (int i = 0; i < tokens.Length; i++) {
			int tokRank = ScoreToken(display, prefab, category, tokens[i]);
			if (tokRank < 0) {
				return -1;
			}
			if (tokRank > worstRank) {
				worstRank = tokRank;
			}
		}

		if (display.StartsWith(fullQuery, StringComparison.OrdinalIgnoreCase)) {
			return 0;
		}
		return worstRank;
	}

	/// <summary>
	/// Scores a single search token against display name, prefab name, and category.
	/// </summary>
	private static int ScoreToken(string display, string prefab, string category, string token) {
		int idx = display.IndexOf(token, StringComparison.OrdinalIgnoreCase);
		if (idx == 0) return 1;
		if (idx > 0) {
			char prev = display[idx - 1];
			bool wordStart = prev == ' ' || prev == '-' || prev == '_' || prev == '(';
			return wordStart ? 2 : 3;
		}
		if (prefab.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) {
			return 4;
		}
		if (category.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) {
			return 5;
		}
		return -1;
	}
}
