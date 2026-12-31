// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;

using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace DelightfulDiegetics.UI;

/// <summary>
/// Pure C# single-line inline text editing state machine (caret position, select-all,
/// key-repeat timing, clipboard operations, and caret blink phase) shared between
/// <see cref="ScreenInlineInput"/> and HUD inline inputs.
/// </summary>
public sealed class InlineTextEditorState {
	/// <summary>Default delay in seconds before a held navigation or delete key begins repeating.</summary>
	public const float DefaultRepeatInitialDelay = 0.38f;

	/// <summary>Default interval in seconds between repeated steps while a navigation or delete key is held.</summary>
	public const float DefaultRepeatStepInterval = 0.045f;

	/// <summary>Default full caret blink cycle duration in seconds.</summary>
	public const float DefaultCaretBlinkPeriod = 1.06f;

	private string _text = string.Empty;
	private int _caret;
	private bool _selectAll;
	private int _heldKeyId;
	private float _nextRepeatAt;
	private float _caretBlinkTimer;

	/// <summary>Maximum allowed character length (<c>&lt;= 0</c> for unlimited).</summary>
	public int MaxLength { get; set; } = 256;

	/// <summary>Current text buffer.</summary>
	public string Text => _text;

	/// <summary>Current caret index (<c>0..Text.Length</c>).</summary>
	public int Caret => _caret;

	/// <summary><c>true</c> when the entire buffer is selected (e.g. after Ctrl+A).</summary>
	public bool SelectAll => _selectAll;

	/// <summary><c>true</c> during the visible half of the caret blink cycle.</summary>
	public bool IsCaretVisible => (_caretBlinkTimer % DefaultCaretBlinkPeriod) < (DefaultCaretBlinkPeriod * 0.5f);

	/// <summary>Resets buffer, caret, selection, and key-repeat state.</summary>
	public void SetText(string value, bool moveCaretToEnd = true, bool selectAll = false) {
		_text = InlineTextOps.Sanitise(value, MaxLength, allowNewlines: false);
		_caret = moveCaretToEnd ? _text.Length : Math.Min(Math.Max(0, _caret), _text.Length);
		_selectAll = selectAll && _text.Length > 0;
		_heldKeyId = 0;
		_caretBlinkTimer = 0f;
	}

	/// <summary>Advances the caret blink timer by <paramref name="unscaledDeltaTime"/>.</summary>
	public void AdvanceBlink(float unscaledDeltaTime) {
		if (unscaledDeltaTime > 0f) {
			_caretBlinkTimer += unscaledDeltaTime;
		}
	}

	/// <summary>
	/// Tracks key-repeat timing for a repeatable navigation/editing key identified by
	/// <paramref name="keyId"/> (for example <c>(int)KeyCode.Backspace</c>). Returns <c>true</c>
	/// on the initial press or whenever a repeat step elapses.
	/// </summary>
	public bool ShouldFireRepeatableKey(int keyId, bool keyDown, bool keyHeld, float unscaledTime) {
		if (keyDown) {
			_heldKeyId = keyId;
			_nextRepeatAt = unscaledTime + DefaultRepeatInitialDelay;
			return true;
		}
		if (keyHeld && _heldKeyId == keyId && unscaledTime >= _nextRepeatAt) {
			_nextRepeatAt = unscaledTime + DefaultRepeatStepInterval;
			return true;
		}
		if (!keyHeld && _heldKeyId == keyId) {
			_heldKeyId = 0;
		}
		return false;
	}

	/// <summary>Inserts printable characters from a raw input stream, returning <c>true</c> if text changed.</summary>
	public bool InsertText(string raw) {
		if (string.IsNullOrEmpty(raw)) return false;
		string clean = InlineTextOps.Sanitise(raw, maxLen: 0, allowNewlines: false);
		if (clean.Length == 0) return false;
		return InsertClean(clean);
	}

	/// <summary>Deletes one character (or word when <paramref name="ctrl"/> is held) before the caret.</summary>
	public bool Backspace(bool ctrl = false) {
		if (_selectAll) {
			_text = string.Empty;
			_caret = 0;
			_selectAll = false;
			_caretBlinkTimer = 0f;
			return true;
		}
		if (_caret <= 0 || _text.Length == 0) return false;
		int start = ctrl ? InlineTextOps.FindPrevWordBoundary(_text, _caret) : _caret - 1;
		int count = _caret - start;
		if (count <= 0) return false;
		_text = _text.Remove(start, count);
		_caret = start;
		_caretBlinkTimer = 0f;
		return true;
	}

	/// <summary>Deletes one character (or word when <paramref name="ctrl"/> is held) after the caret.</summary>
	public bool Delete(bool ctrl = false) {
		if (_selectAll) {
			_text = string.Empty;
			_caret = 0;
			_selectAll = false;
			_caretBlinkTimer = 0f;
			return true;
		}
		if (_caret >= _text.Length) return false;
		int end = ctrl ? InlineTextOps.FindNextWordBoundary(_text, _caret) : _caret + 1;
		int count = end - _caret;
		if (count <= 0) return false;
		_text = _text.Remove(_caret, count);
		_caretBlinkTimer = 0f;
		return true;
	}

	/// <summary>Moves the caret left (by word when <paramref name="ctrl"/> is held).</summary>
	public void MoveLeft(bool ctrl = false) {
		if (_selectAll) {
			_caret = 0;
			_selectAll = false;
		} else {
			_caret = ctrl ? InlineTextOps.FindPrevWordBoundary(_text, _caret) : Math.Max(0, _caret - 1);
		}
		_caretBlinkTimer = 0f;
	}

	/// <summary>Moves the caret right (by word when <paramref name="ctrl"/> is held).</summary>
	public void MoveRight(bool ctrl = false) {
		if (_selectAll) {
			_caret = _text.Length;
			_selectAll = false;
		} else {
			_caret = ctrl ? InlineTextOps.FindNextWordBoundary(_text, _caret) : Math.Min(_text.Length, _caret + 1);
		}
		_caretBlinkTimer = 0f;
	}

	/// <summary>Moves the caret to the start of the line.</summary>
	public void MoveHome() {
		_caret = 0;
		_selectAll = false;
		_caretBlinkTimer = 0f;
	}

	/// <summary>Moves the caret to the end of the line.</summary>
	public void MoveEnd() {
		_caret = _text.Length;
		_selectAll = false;
		_caretBlinkTimer = 0f;
	}

	/// <summary>Marks the entire buffer as selected when non-empty.</summary>
	public void TriggerSelectAll() {
		if (_text.Length > 0) {
			_selectAll = true;
			_caret = _text.Length;
			_caretBlinkTimer = 0f;
		}
	}

	/// <summary>Pastes <paramref name="clipboard"/> at the caret, replacing any select-all buffer.</summary>
	public bool Paste(string clipboard) => InsertText(clipboard);

	/// <summary>Cuts the entire buffer when non-empty, returning the cut text (or <c>null</c> if empty).</summary>
	public string CutAll() {
		if (_text.Length == 0) return null;
		string cut = _text;
		_text = string.Empty;
		_caret = 0;
		_selectAll = false;
		_caretBlinkTimer = 0f;
		return cut;
	}

	private bool InsertClean(string clean) {
		string baseText = _selectAll ? string.Empty : _text;
		int pos = _selectAll ? 0 : Math.Min(Math.Max(0, _caret), baseText.Length);
		if (MaxLength > 0) {
			int remaining = MaxLength - baseText.Length;
			if (remaining <= 0) return false;
			if (clean.Length > remaining) {
				clean = clean.Substring(0, remaining);
			}
		}
		_text = baseText.Insert(pos, clean);
		_caret = pos + clean.Length;
		_selectAll = false;
		_caretBlinkTimer = 0f;
		return true;
	}
}
