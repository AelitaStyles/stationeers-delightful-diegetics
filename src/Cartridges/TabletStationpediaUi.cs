// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Compat;
using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Hosts the interactive Stationpedia navigation shell on Tablet and Console WorldSpace screens
/// using <see cref="Stationeers.UiKit"/>. Uses a single-pane stack on narrow handheld/1x1 displays
/// and a two-pane master-detail split (section browser on the left, entry page reader on the right)
/// on wide (2x1) and large multi-tile consoles.
/// </summary>
internal sealed partial class TabletStationpediaUi {
	/// <summary>Active page or index view displayed in the Stationpedia browser.</summary>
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

	/// <summary>Single entry in the Stationpedia browser navigation history stack.</summary>
	private readonly struct NavEntry {
		public ViewKind Kind { get; }
		public string Key { get; }

		public NavEntry(ViewKind kind, string key = "") {
			Kind = kind;
			Key = key ?? string.Empty;
		}
	}

	/// <summary>Cached sidebar navigation button and its target view binding.</summary>
	private sealed class SidebarRowBinding {
		public Button Button;
		public TextMeshProUGUI Label;
		public ViewKind TargetKind;
		public string TargetKey;
		public ScreenVariant? BaseVariant;
	}

	private const int MaxRecentPages = 12;
	private const float WideConsoleWidthThreshold = 620f;

	private readonly ScreenViewportScaler _scaler;
	private readonly GameObject _sidebarWrapper;
	private readonly LayoutElement _sidebarLayout;
	private readonly ScrollRect _sidebarScrollRect;
	private readonly RectTransform _sidebarContent;
	private readonly ScrollRect _scrollRect;
	private readonly RectTransform _bodyContent;
	private readonly GameObject _navRow;
	private readonly GameObject _titleRow;
	private readonly Button _searchButton;
	private readonly Button _backButton;
	private readonly Button _forwardButton;
	private readonly TextMeshProUGUI _headerTitle;
	private readonly ScreenInlineInput _searchInput;
	private readonly StationpediaPageRenderer _pageRenderer;
	private readonly Action _onInteraction;

	private readonly List<NavEntry> _history = new();
	private readonly List<string> _recentPages = new();
	private readonly List<SidebarRowBinding> _sidebarRows = new();
	private readonly Dictionary<string, RectTransform> _tocAnchors = new(StringComparer.OrdinalIgnoreCase);

	private int _historyIndex = -1;
	private NavEntry _wideSidebarEntry = new(ViewKind.Home);
	private string _wideActivePageKey = string.Empty;
	private bool _isWideConsole;
	private bool _isTallConsole;

	/// <summary>
	/// <c>true</c> while the diegetic inline search bar actively holds keyboard typing focus.
	/// </summary>
	public bool IsSearchFocused => _searchInput != null && _searchInput.IsFocused;

	/// <summary>
	/// Builds the Stationpedia tablet UI inside <paramref name="parent"/> and opens the Home view.
	/// </summary>
	public TabletStationpediaUi(Transform parent, Func<bool> focusValidator = null)
		: this(CreateTabletContent(parent, out ScreenViewportScaler scaler), scaler, focusValidator, onInteraction: null, onReturnIdle: null) { }

	/// <summary>
	/// Builds the Stationpedia browser inside an existing screen container (such as a Console circuitboard).
	/// </summary>
	public TabletStationpediaUi(
		RectTransform content,
		ScreenViewportScaler scaler,
		Func<bool> focusValidator = null,
		Action onInteraction = null,
		Action onReturnIdle = null
	) {
		_scaler = scaler;
		_onInteraction = onInteraction;

		_navRow = ScreenBuilder.CreateRow(content, "NavBar", height: 30f, spacing: 5f);
		ScreenButtonBuilder.CreateIconButton(_navRow.transform, "HomeBtn", ScreenAssets.Home, OnHomeClicked, size: 30f);
		_backButton = ScreenButtonBuilder.CreateIconButton(_navRow.transform, "BackBtn", ScreenAssets.ChevronLeft, GoBack, size: 30f);
		_forwardButton = ScreenButtonBuilder.CreateIconButton(_navRow.transform, "ForwardBtn", ScreenAssets.ChevronRight, GoForward, size: 30f);

		var (searchBtn, searchLabel) = ScreenInputBuilder.CreatePrompt(
			_navRow.transform,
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
		_searchButton = searchBtn;
		_searchInput = searchBtn.GetComponent<ScreenInlineInput>();

		if (onReturnIdle != null) {
			ScreenButtonBuilder.CreateIconButton(_navRow.transform, "IdleBtn", ScreenAssets.ClearCross, onReturnIdle, size: 30f);
		}

		_titleRow = ScreenBuilder.CreateRow(content, "HeaderRow", height: 20f, spacing: 6f);
		_headerTitle = UiPrimitives.CreateLabel(_titleRow.transform, "STATIONPEDIA", 13f, ScreenTheme.TextMuted, FontStyles.Bold);
		_headerTitle.enableWordWrapping = false;
		_headerTitle.overflowMode = TextOverflowModes.Ellipsis;
		_headerTitle.raycastTarget = false;
		LayoutElement titleLayout = _headerTitle.gameObject.AddComponent<LayoutElement>();
		titleLayout.flexibleWidth = 1f;
		titleLayout.preferredHeight = 20f;

		// Horizontal split container: left section browser (active on wide consoles) + right main reader.
		GameObject splitRow = ScreenBuilder.CreateRow(content, "SplitBody", height: -1f, spacing: 8f);
		splitRow.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (sideScroll, sideContent, _, _) = ScreenListBuilder.Create(
			splitRow.transform,
			height: -1f,
			showFrame: true,
			autoHideStepButtons: true
		);
		_sidebarScrollRect = sideScroll;
		_sidebarContent = sideContent;
		_sidebarWrapper = sideScroll.transform.parent.gameObject;
		_sidebarLayout = _sidebarWrapper.GetComponent<LayoutElement>();
		_sidebarLayout.flexibleWidth = 0f;
		_sidebarLayout.minWidth = 256f;
		_sidebarLayout.preferredWidth = 256f;
		_sidebarLayout.flexibleHeight = 1f;
		VerticalLayoutGroup sideVlg = _sidebarContent.GetComponent<VerticalLayoutGroup>();
		if (sideVlg != null) {
			sideVlg.spacing = 4f;
			sideVlg.padding = new RectOffset(4, 4, 4, 6);
		}
		if (_onInteraction != null) {
			_sidebarScrollRect.onValueChanged.AddListener(_ => _onInteraction());
		}
		_sidebarWrapper.SetActive(false);

		var (scroll, bodyContent, _, _) = ScreenListBuilder.Create(
			splitRow.transform,
			height: -1f,
			showFrame: true,
			autoHideStepButtons: true
		);
		_scrollRect = scroll;
		if (_onInteraction != null) {
			_scrollRect.onValueChanged.AddListener(_ => _onInteraction());
		}
		_bodyContent = bodyContent;
		VerticalLayoutGroup bodyVlg = _bodyContent.GetComponent<VerticalLayoutGroup>();
		if (bodyVlg != null) {
			bodyVlg.spacing = 8f;
			bodyVlg.padding = new RectOffset(8, 8, 8, 10);
		}
		_pageRenderer = new StationpediaPageRenderer(_bodyContent, _tocAnchors, OpenPage, ScrollToAnchor);

		if (_scaler != null && _scaler.VirtualSize.x > 1f && _scaler.VirtualSize.y > 1f) {
			ApplyViewportMetrics(_scaler.VirtualSize);
		}

		InitialiseLandingView();
	}

	/// <summary>
	/// Adapts single-pane vs two-pane split layout, toolbar chrome, and column counts when mounted
	/// on wide (2x1), large, or tall (1x2) consoles.
	/// </summary>
	public void OnViewportResized(Vector2 virtualSize) {
		if (virtualSize.x <= 1f || virtualSize.y <= 1f) {
			return;
		}
		bool prevWide = _isWideConsole;
		bool changed = ApplyViewportMetrics(virtualSize);
		if (!changed) {
			return;
		}

		if (_isWideConsole && !prevWide) {
			TransitionToWideMode();
		} else if (!_isWideConsole && prevWide) {
			if (_historyIndex >= 0 && _historyIndex < _history.Count) {
				RenderSinglePaneEntry(_history[_historyIndex]);
			} else {
				NavigateSinglePane(new NavEntry(ViewKind.Home));
			}
		} else if (_isWideConsole) {
			RenderWideSidebar(_wideSidebarEntry);
			RenderWideDetailPage(_wideActivePageKey);
		} else if (_historyIndex >= 0 && _historyIndex < _history.Count) {
			RenderSinglePaneEntry(_history[_historyIndex]);
		}
	}

	/// <summary>Adapts header, sidebar, and renderer layout to the current virtual viewport size.</summary>
	private bool ApplyViewportMetrics(Vector2 virtualSize) {
		bool wide = virtualSize.x >= WideConsoleWidthThreshold;
		bool tall = ScreenViewportScaler.ClassifyAspect(virtualSize) == ScreenAspectLayout.Tall;
		float desiredSideWidth = Mathf.Clamp(Mathf.Round(virtualSize.x * 0.34f), 248f, 320f);
		bool sideWidthChanged = wide && _sidebarLayout != null && Mathf.Abs(_sidebarLayout.preferredWidth - desiredSideWidth) > 1f;

		bool changed = wide != _isWideConsole || tall != _isTallConsole || sideWidthChanged;
		_isWideConsole = wide;
		_isTallConsole = tall;

		bool detailWide = wide && (virtualSize.x - desiredSideWidth) >= WideConsoleWidthThreshold;
		_pageRenderer.SetViewportMetrics(detailWide, tall);

		if (_sidebarWrapper != null) {
			_sidebarWrapper.SetActive(wide);
			if (wide && _sidebarLayout != null) {
				_sidebarLayout.minWidth = desiredSideWidth;
				_sidebarLayout.preferredWidth = desiredSideWidth;
				_sidebarLayout.flexibleWidth = 0f;
			}
		}

		if (_titleRow != null && _navRow != null && _headerTitle != null && _searchButton != null) {
			LayoutElement searchLe = _searchButton.GetComponent<LayoutElement>();
			LayoutElement titleLe = _headerTitle.GetComponent<LayoutElement>();
			if (wide) {
				_titleRow.SetActive(false);
				_headerTitle.transform.SetParent(_navRow.transform, worldPositionStays: false);
				_headerTitle.transform.SetSiblingIndex(3);
				_headerTitle.margin = new Vector4(6f, 0f, 6f, 0f);
				titleLe.preferredHeight = 30f;
				if (searchLe != null) {
					searchLe.flexibleWidth = 0f;
					searchLe.minWidth = 220f;
					searchLe.preferredWidth = 240f;
				}
			} else {
				_titleRow.SetActive(true);
				_headerTitle.transform.SetParent(_titleRow.transform, worldPositionStays: false);
				_headerTitle.transform.SetSiblingIndex(0);
				_headerTitle.margin = Vector4.zero;
				titleLe.preferredHeight = 20f;
				if (searchLe != null) {
					searchLe.minWidth = 0f;
					searchLe.preferredWidth = -1f;
					searchLe.flexibleWidth = 1f;
				}
			}
		}

		return changed;
	}

	private const int SinglePaneGridColumns = 2;

	/// <summary>Creates the standalone tablet screen container and returns its content root.</summary>
	private static RectTransform CreateTabletContent(Transform parent, out ScreenViewportScaler scaler) {
		var (root, content) = TabletScreenHost.CreateScreen(
			parent,
			"StationpediaScreen",
			ScreenStyle.Terminal,
			referenceSize: 380f,
			scaleMode: ScreenScaleMode.FitReference
		);
		scaler = root.GetComponent<ScreenViewportScaler>();
		return content;
	}

	/// <summary>
	/// Clears search input and returns the browser to its default landing state.
	/// </summary>
	public void ResetToHome() {
		BlurSearch();
		_searchInput?.SetValue(string.Empty, notify: false);
		_history.Clear();
		_historyIndex = -1;
		_wideSidebarEntry = new NavEntry(ViewKind.Home);
		_wideActivePageKey = string.Empty;
		InitialiseLandingView();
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
		if (_isWideConsole) {
			OpenWidePage(pageKey);
		} else {
			NavigateSinglePane(new NavEntry(ViewKind.Page, pageKey));
		}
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
				if (_isWideConsole) {
					SetWideSidebar(new NavEntry(ViewKind.Search, trimmed));
				} else {
					NavigateSinglePane(new NavEntry(ViewKind.Search, trimmed));
				}
			}
		}
	}

	/// <summary>Opens the initial landing view for the current single-pane or wide-console layout.</summary>
	private void InitialiseLandingView() {
		if (_isWideConsole) {
			TransitionToWideMode();
		} else {
			NavigateSinglePane(new NavEntry(ViewKind.Home));
		}
	}

	/// <summary>Migrates active navigation state into the dual-pane console sidebar and reader layout.</summary>
	private void TransitionToWideMode() {
		// Preserve any currently viewed article page, or pick the default landing page for the right reader.
		if (string.IsNullOrEmpty(_wideActivePageKey)) {
			if (_historyIndex >= 0 && _historyIndex < _history.Count && _history[_historyIndex].Kind == ViewKind.Page) {
				_wideActivePageKey = _history[_historyIndex].Key;
			} else {
				_wideActivePageKey = ResolveDefaultLandingPageKey();
			}
		}

		// Keep any active list view in the left sidebar; otherwise show the root section browser.
		if (_historyIndex >= 0 && _historyIndex < _history.Count && _history[_historyIndex].Kind != ViewKind.Page) {
			_wideSidebarEntry = _history[_historyIndex];
		} else {
			_wideSidebarEntry = new NavEntry(ViewKind.Home);
		}

		if (!string.IsNullOrEmpty(_wideActivePageKey) && (_history.Count == 0 || _history[_history.Count - 1].Kind != ViewKind.Page || !string.Equals(_history[_history.Count - 1].Key, _wideActivePageKey, StringComparison.OrdinalIgnoreCase))) {
			_history.Clear();
			_history.Add(new NavEntry(ViewKind.Page, _wideActivePageKey));
			_historyIndex = 0;
		}

		UpdateNavButtons();
		RenderWideSidebar(_wideSidebarEntry);
		RenderWideDetailPage(_wideActivePageKey);
	}

	/// <summary>Selects the default landing article key (Survival Manual, first home card, or first guide).</summary>
	private static string ResolveDefaultLandingPageKey() {
		if (StationpediaDataAdapter.HasSurvivalManual() && StationpediaDataAdapter.FindPage("SurvivalManual") != null) {
			return "SurvivalManual";
		}
		List<HomeCategoryCard> cards = StationpediaDataAdapter.GetHomeCategoryCards();
		if (cards.Count > 0 && !string.IsNullOrEmpty(cards[0].PageKey)) {
			return cards[0].PageKey;
		}
		IReadOnlyList<StationpediaPage> guides = StationpediaDataAdapter.GetGuidePages();
		if (guides.Count > 0) {
			return guides[0].Key;
		}
		return string.Empty;
	}

	/// <summary>Clears search and returns the active pane or sidebar to the home screen.</summary>
	private void OnHomeClicked() {
		_onInteraction?.Invoke();
		BlurSearch();
		_searchInput?.SetValue(string.Empty, notify: false);
		if (_isWideConsole) {
			SetWideSidebar(new NavEntry(ViewKind.Home));
			if (string.IsNullOrEmpty(_wideActivePageKey)) {
				string def = ResolveDefaultLandingPageKey();
				if (!string.IsNullOrEmpty(def)) {
					OpenWidePage(def);
				}
			}
		} else {
			NavigateSinglePane(new NavEntry(ViewKind.Home));
		}
	}

	/// <summary>Updates live search results in the sidebar or single-pane history as the query changes.</summary>
	private void OnSearchChanged(string query) {
		_onInteraction?.Invoke();
		string trimmed = query?.Trim() ?? string.Empty;

		if (_isWideConsole) {
			if (string.IsNullOrEmpty(trimmed)) {
				if (_wideSidebarEntry.Kind == ViewKind.Search) {
					SetWideSidebar(new NavEntry(ViewKind.Home));
				}
			} else {
				SetWideSidebar(new NavEntry(ViewKind.Search, trimmed));
			}
			return;
		}

		if (string.IsNullOrEmpty(trimmed)) {
			if (_historyIndex >= 0 && _history[_historyIndex].Kind == ViewKind.Search) {
				if (_historyIndex > 0) {
					GoBack();
				} else {
					NavigateSinglePane(new NavEntry(ViewKind.Home));
				}
			}
			return;
		}

		if (_historyIndex >= 0 && _history[_historyIndex].Kind == ViewKind.Search) {
			if (_historyIndex < _history.Count - 1) {
				_history.RemoveRange(_historyIndex + 1, _history.Count - 1 - _historyIndex);
			}
			_history[_historyIndex] = new NavEntry(ViewKind.Search, trimmed);
			UpdateNavButtons();
			RenderSinglePaneEntry(_history[_historyIndex]);
			return;
		}

		NavigateSinglePane(new NavEntry(ViewKind.Search, trimmed));
	}

	/// <summary>Commits the submitted search query to the sidebar or single-pane view.</summary>
	private void OnSearchSubmitted(string query) {
		string trimmed = query?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(trimmed)) {
			return;
		}
		if (_isWideConsole) {
			SetWideSidebar(new NavEntry(ViewKind.Search, trimmed));
		} else {
			NavigateSinglePane(new NavEntry(ViewKind.Search, trimmed));
		}
	}

	/// <summary>Opens an article in the wide-console reader pane and records it in navigation history.</summary>
	private void OpenWidePage(string pageKey) {
		_onInteraction?.Invoke();
		_wideActivePageKey = pageKey;

		if (_historyIndex >= 0 && _historyIndex < _history.Count - 1) {
			_history.RemoveRange(_historyIndex + 1, _history.Count - 1 - _historyIndex);
		}
		if (_history.Count == 0
			|| _history[_history.Count - 1].Kind != ViewKind.Page
			|| !string.Equals(_history[_history.Count - 1].Key, pageKey, StringComparison.OrdinalIgnoreCase)) {
			_history.Add(new NavEntry(ViewKind.Page, pageKey));
			_historyIndex = _history.Count - 1;
		}

		UpdateNavButtons();
		RenderWideDetailPage(pageKey);
		UpdateSidebarSelectionVisuals();
	}

	/// <summary>Switches the wide-console left sidebar to <paramref name="sidebarEntry"/>.</summary>
	private void SetWideSidebar(NavEntry sidebarEntry) {
		_onInteraction?.Invoke();
		_wideSidebarEntry = sidebarEntry;
		RenderWideSidebar(sidebarEntry);
	}

	/// <summary>Pushes <paramref name="entry"/> onto single-pane history and renders it.</summary>
	private void NavigateSinglePane(NavEntry entry) {
		_onInteraction?.Invoke();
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
		RenderSinglePaneEntry(entry);
	}

	/// <summary>Navigates one step backwards in history.</summary>
	private void GoBack() => NavigateHistory(-1);

	/// <summary>Navigates one step forwards in history.</summary>
	private void GoForward() => NavigateHistory(1);

	/// <summary>Steps through navigation history by <paramref name="delta"/> and refreshes the active pane.</summary>
	private void NavigateHistory(int delta) {
		int nextIndex = _historyIndex + delta;
		if (nextIndex < 0 || nextIndex >= _history.Count) return;
		_onInteraction?.Invoke();
		_historyIndex = nextIndex;
		UpdateNavButtons();

		NavEntry entry = _history[_historyIndex];
		if (_isWideConsole) {
			if (entry.Kind == ViewKind.Page) {
				_wideActivePageKey = entry.Key;
				RenderWideDetailPage(_wideActivePageKey);
				UpdateSidebarSelectionVisuals();
			} else {
				SetWideSidebar(entry);
			}
		} else {
			RenderSinglePaneEntry(entry);
		}
	}

	/// <summary>Updates back and forward button interactability from the current history cursor.</summary>
	private void UpdateNavButtons() {
		if (_backButton != null) {
			_backButton.interactable = _historyIndex > 0;
		}
		if (_forwardButton != null) {
			_forwardButton.interactable = _historyIndex >= 0 && _historyIndex < _history.Count - 1;
		}
	}

	/// <summary>Destroys all children under <paramref name="container"/> and resets <paramref name="scroll"/> to the top.</summary>
	private static void ClearContainer(RectTransform container, ScrollRect scroll) {
		for (int i = container.childCount - 1; i >= 0; i--) {
			Transform child = container.GetChild(i);
			child.gameObject.SetActive(false);
			child.SetParent(null, worldPositionStays: false);
			Object.Destroy(child.gameObject);
		}
		if (scroll != null) {
			scroll.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Moves <paramref name="pageKey"/> to the front of the recently viewed list.</summary>
	private void RecordRecent(string pageKey) {
		_recentPages.RemoveAll(k => string.Equals(k, pageKey, StringComparison.OrdinalIgnoreCase));
		_recentPages.Insert(0, pageKey);
		if (_recentPages.Count > MaxRecentPages) {
			_recentPages.RemoveRange(MaxRecentPages, _recentPages.Count - MaxRecentPages);
		}
	}
}
