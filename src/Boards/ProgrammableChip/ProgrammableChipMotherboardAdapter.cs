// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.Compiler;
using DelightfulDiegetics.Compat;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Full 3D WorldSpace <see cref="ScreenStyle.Terminal"/> diegetic IC10 code editor for
/// <see cref="ProgrammableChipMotherboard"/> (<c>MotherboardProgrammableChip</c>).
/// Automatically yields to <c>StationeersIC10Editor</c> with a clean launcher screen when installed;
/// otherwise provides live syntax highlighting, <c>#include</c> preprocessing, minify-on-export,
/// session sourcemaps for chip error lines, and a directory-aware file explorer with backups.
/// </summary>
internal sealed class ProgrammableChipMotherboardAdapter : ConsoleBoardAdapter {
	private readonly ProgrammableChipMotherboard _pcmBoard;
	private readonly bool _launcherMode;

	private ProgrammableChipHeaderBar _headerBar;
	private ProgrammableChipLauncherView _launcherView;
	private ProgrammableChipEditorView _editorView;
	private ProgrammableChipFilesDialogue _filesDialog;
	private bool _showingFilesView;

	private string _currentBufferName = "Buffer";
	private string _currentScriptDirName;
	private string _savedBufferSnapshot = string.Empty;
	private string _lastBoardCode = string.Empty;

	/// <summary>Clears cached per-chip session sourcemaps and virtual folders on world teardown or shutdown.</summary>
	public static void ClearSessionState() => ProgrammableChipRuntimeHelper.ClearSessionState();

	/// <inheritdoc />
	public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	public override int LiveScreenIndex => 0;

	/// <inheritdoc />
	public override float LiveReferenceSize => 520f;

	/// <inheritdoc />
	public override bool HasConfigScreen => false;

	/// <inheritdoc />
	public override float RefreshInterval => 0.25f;

	/// <summary>Creates a UIKit live screen adapter for <paramref name="board"/>.</summary>
	public ProgrammableChipMotherboardAdapter(ProgrammableChipMotherboard board) : base(board) {
		_pcmBoard = board;
		_launcherMode = Ic10EditorCompat.IsInstalled;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_headerBar = new ProgrammableChipHeaderBar(_pcmBoard, content);

		if (_launcherMode) {
			_launcherView = new ProgrammableChipLauncherView(
				content,
				onOpenExternal: () => { if (_pcmBoard != null) _pcmBoard.OnEdit(); },
				onImport: OnImportClicked,
				onExport: OnExportClicked,
				onClear: OnClearClicked
			);
			return;
		}

		_editorView = new ProgrammableChipEditorView(_pcmBoard, content, new EditorViewCallbacks {
			OnNew = OnClearConfirmed,
			OnOpenFiles = OpenFilesView,
			OnQuickSave = OnQuickSaveClicked,
			OnImport = OnImportClicked,
			OnExport = OnExportClicked,
			OnBufferCommitted = CommitBufferToBoard,
			GetSelectedHolder = () => ProgrammableChipHolderHelper.GetSelectedCircuitHolder(_pcmBoard),
			GetSelectedChip = () => ProgrammableChipHolderHelper.GetSelectedChip(_pcmBoard),
			GetCachedScripts = () => _filesDialog.EnsureScriptCacheLoaded(),
			GetBufferName = () => _currentBufferName
		});

		_filesDialog = new ProgrammableChipFilesDialogue(content, new FilesDialogueCallbacks {
			GetBufferCode = () => _editorView.BufferValue,
			GetBufferName = () => _currentBufferName,
			GetScriptDirName = () => _currentScriptDirName,
			OnScriptOpened = OnScriptOpenedFromDialog,
			OnScriptSaved = OnScriptSavedFromDialog,
			OnActiveScriptRenamed = OnActiveScriptRenamed,
			OnActiveScriptDeleted = OnActiveScriptDeleted,
			OnClosed = CloseFilesView
		});
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_pcmBoard == null) {
			return;
		}

		_headerBar?.Refresh(GetCustomConsoleTitle() ?? "CODE EDITOR");

		string boardCode = _pcmBoard.GetSourceCode().ToString() ?? string.Empty;
		if (_launcherMode) {
			_launcherView?.Refresh(boardCode);
			return;
		}

		if (_showingFilesView) {
			_filesDialog?.Refresh();
			return;
		}

		PullExternalBoardCodeIfUnfocused(boardCode);
		_editorView?.RefreshLive(_currentBufferName, _currentScriptDirName, _savedBufferSnapshot);
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		if (_editorView != null && _editorView.IsCodeFocused) {
			CommitBufferToBoard();
		}
		_editorView?.CloseMenuAndBlur();
		_filesDialog?.BlurInputs();
		_headerBar?.HideDropdown();
	}

	private void PullExternalBoardCodeIfUnfocused(string boardCode) {
		if (_editorView != null && !_editorView.IsCodeFocused && boardCode != _lastBoardCode) {
			_lastBoardCode = boardCode;
			_editorView.SetBufferCode(boardCode);
		}
	}

	private void CommitBufferToBoard() {
		if (_editorView == null || _pcmBoard == null) {
			return;
		}
		string current = _editorView.BufferValue;
		if (current == _lastBoardCode) {
			return;
		}
		_lastBoardCode = current;
		_pcmBoard.SetSourceCode(current);
		_pcmBoard.SendUpdate();
	}

	private void OnQuickSaveClicked() {
		CommitBufferToBoard();
		if (string.IsNullOrEmpty(_currentScriptDirName)) {
			OpenFilesView(Ic10FileDialogueMode.SaveAs);
			return;
		}

		string code = _editorView.BufferValue;
		if (!ProgrammableChipHolderHelper.TryQuickSave(
			_filesDialog.EnsureScriptCacheLoaded(), _currentScriptDirName, code, out bool missing, out string message)) {
			if (missing) {
				_currentScriptDirName = null;
				OpenFilesView(Ic10FileDialogueMode.SaveAs);
			} else {
				_editorView.SetStatusMessage(message, 4f);
			}
			return;
		}

		_savedBufferSnapshot = code;
		_editorView.SetStatusMessage(message, 2.5f);
	}

	private void OpenFilesView(Ic10FileDialogueMode mode) {
		CommitBufferToBoard();
		_editorView?.CloseMenuAndBlur();
		_showingFilesView = true;
		_editorView?.SetActive(false);
		_filesDialog?.SetActive(true);
		_filesDialog?.EnterMode(mode);
	}

	private void CloseFilesView() {
		_filesDialog?.BlurInputs();
		_showingFilesView = false;
		_filesDialog?.SetActive(false);
		_editorView?.SetActive(true);
		_editorView?.InvalidateBudget();
		_editorView?.RefreshLineNumbers();
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	private void OnScriptOpenedFromDialog(string code, string fullTitle, string dirName, bool fromBackup) {
		string raw = code ?? string.Empty;
		_currentBufferName = fullTitle;
		_currentScriptDirName = dirName;
		bool truncated = _editorView != null && _editorView.SetBufferCode(raw);
		string loaded = _editorView != null ? _editorView.BufferValue : raw;
		_savedBufferSnapshot = truncated ? raw : loaded;
		_lastBoardCode = loaded;
		if (_pcmBoard != null) {
			_pcmBoard.SetSourceCode(loaded);
			_pcmBoard.SendUpdate();
		}
		string status = fromBackup ? $"Restored {fullTitle}" : $"Opened {fullTitle}";
		if (truncated) {
			status += " (truncated at 128 KB)";
		}
		_editorView?.SetStatusMessage(status, truncated ? 5f : 3f);
		CloseFilesView();
	}

	private void OnScriptSavedFromDialog(string fullTitle, string savedDirName, string code, string leafName) {
		_currentBufferName = fullTitle;
		_currentScriptDirName = savedDirName;
		_savedBufferSnapshot = code;
		_editorView?.SetStatusMessage($"Saved {leafName}", 2.5f);
		CloseFilesView();
	}

	private void OnActiveScriptRenamed(string oldDirName, string newTitle) {
		if (string.Equals(_currentScriptDirName, oldDirName, StringComparison.OrdinalIgnoreCase)) {
			_currentBufferName = newTitle;
		}
	}

	private void OnActiveScriptDeleted(string dirName) {
		if (string.Equals(_currentScriptDirName, dirName, StringComparison.OrdinalIgnoreCase)) {
			_currentScriptDirName = null;
		}
	}

	private void OnImportClicked() {
		if (_pcmBoard == null) {
			return;
		}
		ICircuitHolder holder = ProgrammableChipHolderHelper.GetSelectedCircuitHolder(_pcmBoard);
		if (holder == null) {
			_editorView?.SetStatusMessage("No target IC chip", 3f);
			return;
		}
		string imported = holder.GetSourceCode() ?? string.Empty;
		_currentBufferName = "Buffer";
		_launcherView?.Refresh(imported);
		_editorView?.SetBufferCode(imported);
		string loaded = _editorView != null ? _editorView.BufferValue : imported;
		_pcmBoard.SetSourceCode(loaded);
		_pcmBoard.SendUpdate();
		_lastBoardCode = loaded;
		_editorView?.SetStatusMessage("Imported from chip", 2.5f);
		_editorView?.RefreshLive(_currentBufferName, _currentScriptDirName, _savedBufferSnapshot);
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	private void OnExportClicked() {
		if (_pcmBoard == null) {
			return;
		}
		if (_launcherMode) {
			if (ProgrammableChipHolderHelper.GetSelectedCircuitHolder(_pcmBoard) != null) {
				_pcmBoard.Export();
			}
			return;
		}

		CommitBufferToBoard();
		ICircuitHolder holder = ProgrammableChipHolderHelper.GetSelectedCircuitHolder(_pcmBoard);
		if (holder == null) {
			_editorView?.SetStatusMessage("No target IC chip", 3f);
			return;
		}

		string toast = ProgrammableChipRuntimeHelper.ExportToHolder(
			holder,
			ProgrammableChipHolderHelper.GetSelectedChip(_pcmBoard),
			_editorView.BufferValue,
			_currentBufferName,
			_editorView.MinifyOnExport,
			_filesDialog.EnsureScriptCacheLoaded(),
			out Ic10SourceMap map
		);
		if (map != null) {
			_editorView.SetLastCompiledMap(map);
		}
		_editorView.SetStatusMessage(toast, 3.5f);
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	private void OnClearConfirmed() {
		if (_editorView == null || string.IsNullOrEmpty(_editorView.BufferValue)) {
			OnClearClicked();
			return;
		}
		_editorView.ShowClearConfirm(OnClearClicked);
	}

	private void OnClearClicked() {
		_currentBufferName = "Buffer";
		_currentScriptDirName = null;
		_savedBufferSnapshot = string.Empty;
		_lastBoardCode = string.Empty;
		_editorView?.SetBufferCode(string.Empty);
		if (_pcmBoard != null) {
			_pcmBoard.SetSourceCode(string.Empty);
			_pcmBoard.SendUpdate();
		}
		_editorView?.SetStatusMessage("Cleared", 2f);
	}
}

/// <summary>
/// Header title and connected circuit-holder dropdown selector for <see cref="ProgrammableChipMotherboardAdapter"/>.
/// </summary>
internal sealed class ProgrammableChipHeaderBar {
	private readonly ProgrammableChipMotherboard _pcmBoard;
	private readonly StringBuilder _sigBuilder = new(256);
	private readonly TextMeshProUGUI _titleLabel;
	private readonly TMP_Dropdown _chipDropdown;
	private string _lastHoldersSig = string.Empty;

	/// <summary>Builds the header bar and chip selector dropdown inside <paramref name="content"/>.</summary>
	public ProgrammableChipHeaderBar(ProgrammableChipMotherboard board, RectTransform content) {
		_pcmBoard = board;
		var (headerRow, titleLbl) = ScreenBuilder.CreateHeader(content, "CODE EDITOR");
		_titleLabel = titleLbl;

		_chipDropdown = ScreenInputBuilder.CreateDropdown(
			headerRow.transform, Array.Empty<string>(), OnChipDropdownChanged, height: 26f, fontSize: 11.5f);
		LayoutElement ddLe = _chipDropdown.GetComponent<LayoutElement>();
		ddLe.minWidth = 120f;
		ddLe.preferredWidth = 165f;
		ddLe.flexibleWidth = 0f;
	}

	/// <summary>Hides the dropdown list if currently expanded.</summary>
	public void HideDropdown() {
		if (_chipDropdown != null && _chipDropdown.IsExpanded) {
			_chipDropdown.Hide();
		}
	}

	/// <summary>Updates the console title and synchronises connected circuit-holder options.</summary>
	public void Refresh(string title) {
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}
		if (_chipDropdown == null || _chipDropdown.IsExpanded) {
			return;
		}

		List<ICircuitHolder> holders = _pcmBoard._circuitHolders;
		int count = holders != null ? holders.Count : 0;
		int selIdx = Mathf.Clamp(_pcmBoard._dropdown != null ? _pcmBoard._dropdown.SelectedIndex : 0, 0, Math.Max(0, count - 1));

		string sig = ProgrammableChipHolderHelper.BuildHoldersSignature(_sigBuilder, holders, selIdx);
		if (sig == _lastHoldersSig) {
			return;
		}
		_lastHoldersSig = sig;

		RebuildDropdownOptions(holders, count, selIdx);
	}

	private void RebuildDropdownOptions(List<ICircuitHolder> holders, int count, int selIdx) {
		List<TMP_Dropdown.OptionData> opts = new(count);
		for (int i = 0; i < count; i++) {
			opts.Add(new TMP_Dropdown.OptionData(ProgrammableChipHolderHelper.FormatHolderOption(holders[i], i)));
		}
		_chipDropdown.options = opts;
		_chipDropdown.SetValueWithoutNotify(selIdx);
		_chipDropdown.RefreshShownValue();
		_chipDropdown.interactable = count > 0;
		if (count == 0 && _chipDropdown.captionText != null) {
			_chipDropdown.captionText.text = "No IC chips";
		}
	}

	private void OnChipDropdownChanged(int index) {
		if (_pcmBoard._dropdown != null && _pcmBoard._circuitHolders != null && index >= 0 && index < _pcmBoard._circuitHolders.Count) {
			_pcmBoard._dropdown.SelectedIndex = index;
		}
		_lastHoldersSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}
}

/// <summary>
/// Read-only preview and launcher bar shown when <c>StationeersIC10Editor</c> is installed.
/// </summary>
internal sealed class ProgrammableChipLauncherView {
	private readonly TextMeshProUGUI _previewCodeLabel;
	private readonly TextMeshProUGUI _budgetLabel;
	private string _lastCode;

	/// <summary>Builds the launcher toolbar, syntax-highlighted preview, and budget footer.</summary>
	public ProgrammableChipLauncherView(
		RectTransform parent,
		Action onOpenExternal,
		Action onImport,
		Action onExport,
		Action onClear
	) {
		GameObject bar = ScreenBuilder.CreateRow(parent, "LauncherBar", height: 28f, spacing: 4f);
		Button openBtn = ScreenButtonBuilder.CreateCompactButton(bar.transform, "OPEN IC10 EDITOR", onOpenExternal, width: 144f, height: 26f);
		ScreenButtonBuilder.SetVariant(openBtn, ScreenVariant.Light);
		ScreenButtonBuilder.CreateCompactButton(bar.transform, "IMPORT", onImport, width: 66f, height: 26f);
		ScreenButtonBuilder.CreateCompactButton(bar.transform, "EXPORT", onExport, width: 66f, height: 26f);
		ScreenButtonBuilder.CreateCompactButton(bar.transform, "CLEAR", onClear, width: 58f, height: 26f);

		var (_, previewContent, _, _) = ScreenListBuilder.Create(parent, height: -1f, showFrame: true, autoHideStepButtons: true);
		_previewCodeLabel = UiPrimitives.CreateLabel(previewContent, string.Empty, 11.5f, ScreenTheme.TextPrimary, FontStyles.Normal);
		_previewCodeLabel.enableWordWrapping = false;
		_previewCodeLabel.richText = true;
		_previewCodeLabel.alignment = TextAlignmentOptions.TopLeft;
		_previewCodeLabel.raycastTarget = false;
		_previewCodeLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_budgetLabel = UiPrimitives.CreateLabel(parent, "0L  0B", 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		_budgetLabel.raycastTarget = false;
		LayoutElement bLe = _budgetLabel.gameObject.AddComponent<LayoutElement>();
		bLe.preferredHeight = 18f;
		bLe.flexibleWidth = 1f;
	}

	/// <summary>Updates the syntax-highlighted code preview and line/byte counter when code changes.</summary>
	public void Refresh(string code) {
		if (code == _lastCode) {
			return;
		}
		_lastCode = code;
		if (_previewCodeLabel != null) {
			_previewCodeLabel.text = string.IsNullOrEmpty(code)
				? "<color=#7D9482># Empty script</color>"
				: Ic10SyntaxHighlighter.Highlight(code, allowLongStrings: Vt10Compat.IsInstalled);
		}
		if (_budgetLabel != null) {
			int lines = Ic10SyntaxHighlighter.CountLines(code);
			int bytes = Encoding.UTF8.GetByteCount(code);
			_budgetLabel.text = $"{lines}L  {bytes}B";
		}
	}
}
