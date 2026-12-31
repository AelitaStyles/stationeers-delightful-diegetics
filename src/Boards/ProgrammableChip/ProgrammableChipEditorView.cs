// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.Compiler;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;

namespace DelightfulDiegetics.Boards;

/// <summary>Callbacks exposed by <see cref="ProgrammableChipEditorView"/> to its parent adapter.</summary>
internal sealed class EditorViewCallbacks {
	/// <summary>Invoked when the user chooses File > New.</summary>
	public Action OnNew;
	/// <summary>Invoked to open the file dialogue in the requested mode.</summary>
	public Action<Ic10FileDialogueMode> OnOpenFiles;
	/// <summary>Invoked when the user saves the current script in place.</summary>
	public Action OnQuickSave;
	/// <summary>Invoked to import code from the clipboard or an external source.</summary>
	public Action OnImport;
	/// <summary>Invoked to export the buffer to the chip.</summary>
	public Action OnExport;
	/// <summary>Invoked after the buffer has been edited and should be committed.</summary>
	public Action OnBufferCommitted;
	/// <summary>Returns the circuit holder currently selected for editing.</summary>
	public Func<ICircuitHolder> GetSelectedHolder;
	/// <summary>Returns the programmable chip currently selected for editing.</summary>
	public Func<ProgrammableChip> GetSelectedChip;
	/// <summary>Returns the cached list of saved IC10 scripts.</summary>
	public Func<List<Ic10ScriptEntry>> GetCachedScripts;
	/// <summary>Returns the name of the active script buffer.</summary>
	public Func<string> GetBufferName;
}

/// <summary>
/// In-world IC10 code editor view (menu bar, line-number gutter, syntax-highlighted input,
/// font sizing, clipboard commands, and delegation to <see cref="ProgrammableChipStatusController"/>).
/// </summary>
internal sealed class ProgrammableChipEditorView {
	/// <summary>The motherboard that owns this editor, used as the modal owner and dirty-notification target.</summary>
	private readonly Motherboard _pcmBoard;
	/// <summary>Callbacks into the parent adapter.</summary>
	private readonly EditorViewCallbacks _callbacks;
	/// <summary>Handles budget, error, preview, legend and status display.</summary>
	private readonly ProgrammableChipStatusController _status;
	/// <summary>In-screen dialog overlay for Go to Line and Clear Buffer prompts.</summary>
	private readonly ScreenDialogOverlay _dialog;

	/// <summary>Root object of the editor tab.</summary>
	private readonly GameObject _root;
	/// <summary>The File, Edit and View menu bar.</summary>
	private readonly ScreenMenuBar _menuBar;
	/// <summary>The row holding the line gutter and code input, hidden in preview mode.</summary>
	private readonly GameObject _sourceStageRow;
	/// <summary>Label showing the line numbers.</summary>
	private readonly TextMeshProUGUI _lineNumbersLabel;
	/// <summary>Rect of the line number label, moved to follow the code scroll.</summary>
	private readonly RectTransform _lineNumbersRect;
	/// <summary>The syntax-highlighted code input.</summary>
	private readonly ScreenInlineInput _codeInput;

	/// <summary>Whether the exported code should be minified.</summary>
	private bool _minifyOnExport;
	/// <summary>Whether the compiled output preview is shown instead of the source.</summary>
	private bool _previewCompiledOutput;
	/// <summary>Zero-based line to highlight as an error, or -1 for none.</summary>
	private int _highlightedErrorLine = -1;

	/// <summary>Whether exporting minifies the code.</summary>
	public bool MinifyOnExport => _minifyOnExport;

	/// <summary>Whether the code input currently has keyboard focus.</summary>
	public bool IsCodeFocused => _codeInput != null && _codeInput.IsFocused;

	/// <summary>The current text in the code input, never null.</summary>
	public string BufferValue => _codeInput != null ? (_codeInput.Value ?? string.Empty) : string.Empty;

	/// <summary>Builds the editor UI under the given content root.</summary>
	public ProgrammableChipEditorView(
		Motherboard pcmBoard,
		RectTransform contentRoot,
		EditorViewCallbacks callbacks
	) {
		_pcmBoard = pcmBoard;
		_callbacks = callbacks;
		_dialog = ScreenDialogOverlay.Create(contentRoot);

		var built = ProgrammableChipEditorBuilder.Build(
			contentRoot,
			DiegeticsConfig.GetIc10EditorFontSize(),
			this,
			callbacks
		);
		_root = built.Root;
		_menuBar = built.MenuBar;
		_sourceStageRow = built.SourceStageRow;
		_lineNumbersLabel = built.LineNumbersLabel;
		_lineNumbersRect = built.LineNumbersRect;
		_codeInput = built.CodeInput;
		_status = new ProgrammableChipStatusController(
			callbacks,
			built.PinLegendBar,
			built.PinLegendLabel,
			built.OutputPreviewRoot,
			built.OutputPreviewLabel,
			built.ActiveFileLabel,
			built.BudgetLabel,
			built.ErrorJumpBtn,
			built.StatusMessageLabel,
			SetHighlightedErrorLine
		);
	}

	/// <summary>Shows or hides the whole editor tab.</summary>
	public void SetActive(bool active) => _root?.SetActive(active);

	/// <summary>Forces the budget to be recalculated on the next refresh.</summary>
	public void InvalidateBudget() => _status.InvalidateBudget();

	/// <summary>Stores the source map from the latest compile for error line lookups.</summary>
	public void SetLastCompiledMap(Ic10SourceMap map) => _status.SetLastCompiledMap(map);

	/// <summary>Replaces the code input text without raising change notifications and returns whether it exceeded the editor buffer limit.</summary>
	public bool SetBufferCode(string code) {
		string raw = code ?? string.Empty;
		_codeInput?.SetValue(raw, notify: false);
		RefreshLineNumbers();
		_status.InvalidateBudget();
		return _codeInput != null
			&& _codeInput.MaxLength > 0
			&& raw.Length > _codeInput.MaxLength
			&& InlineTextOps.Sanitise(raw, 0, allowNewlines: true).Length > BufferValue.Length;
	}

	/// <summary>Closes any open menu or dialog and removes focus from the code input.</summary>
	public void CloseMenuAndBlur() {
		_dialog?.Dismiss();
		_menuBar?.CloseMenu();
		_codeInput?.Blur();
	}

	/// <summary>Shows a diegetic confirmation dialog before discarding the active IC10 buffer.</summary>
	public void ShowClearConfirm(Action onConfirmed) {
		_dialog?.ShowConfirm(new ScreenDialogOverlay.ConfirmRequest {
			Title = "Clear Buffer",
			Body = "Discard the current IC10 buffer?",
			ConfirmLabel = "CLEAR",
			ConfirmVariant = ScreenVariant.Light,
			OnConfirm = onConfirmed
		});
	}

	/// <summary>Shows a temporary status message.</summary>
	public void SetStatusMessage(string message, float durationSeconds) =>
		_status.SetStatusMessage(message, durationSeconds);

	/// <summary>Refreshes the budget, errors, file header, pin legend and status toast.</summary>
	public void RefreshLive(string bufferName, string scriptDirName, string savedSnapshot) =>
		_status.RefreshLive(BufferValue, bufferName, scriptDirName, savedSnapshot, _minifyOnExport, _previewCompiledOutput);

	/// <summary>Rebuilds the line numbers and resizes and aligns the gutter.</summary>
	public void RefreshLineNumbers() {
		if (_lineNumbersLabel == null || _codeInput == null) {
			return;
		}
		_lineNumbersLabel.text = Ic10SyntaxHighlighter.BuildLineNumbers(
			_codeInput.Value, _highlightedErrorLine, _codeInput.CurrentLineIndex);
		if (_lineNumbersRect != null) {
			float height = Mathf.Max(200f, _lineNumbersLabel.preferredHeight + 16f);
			_lineNumbersRect.sizeDelta = new Vector2(_lineNumbersRect.sizeDelta.x, height);
		}
		SyncLineGutterScroll(_codeInput.ScrollOffsetY);
	}

	/// <summary>Whether the compiled output preview is currently shown.</summary>
	internal bool IsPreviewMode => _previewCompiledOutput;
	/// <summary>Whether the pin legend strip is currently shown.</summary>
	internal bool IsPinLegendShown => _status.IsPinLegendShown;
	/// <summary>Whether there is an edit to undo.</summary>
	internal bool CanUndo => _codeInput != null && _codeInput.CanUndo;
	/// <summary>Whether there is an edit to redo.</summary>
	internal bool CanRedo => _codeInput != null && _codeInput.CanRedo;
	/// <summary>Undoes the last edit.</summary>
	internal void Undo() => _codeInput?.Undo();
	/// <summary>Redoes the last undone edit.</summary>
	internal void Redo() => _codeInput?.Redo();
	/// <summary>Comments or uncomments the selected lines.</summary>
	internal void ToggleComments() => _codeInput?.ToggleComments();

	/// <summary>Refreshes the gutter and invalidates the budget after the code changes.</summary>
	internal void OnCodeEdited(string _) {
		RefreshLineNumbers();
		_status.InvalidateBudget();
	}

	/// <summary>Scrolls the line number gutter to match the code input.</summary>
	internal void SyncLineGutterScroll(float scrollY) {
		if (_lineNumbersRect != null) {
			_lineNumbersRect.anchoredPosition = new Vector2(_lineNumbersRect.anchoredPosition.x, scrollY - 6f);
		}
	}

	/// <summary>Applies the minify option and refreshes the preview if it is showing.</summary>
	internal void OnMinifyChanged(bool enabled) {
		_minifyOnExport = enabled;
		_status.InvalidateBudget();
		if (_previewCompiledOutput) {
			_status.RefreshCompiledOutputPreview(BufferValue, _callbacks.GetBufferName(), _minifyOnExport);
		}
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	/// <summary>Switches between the source view and the compiled output preview.</summary>
	internal void OnToggleViewModeClicked() {
		_previewCompiledOutput = !_previewCompiledOutput;
		if (_previewCompiledOutput) {
			_callbacks.OnBufferCommitted();
			_codeInput?.Blur();
		}
		_sourceStageRow?.SetActive(!_previewCompiledOutput);
		_status.SetPreviewVisible(_previewCompiledOutput);
		if (_previewCompiledOutput) {
			_status.RefreshCompiledOutputPreview(BufferValue, _callbacks.GetBufferName(), _minifyOnExport);
		}
	}

	/// <summary>Toggles the pin legend strip.</summary>
	internal void OnTogglePinLegendClicked() => _status.TogglePinLegend();

	/// <summary>Changes the editor font size by the given step.</summary>
	internal void AdjustFontSize(int delta) => SetFontSize(DiegeticsConfig.GetIc10EditorFontSize() + delta);

	/// <summary>Sets the editor font size within the allowed range and saves it to config.</summary>
	internal void SetFontSize(int targetSize) {
		int next = Mathf.Clamp(targetSize, 11, 20);
		if (DiegeticsConfig.Ic10EditorFontSize != null) {
			DiegeticsConfig.Ic10EditorFontSize.Value = next;
		}
		_codeInput?.SetFontSize(next);
		if (_lineNumbersLabel != null) {
			_lineNumbersLabel.fontSize = next;
			RefreshLineNumbers();
		}
		_status.SetPreviewFontSize(next);
		SetStatusMessage($"{next}px", 1.5f);
	}

	/// <summary>Copies the code to the clipboard and confirms in the status bar.</summary>
	internal void OnCopyClicked() {
		if (_codeInput == null) {
			return;
		}
		_codeInput.CopyToClipboard();
		SetStatusMessage("Copied", 2f);
	}

	/// <summary>Pastes clipboard text into the code and commits the buffer.</summary>
	internal void OnPasteClicked() {
		if (_codeInput == null) {
			return;
		}
		_codeInput.PasteFromClipboard();
		_callbacks.OnBufferCommitted();
		SetStatusMessage("Pasted", 2f);
	}

	/// <summary>Opens a diegetic prompt asking which line to jump to.</summary>
	internal void OnPromptGoToLine() {
		_dialog?.ShowPrompt(new ScreenDialogOverlay.PromptRequest {
			Title = "Go to Line",
			Placeholder = "Line number...",
			InitialValue = string.Empty,
			ConfirmLabel = "GO",
			OnSubmit = submitted => OnManualLineLookup(submitted, _callbacks.GetBufferName())
		});
	}

	/// <summary>Jumps the caret to the line of the current chip error.</summary>
	internal void OnErrorJumpClicked() {
		if (_status.TryResolveErrorJump(_callbacks.GetBufferName(), out int targetLine)) {
			_codeInput?.JumpToLine(targetLine);
		}
	}

	/// <summary>Jumps to the line the user typed, translating compiled lines to source lines.</summary>
	private void OnManualLineLookup(string text, string currentBufferName) {
		if (_status.TryResolveManualLine(text, currentBufferName, out int targetLine)) {
			_codeInput?.JumpToLine(targetLine);
		}
	}

	/// <summary>Sets the error line shown in the gutter and redraws it when it changes.</summary>
	private void SetHighlightedErrorLine(int line) {
		if (_highlightedErrorLine == line) {
			return;
		}
		_highlightedErrorLine = line;
		RefreshLineNumbers();
	}
}
