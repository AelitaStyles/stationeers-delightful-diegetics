// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Callbacks exposed by <see cref="ProgrammableChipEditorView"/> to its parent adapter.</summary>
internal sealed class EditorViewCallbacks {
	/// <summary>Invoked when the user chooses File > New.</summary>
	public Action OnNew;
	/// <summary>Invoked to open the file dialog in the requested mode.</summary>
	public Action<Ic10FileDialogMode> OnOpenFiles;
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

	/// <summary>Replaces the code input text without raising change notifications.</summary>
	public void SetBufferCode(string code) {
		_codeInput?.SetValue(code ?? string.Empty, notify: false);
		RefreshLineNumbers();
		_status.InvalidateBudget();
	}

	/// <summary>Closes any open menu and removes focus from the code input.</summary>
	public void CloseMenuAndBlur() {
		_menuBar?.CloseMenu();
		_codeInput?.Blur();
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

	/// <summary>Opens a prompt asking which line to jump to.</summary>
	internal void OnPromptGoToLine() {
		TextPromptModal.Show(
			"Go to Line",
			string.Empty,
			submitted => OnManualLineLookup(submitted, _callbacks.GetBufferName()),
			placeholder: "Line number...",
			owner: _pcmBoard
		);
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

/// <summary>
/// Manages the editor's budget evaluation, chip error jump button, compiled output preview,
/// pin legend strip, active file header, and status toast.
/// </summary>
internal sealed class ProgrammableChipStatusController {
	/// <summary>Callbacks into the parent adapter.</summary>
	private readonly EditorViewCallbacks _callbacks;
	/// <summary>Strip showing the housing pin legend.</summary>
	private readonly GameObject _pinLegendBar;
	/// <summary>Label inside the pin legend strip.</summary>
	private readonly TextMeshProUGUI _pinLegendLabel;
	/// <summary>Root of the compiled output preview.</summary>
	private readonly GameObject _outputPreviewRoot;
	/// <summary>Label showing the compiled output text.</summary>
	private readonly TextMeshProUGUI _outputPreviewLabel;
	/// <summary>Label showing the active file name.</summary>
	private readonly TextMeshProUGUI _activeFileLabel;
	/// <summary>Label showing the line and byte budget.</summary>
	private readonly TextMeshProUGUI _budgetLabel;
	/// <summary>Button that jumps to the current chip error.</summary>
	private readonly Button _errorJumpBtn;
	/// <summary>Label for the temporary status message.</summary>
	private readonly TextMeshProUGUI _statusMessageLabel;
	/// <summary>Reports the error line to highlight in the gutter, or -1 to clear it.</summary>
	private readonly Action<int> _onErrorLineChanged;

	/// <summary>Whether the pin legend strip is enabled.</summary>
	private bool _showPinLegend;
	/// <summary>Signature of the last evaluated buffer, used to skip unchanged recalculations.</summary>
	private string _lastBudgetSig = string.Empty;
	/// <summary>Text of the current status message.</summary>
	private string _statusMessage = string.Empty;
	/// <summary>Unscaled time at which the status message disappears.</summary>
	private float _statusMessageExpireTime;
	/// <summary>Source map from the latest successful compile.</summary>
	private Ic10SourceMap _lastCompiledMap;
	/// <summary>Source location of the chip error most recently reported.</summary>
	private Ic10SourceLocation? _lastErrorLocation;
	/// <summary>Raw compiled line of the chip error most recently reported, or -1.</summary>
	private int _lastRawErrorLine = -1;

	/// <summary>Whether the pin legend strip is enabled.</summary>
	public bool IsPinLegendShown => _showPinLegend;

	/// <summary>Creates the controller around the editor's labels and callbacks.</summary>
	public ProgrammableChipStatusController(
		EditorViewCallbacks callbacks,
		GameObject pinLegendBar,
		TextMeshProUGUI pinLegendLabel,
		GameObject outputPreviewRoot,
		TextMeshProUGUI outputPreviewLabel,
		TextMeshProUGUI activeFileLabel,
		TextMeshProUGUI budgetLabel,
		Button errorJumpBtn,
		TextMeshProUGUI statusMessageLabel,
		Action<int> onErrorLineChanged
	) {
		_callbacks = callbacks;
		_pinLegendBar = pinLegendBar;
		_pinLegendLabel = pinLegendLabel;
		_outputPreviewRoot = outputPreviewRoot;
		_outputPreviewLabel = outputPreviewLabel;
		_activeFileLabel = activeFileLabel;
		_budgetLabel = budgetLabel;
		_errorJumpBtn = errorJumpBtn;
		_statusMessageLabel = statusMessageLabel;
		_onErrorLineChanged = onErrorLineChanged;
	}

	/// <summary>Forces the budget to be recalculated on the next refresh.</summary>
	public void InvalidateBudget() => _lastBudgetSig = string.Empty;

	/// <summary>Stores the source map from the latest compile.</summary>
	public void SetLastCompiledMap(Ic10SourceMap map) => _lastCompiledMap = map;

	/// <summary>Shows or hides the compiled output preview.</summary>
	public void SetPreviewVisible(bool visible) {
		if (_outputPreviewRoot != null) {
			_outputPreviewRoot.SetActive(visible);
		}
	}

	/// <summary>Sets the font size of the compiled output preview.</summary>
	public void SetPreviewFontSize(int size) {
		if (_outputPreviewLabel != null) {
			_outputPreviewLabel.fontSize = size;
		}
	}

	/// <summary>Toggles the pin legend strip and refreshes it.</summary>
	public void TogglePinLegend() {
		_showPinLegend = !_showPinLegend;
		RefreshPinLegend();
	}

	/// <summary>Shows a status message for the given number of seconds.</summary>
	public void SetStatusMessage(string message, float durationSeconds) {
		_statusMessage = message ?? string.Empty;
		_statusMessageExpireTime = Time.unscaledTime + durationSeconds;
		RefreshStatusToast();
	}

	/// <summary>Refreshes every live display element.</summary>
	public void RefreshLive(
		string bufferValue,
		string bufferName,
		string scriptDirName,
		string savedSnapshot,
		bool minifyOnExport,
		bool previewCompiledOutput
	) {
		RefreshBudgetAndErrors(bufferValue, bufferName, minifyOnExport, previewCompiledOutput);
		RefreshActiveFileHeader(bufferValue, bufferName, scriptDirName, savedSnapshot);
		RefreshPinLegend();
		RefreshStatusToast();
	}

	/// <summary>Compiles the buffer and shows the result in the preview.</summary>
	public void RefreshCompiledOutputPreview(string bufferValue, string bufferName, bool minifyOnExport) {
		if (_outputPreviewLabel == null) {
			return;
		}
		Ic10CompileResult compiled = ProgrammableChipRuntimeHelper.CompileBuffer(
			bufferValue, bufferName, minifyOnExport, aggressive: true, _callbacks.GetSelectedChip(), _callbacks.GetCachedScripts());
		_outputPreviewLabel.text = ProgrammableChipRuntimeHelper.BuildCompiledOutputMarkup(compiled);
	}

	/// <summary>Works out which source line the current chip error points to.</summary>
	public bool TryResolveErrorJump(string currentBufferName, out int targetLine) {
		if (_lastErrorLocation != null) {
			return TryJumpToSourceLocation(_lastErrorLocation.Value, currentBufferName, out targetLine);
		}
		if (_lastRawErrorLine >= 0) {
			_onErrorLineChanged(_lastRawErrorLine);
			targetLine = _lastRawErrorLine + 1;
			return true;
		}
		targetLine = 0;
		return false;
	}

	/// <summary>Works out which source line a user-typed compiled line number refers to.</summary>
	public bool TryResolveManualLine(string text, string currentBufferName, out int targetLine) {
		if (!int.TryParse((text ?? string.Empty).Trim(), out int rawLine) || rawLine < 0) {
			targetLine = 0;
			return false;
		}
		if (ProgrammableChipRuntimeHelper.TryResolveLine(_callbacks.GetSelectedChip(), _lastCompiledMap, rawLine, out Ic10SourceLocation loc)) {
			SetStatusMessage($"L{rawLine} -> {loc}", 4f);
			return TryJumpToSourceLocation(loc, currentBufferName, out targetLine);
		}
		targetLine = rawLine + 1;
		return true;
	}

	/// <summary>Resolves a source location to a line in the open buffer, or explains that another file must be opened.</summary>
	private bool TryJumpToSourceLocation(Ic10SourceLocation loc, string currentBufferName, out int targetLine) {
		if (!string.Equals(loc.File, currentBufferName, StringComparison.OrdinalIgnoreCase)) {
			SetStatusMessage($"Error in {loc} (File -> Open)", 4f);
			targetLine = 0;
			return false;
		}
		_onErrorLineChanged(loc.Line - 1);
		targetLine = loc.Line;
		return true;
	}

	/// <summary>Re-evaluates the budget when the buffer has changed and updates the error indicator.</summary>
	private void RefreshBudgetAndErrors(string src, string bufferName, bool minifyOnExport, bool previewCompiledOutput) {
		if (_budgetLabel == null) {
			return;
		}
		ProgrammableChip selectedChip = _callbacks.GetSelectedChip();
		int chipHash = selectedChip != null ? selectedChip.PrefabHash : 0;
		string sig = $"{src.Length}:{src.GetHashCode()}:{(minifyOnExport ? 1 : 0)}:{chipHash}";

		if (sig != _lastBudgetSig) {
			_lastBudgetSig = sig;
			ApplyBudgetSnapshot(src, bufferName, selectedChip, minifyOnExport, previewCompiledOutput);
		}

		RefreshChipErrorIndicator(selectedChip, bufferName);
	}

	/// <summary>Evaluates the budget and applies the results to the labels, toast and preview.</summary>
	private void ApplyBudgetSnapshot(
		string src,
		string bufferName,
		ProgrammableChip selectedChip,
		bool minifyOnExport,
		bool previewCompiledOutput
	) {
		EditorBudgetSnapshot snap = ProgrammableChipRuntimeHelper.EvaluateBudget(
			src, bufferName, minifyOnExport, selectedChip, _callbacks.GetCachedScripts());

		_budgetLabel.text = snap.BudgetText;
		_budgetLabel.color = snap.BudgetColor;
		if (snap.CompileSuccess) {
			_lastCompiledMap = snap.SourceMap;
			if (snap.SyntaxErrorLine >= 0) {
				_onErrorLineChanged(snap.SyntaxErrorLine);
			}
		}
		if (!string.IsNullOrEmpty(snap.StatusToast)) {
			SetStatusMessage(snap.StatusToast, snap.StatusToastDuration);
		}
		if (previewCompiledOutput) {
			RefreshCompiledOutputPreview(src, bufferName, minifyOnExport);
		}
	}

	/// <summary>Shows or hides the error jump button and gutter highlight for the chip's current error.</summary>
	private void RefreshChipErrorIndicator(ProgrammableChip chip, string bufferName) {
		if (_errorJumpBtn == null) {
			return;
		}
		ChipErrorInfo info = ProgrammableChipRuntimeHelper.EvaluateChipError(chip);
		if (!info.HasError) {
			_errorJumpBtn.gameObject.SetActive(false);
			_onErrorLineChanged(-1);
			return;
		}

		_lastRawErrorLine = info.RawLine;
		_lastErrorLocation = info.Location;
		if (info.Location.HasValue) {
			int newHighlight = string.Equals(info.Location.Value.File, bufferName, StringComparison.OrdinalIgnoreCase)
				? info.Location.Value.Line - 1
				: -1;
			_onErrorLineChanged(newHighlight);
		}

		ScreenButtonBuilder.SetLabel(_errorJumpBtn, info.Label);
		_errorJumpBtn.gameObject.SetActive(true);
	}

	/// <summary>Updates the active file name, adding a marker when there are unsaved changes.</summary>
	private void RefreshActiveFileHeader(string bufferValue, string bufferName, string scriptDirName, string savedSnapshot) {
		if (_activeFileLabel == null) {
			return;
		}
		bool dirty = !string.IsNullOrEmpty(scriptDirName) && !string.Equals(bufferValue, savedSnapshot, StringComparison.Ordinal);
		string display = string.IsNullOrEmpty(bufferName) ? "Buffer" : bufferName;
		int slash = display.LastIndexOf('/');
		if (slash >= 0 && slash + 1 < display.Length) {
			display = display.Substring(slash + 1);
		}
		string label = dirty ? display + " *" : display;
		if (_activeFileLabel.text != label) {
			_activeFileLabel.text = label;
		}
	}

	/// <summary>Shows or hides the pin legend and keeps its text current.</summary>
	private void RefreshPinLegend() {
		if (_pinLegendBar == null) {
			return;
		}
		CircuitHousing housing = _callbacks.GetSelectedHolder() as CircuitHousing;
		bool showBar = housing != null && _showPinLegend;
		if (_pinLegendBar.activeSelf != showBar) {
			_pinLegendBar.SetActive(showBar);
		}
		if (!showBar || _pinLegendLabel == null) {
			return;
		}

		string text = ProgrammableChipHolderHelper.FormatPinLegend(housing);
		if (_pinLegendLabel.text != text) {
			_pinLegendLabel.text = text;
		}
	}

	/// <summary>Shows the status message until it expires.</summary>
	private void RefreshStatusToast() {
		if (_statusMessageLabel == null) {
			return;
		}
		string visible = Time.unscaledTime <= _statusMessageExpireTime ? _statusMessage : string.Empty;
		if (_statusMessageLabel.text != visible) {
			_statusMessageLabel.text = visible;
		}
	}
}

/// <summary>Menu bar, pin legend strip, and footer status bar builder for <see cref="ProgrammableChipEditorView"/>.</summary>
internal static class ProgrammableChipToolbarBuilder {
	/// <summary>Builds the File, Edit and View menus plus the minify, import and export controls.</summary>
	public static ScreenMenuBar BuildMenuToolbar(
		Transform parent,
		RectTransform contentRoot,
		ProgrammableChipEditorView view,
		EditorViewCallbacks callbacks
	) {
		GameObject toolbar = ScreenBuilder.CreateRow(parent, "EditorMenuBar", height: 24f, spacing: 4f);
		ScreenMenuBar menuBar = ScreenMenuBar.Create(toolbar.transform, contentRoot);

		menuBar.AddMenu("File", new[] {
			ScreenMenuItem.Command("New", callbacks.OnNew),
			ScreenMenuItem.Command("Open...", () => callbacks.OnOpenFiles(Ic10FileDialogMode.Open)),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Save", callbacks.OnQuickSave, shortcut: "Ctrl+S"),
			ScreenMenuItem.Command("Save As...", () => callbacks.OnOpenFiles(Ic10FileDialogMode.SaveAs)),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Backups...", () => callbacks.OnOpenFiles(Ic10FileDialogMode.Backups))
		}, width: 46f, height: 23f);

		menuBar.AddMenu("Edit", new[] {
			ScreenMenuItem.Command("Undo", view.Undo, shortcut: "Ctrl+Z", isEnabled: () => view.CanUndo),
			ScreenMenuItem.Command("Redo", view.Redo, shortcut: "Ctrl+Y", isEnabled: () => view.CanRedo),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Copy", view.OnCopyClicked, shortcut: "Ctrl+C"),
			ScreenMenuItem.Command("Paste", view.OnPasteClicked, shortcut: "Ctrl+V"),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Toggle Comment", view.ToggleComments, shortcut: "Ctrl+/"),
			ScreenMenuItem.Command("Go to Line...", view.OnPromptGoToLine)
		}, width: 46f, height: 23f);

		menuBar.AddMenu("View", new[] {
			ScreenMenuItem.Command("Compiled Output", view.OnToggleViewModeClicked, isChecked: () => view.IsPreviewMode),
			ScreenMenuItem.Command("IC Housing Pins", view.OnTogglePinLegendClicked, isEnabled: () => callbacks.GetSelectedHolder() is CircuitHousing, isChecked: () => view.IsPinLegendShown),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Text Larger", () => view.AdjustFontSize(1)),
			ScreenMenuItem.Command("Text Smaller", () => view.AdjustFontSize(-1)),
			ScreenMenuItem.Command("Reset Text Size", () => view.SetFontSize(14))
		}, width: 50f, height: 23f);

		UiPrimitives.AddFlexSpacer(toolbar.transform, "ToolbarSpacer");

		ScreenButtonBuilder.CreateCheckbox(
			toolbar.transform, "MINIFY", view.MinifyOnExport, view.OnMinifyChanged, width: 72f, height: 23f, fontSize: 10.5f);
		ScreenButtonBuilder.CreateCompactButton(toolbar.transform, "IMPORT", callbacks.OnImport, width: 64f, height: 23f);
		Button exportBtn = ScreenButtonBuilder.CreateCompactButton(toolbar.transform, "EXPORT", callbacks.OnExport, width: 68f, height: 23f);
		ScreenButtonBuilder.SetVariant(exportBtn, ScreenVariant.Light);
		return menuBar;
	}

	/// <summary>Builds the hidden pin legend strip.</summary>
	public static (GameObject Bar, TextMeshProUGUI Label) BuildPinLegendBar(Transform parent) {
		GameObject bar = ScreenBuilder.CreateRow(parent, "PinLegendBar", height: 18f, spacing: 4f);
		TextMeshProUGUI label = UiPrimitives.CreateLabel(bar.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		label.enableWordWrapping = false;
		label.overflowMode = TextOverflowModes.Ellipsis;
		label.raycastTarget = false;
		LayoutElement pinLe = label.gameObject.AddComponent<LayoutElement>();
		pinLe.preferredWidth = 0f;
		pinLe.flexibleWidth = 1f;
		bar.SetActive(false);
		return (bar, label);
	}

	/// <summary>Builds the footer with file name, budget, error jump button and status message.</summary>
	public static (TextMeshProUGUI ActiveFile, TextMeshProUGUI Budget, Button ErrorJump, TextMeshProUGUI StatusMsg)
		BuildStatusBar(Transform parent, ProgrammableChipEditorView view) {
		GameObject statusRow = ScreenBuilder.CreateRow(parent, "EditorStatusRow", height: 20f, spacing: 6f);
		TextMeshProUGUI activeFile = UiPrimitives.CreateLabel(statusRow.transform, "Buffer", 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		activeFile.enableWordWrapping = false;
		activeFile.overflowMode = TextOverflowModes.Ellipsis;
		activeFile.raycastTarget = false;
		LayoutElement afLe = activeFile.gameObject.AddComponent<LayoutElement>();
		afLe.minWidth = 72f;
		afLe.preferredWidth = 115f;

		TextMeshProUGUI budget = UiPrimitives.CreateLabel(statusRow.transform, "1L  0B", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		budget.enableWordWrapping = false;
		budget.overflowMode = TextOverflowModes.Ellipsis;
		budget.raycastTarget = false;
		LayoutElement budLe = budget.gameObject.AddComponent<LayoutElement>();
		budLe.minWidth = 120f;
		budLe.preferredWidth = 220f;

		Button errorJump = ScreenButtonBuilder.CreateCompactButton(
			statusRow.transform, string.Empty, view.OnErrorJumpClicked, width: 140f, height: 19f);
		ScreenButtonBuilder.SetVariant(errorJump, ScreenVariant.Danger);
		errorJump.gameObject.SetActive(false);

		TextMeshProUGUI statusMsg = UiPrimitives.CreateLabel(statusRow.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		statusMsg.alignment = TextAlignmentOptions.MidlineRight;
		statusMsg.enableWordWrapping = false;
		statusMsg.overflowMode = TextOverflowModes.Ellipsis;
		statusMsg.raycastTarget = false;
		LayoutElement msgLe = statusMsg.gameObject.AddComponent<LayoutElement>();
		msgLe.preferredWidth = 0f;
		msgLe.flexibleWidth = 1f;
		return (activeFile, budget, errorJump, statusMsg);
	}
}

/// <summary>Compiled output preview builder for <see cref="ProgrammableChipEditorView"/>.</summary>
internal static class ProgrammableChipPreviewBuilder {
	/// <summary>Builds the hidden compiled output preview page.</summary>
	public static (GameObject Root, TextMeshProUGUI Label) BuildOutputPreview(Transform parent, int fontSize) {
		GameObject root = ScreenBuilder.CreatePage(parent, "CompiledOutputView", spacing: 0f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (_, outContent, _, _) = ScreenListBuilder.Create(root.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		TextMeshProUGUI label = UiPrimitives.CreateLabel(outContent, string.Empty, fontSize, ScreenTheme.TextPrimary, FontStyles.Normal);
		label.enableWordWrapping = false;
		label.richText = true;
		label.lineSpacing = 12f;
		label.alignment = TextAlignmentOptions.TopLeft;
		label.raycastTarget = false;
		label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		root.SetActive(false);
		return (root, label);
	}

	/// <summary>Builds the line number gutter beside the code input.</summary>
	public static (TextMeshProUGUI LineNumbers, RectTransform LineNumbersRect) BuildLineGutter(Transform stageTransform, int fontSize) {
		GameObject gutter = UiPrimitives.CreateChild(
			stageTransform, "LineGutter", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(LayoutElement));
		Image gutterBg = gutter.GetComponent<Image>();
		gutterBg.color = Color.clear;
		gutterBg.raycastTarget = false;
		LayoutElement gutterLe = gutter.GetComponent<LayoutElement>();
		gutterLe.minWidth = 34f;
		gutterLe.preferredWidth = 34f;
		gutterLe.flexibleWidth = 0f;
		gutterLe.flexibleHeight = 1f;

		TextMeshProUGUI lineNumbers = UiPrimitives.CreateLabel(gutter.transform, "1", fontSize, ScreenTheme.TextMuted, FontStyles.Normal);
		lineNumbers.alignment = TextAlignmentOptions.TopRight;
		lineNumbers.enableWordWrapping = false;
		lineNumbers.richText = true;
		lineNumbers.lineSpacing = 12f;
		lineNumbers.raycastTarget = false;
		RectTransform lnRect = lineNumbers.rectTransform;
		lnRect.anchorMin = new Vector2(0f, 1f);
		lnRect.anchorMax = new Vector2(1f, 1f);
		lnRect.pivot = new Vector2(0.5f, 1f);
		lnRect.offsetMin = new Vector2(2f, -1200f);
		lnRect.offsetMax = new Vector2(-4f, -6f);
		return (lineNumbers, lnRect);
	}
}

/// <summary>Code stage and gutter builder for <see cref="ProgrammableChipEditorView"/>.</summary>
internal static class ProgrammableChipEditorBuilder {
	/// <summary>The UI elements created for the editor.</summary>
	public readonly struct BuiltEditor {
		/// <summary>Root object of the editor tab.</summary>
		public readonly GameObject Root;
		/// <summary>The menu bar.</summary>
		public readonly ScreenMenuBar MenuBar;
		/// <summary>The pin legend strip.</summary>
		public readonly GameObject PinLegendBar;
		/// <summary>Label in the pin legend strip.</summary>
		public readonly TextMeshProUGUI PinLegendLabel;
		/// <summary>Row holding the gutter and code input.</summary>
		public readonly GameObject SourceStageRow;
		/// <summary>Root of the compiled output preview.</summary>
		public readonly GameObject OutputPreviewRoot;
		/// <summary>Label in the compiled output preview.</summary>
		public readonly TextMeshProUGUI OutputPreviewLabel;
		/// <summary>Label showing line numbers.</summary>
		public readonly TextMeshProUGUI LineNumbersLabel;
		/// <summary>Rect of the line numbers label.</summary>
		public readonly RectTransform LineNumbersRect;
		/// <summary>The code input.</summary>
		public readonly ScreenInlineInput CodeInput;
		/// <summary>Label showing the active file name.</summary>
		public readonly TextMeshProUGUI ActiveFileLabel;
		/// <summary>Label showing the budget.</summary>
		public readonly TextMeshProUGUI BudgetLabel;
		/// <summary>Button that jumps to the chip error.</summary>
		public readonly Button ErrorJumpBtn;
		/// <summary>Label for temporary status messages.</summary>
		public readonly TextMeshProUGUI StatusMessageLabel;

		/// <summary>Bundles the created UI elements.</summary>
		public BuiltEditor(
			GameObject root,
			ScreenMenuBar menuBar,
			GameObject pinLegendBar,
			TextMeshProUGUI pinLegendLabel,
			GameObject sourceStageRow,
			GameObject outputPreviewRoot,
			TextMeshProUGUI outputPreviewLabel,
			TextMeshProUGUI lineNumbersLabel,
			RectTransform lineNumbersRect,
			ScreenInlineInput codeInput,
			TextMeshProUGUI activeFileLabel,
			TextMeshProUGUI budgetLabel,
			Button errorJumpBtn,
			TextMeshProUGUI statusMessageLabel
		) {
			Root = root;
			MenuBar = menuBar;
			PinLegendBar = pinLegendBar;
			PinLegendLabel = pinLegendLabel;
			SourceStageRow = sourceStageRow;
			OutputPreviewRoot = outputPreviewRoot;
			OutputPreviewLabel = outputPreviewLabel;
			LineNumbersLabel = lineNumbersLabel;
			LineNumbersRect = lineNumbersRect;
			CodeInput = codeInput;
			ActiveFileLabel = activeFileLabel;
			BudgetLabel = budgetLabel;
			ErrorJumpBtn = errorJumpBtn;
			StatusMessageLabel = statusMessageLabel;
		}
	}

	/// <summary>Builds the full editor tab and returns its elements.</summary>
	public static BuiltEditor Build(
		RectTransform contentRoot,
		int fontSize,
		ProgrammableChipEditorView view,
		EditorViewCallbacks callbacks
	) {
		GameObject root = ScreenBuilder.CreatePage(contentRoot, "EditorTab", spacing: 4f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		ScreenMenuBar menuBar = ProgrammableChipToolbarBuilder.BuildMenuToolbar(root.transform, contentRoot, view, callbacks);
		(GameObject pinLegendBar, TextMeshProUGUI pinLegendLabel) = ProgrammableChipToolbarBuilder.BuildPinLegendBar(root.transform);
		(GameObject sourceStageRow, TextMeshProUGUI lineNumbersLabel, RectTransform lineNumbersRect, ScreenInlineInput codeInput) =
			BuildCodeStage(root.transform, fontSize, view, callbacks);
		(GameObject outputPreviewRoot, TextMeshProUGUI outputPreviewLabel) = ProgrammableChipPreviewBuilder.BuildOutputPreview(root.transform, fontSize);
		(TextMeshProUGUI activeFileLabel, TextMeshProUGUI budgetLabel, Button errorJumpBtn, TextMeshProUGUI statusMessageLabel) =
			ProgrammableChipToolbarBuilder.BuildStatusBar(root.transform, view);

		return new BuiltEditor(
			root, menuBar, pinLegendBar, pinLegendLabel, sourceStageRow,
			outputPreviewRoot, outputPreviewLabel, lineNumbersLabel, lineNumbersRect,
			codeInput, activeFileLabel, budgetLabel, errorJumpBtn, statusMessageLabel);
	}

	/// <summary>Builds the gutter and syntax-highlighted code input row.</summary>
	private static (GameObject StageRow, TextMeshProUGUI LineNumbers, RectTransform LineNumbersRect, ScreenInlineInput CodeInput)
		BuildCodeStage(Transform parent, int fontSize, ProgrammableChipEditorView view, EditorViewCallbacks callbacks) {
		GameObject stageRow = UiPrimitives.CreateChild(
			parent, "CodeStage", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureHorizontalLayout(stageRow.GetComponent<HorizontalLayoutGroup>(), spacing: 4f);
		LayoutElement stageLe = stageRow.GetComponent<LayoutElement>();
		stageLe.flexibleWidth = 1f;
		stageLe.flexibleHeight = 1f;

		(TextMeshProUGUI lineNumbers, RectTransform lnRect) = ProgrammableChipPreviewBuilder.BuildLineGutter(stageRow.transform, fontSize);

		ScreenInlineInput codeInput = ScreenInputBuilder.CreateInlineInput(
			stageRow.transform,
			placeholder: "# IC10 source...",
			initialValue: string.Empty,
			onValueChanged: view.OnCodeEdited,
			onSubmitted: _ => callbacks.OnBufferCommitted(),
			height: -1f,
			fontSize: fontSize,
			unlockCursorWhenFocused: true,
			multiLine: true,
			showScrollbar: true
		);
		codeInput.MaxLength = 16384;
		codeInput.SubmitOnBlur = true;
		codeInput.RevertOnEscape = false;
		codeInput.CaptureTabKey = true;
		codeInput.UseMonospaceSpacing = true;
		codeInput.SyntaxHighlighter = Ic10SyntaxHighlighter.Highlight;
		codeInput.OnScrollChanged = view.SyncLineGutterScroll;
		codeInput.OnCaretLineChanged = _ => view.RefreshLineNumbers();
		codeInput.OnSaveShortcut = callbacks.OnQuickSave;

		return (stageRow, lineNumbers, lnRect, codeInput);
	}
}
