// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI.Motherboard;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Split-pane <see cref="ScreenStyle.Terminal"/> UIKit live screen for <see cref="SorterMotherboard"/>
/// (<c>MotherboardSorter</c>). Replaces vanilla's 500-item unsorted dropdowns with an inline searchable
/// filter picker and inline diegetic sorter renaming while preserving vanilla multiplayer sync.
/// </summary>
internal sealed class SorterMotherboardAdapter : ConsoleBoardAdapter {
	private readonly SorterMotherboard _sorterBoard;
	private readonly StringBuilder _sigBuilder = new(256);

	private Sorter _selectedSorter;
	private string _lastSorterListSig = string.Empty;
	private float _nextColdStartCheckTime;

	private TextMeshProUGUI _titleLabel;
	private RectTransform _sorterListContent;
	private TextMeshProUGUI _noSortersLabel;

	private GameObject _emptyDetailRoot;
	private SorterDetailPanel _detailPanel;
	private SorterFilterPickerView _pickerView;

	/// <inheritdoc />
	public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	public override int LiveScreenIndex => 1;

	/// <inheritdoc />
	public override float LiveReferenceSize => 480f;

	/// <inheritdoc />
	public override bool HasConfigScreen => false;

	/// <inheritdoc />
	public override float RefreshInterval => 0.25f;

	/// <summary>Creates a UIKit live screen adapter for <paramref name="board"/>.</summary>
	public SorterMotherboardAdapter(SorterMotherboard board) : base(board) {
		_sorterBoard = board;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		(_titleLabel, _sorterListContent, _noSortersLabel, _emptyDetailRoot, RectTransform rightPanel) =
			SorterUiBuilder.BuildMainLayout(content);

		_detailPanel = new SorterDetailPanel(
			_sorterBoard,
			rightPanel,
			onOpenPicker: OpenPicker,
			onDataMutated: InvalidateAndRefresh
		);
		_pickerView = new SorterFilterPickerView(
			_sorterBoard,
			rightPanel,
			onClosed: OnPickerClosed,
			onApplied: InvalidateAndRefresh
		);

		_detailPanel.SetActive(false);
		_pickerView.SetActive(false);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_sorterBoard == null) {
			return;
		}

		UpdateTitle();
		List<Sorter> sorters = _sorterBoard.AssignedSorters;
		if (sorters == null || sorters.Count == 0) {
			SorterBoardHelpers.TryRecoverColdStartSorters(_sorterBoard, ref _nextColdStartCheckTime);
		}

		ReconcileSelectedSorter(sorters);
		RefreshSorterList(sorters);
		RefreshRightPane();
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_detailPanel?.CancelRename();
		_pickerView?.Close();
	}

	private void UpdateTitle() {
		string title = GetCustomConsoleTitle() ?? "SORTER";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}
	}

	private void ReconcileSelectedSorter(List<Sorter> sorters) {
		bool valid = _selectedSorter != null
			&& ThingLifetime.IsAlive(_selectedSorter)
			&& sorters != null
			&& sorters.Contains(_selectedSorter);
		if (valid) {
			return;
		}

		_selectedSorter = sorters != null && sorters.Count > 0 ? sorters[0] : null;
		_pickerView?.Close();
		_detailPanel?.CancelRename();
	}

	private void RefreshSorterList(List<Sorter> sorters) {
		if (_sorterListContent == null) {
			return;
		}

		bool hasSorters = sorters != null && sorters.Count > 0;
		if (_noSortersLabel != null) _noSortersLabel.gameObject.SetActive(!hasSorters);

		string sig = BuildSorterListSignature(sorters);
		if (sig == _lastSorterListSig) {
			return;
		}
		_lastSorterListSig = sig;

		UiPrimitives.ClearChildren(_sorterListContent);
		if (hasSorters) {
			PopulateSorterRows(sorters);
		}
	}

	private string BuildSorterListSignature(List<Sorter> sorters) {
		_sigBuilder.Clear();
		_sigBuilder.Append(_selectedSorter != null ? _selectedSorter.ReferenceId : -1L).Append('|');
		if (sorters == null) {
			return _sigBuilder.ToString();
		}

		for (int i = 0; i < sorters.Count; i++) {
			Sorter s = sorters[i];
			if (s == null) {
				continue;
			}
			_sigBuilder.Append(s.ReferenceId).Append(':')
				.Append(s.DisplayName).Append(':')
				.Append(s.Mode).Append(':')
				.Append(s.FilterReferences != null ? s.FilterReferences.Count : 0).Append(';');
		}
		return _sigBuilder.ToString();
	}

	private void PopulateSorterRows(List<Sorter> sorters) {
		for (int i = 0; i < sorters.Count; i++) {
			Sorter sorter = sorters[i];
			if (!ThingLifetime.IsAlive(sorter)) {
				continue;
			}

			int filterCount = sorter.FilterReferences != null ? sorter.FilterReferences.Count : 0;
			string subtitle = $"{MotherboardFormatting.FormatSorterMode(sorter.Mode)}  {filterCount}";
			bool selected = sorter == _selectedSorter;

			Button row = ScreenListBuilder.CreateItem(
				_sorterListContent,
				sorter.DisplayName,
				() => SelectSorter(sorter),
				selected: selected,
				height: 36f
			);
			ScreenListBuilder.AttachRightTag(row, subtitle, selected, tagWidth: 70f);
		}
	}

	private void RefreshRightPane() {
		bool hasSelection = _selectedSorter != null && ThingLifetime.IsAlive(_selectedSorter);
		if (_emptyDetailRoot != null) {
			_emptyDetailRoot.SetActive(!hasSelection);
		}
		if (_detailPanel == null || _pickerView == null) {
			return;
		}

		if (!hasSelection) {
			_detailPanel.SetActive(false);
			_pickerView.SetActive(false);
			return;
		}

		bool pickerOpen = _pickerView.IsOpen;
		_detailPanel.SetActive(!pickerOpen);
		_pickerView.SetActive(pickerOpen);
		if (!pickerOpen) {
			_detailPanel.Refresh(_selectedSorter);
		}
	}

	private void SelectSorter(Sorter sorter) {
		if (_selectedSorter == sorter) {
			return;
		}
		_detailPanel?.CancelRename();
		_pickerView?.Close();
		_selectedSorter = sorter;
		InvalidateAndRefresh();
	}

	private void OpenPicker(FilterReference editingFilter) {
		if (_selectedSorter == null) {
			return;
		}
		_detailPanel?.CancelRename();
		_detailPanel?.SetActive(false);
		_pickerView?.Open(_selectedSorter, editingFilter);
	}

	private void OnPickerClosed() {
		_detailPanel?.Invalidate();
		_detailPanel?.SetActive(_selectedSorter != null && ThingLifetime.IsAlive(_selectedSorter));
	}

	private void InvalidateAndRefresh() {
		_lastSorterListSig = string.Empty;
		_detailPanel?.Invalidate();
		RefreshLive();
	}
}

/// <summary>
/// Selected sorter detail view (inline rename, mode subtitle, active filter list, and filter deletion)
/// for <see cref="SorterMotherboardAdapter"/>.
/// </summary>
internal sealed class SorterDetailPanel {
	private readonly SorterMotherboard _sorterBoard;
	private readonly Action<FilterReference> _onOpenPicker;
	private readonly Action _onDataMutated;
	private readonly StringBuilder _sigBuilder = new(256);

	private readonly GameObject _root;
	private readonly ScreenInlineRename _renameControl;
	private readonly TextMeshProUGUI _metaLabel;
	private readonly RectTransform _filterListContent;
	private readonly TextMeshProUGUI _noFiltersLabel;

	private Sorter _currentSorter;
	private string _lastDetailSig = string.Empty;

	public SorterDetailPanel(
		SorterMotherboard sorterBoard,
		Transform parent,
		Action<FilterReference> onOpenPicker,
		Action onDataMutated
	) {
		_sorterBoard = sorterBoard;
		_onOpenPicker = onOpenPicker;
		_onDataMutated = onDataMutated;

		(_root, _renameControl, _metaLabel, _filterListContent, _noFiltersLabel) =
			SorterUiBuilder.BuildDetailPanel(parent, CommitRename, () => _onOpenPicker(null));
	}

	public void SetActive(bool active) => _root?.SetActive(active);

	public void CancelRename() => _renameControl?.Cancel();

	public void Invalidate() => _lastDetailSig = string.Empty;

	public void Refresh(Sorter sorter) {
		_currentSorter = sorter;
		_renameControl?.SetText(sorter.DisplayName);

		List<FilterReference> filters = sorter.FilterReferences;
		if (_metaLabel != null) {
			_metaLabel.text = MotherboardFormatting.FormatSorterMode(sorter.Mode);
		}
		if (_noFiltersLabel != null) _noFiltersLabel.gameObject.SetActive(filters == null || filters.Count == 0);

		string detailSig = BuildDetailSignature(sorter, filters);
		if (detailSig == _lastDetailSig) {
			return;
		}
		_lastDetailSig = detailSig;

		UiPrimitives.ClearChildren(_filterListContent);
		if (filters == null || filters.Count == 0) {
			return;
		}

		for (int i = 0; i < filters.Count; i++) {
			FilterReference filterRef = filters[i];
			if (filterRef != null) {
				CreateFilterRow(sorter, filterRef);
			}
		}
	}

	private string BuildDetailSignature(Sorter sorter, List<FilterReference> filters) {
		_sigBuilder.Clear();
		_sigBuilder.Append(sorter.ReferenceId).Append('|')
			.Append(ScreenFilter.OptionData.Count).Append('|');
		if (filters != null) {
			for (int i = 0; i < filters.Count; i++) {
				FilterReference fr = filters[i];
				if (fr != null) {
					_sigBuilder.Append(fr.PrefabName).Append(':').Append((int)fr.SlotType).Append(';');
				}
			}
		}
		return _sigBuilder.ToString();
	}

	private void CreateFilterRow(Sorter sorter, FilterReference filterRef) {
		(string displayLabel, Sprite thumb, bool isCategory) = SorterBoardHelpers.ResolveFilterDisplay(filterRef);
		SorterUiBuilder.CreateFilterRow(
			_filterListContent,
			displayLabel,
			thumb,
			isCategory,
			() => _onOpenPicker(filterRef),
			() => DeleteFilter(sorter, filterRef)
		);
	}

	private void CommitRename(string value) {
		if (SorterBoardHelpers.TryCommitRename(_sorterBoard, _currentSorter, value)) {
			_onDataMutated();
		}
	}

	private void DeleteFilter(Sorter sorter, FilterReference filterRef) {
		if (SorterBoardHelpers.TryDeleteFilter(_sorterBoard, sorter, filterRef)) {
			_onDataMutated();
		}
	}
}

/// <summary>Filter lookup and network-safe mutation helpers for <see cref="SorterMotherboardAdapter"/>.</summary>
internal static class SorterBoardHelpers {
	public static (string Label, Sprite Thumb, bool IsCategory) ResolveFilterDisplay(FilterReference filterRef) {
		bool isCategory = string.IsNullOrEmpty(filterRef.PrefabName);
		bool found = isCategory
			? ScreenFilter.SlotTypeLookup.TryGetValue(filterRef.SlotType, out int optIdx)
			: ScreenFilter.PrefabTypeLookup.TryGetValue(filterRef.PrefabName, out optIdx);

		string rawLabel = isCategory ? filterRef.SlotType.ToString() : filterRef.PrefabName;
		Sprite thumb = null;
		if (found && optIdx >= 0 && optIdx < ScreenFilter.OptionData.Count) {
			Dropdown.OptionData opt = ScreenFilter.OptionData[optIdx];
			if (opt != null) {
				rawLabel = opt.text;
				thumb = opt.image;
			}
		}

		return (MotherboardFormatting.FormatFilterLabel(rawLabel, isCategory), thumb, isCategory);
	}

	public static bool TryCommitRename(SorterMotherboard board, Sorter target, string value) {
		if (target == null || !ThingLifetime.IsAlive(target) || string.IsNullOrWhiteSpace(value)) {
			return false;
		}
		string trimmed = value.Trim();
		if (trimmed == target.DisplayName) {
			return false;
		}
		if (GameManager.RunSimulation) {
			Thing.RenameThing(target.ReferenceId, trimmed);
		} else {
			NetworkClient.RenameThing(target.ReferenceId, trimmed);
		}
		ConsoleBoardHost.NotifyDirty(board);
		return true;
	}

	public static void TryRecoverColdStartSorters(SorterMotherboard board, ref float nextCheckTime) {
		float now = Time.unscaledTime;
		if (now < nextCheckTime || board._devicesChanged) {
			return;
		}
		nextCheckTime = now + 1.5f;

		var devices = board.ParentComputer?.DataCableNetwork?.DataDeviceList;
		if (devices == null) {
			return;
		}
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is Sorter) {
				board.OnDeviceListChanged();
				return;
			}
		}
	}

	public static bool TryDeleteFilter(SorterMotherboard board, Sorter sorter, FilterReference filterRef) {
		if (sorter == null || !ThingLifetime.IsAlive(sorter) || filterRef == null || sorter.FilterReferences == null || filterRef.Index < 0) {
			return false;
		}
		board.OnButtonDeleteFilter(sorter, filterRef);
		return true;
	}
}

/// <summary>
/// Inline searchable filter picker with category/item scope tabs for <see cref="SorterMotherboardAdapter"/>.
/// </summary>
internal sealed class SorterFilterPickerView {
	private const int MaxPickerResults = 80;

	private readonly SorterMotherboard _sorterBoard;
	private readonly Action _onClosed;
	private readonly Action _onApplied;
	private readonly List<SorterOptionEntry> _optionEntries = new();
	private readonly List<int> _pickerMatches = new(MaxPickerResults);

	private readonly GameObject _root;
	private readonly TextMeshProUGUI _heading;
	private readonly ScreenInlineInput _searchInput;
	private readonly Button _scopeAllBtn;
	private readonly Button _scopeCatBtn;
	private readonly Button _scopeItemBtn;
	private readonly RectTransform _listContent;
	private readonly ScrollRect _scroll;
	private readonly TextMeshProUGUI _emptyLabel;

	private int _cachedOptionCount = -1;
	private Sorter _targetSorter;
	private FilterReference _editingFilter;
	private SorterFilterScope _scope = SorterFilterScope.All;
	private string _query = string.Empty;

	public bool IsOpen { get; private set; }

	public SorterFilterPickerView(
		SorterMotherboard sorterBoard,
		Transform parent,
		Action onClosed,
		Action onApplied
	) {
		_sorterBoard = sorterBoard;
		_onClosed = onClosed;
		_onApplied = onApplied;

		(_root, _heading, _searchInput, _scopeAllBtn, _scopeCatBtn, _scopeItemBtn, _scroll, _listContent, _emptyLabel) =
			SorterPickerUiBuilder.BuildPickerView(parent, Close, OnSearchChanged, OnSearchSubmitted, SetScope);

		UpdateScopeButtons();
	}

	public void SetActive(bool active) => _root?.SetActive(active);

	public void Open(Sorter sorter, FilterReference editingFilter) {
		_targetSorter = sorter;
		_editingFilter = editingFilter;
		IsOpen = true;
		_query = string.Empty;
		_scope = SorterFilterScope.All;

		if (_heading != null) {
			_heading.text = editingFilter != null ? "REPLACE FILTER" : "ADD FILTER";
		}
		_searchInput?.SetValue(string.Empty, notify: false);
		UpdateScopeButtons();
		EnsureOptionCache();
		RebuildResults();

		_root?.SetActive(true);
		_searchInput?.Focus(selectAllOnFocus: false);
	}

	public void Close() {
		bool wasOpen = IsOpen;
		IsOpen = false;
		_editingFilter = null;
		_searchInput?.Blur();
		_root?.SetActive(false);
		if (wasOpen) {
			_onClosed();
		}
	}

	private void SetScope(SorterFilterScope scope) {
		if (_scope == scope) {
			return;
		}
		_scope = scope;
		UpdateScopeButtons();
		RebuildResults();
	}

	private void UpdateScopeButtons() {
		if (_scopeAllBtn != null) ScreenButtonBuilder.SetSegmentedActive(_scopeAllBtn, _scope == SorterFilterScope.All);
		if (_scopeCatBtn != null) ScreenButtonBuilder.SetSegmentedActive(_scopeCatBtn, _scope == SorterFilterScope.Categories);
		if (_scopeItemBtn != null) ScreenButtonBuilder.SetSegmentedActive(_scopeItemBtn, _scope == SorterFilterScope.Items);
	}

	private void OnSearchChanged(string text) {
		_query = text ?? string.Empty;
		RebuildResults();
	}

	private void OnSearchSubmitted() {
		if (_pickerMatches.Count > 0) {
			ApplyPickedOption(_pickerMatches[0]);
		}
	}

	private void EnsureOptionCache() {
		SorterPickerHelper.EnsureOptionCache(_optionEntries, ref _cachedOptionCount);
	}

	private void RebuildResults() {
		if (_listContent == null) {
			return;
		}

		EnsureOptionCache();
		MotherboardFormatting.FilterSorterOptions(_optionEntries, _query, _scope, _pickerMatches, MaxPickerResults);

		UiPrimitives.ClearChildren(_listContent);
		if (_emptyLabel != null) _emptyLabel.gameObject.SetActive(_pickerMatches.Count == 0);

		for (int i = 0; i < _pickerMatches.Count; i++) {
			SorterPickerHelper.AddPickerOptionRow(_listContent, _pickerMatches[i], ApplyPickedOption);
		}

		if (_scroll != null) {
			_scroll.verticalNormalizedPosition = 1f;
		}
	}

	private void ApplyPickedOption(int optionIndex) {
		bool applied = SorterPickerHelper.TryApplyPickedOption(_sorterBoard, _targetSorter, _editingFilter, optionIndex);
		Close();
		if (applied) {
			_onApplied();
		}
	}
}

/// <summary>Option cache and filter application helpers for <see cref="SorterFilterPickerView"/>.</summary>
internal static class SorterPickerHelper {
	public static void EnsureOptionCache(List<SorterOptionEntry> entries, ref int cachedOptionCount) {
		int count = ScreenFilter.OptionData.Count;
		if (count == cachedOptionCount && entries.Count == count) {
			return;
		}
		cachedOptionCount = count;
		entries.Clear();
		for (int i = 0; i < count; i++) {
			Dropdown.OptionData opt = ScreenFilter.OptionData[i];
			FilterReference fr = ScreenFilter.GetFilterReference(i);
			bool isCategory = fr != null && string.IsNullOrEmpty(fr.PrefabName);
			entries.Add(new SorterOptionEntry(i, opt?.text ?? string.Empty, isCategory));
		}
	}

	public static void AddPickerOptionRow(RectTransform listContent, int optIndex, Action<int> onPicked) {
		if (optIndex < 0 || optIndex >= ScreenFilter.OptionData.Count) {
			return;
		}

		Dropdown.OptionData opt = ScreenFilter.OptionData[optIndex];
		FilterReference fr = ScreenFilter.GetFilterReference(optIndex);
		bool isCategory = fr != null && string.IsNullOrEmpty(fr.PrefabName);
		string label = MotherboardFormatting.FormatFilterLabel(opt?.text ?? string.Empty, isCategory);

		Button optBtn = ScreenListBuilder.CreateItem(
			listContent, label, opt?.image, () => onPicked(optIndex), selected: false, height: 32f);
		if (isCategory) {
			ScreenListBuilder.AttachRightTag(optBtn, "CATEGORY", selected: false, tagWidth: 70f);
		}
	}

	public static bool TryApplyPickedOption(
		SorterMotherboard board,
		Sorter sorter,
		FilterReference editingFilter,
		int optionIndex
	) {
		FilterReference template = ScreenFilter.GetFilterReference(optionIndex);
		if (sorter == null || !ThingLifetime.IsAlive(sorter) || sorter.FilterReferences == null || template == null) {
			return false;
		}

		FilterReference target = editingFilter;
		if (target == null || !sorter.FilterReferences.Contains(target)) {
			target = sorter.CreateFilter();
		}
		target.SlotType = template.SlotType;
		target.PrefabName = template.PrefabName ?? string.Empty;
		target.SendUpdate();
		board.RefreshSorterFilters(sorter);
		return true;
	}
}

/// <summary>
/// UI construction helpers for <see cref="SorterMotherboardAdapter"/>, <see cref="SorterDetailPanel"/>,
/// and <see cref="SorterFilterPickerView"/>.
/// </summary>
internal static class SorterUiBuilder {
	public static (TextMeshProUGUI Title, RectTransform SorterListContent, TextMeshProUGUI NoSortersLabel, GameObject EmptyDetailRoot, RectTransform RightPanel)
		BuildMainLayout(RectTransform content) {
		var (_, titleLbl) = ScreenBuilder.CreateHeader(content, "SORTER");
		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			content,
			leftWeight: 0.30f,
			leftMinWidth: 175f,
			leftPreferredWidth: 195f,
			rightMinWidth: 310f,
			rightPreferredWidth: 445f
		);

		ScreenBuilder.CreateSectionHeader(leftPanel, "SORTERS");
		var (_, listContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		TextMeshProUGUI noSortersLabel = CreateCenteredEmptyLabel(leftPanel, "No sorters", 28f);

		GameObject emptyDetailRoot = ScreenBuilder.CreatePage(rightPanel, "EmptyDetail", spacing: 6f);
		emptyDetailRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		return (titleLbl, listContent, noSortersLabel, emptyDetailRoot, rightPanel);
	}

	public static (GameObject Root, ScreenInlineRename Rename, TextMeshProUGUI MetaLabel, RectTransform FilterListContent, TextMeshProUGUI NoFiltersLabel)
		BuildDetailPanel(Transform parent, Action<string> onCommitRename, Action onAddFilter) {
		GameObject root = ScreenBuilder.CreatePage(parent, "SorterDetail", spacing: 6f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		GameObject topRow = ScreenBuilder.CreateRow(root.transform, "SorterHeader", height: 30f, spacing: 5f);
		ScreenInlineRename renameControl = ScreenInputBuilder.CreateInlineRename(
			topRow.transform,
			onCommitRename,
			placeholder: "Sorter name...",
			titleFontSize: 15f,
			inputHeight: 28f,
			inputFontSize: 13f,
			buttonWidth: 68f,
			buttonHeight: 26f
		);

		TextMeshProUGUI metaLabel = UiPrimitives.CreateLabel(root.transform, "MODE: SPLIT", 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		metaLabel.enableWordWrapping = false;
		metaLabel.raycastTarget = false;
		LayoutElement metaLe = metaLabel.gameObject.AddComponent<LayoutElement>();
		metaLe.preferredHeight = 18f;
		metaLe.flexibleWidth = 1f;

		ScreenBuilder.CreateDivider(root.transform);

		var (_, filterContent, _, _) = ScreenListBuilder.Create(
			root.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		TextMeshProUGUI noFiltersLabel = CreateCenteredEmptyLabel(root.transform, "No filters", 28f);

		Button addFilterButton = ScreenButtonBuilder.Create(
			root.transform, "ADD FILTER", onAddFilter, height: 28f, variant: ScreenVariant.Neutral);
		TextMeshProUGUI addLabel = addFilterButton.GetComponentInChildren<TextMeshProUGUI>();
		if (addLabel != null) {
			addLabel.fontSize = 12f;
		}

		return (root, renameControl, metaLabel, filterContent, noFiltersLabel);
	}

	public static void CreateFilterRow(
		RectTransform parent,
		string displayLabel,
		Sprite thumb,
		bool isCategory,
		Action onEdit,
		Action onDelete
	) {
		GameObject row = ScreenBuilder.CreateRow(parent, "FilterRow", height: 34f, spacing: 4f);
		row.GetComponent<LayoutElement>().flexibleWidth = 1f;

		Button editBtn = ScreenListBuilder.CreateItem(
			row.transform, displayLabel, thumb, onEdit, selected: false, height: 34f);
		if (isCategory) {
			ScreenListBuilder.AttachRightTag(editBtn, "CATEGORY", selected: false, tagWidth: 70f);
		}
		LayoutElement editLe = editBtn.GetComponent<LayoutElement>();
		editLe.preferredWidth = 0f;
		editLe.flexibleWidth = 1f;

		ScreenButtonBuilder.CreateCompactButton(row.transform, "X", onDelete, width: 32f, height: 34f);
	}

	internal static TextMeshProUGUI CreateCenteredEmptyLabel(Transform parent, string text, float height) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, text, 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		label.alignment = TextAlignmentOptions.Center;
		label.raycastTarget = false;
		LayoutElement le = label.gameObject.AddComponent<LayoutElement>();
		le.flexibleWidth = 1f;
		le.preferredHeight = height;
		label.gameObject.SetActive(false);
		return label;
	}
}

/// <summary>UI construction helper for <see cref="SorterFilterPickerView"/>.</summary>
internal static class SorterPickerUiBuilder {
	public static (GameObject Root, TextMeshProUGUI Heading, ScreenInlineInput SearchInput, Button ScopeAll, Button ScopeCat, Button ScopeItem, ScrollRect Scroll, RectTransform ListContent, TextMeshProUGUI EmptyLabel)
		BuildPickerView(
			Transform parent,
			Action onClose,
			Action<string> onSearchChanged,
			Action onSearchSubmitted,
			Action<SorterFilterScope> onSetScope
		) {
		GameObject root = ScreenBuilder.CreatePage(parent, "FilterPicker", spacing: 6f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		GameObject headerRow = ScreenBuilder.CreateRow(root.transform, "PickerHeader", height: 28f, spacing: 6f);
		TextMeshProUGUI heading = UiPrimitives.CreateLabel(headerRow.transform, "ADD FILTER", 14f, ScreenTheme.TextPrimary, FontStyles.Bold);
		heading.enableWordWrapping = false;
		heading.raycastTarget = false;
		LayoutElement headLe = heading.gameObject.AddComponent<LayoutElement>();
		headLe.preferredWidth = 0f;
		headLe.flexibleWidth = 1f;

		ScreenButtonBuilder.CreateCompactButton(headerRow.transform, "CANCEL", onClose, width: 68f, height: 26f);

		ScreenInlineInput searchInput = ScreenInputBuilder.CreateInlineInput(
			root.transform,
			placeholder: "Search...",
			initialValue: string.Empty,
			onValueChanged: onSearchChanged,
			onSubmitted: _ => onSearchSubmitted(),
			height: 30f,
			fontSize: 13f,
			unlockCursorWhenFocused: false
		);
		searchInput.MaxLength = 48;

		GameObject scopeRow = ScreenBuilder.CreateRow(root.transform, "ScopeRow", height: 26f, spacing: 4f);
		Button scopeAllBtn = ScreenButtonBuilder.CreateCompactButton(
			scopeRow.transform, "ALL", () => onSetScope(SorterFilterScope.All), width: 64f, height: 24f);
		Button scopeCatBtn = ScreenButtonBuilder.CreateCompactButton(
			scopeRow.transform, "CATEGORIES", () => onSetScope(SorterFilterScope.Categories), width: 96f, height: 24f);
		Button scopeItemBtn = ScreenButtonBuilder.CreateCompactButton(
			scopeRow.transform, "ITEMS", () => onSetScope(SorterFilterScope.Items), width: 70f, height: 24f);

		var (scroll, listContent, _, _) = ScreenListBuilder.Create(
			root.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		TextMeshProUGUI emptyLabel = SorterUiBuilder.CreateCenteredEmptyLabel(root.transform, "No matches", 24f);

		return (root, heading, searchInput, scopeAllBtn, scopeCatBtn, scopeItemBtn, scroll, listContent, emptyLabel);
	}
}
