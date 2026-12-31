// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using DelightfulDiegetics.Compat;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Captures multiplayer chat typing directly in-place inside the 3D Helmet Visor <c>COMMS</c> panel
/// (or the unhelmeted subtitle overlay) without opening a 2D modal window or unlocking the mouse cursor.
/// Inherits <see cref="ModalWindowBase"/> so <c>KeyInputState.Typing</c>, <c>EnablePlayerKeys</c>,
/// slot hotkey suppression, and Escape key-up handling work identically to UIKit modals.
/// </summary>
[DefaultExecutionOrder(10500)]
internal sealed class InlineCommsInputController : ModalWindowBase {
	public const int MaxChatLength = 160;

	private static readonly SingletonModalHost<InlineCommsInputController> Host = new("DelightfulDiegetics_InlineCommsInput");

	private readonly InlineTextEditorState _editor = new() { MaxLength = MaxChatLength };
	private int _openFrame = -1;
	private bool _sawSubmitDownSinceOpen;

	/// <summary>
	/// <c>true</c> while inline chat typing is active.
	/// </summary>
	public static bool IsTyping => Host.IsOpen;

	/// <summary>
	/// Current raw compose text.
	/// </summary>
	public static string CurrentText => Host.Current != null ? Host.Current._editor.Text : string.Empty;

	/// <summary>
	/// Current character insertion index inside <see cref="CurrentText"/>.
	/// </summary>
	public static int CaretPosition => Host.Current != null ? Host.Current._editor.Caret : 0;

	/// <summary>
	/// <c>true</c> during the visible half of the caret blink cycle.
	/// </summary>
	public static bool IsCaretVisible =>
		Host.Current != null
		&& !Host.Current._editor.SelectAll
		&& Host.Current._editor.IsCaretVisible;

	/// <inheritdoc />
	public override bool UnlockCursor => false;

	/// <inheritdoc />
	protected override string InputStateKey => "DelightfulDiegetics.InlineCommsInput";

	/// <summary>
	/// Ensures the persistent inline chat input host exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (!GameManager.IsBatchMode) {
			Host.GetOrCreate();
		}
	}

	/// <summary>
	/// Opens inline chat typing focus on the active Comms display.
	/// </summary>
	public static void BeginTyping() {
		if (GameManager.IsBatchMode || Host.Current == null) return;
		Host.Current.OpenInternal();
	}

	/// <summary>
	/// Cancels inline chat typing and discards the draft buffer.
	/// </summary>
	public static void CancelTyping() {
		if (!Host.IsOpen) return;
		Host.Current.CloseInternal(submit: false);
	}

	/// <summary>
	/// Resets typing state on world teardown.
	/// </summary>
	public static void ClearSessionState() {
		CancelTyping();
	}

	/// <summary>
	/// Releases input locks and destroys the host on plugin teardown.
	/// </summary>
	public static void Shutdown() {
		CancelTyping();
		Host.Reset();
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		Host.NotifyDestroyed(this);
		base.OnDestroy();
	}

	/// <inheritdoc />
	protected override void OnEscapePressed() {
		CloseInternal(submit: false);
	}

	/// <inheritdoc />
	protected override void OnSubmitPressed() {
		if (!_sawSubmitDownSinceOpen) return;
		CloseInternal(submit: true);
	}

	/// <inheritdoc />
	protected override void Update() {
		TrackSubmitKeyDown();

		base.Update();
		if (!IsModalInputAcquired) return;

		if (ShouldCancelTyping()) {
			CloseInternal(submit: false);
			return;
		}

		if (!IsTopModal) return;

		// Skip character polling on the frame Enter opened the chat bar so the opening keystroke is never inserted.
		if (Time.frameCount > _openFrame) {
			ProcessKeyboardInput();
		}

		_editor.AdvanceBlink(Time.unscaledDeltaTime);
	}

	/// <summary>
	/// Records a Return or KeypadEnter press after the opening frame so held opening keys do not submit immediately.
	/// </summary>
	private void TrackSubmitKeyDown() {
		if (!IsModalInputAcquired || Time.frameCount <= _openFrame) return;
		if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) {
			_sawSubmitDownSinceOpen = true;
		}
	}

	/// <summary>
	/// Returns <c>true</c> when game state, config, or a mouse click should abort inline typing.
	/// </summary>
	private static bool ShouldCancelTyping() {
		if (GameManager.GameState != GameState.Running || WorldManager.IsGamePaused || !InventoryManager.ShowUi) {
			return true;
		}
		if (CommsModCompat.HasBetterChatUI) return true;
		if (DiegeticsConfig.InlineChatInput != null && !DiegeticsConfig.InlineChatInput.Value) return true;
		return Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
	}

	/// <summary>
	/// Acquires typing focus and resets the compose buffer.
	/// </summary>
	private void OpenInternal() {
		if (IsModalInputAcquired) return;
		_editor.SetText(string.Empty);
		_openFrame = Time.frameCount;
		_sawSubmitDownSinceOpen = false;
		AcquireModalInput();
	}

	/// <summary>
	/// Releases typing focus and optionally dispatches the composed message through <see cref="InventoryManager.OnChatMessage"/>.
	/// </summary>
	private void CloseInternal(bool submit) {
		string toSend = _editor.Text;
		_editor.SetText(string.Empty);
		_sawSubmitDownSinceOpen = false;
		ReleaseModalInput();

		if (submit && GameManager.GameState == GameState.Running && !string.IsNullOrWhiteSpace(toSend)) {
			string trimmed = toSend.Trim();
			InventoryManager.OnChatMessage(trimmed, trimmed);
		}
	}

	/// <summary>
	/// Processes clipboard shortcuts, caret movement, word deletion, and character typing.
	/// </summary>
	private void ProcessKeyboardInput() {
		bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
		bool ctrlShortcut = ctrl && !Input.GetKey(KeyCode.RightAlt);

		if (ctrlShortcut && TryHandleCtrlShortcut()) {
			return;
		}

		ProcessNavigationKeys(ctrlShortcut);
		ProcessTypedCharacters(Input.inputString, ctrlShortcut);
	}

	/// <summary>
	/// Handles Home/End and repeatable arrow and delete keys.
	/// </summary>
	private void ProcessNavigationKeys(bool ctrlShortcut) {
		if (Input.GetKeyDown(KeyCode.Home)) {
			_editor.MoveHome();
		} else if (Input.GetKeyDown(KeyCode.End)) {
			_editor.MoveEnd();
		}

		HandleRepeatableKey(KeyCode.LeftArrow, () => _editor.MoveLeft(ctrlShortcut));
		HandleRepeatableKey(KeyCode.RightArrow, () => _editor.MoveRight(ctrlShortcut));
		HandleRepeatableKey(KeyCode.Delete, () => _editor.Delete(ctrlShortcut));
	}

	/// <summary>
	/// Applies typed printable characters and backspace from Unity's <c>Input.inputString</c>.
	/// </summary>
	private void ProcessTypedCharacters(string typed, bool ctrlShortcut) {
		if (string.IsNullOrEmpty(typed) || ctrlShortcut) return;

		for (int i = 0; i < typed.Length; i++) {
			char ch = typed[i];
			if (ch == '\b') {
				_editor.Backspace(ctrl: false);
			} else if (!IsIgnoredControlChar(ch)) {
				_editor.InsertText(ch.ToString());
			}
		}
	}

	/// <summary>
	/// Returns <c>true</c> for non-printable control characters ignored by inline chat input.
	/// </summary>
	private static bool IsIgnoredControlChar(char ch) => ch < ' ' || ch == '\x7f';

	/// <summary>
	/// Handles Ctrl+A/C/X/V and Ctrl+Backspace.
	/// </summary>
	private bool TryHandleCtrlShortcut() {
		if (Input.GetKeyDown(KeyCode.A)) {
			_editor.TriggerSelectAll();
			return true;
		}
		if (Input.GetKeyDown(KeyCode.C)) {
			if (_editor.Text.Length > 0) {
				GUIUtility.systemCopyBuffer = _editor.Text;
			}
			return true;
		}
		if (Input.GetKeyDown(KeyCode.X)) {
			string cut = _editor.CutAll();
			if (cut != null) {
				GUIUtility.systemCopyBuffer = cut;
			}
			return true;
		}
		if (Input.GetKeyDown(KeyCode.V)) {
			_editor.Paste(GUIUtility.systemCopyBuffer);
			return true;
		}
		if (Input.GetKeyDown(KeyCode.Backspace)) {
			_editor.Backspace(ctrl: true);
			return true;
		}
		return false;
	}

	/// <summary>
	/// Repeats a navigation or delete action while <paramref name="key"/> is held down.
	/// </summary>
	private void HandleRepeatableKey(KeyCode key, Action step) {
		if (_editor.ShouldFireRepeatableKey((int)key, Input.GetKeyDown(key), Input.GetKey(key), Time.unscaledTime)) {
			step();
		}
	}
}
