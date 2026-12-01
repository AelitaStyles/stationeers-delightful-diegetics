// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Unified Stationpedia query, ranking, category, and link-resolution adapter combining
/// vanilla <see cref="Stationpedia"/> data with optional <see cref="StationpediaAscendedCompat"/> enhancements.
/// </summary>
internal static class StationpediaDataAdapter {
	private static readonly Regex RichTagRegex = new("<[^>]+>", RegexOptions.Compiled);
	private static readonly Regex LinkMacroRegex = new(@"\{LINK:([^;}\]]+)(?:;([^}\]]+))?\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
	private static readonly Regex TmpLinkRegex = new(@"<link=""?([^"">]+)""?>(.*?)</link>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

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

		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage p = pages[i];
			if (p != null && string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)) {
				return p;
			}
		}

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
		List<StationpediaPage> pages = Stationpedia.StationpediaPages;
		if (!string.IsNullOrWhiteSpace(displayName) && pages != null) {
			string trimmed = displayName.Trim();
			for (int i = 0; i < pages.Count; i++) {
				StationpediaPage page = pages[i];
				if (page == null || string.IsNullOrWhiteSpace(page.Key) || IsSpecialSystemPage(page.Key)) {
					continue;
				}
				if (string.Equals(GetCleanTitle(page), trimmed, StringComparison.OrdinalIgnoreCase)) {
					return page;
				}
			}
		}
		return null;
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
		if (page.GasType != 0 && Stationpedia.Instance != null) {
			if (Stationpedia.GetGasThumbnail(page.GasType.ToString(), out Sprite gasThumb) && gasThumb != null) {
				return gasThumb;
			}
		}
		return null;
	}

	/// <summary>
	/// Returns the page title stripped of rich-text tags.
	/// </summary>
	public static string GetCleanTitle(StationpediaPage page) {
		if (page == null) return string.Empty;
		string raw = !string.IsNullOrWhiteSpace(page.Title) ? page.Title : page.Key ?? string.Empty;
		return raw.IndexOf('<') < 0 ? raw.Trim() : RichTagRegex.Replace(raw, string.Empty).Trim();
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
			if (prefab != null) {
				string cat = prefab.GetStationpediaCategory();
				if (!string.IsNullOrWhiteSpace(cat)) {
					return cat;
				}
			}
		}
		if (page.GasType != 0) return "Gases";
		if (!string.IsNullOrEmpty(page.ReagentsType)) return "Reagents";
		return "General";
	}

	/// <summary>
	/// Returns all registered Stationpedia guide pages, including Stationpedia Ascended JSON guides.
	/// </summary>
	public static IReadOnlyList<StationpediaPage> GetGuidePages() {
		StationpediaAscendedCompat.EnsureGuidesRegistered();
		return ResolvePageKeys(Stationpedia.GuidesPages);
	}

	/// <summary>
	/// Returns all universe lore and faction pages.
	/// </summary>
	public static IReadOnlyList<StationpediaPage> GetLorePages() {
		List<string> keys = new();
		if (Stationpedia.LorePages != null) {
			keys.AddRange(Stationpedia.LorePages);
		}

		// Vanilla Stationeers populates faction lore via LoreFactions enum rather than LorePages.
		keys.Add("Factions");
		foreach (LoreFactions faction in Enum.GetValues(typeof(LoreFactions))) {
			if (faction == 0) continue;
			keys.Add(faction.ToString());
		}

		return ResolvePageKeys(keys);
	}

	/// <summary>
	/// Returns all Stationpedia Ascended game mechanics pages.
	/// </summary>
	public static IReadOnlyList<StationpediaPage> GetGameMechanicsPages() {
		return ResolvePageKeys(StationpediaAscendedCompat.GetGameMechanicsPages());
	}

	/// <summary>
	/// Returns <c>true</c> if the Survival Manual page is present.
	/// </summary>
	public static bool HasSurvivalManual() {
		return FindPage("SurvivalManual") != null;
	}

	/// <summary>
	/// Returns the curated Home page category buttons from <see cref="Stationpedia.HomePageOverrides"/>
	/// (Ores, Ingots, Fabricators, Structure Kits, Gases, Reagents, Atmospherics, Electronics, etc.).
	/// </summary>
	public static List<HomeCategoryCard> GetHomeCategoryCards() {
		List<HomeCategoryCard> cards = new();
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

		if (Stationpedia.HomePageOverrides != null) {
			for (int i = 0; i < Stationpedia.HomePageOverrides.Count; i++) {
				SPDAHomePageButtonOverride ov = Stationpedia.HomePageOverrides[i];
				if (ov == null || string.IsNullOrWhiteSpace(ov.LinkedPageKey)) continue;
				if (!seen.Add(ov.LinkedPageKey)) continue;

				StationpediaPage page = FindPage(ov.LinkedPageKey);
				if (page == null) continue;

				Sprite icon = ov.Prefab != null && ov.Prefab.ButtonImage != null && ov.Prefab.ButtonImage.sprite != null
					? ov.Prefab.ButtonImage.sprite
					: ResolvePageIcon(page);

				cards.Add(new HomeCategoryCard {
					PageKey = page.Key,
					Title = GetCleanTitle(page),
					Icon = icon
				});
			}
		}

		return cards;
	}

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
			if (page == null || string.IsNullOrWhiteSpace(page.Key)) continue;
			if (IsSpecialSystemPage(page.Key)) continue;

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
	public static List<SearchGroup> Search(string query, int maxResults = 60) {
		List<SearchGroup> groups = new();
		if (string.IsNullOrWhiteSpace(query) || Stationpedia.StationpediaPages == null) {
			return groups;
		}

		string trimmed = query.Trim();
		List<(StationpediaPage page, int rank, string title)> matches = new();

		List<StationpediaPage> pages = Stationpedia.StationpediaPages;
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage page = pages[i];
			if (page == null || string.IsNullOrWhiteSpace(page.Key) || IsSpecialSystemPage(page.Key)) {
				continue;
			}

			string title = GetCleanTitle(page);
			if (string.IsNullOrEmpty(title)) continue;

			int rank = -1;
			if (string.Equals(title, trimmed, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(page.PrefabName, trimmed, StringComparison.OrdinalIgnoreCase)) {
				rank = 0;
			} else if (title.StartsWith(trimmed, StringComparison.OrdinalIgnoreCase)) {
				rank = 1;
			} else if (title.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) {
				rank = 2;
			} else {
				string desc = page.Description ?? page.Parsed ?? page.Text;
				if (!string.IsNullOrEmpty(desc) && desc.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) {
					rank = 3;
				}
			}

			if (rank >= 0) {
				matches.Add((page, rank, title));
			}
		}

		matches.Sort((a, b) => {
			int r = a.rank.CompareTo(b.rank);
			if (r != 0) return r;
			return string.Compare(a.title, b.title, StringComparison.OrdinalIgnoreCase);
		});

		if (matches.Count > maxResults) {
			matches.RemoveRange(maxResults, matches.Count - maxResults);
		}

		Dictionary<string, SearchGroup> byCategory = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < matches.Count; i++) {
			StationpediaPage page = matches[i].page;
			string category = GetCategoryName(page);
			if (!byCategory.TryGetValue(category, out SearchGroup group)) {
				group = new SearchGroup { Category = category };
				byCategory[category] = group;
				groups.Add(group);
			}
			group.Pages.Add(page);
		}

		return groups;
	}

	/// <summary>
	/// Extracts clickable <c>{LINK:Key;Label}</c> and <c>&lt;link="Key"&gt;Label&lt;/link&gt;</c>
	/// references from Stationpedia / Ascended text and returns a clean display string alongside links.
	/// </summary>
	public static string CleanTextAndExtractLinks(string raw, List<(string key, string label)> linksOut) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return string.Empty;
		}

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		string processed = LinkMacroRegex.Replace(raw, match => {
			string key = match.Groups[1].Value.Trim();
			string label = match.Groups[2].Success && !string.IsNullOrWhiteSpace(match.Groups[2].Value)
				? match.Groups[2].Value.Trim()
				: ResolveLinkLabel(key);
			if (linksOut != null && !string.IsNullOrEmpty(key) && seen.Add(key)) {
				linksOut.Add((key, label));
			}
			return $"<link=\"{key}\"><color=#F2A359>{label}</color></link>";
		});

		processed = TmpLinkRegex.Replace(processed, match => {
			string key = match.Groups[1].Value.Trim();
			string inner = match.Groups[2].Value;
			string label = RichTagRegex.Replace(inner, string.Empty).Trim();
			if (string.IsNullOrEmpty(label)) {
				label = ResolveLinkLabel(key);
			}
			if (linksOut != null && !string.IsNullOrEmpty(key) && seen.Add(key)) {
				linksOut.Add((key, label));
			}
			return $"<link=\"{key}\">{inner}</link>";
		});

		return processed.Trim();
	}

	/// <summary>
	/// Resolves a human-readable display label for a Stationpedia link <paramref name="key"/>.
	/// </summary>
	private static string ResolveLinkLabel(string key) {
		StationpediaPage page = FindPage(key);
		return page != null ? GetCleanTitle(page) : key;
	}

	/// <summary>
	/// Resolves a list of page keys into distinct, non-null <see cref="StationpediaPage"/> instances.
	/// </summary>
	private static List<StationpediaPage> ResolvePageKeys(IReadOnlyList<string> keys) {
		List<StationpediaPage> result = new();
		if (keys == null || keys.Count == 0) {
			return result;
		}

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < keys.Count; i++) {
			string key = keys[i];
			if (string.IsNullOrEmpty(key) || !seen.Add(key)) continue;
			StationpediaPage page = FindPage(key);
			if (page != null) {
				result.Add(page);
			}
		}
		return result;
	}

	/// <summary>
	/// Returns <c>true</c> for built-in Stationpedia navigation pages excluded from search and category lists.
	/// </summary>
	private static bool IsSpecialSystemPage(string key) {
		return key is "Home" or "Search" or "Lore" or "Guides";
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
