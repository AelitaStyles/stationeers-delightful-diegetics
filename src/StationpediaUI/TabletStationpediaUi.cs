// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.StationpediaUI;

/// <summary>Builds the top navigation toolbar and title header for <see cref="StationpediaShellChrome"/>.</summary>
internal static class StationpediaToolbarBuilder {
	/// <summary>Creates the standalone tablet screen container and returns its content root.</summary>
	public static RectTransform CreateTabletContent(Transform parent, out ScreenViewportScaler scaler) {
		var (root, content) = TabletScreenHost.CreateScreen(
			parent, "StationpediaScreen", ScreenStyle.Terminal,
			referenceSize: 380f, scaleMode: ScreenScaleMode.FitReference);
		scaler = root.GetComponent<ScreenViewportScaler>();
		return content;
	}

	/// <summary>Builds the top navigation toolbar with Home, Back, Forward, inline Search, and optional Idle buttons.</summary>
	public static (GameObject NavRow, Button BackBtn, Button ForwardBtn, Button SearchBtn, ScreenInlineInput SearchInput) BuildNavBar(
		RectTransform content,
		Func<bool> focusValidator,
		Action onReturnIdle,
		Action onHome,
		Action onBack,
		Action onForward,
		Action<string> onSearchSubmitted,
		Action<string> onSearchChanged
	) {
		GameObject navRow = ScreenBuilder.CreateRow(content, "NavBar", height: 30f, spacing: 5f);
		ScreenButtonBuilder.CreateIconButton(navRow.transform, "HomeBtn", ScreenAssets.Home, onHome, size: 30f);
		Button backBtn = ScreenButtonBuilder.CreateIconButton(navRow.transform, "BackBtn", ScreenAssets.ChevronLeft, onBack, size: 30f);
		Button forwardBtn = ScreenButtonBuilder.CreateIconButton(navRow.transform, "ForwardBtn", ScreenAssets.ChevronRight, onForward, size: 30f);

		var (searchBtn, searchLabel) = ScreenInputBuilder.CreatePrompt(
			navRow.transform, "Search Stationpedia", "Search...", string.Empty,
			onSearchSubmitted, height: 30f, onValueChanged: onSearchChanged,
			unlockCursorWhenFocused: true, focusValidator: focusValidator);
		if (searchLabel != null) searchLabel.fontSize = 13f;
		ScreenInlineInput searchInput = searchBtn.GetComponent<ScreenInlineInput>();

		if (onReturnIdle != null) {
			ScreenButtonBuilder.CreateIconButton(navRow.transform, "IdleBtn", ScreenAssets.ClearCross, onReturnIdle, size: 30f);
		}
		return (navRow, backBtn, forwardBtn, searchBtn, searchInput);
	}

	/// <summary>Builds the narrow-mode title header row.</summary>
	public static (GameObject Row, TextMeshProUGUI Title) BuildTitleRow(RectTransform content) {
		GameObject titleRow = ScreenBuilder.CreateRow(content, "HeaderRow", height: 20f, spacing: 6f);
		TextMeshProUGUI headerTitle = UiPrimitives.CreateLabel(titleRow.transform, "STATIONPEDIA", 13f, ScreenTheme.TextMuted, FontStyles.Bold);
		headerTitle.enableWordWrapping = false;
		headerTitle.overflowMode = TextOverflowModes.Ellipsis;
		headerTitle.raycastTarget = false;
		LayoutElement titleLayout = headerTitle.gameObject.AddComponent<LayoutElement>();
		titleLayout.flexibleWidth = 1f;
		titleLayout.preferredHeight = 20f;
		return (titleRow, headerTitle);
	}
}

/// <summary>Builds the horizontal split sidebar and body scroll panes for <see cref="StationpediaShellChrome"/>.</summary>
internal static class StationpediaPaneBuilder {
	/// <summary>Builds the horizontal split container with left sidebar scroll pane and right body scroll pane.</summary>
	public static (
		ScrollRect SideScroll,
		RectTransform SideContent,
		GameObject SideWrapper,
		LayoutElement SideLayout,
		ScrollRect BodyScroll,
		RectTransform BodyContent
	) BuildSplitPanes(RectTransform content, Action onInteraction) {
		GameObject splitRow = ScreenBuilder.CreateRow(content, "SplitBody", height: -1f, spacing: 8f);
		splitRow.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (sideScroll, sideContent, _, _) = ScreenListBuilder.Create(splitRow.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		GameObject wrapper = sideScroll.transform.parent.gameObject;
		LayoutElement layout = wrapper.GetComponent<LayoutElement>();
		layout.flexibleWidth = 0f;
		layout.minWidth = 256f;
		layout.preferredWidth = 256f;
		layout.flexibleHeight = 1f;

		VerticalLayoutGroup sideVlg = sideContent.GetComponent<VerticalLayoutGroup>();
		if (sideVlg != null) {
			sideVlg.spacing = 4f;
			sideVlg.padding = new RectOffset(4, 4, 4, 6);
		}
		if (onInteraction != null) sideScroll.onValueChanged.AddListener(_ => onInteraction());
		wrapper.SetActive(false);

		var (bodyScroll, bodyContent, _, _) = ScreenListBuilder.Create(splitRow.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		if (onInteraction != null) bodyScroll.onValueChanged.AddListener(_ => onInteraction());
		VerticalLayoutGroup bodyVlg = bodyContent.GetComponent<VerticalLayoutGroup>();
		if (bodyVlg != null) {
			bodyVlg.spacing = 8f;
			bodyVlg.padding = new RectOffset(8, 8, 8, 10);
		}

		return (sideScroll, sideContent, wrapper, layout, bodyScroll, bodyContent);
	}
}

/// <summary>
/// Manages the toolbar, search input, split scroll panes, and responsive
/// single/wide chrome for <see cref="TabletStationpediaUi"/>.
/// </summary>
internal sealed class StationpediaShellChrome {
	private const float WideConsoleWidthThreshold = 620f;

	private readonly ScreenViewportScaler _scaler;
	private readonly GameObject _sidebarWrapper;
	private readonly LayoutElement _sidebarLayout;
	private readonly GameObject _navRow;
	private readonly GameObject _titleRow;
	private readonly Button _searchButton;
	private readonly Button _backButton;
	private readonly Button _forwardButton;
	private readonly TextMeshProUGUI _headerTitle;
	private readonly ScreenInlineInput _searchInput;

	/// <summary>Left sidebar scroll view (active on wide consoles).</summary>
	public ScrollRect SidebarScrollRect { get; }

	/// <summary>Left sidebar content root.</summary>
	public RectTransform SidebarContent { get; }

	/// <summary>Main reading pane scroll view.</summary>
	public ScrollRect BodyScrollRect { get; }

	/// <summary>Main reading pane content root.</summary>
	public RectTransform BodyContent { get; }

	/// <summary><c>true</c> while the inline search bar holds keyboard focus.</summary>
	public bool IsSearchFocused => _searchInput != null && _searchInput.IsFocused;

	/// <summary>Builds the Stationpedia navigation chrome inside <paramref name="content"/>.</summary>
	public StationpediaShellChrome(
		RectTransform content,
		ScreenViewportScaler scaler,
		Func<bool> focusValidator,
		Action onInteraction,
		Action onReturnIdle,
		Action onHome,
		Action onBack,
		Action onForward,
		Action<string> onSearchSubmitted,
		Action<string> onSearchChanged
	) {
		_scaler = scaler;
		(_navRow, _backButton, _forwardButton, _searchButton, _searchInput) = StationpediaToolbarBuilder.BuildNavBar(
			content, focusValidator, onReturnIdle, onHome, onBack, onForward, onSearchSubmitted, onSearchChanged);
		(_titleRow, _headerTitle) = StationpediaToolbarBuilder.BuildTitleRow(content);
		(SidebarScrollRect, SidebarContent, _sidebarWrapper, _sidebarLayout, BodyScrollRect, BodyContent) =
			StationpediaPaneBuilder.BuildSplitPanes(content, onInteraction);
	}

	/// <summary>Destroys all children under <paramref name="container"/> and resets <paramref name="scroll"/> to the top.</summary>
	public static void ClearContainer(RectTransform container, ScrollRect scroll) {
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

	/// <summary>Returns the current virtual viewport size if available.</summary>
	public Vector2 GetVirtualSize() => _scaler != null ? _scaler.VirtualSize : Vector2.zero;

	/// <summary>Recalculates viewport scaling after mounting into a Tablet screen.</summary>
	public void RefreshViewport() => _scaler?.UpdateViewportScale();

	/// <summary>Releases inline search focus if active.</summary>
	public void BlurSearch() => _searchInput?.Blur(submit: false);

	/// <summary>Sets the inline search bar text without firing change notifications.</summary>
	public void SetSearchText(string value) => _searchInput?.SetValue(value, notify: false);

	/// <summary>Sets the header title text.</summary>
	public void SetHeaderTitle(string title) => _headerTitle.text = title;

	/// <summary>Updates back and forward button interactability.</summary>
	public void UpdateNavButtons(bool canBack, bool canForward) {
		if (_backButton != null) _backButton.interactable = canBack;
		if (_forwardButton != null) _forwardButton.interactable = canForward;
	}

	/// <summary>Scrolls the active reading pane by <paramref name="delta"/>.</summary>
	public void ScrollBodyBy(Vector2 delta) {
		if (BodyScrollRect == null || BodyContent == null) return;
		float contentHeight = BodyContent.rect.height;
		float viewportHeight = BodyScrollRect.viewport != null ? BodyScrollRect.viewport.rect.height : 0f;
		float scrollable = contentHeight - viewportHeight;
		if (scrollable <= 1f) return;

		float step = (delta.y * 48f) / scrollable;
		BodyScrollRect.verticalNormalizedPosition = Mathf.Clamp01(BodyScrollRect.verticalNormalizedPosition + step);
	}

	/// <summary>Scrolls the main body pane to a target child anchor.</summary>
	public void ScrollToChild(RectTransform target) => ScreenListBuilder.ScrollToChild(BodyScrollRect, target);

	/// <summary>Adapts sidebar width, header chrome, and layout flags to <paramref name="virtualSize"/>.</summary>
	public bool ApplyViewportMetrics(
		Vector2 virtualSize,
		ref bool isWideConsole,
		ref bool isTallConsole,
		out bool detailWide
	) {
		bool wide = virtualSize.x >= WideConsoleWidthThreshold;
		bool tall = ScreenViewportScaler.ClassifyAspect(virtualSize) == ScreenAspectLayout.Tall;
		float desiredSideWidth = Mathf.Clamp(Mathf.Round(virtualSize.x * 0.34f), 248f, 320f);
		bool sideWidthChanged = wide && _sidebarLayout != null && Mathf.Abs(_sidebarLayout.preferredWidth - desiredSideWidth) > 1f;

		bool changed = wide != isWideConsole || tall != isTallConsole || sideWidthChanged;
		isWideConsole = wide;
		isTallConsole = tall;
		detailWide = wide && (virtualSize.x - desiredSideWidth) >= WideConsoleWidthThreshold;

		ApplySidebarLayout(wide, desiredSideWidth);
		ApplyHeaderLayout(wide);
		return changed;
	}

	private void ApplySidebarLayout(bool wide, float desiredSideWidth) {
		if (_sidebarWrapper == null) return;
		_sidebarWrapper.SetActive(wide);
		if (wide && _sidebarLayout != null) {
			_sidebarLayout.minWidth = desiredSideWidth;
			_sidebarLayout.preferredWidth = desiredSideWidth;
			_sidebarLayout.flexibleWidth = 0f;
		}
	}

	private void ApplyHeaderLayout(bool wide) {
		if (_titleRow == null || _navRow == null || _headerTitle == null || _searchButton == null) {
			return;
		}
		LayoutElement searchLe = _searchButton.GetComponent<LayoutElement>();
		LayoutElement titleLe = _headerTitle.GetComponent<LayoutElement>();
		if (wide) {
			_titleRow.SetActive(false);
			_headerTitle.transform.SetParent(_navRow.transform, worldPositionStays: false);
			_headerTitle.transform.SetSiblingIndex(3);
			_headerTitle.margin = new Vector4(6f, 0f, 6f, 0f);
			titleLe.preferredHeight = 30f;
			SetSearchLayout(searchLe, flexibleWidth: 0f, minWidth: 220f, preferredWidth: 240f);
		} else {
			_titleRow.SetActive(true);
			_headerTitle.transform.SetParent(_titleRow.transform, worldPositionStays: false);
			_headerTitle.transform.SetSiblingIndex(0);
			_headerTitle.margin = Vector4.zero;
			titleLe.preferredHeight = 20f;
			SetSearchLayout(searchLe, flexibleWidth: 1f, minWidth: 0f, preferredWidth: -1f);
		}
	}

	private static void SetSearchLayout(LayoutElement searchLe, float flexibleWidth, float minWidth, float preferredWidth) {
		if (searchLe == null) return;
		searchLe.flexibleWidth = flexibleWidth;
		searchLe.minWidth = minWidth;
		searchLe.preferredWidth = preferredWidth;
	}
}

/// <summary>
/// Hosts the interactive Stationpedia navigation shell on Tablet and Console WorldSpace screens
/// using <see cref="Stationeers.UiKit"/>. Uses a single-pane stack on narrow handheld/1x1 displays
/// and a two-pane master-detail split (section browser on the left, entry page reader on the right)
/// on wide (2x1) and large multi-tile consoles.
/// </summary>
internal sealed class TabletStationpediaUi {
	private const int MaxRecentPages = 12;

	private readonly StationpediaShellChrome _chrome;
	private readonly StationpediaPageRenderer _pageRenderer;
	private readonly StationpediaSidebarRenderer _sidebarRenderer;
	private readonly StationpediaBodyViewRenderer _bodyRenderer;
	private readonly Action _onInteraction;

	private readonly List<StationpediaNavEntry> _history = new();
	private readonly List<string> _recentPages = new();
	private readonly Dictionary<string, RectTransform> _tocAnchors = new(StringComparer.OrdinalIgnoreCase);

	private int _historyIndex = -1;
	private StationpediaNavEntry _wideSidebarEntry = new(StationpediaViewKind.Home);
	private string _wideActivePageKey = string.Empty;
	private bool _isWideConsole;
	private bool _isTallConsole;

	/// <summary><c>true</c> while the diegetic inline search bar actively holds keyboard typing focus.</summary>
	public bool IsSearchFocused => _chrome.IsSearchFocused;

	/// <summary>Builds the Stationpedia tablet UI inside <paramref name="parent"/> and opens the Home view.</summary>
	public TabletStationpediaUi(Transform parent, Func<bool> focusValidator = null)
		: this(StationpediaToolbarBuilder.CreateTabletContent(parent, out ScreenViewportScaler scaler), scaler, focusValidator, onInteraction: null, onReturnIdle: null) { }

	/// <summary>Builds the Stationpedia browser inside an existing screen container (such as a Console circuitboard).</summary>
	public TabletStationpediaUi(
		RectTransform content,
		ScreenViewportScaler scaler,
		Func<bool> focusValidator = null,
		Action onInteraction = null,
		Action onReturnIdle = null
	) {
		_onInteraction = onInteraction;
		_chrome = new StationpediaShellChrome(
			content, scaler, focusValidator, onInteraction, onReturnIdle,
			OnHomeClicked, GoBack, GoForward, OnSearchSubmitted, OnSearchChanged);

		_pageRenderer = new StationpediaPageRenderer(_chrome.BodyContent, _tocAnchors, OpenPage, ScrollToAnchor);
		_sidebarRenderer = new StationpediaSidebarRenderer(
			_chrome.SidebarContent, _chrome.SidebarScrollRect, OpenWidePage, SetWideSidebar, ClearSearchInput);
		_bodyRenderer = new StationpediaBodyViewRenderer(
			_chrome.BodyContent, _chrome.BodyScrollRect, _pageRenderer,
			_chrome.SetHeaderTitle, OpenPage, NavigateSinglePane, RecordRecent);

		Vector2 initialSize = _chrome.GetVirtualSize();
		if (initialSize.x > 1f && initialSize.y > 1f) {
			ApplyViewportMetrics(initialSize);
		}
		InitialiseLandingView();
	}

	/// <summary>Adapts single-pane vs two-pane split layout, toolbar chrome, and column counts when resized.</summary>
	public void OnViewportResized(Vector2 virtualSize) {
		if (virtualSize.x <= 1f || virtualSize.y <= 1f) return;

		bool prevWide = _isWideConsole;
		if (!ApplyViewportMetrics(virtualSize)) return;

		RefreshViewsAfterResize(prevWide);
	}

	/// <summary>Clears search input and returns the browser to its default landing state.</summary>
	public void ResetToHome() {
		ClearSearchInput();
		_history.Clear();
		_historyIndex = -1;
		_wideSidebarEntry = new StationpediaNavEntry(StationpediaViewKind.Home);
		_wideActivePageKey = string.Empty;
		InitialiseLandingView();
	}

	/// <summary>Recalculates viewport scaling after mounting into a Tablet screen.</summary>
	public void RefreshViewport() => _chrome.RefreshViewport();

	/// <summary>Scrolls the active reading pane by the given wheel delta.</summary>
	public void ScrollBy(Vector2 delta) => _chrome.ScrollBodyBy(delta);

	/// <summary>Navigates directly to the Stationpedia page with key <paramref name="pageKey"/>.</summary>
	public void OpenPage(string pageKey) {
		if (string.IsNullOrWhiteSpace(pageKey)) return;
		BlurSearch();
		if (_isWideConsole) {
			OpenWidePage(pageKey);
		} else {
			NavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Page, pageKey));
		}
	}

	/// <summary>Releases inline search focus if currently active.</summary>
	public void BlurSearch() => _chrome.BlurSearch();

	/// <summary>Opens the Stationpedia page matching <paramref name="thing"/>, or searches by its display name.</summary>
	public void OpenThing(Thing thing) {
		if (thing == null) return;
		BlurSearch();
		StationpediaPage page = StationpediaDataAdapter.FindPageForThing(thing);
		if (page != null) {
			OpenPage(page.Key);
			return;
		}

		string fallback = thing.SourcePrefab != null ? thing.SourcePrefab.DisplayName : thing.DisplayName;
		if (string.IsNullOrWhiteSpace(fallback)) return;

		string trimmed = fallback.Trim();
		_chrome.SetSearchText(trimmed);
		OpenSearchEntry(trimmed);
	}

	private bool ApplyViewportMetrics(Vector2 virtualSize) {
		bool changed = _chrome.ApplyViewportMetrics(virtualSize, ref _isWideConsole, ref _isTallConsole, out bool detailWide);
		_pageRenderer.SetViewportMetrics(detailWide, _isTallConsole);
		return changed;
	}

	private void RefreshViewsAfterResize(bool prevWide) {
		if (_isWideConsole && !prevWide) {
			TransitionToWideMode();
		} else if (!_isWideConsole && prevWide) {
			RestoreSinglePaneView();
		} else if (_isWideConsole) {
			_sidebarRenderer.Render(_wideSidebarEntry, _recentPages, _wideActivePageKey);
			_bodyRenderer.RenderWideDetailPage(_wideActivePageKey, _tocAnchors);
		} else if (HasValidHistoryCursor()) {
			_bodyRenderer.RenderSinglePaneEntry(_history[_historyIndex], _isTallConsole, _recentPages, _tocAnchors);
		}
	}

	private void RestoreSinglePaneView() {
		if (HasValidHistoryCursor()) {
			_bodyRenderer.RenderSinglePaneEntry(_history[_historyIndex], _isTallConsole, _recentPages, _tocAnchors);
		} else {
			NavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Home));
		}
	}

	private void InitialiseLandingView() {
		if (_isWideConsole) {
			TransitionToWideMode();
		} else {
			NavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Home));
		}
	}

	private void TransitionToWideMode() {
		if (string.IsNullOrEmpty(_wideActivePageKey)) {
			_wideActivePageKey = ResolveActiveOrDefaultPageKey();
		}

		_wideSidebarEntry = HasValidHistoryCursor() && _history[_historyIndex].Kind != StationpediaViewKind.Page
			? _history[_historyIndex]
			: new StationpediaNavEntry(StationpediaViewKind.Home);

		EnsureWidePageInHistory(_wideActivePageKey);
		UpdateNavButtons();
		_sidebarRenderer.Render(_wideSidebarEntry, _recentPages, _wideActivePageKey);
		_bodyRenderer.RenderWideDetailPage(_wideActivePageKey, _tocAnchors);
	}

	private string ResolveActiveOrDefaultPageKey() {
		if (HasValidHistoryCursor() && _history[_historyIndex].Kind == StationpediaViewKind.Page) {
			return _history[_historyIndex].Key;
		}
		return ResolveDefaultLandingPageKey();
	}

	private void EnsureWidePageInHistory(string pageKey) {
		if (string.IsNullOrEmpty(pageKey) || IsHistoryTail(StationpediaViewKind.Page, pageKey)) {
			return;
		}
		_history.Clear();
		_history.Add(new StationpediaNavEntry(StationpediaViewKind.Page, pageKey));
		_historyIndex = 0;
	}

	private static string ResolveDefaultLandingPageKey() {
		if (StationpediaDataAdapter.HasSurvivalManual() && StationpediaDataAdapter.FindPage("SurvivalManual") != null) {
			return "SurvivalManual";
		}
		List<HomeCategoryCard> cards = StationpediaDataAdapter.GetHomeCategoryCards();
		if (cards.Count > 0 && !string.IsNullOrEmpty(cards[0].PageKey)) {
			return cards[0].PageKey;
		}
		IReadOnlyList<StationpediaPage> guides = StationpediaDataAdapter.GetGuidePages();
		return guides.Count > 0 ? guides[0].Key : string.Empty;
	}

	private void OnHomeClicked() {
		_onInteraction?.Invoke();
		ClearSearchInput();
		if (!_isWideConsole) {
			NavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Home));
			return;
		}

		SetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.Home));
		if (string.IsNullOrEmpty(_wideActivePageKey)) {
			string def = ResolveDefaultLandingPageKey();
			if (!string.IsNullOrEmpty(def)) OpenWidePage(def);
		}
	}

	private void OnSearchChanged(string query) {
		_onInteraction?.Invoke();
		string trimmed = query?.Trim() ?? string.Empty;
		if (_isWideConsole) {
			HandleWideSearchChanged(trimmed);
		} else {
			HandleSinglePaneSearchChanged(trimmed);
		}
	}

	private void HandleWideSearchChanged(string trimmed) {
		if (!string.IsNullOrEmpty(trimmed)) {
			SetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.Search, trimmed));
		} else if (_wideSidebarEntry.Kind == StationpediaViewKind.Search) {
			SetWideSidebar(new StationpediaNavEntry(StationpediaViewKind.Home));
		}
	}

	private void HandleSinglePaneSearchChanged(string trimmed) {
		bool onSearch = HasValidHistoryCursor() && _history[_historyIndex].Kind == StationpediaViewKind.Search;
		if (string.IsNullOrEmpty(trimmed)) {
			if (!onSearch) return;
			if (_historyIndex > 0) GoBack();
			else NavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Home));
			return;
		}

		if (onSearch) {
			TruncateForwardHistory();
			_history[_historyIndex] = new StationpediaNavEntry(StationpediaViewKind.Search, trimmed);
			UpdateNavButtons();
			_bodyRenderer.RenderSinglePaneEntry(_history[_historyIndex], _isTallConsole, _recentPages, _tocAnchors);
			return;
		}

		NavigateSinglePane(new StationpediaNavEntry(StationpediaViewKind.Search, trimmed));
	}

	private void OnSearchSubmitted(string query) {
		string trimmed = query?.Trim() ?? string.Empty;
		if (!string.IsNullOrEmpty(trimmed)) {
			OpenSearchEntry(trimmed);
		}
	}

	private void OpenSearchEntry(string query) {
		StationpediaNavEntry entry = new(StationpediaViewKind.Search, query);
		if (_isWideConsole) SetWideSidebar(entry);
		else NavigateSinglePane(entry);
	}

	private void OpenWidePage(string pageKey) {
		_onInteraction?.Invoke();
		_wideActivePageKey = pageKey;
		PushHistory(new StationpediaNavEntry(StationpediaViewKind.Page, pageKey));
		UpdateNavButtons();
		_bodyRenderer.RenderWideDetailPage(pageKey, _tocAnchors);
		_sidebarRenderer.UpdateSelectionVisuals(_wideActivePageKey);
	}

	private void SetWideSidebar(StationpediaNavEntry sidebarEntry) {
		_onInteraction?.Invoke();
		_wideSidebarEntry = sidebarEntry;
		_sidebarRenderer.Render(sidebarEntry, _recentPages, _wideActivePageKey);
	}

	private void NavigateSinglePane(StationpediaNavEntry entry) {
		_onInteraction?.Invoke();
		PushHistory(entry);
		UpdateNavButtons();
		_bodyRenderer.RenderSinglePaneEntry(entry, _isTallConsole, _recentPages, _tocAnchors);
	}

	private void PushHistory(StationpediaNavEntry entry) {
		TruncateForwardHistory();
		if (!IsHistoryTail(entry.Kind, entry.Key)) {
			_history.Add(entry);
			_historyIndex = _history.Count - 1;
		}
	}

	private void TruncateForwardHistory() {
		if (_historyIndex >= 0 && _historyIndex < _history.Count - 1) {
			_history.RemoveRange(_historyIndex + 1, _history.Count - 1 - _historyIndex);
		}
	}

	private bool HasValidHistoryCursor() => _historyIndex >= 0 && _historyIndex < _history.Count;

	private bool IsHistoryTail(StationpediaViewKind kind, string key) =>
		_history.Count > 0
		&& _history[_history.Count - 1].Kind == kind
		&& string.Equals(_history[_history.Count - 1].Key, key, StringComparison.OrdinalIgnoreCase);

	private void GoBack() => NavigateHistory(-1);
	private void GoForward() => NavigateHistory(1);

	private void NavigateHistory(int delta) {
		int nextIndex = _historyIndex + delta;
		if (nextIndex < 0 || nextIndex >= _history.Count) return;

		_onInteraction?.Invoke();
		_historyIndex = nextIndex;
		UpdateNavButtons();

		StationpediaNavEntry entry = _history[_historyIndex];
		if (_isWideConsole) {
			if (entry.Kind == StationpediaViewKind.Page) {
				_wideActivePageKey = entry.Key;
				_bodyRenderer.RenderWideDetailPage(_wideActivePageKey, _tocAnchors);
				_sidebarRenderer.UpdateSelectionVisuals(_wideActivePageKey);
			} else {
				SetWideSidebar(entry);
			}
		} else {
			_bodyRenderer.RenderSinglePaneEntry(entry, _isTallConsole, _recentPages, _tocAnchors);
		}
	}

	private void UpdateNavButtons() =>
		_chrome.UpdateNavButtons(_historyIndex > 0, _historyIndex >= 0 && _historyIndex < _history.Count - 1);

	private void ClearSearchInput() {
		BlurSearch();
		_chrome.SetSearchText(string.Empty);
	}

	private void ScrollToAnchor(string anchorKey) {
		if (_tocAnchors.TryGetValue(anchorKey, out RectTransform target)) {
			_chrome.ScrollToChild(target);
		}
	}

	private void RecordRecent(string pageKey) {
		_recentPages.RemoveAll(k => string.Equals(k, pageKey, StringComparison.OrdinalIgnoreCase));
		_recentPages.Insert(0, pageKey);
		if (_recentPages.Count > MaxRecentPages) {
			_recentPages.RemoveRange(MaxRecentPages, _recentPages.Count - MaxRecentPages);
		}
	}
}
