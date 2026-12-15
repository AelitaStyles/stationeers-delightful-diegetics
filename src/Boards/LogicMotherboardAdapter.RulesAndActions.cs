// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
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
/// Transition/rule row builders, state/rule mutation handlers, network sync, and dropdown helpers
/// for <see cref="LogicMotherboardAdapter"/>.
/// </summary>
internal sealed partial class LogicMotherboardAdapter {
	/// <summary>Rebuilds the TRUE / FALSE next-state transition dropdowns for <paramref name="state"/>.</summary>
	private void RebuildTransitions(List<LogicState> states, LogicState state) {
		UiPrimitives.ClearChildren(_transitionsContainer);
		_activeDropdowns.Clear();

		List<string> stateNames = new(states.Count);
		for (int i = 0; i < states.Count; i++) {
			stateNames.Add(states[i]?.DisplayName ?? $"State {i + 1}");
		}

		int nextIdx = states.IndexOf(state.NextState);
		if (nextIdx < 0) nextIdx = Math.Max(0, state.Index);
		int falseIdx = states.IndexOf(state.FalseState);
		if (falseIdx < 0) falseIdx = Math.Max(0, state.Index);

		BuildTransitionField(_transitionsContainer, "TRUE", stateNames, nextIdx, idx => {
			if (idx < 0 || idx >= _logicBoard.LogicStates.Count) return;
			if (state.ScreenState?.NextStateDropdown != null) {
				state.ScreenState.NextStateDropdown.SetValueWithoutNotify(idx);
			}
			_logicBoard.OnButtonNextStateChanged(state, idx);
			ScheduleRefresh();
		});

		BuildTransitionField(_transitionsContainer, "FALSE", stateNames, falseIdx, idx => {
			if (idx < 0 || idx >= _logicBoard.LogicStates.Count) return;
			if (state.ScreenState?.FalseStateDropdown != null) {
				state.ScreenState.FalseStateDropdown.SetValueWithoutNotify(idx);
			}
			_logicBoard.OnButtonFalseStateChanged(state, idx);
			ScheduleRefresh();
		});
	}

	/// <summary>Creates a labelled transition target dropdown inside the transitions bar.</summary>
	private void BuildTransitionField(
		Transform parent,
		string caption,
		List<string> options,
		int selectedIndex,
		Action<int> onChanged
	) {
		GameObject group = ScreenBuilder.CreateRow(parent, $"Trans_{caption}", height: 28f, spacing: 4f);
		LayoutElement groupLe = group.GetComponent<LayoutElement>();
		groupLe.preferredWidth = 0f;
		groupLe.flexibleWidth = 1f;

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
			group.transform, caption, 11.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		lbl.alignment = TextAlignmentOptions.MidlineLeft;
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		LayoutElement lblLe = lbl.gameObject.AddComponent<LayoutElement>();
		lblLe.minWidth = 42f;
		lblLe.preferredWidth = 42f;

		TMP_Dropdown dd = ScreenInputBuilder.CreateDropdown(group.transform, options, onChanged, height: 28f, fontSize: 12f);
		dd.SetValueWithoutNotify(Mathf.Clamp(selectedIndex, 0, Math.Max(0, options.Count - 1)));
		_activeDropdowns.Add(dd);
	}

	/// <summary>Rebuilds the scrollable condition and action rows for <paramref name="state"/>.</summary>
	private void RebuildRulesBody(LogicState state) {
		UiPrimitives.ClearChildren(_editorScrollContent);
		_conditionDots.Clear();
		_rowInputs.Clear();

		BuildRuleSectionHeader(_editorScrollContent, "ConditionsHeader", "CONDITIONS", () => OnAddConditionClicked(state));

		List<LogicCondition> condSnapshot = null;
		if (state.Conditions != null) {
			lock (state.Conditions) {
				condSnapshot = new List<LogicCondition>(state.Conditions);
			}
		}

		if (condSnapshot == null || condSnapshot.Count == 0) {
			CreateEmptyHint(_editorScrollContent, "None");
		} else {
			for (int i = 0; i < condSnapshot.Count; i++) {
				BuildConditionRow(_editorScrollContent, condSnapshot[i]);
			}
		}

		ScreenBuilder.CreateSpacer(_editorScrollContent, 6f);

		BuildRuleSectionHeader(_editorScrollContent, "ActionsHeader", "ACTIONS", () => OnAddActionClicked(state));

		if (state.Actions == null || state.Actions.Count == 0) {
			CreateEmptyHint(_editorScrollContent, "None");
		} else {
			for (int i = 0; i < state.Actions.Count; i++) {
				BuildActionRow(_editorScrollContent, state.Actions[i]);
			}
		}
	}

	/// <summary>Builds a section header row with a title and compact <c>+ ADD</c> button.</summary>
	private static void BuildRuleSectionHeader(Transform parent, string name, string title, Action onAdd) {
		GameObject header = ScreenBuilder.CreateRow(parent, name, height: 26f, spacing: 6f);
		TextMeshProUGUI label = UiPrimitives.CreateLabel(
			header.transform, title, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.raycastTarget = false;
		LayoutElement le = label.gameObject.AddComponent<LayoutElement>();
		le.flexibleWidth = 1f;

		ScreenButtonBuilder.CreateCompactButton(header.transform, "+ ADD", onAdd, width: 62f, height: 24f);
	}

	/// <summary>Builds a single condition row mirrored against vanilla's shadow <see cref="ScreenCondition"/>.</summary>
	private void BuildConditionRow(Transform parent, LogicCondition cond) {
		ScreenCondition shadow = cond?.ScreenCondition;
		if (cond == null || shadow == null) return;

		// Vanilla's LogicState.OnDeviceListUpdated populates Device without refreshing Type/Operator/Value.
		if (cond.Device != null && (shadow.Type == null || shadow.Type.options == null || shadow.Type.options.Count == 0)) {
			shadow.RefreshAll();
		}

		GameObject row = ScreenBuilder.CreateRow(parent, "ConditionRow", height: 30f, spacing: 4f);
		row.GetComponent<LayoutElement>().flexibleWidth = 1f;

		// Live status dot
		GameObject dotGo = UiPrimitives.CreateChild(
			row.transform, "StatusDot", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image dotImg = dotGo.GetComponent<Image>();
		dotImg.sprite = ScreenAssets.CircleFill;
		dotImg.raycastTarget = false;
		UiPrimitives.SetFixedSize(dotGo.GetComponent<LayoutElement>(), 10f, 10f);
		_conditionDots.Add(new ConditionDotBinding { Condition = cond, DotImage = dotImg });

		AddMirroredDropdown(row.transform, shadow.Device, idx => _logicBoard.OnConditionDropdownDeviceChanged(cond, idx),
			minWidth: 96f, weight: 1.3f, emptyCaption: "No devices");
		AddMirroredDropdown(row.transform, shadow.Type, idx => _logicBoard.OnConditionDropdownTypeChanged(cond, idx),
			minWidth: 82f, weight: 1.05f);
		AddMirroredDropdown(row.transform, shadow.Operator, idx => {
			if (shadow.DisplayedOperators != null && idx < shadow.DisplayedOperators.Count) {
				_logicBoard.OnConditionDropdownOperatorChanged(cond, idx);
			}
		}, minWidth: 52f, weight: 0f, fixedWidth: true);
		AddRuleValueControl(row.transform, cond.Type, shadow.Value, cond.Value, idx => {
			if (cond.Type == LogicType.Error) {
				// Vanilla omits LogicType.Error from OnConditionDropdownValueChanged and falls through to InputWindow.
				cond.Value = idx;
				SendStateIfSafe(cond.ParentState, cond, null);
			} else {
				_logicBoard.OnConditionDropdownValueChanged(cond, idx);
			}
		}, text => CommitConditionNumericValue(cond, text), minWidth: 68f, weight: 0.8f);

		ScreenButtonBuilder.CreateCompactButton(
			row.transform, "X", () => DeleteCondition(cond), width: 26f, height: 28f);
	}

	/// <summary>Builds a single action row mirrored against vanilla's shadow <see cref="ScreenAction"/>.</summary>
	private void BuildActionRow(Transform parent, LogicAction act) {
		ScreenAction shadow = act?.ScreenAction;
		if (act == null || shadow == null) return;

		if (act.Device != null && (shadow.Type == null || shadow.Type.options == null || shadow.Type.options.Count == 0)) {
			shadow.RefreshAll();
		}

		GameObject row = ScreenBuilder.CreateRow(parent, "ActionRow", height: 30f, spacing: 4f);
		row.GetComponent<LayoutElement>().flexibleWidth = 1f;

		AddMirroredDropdown(row.transform, shadow.Device, idx => _logicBoard.OnActionDropdownDeviceChanged(act, idx),
			minWidth: 110f, weight: 1.4f, emptyCaption: "No devices");
		AddMirroredDropdown(row.transform, shadow.Type, idx => _logicBoard.OnActionDropdownTypeChanged(act, idx),
			minWidth: 95f, weight: 1.15f);
		AddRuleValueControl(row.transform, act.Type, shadow.Value, act.Value, idx => {
			if (act.Type == LogicType.Error) {
				// Vanilla omits LogicType.Error from OnActionDropdownValueChanged and falls through to InputWindow.
				act.Value = idx;
				SendStateIfSafe(act.ParentState, null, act);
			} else {
				_logicBoard.OnActionDropdownValueChanged(act, idx);
			}
		}, text => CommitActionNumericValue(act, text), minWidth: 78f, weight: 0.9f);

		ScreenButtonBuilder.CreateCompactButton(
			row.transform, "X", () => DeleteAction(act), width: 26f, height: 28f);
	}

	/// <summary>Creates a UIKit dropdown mirrored against a vanilla shadow <see cref="Dropdown"/>.</summary>
	private void AddMirroredDropdown(
		Transform parent,
		Dropdown shadowDropdown,
		Action<int> onSelected,
		float minWidth,
		float weight,
		bool fixedWidth = false,
		string emptyCaption = null
	) {
		List<string> opts = ExtractDropdownLabels(shadowDropdown);
		TMP_Dropdown dd = ScreenInputBuilder.CreateDropdown(parent, opts, idx => {
			if (shadowDropdown == null || idx < 0 || idx >= shadowDropdown.options.Count) return;
			shadowDropdown.SetValueWithoutNotify(idx);
			onSelected(idx);
			ScheduleRefresh();
		}, height: 28f, fontSize: 11.5f);
		dd.SetValueWithoutNotify(ClampDropdownIndex(shadowDropdown != null ? shadowDropdown.value : 0, opts.Count));
		dd.interactable = (emptyCaption == null || opts.Count > 0) && shadowDropdown != null && shadowDropdown.interactable;
		if (emptyCaption != null && opts.Count == 0 && dd.captionText != null) {
			dd.captionText.text = emptyCaption;
		}
		if (fixedWidth) {
			SetFixedWidth(dd.gameObject, minWidth);
		} else {
			SetWeightedWidth(dd.gameObject, minWidth, weight);
		}
		_activeDropdowns.Add(dd);
	}

	/// <summary>Creates either a discrete dropdown or an inline numeric input for a condition or action value.</summary>
	private void AddRuleValueControl(
		Transform parent,
		LogicType logicType,
		Dropdown shadowValue,
		double numericValue,
		Action<int> onDiscreteSelected,
		Action<string> onNumericCommitted,
		float minWidth,
		float weight
	) {
		if (IsDiscreteValueType(logicType)) {
			AddMirroredDropdown(parent, shadowValue, onDiscreteSelected, minWidth, weight);
			return;
		}

		ScreenInlineInput numInput = ScreenInputBuilder.CreateInlineInput(
			parent,
			placeholder: "0",
			initialValue: UnitFormatting.FormatLogicValue(numericValue),
			onSubmitted: onNumericCommitted,
			height: 28f,
			fontSize: 12f,
			unlockCursorWhenFocused: false
		);
		numInput.MaxLength = 16;
		numInput.SubmitOnBlur = true;
		SetWeightedWidth(numInput.gameObject, minWidth, weight);
		_rowInputs.Add(numInput);
	}

	/// <summary>Switches the inspected state and exits any active inline rename.</summary>
	private void SelectState(LogicState state) {
		if (_selectedState == state) return;
		_renameControl?.Cancel();
		_selectedState = state;
		_lastStateListSig = string.Empty;
		_lastEditorSig = string.Empty;
		RefreshLive();
	}

	/// <summary>Creates a new logic state and selects it.</summary>
	private void OnNewStateClicked() {
		_renameControl?.Cancel();
		_logicBoard.ButtonNewState();
		if (_logicBoard.LogicStates != null && _logicBoard.LogicStates.Count > 0) {
			_selectedState = _logicBoard.LogicStates[_logicBoard.LogicStates.Count - 1];
		}
		ForceRefresh();
	}

	/// <summary>Marks the selected state as the currently executing logic state.</summary>
	private void OnRunStateClicked() {
		if (_selectedState == null) return;
		_logicBoard.OnButtonSetCurrentState(_selectedState);
		ForceRefresh();
	}

	/// <summary>Commits a validated state name change to the logic motherboard.</summary>
	private void CommitRename(string value) {
		LogicState target = _selectedState;
		if (target == null || string.IsNullOrWhiteSpace(value)) return;

		string trimmed = value.Trim();
		if (trimmed == target.DisplayName) return;

		_logicBoard.RenameLogicState(trimmed, target);
		ForceRefresh();
	}

	/// <summary>Deletes the currently selected logic state.</summary>
	private void OnDeleteStateClicked() {
		if (_selectedState == null) return;
		_renameControl?.Cancel();
		LogicState toDelete = _selectedState;
		_selectedState = null;
		_logicBoard.OnButtonDeleteState(toDelete);
		ForceRefresh();
	}

	/// <summary>Appends a new condition to <paramref name="state"/> when safe to sync.</summary>
	private void OnAddConditionClicked(LogicState state) {
		if (state == null) return;
		TrySyncDataNetworkDevices(force: true);
		if (NetworkManager.IsClient && (_logicBoard.DisplayedDevices == null || _logicBoard.DisplayedDevices.Count == 0)) {
			return;
		}
		_logicBoard.OnButtonNewCondition(state);
		ForceRefresh();
	}

	/// <summary>Appends a new action to <paramref name="state"/> when safe to sync.</summary>
	private void OnAddActionClicked(LogicState state) {
		if (state == null) return;
		TrySyncDataNetworkDevices(force: true);
		if (NetworkManager.IsClient && (_logicBoard.DisplayedDevices == null || _logicBoard.DisplayedDevices.Count == 0)) {
			return;
		}
		_logicBoard.OnButtonNewAction(state);
		ForceRefresh();
	}

	/// <summary>
	/// Ensures vanilla's static <see cref="ScreenDropdownBase.LogicTypes"/> table is populated even if
	/// shadow <see cref="ScreenCondition"/>/<see cref="ScreenAction"/> objects were instantiated under an inactive screen.
	/// </summary>
	private static void EnsureLogicTypesInitialised() {
		LogicType[] table = ScreenDropdownBase.LogicTypes;
		if (table == null || (table.Length > 1 && table[1] != LogicType.None)) {
			return;
		}
		Array values = Enum.GetValues(typeof(LogicType));
		if (table.Length != values.Length) {
			table = new LogicType[values.Length];
			ScreenDropdownBase.LogicTypes = table;
		}
		for (int i = 0; i < values.Length; i++) {
			table[i] = (LogicType)values.GetValue(i);
		}
	}

	/// <summary>
	/// Rebuilds <see cref="LogicMotherboard.DisplayedDevices"/> if vanilla skipped <c>RebuildDeviceList</c>
	/// during world load or if the data cable network changed while the board was mounted.
	/// </summary>
	private void TrySyncDataNetworkDevices(bool force = false) {
		if (!force && Time.unscaledTime < _nextDeviceSyncCheckTime) {
			return;
		}
		_nextDeviceSyncCheckTime = Time.unscaledTime + 1.0f;

		if (GameManager.GameState != GameState.Running) {
			return;
		}

		var dataList = _logicBoard.ParentComputer?.DataCable?.CableNetwork?.DataDeviceList;
		int networkCount = dataList != null ? dataList.Count : 0;
		int displayedCount = _logicBoard.DisplayedDevices != null ? _logicBoard.DisplayedDevices.Count : 0;
		if (networkCount != displayedCount) {
			_logicBoard.RebuildDeviceList();
			RefreshAllShadowRows();
			_lastEditorSig = string.Empty;
		}
	}

	/// <summary>
	/// Calls <c>RefreshAll()</c> on every shadow condition and action row so Type, Operator, and Value
	/// dropdowns populate after <see cref="LogicMotherboard.RebuildDeviceList"/> assigns devices.
	/// </summary>
	private void RefreshAllShadowRows() {
		List<LogicState> states = _logicBoard.LogicStates;
		if (states == null) return;
		for (int s = 0; s < states.Count; s++) {
			LogicState st = states[s];
			if (st == null) continue;
			if (st.Conditions != null) {
				lock (st.Conditions) {
					for (int i = 0; i < st.Conditions.Count; i++) {
						st.Conditions[i]?.ScreenCondition?.RefreshAll();
					}
				}
			}
			if (st.Actions != null) {
				for (int i = 0; i < st.Actions.Count; i++) {
					st.Actions[i]?.ScreenAction?.RefreshAll();
				}
			}
		}
	}

	/// <summary>Deletes <paramref name="cond"/> without triggering vanilla's null-device client NRE.</summary>
	private void DeleteCondition(LogicCondition cond) {
		if (cond?.ParentState == null) return;
		if (NetworkManager.IsClient && cond.Device == null) {
			int stateIdx = cond.ParentState.Index;
			int condIdx = cond.Index;
			if (stateIdx >= 0 && condIdx >= 0) {
				_logicBoard.RemoveCondition(stateIdx, condIdx);
			}
		} else {
			_logicBoard.OnButtonDeleteCondition(cond);
		}
		ForceRefresh();
	}

	/// <summary>Deletes <paramref name="act"/> without triggering vanilla's null-device client NRE.</summary>
	private void DeleteAction(LogicAction act) {
		if (act?.ParentState == null) return;
		if (NetworkManager.IsClient && act.Device == null) {
			int stateIdx = act.ParentState.Index;
			int actIdx = act.Index;
			if (stateIdx >= 0 && actIdx >= 0) {
				_logicBoard.RemoveAction(stateIdx, actIdx);
			}
		} else {
			_logicBoard.OnButtonDeleteAction(act);
		}
		ForceRefresh();
	}

	/// <summary>Parses and commits a numeric condition value in invariant culture without float truncation.</summary>
	private void CommitConditionNumericValue(LogicCondition cond, string text) {
		if (cond == null) return;
		if (!MotherboardFormatting.TryParseNumericInput(text, out double parsed)) {
			ForceRefresh();
			return;
		}
		cond.Value = parsed;
		SyncShadowNumericDropdown(cond.ScreenCondition?.Value, parsed);
		SendStateIfSafe(cond.ParentState, cond, null);
		ForceRefresh();
	}

	/// <summary>Parses and commits a numeric action value in invariant culture without float truncation.</summary>
	private void CommitActionNumericValue(LogicAction act, string text) {
		if (act == null) return;
		if (!MotherboardFormatting.TryParseNumericInput(text, out double parsed)) {
			ForceRefresh();
			return;
		}
		act.Value = parsed;
		SyncShadowNumericDropdown(act.ScreenAction?.Value, parsed);
		SendStateIfSafe(act.ParentState, null, act);
		ForceRefresh();
	}

	/// <summary>Updates a vanilla shadow value dropdown's label after an inline numeric edit.</summary>
	private static void SyncShadowNumericDropdown(Dropdown dropdown, double value) {
		if (dropdown == null) return;
		string formatted = value.ToString(CultureInfo.InvariantCulture);
		if (dropdown.options != null && dropdown.options.Count > 0 && dropdown.options[0] != null) {
			dropdown.options[0].text = formatted;
		}
		if (dropdown.captionText != null) {
			dropdown.captionText.text = formatted;
		}
	}

	/// <summary>Calls <see cref="LogicMotherboard.SendCurrentLogicState"/> while avoiding vanilla's null-device client NRE.</summary>
	private void SendStateIfSafe(LogicState state, LogicCondition cond, LogicAction act) {
		if (state == null) return;
		if (NetworkManager.IsClient) {
			if (cond != null && cond.Device == null) return;
			if (act != null && act.Device == null) return;
		}
		_logicBoard.SendCurrentLogicState(state, cond, act);
	}

	/// <summary>
	/// Schedules an editor rebuild after an active dropdown finishes closing so sibling fields
	/// (Type, Operator, Value) refresh on the next frame without destroying the dropdown mid-click.
	/// </summary>
	private void ScheduleRefresh() {
		_lastStateListSig = string.Empty;
		_lastEditorSig = string.Empty;
		_pendingRebuildAfterInteract = true;
		ConsoleBoardHost.NotifyDirty(_logicBoard);
	}

	/// <summary>Invalidates cached signatures and triggers an immediate redraw.</summary>
	private void ForceRefresh() {
		_lastStateListSig = string.Empty;
		_lastEditorSig = string.Empty;
		_pendingRebuildAfterInteract = false;
		ConsoleBoardHost.NotifyDirty(_logicBoard);
		RefreshLive();
	}

	/// <summary>Returns <c>true</c> for logic properties edited via discrete dropdowns rather than numeric entry.</summary>
	private static bool IsDiscreteValueType(LogicType type) => type switch {
		LogicType.None => true,
		LogicType.Power => true,
		LogicType.Activate => true,
		LogicType.Open => true,
		LogicType.Error => true,
		LogicType.Lock => true,
		LogicType.Mode => true,
		LogicType.Color => true,
		_ => false
	};

	/// <summary>Extracts option labels from a vanilla uGUI <see cref="Dropdown"/>.</summary>
	private static List<string> ExtractDropdownLabels(Dropdown dropdown) {
		List<string> labels = new();
		if (dropdown == null || dropdown.options == null) {
			return labels;
		}
		for (int i = 0; i < dropdown.options.Count; i++) {
			labels.Add(dropdown.options[i]?.text ?? string.Empty);
		}
		return labels;
	}

	/// <summary>Clamps a dropdown index into valid option bounds.</summary>
	private static int ClampDropdownIndex(int value, int count) =>
		count <= 0 ? 0 : Mathf.Clamp(value, 0, count - 1);

	/// <summary>Creates a muted single-line placeholder hint when a section has no entries.</summary>
	private static void CreateEmptyHint(Transform parent, string text) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
			parent, text, 12f, ScreenTheme.TextMuted, FontStyles.Normal);
		lbl.alignment = TextAlignmentOptions.MidlineLeft;
		lbl.raycastTarget = false;
		LayoutElement le = lbl.gameObject.AddComponent<LayoutElement>();
		le.preferredHeight = 22f;
		le.flexibleWidth = 1f;
	}

	/// <summary>Locks a row control to a fixed pixel width.</summary>
	private static void SetFixedWidth(GameObject go, float width) {
		LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
		le.minWidth = width;
		le.preferredWidth = width;
		le.flexibleWidth = 0f;
	}

	/// <summary>Configures a row control to share remaining width proportionally with a minimum width floor.</summary>
	private static void SetWeightedWidth(GameObject go, float minWidth, float weight) {
		LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
		le.minWidth = minWidth;
		le.preferredWidth = 0f;
		le.flexibleWidth = weight;
	}
}
