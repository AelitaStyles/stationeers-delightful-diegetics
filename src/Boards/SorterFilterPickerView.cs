// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI.Motherboard;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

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

	/// <summary>Shows or hides the filter picker overlay.</summary>
	public void SetActive(bool active) => _root?.SetActive(active);

	/// <summary>Opens the filter picker to add a new filter or replace <paramref name="editingFilter"/>.</summary>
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

	/// <summary>Closes the filter picker, blurs search input, and notifies the parent view.</summary>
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
	/// <summary>Rebuilds the cached filter option entries whenever vanilla <see cref="ScreenFilter.OptionData"/> changes.</summary>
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

	/// <summary>Appends a single selectable filter option row into <paramref name="listContent"/>.</summary>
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

	/// <summary>Creates or updates the target sorter filter from <paramref name="optionIndex"/> and syncs over the network.</summary>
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

/// <summary>UI construction helper for <see cref="SorterFilterPickerView"/>.</summary>
internal static class SorterPickerUiBuilder {
	/// <summary>Builds the filter picker header, search field, scope toggles, and scrollable result list.</summary>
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
