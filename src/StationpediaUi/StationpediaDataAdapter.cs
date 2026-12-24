// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
using UnityEngine;

namespace DelightfulDiegetics.StationpediaUi;

/// <summary>
/// Regex-based rich-text stripping and clickable link extraction for Stationpedia content.
/// </summary>
internal static class StationpediaTextParser {
	private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(150);
	private static readonly Regex RichTagRegex = new("<[^>]+>", RegexOptions.Compiled, RegexTimeout);
	private static readonly Regex LinkMacroRegex = new(@"\{LINK:([^;}\]]+)(?:;([^}\]]+))?\}", RegexOptions.Compiled | RegexOptions.IgnoreCase, RegexTimeout);
	private static readonly Regex TmpLinkRegex = new(@"<link=""?([^"">]+)""?>(.*?)</link>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline, RegexTimeout);

	/// <summary>Strips rich-text angle-bracket tags from <paramref name="raw"/>.</summary>
	public static string StripRichTags(string raw) {
		if (string.IsNullOrEmpty(raw)) return string.Empty;
		return raw.IndexOf('<') < 0 ? raw.Trim() : RichTagRegex.Replace(raw, string.Empty).Trim();
	}

	/// <summary>
	/// Extracts clickable <c>{LINK:Key;Label}</c> and <c>&lt;link="Key"&gt;Label&lt;/link&gt;</c>
	/// references and returns clean display text alongside extracted links.
	/// </summary>
	public static string CleanTextAndExtractLinks(
		string raw,
		List<(string key, string label)> linksOut,
		Func<string, string> resolveLinkLabel
	) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return string.Empty;
		}

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		string processed = ReplaceLinkMacros(raw, linksOut, seen, resolveLinkLabel);
		processed = ReplaceTmpLinks(processed, linksOut, seen, resolveLinkLabel);
		return processed.Trim();
	}

	private static string ReplaceLinkMacros(
		string input,
		List<(string key, string label)> linksOut,
		HashSet<string> seen,
		Func<string, string> resolveLinkLabel
	) {
		return LinkMacroRegex.Replace(input, match => {
			string key = match.Groups[1].Value.Trim();
			string label = match.Groups[2].Success && !string.IsNullOrWhiteSpace(match.Groups[2].Value)
				? match.Groups[2].Value.Trim()
				: resolveLinkLabel(key);
			TryRecordLink(linksOut, seen, key, label);
			return $"<link=\"{key}\"><color=#F2A359>{label}</color></link>";
		});
	}

	private static string ReplaceTmpLinks(
		string input,
		List<(string key, string label)> linksOut,
		HashSet<string> seen,
		Func<string, string> resolveLinkLabel
	) {
		return TmpLinkRegex.Replace(input, match => {
			string key = match.Groups[1].Value.Trim();
			string inner = match.Groups[2].Value;
			string label = StripRichTags(inner);
			if (string.IsNullOrEmpty(label)) {
				label = resolveLinkLabel(key);
			}
			TryRecordLink(linksOut, seen, key, label);
			return $"<link=\"{key}\">{inner}</link>";
		});
	}

	private static void TryRecordLink(
		List<(string key, string label)> linksOut,
		HashSet<string> seen,
		string key,
		string label
	) {
		if (linksOut != null && !string.IsNullOrEmpty(key) && seen.Add(key)) {
			linksOut.Add((key, label));
		}
	}
}

/// <summary>
/// Unified Stationpedia query, ranking, category, and link-resolution adapter combining
/// vanilla <see cref="Stationpedia"/> data with optional <see cref="StationpediaAscendedCompat"/> enhancements.
/// </summary>
internal static class StationpediaDataAdapter {
	private static Dictionary<string, List<StationpediaPage>> _categoryPagesCache;
	private static int _cachedPageCount = -1;

	/// <summary>
	/// Clears cached category groupings on world or prefab teardown.
	/// </summary>
	public static void ClearCaches() {
		_categoryPagesCache = null;
		_cachedPageCount = -1;
	}

	/// <summary>
	/// Looks up a Stationpedia page by key (case-insensitive fallback).
	/// </summary>
	public static StationpediaPage FindPage(string key) {
		if (string.IsNullOrEmpty(key)) {
			return null;
		}
		if (Stationpedia.Instance != null) {
			StationpediaPage page = Stationpedia.Instance.GetPage(key);
			if (page != null) {
				return page;
			}
		}

		List<StationpediaPage> pages = Stationpedia.StationpediaPages;
		if (pages == null) return null;

		return FindPageByExactKey(pages, key) ?? FindPageByThingKeyOrPrefab(pages, key);
	}

	/// <summary>
	/// Finds the exact Stationpedia page for an in-world <see cref="Thing"/> by prefab key or exact display title.
	/// Returns <c>null</c> when no exact page exists so callers can fall back to a search view.
	/// </summary>
	public static StationpediaPage FindPageForThing(Thing thing) {
		if (thing == null) return null;

		if (!string.IsNullOrEmpty(thing.PrefabName)) {
			StationpediaPage exact = FindPage("Thing" + thing.PrefabName) ?? FindPage(thing.PrefabName);
			if (exact != null) return exact;
		}

		string displayName = thing.SourcePrefab != null ? thing.SourcePrefab.DisplayName : thing.DisplayName;
		return FindPageByCleanTitle(displayName);
	}

	/// <summary>
	/// Resolves the icon sprite for <paramref name="page"/> from custom sprites, prefab thumbnails, or gas thumbnails.
	/// </summary>
	public static Sprite ResolvePageIcon(StationpediaPage page) {
		if (page == null) return null;
		if (page.CustomSpriteToUse != null) {
			return page.CustomSpriteToUse;
		}
		if (!string.IsNullOrEmpty(page.PrefabName)) {
			Thing prefab = Prefab.Find<Thing>(page.PrefabName);
			if (prefab != null && prefab.Thumbnail != null) {
				return prefab.Thumbnail;
			}
		}
		if (page.GasType != 0
			&& Stationpedia.Instance != null
			&& Stationpedia.GetGasThumbnail(page.GasType.ToString(), out Sprite gasThumb)
			&& gasThumb != null) {
			return gasThumb;
		}
		return null;
	}

	/// <summary>
	/// Returns the page title stripped of rich-text tags.
	/// </summary>
	public static string GetCleanTitle(StationpediaPage page) {
		if (page == null) return string.Empty;
		string raw = !string.IsNullOrWhiteSpace(page.Title) ? page.Title : page.Key ?? string.Empty;
		return StationpediaTextParser.StripRichTags(raw);
	}

	/// <summary>
	/// Resolves the display category name for <paramref name="page"/>.
	/// </summary>
	public static string GetCategoryName(StationpediaPage page) {
		if (page == null) return "Other";
		if (page.PageCustomCategories is { Count: > 0 } && !string.IsNullOrWhiteSpace(page.PageCustomCategories[0])) {
			return page.PageCustomCategories[0];
		}
		if (!string.IsNullOrEmpty(page.PrefabName)) {
			Thing prefab = Prefab.Find<Thing>(page.PrefabName);
			string cat = prefab != null ? prefab.GetStationpediaCategory() : null;
			if (!string.IsNullOrWhiteSpace(cat)) {
				return cat;
			}
		}
		if (page.GasType != 0) return "Gases";
		if (!string.IsNullOrEmpty(page.ReagentsType)) return "Reagents";
		return "General";
	}

	/// <summary>Returns all registered Stationpedia guide pages, including Stationpedia Ascended JSON guides.</summary>
	public static IReadOnlyList<StationpediaPage> GetGuidePages() => StationpediaCatalogProvider.GetGuidePages();

	/// <summary>Returns all universe lore and faction pages.</summary>
	public static IReadOnlyList<StationpediaPage> GetLorePages() => StationpediaCatalogProvider.GetLorePages();

	/// <summary>Returns all Stationpedia Ascended game mechanics pages.</summary>
	public static IReadOnlyList<StationpediaPage> GetGameMechanicsPages() => StationpediaCatalogProvider.GetGameMechanicsPages();

	/// <summary>Returns <c>true</c> if the Survival Manual page is present.</summary>
	public static bool HasSurvivalManual() => FindPage("SurvivalManual") != null;

	/// <summary>Returns the curated Home page category buttons from <see cref="Stationpedia.HomePageOverrides"/>.</summary>
	public static List<HomeCategoryCard> GetHomeCategoryCards() => StationpediaCatalogProvider.GetHomeCategoryCards();

	/// <summary>
	/// Returns all non-system Stationpedia pages grouped and sorted by category (cached until page count changes).
	/// </summary>
	public static Dictionary<string, List<StationpediaPage>> GetCategories() {
		List<StationpediaPage> pages = Stationpedia.StationpediaPages;
		if (pages == null) {
			return new Dictionary<string, List<StationpediaPage>>();
		}

		if (_categoryPagesCache != null && _cachedPageCount == pages.Count) {
			return _categoryPagesCache;
		}

		Dictionary<string, List<StationpediaPage>> map = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage page = pages[i];
			if (!IsSearchablePage(page)) continue;

			string category = GetCategoryName(page);
			if (!map.TryGetValue(category, out List<StationpediaPage> bucket)) {
				bucket = new List<StationpediaPage>();
				map[category] = bucket;
			}
			bucket.Add(page);
		}

		foreach (List<StationpediaPage> bucket in map.Values) {
			bucket.Sort((a, b) => string.Compare(GetCleanTitle(a), GetCleanTitle(b), StringComparison.OrdinalIgnoreCase));
		}

		_categoryPagesCache = map;
		_cachedPageCount = pages.Count;
		return map;
	}

	/// <summary>
	/// Smart ranked search matching Stationpedia Ascended's priority buckets
	/// (ExactTitle -> TitleStartsWith -> TitleContains -> DescriptionContains), grouped by category.
	/// </summary>
	public static List<SearchGroup> Search(string query, int maxResults = 60) =>
		StationpediaSearchEngine.Search(query, maxResults);

	/// <summary>
	/// Extracts clickable <c>{LINK:Key;Label}</c> and <c>&lt;link="Key"&gt;Label&lt;/link&gt;</c>
	/// references from Stationpedia / Ascended text and returns a clean display string alongside links.
	/// </summary>
	public static string CleanTextAndExtractLinks(string raw, List<(string key, string label)> linksOut) =>
		StationpediaTextParser.CleanTextAndExtractLinks(raw, linksOut, ResolveLinkLabel);

	private static StationpediaPage FindPageByExactKey(List<StationpediaPage> pages, string key) {
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage p = pages[i];
			if (p != null && string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)) {
				return p;
			}
		}
		return null;
	}

	private static StationpediaPage FindPageByThingKeyOrPrefab(List<StationpediaPage> pages, string key) {
		string thingKey = "Thing" + key;
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage p = pages[i];
			if (p != null && (string.Equals(p.Key, thingKey, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(p.PrefabName, key, StringComparison.OrdinalIgnoreCase))) {
				return p;
			}
		}
		return null;
	}

	private static StationpediaPage FindPageByCleanTitle(string displayName) {
		List<StationpediaPage> pages = Stationpedia.StationpediaPages;
		if (string.IsNullOrWhiteSpace(displayName) || pages == null) {
			return null;
		}

		string trimmed = displayName.Trim();
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage page = pages[i];
			if (IsSearchablePage(page) && string.Equals(GetCleanTitle(page), trimmed, StringComparison.OrdinalIgnoreCase)) {
				return page;
			}
		}
		return null;
	}

	private static string ResolveLinkLabel(string key) {
		StationpediaPage page = FindPage(key);
		return page != null ? GetCleanTitle(page) : key;
	}

	/// <summary>Returns <c>true</c> if <paramref name="page"/> should appear in Stationpedia search results.</summary>
	internal static bool IsSearchablePage(StationpediaPage page) =>
		page != null && !string.IsNullOrWhiteSpace(page.Key) && !IsSpecialSystemPage(page.Key);

	private static bool IsSpecialSystemPage(string key) =>
		key is "Home" or "Search" or "Lore" or "Guides";
}

/// <summary>Resolves curated Stationpedia guide, lore, mechanics, and home-category catalogues.</summary>
internal static class StationpediaCatalogProvider {
	/// <summary>Returns all registered Stationpedia guide pages, including Ascended JSON guides.</summary>
	public static IReadOnlyList<StationpediaPage> GetGuidePages() {
		StationpediaAscendedCompat.EnsureGuidesRegistered();
		return ResolvePageKeys(Stationpedia.GuidesPages);
	}

	/// <summary>Returns all universe lore and faction pages.</summary>
	public static IReadOnlyList<StationpediaPage> GetLorePages() {
		List<string> keys = new();
		if (Stationpedia.LorePages != null) {
			keys.AddRange(Stationpedia.LorePages);
		}

		keys.Add("Factions");
		foreach (LoreFactions faction in Enum.GetValues(typeof(LoreFactions))) {
			if (faction == 0) continue;
			keys.Add(faction.ToString());
		}
		return ResolvePageKeys(keys);
	}

	/// <summary>Returns all Stationpedia Ascended game mechanics pages.</summary>
	public static IReadOnlyList<StationpediaPage> GetGameMechanicsPages() =>
		ResolvePageKeys(StationpediaAscendedCompat.GetGameMechanicsPages());

	/// <summary>Returns curated Home page category buttons from <see cref="Stationpedia.HomePageOverrides"/>.</summary>
	public static List<HomeCategoryCard> GetHomeCategoryCards() {
		List<HomeCategoryCard> cards = new();
		List<SPDAHomePageButtonOverride> overrides = Stationpedia.HomePageOverrides;
		if (overrides == null) return cards;

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < overrides.Count; i++) {
			if (TryBuildHomeCategoryCard(overrides[i], seen, out HomeCategoryCard card)) {
				cards.Add(card);
			}
		}
		return cards;
	}

	private static bool TryBuildHomeCategoryCard(
		SPDAHomePageButtonOverride ov,
		HashSet<string> seen,
		out HomeCategoryCard card
	) {
		card = null;
		if (ov == null || string.IsNullOrWhiteSpace(ov.LinkedPageKey) || !seen.Add(ov.LinkedPageKey)) {
			return false;
		}

		StationpediaPage page = StationpediaDataAdapter.FindPage(ov.LinkedPageKey);
		if (page == null) return false;

		Sprite icon = ov.Prefab != null && ov.Prefab.ButtonImage != null && ov.Prefab.ButtonImage.sprite != null
			? ov.Prefab.ButtonImage.sprite
			: StationpediaDataAdapter.ResolvePageIcon(page);

		card = new HomeCategoryCard {
			PageKey = page.Key,
			Title = StationpediaDataAdapter.GetCleanTitle(page),
			Icon = icon
		};
		return true;
	}

	private static List<StationpediaPage> ResolvePageKeys(IReadOnlyList<string> keys) {
		List<StationpediaPage> result = new();
		if (keys == null || keys.Count == 0) return result;

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < keys.Count; i++) {
			string key = keys[i];
			if (string.IsNullOrEmpty(key) || !seen.Add(key)) continue;
			StationpediaPage page = StationpediaDataAdapter.FindPage(key);
			if (page != null) result.Add(page);
		}
		return result;
	}
}

/// <summary>Ranked, category-grouped search engine for Stationpedia pages.</summary>
internal static class StationpediaSearchEngine {
	/// <summary>Searches all non-system Stationpedia pages and groups top matches by category.</summary>
	public static List<SearchGroup> Search(string query, int maxResults = 60) {
		List<StationpediaPage> pages = Stationpedia.StationpediaPages;
		if (string.IsNullOrWhiteSpace(query) || pages == null) {
			return new List<SearchGroup>();
		}

		string trimmed = query.Trim();
		List<(StationpediaPage page, int rank, string title)> matches = CollectRankedMatches(pages, trimmed);
		matches.Sort(CompareSearchMatches);
		if (matches.Count > maxResults) {
			matches.RemoveRange(maxResults, matches.Count - maxResults);
		}
		return GroupMatchesByCategory(matches);
	}

	private static List<(StationpediaPage page, int rank, string title)> CollectRankedMatches(
		List<StationpediaPage> pages,
		string query
	) {
		List<(StationpediaPage page, int rank, string title)> matches = new();
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage page = pages[i];
			if (!StationpediaDataAdapter.IsSearchablePage(page)) continue;

			string title = StationpediaDataAdapter.GetCleanTitle(page);
			if (string.IsNullOrEmpty(title)) continue;

			int rank = ComputeSearchRank(page, title, query);
			if (rank >= 0) {
				matches.Add((page, rank, title));
			}
		}
		return matches;
	}

	private static int ComputeSearchRank(StationpediaPage page, string title, string query) {
		if (string.Equals(title, query, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(page.PrefabName, query, StringComparison.OrdinalIgnoreCase)) {
			return 0;
		}
		if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
		if (title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 2;

		string desc = page.Description ?? page.Parsed ?? page.Text;
		if (!string.IsNullOrEmpty(desc) && desc.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) {
			return 3;
		}
		return -1;
	}

	private static int CompareSearchMatches(
		(StationpediaPage page, int rank, string title) a,
		(StationpediaPage page, int rank, string title) b
	) {
		int r = a.rank.CompareTo(b.rank);
		return r != 0 ? r : string.Compare(a.title, b.title, StringComparison.OrdinalIgnoreCase);
	}

	private static List<SearchGroup> GroupMatchesByCategory(List<(StationpediaPage page, int rank, string title)> matches) {
		List<SearchGroup> groups = new();
		Dictionary<string, SearchGroup> byCategory = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < matches.Count; i++) {
			StationpediaPage page = matches[i].page;
			string category = StationpediaDataAdapter.GetCategoryName(page);
			if (!byCategory.TryGetValue(category, out SearchGroup group)) {
				group = new SearchGroup { Category = category };
				byCategory[category] = group;
				groups.Add(group);
			}
			group.Pages.Add(page);
		}
		return groups;
	}
}

/// <summary>
/// A category-grouped bucket of Stationpedia search matches.
/// </summary>
internal sealed class SearchGroup {
	public string Category;
	public List<StationpediaPage> Pages { get; } = new();
}

/// <summary>
/// A curated Home page category card resolved from <see cref="Stationpedia.HomePageOverrides"/>.
/// </summary>
internal sealed class HomeCategoryCard {
	public string PageKey;
	public string Title;
	public Sprite Icon;
}
