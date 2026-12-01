// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Hosts the interactive Stationpedia navigation shell on a Tablet's WorldSpace screen using
/// <see cref="Stationeers.UiKit"/>, managing history, search, category browsing, and scrolling.
/// </summary>
internal sealed class TabletStationpediaUi {
	/// <summary>
	/// Screen views supported by the tablet Stationpedia navigation stack.
	/// </summary>
	private enum ViewKind {
		Home,
		CategoryList,
		CategoryItems,
		Guides,
		Mechanics,
		Lore,
		Search,
		Page
	}

	/// <summary>
	/// Immutable navigation history entry identifying a view and its optional target key.
	/// </summary>
	private readonly struct NavEntry {
		public ViewKind Kind { get; }
		public string Key { get; }

		/// <summary>
		/// Creates a navigation entry for <paramref name="kind"/> and an optional <paramref name="key"/>.
		/// </summary>
		public NavEntry(ViewKind kind, string key = "") {
			Kind = kind;
			Key = key ?? string.Empty;
		}
	}

	private const int MaxRecentPages = 8;

	private readonly ScreenViewportScaler _scaler;
	private readonly ScrollRect _scrollRect;
	private readonly RectTransform _bodyContent;
	private readonly Button _backButton;
	private readonly Button _forwardButton;
	private readonly TextMeshProUGUI _headerTitle;
	private readonly ScreenInlineInput _searchInput;
	private readonly StationpediaPageRenderer _pageRenderer;

	private readonly List<NavEntry> _history = new();
	private readonly List<string> _recentPages = new();
	private readonly Dictionary<string, RectTransform> _tocAnchors = new(StringComparer.OrdinalIgnoreCase);
	private int _historyIndex = -1;

	/// <summary>
	/// <c>true</c> while the diegetic inline search bar actively holds keyboard typing focus.
	/// </summary>
	public bool IsSearchFocused => _searchInput != null && _searchInput.IsFocused;

	/// <summary>
	/// Builds the Stationpedia tablet UI inside <paramref name="parent"/> and opens the Home view.
	/// </summary>
	public TabletStationpediaUi(Transform parent, Func<bool> focusValidator = null) {
		var (root, content) = TabletScreenHost.CreateScreen(
			parent,
			"StationpediaScreen",
			ScreenStyle.Terminal,
			referenceSize: 380f,
			scaleMode: ScreenScaleMode.FitReference
		);
		_scaler = root.GetComponent<ScreenViewportScaler>();

		GameObject navRow = ScreenBuilder.CreateRow(content, "NavBar", height: 30f, spacing: 4f);
		ScreenButtonBuilder.CreateIconButton(
			navRow.transform,
			"HomeBtn",
			ScreenAssets.Home,
			() => Navigate(new NavEntry(ViewKind.Home)),
			size: 30f
		);
		_backButton = ScreenButtonBuilder.CreateIconButton(navRow.transform, "BackBtn", ScreenAssets.ChevronLeft, GoBack, size: 30f);
		_forwardButton = ScreenButtonBuilder.CreateIconButton(navRow.transform, "ForwardBtn", ScreenAssets.ChevronRight, GoForward, size: 30f);

		var (searchBtn, searchLabel) = ScreenInputBuilder.CreatePrompt(
			navRow.transform,
			"Search Stationpedia",
			"Search...",
			string.Empty,
			OnSearchSubmitted,
			height: 30f,
			onValueChanged: OnSearchChanged,
			unlockCursorWhenFocused: true,
			focusValidator: focusValidator
		);
		if (searchLabel != null) {
			searchLabel.fontSize = 13f;
		}
		_searchInput = searchBtn.GetComponent<ScreenInlineInput>();

		GameObject titleRow = ScreenBuilder.CreateRow(content, "HeaderRow", height: 20f, spacing: 6f);
		_headerTitle = UiPrimitives.CreateLabel(titleRow.transform, "STATIONPEDIA", 13f, ScreenTheme.TextMuted, FontStyles.Bold);
		_headerTitle.enableWordWrapping = false;
		_headerTitle.overflowMode = TextOverflowModes.Ellipsis;
		_headerTitle.raycastTarget = false;
		LayoutElement titleLayout = _headerTitle.gameObject.AddComponent<LayoutElement>();
		titleLayout.flexibleWidth = 1f;
		titleLayout.preferredHeight = 20f;

		var (scroll, bodyContent, _, _) = ScreenListBuilder.Create(
			content,
			height: -1f,
			showFrame: true,
			autoHideStepButtons: true
		);
		_scrollRect = scroll;
		_bodyContent = bodyContent;
		VerticalLayoutGroup bodyVlg = _bodyContent.GetComponent<VerticalLayoutGroup>();
		if (bodyVlg != null) {
			bodyVlg.spacing = 8f;
			bodyVlg.padding = new RectOffset(8, 8, 8, 10);
		}
		_pageRenderer = new StationpediaPageRenderer(_bodyContent, _tocAnchors, OpenPage, ScrollToAnchor);

		Navigate(new NavEntry(ViewKind.Home));
	}

	/// <summary>
	/// Recalculates viewport scaling after mounting into a Tablet screen.
	/// </summary>
	public void RefreshViewport() {
		_scaler?.UpdateViewportScale();
	}

	/// <summary>
	/// Scrolls the active reading pane by the given wheel delta.
	/// </summary>
	public void ScrollBy(Vector2 delta) {
		if (_scrollRect == null || _bodyContent == null) return;
		float contentHeight = _bodyContent.rect.height;
		float viewportHeight = _scrollRect.viewport != null ? _scrollRect.viewport.rect.height : 0f;
		float scrollable = contentHeight - viewportHeight;
		if (scrollable <= 1f) return;

		float step = (delta.y * 48f) / scrollable;
		_scrollRect.verticalNormalizedPosition = Mathf.Clamp01(_scrollRect.verticalNormalizedPosition + step);
	}

	/// <summary>
	/// Navigates directly to the Stationpedia page with key <paramref name="pageKey"/>.
	/// </summary>
	public void OpenPage(string pageKey) {
		if (string.IsNullOrWhiteSpace(pageKey)) return;
		BlurSearch();
		Navigate(new NavEntry(ViewKind.Page, pageKey));
	}

	/// <summary>
	/// Releases inline search focus if currently active.
	/// </summary>
	public void BlurSearch() {
		_searchInput?.Blur(submit: false);
	}

	/// <summary>
	/// Opens the Stationpedia page matching <paramref name="thing"/>, or searches by its display name.
	/// </summary>
	public void OpenThing(Thing thing) {
		if (thing == null) return;
		BlurSearch();
		StationpediaPage page = StationpediaDataAdapter.FindPageForThing(thing);
		if (page != null) {
			OpenPage(page.Key);
		} else {
			string fallback = thing.SourcePrefab != null ? thing.SourcePrefab.DisplayName : thing.DisplayName;
			if (!string.IsNullOrWhiteSpace(fallback)) {
				string trimmed = fallback.Trim();
				_searchInput?.SetValue(trimmed, notify: false);
				Navigate(new NavEntry(ViewKind.Search, trimmed));
			}
		}
	}

	/// <summary>
	/// Updates the search view live as the user types or clears the inline search bar.
	/// </summary>
	private void OnSearchChanged(string query) {
		string trimmed = query?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(trimmed)) {
			if (_historyIndex >= 0 && _history[_historyIndex].Kind == ViewKind.Search) {
				if (_historyIndex > 0) {
					GoBack();
				} else {
					Navigate(new NavEntry(ViewKind.Home));
				}
			}
			return;
		}

		// Replace the active Search history entry in-place while typing so Back doesn't step letter-by-letter.
		if (_historyIndex >= 0 && _history[_historyIndex].Kind == ViewKind.Search) {
			if (_historyIndex < _history.Count - 1) {
				_history.RemoveRange(_historyIndex + 1, _history.Count - 1 - _historyIndex);
			}
			_history[_historyIndex] = new NavEntry(ViewKind.Search, trimmed);
			UpdateNavButtons();
			RenderEntry(_history[_historyIndex]);
			return;
		}

		Navigate(new NavEntry(ViewKind.Search, trimmed));
	}

	/// <summary>
	/// Handles explicit Enter submission on the inline search bar.
	/// </summary>
	private void OnSearchSubmitted(string query) {
		string trimmed = query?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(trimmed)) {
			return;
		}
		Navigate(new NavEntry(ViewKind.Search, trimmed));
	}

	/// <summary>
	/// Pushes <paramref name="entry"/> onto the navigation history and renders it.
	/// </summary>
	private void Navigate(NavEntry entry) {
		if (_historyIndex >= 0 && _historyIndex < _history.Count - 1) {
			_history.RemoveRange(_historyIndex + 1, _history.Count - 1 - _historyIndex);
		}
		if (_history.Count == 0
			|| _history[_history.Count - 1].Kind != entry.Kind
			|| !string.Equals(_history[_history.Count - 1].Key, entry.Key, StringComparison.OrdinalIgnoreCase)) {
			_history.Add(entry);
			_historyIndex = _history.Count - 1;
		}

		UpdateNavButtons();
		RenderEntry(entry);
	}

	/// <summary>
	/// Navigates one step backward in the history stack.
	/// </summary>
	private void GoBack() {
		if (_historyIndex <= 0) return;
		_historyIndex--;
		UpdateNavButtons();
		RenderEntry(_history[_historyIndex]);
	}

	/// <summary>
	/// Navigates one step forward in the history stack.
	/// </summary>
	private void GoForward() {
		if (_historyIndex < 0 || _historyIndex >= _history.Count - 1) return;
		_historyIndex++;
		UpdateNavButtons();
		RenderEntry(_history[_historyIndex]);
	}

	/// <summary>
	/// Synchronises the Back and Forward button interactable states with the current history index.
	/// </summary>
	private void UpdateNavButtons() {
		if (_backButton != null) {
			_backButton.interactable = _historyIndex > 0;
		}
		if (_forwardButton != null) {
			_forwardButton.interactable = _historyIndex >= 0 && _historyIndex < _history.Count - 1;
		}
	}

	/// <summary>
	/// Destroys all current scroll-body children and resets scroll position to the top.
	/// </summary>
	private void ClearBody() {
		_tocAnchors.Clear();
		for (int i = _bodyContent.childCount - 1; i >= 0; i--) {
			Transform child = _bodyContent.GetChild(i);
			// Detach before Destroy so ForceRebuildLayoutImmediate ignores dying children on this frame.
			child.gameObject.SetActive(false);
			child.SetParent(null, worldPositionStays: false);
			Object.Destroy(child.gameObject);
		}
		if (_scrollRect != null) {
			_scrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>
	/// Clears the body and dispatches rendering for <paramref name="entry"/>.
	/// </summary>
	private void RenderEntry(NavEntry entry) {
		ClearBody();

		switch (entry.Kind) {
			case ViewKind.Home:
				RenderHome();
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

	/// <summary>
	/// Renders the Home landing screen with hero shortcuts, curated categories, and recently viewed pages.
	/// </summary>
	private void RenderHome() {
		_headerTitle.text = "STATIONPEDIA";

		bool hasManual = StationpediaDataAdapter.HasSurvivalManual();
		bool hasMechanics = StationpediaAscendedCompat.IsInstalled
			&& (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0 || StationpediaDataAdapter.FindPage("GameMechanics") != null);

		if (hasManual || hasMechanics) {
			GameObject heroRow1 = ScreenBuilder.CreateRow(_bodyContent, "HeroRow1", height: 38f, spacing: 6f);
			if (hasManual) {
				ScreenButtonBuilder.Create(heroRow1.transform, "SURVIVAL MANUAL", () => OpenPage("SurvivalManual"), height: 38f, variant: ScreenVariant.Accent);
			}
			if (hasMechanics) {
				ScreenButtonBuilder.Create(heroRow1.transform, "GAME MECHANICS", OpenGameMechanics, height: 38f, variant: ScreenVariant.Info);
			}
		}

		GameObject heroRow2 = ScreenBuilder.CreateRow(_bodyContent, "HeroRow2", height: 36f, spacing: 6f);
		ScreenButtonBuilder.Create(heroRow2.transform, "GUIDES", () => Navigate(new NavEntry(ViewKind.Guides)), height: 36f, variant: ScreenVariant.Accent);
		ScreenButtonBuilder.Create(heroRow2.transform, "UNIVERSE", () => Navigate(new NavEntry(ViewKind.Lore)), height: 36f, variant: ScreenVariant.Info);

		List<HomeCategoryCard> homeCards = StationpediaDataAdapter.GetHomeCategoryCards();
		if (homeCards.Count > 0) {
			ScreenListBuilder.CreateTwoColumnGrid(
				_bodyContent,
				homeCards,
				"CatRow",
				rowHeight: 30f,
				spacing: 5f,
				(row, card) => ScreenListBuilder.CreateGridCard(row, card.Title, card.Icon, () => OpenPage(card.PageKey))
			);
		}
		ScreenButtonBuilder.Create(
			_bodyContent,
			"ALL CATEGORIES",
			() => Navigate(new NavEntry(ViewKind.CategoryList)),
			height: homeCards.Count > 0 ? 26f : 32f,
			variant: ScreenVariant.Neutral
		);

		if (_recentPages.Count > 0) {
			ScreenBuilder.CreateSectionHeader(_bodyContent, "RECENTLY VIEWED", ScreenTheme.TextMuted);
			List<StationpediaPage> recentResolved = new();
			for (int i = 0; i < _recentPages.Count; i++) {
				StationpediaPage p = StationpediaDataAdapter.FindPage(_recentPages[i]);
				if (p != null) recentResolved.Add(p);
			}
			StationpediaUiWidgets.RenderPageGrid(_bodyContent, recentResolved, OpenPage);
		}
	}

	/// <summary>
	/// Opens the Stationpedia Ascended Game Mechanics index or single mechanics overview page.
	/// </summary>
	private void OpenGameMechanics() {
		if (StationpediaDataAdapter.GetGameMechanicsPages().Count > 0) {
			Navigate(new NavEntry(ViewKind.Mechanics));
		} else if (StationpediaDataAdapter.FindPage("GameMechanics") != null) {
			OpenPage("GameMechanics");
		}
	}

	/// <summary>
	/// Renders an alphabetical 2-column directory of all Stationpedia categories.
	/// </summary>
	private void RenderCategoryList() {
		_headerTitle.text = "ALL CATEGORIES";
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		List<string> names = new(categories.Keys);
		names.Sort(StringComparer.OrdinalIgnoreCase);

		if (names.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "Stationpedia data is not loaded yet.", ScreenTheme.TextMuted);
			return;
		}

		ScreenListBuilder.CreateTwoColumnGrid(
			_bodyContent,
			names,
			"AllCatRow",
			rowHeight: 28f,
			spacing: 5f,
			(row, catName) => ScreenListBuilder.CreateGridCard(
				row,
				$"{catName} ({categories[catName].Count})",
				null,
				() => Navigate(new NavEntry(ViewKind.CategoryItems, catName)),
				height: 28f
			)
		);
	}

	/// <summary>
	/// Renders all Stationpedia pages belonging to <paramref name="categoryName"/>.
	/// </summary>
	private void RenderCategoryItems(string categoryName) {
		_headerTitle.text = categoryName.ToUpperInvariant();
		Dictionary<string, List<StationpediaPage>> categories = StationpediaDataAdapter.GetCategories();
		if (!categories.TryGetValue(categoryName, out List<StationpediaPage> pages) || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "No pages found in this category.", ScreenTheme.TextMuted);
			return;
		}

		StationpediaUiWidgets.RenderPageGrid(_bodyContent, pages, OpenPage);
	}

	/// <summary>
	/// Renders a vertical list of titled page rows for Guides, Mechanics, or Universe views.
	/// </summary>
	private void RenderPageList(string title, IReadOnlyList<StationpediaPage> pages) {
		_headerTitle.text = title;
		if (pages == null || pages.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, "No entries available.", ScreenTheme.TextMuted);
			return;
		}

		for (int i = 0; i < pages.Count; i++) {
			AddPageRow(pages[i]);
		}
	}

	/// <summary>
	/// Renders ranked search matches for <paramref name="query"/> grouped by category.
	/// </summary>
	private void RenderSearchResults(string query) {
		_headerTitle.text = $"SEARCH: {query.ToUpperInvariant()}";
		List<SearchGroup> groups = StationpediaDataAdapter.Search(query);
		if (groups.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_bodyContent, $"No Stationpedia entries matched \"{query}\".", ScreenTheme.TextMuted);
			return;
		}

		for (int g = 0; g < groups.Count; g++) {
			SearchGroup group = groups[g];
			ScreenBuilder.CreateSectionHeader(_bodyContent, $"{group.Category.ToUpperInvariant()} ({group.Pages.Count})", ScreenTheme.TextMuted);
			StationpediaUiWidgets.RenderPageGrid(_bodyContent, group.Pages, OpenPage);
		}
	}

	/// <summary>
	/// Looks up <paramref name="pageKey"/>, records it as recently viewed, and delegates rendering to <see cref="StationpediaPageRenderer"/>.
	/// </summary>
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

	/// <summary>
	/// Adds a full-width clickable row for <paramref name="page"/> with its resolved icon.
	/// </summary>
	private void AddPageRow(StationpediaPage page) {
		string title = StationpediaDataAdapter.GetCleanTitle(page);
		Sprite icon = StationpediaDataAdapter.ResolvePageIcon(page);
		Texture tex = icon != null ? icon.texture : null;
		string key = page.Key;
		Button btn = ScreenListBuilder.CreateItem(_bodyContent, title, tex, () => OpenPage(key), height: 28f);
		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) lbl.fontSize = 13f;
	}

	/// <summary>
	/// Scrolls the reading pane so the table-of-contents anchor matching <paramref name="anchorKey"/> sits at the top.
	/// </summary>
	private void ScrollToAnchor(string anchorKey) {
		if (_tocAnchors.TryGetValue(anchorKey, out RectTransform target)) {
			ScreenListBuilder.ScrollToChild(_scrollRect, target);
		}
	}

	/// <summary>
	/// Prepends <paramref name="pageKey"/> to the recently viewed list, capping at <see cref="MaxRecentPages"/>.
	/// </summary>
	private void RecordRecent(string pageKey) {
		_recentPages.RemoveAll(k => string.Equals(k, pageKey, StringComparison.OrdinalIgnoreCase));
		_recentPages.Insert(0, pageKey);
		if (_recentPages.Count > MaxRecentPages) {
			_recentPages.RemoveRange(MaxRecentPages, _recentPages.Count - MaxRecentPages);
		}
	}
}
