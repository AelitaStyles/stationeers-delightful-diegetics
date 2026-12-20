// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Cartridges;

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

/// <summary>Renders the single-pane Stationpedia Home landing screen.</summary>
internal static class StationpediaHomeViewRenderer {
	private const int SinglePaneGridColumns = 2;

	/// <summary>Populates quick-link hero rows, home category cards, and recently viewed pages.</summary>
	public static void Render(
		RectTransform bodyContent,
		bool isTallConsole,
		List<string> recentPages,
		Action<string> onOpenPage,
		Action<StationpediaNavEntry> onNavigateSinglePane
	) {
		RenderHeroButtons(bodyContent, isTallConsole, onOpenPage, onNavigateSinglePane);
		RenderCategoryCards(bodyContent, isTallConsole, onOpenPage, onNavigateSinglePane);
		RenderRecentPages(bodyContent, isTallConsole, recentPages, onOpenPage);
	}

	private static void RenderHeroButtons(
		RectTransform bodyContent,
		bool isTallConsole,
		Action<string> onOpenPage,
		Action<StationpediaNavEntry> onNavigateSinglePane
	) {
		bool hasManual = StationpediaDataAdapter.HasSurvivalManual();
		bool hasMechanics = StationpediaAscendedCompat.IsInstalled
			&& (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0 || StationpediaDataAdapter.FindPage("GameMechanics") != null);

		float heroHeight = isTallConsole ? 38f : 32f;
		if (hasManual || hasMechanics) {
			GameObject heroRow1 = ScreenBuilder.CreateRow(bodyContent, "HeroRow1", height: heroHeight, spacing: 6f);
			if (hasManual) {
				ScreenButtonBuilder.Create(heroRow1.transform, "SURVIVAL MANUAL", () => onOpenPage("SurvivalManual"), height: heroHeight, variant: ScreenVariant.Accent);
			}
			if (hasMechanics) {
				ScreenButtonBuilder.Create(heroRow1.transform, "GAME MECHANICS", () => OpenGameMechanics(onOpenPage, onNavigateSinglePane), height: heroHeight, variant: ScreenVariant.Info);
			}
		}

		GameObject heroRow2 = ScreenBuilder.CreateRow(bodyContent, "HeroRow2", height: heroHeight, spacing: 6f);
		ScreenButtonBuilder.Create(heroRow2.transform, "GUIDES", () => onNavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Guides)), height: heroHeight, variant: ScreenVariant.Accent);
		ScreenButtonBuilder.Create(heroRow2.transform, "UNIVERSE", () => onNavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Lore)), height: heroHeight, variant: ScreenVariant.Info);
	}

	private static void RenderCategoryCards(
		RectTransform bodyContent,
		bool isTallConsole,
		Action<string> onOpenPage,
		Action<StationpediaNavEntry> onNavigateSinglePane
	) {
		float catRowHeight = isTallConsole ? 34f : 30f;
		List<HomeCategoryCard> homeCards = StationpediaDataAdapter.GetHomeCategoryCards();
		if (homeCards.Count > 0) {
			ScreenListBuilder.CreateMultiColumnGrid(
				bodyContent,
				homeCards,
				columns: SinglePaneGridColumns,
				"CatRow",
				rowHeight: catRowHeight,
				spacing: 5f,
				(row, card) => ScreenListBuilder.CreateGridCard(row, card.Title, card.Icon, () => onOpenPage(card.PageKey), height: catRowHeight)
			);
		}

		float allCatHeight = ResolveAllCategoriesButtonHeight(homeCards.Count > 0, isTallConsole);
		ScreenButtonBuilder.Create(
			bodyContent,
			"ALL CATEGORIES",
			() => onNavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.CategoryList)),
			height: allCatHeight,
			variant: ScreenVariant.Neutral
		);
	}

	private static float ResolveAllCategoriesButtonHeight(bool hasHomeCards, bool isTallConsole) {
		if (!hasHomeCards) return 32f;
		return isTallConsole ? 32f : 28f;
	}

	private static void RenderRecentPages(
		RectTransform bodyContent,
		bool isTallConsole,
		List<string> recentPages,
		Action<string> onOpenPage
	) {
		if (recentPages.Count == 0) return;

		int maxRecent = isTallConsole ? 12 : 8;
		ScreenBuilder.CreateSectionHeader(bodyContent, "RECENTLY VIEWED", ScreenTheme.TextMuted);
		List<StationpediaPage> recentResolved = new();
		for (int i = 0; i < recentPages.Count && recentResolved.Count < maxRecent; i++) {
			StationpediaPage p = StationpediaDataAdapter.FindPage(recentPages[i]);
			if (p != null) recentResolved.Add(p);
		}
		StationpediaUiWidgets.RenderPageGrid(bodyContent, recentResolved, onOpenPage, columns: SinglePaneGridColumns);
	}

	private static void OpenGameMechanics(Action<string> onOpenPage, Action<StationpediaNavEntry> onNavigateSinglePane) {
		if (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0) {
			onNavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Mechanics));
		} else if (StationpediaDataAdapter.FindPage("GameMechanics") != null) {
			onOpenPage("GameMechanics");
		}
	}
}

/// <summary>Renders category lists, page lists, and search results in single-pane mode.</summary>
internal static class StationpediaIndexViewRenderer {
	private const int SinglePaneGridColumns = 2;

	/// <summary>Renders all Stationpedia categories as a two-column grid.</summary>
	public static void RenderCategoryList(
		RectTransform bodyContent,
		bool isTallConsole,
		Action<StationpediaNavEntry> onNavigateSinglePane
	) {
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		List<string> names = new(categories.Keys);
		names.Sort(StringComparer.OrdinalIgnoreCase);

		if (names.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(bodyContent, "Not loaded.", ScreenTheme.TextMuted);
			return;
		}

		float rowH = isTallConsole ? 32f : 28f;
		ScreenListBuilder.CreateMultiColumnGrid(
			bodyContent,
			names,
			columns: SinglePaneGridColumns,
			"AllCatRow",
			rowHeight: rowH,
			spacing: 5f,
			(row, catName) => ScreenListBuilder.CreateGridCard(
				row,
				$"{catName} ({categories[catName].Count})",
				null,
				() => onNavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.CategoryItems, catName)),
				height: rowH
			)
		);
	}

	/// <summary>Renders the pages belonging to <paramref name="categoryName"/> in a grid.</summary>
	public static void RenderCategoryItems(RectTransform bodyContent, string categoryName, Action<string> onOpenPage) {
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		if (!categories.TryGetValue(categoryName, out List<StationpediaPage> pages) || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(bodyContent, "Empty.", ScreenTheme.TextMuted);
			return;
		}
		StationpediaUiWidgets.RenderPageGrid(bodyContent, pages, onOpenPage, columns: SinglePaneGridColumns);
	}

	/// <summary>Renders a vertical list of Stationpedia pages.</summary>
	public static void RenderPageList(RectTransform bodyContent, IReadOnlyList<StationpediaPage> pages, Action<string> onOpenPage) {
		if (pages == null || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(bodyContent, "Empty.", ScreenTheme.TextMuted);
			return;
		}
		for (int i = 0; i < pages.Count; i++) {
			AddPageRow(bodyContent, pages[i], onOpenPage);
		}
	}

	/// <summary>Renders grouped Stationpedia search results in single-pane mode.</summary>
	public static void RenderSearchResults(RectTransform bodyContent, string query, Action<string> onOpenPage) {
		List<SearchGroup> groups = StationpediaDataAdapter.Search(query);
		if (groups.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(bodyContent, $"No matches for \"{query}\".", ScreenTheme.TextMuted);
			return;
		}
		for (int g = 0; g < groups.Count; g++) {
			SearchGroup group = groups[g];
			ScreenBuilder.CreateSectionHeader(bodyContent, $"{group.Category.ToUpperInvariant()} ({group.Pages.Count})", ScreenTheme.TextMuted);
			StationpediaUiWidgets.RenderPageGrid(bodyContent, group.Pages, onOpenPage, columns: SinglePaneGridColumns);
		}
	}

	private static void AddPageRow(RectTransform bodyContent, StationpediaPage page, Action<string> onOpenPage) {
		string title = StationpediaDataAdapter.GetCleanTitle(page);
		Sprite icon = StationpediaDataAdapter.ResolvePageIcon(page);
		string key = page.Key;
		Button btn = icon != null
			? ScreenListBuilder.CreateItem(bodyContent, title, icon, () => onOpenPage(key), height: 28f, iconColor: Color.white)
			: ScreenListBuilder.CreateItem(bodyContent, title, () => onOpenPage(key), height: 28f);
		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) lbl.fontSize = 13f;
	}
}

/// <summary>Renders single-pane index views and article detail views into the main body scroll pane.</summary>
internal sealed class StationpediaBodyViewRenderer {
	private readonly RectTransform _bodyContent;
	private readonly ScrollRect _scrollRect;
	private readonly StationpediaPageRenderer _pageRenderer;
	private readonly Action<string> _setHeaderTitle;
	private readonly Action<string> _onOpenPage;
	private readonly Action<StationpediaNavEntry> _onNavigateSinglePane;
	private readonly Action<string> _onRecordRecent;

	/// <summary>Initialises the main body view renderer.</summary>
	public StationpediaBodyViewRenderer(
		RectTransform bodyContent,
		ScrollRect scrollRect,
		StationpediaPageRenderer pageRenderer,
		Action<string> setHeaderTitle,
		Action<string> onOpenPage,
		Action<StationpediaNavEntry> onNavigateSinglePane,
		Action<string> onRecordRecent
	) {
		_bodyContent = bodyContent;
		_scrollRect = scrollRect;
		_pageRenderer = pageRenderer;
		_setHeaderTitle = setHeaderTitle;
		_onOpenPage = onOpenPage;
		_onNavigateSinglePane = onNavigateSinglePane;
		_onRecordRecent = onRecordRecent;
	}

	/// <summary>Renders <paramref name="pageKey"/> in the wide-console reader pane.</summary>
	public void RenderWideDetailPage(string pageKey, Dictionary<string, RectTransform> tocAnchors) {
		tocAnchors.Clear();
		StationpediaShellChrome.ClearContainer(_bodyContent, _scrollRect);

		if (string.IsNullOrWhiteSpace(pageKey)) {
			_setHeaderTitle("STATIONPEDIA");
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "Select an entry.", ScreenTheme.TextMuted);
			return;
		}

		RenderPageDetail(pageKey);
		RebuildBodyScroll();
	}

	/// <summary>Dispatches rendering for a single-pane navigation entry.</summary>
	public void RenderSinglePaneEntry(
		StationpediaNavEntry entry,
		bool isTallConsole,
		List<string> recentPages,
		Dictionary<string, RectTransform> tocAnchors
	) {
		tocAnchors.Clear();
		StationpediaShellChrome.ClearContainer(_bodyContent, _scrollRect);

		switch (entry.Kind) {
			case StationpediaViewKind.Home:
				_setHeaderTitle("STATIONPEDIA");
				StationpediaHomeViewRenderer.Render(_bodyContent, isTallConsole, recentPages, _onOpenPage, _onNavigateSinglePane);
				break;
			case StationpediaViewKind.CategoryList:
				_setHeaderTitle("ALL CATEGORIES");
				StationpediaIndexViewRenderer.RenderCategoryList(_bodyContent, isTallConsole, _onNavigateSinglePane);
				break;
			case StationpediaViewKind.CategoryItems:
				_setHeaderTitle(entry.Key.ToUpperInvariant());
				StationpediaIndexViewRenderer.RenderCategoryItems(_bodyContent, entry.Key, _onOpenPage);
				break;
			case StationpediaViewKind.Guides:
				_setHeaderTitle("GUIDES");
				StationpediaIndexViewRenderer.RenderPageList(_bodyContent, StationpediaDataAdapter.GetGuidePages(), _onOpenPage);
				break;
			case StationpediaViewKind.Mechanics:
				_setHeaderTitle("GAME MECHANICS");
				StationpediaIndexViewRenderer.RenderPageList(_bodyContent, StationpediaDataAdapter.GetGameMechanicsPages(), _onOpenPage);
				break;
			case StationpediaViewKind.Lore:
				_setHeaderTitle("UNIVERSE");
				StationpediaIndexViewRenderer.RenderPageList(_bodyContent, StationpediaDataAdapter.GetLorePages(), _onOpenPage);
				break;
			case StationpediaViewKind.Search:
				_setHeaderTitle($"SEARCH: {entry.Key.ToUpperInvariant()}");
				StationpediaIndexViewRenderer.RenderSearchResults(_bodyContent, entry.Key, _onOpenPage);
				break;
			case StationpediaViewKind.Page:
				RenderPageDetail(entry.Key);
				break;
		}

		RebuildBodyScroll();
	}

	private void RebuildBodyScroll() {
		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(_bodyContent);
		if (_scrollRect != null) {
			_scrollRect.verticalNormalizedPosition = 1f;
		}
	}

	private void RenderPageDetail(string pageKey) {
		StationpediaPage page = StationpediaDataAdapter.FindPage(pageKey);
		if (page == null) {
			_setHeaderTitle("NOT FOUND");
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, $"Page '{pageKey}' not found.", ScreenTheme.TextMuted);
			return;
		}

		_onRecordRecent(page.Key);
		string title = _pageRenderer.Render(page);
		_setHeaderTitle(title.ToUpperInvariant());
	}
}
