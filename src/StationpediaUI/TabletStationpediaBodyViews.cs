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
