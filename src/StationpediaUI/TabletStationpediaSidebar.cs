// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.StationpediaUI;

/// <summary>Active page or index view displayed in the Stationpedia browser.</summary>
internal enum StationpediaViewKind {
	Home,
	CategoryList,
	CategoryItems,
	Guides,
	Mechanics,
	Lore,
	Search,
	Page
}

/// <summary>Single entry in the Stationpedia browser navigation history stack.</summary>
internal readonly struct StationpediaNavEntry {
	public StationpediaViewKind Kind { get; }
	public string Key { get; }

	public StationpediaNavEntry(StationpediaViewKind kind, string key = "") {
		Kind = kind;
		Key = key ?? string.Empty;
	}
}

/// <summary>Manages sidebar navigation row widgets and active-page selection colours.</summary>
internal sealed class StationpediaSidebarRowList {
	/// <summary>Widget references and navigation target bound to a single sidebar row.</summary>
	private sealed class SidebarRowBinding {
		public Button Button;
		public TextMeshProUGUI Label;
		public StationpediaViewKind TargetKind;
		public string TargetKey;
		public ScreenVariant? BaseVariant;
	}

	private readonly RectTransform _sidebarContent;
	private readonly List<SidebarRowBinding> _rows = new();

	/// <summary>Initialises the row list targeting <paramref name="sidebarContent"/>.</summary>
	public StationpediaSidebarRowList(RectTransform sidebarContent) {
		_sidebarContent = sidebarContent;
	}

	/// <summary>Clears tracked row bindings before repopulating the sidebar.</summary>
	public void Clear() => _rows.Clear();

	/// <summary>Adds a return row at the top of a nested sidebar view.</summary>
	public void AddBackRow(string label, Action onClick) {
		Button btn = ScreenButtonBuilder.Create(_sidebarContent, "< " + label, onClick, height: 26f, variant: ScreenVariant.Neutral);
		TextMeshProUGUI txt = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (txt != null) {
			txt.fontSize = 11.5f;
			txt.alignment = TextAlignmentOptions.MidlineLeft;
		}
	}

	/// <summary>Creates a sidebar navigation row and tracks it for selection highlighting.</summary>
	public void AddNavRow(
		string title,
		Sprite icon,
		StationpediaViewKind targetKind,
		string targetKey,
		Action onClick,
		ScreenVariant? baseVariant = null
	) {
		Button btn = icon != null
			? ScreenListBuilder.CreateItem(_sidebarContent, title, icon, onClick, selected: false, height: 28f, iconColor: Color.white)
			: ScreenListBuilder.CreateItem(_sidebarContent, title, onClick, selected: false, height: 26f);

		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) lbl.fontSize = 12.5f;

		_rows.Add(new SidebarRowBinding {
			Button = btn,
			Label = lbl,
			TargetKind = targetKind,
			TargetKey = targetKey ?? string.Empty,
			BaseVariant = baseVariant
		});
	}

	/// <summary>Highlights the sidebar row matching <paramref name="activePageKey"/>.</summary>
	public void UpdateSelectionVisuals(string activePageKey) {
		for (int i = 0; i < _rows.Count; i++) {
			SidebarRowBinding row = _rows[i];
			if (row.Button == null) continue;
			bool active = row.TargetKind == StationpediaViewKind.Page
				&& !string.IsNullOrEmpty(row.TargetKey)
				&& string.Equals(row.TargetKey, activePageKey, StringComparison.OrdinalIgnoreCase);
			ApplyRowSelectionColors(row, active);
		}
	}

	private static void ApplyRowSelectionColors(SidebarRowBinding row, bool active) {
		if (active) {
			row.Button.colors = ScreenTheme.InteractiveColors(ScreenVariant.Light);
			if (row.Label != null) row.Label.color = ScreenTheme.TextDark;
			return;
		}
		if (row.BaseVariant.HasValue) {
			row.Button.colors = ScreenTheme.InteractiveColors(row.BaseVariant.Value);
			if (row.Label != null) row.Label.color = ScreenTheme.GetVariantColors(row.BaseVariant.Value).text;
			return;
		}
		row.Button.colors = ScreenTheme.RowColors;
		if (row.Label != null) row.Label.color = ScreenTheme.TextPrimary;
	}
}

/// <summary>Populates the root sections (Reference, Sections, Recent) of the wide-console sidebar.</summary>
internal static class StationpediaSidebarRootBuilder {
	/// <summary>Populates reference links, home category sections, and recent pages.</summary>
	public static void Populate(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		List<string> recentPages,
		Action<string> onOpenWidePage,
		Action<StationpediaNavEntry> onSetWideSidebar
	) {
		AddReferenceLinks(sidebarContent, rowList, onOpenWidePage, onSetWideSidebar);
		AddHomeSections(sidebarContent, rowList, onOpenWidePage);
		rowList.AddNavRow("All Categories...", null, StationpediaViewKind.CategoryList, string.Empty, () => onSetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.CategoryList)));
		AddRecentPages(sidebarContent, rowList, recentPages, onOpenWidePage);
	}

	private static void AddReferenceLinks(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		Action<string> onOpenWidePage,
		Action<StationpediaNavEntry> onSetWideSidebar
	) {
		ScreenBuilder.CreateSectionHeader(sidebarContent, "REFERENCE", ScreenTheme.TextMuted);
		if (StationpediaDataAdapter.HasSurvivalManual()) {
			rowList.AddNavRow("Survival Manual", null, StationpediaViewKind.Page, "SurvivalManual", () => onOpenWidePage("SurvivalManual"), ScreenVariant.Accent);
		}
		rowList.AddNavRow("Guides", null, StationpediaViewKind.Guides, string.Empty, () => onSetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.Guides)), ScreenVariant.Accent);

		bool hasMechanics = StationpediaAscendedCompat.IsInstalled
			&& (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0 || StationpediaDataAdapter.FindPage("GameMechanics") != null);
		if (hasMechanics) {
			AddGameMechanicsRow(rowList, onOpenWidePage, onSetWideSidebar);
		}
		rowList.AddNavRow("Universe", null, StationpediaViewKind.Lore, string.Empty, () => onSetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.Lore)), ScreenVariant.Info);
	}

	private static void AddGameMechanicsRow(
		StationpediaSidebarRowList rowList,
		Action<string> onOpenWidePage,
		Action<StationpediaNavEntry> onSetWideSidebar
	) {
		bool multiMech = StationpediaDataAdapter.GetGameMechanicsPages().Count > 0;
		StationpediaViewKind kind = multiMech ? StationpediaViewKind.Mechanics : StationpediaViewKind.Page;
		string key = multiMech ? string.Empty : "GameMechanics";
		Action onClick = multiMech
			? () => onSetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.Mechanics))
			: () => onOpenWidePage("GameMechanics");
		rowList.AddNavRow("Game Mechanics", null, kind, key, onClick, ScreenVariant.Info);
	}

	private static void AddHomeSections(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		Action<string> onOpenWidePage
	) {
		List<HomeCategoryCard> homeCards = StationpediaDataAdapter.GetHomeCategoryCards();
		if (homeCards.Count == 0) return;

		ScreenBuilder.CreateSectionHeader(sidebarContent, "SECTIONS", ScreenTheme.TextMuted);
		for (int i = 0; i < homeCards.Count; i++) {
			HomeCategoryCard card = homeCards[i];
			string pageKey = card.PageKey;
			rowList.AddNavRow(card.Title, card.Icon, StationpediaViewKind.Page, pageKey, () => onOpenWidePage(pageKey));
		}
	}

	private static void AddRecentPages(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		List<string> recentPages,
		Action<string> onOpenWidePage
	) {
		if (recentPages.Count == 0) return;

		ScreenBuilder.CreateSectionHeader(sidebarContent, "RECENT", ScreenTheme.TextMuted);
		int shown = 0;
		for (int i = 0; i < recentPages.Count && shown < 5; i++) {
			StationpediaPage p = StationpediaDataAdapter.FindPage(recentPages[i]);
			if (p == null) continue;
			string key = p.Key;
			rowList.AddNavRow(StationpediaDataAdapter.GetCleanTitle(p), StationpediaDataAdapter.ResolvePageIcon(p), StationpediaViewKind.Page, key, () => onOpenWidePage(key));
			shown++;
		}
	}
}

/// <summary>Renders the wide-console left sidebar views and tracks active-page row highlights.</summary>
internal sealed class StationpediaSidebarRenderer {
	private readonly RectTransform _sidebarContent;
	private readonly ScrollRect _sidebarScrollRect;
	private readonly StationpediaSidebarRowList _rowList;
	private readonly Action<string> _onOpenWidePage;
	private readonly Action<StationpediaNavEntry> _onSetWideSidebar;
	private readonly Action _onClearSearch;

	/// <summary>Initialises the sidebar renderer targeting <paramref name="sidebarContent"/>.</summary>
	public StationpediaSidebarRenderer(
		RectTransform sidebarContent,
		ScrollRect sidebarScrollRect,
		Action<string> onOpenWidePage,
		Action<StationpediaNavEntry> onSetWideSidebar,
		Action onClearSearch
	) {
		_sidebarContent = sidebarContent;
		_sidebarScrollRect = sidebarScrollRect;
		_rowList = new StationpediaSidebarRowList(sidebarContent);
		_onOpenWidePage = onOpenWidePage;
		_onSetWideSidebar = onSetWideSidebar;
		_onClearSearch = onClearSearch;
	}

	/// <summary>Rebuilds the wide-console left sidebar for <paramref name="entry"/>.</summary>
	public void Render(StationpediaNavEntry entry, List<string> recentPages, string activePageKey) {
		_rowList.Clear();
		StationpediaShellChrome.ClearContainer(_sidebarContent, _sidebarScrollRect);
		PopulateEntry(entry, recentPages);
		_rowList.UpdateSelectionVisuals(activePageKey);

		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(_sidebarContent);
		if (_sidebarScrollRect != null) {
			_sidebarScrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Highlights the sidebar row matching <paramref name="activePageKey"/>.</summary>
	public void UpdateSelectionVisuals(string activePageKey) => _rowList.UpdateSelectionVisuals(activePageKey);

	private void PopulateEntry(StationpediaNavEntry entry, List<string> recentPages) {
		switch (entry.Kind) {
			case StationpediaViewKind.Guides:
				RenderSubPageList("GUIDES", StationpediaDataAdapter.GetGuidePages());
				break;
			case StationpediaViewKind.Mechanics:
				RenderSubPageList("GAME MECHANICS", StationpediaDataAdapter.GetGameMechanicsPages());
				break;
			case StationpediaViewKind.Lore:
				RenderSubPageList("UNIVERSE", StationpediaDataAdapter.GetLorePages());
				break;
			case StationpediaViewKind.CategoryList:
				AddBackRow("All Sections", new StationpediaNavEntry(StationpediaViewKind.Home));
				ScreenBuilder.CreateSectionHeader(_sidebarContent, "ALL CATEGORIES", ScreenTheme.TextMuted);
				PopulateAllCategories();
				break;
			case StationpediaViewKind.CategoryItems:
				RenderCategoryItems(entry.Key);
				break;
			case StationpediaViewKind.Search:
				AddBackRow("Clear Search", new StationpediaNavEntry(StationpediaViewKind.Home), clearSearch: true);
				PopulateSearchResults(entry.Key);
				break;
			default:
				StationpediaSidebarRootBuilder.Populate(_sidebarContent, _rowList, recentPages, _onOpenWidePage, _onSetWideSidebar);
				break;
		}
	}

	private void RenderSubPageList(string header, IReadOnlyList<StationpediaPage> pages) {
		AddBackRow("All Sections", new StationpediaNavEntry(StationpediaViewKind.Home));
		ScreenBuilder.CreateSectionHeader(_sidebarContent, header, ScreenTheme.TextMuted);
		PopulatePageList(pages);
	}

	private void RenderCategoryItems(string categoryKey) {
		AddBackRow("All Categories", new StationpediaNavEntry(StationpediaViewKind.CategoryList));
		ScreenBuilder.CreateSectionHeader(_sidebarContent, categoryKey.ToUpperInvariant(), ScreenTheme.TextMuted);
		StationpediaSidebarListBuilder.PopulateCategoryItems(_sidebarContent, _rowList, categoryKey, _onOpenWidePage);
	}

	private void PopulateAllCategories() =>
		StationpediaSidebarListBuilder.PopulateAllCategories(_sidebarContent, _rowList, _onSetWideSidebar);

	private void PopulatePageList(IReadOnlyList<StationpediaPage> pages) =>
		StationpediaSidebarListBuilder.PopulatePageList(_sidebarContent, _rowList, pages, _onOpenWidePage);

	private void PopulateSearchResults(string query) =>
		StationpediaSidebarListBuilder.PopulateSearchResults(_sidebarContent, _rowList, query, _onOpenWidePage);

	private void AddBackRow(string label, StationpediaNavEntry target, bool clearSearch = false) {
		_rowList.AddBackRow(label, () => {
			if (clearSearch) _onClearSearch();
			_onSetWideSidebar(target);
		});
	}
}

/// <summary>Populates category, page-list, and search-result rows for the wide-console sidebar.</summary>
internal static class StationpediaSidebarListBuilder {
	/// <summary>Populates the pages belonging to <paramref name="categoryKey"/>.</summary>
	public static void PopulateCategoryItems(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		string categoryKey,
		Action<string> onOpenWidePage
	) {
		Dictionary<string, List<StationpediaPage>> cats = StationpediaDataAdapter.GetCategories();
		if (cats.TryGetValue(categoryKey, out List<StationpediaPage> catPages)) {
			PopulatePageList(sidebarContent, rowList, catPages, onOpenWidePage);
		}
	}

	/// <summary>Populates all Stationpedia categories sorted alphabetically.</summary>
	public static void PopulateAllCategories(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		Action<StationpediaNavEntry> onSetWideSidebar
	) {
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		List<string> names = new(categories.Keys);
		names.Sort(StringComparer.OrdinalIgnoreCase);

		if (names.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(sidebarContent, "Not loaded.", ScreenTheme.TextMuted);
			return;
		}

		for (int i = 0; i < names.Count; i++) {
			string catName = names[i];
			rowList.AddNavRow(
				$"{catName} ({categories[catName].Count})",
				null,
				StationpediaViewKind.CategoryItems,
				catName,
				() => onSetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.CategoryItems, catName))
			);
		}
	}

	/// <summary>Populates clickable article rows for <paramref name="pages"/>.</summary>
	public static void PopulatePageList(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		IReadOnlyList<StationpediaPage> pages,
		Action<string> onOpenWidePage
	) {
		if (pages == null || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(sidebarContent, "Empty.", ScreenTheme.TextMuted);
			return;
		}
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage page = pages[i];
			if (page == null) continue;
			string key = page.Key;
			rowList.AddNavRow(
				StationpediaDataAdapter.GetCleanTitle(page),
				StationpediaDataAdapter.ResolvePageIcon(page),
				StationpediaViewKind.Page,
				key,
				() => onOpenWidePage(key)
			);
		}
	}

	/// <summary>Populates grouped search results for <paramref name="query"/>.</summary>
	public static void PopulateSearchResults(
		RectTransform sidebarContent,
		StationpediaSidebarRowList rowList,
		string query,
		Action<string> onOpenWidePage
	) {
		List<SearchGroup> groups = StationpediaDataAdapter.Search(query);
		if (groups.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(sidebarContent, $"No matches for \"{query}\".", ScreenTheme.TextMuted);
			return;
		}
		for (int g = 0; g < groups.Count; g++) {
			SearchGroup group = groups[g];
			ScreenBuilder.CreateSectionHeader(sidebarContent, $"{group.Category.ToUpperInvariant()} ({group.Pages.Count})", ScreenTheme.TextMuted);
			PopulatePageList(sidebarContent, rowList, group.Pages, onOpenWidePage);
		}
	}
}
