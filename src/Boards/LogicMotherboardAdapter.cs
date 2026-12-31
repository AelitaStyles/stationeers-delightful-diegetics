// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Split-pane <see cref="ScreenStyle.Terminal"/> UIKit live screen for <see cref="LogicMotherboard"/>
/// (<c>MotherboardLogic</c>). Keeps vanilla <see cref="Assets.Scripts.UI.Motherboard.ScreenState"/>,
/// <see cref="Assets.Scripts.UI.Motherboard.ScreenCondition"/>, and
/// <see cref="Assets.Scripts.UI.Motherboard.ScreenAction"/> components shadow-synced inside the hidden
/// vanilla screen root so multiplayer wire serialisation (<see cref="LogicState.Write"/>) stays 100% vanilla-compatible.
/// </summary>
internal sealed class LogicMotherboardAdapter : ConsoleBoardAdapter {
	private readonly LogicMotherboard _logicBoard;
	private readonly LogicBoardMutator _mutator;

	private LogicState _selectedState;
	private bool _pendingRebuildAfterInteract;

	private TextMeshProUGUI _titleLabel;
	private LogicStateListPanel _stateListPanel;
	private LogicRuleEditorView _editorView;

	/// <inheritdoc />
	public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	public override int LiveScreenIndex => 0;

	/// <inheritdoc />
	public override float LiveReferenceSize => 480f;

	/// <inheritdoc />
	public override bool HasConfigScreen => false;

	/// <inheritdoc />
	public override float RefreshInterval => 0.15f;

	/// <summary>Creates a UIKit live screen adapter for <paramref name="board"/>.</summary>
	public LogicMotherboardAdapter(LogicMotherboard board) : base(board) {
		_logicBoard = board;
		_mutator = new LogicBoardMutator(board);
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		var (_, titleLbl) = ScreenBuilder.CreateHeader(content, "LOGIC");
		_titleLabel = titleLbl;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			content,
			leftWeight: 0.30f,
			leftMinWidth: 175f,
			leftPreferredWidth: 195f,
			rightMinWidth: 310f,
			rightPreferredWidth: 445f
		);

		_stateListPanel = new LogicStateListPanel(leftPanel, SelectState, OnNewStateClicked);
		_editorView = new LogicRuleEditorView(
			_logicBoard,
			_mutator,
			rightPanel,
			onRename: CommitRename,
			onRun: OnRunStateClicked,
			onDeleteState: OnDeleteStateClicked,
			onScheduleRefresh: ScheduleRefresh,
			onForceRefresh: ForceRefresh
		);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_logicBoard == null) {
			return;
		}

		LogicBoardMutator.EnsureLogicTypesInitialised();
		if (_mutator.TrySyncDataNetworkDevices()) {
			_editorView?.Invalidate();
		}

		UpdateTitle();
		LogicState current = _logicBoard.CurrentLogicState;
		List<LogicState> states = _logicBoard.LogicStates;
		ReconcileSelection(states, current);

		_stateListPanel?.Refresh(states, _selectedState, current);
		_editorView?.RefreshLiveConditionDots();

		// Never rebuild editor rows while the player is typing or picking from an open dropdown;
		// re-arm the host dirty flag if a selection commit is waiting for Hide() to finish.
		if (_editorView != null && _editorView.IsAnyControlInteracting()) {
			if (_pendingRebuildAfterInteract) {
				ConsoleBoardHost.NotifyDirty(_logicBoard);
			}
			return;
		}

		_pendingRebuildAfterInteract = false;
		_editorView?.Refresh(states, _selectedState, current);
	}

	/// <inheritdoc />
	public override void OnDeactivated() => _editorView?.BlurAll();

	private void UpdateTitle() {
		string title = GetCustomConsoleTitle() ?? "LOGIC";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}
	}

	private void ReconcileSelection(List<LogicState> states, LogicState current) {
		if (_selectedState != null && states != null && states.Contains(_selectedState)) {
			return;
		}
		_selectedState = current ?? (states != null && states.Count > 0 ? states[0] : null);
		_editorView?.CancelRename();
		_editorView?.Invalidate();
	}

	private void SelectState(LogicState state) {
		if (_selectedState == state) {
			return;
		}
		_editorView?.CancelRename();
		_selectedState = state;
		_stateListPanel?.Invalidate();
		_editorView?.Invalidate();
		RefreshLive();
	}

	private void OnNewStateClicked() {
		_editorView?.CancelRename();
		_logicBoard.ButtonNewState();
		if (_logicBoard.LogicStates != null && _logicBoard.LogicStates.Count > 0) {
			_selectedState = _logicBoard.LogicStates[_logicBoard.LogicStates.Count - 1];
		}
		ForceRefresh();
	}

	private void OnRunStateClicked() {
		if (_selectedState == null) {
			return;
		}
		_logicBoard.OnButtonSetCurrentState(_selectedState);
		ForceRefresh();
	}

	private void CommitRename(string value) {
		LogicState target = _selectedState;
		if (target == null || string.IsNullOrWhiteSpace(value)) {
			return;
		}
		string trimmed = value.Trim();
		if (trimmed == target.DisplayName) {
			return;
		}
		_logicBoard.RenameLogicState(trimmed, target);
		ForceRefresh();
	}

	private void OnDeleteStateClicked() {
		if (_selectedState == null) {
			return;
		}
		_editorView?.CancelRename();
		LogicState toDelete = _selectedState;
		_selectedState = null;
		_logicBoard.OnButtonDeleteState(toDelete);
		ForceRefresh();
	}

	private void ScheduleRefresh() {
		_stateListPanel?.Invalidate();
		_editorView?.Invalidate();
		_pendingRebuildAfterInteract = true;
		ConsoleBoardHost.NotifyDirty(_logicBoard);
	}

	private void ForceRefresh() {
		_stateListPanel?.Invalidate();
		_editorView?.Invalidate();
		_pendingRebuildAfterInteract = false;
		ConsoleBoardHost.NotifyDirty(_logicBoard);
		RefreshLive();
	}
}

/// <summary>
/// Left-pane state list panel for <see cref="LogicMotherboardAdapter"/>.
/// </summary>
internal sealed class LogicStateListPanel {
	private readonly Action<LogicState> _onSelect;
	private readonly StringBuilder _sigBuilder = new(256);
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _noStatesLabel;
	private string _lastSig = string.Empty;

	public LogicStateListPanel(RectTransform leftPanel, Action<LogicState> onSelect, Action onNewState) {
		_onSelect = onSelect;
		(_listContent, _noStatesLabel) = LogicStateListUi.Build(leftPanel, onNewState);
	}

	/// <summary>Forces the state list to rebuild on the next refresh.</summary>
	public void Invalidate() => _lastSig = string.Empty;

	/// <summary>Rebuilds the state list whenever states, counts, selection, or active status change.</summary>
	public void Refresh(List<LogicState> states, LogicState selected, LogicState current) {
		if (_listContent == null) {
			return;
		}

		bool hasStates = states != null && states.Count > 0;
		if (_noStatesLabel != null) _noStatesLabel.gameObject.SetActive(!hasStates);

		string sig = BuildSignature(states, selected, current);
		if (sig == _lastSig) {
			return;
		}
		_lastSig = sig;

		UiPrimitives.ClearChildren(_listContent);
		if (hasStates) {
			PopulateStateRows(states, selected, current);
		}
	}

	private string BuildSignature(List<LogicState> states, LogicState selected, LogicState current) {
		_sigBuilder.Clear();
		_sigBuilder.Append(selected != null ? selected.Index : -1).Append('|')
			.Append(current != null ? current.Index : -1).Append('|');
		if (states == null) {
			return _sigBuilder.ToString();
		}

		for (int i = 0; i < states.Count; i++) {
			LogicState st = states[i];
			if (st == null) {
				continue;
			}
			int condCount = st.Conditions != null ? st.Conditions.Count : 0;
			int actCount = st.Actions != null ? st.Actions.Count : 0;
			_sigBuilder.Append(st.DisplayName).Append(':')
				.Append(condCount).Append(':')
				.Append(actCount).Append(':')
				.Append(st.IsTriggered ? '1' : '0').Append(';');
		}
		return _sigBuilder.ToString();
	}

	private void PopulateStateRows(List<LogicState> states, LogicState selected, LogicState current) {
		for (int i = 0; i < states.Count; i++) {
			LogicState st = states[i];
			if (st == null) {
				continue;
			}

			bool isSelected = st == selected;
			string counts = MotherboardFormatting.FormatStateCounts(
				st.Conditions != null ? st.Conditions.Count : 0,
				st.Actions != null ? st.Actions.Count : 0
			);
			LogicStateListUi.CreateStateRow(_listContent, st.DisplayName, counts, isSelected, st == current, () => _onSelect(st));
		}
	}
}

/// <summary>UI construction helpers for <see cref="LogicStateListPanel"/>.</summary>
internal static class LogicStateListUi {
	/// <summary>Builds the left-hand States header, scroll list, empty label, and Add State button.</summary>
	public static (RectTransform ListContent, TextMeshProUGUI NoStatesLabel) Build(RectTransform leftPanel, Action onNewState) {
		ScreenBuilder.CreateSectionHeader(leftPanel, "STATES");

		var (_, listContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: -1f, showFrame: false, autoHideStepButtons: true);

		TextMeshProUGUI noStatesLabel = UiPrimitives.CreateLabel(leftPanel, "No states", 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		noStatesLabel.alignment = TextAlignmentOptions.Center;
		noStatesLabel.raycastTarget = false;
		LayoutElement emptyLe = noStatesLabel.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 28f;
		noStatesLabel.gameObject.SetActive(false);

		Button addStateBtn = ScreenButtonBuilder.Create(
			leftPanel, "ADD STATE", onNewState, height: 28f, variant: ScreenVariant.Neutral);
		TextMeshProUGUI addLabel = addStateBtn.GetComponentInChildren<TextMeshProUGUI>();
		if (addLabel != null) {
			addLabel.fontSize = 12f;
		}
		return (listContent, noStatesLabel);
	}

	/// <summary>Creates a single selectable state row with rule count tag and active-state indicator dot.</summary>
	public static void CreateStateRow(
		RectTransform parent,
		string displayName,
		string countsTag,
		bool isSelected,
		bool isCurrent,
		Action onSelected
	) {
		Button row = ScreenListBuilder.CreateItem(parent, displayName, onSelected, selected: isSelected, height: 36f);
		ScreenListBuilder.AttachRightTag(row, countsTag, isSelected, tagWidth: 54f);
		if (isCurrent) {
			AttachActiveStateDot(row);
		}
	}

	private static void AttachActiveStateDot(Button row) {
		if (row == null) {
			return;
		}
		TextMeshProUGUI primary = row.GetComponentInChildren<TextMeshProUGUI>();
		if (primary != null) {
			primary.rectTransform.offsetMin = new Vector2(22f, primary.rectTransform.offsetMin.y);
		}
		GameObject dotGo = UiPrimitives.CreateChild(row.transform, "ActiveDot", typeof(RectTransform), typeof(Image));
		Image dot = dotGo.GetComponent<Image>();
		dot.sprite = ScreenAssets.CircleFill;
		dot.color = ScreenTheme.VariantSuccess;
		dot.raycastTarget = false;
		RectTransform rt = dotGo.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0f, 0.5f);
		rt.anchorMax = new Vector2(0f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.anchoredPosition = new Vector2(12f, 0f);
		rt.sizeDelta = new Vector2(7f, 7f);
	}
}
