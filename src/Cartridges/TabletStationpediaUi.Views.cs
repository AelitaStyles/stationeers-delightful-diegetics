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

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Wide-pane sidebar/detail and single-pane view rendering for <see cref="TabletStationpediaUi"/>.
/// </summary>
internal sealed partial class TabletStationpediaUi {
	/// <summary>Rebuilds the wide-console left sidebar for <paramref name="entry"/>.</summary>
	private void RenderWideSidebar(NavEntry entry) {
		_sidebarRows.Clear();
		ClearContainer(_sidebarContent, _sidebarScrollRect);

		switch (entry.Kind) {
			case ViewKind.Guides:
				AddSidebarBackRow("All Sections", new NavEntry(ViewKind.Home));
				ScreenBuilder.CreateSectionHeader(_sidebarContent, "GUIDES", ScreenTheme.TextMuted);
				PopulateSidebarPageList(StationpediaDataAdapter.GetGuidePages());
				break;

			case ViewKind.Mechanics:
				AddSidebarBackRow("All Sections", new NavEntry(ViewKind.Home));
				ScreenBuilder.CreateSectionHeader(_sidebarContent, "GAME MECHANICS", ScreenTheme.TextMuted);
				PopulateSidebarPageList(StationpediaDataAdapter.GetGameMechanicsPages());
				break;

			case ViewKind.Lore:
				AddSidebarBackRow("All Sections", new NavEntry(ViewKind.Home));
				ScreenBuilder.CreateSectionHeader(_sidebarContent, "UNIVERSE", ScreenTheme.TextMuted);
				PopulateSidebarPageList(StationpediaDataAdapter.GetLorePages());
				break;

			case ViewKind.CategoryList:
				AddSidebarBackRow("All Sections", new NavEntry(ViewKind.Home));
				ScreenBuilder.CreateSectionHeader(_sidebarContent, "ALL CATEGORIES", ScreenTheme.TextMuted);
				PopulateSidebarAllCategories();
				break;

			case ViewKind.CategoryItems:
				AddSidebarBackRow("All Categories", new NavEntry(ViewKind.CategoryList));
				ScreenBuilder.CreateSectionHeader(_sidebarContent, entry.Key.ToUpperInvariant(), ScreenTheme.TextMuted);
				Dictionary<string, List<StationpediaPage>> cats = StationpediaDataAdapter.GetCategories();
				if (cats.TryGetValue(entry.Key, out List<StationpediaPage> catPages)) {
					PopulateSidebarPageList(catPages);
				}
				break;

			case ViewKind.Search:
				AddSidebarBackRow("Clear Search", new NavEntry(ViewKind.Home), clearSearch: true);
				PopulateSidebarSearchResults(entry.Key);
				break;

			default:
				PopulateSidebarRootSections();
				break;
		}

		UpdateSidebarSelectionVisuals();
		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(_sidebarContent);
		if (_sidebarScrollRect != null) {
			_sidebarScrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Populates the wide-console sidebar with top-level reference links, sections, and recent pages.</summary>
	private void PopulateSidebarRootSections() {
		bool hasManual = StationpediaDataAdapter.HasSurvivalManual();
		bool hasMechanics = StationpediaAscendedCompat.IsInstalled
			&& (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0 || StationpediaDataAdapter.FindPage("GameMechanics") != null);

		ScreenBuilder.CreateSectionHeader(_sidebarContent, "REFERENCE", ScreenTheme.TextMuted);
		if (hasManual) {
			AddSidebarNavRow("Survival Manual", null, ViewKind.Page, "SurvivalManual", () => OpenWidePage("SurvivalManual"), ScreenVariant.Accent);
		}
		AddSidebarNavRow("Guides", null, ViewKind.Guides, string.Empty, () => SetWideSidebar(new NavEntry(ViewKind.Guides)), ScreenVariant.Accent);
		if (hasMechanics) {
			bool multiMech = StationpediaDataAdapter.GetGameMechanicsPages().Count > 0;
			AddSidebarNavRow(
				"Game Mechanics",
				null,
				multiMech ? ViewKind.Mechanics : ViewKind.Page,
				multiMech ? string.Empty : "GameMechanics",
				() => {
					if (multiMech) SetWideSidebar(new NavEntry(ViewKind.Mechanics));
					else OpenWidePage("GameMechanics");
				},
				ScreenVariant.Info
			);
		}
		AddSidebarNavRow("Universe", null, ViewKind.Lore, string.Empty, () => SetWideSidebar(new NavEntry(ViewKind.Lore)), ScreenVariant.Info);

		List<HomeCategoryCard> homeCards = StationpediaDataAdapter.GetHomeCategoryCards();
		if (homeCards.Count > 0) {
			ScreenBuilder.CreateSectionHeader(_sidebarContent, "SECTIONS", ScreenTheme.TextMuted);
			for (int i = 0; i < homeCards.Count; i++) {
				HomeCategoryCard card = homeCards[i];
				string pageKey = card.PageKey;
				AddSidebarNavRow(card.Title, card.Icon, ViewKind.Page, pageKey, () => OpenWidePage(pageKey));
			}
		}

		AddSidebarNavRow("All Categories...", null, ViewKind.CategoryList, string.Empty, () => SetWideSidebar(new NavEntry(ViewKind.CategoryList)));

		if (_recentPages.Count > 0) {
			ScreenBuilder.CreateSectionHeader(_sidebarContent, "RECENT", ScreenTheme.TextMuted);
			int shown = 0;
			for (int i = 0; i < _recentPages.Count && shown < 5; i++) {
				StationpediaPage p = StationpediaDataAdapter.FindPage(_recentPages[i]);
				if (p == null) continue;
				string key = p.Key;
				AddSidebarNavRow(
					StationpediaDataAdapter.GetCleanTitle(p),
					StationpediaDataAdapter.ResolvePageIcon(p),
					ViewKind.Page,
					key,
					() => OpenWidePage(key)
				);
				shown++;
			}
		}
	}

	/// <summary>Populates the wide-console sidebar with all Stationpedia categories sorted alphabetically.</summary>
	private void PopulateSidebarAllCategories() {
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		List<string> names = new(categories.Keys);
		names.Sort(StringComparer.OrdinalIgnoreCase);

		if (names.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_sidebarContent, "Not loaded.", ScreenTheme.TextMuted);
			return;
		}

		for (int i = 0; i < names.Count; i++) {
			string catName = names[i];
			AddSidebarNavRow(
				$"{catName} ({categories[catName].Count})",
				null,
				ViewKind.CategoryItems,
				catName,
				() => SetWideSidebar(new NavEntry(ViewKind.CategoryItems, catName))
			);
		}
	}

	/// <summary>Populates the wide-console sidebar with clickable article rows for <paramref name="pages"/>.</summary>
	private void PopulateSidebarPageList(IReadOnlyList<StationpediaPage> pages) {
		if (pages == null || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_sidebarContent, "Empty.", ScreenTheme.TextMuted);
			return;
		}
		for (int i = 0; i < pages.Count; i++) {
			StationpediaPage page = pages[i];
			if (page == null) continue;
			string key = page.Key;
			AddSidebarNavRow(
				StationpediaDataAdapter.GetCleanTitle(page),
				StationpediaDataAdapter.ResolvePageIcon(page),
				ViewKind.Page,
				key,
				() => OpenWidePage(key)
			);
		}
	}

	/// <summary>Populates the wide-console sidebar with grouped search results for <paramref name="query"/>.</summary>
	private void PopulateSidebarSearchResults(string query) {
		List<SearchGroup> groups = StationpediaDataAdapter.Search(query);
		if (groups.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_sidebarContent, $"No matches for \"{query}\".", ScreenTheme.TextMuted);
			return;
		}
		for (int g = 0; g < groups.Count; g++) {
			SearchGroup group = groups[g];
			ScreenBuilder.CreateSectionHeader(_sidebarContent, $"{group.Category.ToUpperInvariant()} ({group.Pages.Count})", ScreenTheme.TextMuted);
			PopulateSidebarPageList(group.Pages);
		}
	}

	/// <summary>Adds a return row at the top of a nested sidebar view.</summary>
	private void AddSidebarBackRow(string label, NavEntry target, bool clearSearch = false) {
		Button btn = ScreenButtonBuilder.Create(
			_sidebarContent,
			"< " + label,
			() => {
				if (clearSearch) {
					BlurSearch();
					_searchInput?.SetValue(string.Empty, notify: false);
				}
				SetWideSidebar(target);
			},
			height: 26f,
			variant: ScreenVariant.Neutral
		);
		TextMeshProUGUI txt = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (txt != null) {
			txt.fontSize = 11.5f;
			txt.alignment = TextAlignmentOptions.MidlineLeft;
		}
	}

	/// <summary>Creates a sidebar navigation row and registers it for active-page highlight tracking.</summary>
	private void AddSidebarNavRow(
		string title,
		Sprite icon,
		ViewKind targetKind,
		string targetKey,
		Action onClick,
		ScreenVariant? baseVariant = null
	) {
		Button btn = icon != null
			? ScreenListBuilder.CreateItem(_sidebarContent, title, icon, onClick, selected: false, height: 28f, iconColor: Color.white)
			: ScreenListBuilder.CreateItem(_sidebarContent, title, onClick, selected: false, height: 26f);

		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) {
			lbl.fontSize = 12.5f;
		}

		_sidebarRows.Add(new SidebarRowBinding {
			Button = btn,
			Label = lbl,
			TargetKind = targetKind,
			TargetKey = targetKey ?? string.Empty,
			BaseVariant = baseVariant
		});
	}

	/// <summary>Highlights the sidebar row matching the currently open wide-console page.</summary>
	private void UpdateSidebarSelectionVisuals() {
		for (int i = 0; i < _sidebarRows.Count; i++) {
			SidebarRowBinding row = _sidebarRows[i];
			if (row.Button == null) continue;

			bool active = row.TargetKind == ViewKind.Page
				&& !string.IsNullOrEmpty(row.TargetKey)
				&& string.Equals(row.TargetKey, _wideActivePageKey, StringComparison.OrdinalIgnoreCase);

			if (active) {
				row.Button.colors = ScreenTheme.InteractiveColors(ScreenVariant.Light);
				if (row.Label != null) {
					row.Label.color = ScreenTheme.TextDark;
				}
			} else if (row.BaseVariant.HasValue) {
				row.Button.colors = ScreenTheme.InteractiveColors(row.BaseVariant.Value);
				if (row.Label != null) {
					row.Label.color = ScreenTheme.GetVariantColors(row.BaseVariant.Value).text;
				}
			} else {
				row.Button.colors = ScreenTheme.RowColors;
				if (row.Label != null) {
					row.Label.color = ScreenTheme.TextPrimary;
				}
			}
		}
	}

	/// <summary>Renders <paramref name="pageKey"/> in the wide-console reader pane.</summary>
	private void RenderWideDetailPage(string pageKey) {
		_tocAnchors.Clear();
		ClearContainer(_bodyContent, _scrollRect);

		if (string.IsNullOrWhiteSpace(pageKey)) {
			_headerTitle.text = "STATIONPEDIA";
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "Select an entry.", ScreenTheme.TextMuted);
			return;
		}

		RenderPageDetail(pageKey);
		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(_bodyContent);
		if (_scrollRect != null) {
			_scrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Dispatches rendering for a single-pane navigation entry.</summary>
	private void RenderSinglePaneEntry(NavEntry entry) {
		_tocAnchors.Clear();
		ClearContainer(_bodyContent, _scrollRect);

		switch (entry.Kind) {
			case ViewKind.Home:
				RenderSinglePaneHome();
				break;
			case ViewKind.CategoryList:
				RenderCategoryList();
				break;
			case ViewKind.CategoryItems:
				RenderCategoryItems(entry.Key);
				break;
			case ViewKind.Guides:
				RenderPageList("GUIDES", StationpediaDataAdapter.GetGuidePages());
				break;
			case ViewKind.Mechanics:
				RenderPageList("GAME MECHANICS", StationpediaDataAdapter.GetGameMechanicsPages());
				break;
			case ViewKind.Lore:
				RenderPageList("UNIVERSE", StationpediaDataAdapter.GetLorePages());
				break;
			case ViewKind.Search:
				RenderSearchResults(entry.Key);
				break;
			case ViewKind.Page:
				RenderPageDetail(entry.Key);
				break;
		}

		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(_bodyContent);
		if (_scrollRect != null) {
			_scrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Renders the single-pane home view with quick links, category cards, and recent pages.</summary>
	private void RenderSinglePaneHome() {
		_headerTitle.text = "STATIONPEDIA";

		bool hasManual = StationpediaDataAdapter.HasSurvivalManual();
		bool hasMechanics = StationpediaAscendedCompat.IsInstalled
			&& (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0 || StationpediaDataAdapter.FindPage("GameMechanics") != null);

		float heroHeight = _isTallConsole ? 38f : 32f;
		if (hasManual || hasMechanics) {
			GameObject heroRow1 = ScreenBuilder.CreateRow(_bodyContent, "HeroRow1", height: heroHeight, spacing: 6f);
			if (hasManual) {
				ScreenButtonBuilder.Create(heroRow1.transform, "SURVIVAL MANUAL", () => OpenPage("SurvivalManual"), height: heroHeight, variant: ScreenVariant.Accent);
			}
			if (hasMechanics) {
				ScreenButtonBuilder.Create(heroRow1.transform, "GAME MECHANICS", OpenGameMechanicsSinglePane, height: heroHeight, variant: ScreenVariant.Info);
			}
		}

		GameObject heroRow2 = ScreenBuilder.CreateRow(_bodyContent, "HeroRow2", height: heroHeight, spacing: 6f);
		ScreenButtonBuilder.Create(heroRow2.transform, "GUIDES", () => NavigateSinglePane(new NavEntry(ViewKind.Guides)), height: heroHeight, variant: ScreenVariant.Accent);
		ScreenButtonBuilder.Create(heroRow2.transform, "UNIVERSE", () => NavigateSinglePane(new NavEntry(ViewKind.Lore)), height: heroHeight, variant: ScreenVariant.Info);

		float catRowHeight = _isTallConsole ? 34f : 30f;
		List<HomeCategoryCard> homeCards = StationpediaDataAdapter.GetHomeCategoryCards();
		if (homeCards.Count > 0) {
			ScreenListBuilder.CreateMultiColumnGrid(
				_bodyContent,
				homeCards,
				columns: SinglePaneGridColumns,
				"CatRow",
				rowHeight: catRowHeight,
				spacing: 5f,
				(row, card) => ScreenListBuilder.CreateGridCard(row, card.Title, card.Icon, () => OpenPage(card.PageKey), height: catRowHeight)
			);
		}
		ScreenButtonBuilder.Create(
			_bodyContent,
			"ALL CATEGORIES",
			() => NavigateSinglePane(new NavEntry(ViewKind.CategoryList)),
			height: homeCards.Count > 0 ? (_isTallConsole ? 32f : 28f) : 32f,
			variant: ScreenVariant.Neutral
		);

		int maxRecent = _isTallConsole ? 12 : 8;
		if (_recentPages.Count > 0) {
			ScreenBuilder.CreateSectionHeader(_bodyContent, "RECENTLY VIEWED", ScreenTheme.TextMuted);
			List<StationpediaPage> recentResolved = new();
			for (int i = 0; i < _recentPages.Count && recentResolved.Count < maxRecent; i++) {
				StationpediaPage p = StationpediaDataAdapter.FindPage(_recentPages[i]);
				if (p != null) recentResolved.Add(p);
			}
			StationpediaUiWidgets.RenderPageGrid(_bodyContent, recentResolved, OpenPage, columns: SinglePaneGridColumns);
		}
	}

	/// <summary>Opens either the Game Mechanics list or single article in single-pane mode.</summary>
	private void OpenGameMechanicsSinglePane() {
		if (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0) {
			NavigateSinglePane(new NavEntry(ViewKind.Mechanics));
		} else if (StationpediaDataAdapter.FindPage("GameMechanics") != null) {
			OpenPage("GameMechanics");
		}
	}

	/// <summary>Renders all Stationpedia categories as a two-column grid.</summary>
	private void RenderCategoryList() {
		_headerTitle.text = "ALL CATEGORIES";
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		List<string> names = new(categories.Keys);
		names.Sort(StringComparer.OrdinalIgnoreCase);

		if (names.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "Not loaded.", ScreenTheme.TextMuted);
			return;
		}

		float rowH = _isTallConsole ? 32f : 28f;
		ScreenListBuilder.CreateMultiColumnGrid(
			_bodyContent,
			names,
			columns: SinglePaneGridColumns,
			"AllCatRow",
			rowHeight: rowH,
			spacing: 5f,
			(row, catName) => ScreenListBuilder.CreateGridCard(
				row,
				$"{catName} ({categories[catName].Count})",
				null,
				() => NavigateSinglePane(new NavEntry(ViewKind.CategoryItems, catName)),
				height: rowH
			)
		);
	}

	/// <summary>Renders the pages belonging to <paramref name="categoryName"/> in a grid.</summary>
	private void RenderCategoryItems(string categoryName) {
		_headerTitle.text = categoryName.ToUpperInvariant();
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		if (!categories.TryGetValue(categoryName, out List<StationpediaPage> pages) || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "Empty.", ScreenTheme.TextMuted);
			return;
		}

		StationpediaUiWidgets.RenderPageGrid(_bodyContent, pages, OpenPage, columns: SinglePaneGridColumns);
	}

	/// <summary>Renders a titled vertical list of Stationpedia pages.</summary>
	private void RenderPageList(string title, IReadOnlyList<StationpediaPage> pages) {
		_headerTitle.text = title;
		if (pages == null || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "Empty.", ScreenTheme.TextMuted);
			return;
		}

		for (int i = 0; i < pages.Count; i++) {
			AddPageRow(pages[i]);
		}
	}

	/// <summary>Renders grouped Stationpedia search results in single-pane mode.</summary>
	private void RenderSearchResults(string query) {
		_headerTitle.text = $"SEARCH: {query.ToUpperInvariant()}";
		List<SearchGroup> groups = StationpediaDataAdapter.Search(query);
		if (groups.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, $"No matches for \"{query}\".", ScreenTheme.TextMuted);
			return;
		}

		for (int g = 0; g < groups.Count; g++) {
			SearchGroup group = groups[g];
			ScreenBuilder.CreateSectionHeader(_bodyContent, $"{group.Category.ToUpperInvariant()} ({group.Pages.Count})", ScreenTheme.TextMuted);
			StationpediaUiWidgets.RenderPageGrid(_bodyContent, group.Pages, OpenPage, columns: SinglePaneGridColumns);
		}
	}

	/// <summary>Resolves and renders a single Stationpedia article into the body container.</summary>
	private void RenderPageDetail(string pageKey) {
		StationpediaPage page = StationpediaDataAdapter.FindPage(pageKey);
		if (page == null) {
			_headerTitle.text = "NOT FOUND";
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, $"Page '{pageKey}' not found.", ScreenTheme.TextMuted);
			return;
		}

		RecordRecent(page.Key);
		string title = _pageRenderer.Render(page);
		_headerTitle.text = title.ToUpperInvariant();
	}

	/// <summary>Appends a single clickable article row to the body list.</summary>
	private void AddPageRow(StationpediaPage page) {
		string title = StationpediaDataAdapter.GetCleanTitle(page);
		Sprite icon = StationpediaDataAdapter.ResolvePageIcon(page);
		string key = page.Key;
		Button btn = icon != null
			? ScreenListBuilder.CreateItem(_bodyContent, title, icon, () => OpenPage(key), height: 28f, iconColor: Color.white)
			: ScreenListBuilder.CreateItem(_bodyContent, title, () => OpenPage(key), height: 28f);
		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) lbl.fontSize = 13f;
	}

	/// <summary>Scrolls the active reading pane to the table-of-contents anchor <paramref name="anchorKey"/>.</summary>
	private void ScrollToAnchor(string anchorKey) {
		if (_tocAnchors.TryGetValue(anchorKey, out RectTransform target)) {
			ScreenListBuilder.ScrollToChild(_scrollRect, target);
		}
	}
}
