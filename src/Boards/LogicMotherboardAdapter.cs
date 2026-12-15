// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI.Motherboard;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Split-pane <see cref="ScreenStyle.Terminal"/> UIKit live screen for <see cref="LogicMotherboard"/>
/// (<c>MotherboardLogic</c>). Keeps vanilla <see cref="ScreenState"/>, <see cref="ScreenCondition"/>,
/// and <see cref="ScreenAction"/> components shadow-synced inside the hidden vanilla screen root so
/// multiplayer wire serialisation (<see cref="LogicState.Write"/>) stays 100% vanilla-compatible.
/// </summary>
internal sealed partial class LogicMotherboardAdapter : ConsoleBoardAdapter {
	/// <summary>Links a live condition to its status indicator dot image.</summary>
	private sealed class ConditionDotBinding {
		public LogicCondition Condition;
		public Image DotImage;
	}

	private readonly LogicMotherboard _logicBoard;
	private readonly StringBuilder _sigBuilder = new(512);
	private readonly List<ConditionDotBinding> _conditionDots = new();
	private readonly List<ScreenInlineInput> _rowInputs = new();
	private readonly List<TMP_Dropdown> _activeDropdowns = new();

	private LogicState _selectedState;
	private string _lastStateListSig = string.Empty;
	private string _lastEditorSig = string.Empty;
	private float _nextDeviceSyncCheckTime;
	private bool _pendingRebuildAfterInteract;

	// Header
	private TextMeshProUGUI _titleLabel;

	// Left pane: state list
	private RectTransform _stateListContent;
	private TextMeshProUGUI _noStatesLabel;

	// Right pane: selected state editor
	private GameObject _emptyEditorRoot;
	private GameObject _editorRoot;
	private ScreenInlineRename _renameControl;
	private Button _runButton;
	private Button _deleteStateButton;
	private Transform _transitionsContainer;
	private RectTransform _editorScrollContent;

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

		BuildLeftPane(leftPanel);
		BuildRightPane(rightPanel);
	}

	/// <summary>Builds the left pane listing configured logic states with a subtle add button at the bottom.</summary>
	private void BuildLeftPane(RectTransform leftPanel) {
		ScreenBuilder.CreateSectionHeader(leftPanel, "STATES");

		var (_, listContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		_stateListContent = listContent;

		_noStatesLabel = UiPrimitives.CreateLabel(
			leftPanel, "No states", 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		_noStatesLabel.alignment = TextAlignmentOptions.Center;
		_noStatesLabel.raycastTarget = false;
		LayoutElement emptyLe = _noStatesLabel.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 28f;
		_noStatesLabel.gameObject.SetActive(false);

		Button addStateBtn = ScreenButtonBuilder.Create(
			leftPanel, "ADD STATE", OnNewStateClicked, height: 28f, variant: ScreenVariant.Neutral);
		TextMeshProUGUI addLabel = addStateBtn.GetComponentInChildren<TextMeshProUGUI>();
		if (addLabel != null) {
			addLabel.fontSize = 12f;
		}
	}

	/// <summary>Builds the right pane containing the selected state's header, transitions, conditions, and actions.</summary>
	private void BuildRightPane(RectTransform rightPanel) {
		_emptyEditorRoot = ScreenBuilder.CreatePage(rightPanel, "EmptyEditor", spacing: 6f);
		LayoutElement emptyRootLe = _emptyEditorRoot.GetComponent<LayoutElement>();
		emptyRootLe.flexibleHeight = 1f;

		_editorRoot = ScreenBuilder.CreatePage(rightPanel, "StateEditor", spacing: 6f);
		LayoutElement editorLe = _editorRoot.GetComponent<LayoutElement>();
		editorLe.flexibleHeight = 1f;

		// State header row: name / inline rename + RUN + RENAME + DELETE
		GameObject stateHeader = ScreenBuilder.CreateRow(_editorRoot.transform, "StateHeader", height: 30f, spacing: 5f);
		_renameControl = ScreenInputBuilder.CreateInlineRename(
			stateHeader.transform,
			CommitRename,
			placeholder: "State name...",
			titleFontSize: 15f,
			inputHeight: 28f,
			inputFontSize: 13f,
			buttonWidth: 68f,
			buttonHeight: 26f
		);
		_runButton = ScreenButtonBuilder.CreateCompactButton(
			stateHeader.transform, "RUN", OnRunStateClicked, width: 62f, height: 26f);
		_runButton.transform.SetSiblingIndex(_renameControl.Button.transform.GetSiblingIndex());
		_deleteStateButton = ScreenButtonBuilder.CreateCompactButton(
			stateHeader.transform, "DEL", OnDeleteStateClicked, width: 46f, height: 26f);

		// Transitions bar (rebuilt when state list or selection changes)
		GameObject transRow = ScreenBuilder.CreateRow(_editorRoot.transform, "TransitionsRow", height: 30f, spacing: 8f);
		_transitionsContainer = transRow.transform;

		ScreenBuilder.CreateDivider(_editorRoot.transform);

		// Scrollable conditions + actions area
		var (_, scrollContent, _, _) = ScreenListBuilder.Create(
			_editorRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_editorScrollContent = scrollContent;

		_editorRoot.SetActive(false);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_logicBoard == null) {
			return;
		}

		EnsureLogicTypesInitialised();
		TrySyncDataNetworkDevices();

		string title = GetCustomConsoleTitle() ?? "LOGIC";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		LogicState current = _logicBoard.CurrentLogicState;

		List<LogicState> states = _logicBoard.LogicStates;
		if (_selectedState == null || states == null || !states.Contains(_selectedState)) {
			_selectedState = current ?? (states != null && states.Count > 0 ? states[0] : null);
			_renameControl?.Cancel();
			_lastEditorSig = string.Empty;
		}

		RefreshStateList(states, current);
		RefreshLiveConditionDots();

		// Never rebuild editor rows while the player is typing or picking from an open dropdown;
		// re-arm the host dirty flag if a selection commit is waiting for Hide() to finish.
		if (IsAnyControlInteracting()) {
			if (_pendingRebuildAfterInteract) {
				ConsoleBoardHost.NotifyDirty(_logicBoard);
			}
			return;
		}

		_pendingRebuildAfterInteract = false;
		RefreshEditor(states, current);
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_renameControl?.Cancel();
		for (int i = 0; i < _rowInputs.Count; i++) {
			_rowInputs[i]?.Blur();
		}
		for (int i = 0; i < _activeDropdowns.Count; i++) {
			if (_activeDropdowns[i] != null && _activeDropdowns[i].IsExpanded) {
				_activeDropdowns[i].Hide();
			}
		}
	}

	/// <summary>Returns <c>true</c> while any inline input is focused or dropdown popup is expanded.</summary>
	private bool IsAnyControlInteracting() {
		if (_renameControl != null && _renameControl.IsFocused) {
			return true;
		}
		for (int i = 0; i < _rowInputs.Count; i++) {
			if (_rowInputs[i] != null && _rowInputs[i].IsFocused) {
				return true;
			}
		}
		for (int i = 0; i < _activeDropdowns.Count; i++) {
			if (_activeDropdowns[i] != null && _activeDropdowns[i].IsExpanded) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Rebuilds the left-pane state list whenever states, counts, or active selection change.</summary>
	private void RefreshStateList(List<LogicState> states, LogicState current) {
		if (_stateListContent == null) return;

		bool hasStates = states != null && states.Count > 0;
		_noStatesLabel?.gameObject.SetActive(!hasStates);

		_sigBuilder.Clear();
		_sigBuilder.Append(_selectedState != null ? _selectedState.Index : -1).Append('|')
			.Append(current != null ? current.Index : -1).Append('|');
		if (hasStates) {
			for (int i = 0; i < states.Count; i++) {
				LogicState st = states[i];
				if (st == null) continue;
				int condCount = st.Conditions != null ? st.Conditions.Count : 0;
				int actCount = st.Actions != null ? st.Actions.Count : 0;
				_sigBuilder.Append(st.DisplayName).Append(':')
					.Append(condCount).Append(':')
					.Append(actCount).Append(':')
					.Append(st.IsTriggered ? '1' : '0').Append(';');
			}
		}

		string sig = _sigBuilder.ToString();
		if (sig == _lastStateListSig) {
			return;
		}
		_lastStateListSig = sig;

		UiPrimitives.ClearChildren(_stateListContent);
		if (!hasStates) return;

		for (int i = 0; i < states.Count; i++) {
			LogicState st = states[i];
			if (st == null) continue;

			bool isRunning = st == current;
			bool isSelected = st == _selectedState;
			string counts = MotherboardFormatting.FormatStateCounts(
				st.Conditions != null ? st.Conditions.Count : 0,
				st.Actions != null ? st.Actions.Count : 0
			);

			Button row = ScreenListBuilder.CreateItem(
				_stateListContent,
				st.DisplayName,
				() => SelectState(st),
				selected: isSelected,
				height: 36f
			);
			ScreenListBuilder.AttachRightTag(row, counts, isSelected, tagWidth: 54f);
			if (isRunning) {
				AttachActiveStateDot(row);
			}
		}
	}

	/// <summary>Adds a small green running-state dot on the left of a state list row and indents its title.</summary>
	private static void AttachActiveStateDot(Button row) {
		if (row == null) return;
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

	/// <summary>Rebuilds the selected state's transitions, conditions, and actions when its signature changes.</summary>
	private void RefreshEditor(List<LogicState> states, LogicState current) {
		bool hasSelection = _selectedState != null && states != null && states.Contains(_selectedState);
		_emptyEditorRoot?.SetActive(!hasSelection);
		_editorRoot?.SetActive(hasSelection);
		if (!hasSelection) {
			_conditionDots.Clear();
			_rowInputs.Clear();
			_activeDropdowns.Clear();
			return;
		}

		LogicState state = _selectedState;
		_renameControl?.SetText(state.DisplayName);

		bool isRunning = state == current;
		if (_runButton != null) {
			ScreenButtonBuilder.SetLabel(_runButton, isRunning ? "ACTIVE" : "RUN");
			ScreenButtonBuilder.SetVariant(_runButton, isRunning ? ScreenVariant.Light : ScreenVariant.Neutral);
		}

		string sig = BuildEditorSignature(states, state);
		if (sig == _lastEditorSig) {
			return;
		}
		_lastEditorSig = sig;

		RebuildTransitions(states, state);
		RebuildRulesBody(state);
		RefreshLiveConditionDots();
	}

	/// <summary>Builds a structural signature of the selected state and connected devices to avoid redundant DOM rebuilds.</summary>
	private string BuildEditorSignature(List<LogicState> states, LogicState state) {
		_sigBuilder.Clear();
		_sigBuilder.Append(state.Index).Append('|')
			.Append(state.DisplayName).Append('|')
			.Append(state.NextState?.Index ?? -1).Append('|')
			.Append(state.FalseState?.Index ?? -1).Append('|')
			.Append(states.Count).Append('|');

		for (int i = 0; i < states.Count; i++) {
			_sigBuilder.Append(states[i]?.DisplayName).Append(',');
		}
		_sigBuilder.Append('|');

		List<Device> devices = _logicBoard.DisplayedDevices;
		if (devices != null) {
			_sigBuilder.Append(devices.Count).Append(':');
			for (int i = 0; i < devices.Count; i++) {
				Device d = devices[i];
				_sigBuilder.Append(d != null ? d.ReferenceId : -1L).Append(',')
					.Append(d != null ? d.DisplayName : string.Empty).Append(';');
			}
		}
		_sigBuilder.Append("|C:");
		if (state.Conditions != null) {
			lock (state.Conditions) {
				for (int i = 0; i < state.Conditions.Count; i++) {
					LogicCondition c = state.Conditions[i];
					if (c == null) continue;
					int typeCount = c.ScreenCondition?.Type?.options?.Count ?? 0;
					int opCount = c.ScreenCondition?.Operator?.options?.Count ?? 0;
					_sigBuilder.Append(c.Device != null ? c.Device.ReferenceId : -1L).Append(':')
						.Append((int)c.Type).Append(':')
						.Append((int)c.Operation).Append(':')
						.Append(UnitFormatting.FormatLogicValue(c.Value)).Append(':')
						.Append(c.IsDisconnected ? '1' : '0').Append(':')
						.Append(typeCount).Append(':')
						.Append(opCount).Append(';');
				}
			}
		}

		_sigBuilder.Append("|A:");
		if (state.Actions != null) {
			for (int i = 0; i < state.Actions.Count; i++) {
				LogicAction a = state.Actions[i];
				if (a == null) continue;
				int typeCount = a.ScreenAction?.Type?.options?.Count ?? 0;
				_sigBuilder.Append(a.Device != null ? a.Device.ReferenceId : -1L).Append(':')
					.Append((int)a.Type).Append(':')
					.Append(UnitFormatting.FormatLogicValue(a.Value)).Append(':')
					.Append(a.IsDisconnected ? '1' : '0').Append(':')
					.Append(typeCount).Append(';');
			}
		}

		return _sigBuilder.ToString();
	}

	/// <summary>Updates live condition status dots without rebuilding editor rows.</summary>
	private void RefreshLiveConditionDots() {
		for (int i = 0; i < _conditionDots.Count; i++) {
			ConditionDotBinding binding = _conditionDots[i];
			if (binding.DotImage == null || binding.Condition == null) continue;

			if (binding.Condition.IsDisconnected) {
				binding.DotImage.color = ScreenTheme.VariantWarning;
			} else if (binding.Condition.IsTrue) {
				binding.DotImage.color = ScreenTheme.VariantSuccess;
			} else {
				binding.DotImage.color = ScreenTheme.VariantDanger;
			}
		}
	}
}
