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
using Stationeers.ScreenKit;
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

	/// <summary>Shows or hides the selected sorter detail panel.</summary>
	public void SetActive(bool active) => _root?.SetActive(active);

	/// <summary>Cancels any active inline sorter rename.</summary>
	public void CancelRename() => _renameControl?.Cancel();

	/// <summary>Forces the filter list to rebuild on the next refresh.</summary>
	public void Invalidate() => _lastDetailSig = string.Empty;

	/// <summary>Updates header, mode subtitle, and filter rows for <paramref name="sorter"/>.</summary>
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
	/// <summary>Resolves the display label, thumbnail sprite, and category flag for <paramref name="filterRef"/>.</summary>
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

	/// <summary>Commits a sorter rename on host or multiplayer client when the trimmed name changed.</summary>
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

	/// <summary>Triggers a deferred device-list refresh if sorters on the data network were missed during cold start.</summary>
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

	/// <summary>Deletes <paramref name="filterRef"/> from <paramref name="sorter"/> via the motherboard.</summary>
	public static bool TryDeleteFilter(SorterMotherboard board, Sorter sorter, FilterReference filterRef) {
		if (sorter == null || !ThingLifetime.IsAlive(sorter) || filterRef == null || sorter.FilterReferences == null || filterRef.Index < 0) {
			return false;
		}
		board.OnButtonDeleteFilter(sorter, filterRef);
		return true;
	}
}

/// <summary>
/// UI construction helpers for <see cref="SorterMotherboardAdapter"/>, <see cref="SorterDetailPanel"/>,
/// and <see cref="SorterFilterPickerView"/>.
/// </summary>
internal static class SorterUiBuilder {
	/// <summary>Builds the main split-pane header, sorter list, empty state, and detail panel host.</summary>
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

	/// <summary>Builds the right-hand sorter detail header, mode readout, filter list, and Add Filter button.</summary>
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

	/// <summary>Creates a filter entry row with edit click action, optional category badge, and delete button.</summary>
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

	/// <summary>Creates a hidden centred empty-state placeholder label inside <paramref name="parent"/>.</summary>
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
