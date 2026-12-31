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
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Mirrored dropdown and inline value widget helpers for <see cref="LogicRuleEditorView"/>.</summary>
internal static class LogicRuleWidgetHelper {
	/// <summary>Extracts display names for every state in <paramref name="states"/>.</summary>
	public static List<string> BuildStateNameList(List<LogicState> states) {
		List<string> names = new(states.Count);
		for (int i = 0; i < states.Count; i++) {
			names.Add(states[i]?.DisplayName ?? $"State {i + 1}");
		}
		return names;
	}

	/// <summary>Resolves the index of <paramref name="target"/> within <paramref name="states"/>, falling back when absent.</summary>
	public static int ResolveStateIndex(List<LogicState> states, LogicState target, int fallbackIndex) {
		int idx = states.IndexOf(target);
		return idx < 0 ? Math.Max(0, fallbackIndex) : idx;
	}

	/// <summary>Builds a captioned state-transition dropdown row for TRUE or FALSE transitions.</summary>
	public static TMP_Dropdown BuildTransitionField(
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

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(group.transform, caption, 11.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		lbl.alignment = TextAlignmentOptions.MidlineLeft;
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		LayoutElement lblLe = lbl.gameObject.AddComponent<LayoutElement>();
		lblLe.minWidth = 42f;
		lblLe.preferredWidth = 42f;

		TMP_Dropdown dd = ScreenInputBuilder.CreateDropdown(group.transform, options, onChanged, height: 28f, fontSize: 12f);
		dd.SetValueWithoutNotify(Mathf.Clamp(selectedIndex, 0, Math.Max(0, options.Count - 1)));
		return dd;
	}

	/// <summary>Triggers a shadow-UI refresh when a selected device has not yet populated its type dropdown options.</summary>
	public static void RefreshShadowIfEmpty(Device device, Dropdown typeDropdown, Action refreshAll) {
		if (device != null && (typeDropdown == null || typeDropdown.options == null || typeDropdown.options.Count == 0)) {
			refreshAll();
		}
	}

	/// <summary>Creates a UIKit <see cref="TMP_Dropdown"/> mirroring options and selection from a vanilla shadow dropdown.</summary>
	public static TMP_Dropdown AddMirroredDropdown(
		Transform parent,
		Dropdown shadowDropdown,
		Action<int> onSelected,
		Action onAfterSelect,
		float minWidth,
		float weight,
		bool fixedWidth,
		string emptyCaption
	) {
		List<string> opts = ExtractDropdownLabels(shadowDropdown);
		TMP_Dropdown dd = ScreenInputBuilder.CreateDropdown(
			parent,
			opts,
			idx => ApplyMirroredSelection(shadowDropdown, idx, onSelected, onAfterSelect),
			height: 28f,
			fontSize: 11.5f
		);

		ConfigureMirroredDropdown(dd, shadowDropdown, opts.Count, emptyCaption);
		ApplyWidth(dd.gameObject, minWidth, weight, fixedWidth);
		return dd;
	}

	private static void ApplyMirroredSelection(Dropdown shadowDropdown, int idx, Action<int> onSelected, Action onAfterSelect) {
		if (shadowDropdown == null || idx < 0 || idx >= shadowDropdown.options.Count) {
			return;
		}
		shadowDropdown.SetValueWithoutNotify(idx);
		onSelected(idx);
		onAfterSelect();
	}

	private static void ConfigureMirroredDropdown(TMP_Dropdown dd, Dropdown shadowDropdown, int optionCount, string emptyCaption) {
		int rawValue = shadowDropdown != null ? shadowDropdown.value : 0;
		dd.SetValueWithoutNotify(optionCount <= 0 ? 0 : Mathf.Clamp(rawValue, 0, optionCount - 1));
		dd.interactable = (emptyCaption == null || optionCount > 0) && shadowDropdown != null && shadowDropdown.interactable;
		if (emptyCaption != null && optionCount == 0 && dd.captionText != null) {
			dd.captionText.text = emptyCaption;
		}
	}

	private static void ApplyWidth(GameObject go, float minWidth, float weight, bool fixedWidth) {
		if (fixedWidth) {
			SetFixedWidth(go, minWidth);
		} else {
			SetWeightedWidth(go, minWidth, weight);
		}
	}

	/// <summary>Creates an inline numeric input field for continuous logic rule thresholds and action values.</summary>
	public static ScreenInlineInput CreateNumericInput(
		Transform parent,
		double numericValue,
		Action<string> onSubmitted,
		float minWidth,
		float weight
	) {
		ScreenInlineInput numInput = ScreenInputBuilder.CreateInlineInput(
			parent,
			placeholder: "0",
			initialValue: UnitFormatting.FormatLogicValue(numericValue),
			onSubmitted: onSubmitted,
			height: 28f,
			fontSize: 12f,
			unlockCursorWhenFocused: false
		);
		numInput.MaxLength = 16;
		numInput.SubmitOnBlur = true;
		SetWeightedWidth(numInput.gameObject, minWidth, weight);
		return numInput;
	}

	/// <summary>Returns <c>true</c> if <paramref name="type"/> uses a discrete enum dropdown instead of a numeric field.</summary>
	public static bool IsDiscreteValueType(LogicType type) => type switch {
		LogicType.None or LogicType.Power or LogicType.Activate or LogicType.Open
			or LogicType.Error or LogicType.Lock or LogicType.Mode or LogicType.Color => true,
		_ => false
	};

	/// <summary>Appends a muted empty-section hint label inside <paramref name="parent"/>.</summary>
	public static void CreateEmptyHint(Transform parent, string text) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, 12f, ScreenTheme.TextMuted, FontStyles.Normal);
		lbl.alignment = TextAlignmentOptions.MidlineLeft;
		lbl.raycastTarget = false;
		LayoutElement le = lbl.gameObject.AddComponent<LayoutElement>();
		le.preferredHeight = 22f;
		le.flexibleWidth = 1f;
	}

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

	private static void SetFixedWidth(GameObject go, float width) => UiPrimitives.SetFixedWidth(go, width);

	private static void SetWeightedWidth(GameObject go, float minWidth, float weight) =>
		UiPrimitives.SetFlexibleWidth(go, flexibleWidth: weight, minWidth: minWidth, preferredWidth: 0f);
}

/// <summary>
/// Network-safe mutation and shadow-synchronisation helper for <see cref="LogicMotherboardAdapter"/>.
/// </summary>
internal sealed class LogicBoardMutator {
	private readonly LogicMotherboard _logicBoard;
	private float _nextDeviceSyncCheckTime;

	/// <summary>Creates a mutation helper bound to <paramref name="logicBoard"/>.</summary>
	public LogicBoardMutator(LogicMotherboard logicBoard) {
		_logicBoard = logicBoard;
	}

	/// <summary>Returns a thread-safe snapshot of <paramref name="state"/>'s conditions list.</summary>
	public static List<LogicCondition> SnapshotConditions(LogicState state) {
		List<LogicCondition> conditions = state?.Conditions;
		if (conditions == null) {
			return new List<LogicCondition>();
		}
		lock (conditions) {
			return new List<LogicCondition>(conditions);
		}
	}

	/// <summary>
	/// Ensures vanilla's static <see cref="ScreenDropdownBase.LogicTypes"/> table is populated even if
	/// shadow <see cref="ScreenCondition"/>/<see cref="ScreenAction"/> objects were instantiated under an inactive screen.
	/// </summary>
	public static void EnsureLogicTypesInitialised() {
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
	/// Rebuilds <see cref="LogicMotherboard.DisplayedDevices"/> if the data network changed while mounted.
	/// Returns <c>true</c> if a rebuild occurred.
	/// </summary>
	public bool TrySyncDataNetworkDevices(bool force = false) {
		if (!force && Time.unscaledTime < _nextDeviceSyncCheckTime) {
			return false;
		}
		_nextDeviceSyncCheckTime = Time.unscaledTime + 1.0f;

		if (GameManager.GameState != GameState.Running) {
			return false;
		}

		var dataList = _logicBoard.ParentComputer?.DataCable?.CableNetwork?.DataDeviceList;
		int networkCount = dataList != null ? dataList.Count : 0;
		int displayedCount = _logicBoard.DisplayedDevices != null ? _logicBoard.DisplayedDevices.Count : 0;
		if (networkCount == displayedCount) {
			return false;
		}

		_logicBoard.RebuildDeviceList();
		RefreshAllShadowRows();
		return true;
	}

	/// <summary>Appends a new condition to <paramref name="state"/> when safe for the current network role.</summary>
	public bool TryAddCondition(LogicState state) {
		if (!CanMutateRules(state)) {
			return false;
		}
		_logicBoard.OnButtonNewCondition(state);
		return true;
	}

	/// <summary>Appends a new action to <paramref name="state"/> when safe for the current network role.</summary>
	public bool TryAddAction(LogicState state) {
		if (!CanMutateRules(state)) {
			return false;
		}
		_logicBoard.OnButtonNewAction(state);
		return true;
	}

	/// <summary>Applies a discrete dropdown choice to <paramref name="cond"/>, handling vanilla's <c>LogicType.Error</c> gap.</summary>
	public void ApplyConditionDiscreteValue(LogicCondition cond, int idx) {
		if (cond.Type == LogicType.Error) {
			// Vanilla omits LogicType.Error from OnConditionDropdownValueChanged and falls through to InputWindow.
			cond.Value = idx;
			SendStateIfSafe(cond.ParentState, cond, null);
		} else {
			_logicBoard.OnConditionDropdownValueChanged(cond, idx);
		}
	}

	/// <summary>Applies a discrete dropdown choice to <paramref name="act"/>, handling vanilla's <c>LogicType.Error</c> gap.</summary>
	public void ApplyActionDiscreteValue(LogicAction act, int idx) {
		if (act.Type == LogicType.Error) {
			// Vanilla omits LogicType.Error from OnActionDropdownValueChanged and falls through to InputWindow.
			act.Value = idx;
			SendStateIfSafe(act.ParentState, null, act);
		} else {
			_logicBoard.OnActionDropdownValueChanged(act, idx);
		}
	}

	/// <summary>Deletes <paramref name="cond"/> from its parent state safely on both host and multiplayer clients.</summary>
	public void DeleteCondition(LogicCondition cond) {
		if (cond?.ParentState == null) {
			return;
		}
		if (NetworkManager.IsClient && cond.Device == null) {
			if (cond.ParentState.Index >= 0 && cond.Index >= 0) {
				_logicBoard.RemoveCondition(cond.ParentState.Index, cond.Index);
			}
			return;
		}
		_logicBoard.OnButtonDeleteCondition(cond);
	}

	/// <summary>Deletes <paramref name="act"/> from its parent state safely on both host and multiplayer clients.</summary>
	public void DeleteAction(LogicAction act) {
		if (act?.ParentState == null) {
			return;
		}
		if (NetworkManager.IsClient && act.Device == null) {
			if (act.ParentState.Index >= 0 && act.Index >= 0) {
				_logicBoard.RemoveAction(act.ParentState.Index, act.Index);
			}
			return;
		}
		_logicBoard.OnButtonDeleteAction(act);
	}

	/// <summary>Parses and commits a numeric threshold value to <paramref name="cond"/>.</summary>
	public void CommitConditionNumericValue(LogicCondition cond, string text) {
		if (cond == null || !MotherboardFormatting.TryParseNumericInput(text, out double parsed)) {
			return;
		}
		cond.Value = parsed;
		SyncShadowNumericDropdown(cond.ScreenCondition?.Value, parsed);
		SendStateIfSafe(cond.ParentState, cond, null);
	}

	/// <summary>Parses and commits a numeric output value to <paramref name="act"/>.</summary>
	public void CommitActionNumericValue(LogicAction act, string text) {
		if (act == null || !MotherboardFormatting.TryParseNumericInput(text, out double parsed)) {
			return;
		}
		act.Value = parsed;
		SyncShadowNumericDropdown(act.ScreenAction?.Value, parsed);
		SendStateIfSafe(act.ParentState, null, act);
	}

	private bool CanMutateRules(LogicState state) {
		if (state == null) {
			return false;
		}
		TrySyncDataNetworkDevices(force: true);
		return !NetworkManager.IsClient || (_logicBoard.DisplayedDevices != null && _logicBoard.DisplayedDevices.Count > 0);
	}

	private void RefreshAllShadowRows() {
		List<LogicState> states = _logicBoard.LogicStates;
		if (states == null) {
			return;
		}
		for (int s = 0; s < states.Count; s++) {
			RefreshStateShadowRows(states[s]);
		}
	}

	private static void RefreshStateShadowRows(LogicState state) {
		if (state == null) {
			return;
		}
		List<LogicCondition> conditions = state.Conditions;
		if (conditions != null) {
			lock (conditions) {
				for (int i = 0; i < conditions.Count; i++) {
					conditions[i]?.ScreenCondition?.RefreshAll();
				}
			}
		}
		if (state.Actions != null) {
			for (int i = 0; i < state.Actions.Count; i++) {
				state.Actions[i]?.ScreenAction?.RefreshAll();
			}
		}
	}

	private static void SyncShadowNumericDropdown(Dropdown dropdown, double value) {
		if (dropdown == null) {
			return;
		}
		string formatted = value.ToString(CultureInfo.InvariantCulture);
		if (dropdown.options != null && dropdown.options.Count > 0 && dropdown.options[0] != null) {
			dropdown.options[0].text = formatted;
		}
		if (dropdown.captionText != null) {
			dropdown.captionText.text = formatted;
		}
	}

	private void SendStateIfSafe(LogicState state, LogicCondition cond, LogicAction act) {
		if (state == null) {
			return;
		}
		if (NetworkManager.IsClient && ((cond != null && cond.Device == null) || (act != null && act.Device == null))) {
			return;
		}
		_logicBoard.SendCurrentLogicState(state, cond, act);
	}
}
