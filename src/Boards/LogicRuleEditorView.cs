// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI.Motherboard;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Right-pane state editor view (transitions, conditions, actions, and live condition dots)
/// for <see cref="LogicMotherboardAdapter"/>.
/// </summary>
internal sealed class LogicRuleEditorView {
	private readonly LogicMotherboard _logicBoard;
	private readonly LogicBoardMutator _mutator;
	private readonly LogicEditorSignatureBuilder _signatureBuilder = new();
	private readonly Action _onScheduleRefresh;
	private readonly Action _onForceRefresh;
	private readonly List<(LogicCondition Condition, Image DotImage)> _conditionDots = new();
	private readonly List<ScreenInlineInput> _rowInputs = new();
	private readonly List<TMP_Dropdown> _activeDropdowns = new();

	private readonly GameObject _emptyEditorRoot;
	private readonly GameObject _editorRoot;
	private readonly ScreenInlineRename _renameControl;
	private readonly Button _runButton;
	private readonly Transform _transitionsContainer;
	private readonly RectTransform _editorScrollContent;

	private string _lastEditorSig = string.Empty;

	public LogicRuleEditorView(
		LogicMotherboard logicBoard,
		LogicBoardMutator mutator,
		RectTransform rightPanel,
		Action<string> onRename,
		Action onRun,
		Action onDeleteState,
		Action onScheduleRefresh,
		Action onForceRefresh
	) {
		_logicBoard = logicBoard;
		_mutator = mutator;
		_onScheduleRefresh = onScheduleRefresh;
		_onForceRefresh = onForceRefresh;

		(_emptyEditorRoot, _editorRoot, _renameControl, _runButton, _transitionsContainer, _editorScrollContent) =
			LogicRuleShellBuilder.BuildEditorShell(rightPanel, onRename, onRun, onDeleteState);
	}

	/// <summary>Forces the rule editor to rebuild on the next refresh.</summary>
	public void Invalidate() => _lastEditorSig = string.Empty;

	/// <summary>Cancels any active inline state-name edit.</summary>
	public void CancelRename() => _renameControl?.Cancel();

	/// <summary>Blurs all inline inputs and closes any expanded dropdowns in the rule editor.</summary>
	public void BlurAll() {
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

	/// <summary>Returns <c>true</c> while any inline input is focused or any dropdown is expanded.</summary>
	public bool IsAnyControlInteracting() {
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

	/// <summary>Refreshes header controls, state transitions, conditions, and actions for <paramref name="selected"/>.</summary>
	public void Refresh(List<LogicState> states, LogicState selected, LogicState current) {
		bool hasSelection = selected != null && states != null && states.Contains(selected);
		if (_emptyEditorRoot != null) {
			_emptyEditorRoot.SetActive(!hasSelection);
		}
		if (_editorRoot != null) {
			_editorRoot.SetActive(hasSelection);
		}
		if (!hasSelection) {
			_conditionDots.Clear();
			_rowInputs.Clear();
			_activeDropdowns.Clear();
			return;
		}

		_renameControl?.SetText(selected.DisplayName);
		LogicRuleShellBuilder.UpdateRunButton(_runButton, selected == current);

		string sig = _signatureBuilder.Build(_logicBoard, states, selected);
		if (sig == _lastEditorSig) {
			return;
		}
		_lastEditorSig = sig;

		RebuildTransitions(states, selected);
		RebuildRulesBody(selected);
		RefreshLiveConditionDots();
	}

	/// <summary>Updates live condition status indicator dot colours without rebuilding the rule list.</summary>
	public void RefreshLiveConditionDots() {
		for (int i = 0; i < _conditionDots.Count; i++) {
			var (condition, dotImage) = _conditionDots[i];
			if (dotImage == null || condition == null) {
				continue;
			}
			dotImage.color = LogicRuleShellBuilder.ResolveConditionDotColor(condition);
		}
	}

	private void RebuildTransitions(List<LogicState> states, LogicState state) {
		LogicRuleShellBuilder.ClearChildren(_transitionsContainer);
		_activeDropdowns.Clear();

		List<string> stateNames = LogicRuleWidgetHelper.BuildStateNameList(states);
		int nextIdx = LogicRuleWidgetHelper.ResolveStateIndex(states, state.NextState, state.Index);
		int falseIdx = LogicRuleWidgetHelper.ResolveStateIndex(states, state.FalseState, state.Index);

		_activeDropdowns.Add(LogicRuleWidgetHelper.BuildTransitionField(
			_transitionsContainer, "TRUE", stateNames, nextIdx, idx => ApplyNextStateTransition(state, idx)));
		_activeDropdowns.Add(LogicRuleWidgetHelper.BuildTransitionField(
			_transitionsContainer, "FALSE", stateNames, falseIdx, idx => ApplyFalseStateTransition(state, idx)));
	}

	private void ApplyNextStateTransition(LogicState state, int idx) {
		if (idx < 0 || idx >= _logicBoard.LogicStates.Count) {
			return;
		}
		if (state.ScreenState != null && state.ScreenState.NextStateDropdown != null) {
			state.ScreenState.NextStateDropdown.SetValueWithoutNotify(idx);
		}
		_logicBoard.OnButtonNextStateChanged(state, idx);
		_onScheduleRefresh();
	}

	private void ApplyFalseStateTransition(LogicState state, int idx) {
		if (idx < 0 || idx >= _logicBoard.LogicStates.Count) {
			return;
		}
		if (state.ScreenState != null && state.ScreenState.FalseStateDropdown != null) {
			state.ScreenState.FalseStateDropdown.SetValueWithoutNotify(idx);
		}
		_logicBoard.OnButtonFalseStateChanged(state, idx);
		_onScheduleRefresh();
	}

	private void RebuildRulesBody(LogicState state) {
		LogicRuleShellBuilder.ClearChildren(_editorScrollContent);
		_conditionDots.Clear();
		_rowInputs.Clear();

		LogicRuleShellBuilder.BuildRuleSectionHeader(_editorScrollContent, "ConditionsHeader", "CONDITIONS", () => {
			if (_mutator.TryAddCondition(state)) {
				_onForceRefresh();
			}
		});
		PopulateConditionRows(state);

		LogicRuleShellBuilder.CreateSpacer(_editorScrollContent, 6f);

		LogicRuleShellBuilder.BuildRuleSectionHeader(_editorScrollContent, "ActionsHeader", "ACTIONS", () => {
			if (_mutator.TryAddAction(state)) {
				_onForceRefresh();
			}
		});
		PopulateActionRows(state);
	}

	private void PopulateConditionRows(LogicState state) {
		List<LogicCondition> condSnapshot = LogicBoardMutator.SnapshotConditions(state);
		if (condSnapshot == null || condSnapshot.Count == 0) {
			LogicRuleWidgetHelper.CreateEmptyHint(_editorScrollContent, "None");
			return;
		}
		for (int i = 0; i < condSnapshot.Count; i++) {
			BuildConditionRow(condSnapshot[i]);
		}
	}

	private void PopulateActionRows(LogicState state) {
		if (state.Actions == null || state.Actions.Count == 0) {
			LogicRuleWidgetHelper.CreateEmptyHint(_editorScrollContent, "None");
			return;
		}
		for (int i = 0; i < state.Actions.Count; i++) {
			BuildActionRow(state.Actions[i]);
		}
	}

	private void BuildConditionRow(LogicCondition cond) {
		ScreenCondition shadow = cond?.ScreenCondition;
		if (cond == null || shadow == null) {
			return;
		}
		LogicRuleWidgetHelper.RefreshShadowIfEmpty(cond.Device, shadow.Type, shadow.RefreshAll);

		Transform row = LogicRuleShellBuilder.CreateRuleRow(_editorScrollContent, "ConditionRow");
		_conditionDots.Add((cond, LogicRuleShellBuilder.CreateConditionStatusDot(row)));

		AddDropdown(row, shadow.Device, idx => _logicBoard.OnConditionDropdownDeviceChanged(cond, idx), 96f, 1.3f, emptyCaption: "No devices");
		AddDropdown(row, shadow.Type, idx => _logicBoard.OnConditionDropdownTypeChanged(cond, idx), 82f, 1.05f);
		AddDropdown(row, shadow.Operator, idx => ApplyConditionOperator(cond, shadow, idx), 52f, 0f, fixedWidth: true);
		AddValueControl(row, cond.Type, shadow.Value, cond.Value,
			idx => _mutator.ApplyConditionDiscreteValue(cond, idx),
			text => {
				_mutator.CommitConditionNumericValue(cond, text);
				_onForceRefresh();
			}, 68f, 0.8f);

		LogicRuleShellBuilder.CreateDeleteButton(row, () => {
			_mutator.DeleteCondition(cond);
			_onForceRefresh();
		});
	}

	private void ApplyConditionOperator(LogicCondition cond, ScreenCondition shadow, int idx) {
		if (shadow.DisplayedOperators != null && idx < shadow.DisplayedOperators.Count) {
			_logicBoard.OnConditionDropdownOperatorChanged(cond, idx);
		}
	}

	private void BuildActionRow(LogicAction act) {
		ScreenAction shadow = act?.ScreenAction;
		if (act == null || shadow == null) {
			return;
		}
		LogicRuleWidgetHelper.RefreshShadowIfEmpty(act.Device, shadow.Type, shadow.RefreshAll);

		Transform row = LogicRuleShellBuilder.CreateRuleRow(_editorScrollContent, "ActionRow");
		AddDropdown(row, shadow.Device, idx => _logicBoard.OnActionDropdownDeviceChanged(act, idx), 110f, 1.4f, emptyCaption: "No devices");
		AddDropdown(row, shadow.Type, idx => _logicBoard.OnActionDropdownTypeChanged(act, idx), 95f, 1.15f);
		AddValueControl(row, act.Type, shadow.Value, act.Value,
			idx => _mutator.ApplyActionDiscreteValue(act, idx),
			text => {
				_mutator.CommitActionNumericValue(act, text);
				_onForceRefresh();
			}, 78f, 0.9f);

		LogicRuleShellBuilder.CreateDeleteButton(row, () => {
			_mutator.DeleteAction(act);
			_onForceRefresh();
		});
	}

	private void AddDropdown(
		Transform parent,
		Dropdown shadowDropdown,
		Action<int> onSelected,
		float minWidth,
		float weight,
		bool fixedWidth = false,
		string emptyCaption = null
	) {
		TMP_Dropdown dd = LogicRuleWidgetHelper.AddMirroredDropdown(
			parent, shadowDropdown, onSelected, _onScheduleRefresh, minWidth, weight, fixedWidth, emptyCaption);
		_activeDropdowns.Add(dd);
	}

	private void AddValueControl(
		Transform parent,
		LogicType logicType,
		Dropdown shadowValue,
		double numericValue,
		Action<int> onDiscreteSelected,
		Action<string> onNumericCommitted,
		float minWidth,
		float weight
	) {
		if (LogicRuleWidgetHelper.IsDiscreteValueType(logicType)) {
			AddDropdown(parent, shadowValue, onDiscreteSelected, minWidth, weight);
			return;
		}
		_rowInputs.Add(LogicRuleWidgetHelper.CreateNumericInput(parent, numericValue, onNumericCommitted, minWidth, weight));
	}
}

/// <summary>Builds structural signatures for <see cref="LogicRuleEditorView"/> to avoid redundant DOM rebuilds.</summary>
internal sealed class LogicEditorSignatureBuilder {
	private readonly StringBuilder _sigBuilder = new(512);

	/// <summary>Computes a change-detection signature across devices, transitions, conditions, and actions.</summary>
	public string Build(LogicMotherboard board, List<LogicState> states, LogicState state) {
		_sigBuilder.Clear();
		_sigBuilder.Append(state.Index).Append('|')
			.Append(state.DisplayName).Append('|')
			.Append(state.NextState?.Index ?? -1).Append('|')
			.Append(state.FalseState?.Index ?? -1).Append('|')
			.Append(states.Count).Append('|');

		for (int i = 0; i < states.Count; i++) {
			_sigBuilder.Append(states[i]?.DisplayName).Append(',');
		}
		AppendDevices(board.DisplayedDevices);
		AppendConditions(state.Conditions);
		AppendActions(state.Actions);
		return _sigBuilder.ToString();
	}

	private void AppendDevices(List<Device> devices) {
		_sigBuilder.Append('|');
		if (devices == null) {
			return;
		}
		_sigBuilder.Append(devices.Count).Append(':');
		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			_sigBuilder.Append(d != null ? d.ReferenceId : -1L).Append(',')
				.Append(d != null ? d.DisplayName : string.Empty).Append(';');
		}
	}

	private void AppendConditions(List<LogicCondition> conditions) {
		_sigBuilder.Append("|C:");
		if (conditions == null) {
			return;
		}
		lock (conditions) {
			for (int i = 0; i < conditions.Count; i++) {
				AppendSingleCondition(conditions[i]);
			}
		}
	}

	private void AppendSingleCondition(LogicCondition c) {
		if (c == null) {
			return;
		}
		int typeCount = GetDropdownOptionCount(c.ScreenCondition?.Type);
		int opCount = GetDropdownOptionCount(c.ScreenCondition?.Operator);
		long devId = c.Device != null ? c.Device.ReferenceId : -1L;
		_sigBuilder.Append(devId).Append(':')
			.Append((int)c.Type).Append(':')
			.Append((int)c.Operation).Append(':')
			.Append(UnitFormatting.FormatLogicValue(c.Value)).Append(':')
			.Append(c.IsDisconnected ? '1' : '0').Append(':')
			.Append(typeCount).Append(':')
			.Append(opCount).Append(';');
	}

	private static int GetDropdownOptionCount(Dropdown dropdown) =>
		dropdown?.options != null ? dropdown.options.Count : 0;

	private void AppendActions(List<LogicAction> actions) {
		_sigBuilder.Append("|A:");
		if (actions == null) {
			return;
		}
		for (int i = 0; i < actions.Count; i++) {
			AppendSingleAction(actions[i]);
		}
	}

	private void AppendSingleAction(LogicAction a) {
		if (a == null) {
			return;
		}
		int typeCount = a.ScreenAction?.Type?.options?.Count ?? 0;
		_sigBuilder.Append(a.Device != null ? a.Device.ReferenceId : -1L).Append(':')
			.Append((int)a.Type).Append(':')
			.Append(UnitFormatting.FormatLogicValue(a.Value)).Append(':')
			.Append(a.IsDisconnected ? '1' : '0').Append(':')
			.Append(typeCount).Append(';');
	}
}

/// <summary>Shell, header, and row container builders for <see cref="LogicRuleEditorView"/>.</summary>
internal static class LogicRuleShellBuilder {
	/// <summary>Builds the state editor shell, inline rename header, Run/Delete buttons, and rules scroll area.</summary>
	public static (
		GameObject EmptyRoot,
		GameObject EditorRoot,
		ScreenInlineRename RenameControl,
		Button RunButton,
		Transform TransitionsContainer,
		RectTransform ScrollContent
	) BuildEditorShell(RectTransform rightPanel, Action<string> onRename, Action onRun, Action onDeleteState) {
		GameObject emptyRoot = ScreenBuilder.CreatePage(rightPanel, "EmptyEditor", spacing: 6f);
		emptyRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		GameObject editorRoot = ScreenBuilder.CreatePage(rightPanel, "StateEditor", spacing: 6f);
		editorRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		GameObject stateHeader = ScreenBuilder.CreateRow(editorRoot.transform, "StateHeader", height: 30f, spacing: 5f);
		ScreenInlineRename renameControl = ScreenInputBuilder.CreateInlineRename(
			stateHeader.transform,
			onRename,
			placeholder: "State name...",
			titleFontSize: 15f,
			inputHeight: 28f,
			inputFontSize: 13f,
			buttonWidth: 68f,
			buttonHeight: 26f
		);
		Button runButton = ScreenButtonBuilder.CreateCompactButton(stateHeader.transform, "RUN", onRun, width: 62f, height: 26f);
		runButton.transform.SetSiblingIndex(renameControl.Button.transform.GetSiblingIndex());
		ScreenButtonBuilder.CreateCompactButton(stateHeader.transform, "DEL", onDeleteState, width: 46f, height: 26f);

		GameObject transRow = ScreenBuilder.CreateRow(editorRoot.transform, "TransitionsRow", height: 30f, spacing: 8f);
		ScreenBuilder.CreateDivider(editorRoot.transform);

		var (_, scrollContent, _, _) = ScreenListBuilder.Create(
			editorRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		editorRoot.SetActive(false);

		return (emptyRoot, editorRoot, renameControl, runButton, transRow.transform, scrollContent);
	}

	/// <summary>Destroys all child transforms under <paramref name="parent"/>.</summary>
	public static void ClearChildren(Transform parent) => UiPrimitives.ClearChildren(parent);

	/// <summary>Appends a vertical spacer of <paramref name="height"/> pixels under <paramref name="parent"/>.</summary>
	public static void CreateSpacer(Transform parent, float height) => ScreenBuilder.CreateSpacer(parent, height);

	/// <summary>Updates the Run/Active state button label and highlight variant.</summary>
	public static void UpdateRunButton(Button runButton, bool isRunning) {
		if (runButton == null) {
			return;
		}
		ScreenButtonBuilder.SetLabel(runButton, isRunning ? "ACTIVE" : "RUN");
		ScreenButtonBuilder.SetVariant(runButton, isRunning ? ScreenVariant.Light : ScreenVariant.Neutral);
	}

	/// <summary>Resolves the indicator dot colour for a logic condition's live evaluation state.</summary>
	public static Color ResolveConditionDotColor(LogicCondition condition) {
		if (condition.IsDisconnected) {
			return ScreenTheme.VariantWarning;
		}
		return condition.IsTrue ? ScreenTheme.VariantSuccess : ScreenTheme.VariantDanger;
	}

	/// <summary>Creates a section header row with a compact <c>+ ADD</c> button.</summary>
	public static void BuildRuleSectionHeader(Transform parent, string name, string title, Action onAdd) {
		GameObject header = ScreenBuilder.CreateRow(parent, name, height: 26f, spacing: 6f);
		TextMeshProUGUI label = UiPrimitives.CreateLabel(header.transform, title, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.raycastTarget = false;
		label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		ScreenButtonBuilder.CreateCompactButton(header.transform, "+ ADD", onAdd, width: 62f, height: 24f);
	}

	/// <summary>Creates a flexible horizontal container row for one condition or action rule.</summary>
	public static Transform CreateRuleRow(Transform parent, string name) {
		GameObject row = ScreenBuilder.CreateRow(parent, name, height: 30f, spacing: 4f);
		row.GetComponent<LayoutElement>().flexibleWidth = 1f;
		return row.transform;
	}

	/// <summary>Creates the live evaluation status dot image for a condition row.</summary>
	public static Image CreateConditionStatusDot(Transform parent) {
		GameObject dotGo = UiPrimitives.CreateChild(parent, "StatusDot", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image dotImg = dotGo.GetComponent<Image>();
		dotImg.sprite = ScreenAssets.CircleFill;
		dotImg.raycastTarget = false;
		UiPrimitives.SetFixedSize(dotGo.GetComponent<LayoutElement>(), 10f, 10f);
		return dotImg;
	}

	/// <summary>Creates a compact delete (<c>X</c>) button for removing a condition or action row.</summary>
	public static void CreateDeleteButton(Transform parent, Action onDelete) =>
		ScreenButtonBuilder.CreateCompactButton(parent, "X", onDelete, width: 26f, height: 28f);
}
