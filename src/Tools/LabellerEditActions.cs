// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Cartridges;
using Stationeers.ModKit;
using Stationeers.UiKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Tools;

/// <summary>Active inline editing mode on the handheld Labeller LCD.</summary>
internal enum LabellerEditMode {
	None,
	Rename,
	SignText,
	SetValue
}

/// <summary>
/// Lightweight <see cref="ModalWindowBase"/> acquiring <c>KeyInputState.Typing</c> and
/// suppressing player hotkeys while typing on the handheld Labeller LCD.
/// </summary>
internal sealed class LabellerInputModal : ModalWindowBase {
	private Func<int> _getOpenFrame;
	private Func<bool> _getAllowMultiLine;
	private Action _onSubmit;
	private Action _onCancel;
	private bool _sawSubmitDownSinceOpen;
	private bool _suppressNextSubmitUp;

	/// <summary><c>true</c> while this modal owns input and sits at the top of the modal stack.</summary>
	public bool IsTopModalActive => IsModalInputAcquired && IsTopModal;

	/// <inheritdoc />
	public override bool UnlockCursor => true;

	/// <inheritdoc />
	protected override string InputStateKey => "DelightfulDiegetics.LabellerInput";

	/// <summary>Binds callbacks connecting this modal to its owning controller.</summary>
	public void Configure(Func<int> getOpenFrame, Func<bool> getAllowMultiLine, Action onSubmit, Action onCancel) {
		_getOpenFrame = getOpenFrame;
		_getAllowMultiLine = getAllowMultiLine;
		_onSubmit = onSubmit;
		_onCancel = onCancel;
	}

	/// <summary>Resets submit latches and acquires modal typing input.</summary>
	public void Open() {
		_sawSubmitDownSinceOpen = false;
		_suppressNextSubmitUp = false;
		AcquireModalInput();
	}

	/// <summary>Resets submit latches and releases modal typing input.</summary>
	public void Close() {
		_sawSubmitDownSinceOpen = false;
		_suppressNextSubmitUp = false;
		ReleaseModalInput();
	}

	/// <summary>Tracks fresh Enter presses after open so Shift+Enter inserts newlines in multi-line mode.</summary>
	protected override void Update() {
		if (IsEnterPressedAfterOpen()) {
			bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
			if (_getAllowMultiLine != null && _getAllowMultiLine() && shift) {
				_suppressNextSubmitUp = true;
			} else {
				_suppressNextSubmitUp = false;
				_sawSubmitDownSinceOpen = true;
			}
		}
		base.Update();
	}

	/// <summary>Returns <c>true</c> when Return or KeypadEnter is pressed on a frame after opening.</summary>
	private bool IsEnterPressedAfterOpen() =>
		IsModalInputAcquired
		&& IsTopModal
		&& _getOpenFrame != null
		&& Time.frameCount > _getOpenFrame()
		&& (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter));

	/// <inheritdoc />
	protected override void OnSubmitPressed() {
		if (_suppressNextSubmitUp) {
			_suppressNextSubmitUp = false;
			return;
		}
		if (!_sawSubmitDownSinceOpen) {
			return;
		}
		_onSubmit?.Invoke();
	}

	/// <inheritdoc />
	protected override void OnEscapePressed() {
		_onCancel?.Invoke();
	}
}

/// <summary>
/// Pure-logic edit helpers for the handheld Labeller: character validation, rich-text eligibility,
/// fallback naming, and committing rename/numeric writes in SP and MP.
/// </summary>
internal static class LabellerEditActions {
	/// <summary>Returns <c>true</c> if <paramref name="obj"/> is non-null and not a destroyed Unity object.</summary>
	public static bool IsObjectAlive(object obj) =>
		obj is Object unityObj ? unityObj != null : obj != null;

	/// <summary>Returns <c>true</c> when <paramref name="thing"/> supports rich text markup while renaming.</summary>
	public static bool AllowsRichText(Thing thing, bool isPlainSignageSign) =>
		isPlainSignageSign || thing is Sign || thing is Label;

	/// <summary>Returns the prefab fallback name for <paramref name="thing"/>.</summary>
	public static string ResolveFallbackName(Thing thing) =>
		thing.SourcePrefab != null ? thing.SourcePrefab.DisplayName : thing.PrefabName;

	/// <summary>Truncates <paramref name="value"/> to at most <paramref name="maxLength"/> characters.</summary>
	public static string Truncate(string value, int maxLength) {
		if (string.IsNullOrEmpty(value)) {
			return string.Empty;
		}
		return value.Length > maxLength ? value.Substring(0, maxLength) : value;
	}

	/// <summary>Formats an initial numeric logic value for the Labeller LCD buffer.</summary>
	public static string FormatInitialLogicValue(ISetable setable, LogicType logicType) =>
		CartridgeFormatting.FormatLogicValue(setable.GetLogicValue(logicType));

	/// <summary>Filters newlines and non-numeric characters according to the active edit mode.</summary>
	public static char ValidateInputChar(LabellerEditMode mode, bool allowMultiLine, string text, int charIndex, char addedChar) {
		if (addedChar == '\n' || addedChar == '\r') {
			bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
			return allowMultiLine && shift ? '\n' : '\0';
		}
		if (mode == LabellerEditMode.SetValue) {
			return CartridgeFormatting.IsValidNumericChar(addedChar, text, charIndex) ? addedChar : '\0';
		}
		return addedChar;
	}

	/// <summary>Commits a numeric <see cref="ISetable"/> write using the host locale expected by <see cref="Labeller.InputSetting"/>.</summary>
	public static bool CommitSetValue(Labeller labeller, ISetable targetSetable, LogicType logicType, string raw) {
		if (!IsObjectAlive(targetSetable) || labeller == null) {
			return false;
		}

		// Labeller.InputSetting parses using CultureInfo.CurrentCulture, whereas the LCD buffer uses invariant '.'.
		string localeValue = double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
			? parsed.ToString("G17", CultureInfo.CurrentCulture)
			: "0";
		labeller.InputSetting(localeValue, targetSetable, logicType);
		return true;
	}

	/// <summary>Sanitises and commits a rename or sign-text edit in both single-player and multiplayer.</summary>
	public static bool CommitRename(Labeller labeller, Thing targetThing, string raw, string fallback, int maxLen, bool allowRich) {
		if (!targetThing.IsAlive()) {
			return false;
		}

		string finalName = CartridgeFormatting.SanitiseLabellerName(raw, fallback, maxLen, allowRich);
		if (string.IsNullOrEmpty(finalName)) {
			return false;
		}

		if (GameManager.RunSimulation) {
			Thing.RenameThing(targetThing.ReferenceId, finalName);
		} else {
			NetworkClient.RenameThing(targetThing.ReferenceId, finalName);
		}
		labeller?.PlaySound(Labeller.LabelConfirmHash);
		return true;
	}

	/// <summary>Returns the monochrome header label for the active edit mode.</summary>
	public static string FormatEditHeader(LabellerEditMode mode, LogicType logicType) {
		if (mode == LabellerEditMode.SignText) {
			return "SIGN TEXT";
		}
		if (mode == LabellerEditMode.SetValue) {
			return logicType == LogicType.Setting
				? "SET VALUE"
				: $"SET {logicType.ToString().ToUpperInvariant()}";
		}
		return "RENAME";
	}
}
