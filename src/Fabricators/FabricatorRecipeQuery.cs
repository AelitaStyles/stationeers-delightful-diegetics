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
			FilterUnfiltered(all, craftableOnly, results);
			return;
		}

		string[] tokens = trimmed.IndexOfAny(TokenSeparators) < 0
			? null
			: trimmed.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);

		List<(FabricatorRecipeEntry Entry, int Rank)> scored = AcquireScratch(all.Count);
		try {
			ScoreMatchingEntries(all, trimmed, tokens, craftableOnly, scored);
			scored.Sort(CompareScored);
			CopyScoredResults(scored, results);
		} finally {
			scored.Clear();
		}
	}

	/// <summary>
	/// Formats a reagent quantity with human-scaled metric units (switching to <c>kg</c> at 1000 g).
	/// </summary>
	public static string FormatAmount(double amount, string unit = "g") {
		string u = string.IsNullOrEmpty(unit) ? "g" : unit;
		if (IsZeroOrInvalid(amount)) {
			return $"0{u}";
		}
		if (string.Equals(u, "g", StringComparison.OrdinalIgnoreCase) && amount >= 1000.0) {
			return FormatKilograms(amount);
		}

		bool whole = amount >= 10.0 || Math.Abs(amount - Math.Round(amount)) < 0.05;
		return whole
			? $"{Math.Round(amount).ToString("0", CultureInfo.InvariantCulture)}{u}"
			: $"{amount.ToString("0.#", CultureInfo.InvariantCulture)}{u}";
	}

	/// <summary>Returns <c>true</c> when <paramref name="amount"/> is non-finite or effectively zero.</summary>
	private static bool IsZeroOrInvalid(double amount) =>
		double.IsNaN(amount) || double.IsInfinity(amount) || amount <= 0.0001;

	/// <summary>Formats a gram quantity of at least 1 kg using human-scaled kilogram precision.</summary>
	private static string FormatKilograms(double grams) {
		double kg = grams / 1000.0;
		string fmt = kg >= 10.0 ? "0.#" : "0.##";
		return $"{kg.ToString(fmt, CultureInfo.InvariantCulture)}kg";
	}

	/// <summary>Populates <paramref name="results"/> alphabetically when no search query is active.</summary>
	private static void FilterUnfiltered(
		IReadOnlyList<FabricatorRecipeEntry> all,
		bool craftableOnly,
		List<FabricatorRecipeEntry> results
	) {
		for (int i = 0; i < all.Count; i++) {
			FabricatorRecipeEntry entry = all[i];
			if (!craftableOnly || entry.Craftable) {
				results.Add(entry);
			}
		}
		results.Sort(CompareAlphabetical);
	}

	/// <summary>Returns the thread-local scratch buffer sized for at least <paramref name="capacity"/> items.</summary>
	private static List<(FabricatorRecipeEntry Entry, int Rank)> AcquireScratch(int capacity) {
		List<(FabricatorRecipeEntry Entry, int Rank)> scored = _scoredScratch ??= new List<(FabricatorRecipeEntry, int)>(capacity);
		scored.Clear();
		if (scored.Capacity < capacity) {
			scored.Capacity = capacity;
		}
		return scored;
	}

	/// <summary>Scores all matching entries into <paramref name="scored"/>.</summary>
	private static void ScoreMatchingEntries(
		IReadOnlyList<FabricatorRecipeEntry> all,
		string trimmed,
		string[] tokens,
		bool craftableOnly,
		List<(FabricatorRecipeEntry Entry, int Rank)> scored
	) {
		for (int i = 0; i < all.Count; i++) {
			FabricatorRecipeEntry entry = all[i];
			if (craftableOnly && !entry.Craftable) {
				continue;
			}

			int rank = tokens == null
				? ScoreSingleToken(entry, trimmed)
				: ScoreMultiToken(entry, trimmed, tokens);
			if (rank >= 0) {
				scored.Add((entry, rank));
			}
		}
	}

	/// <summary>Copies sorted entries from <paramref name="scored"/> into <paramref name="results"/>.</summary>
	private static void CopyScoredResults(
		List<(FabricatorRecipeEntry Entry, int Rank)> scored,
		List<FabricatorRecipeEntry> results
	) {
		if (results.Capacity < scored.Count) {
			results.Capacity = scored.Count;
		}
		for (int i = 0; i < scored.Count; i++) {
			results.Add(scored[i].Entry);
		}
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

/// <summary>
/// Presets and cycling helpers for the fabricator monitor's print-quantity specifier button
/// (<c>INF</c> for continuous printing, or finite counts <c>x1..x50</c>).
/// </summary>
internal static class FabricatorPrintQuantity {
	/// <summary>Default quantity index (<c>INF</c>) on newly mounted screens.</summary>
	public const int DefaultIndex = 0;

	private static readonly int[] Presets = { 0, 1, 2, 3, 4, 5, 10, 20, 50 };
	private static readonly string[] Labels = { "INF", "x1", "x2", "x3", "x4", "x5", "x10", "x20", "x50" };

	/// <summary>Total number of selectable quantity presets.</summary>
	public static int Count => Presets.Length;

	/// <summary>Advances <paramref name="index"/> to the next quantity preset, wrapping around.</summary>
	public static int NextIndex(int index) {
		int clamped = NormalizeIndex(index);
		return (clamped + 1) % Presets.Length;
	}

	/// <summary>Returns the unit count for <paramref name="index"/> (<c>0</c> means continuous/infinite).</summary>
	public static int GetCount(int index) => Presets[NormalizeIndex(index)];

	/// <summary>Returns the ASCII-safe button label for <paramref name="index"/>.</summary>
	public static string GetLabel(int index) => Labels[NormalizeIndex(index)];

	private static int NormalizeIndex(int index) =>
		(index >= 0 && index < Presets.Length) ? index : DefaultIndex;
}
