// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;

namespace DelightfulDiegetics.Boards;

/// <summary>Category filter scope for the Sorter Motherboard searchable filter picker.</summary>
internal enum SorterFilterScope : byte {
	All,
	Categories,
	Items
}

/// <summary>Lightweight searchable entry describing one option in <c>ScreenFilter.OptionData</c>.</summary>
internal readonly struct SorterOptionEntry {
	/// <summary>Index into <c>ScreenFilter.OptionData</c>.</summary>
	public readonly int OptionIndex;

	/// <summary>Raw option label as stored in <c>ScreenFilter.OptionData</c>.</summary>
	public readonly string Label;

	/// <summary><c>true</c> for slot-class category filters, <c>false</c> for specific item prefabs.</summary>
	public readonly bool IsCategory;

	/// <summary>Creates a searchable sorter option entry.</summary>
	public SorterOptionEntry(int optionIndex, string label, bool isCategory) {
		OptionIndex = optionIndex;
		Label = label ?? string.Empty;
		IsCategory = isCategory;
	}
}

/// <summary>
/// Pure, Unity-free search, ranking, and formatting helpers for <c>SorterMotherboard</c> and
/// <c>LogicMotherboard</c> UIKit screens.
/// </summary>
internal static class MotherboardFormatting {
	/// <summary>
	/// Filters and ranks <paramref name="entries"/> against <paramref name="query"/> and <paramref name="scope"/>,
	/// writing matching option indices into <paramref name="results"/> in best-match order
	/// (exact match > prefix > word boundary > substring > alphabetical; when empty, categories precede items).
	/// </summary>
	public static void FilterSorterOptions(
		IReadOnlyList<SorterOptionEntry> entries,
		string query,
		SorterFilterScope scope,
		List<int> results,
		int maxResults = 80
	) {
		results.Clear();
		if (entries == null || entries.Count == 0 || maxResults <= 0) {
			return;
		}

		string trimmed = string.IsNullOrWhiteSpace(query) ? string.Empty : query.Trim();
		string[] tokens = trimmed.Length > 0
			? trimmed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
			: Array.Empty<string>();

		if (tokens.Length == 0) {
			// Default browse order: categories first, then items, preserving source order.
			if (scope != SorterFilterScope.Items) {
				for (int i = 0; i < entries.Count && results.Count < maxResults; i++) {
					if (entries[i].IsCategory) {
						results.Add(entries[i].OptionIndex);
					}
				}
			}
			if (scope != SorterFilterScope.Categories) {
				for (int i = 0; i < entries.Count && results.Count < maxResults; i++) {
					if (!entries[i].IsCategory) {
						results.Add(entries[i].OptionIndex);
					}
				}
			}
			return;
		}

		List<(int Index, int Rank, string Label)> scored = new(Math.Min(entries.Count, 128));
		for (int i = 0; i < entries.Count; i++) {
			SorterOptionEntry entry = entries[i];
			if (scope == SorterFilterScope.Categories && !entry.IsCategory) continue;
			if (scope == SorterFilterScope.Items && entry.IsCategory) continue;

			int rank = ScoreLabel(entry.Label, trimmed, tokens);
			if (rank >= 0) {
				scored.Add((entry.OptionIndex, rank, entry.Label));
			}
		}

		scored.Sort((a, b) => {
			int cmp = a.Rank.CompareTo(b.Rank);
			if (cmp != 0) return cmp;
			cmp = string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
			return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
		});

		int limit = Math.Min(scored.Count, maxResults);
		for (int i = 0; i < limit; i++) {
			results.Add(scored[i].Index);
		}
	}

	/// <summary>Formats a Sorter mode enum value (0 = Split, 1 = Filter, 2 = Logic) into a short uppercase label.</summary>
	public static string FormatSorterMode(int modeValue) => modeValue switch {
		0 => "SPLIT",
		1 => "FILTER",
		2 => "LOGIC",
		_ => "UNKNOWN"
	};

	/// <summary>Strips vanilla <c>*Category*</c> asterisks from a category filter label for clean display.</summary>
	public static string FormatFilterLabel(string rawLabel, bool isCategory) {
		if (string.IsNullOrWhiteSpace(rawLabel)) {
			return "-";
		}
		string trimmed = rawLabel.Trim();
		if (isCategory && trimmed.Length >= 2 && trimmed[0] == '*' && trimmed[trimmed.Length - 1] == '*') {
			return trimmed.Substring(1, trimmed.Length - 2).Trim();
		}
		return trimmed;
	}

	/// <summary>Parses a user-entered numeric string using invariant culture, returning <c>true</c> on success.</summary>
	public static bool TryParseNumericInput(string text, out double value) {
		if (string.IsNullOrWhiteSpace(text)) {
			value = 0.0;
			return false;
		}
		string cleaned = text.Trim().Replace(',', '.');
		return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
			&& !double.IsNaN(value)
			&& !double.IsInfinity(value);
	}

	/// <summary>Formats a compact subtitle for a Logic state row (e.g. <c>2C / 1A</c>).</summary>
	public static string FormatStateCounts(int conditionCount, int actionCount) =>
		$"{Math.Max(0, conditionCount)}C / {Math.Max(0, actionCount)}A";

	/// <summary>Scores a label against all query tokens; returns -1 on mismatch or 0..4 from exact to multi-token match.</summary>
	private static int ScoreLabel(string label, string fullQuery, string[] tokens) {
		if (string.IsNullOrEmpty(label)) {
			return -1;
		}

		// Strip surrounding '*' when scoring category labels so "ore" exact-matches "*Ore*".
		string clean = label.Length >= 2 && label[0] == '*' && label[label.Length - 1] == '*'
			? label.Substring(1, label.Length - 2)
			: label;

		for (int i = 0; i < tokens.Length; i++) {
			if (clean.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) < 0) {
				return -1;
			}
		}

		if (string.Equals(clean, fullQuery, StringComparison.OrdinalIgnoreCase)) {
			return 0;
		}
		if (clean.StartsWith(fullQuery, StringComparison.OrdinalIgnoreCase)) {
			return 1;
		}
		int idx = clean.IndexOf(fullQuery, StringComparison.OrdinalIgnoreCase);
		if (idx > 0 && (clean[idx - 1] == ' ' || clean[idx - 1] == '-' || clean[idx - 1] == '_')) {
			return 2;
		}
		if (idx >= 0) {
			return 3;
		}
		return 4;
	}
}
