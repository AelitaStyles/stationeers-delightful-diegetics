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
	private const int MaxPickerResults = 80;

	private readonly SorterMotherboard _sorterBoard;
	private readonly List<SorterOptionEntry> _optionEntries = new();
	private readonly List<int> _pickerMatches = new(MaxPickerResults);
	private readonly StringBuilder _sigBuilder = new(256);

	private int _cachedOptionCount = -1;
	private Sorter _selectedSorter;
	private bool _pickerOpen;
	private FilterReference _editingFilter;
	private SorterFilterScope _pickerScope = SorterFilterScope.All;
	private string _pickerQuery = string.Empty;

	private string _lastSorterListSig = string.Empty;
	private string _lastDetailSig = string.Empty;
	private float _nextColdStartCheckTime;

	// Header
	private TextMeshProUGUI _titleLabel;

	// Left pane: connected sorters
	private RectTransform _sorterListContent;
	private TextMeshProUGUI _noSortersLabel;

	// Right pane: detail view
	private GameObject _detailRoot;
	private GameObject _emptyDetailRoot;
	private ScreenInlineRename _renameControl;
	private Button _addFilterButton;
	private TextMeshProUGUI _sorterMetaLabel;
	private RectTransform _filterListContent;
	private TextMeshProUGUI _noFiltersLabel;

	// Right pane: inline searchable filter picker
	private GameObject _pickerRoot;
	private TextMeshProUGUI _pickerHeading;
	private ScreenInlineInput _searchInput;
	private Button _scopeAllBtn;
	private Button _scopeCatBtn;
	private Button _scopeItemBtn;
	private RectTransform _pickerListContent;
	private ScrollRect _pickerScroll;
	private TextMeshProUGUI _pickerEmptyLabel;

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
		var (_, titleLbl) = ScreenBuilder.CreateHeader(content, "SORTER");
		_titleLabel = titleLbl;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			content,
			leftWeight: 0.30f,
			leftMinWidth: 175f,
			leftPreferredWidth: 195f,
			rightMinWidth: 310f,
			rightPreferredWidth: 445f
		);

		BuildLeftPane(leftPanel);
		BuildRightPane(rightPanel);
	}

	/// <summary>Builds the left pane listing connected sorters.</summary>
	private void BuildLeftPane(RectTransform leftPanel) {
		ScreenBuilder.CreateSectionHeader(leftPanel, "SORTERS");

		var (_, listContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		_sorterListContent = listContent;

		_noSortersLabel = UiPrimitives.CreateLabel(
			leftPanel, "No sorters", 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		_noSortersLabel.alignment = TextAlignmentOptions.Center;
		_noSortersLabel.raycastTarget = false;
		LayoutElement emptyLe = _noSortersLabel.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 28f;
		_noSortersLabel.gameObject.SetActive(false);
	}

	/// <summary>Builds the right pane containing the empty state, sorter detail view, and filter picker.</summary>
	private void BuildRightPane(RectTransform rightPanel) {
		// Blank right pane when no sorter is selected
		_emptyDetailRoot = ScreenBuilder.CreatePage(rightPanel, "EmptyDetail", spacing: 6f);
		LayoutElement emptyRootLe = _emptyDetailRoot.GetComponent<LayoutElement>();
		emptyRootLe.flexibleHeight = 1f;

		BuildDetailView(rightPanel);
		BuildPickerView(rightPanel);

		_detailRoot.SetActive(false);
		_pickerRoot.SetActive(false);
	}

	/// <summary>Builds the selected sorter header, rename input, and active filter list.</summary>
	private void BuildDetailView(Transform parent) {
		_detailRoot = ScreenBuilder.CreatePage(parent, "SorterDetail", spacing: 6f);
		LayoutElement detailLe = _detailRoot.GetComponent<LayoutElement>();
		detailLe.flexibleHeight = 1f;

		// Top bar: Sorter name (or inline rename input) + RENAME
		GameObject topRow = ScreenBuilder.CreateRow(_detailRoot.transform, "SorterHeader", height: 30f, spacing: 5f);
		_renameControl = ScreenInputBuilder.CreateInlineRename(
			topRow.transform,
			CommitRename,
			placeholder: "Sorter name...",
			titleFontSize: 15f,
			inputHeight: 28f,
			inputFontSize: 13f,
			buttonWidth: 68f,
			buttonHeight: 26f
		);

		// Meta row: mode + filter count
		_sorterMetaLabel = UiPrimitives.CreateLabel(
			_detailRoot.transform, "MODE: SPLIT", 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		_sorterMetaLabel.enableWordWrapping = false;
		_sorterMetaLabel.raycastTarget = false;
		LayoutElement metaLe = _sorterMetaLabel.gameObject.AddComponent<LayoutElement>();
		metaLe.preferredHeight = 18f;
		metaLe.flexibleWidth = 1f;

		ScreenBuilder.CreateDivider(_detailRoot.transform);

		var (_, filterContent, _, _) = ScreenListBuilder.Create(
			_detailRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_filterListContent = filterContent;

		_noFiltersLabel = UiPrimitives.CreateLabel(
			_detailRoot.transform, "No filters", 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		_noFiltersLabel.alignment = TextAlignmentOptions.Center;
		_noFiltersLabel.raycastTarget = false;
		LayoutElement nfLe = _noFiltersLabel.gameObject.AddComponent<LayoutElement>();
		nfLe.flexibleWidth = 1f;
		nfLe.preferredHeight = 28f;
		_noFiltersLabel.gameObject.SetActive(false);

		_addFilterButton = ScreenButtonBuilder.Create(
			_detailRoot.transform, "ADD FILTER", () => OpenPicker(editingFilter: null), height: 28f, variant: ScreenVariant.Neutral);
		TextMeshProUGUI addLabel = _addFilterButton.GetComponentInChildren<TextMeshProUGUI>();
		if (addLabel != null) {
			addLabel.fontSize = 12f;
		}
	}

	/// <summary>Builds the inline searchable filter picker with scope tabs.</summary>
	private void BuildPickerView(Transform parent) {
		_pickerRoot = ScreenBuilder.CreatePage(parent, "FilterPicker", spacing: 6f);
		LayoutElement pickerLe = _pickerRoot.GetComponent<LayoutElement>();
		pickerLe.flexibleHeight = 1f;

		// Header row: heading + CANCEL
		GameObject headerRow = ScreenBuilder.CreateRow(_pickerRoot.transform, "PickerHeader", height: 28f, spacing: 6f);
		_pickerHeading = UiPrimitives.CreateLabel(
			headerRow.transform, "ADD FILTER", 14f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_pickerHeading.enableWordWrapping = false;
		_pickerHeading.raycastTarget = false;
		LayoutElement headLe = _pickerHeading.gameObject.AddComponent<LayoutElement>();
		headLe.preferredWidth = 0f;
		headLe.flexibleWidth = 1f;

		ScreenButtonBuilder.CreateCompactButton(headerRow.transform, "CANCEL", ClosePicker, width: 68f, height: 26f);

		// Inline search input
		_searchInput = ScreenInputBuilder.CreateInlineInput(
			_pickerRoot.transform,
			placeholder: "Search...",
			initialValue: string.Empty,
			onValueChanged: OnSearchChanged,
			onSubmitted: _ => OnSearchSubmitted(),
			height: 30f,
			fontSize: 13f,
			unlockCursorWhenFocused: false
		);
		_searchInput.MaxLength = 48;

		// Scope selector row
		GameObject scopeRow = ScreenBuilder.CreateRow(_pickerRoot.transform, "ScopeRow", height: 26f, spacing: 4f);
		_scopeAllBtn = ScreenButtonBuilder.CreateCompactButton(
			scopeRow.transform, "ALL", () => SetPickerScope(SorterFilterScope.All), width: 64f, height: 24f);
		_scopeCatBtn = ScreenButtonBuilder.CreateCompactButton(
			scopeRow.transform, "CATEGORIES", () => SetPickerScope(SorterFilterScope.Categories), width: 96f, height: 24f);
		_scopeItemBtn = ScreenButtonBuilder.CreateCompactButton(
			scopeRow.transform, "ITEMS", () => SetPickerScope(SorterFilterScope.Items), width: 70f, height: 24f);

		var (scroll, listContent, _, _) = ScreenListBuilder.Create(
			_pickerRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_pickerScroll = scroll;
		_pickerListContent = listContent;

		_pickerEmptyLabel = UiPrimitives.CreateLabel(
			_pickerRoot.transform, "No matches", 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		_pickerEmptyLabel.alignment = TextAlignmentOptions.Center;
		_pickerEmptyLabel.raycastTarget = false;
		LayoutElement peLe = _pickerEmptyLabel.gameObject.AddComponent<LayoutElement>();
		peLe.flexibleWidth = 1f;
		peLe.preferredHeight = 24f;
		_pickerEmptyLabel.gameObject.SetActive(false);

		UpdateScopeButtons();
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_sorterBoard == null) {
			return;
		}

		string title = GetCustomConsoleTitle() ?? "SORTER";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		List<Sorter> sorters = _sorterBoard.AssignedSorters;
		int sorterCount = sorters != null ? sorters.Count : 0;
		if (sorterCount == 0) {
			TryRecoverColdStartSorters();
		}

		// Reconcile selected sorter
		if (_selectedSorter == null || !ThingLifetime.IsAlive(_selectedSorter) || sorters == null || !sorters.Contains(_selectedSorter)) {
			_selectedSorter = sorterCount > 0 ? sorters[0] : null;
			if (_pickerOpen) {
				ClosePicker();
			}
			_renameControl?.Cancel();
		}

		RefreshSorterList(sorters);
		RefreshRightPane();
	}

	/// <summary>
	/// Triggers vanilla's device-list rebuild if a save load or multiplayer join finished its cable
	/// network after <see cref="SorterMotherboard.HandleDeviceListChange"/> already ran empty.
	/// </summary>
	private void TryRecoverColdStartSorters() {
		float now = Time.unscaledTime;
		if (now < _nextColdStartCheckTime || _sorterBoard._devicesChanged) {
			return;
		}
		_nextColdStartCheckTime = now + 1.5f;

		var devices = _sorterBoard.ParentComputer?.DataCableNetwork?.DataDeviceList;
		if (devices == null) {
			return;
		}
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is Sorter) {
				_sorterBoard.OnDeviceListChanged();
				return;
			}
		}
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_renameControl?.Cancel();
		if (_pickerOpen) {
			ClosePicker();
		}
		_searchInput?.Blur();
	}

	/// <summary>Rebuilds the left-pane sorter list whenever connected sorters or their summaries change.</summary>
	private void RefreshSorterList(List<Sorter> sorters) {
		if (_sorterListContent == null) return;

		bool hasSorters = sorters != null && sorters.Count > 0;
		_noSortersLabel?.gameObject.SetActive(!hasSorters);

		_sigBuilder.Clear();
		_sigBuilder.Append(_selectedSorter != null ? _selectedSorter.ReferenceId : -1L).Append('|');
		if (hasSorters) {
			for (int i = 0; i < sorters.Count; i++) {
				Sorter s = sorters[i];
				if (s == null) continue;
				_sigBuilder.Append(s.ReferenceId).Append(':')
					.Append(s.DisplayName).Append(':')
					.Append(s.Mode).Append(':')
					.Append(s.FilterReferences != null ? s.FilterReferences.Count : 0).Append(';');
			}
		}

		string sig = _sigBuilder.ToString();
		if (sig == _lastSorterListSig) {
			return;
		}
		_lastSorterListSig = sig;

		UiPrimitives.ClearChildren(_sorterListContent);
		if (!hasSorters) return;

		for (int i = 0; i < sorters.Count; i++) {
			Sorter sorter = sorters[i];
			if (!ThingLifetime.IsAlive(sorter)) continue;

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

	/// <summary>Synchronises the right pane between empty, detail, and filter-picker views.</summary>
	private void RefreshRightPane() {
		bool hasSelection = _selectedSorter != null && ThingLifetime.IsAlive(_selectedSorter);
		_emptyDetailRoot?.SetActive(!hasSelection);

		if (!hasSelection) {
			_detailRoot?.SetActive(false);
			_pickerRoot?.SetActive(false);
			return;
		}

		if (_pickerOpen) {
			_detailRoot?.SetActive(false);
			_pickerRoot?.SetActive(true);
			return;
		}

		_pickerRoot?.SetActive(false);
		_detailRoot?.SetActive(true);

		_renameControl?.SetText(_selectedSorter.DisplayName);

		List<FilterReference> filters = _selectedSorter.FilterReferences;
		int count = filters != null ? filters.Count : 0;
		string modeText = MotherboardFormatting.FormatSorterMode(_selectedSorter.Mode);
		if (_sorterMetaLabel != null) {
			_sorterMetaLabel.text = modeText;
		}

		_noFiltersLabel?.gameObject.SetActive(count == 0);

		_sigBuilder.Clear();
		_sigBuilder.Append(_selectedSorter.ReferenceId).Append('|')
			.Append(ScreenFilter.OptionData.Count).Append('|');
		if (filters != null) {
			for (int i = 0; i < filters.Count; i++) {
				FilterReference fr = filters[i];
				if (fr == null) continue;
				_sigBuilder.Append(fr.PrefabName).Append(':').Append((int)fr.SlotType).Append(';');
			}
		}

		string detailSig = _sigBuilder.ToString();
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
			if (filterRef == null) continue;
			CreateFilterRow(_filterListContent, _selectedSorter, filterRef);
		}
	}

	/// <summary>Builds one editable filter row with thumbnail, label, optional category badge, and delete button.</summary>
	private void CreateFilterRow(Transform parent, Sorter sorter, FilterReference filterRef) {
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

		string displayLabel = MotherboardFormatting.FormatFilterLabel(rawLabel, isCategory);

		GameObject row = ScreenBuilder.CreateRow(parent, "FilterRow", height: 34f, spacing: 4f);
		LayoutElement rowLe = row.GetComponent<LayoutElement>();
		rowLe.flexibleWidth = 1f;

		Button editBtn = ScreenListBuilder.CreateItem(
			row.transform,
			displayLabel,
			thumb,
			() => OpenPicker(filterRef),
			selected: false,
			height: 34f
		);
		if (isCategory) {
			ScreenListBuilder.AttachRightTag(editBtn, "CATEGORY", selected: false, tagWidth: 70f);
		}
		LayoutElement editLe = editBtn.GetComponent<LayoutElement>();
		editLe.preferredWidth = 0f;
		editLe.flexibleWidth = 1f;

		ScreenButtonBuilder.CreateCompactButton(
			row.transform,
			"X",
			() => DeleteFilter(sorter, filterRef),
			width: 32f,
			height: 34f
		);
	}

	/// <summary>Switches the active sorter selection and resets transient rename/picker modes.</summary>
	private void SelectSorter(Sorter sorter) {
		if (_selectedSorter == sorter) return;
		_renameControl?.Cancel();
		if (_pickerOpen) ClosePicker();
		_selectedSorter = sorter;
		_lastSorterListSig = string.Empty;
		_lastDetailSig = string.Empty;
		RefreshLive();
	}

	/// <summary>Applies a validated sorter name change through vanilla singleplayer or multiplayer rename paths.</summary>
	private void CommitRename(string value) {
		Sorter target = _selectedSorter;
		if (target == null || !ThingLifetime.IsAlive(target) || string.IsNullOrWhiteSpace(value)) {
			return;
		}
		string trimmed = value.Trim();
		if (trimmed == target.DisplayName) {
			return;
		}
		if (GameManager.RunSimulation) {
			Thing.RenameThing(target.ReferenceId, trimmed);
		} else {
			NetworkClient.RenameThing(target.ReferenceId, trimmed);
		}
		_lastSorterListSig = string.Empty;
		_lastDetailSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_sorterBoard);
	}

	/// <summary>Opens the inline searchable filter picker to add a new filter or replace <paramref name="editingFilter"/>.</summary>
	private void OpenPicker(FilterReference editingFilter) {
		if (_selectedSorter == null) return;
		_renameControl?.Cancel();

		_editingFilter = editingFilter;
		_pickerOpen = true;
		_pickerQuery = string.Empty;
		_pickerScope = SorterFilterScope.All;

		if (_pickerHeading != null) {
			_pickerHeading.text = editingFilter != null ? "REPLACE FILTER" : "ADD FILTER";
		}
		_searchInput?.SetValue(string.Empty, notify: false);
		UpdateScopeButtons();
		EnsureOptionCache();
		RebuildPickerResults();

		_detailRoot?.SetActive(false);
		_pickerRoot?.SetActive(true);
		_searchInput?.Focus(selectAllOnFocus: false);
	}

	/// <summary>Closes the filter picker, blurs search focus, and returns to the detail view.</summary>
	private void ClosePicker() {
		_pickerOpen = false;
		_editingFilter = null;
		_searchInput?.Blur();
		_pickerRoot?.SetActive(false);
		_detailRoot?.SetActive(_selectedSorter != null && ThingLifetime.IsAlive(_selectedSorter));
		_lastDetailSig = string.Empty;
	}

	/// <summary>Switches the picker's category/item scope filter and refreshes results.</summary>
	private void SetPickerScope(SorterFilterScope scope) {
		if (_pickerScope == scope) return;
		_pickerScope = scope;
		UpdateScopeButtons();
		RebuildPickerResults();
	}

	/// <summary>Highlights the active scope segmented button.</summary>
	private void UpdateScopeButtons() {
		if (_scopeAllBtn != null) ScreenButtonBuilder.SetSegmentedActive(_scopeAllBtn, _pickerScope == SorterFilterScope.All);
		if (_scopeCatBtn != null) ScreenButtonBuilder.SetSegmentedActive(_scopeCatBtn, _pickerScope == SorterFilterScope.Categories);
		if (_scopeItemBtn != null) ScreenButtonBuilder.SetSegmentedActive(_scopeItemBtn, _pickerScope == SorterFilterScope.Items);
	}

	/// <summary>Updates the picker search query and rebuilds matching filter options.</summary>
	private void OnSearchChanged(string text) {
		_pickerQuery = text ?? string.Empty;
		RebuildPickerResults();
	}

	/// <summary>Commits the top-ranked search match when Enter is pressed.</summary>
	private void OnSearchSubmitted() {
		if (_pickerMatches.Count > 0) {
			ApplyPickedOption(_pickerMatches[0]);
		}
	}

	/// <summary>Caches <see cref="ScreenFilter.OptionData"/> entries for fast Unity-free search ranking.</summary>
	private void EnsureOptionCache() {
		int count = ScreenFilter.OptionData.Count;
		if (count == _cachedOptionCount && _optionEntries.Count == count) {
			return;
		}
		_cachedOptionCount = count;
		_optionEntries.Clear();
		for (int i = 0; i < count; i++) {
			Dropdown.OptionData opt = ScreenFilter.OptionData[i];
			FilterReference fr = ScreenFilter.GetFilterReference(i);
			bool isCategory = fr != null && string.IsNullOrEmpty(fr.PrefabName);
			_optionEntries.Add(new SorterOptionEntry(i, opt?.text ?? string.Empty, isCategory));
		}
	}

	/// <summary>Populates the picker scroll list with top-ranked matches for the current query and scope.</summary>
	private void RebuildPickerResults() {
		if (_pickerListContent == null) return;

		EnsureOptionCache();
		MotherboardFormatting.FilterSorterOptions(
			_optionEntries, _pickerQuery, _pickerScope, _pickerMatches, MaxPickerResults);

		UiPrimitives.ClearChildren(_pickerListContent);
		_pickerEmptyLabel?.gameObject.SetActive(_pickerMatches.Count == 0);

		for (int i = 0; i < _pickerMatches.Count; i++) {
			int optIndex = _pickerMatches[i];
			if (optIndex < 0 || optIndex >= ScreenFilter.OptionData.Count) continue;

			Dropdown.OptionData opt = ScreenFilter.OptionData[optIndex];
			FilterReference fr = ScreenFilter.GetFilterReference(optIndex);
			bool isCategory = fr != null && string.IsNullOrEmpty(fr.PrefabName);
			string label = MotherboardFormatting.FormatFilterLabel(opt?.text ?? string.Empty, isCategory);

			Button optBtn = ScreenListBuilder.CreateItem(
				_pickerListContent,
				label,
				opt?.image,
				() => ApplyPickedOption(optIndex),
				selected: false,
				height: 32f
			);
			if (isCategory) {
				ScreenListBuilder.AttachRightTag(optBtn, "CATEGORY", selected: false, tagWidth: 70f);
			}
		}

		if (_pickerScroll != null) {
			_pickerScroll.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Applies the chosen option to the edited or newly created <see cref="FilterReference"/> and syncs it.</summary>
	private void ApplyPickedOption(int optionIndex) {
		Sorter sorter = _selectedSorter;
		FilterReference template = ScreenFilter.GetFilterReference(optionIndex);
		if (sorter == null || !ThingLifetime.IsAlive(sorter) || sorter.FilterReferences == null || template == null) {
			ClosePicker();
			return;
		}

		FilterReference target = _editingFilter;
		if (target == null || !sorter.FilterReferences.Contains(target)) {
			target = sorter.CreateFilter();
		}
		target.SlotType = template.SlotType;
		target.PrefabName = template.PrefabName ?? string.Empty;
		target.SendUpdate();
		_sorterBoard.RefreshSorterFilters(sorter);

		ClosePicker();
		_lastSorterListSig = string.Empty;
		_lastDetailSig = string.Empty;
		RefreshLive();
	}

	/// <summary>Deletes <paramref name="filterRef"/> from <paramref name="sorter"/> via vanilla's multiplayer-safe handler.</summary>
	private void DeleteFilter(Sorter sorter, FilterReference filterRef) {
		if (sorter == null || !ThingLifetime.IsAlive(sorter) || filterRef == null || sorter.FilterReferences == null) {
			return;
		}
		if (filterRef.Index < 0) {
			return;
		}
		_sorterBoard.OnButtonDeleteFilter(sorter, filterRef);
		_lastSorterListSig = string.Empty;
		_lastDetailSig = string.Empty;
		RefreshLive();
	}
}
