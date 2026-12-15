// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using DelightfulDiegetics.Boards.Ic10;
using DelightfulDiegetics.Compat;
using Stationeers.ModKit;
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
internal sealed partial class ProgrammableChipMotherboardAdapter : ConsoleBoardAdapter {
	private static readonly Dictionary<long, Ic10SourceMap> SessionSourceMaps = new();

	private readonly ProgrammableChipMotherboard _pcmBoard;
	private readonly StringBuilder _sigBuilder = new(256);

	private bool _launcherMode;
	private TextMeshProUGUI _titleLabel;
	private TMP_Dropdown _chipDropdown;
	private RectTransform _screenContentRoot;
	private ScreenMenuBar _menuBar;
	private bool _showingFilesView;

	// Editor / Files views
	private GameObject _editorTabRoot;
	private GameObject _filesTabRoot;

	private Toggle _minifyCheckbox;
	private bool _minifyOnExport;
	private bool _previewCompiledOutput;
	private bool _showPinLegend;
	private string _currentBufferName = "Buffer";
	private string _currentScriptDirName;
	private string _savedBufferSnapshot = string.Empty;

	// Standalone editor widgets
	private TextMeshProUGUI _activeFileLabel;
	private GameObject _pinLegendBar;
	private TextMeshProUGUI _pinLegendLabel;
	private GameObject _sourceStageRow;
	private GameObject _outputPreviewRoot;
	private TextMeshProUGUI _outputPreviewLabel;
	private TextMeshProUGUI _lineNumbersLabel;
	private RectTransform _lineNumbersRect;
	private ScreenInlineInput _codeInput;
	private TextMeshProUGUI _budgetLabel;
	private Button _errorJumpBtn;
	private TextMeshProUGUI _statusMessageLabel;

	// Launcher preview widget (when StationeersIC10Editor is installed)
	private TextMeshProUGUI _previewCodeLabel;

	private string _lastHoldersSig = string.Empty;
	private string _lastBoardCode = string.Empty;
	private string _lastBudgetSig = string.Empty;
	private string _statusMessage = string.Empty;
	private float _statusMessageExpireTime;
	private Ic10SourceMap _lastCompiledMap;
	private Ic10SourceLocation? _lastErrorLocation;
	private int _lastRawErrorLine = -1;
	private int _highlightedErrorLine = -1;

	/// <summary>Clears cached per-chip session sourcemaps and virtual folders on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		SessionSourceMaps.Clear();
		Ic10ScriptLibrary.ClearSessionFolders();
	}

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
		var (headerRow, titleLbl) = ScreenBuilder.CreateHeader(content, "IC10");
		_titleLabel = titleLbl;

		_chipDropdown = ScreenInputBuilder.CreateDropdown(
			headerRow.transform,
			Array.Empty<string>(),
			OnChipDropdownChanged,
			height: 26f,
			fontSize: 11.5f
		);
		LayoutElement ddLe = _chipDropdown.GetComponent<LayoutElement>();
		ddLe.minWidth = 120f;
		ddLe.preferredWidth = 165f;
		ddLe.flexibleWidth = 0f;

		if (_launcherMode) {
			BuildLauncherView(content);
			return;
		}

		_screenContentRoot = content;
		BuildEditorTab(content);
		BuildFilesTab(content);
		_filesTabRoot.SetActive(false);
	}

	/// <summary>Builds the compact read-only launcher view used when a third-party IC10 editor mod is active.</summary>
	private void BuildLauncherView(RectTransform parent) {
		GameObject bar = ScreenBuilder.CreateRow(parent, "LauncherBar", height: 28f, spacing: 4f);
		Button openBtn = ScreenButtonBuilder.CreateCompactButton(
			bar.transform, "OPEN IC10 EDITOR", OnOpenExternalEditorClicked, width: 144f, height: 26f);
		ScreenButtonBuilder.SetVariant(openBtn, ScreenVariant.Light);
		ScreenButtonBuilder.CreateCompactButton(bar.transform, "IMPORT", OnImportClicked, width: 66f, height: 26f);
		ScreenButtonBuilder.CreateCompactButton(bar.transform, "EXPORT", OnExportClicked, width: 66f, height: 26f);
		ScreenButtonBuilder.CreateCompactButton(bar.transform, "CLEAR", OnClearClicked, width: 58f, height: 26f);

		var (_, previewContent, _, _) = ScreenListBuilder.Create(
			parent, height: -1f, showFrame: true, autoHideStepButtons: true);
		_previewCodeLabel = UiPrimitives.CreateLabel(
			previewContent, string.Empty, 11.5f, ScreenTheme.TextPrimary, FontStyles.Normal);
		_previewCodeLabel.enableWordWrapping = false;
		_previewCodeLabel.richText = true;
		_previewCodeLabel.alignment = TextAlignmentOptions.TopLeft;
		_previewCodeLabel.raycastTarget = false;
		_previewCodeLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_budgetLabel = UiPrimitives.CreateLabel(
			parent, "0L  0B", 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		_budgetLabel.raycastTarget = false;
		LayoutElement bLe = _budgetLabel.gameObject.AddComponent<LayoutElement>();
		bLe.preferredHeight = 18f;
		bLe.flexibleWidth = 1f;
	}

	/// <summary>Builds the in-world IC10 editor with a File/Edit/View menu bar, chip controls, code stage, compiled preview, and clean footer.</summary>
	private void BuildEditorTab(RectTransform parent) {
		_editorTabRoot = ScreenBuilder.CreatePage(parent, "EditorTab", spacing: 4f);
		_editorTabRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		int fontSize = DiegeticsConfig.GetIc10EditorFontSize();

		// Classic workstation menu bar (left) + primary chip controls (right)
		GameObject toolbar = ScreenBuilder.CreateRow(_editorTabRoot.transform, "EditorMenuBar", height: 24f, spacing: 4f);
		_menuBar = ScreenMenuBar.Create(toolbar.transform, _screenContentRoot);

		_menuBar.AddMenu("File", new[] {
			ScreenMenuItem.Command("New", OnClearConfirmed),
			ScreenMenuItem.Command("Open...", () => OpenFilesView(FileDialogMode.Open)),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Save", OnQuickSaveClicked, shortcut: "Ctrl+S"),
			ScreenMenuItem.Command("Save As...", () => OpenFilesView(FileDialogMode.SaveAs)),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Backups...", () => OpenFilesView(FileDialogMode.Backups))
		}, width: 46f, height: 23f);

		_menuBar.AddMenu("Edit", new[] {
			ScreenMenuItem.Command("Undo", () => _codeInput?.Undo(), shortcut: "Ctrl+Z", isEnabled: () => _codeInput != null && _codeInput.CanUndo),
			ScreenMenuItem.Command("Redo", () => _codeInput?.Redo(), shortcut: "Ctrl+Y", isEnabled: () => _codeInput != null && _codeInput.CanRedo),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Copy", OnCopyClicked, shortcut: "Ctrl+C"),
			ScreenMenuItem.Command("Paste", OnPasteClicked, shortcut: "Ctrl+V"),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Toggle Comment", () => _codeInput?.ToggleComments(), shortcut: "Ctrl+/"),
			ScreenMenuItem.Command("Go to Line...", OnPromptGoToLine)
		}, width: 46f, height: 23f);

		_menuBar.AddMenu("View", new[] {
			ScreenMenuItem.Command("Compiled Output", OnToggleViewModeClicked, isChecked: () => _previewCompiledOutput),
			ScreenMenuItem.Command("IC Housing Pins", OnTogglePinLegendClicked, isEnabled: () => GetSelectedCircuitHolder() is CircuitHousing, isChecked: () => _showPinLegend),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Text Larger", () => AdjustEditorFontSize(1)),
			ScreenMenuItem.Command("Text Smaller", () => AdjustEditorFontSize(-1)),
			ScreenMenuItem.Command("Reset Text Size", () => SetEditorFontSize(14))
		}, width: 50f, height: 23f);

		UiPrimitives.AddFlexSpacer(toolbar.transform, "ToolbarSpacer");

		_minifyCheckbox = ScreenButtonBuilder.CreateCheckbox(
			toolbar.transform, "MINIFY", _minifyOnExport, OnMinifyChanged, width: 72f, height: 23f, fontSize: 10.5f);
		ScreenButtonBuilder.CreateCompactButton(toolbar.transform, "IMPORT", OnImportClicked, width: 64f, height: 23f);
		Button exportBtn = ScreenButtonBuilder.CreateCompactButton(toolbar.transform, "EXPORT", OnExportClicked, width: 68f, height: 23f);
		ScreenButtonBuilder.SetVariant(exportBtn, ScreenVariant.Light);

		// Collapsible d0..d5 IC Housing pin legend strip
		_pinLegendBar = ScreenBuilder.CreateRow(_editorTabRoot.transform, "PinLegendBar", height: 18f, spacing: 4f);
		_pinLegendLabel = UiPrimitives.CreateLabel(
			_pinLegendBar.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		_pinLegendLabel.enableWordWrapping = false;
		_pinLegendLabel.overflowMode = TextOverflowModes.Ellipsis;
		_pinLegendLabel.raycastTarget = false;
		LayoutElement pinLe = _pinLegendLabel.gameObject.AddComponent<LayoutElement>();
		pinLe.preferredWidth = 0f;
		pinLe.flexibleWidth = 1f;
		_pinLegendBar.SetActive(false);

		// Code stage: left line-number gutter + right syntax-highlighted inline editor
		GameObject stageRow = UiPrimitives.CreateChild(
			_editorTabRoot.transform, "CodeStage", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureHorizontalLayout(stageRow.GetComponent<HorizontalLayoutGroup>(), spacing: 4f);
		LayoutElement stageLe = stageRow.GetComponent<LayoutElement>();
		stageLe.flexibleWidth = 1f;
		stageLe.flexibleHeight = 1f;
		_sourceStageRow = stageRow;

		// Line number gutter (transparent so it matches the terminal UI background)
		GameObject gutter = UiPrimitives.CreateChild(
			stageRow.transform, "LineGutter", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(LayoutElement));
		Image gutterBg = gutter.GetComponent<Image>();
		gutterBg.color = Color.clear;
		gutterBg.raycastTarget = false;
		LayoutElement gutterLe = gutter.GetComponent<LayoutElement>();
		gutterLe.minWidth = 34f;
		gutterLe.preferredWidth = 34f;
		gutterLe.flexibleWidth = 0f;
		gutterLe.flexibleHeight = 1f;

		_lineNumbersLabel = UiPrimitives.CreateLabel(
			gutter.transform, "1", fontSize, ScreenTheme.TextMuted, FontStyles.Normal);
		_lineNumbersLabel.alignment = TextAlignmentOptions.TopRight;
		_lineNumbersLabel.enableWordWrapping = false;
		_lineNumbersLabel.richText = true;
		_lineNumbersLabel.lineSpacing = 12f;
		_lineNumbersLabel.raycastTarget = false;
		_lineNumbersRect = _lineNumbersLabel.rectTransform;
		_lineNumbersRect.anchorMin = new Vector2(0f, 1f);
		_lineNumbersRect.anchorMax = new Vector2(1f, 1f);
		_lineNumbersRect.pivot = new Vector2(0.5f, 1f);
		_lineNumbersRect.offsetMin = new Vector2(2f, -1200f);
		_lineNumbersRect.offsetMax = new Vector2(-4f, -6f);

		// Inline multi-line code input with free cursor on stationary Computers, scrollbar, and code shortcuts
		_codeInput = ScreenInputBuilder.CreateInlineInput(
			stageRow.transform,
			placeholder: "# IC10 source...",
			initialValue: string.Empty,
			onValueChanged: OnCodeEdited,
			onSubmitted: _ => CommitBufferToBoard(),
			height: -1f,
			fontSize: fontSize,
			unlockCursorWhenFocused: true,
			multiLine: true,
			showScrollbar: true
		);
		_codeInput.MaxLength = 16384;
		_codeInput.SubmitOnBlur = true;
		_codeInput.RevertOnEscape = false;
		_codeInput.CaptureTabKey = true;
		_codeInput.UseMonospaceSpacing = true;
		_codeInput.SyntaxHighlighter = Ic10SyntaxHighlighter.Highlight;
		_codeInput.OnScrollChanged = SyncLineGutterScroll;
		_codeInput.OnCaretLineChanged = OnCaretLineChanged;
		_codeInput.OnSaveShortcut = OnQuickSaveClicked;

		// Read-only compiled output preview panel (toggled via OUT button without touching source)
		_outputPreviewRoot = ScreenBuilder.CreatePage(_editorTabRoot.transform, "CompiledOutputView", spacing: 0f);
		_outputPreviewRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;
		var (_, outContent, _, _) = ScreenListBuilder.Create(
			_outputPreviewRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_outputPreviewLabel = UiPrimitives.CreateLabel(
			outContent, string.Empty, fontSize, ScreenTheme.TextPrimary, FontStyles.Normal);
		_outputPreviewLabel.enableWordWrapping = false;
		_outputPreviewLabel.richText = true;
		_outputPreviewLabel.lineSpacing = 12f;
		_outputPreviewLabel.alignment = TextAlignmentOptions.TopLeft;
		_outputPreviewLabel.raycastTarget = false;
		_outputPreviewLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		_outputPreviewRoot.SetActive(false);

		// Status bar: active file + budget + chip error jump + transient toast
		GameObject statusRow = ScreenBuilder.CreateRow(_editorTabRoot.transform, "EditorStatusRow", height: 20f, spacing: 6f);
		_activeFileLabel = UiPrimitives.CreateLabel(
			statusRow.transform, "Buffer", 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_activeFileLabel.enableWordWrapping = false;
		_activeFileLabel.overflowMode = TextOverflowModes.Ellipsis;
		_activeFileLabel.raycastTarget = false;
		LayoutElement afLe = _activeFileLabel.gameObject.AddComponent<LayoutElement>();
		afLe.minWidth = 72f;
		afLe.preferredWidth = 115f;

		_budgetLabel = UiPrimitives.CreateLabel(
			statusRow.transform, "1L  0B", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		_budgetLabel.enableWordWrapping = false;
		_budgetLabel.overflowMode = TextOverflowModes.Ellipsis;
		_budgetLabel.raycastTarget = false;
		LayoutElement budLe = _budgetLabel.gameObject.AddComponent<LayoutElement>();
		budLe.minWidth = 120f;
		budLe.preferredWidth = 220f;

		_errorJumpBtn = ScreenButtonBuilder.CreateCompactButton(
			statusRow.transform, string.Empty, OnErrorJumpClicked, width: 140f, height: 19f);
		ScreenButtonBuilder.SetVariant(_errorJumpBtn, ScreenVariant.Danger);
		_errorJumpBtn.gameObject.SetActive(false);

		_statusMessageLabel = UiPrimitives.CreateLabel(
			statusRow.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		_statusMessageLabel.alignment = TextAlignmentOptions.MidlineRight;
		_statusMessageLabel.enableWordWrapping = false;
		_statusMessageLabel.overflowMode = TextOverflowModes.Ellipsis;
		_statusMessageLabel.raycastTarget = false;
		LayoutElement msgLe = _statusMessageLabel.gameObject.AddComponent<LayoutElement>();
		msgLe.preferredWidth = 0f;
		msgLe.flexibleWidth = 1f;
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_pcmBoard == null) return;

		string title = GetCustomConsoleTitle() ?? "IC10";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		RefreshChipSelector();

		string boardCode = _pcmBoard.GetSourceCode().ToString() ?? string.Empty;
		if (_launcherMode) {
			RefreshLauncherPreview(boardCode);
			return;
		}

		if (_showingFilesView) {
			RefreshFilesTab();
			return;
		}

		// Pull external changes (e.g. Import or multiplayer update) when user is not actively typing
		if (_codeInput != null && !_codeInput.IsFocused && boardCode != _lastBoardCode) {
			_lastBoardCode = boardCode;
			_codeInput.SetValue(boardCode, notify: false);
			RefreshLineNumbers();
			_lastBudgetSig = string.Empty;
		}

		RefreshEditorBudgetAndErrors();
		RefreshActiveFileHeader();
		RefreshPinLegend();
		RefreshStatusToast();
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_menuBar?.CloseMenu();
		if (_codeInput != null && _codeInput.IsFocused) {
			CommitBufferToBoard();
			_codeInput.Blur();
		}
		BlurFilesTabInputs();
		if (_chipDropdown != null && _chipDropdown.IsExpanded) {
			_chipDropdown.Hide();
		}
	}

	/// <summary>Updates the launcher-mode syntax-highlighted preview and line/byte budget readout.</summary>
	private void RefreshLauncherPreview(string code) {
		if (code != _lastBoardCode) {
			_lastBoardCode = code;
			if (_previewCodeLabel != null) {
				_previewCodeLabel.text = string.IsNullOrEmpty(code)
					? "<color=#7D9482># Empty script</color>"
					: Ic10SyntaxHighlighter.Highlight(code);
			}
			if (_budgetLabel != null) {
				int lines = Ic10SyntaxHighlighter.CountLines(code);
				int bytes = Encoding.UTF8.GetByteCount(code);
				_budgetLabel.text = $"{lines}L  {bytes}B";
			}
		}
	}

	/// <summary>Synchronises the target IC chip dropdown with connected circuit holders on the data network.</summary>
	private void RefreshChipSelector() {
		if (_chipDropdown == null || _chipDropdown.IsExpanded) return;

		List<ICircuitHolder> holders = _pcmBoard._circuitHolders;
		int count = holders != null ? holders.Count : 0;
		int selIdx = _pcmBoard._dropdown != null ? _pcmBoard._dropdown.SelectedIndex : 0;
		selIdx = Mathf.Clamp(selIdx, 0, Math.Max(0, count - 1));

		_sigBuilder.Clear();
		_sigBuilder.Append(selIdx).Append('|');
		for (int i = 0; i < count; i++) {
			Thing t = holders[i] as Thing;
			bool hasChip = CircuitHolderHelper.GetChip(holders[i]) != null;
			_sigBuilder.Append(t != null ? t.ReferenceId : -1L)
				.Append(':').Append(t != null ? t.DisplayName : string.Empty)
				.Append(':').Append(hasChip ? '1' : '0').Append(',');
		}

		string sig = _sigBuilder.ToString();
		if (sig == _lastHoldersSig) return;
		_lastHoldersSig = sig;

		List<TMP_Dropdown.OptionData> opts = new(count);
		for (int i = 0; i < count; i++) {
			string name = holders[i] is Thing t ? t.DisplayName : $"Chip {i + 1}";
			string tag = CircuitHolderHelper.GetChip(holders[i]) != null ? "" : " [Empty]";
			opts.Add(new TMP_Dropdown.OptionData(name + tag));
		}
		_chipDropdown.options = opts;
		_chipDropdown.SetValueWithoutNotify(selIdx);
		_chipDropdown.RefreshShownValue();
		_chipDropdown.interactable = count > 0;
		if (count == 0 && _chipDropdown.captionText != null) {
			_chipDropdown.captionText.text = "No IC chips";
		}
	}

	/// <summary>Updates the underlying board's selected circuit holder index when the user picks a chip.</summary>
	private void OnChipDropdownChanged(int index) {
		if (_pcmBoard._dropdown != null && _pcmBoard._circuitHolders != null && index >= 0 && index < _pcmBoard._circuitHolders.Count) {
			_pcmBoard._dropdown.SelectedIndex = index;
		}
		_lastHoldersSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	/// <summary>Refreshes line numbers and invalidates the compiled budget cache on buffer edits.</summary>
	private void OnCodeEdited(string value) {
		RefreshLineNumbers();
		_lastBudgetSig = string.Empty;
	}

	/// <summary>Writes the local editor buffer back to the motherboard and broadcasts a network update.</summary>
	private void CommitBufferToBoard() {
		if (_codeInput == null || _pcmBoard == null) return;
		string current = _codeInput.Value ?? string.Empty;
		if (current == _lastBoardCode) return;
		_lastBoardCode = current;
		_pcmBoard.SetSourceCode(current);
		_pcmBoard.SendUpdate();
	}

	/// <summary>Highlights the active line number in the gutter whenever the caret changes lines.</summary>
	private void OnCaretLineChanged(int zeroBasedLine) {
		RefreshLineNumbers();
	}

	/// <summary>Rebuilds the line-number gutter text and resizes its content height to match the editor.</summary>
	private void RefreshLineNumbers() {
		if (_lineNumbersLabel == null || _codeInput == null) return;
		_lineNumbersLabel.text = Ic10SyntaxHighlighter.BuildLineNumbers(
			_codeInput.Value, _highlightedErrorLine, _codeInput.CurrentLineIndex);
		if (_lineNumbersRect != null) {
			float height = Mathf.Max(200f, _lineNumbersLabel.preferredHeight + 16f);
			_lineNumbersRect.sizeDelta = new Vector2(_lineNumbersRect.sizeDelta.x, height);
		}
		SyncLineGutterScroll(_codeInput.ScrollOffsetY);
	}

	/// <summary>Aligns the line-number gutter vertical offset with the code editor scroll position.</summary>
	private void SyncLineGutterScroll(float scrollY) {
		if (_lineNumbersRect == null) return;
		_lineNumbersRect.anchoredPosition = new Vector2(_lineNumbersRect.anchoredPosition.x, scrollY - 6f);
	}

	/// <summary>Recompiles the buffer in fast preview mode to update line/byte budget and chip error indicators.</summary>
	private void RefreshEditorBudgetAndErrors() {
		if (_codeInput == null || _budgetLabel == null) return;
		string src = _codeInput.Value ?? string.Empty;
		ProgrammableChip selectedChip = GetSelectedChip();
		int chipHash = selectedChip != null ? selectedChip.PrefabHash : 0;
		string sig = $"{src.Length}:{src.GetHashCode()}:{(_minifyOnExport ? 1 : 0)}:{chipHash}";
		if (sig != _lastBudgetSig) {
			_lastBudgetSig = sig;
			Ic10CompileResult compiled = CompileCurrentBuffer(src, aggressive: false);
			Ic10ChipLimitsApi.GetChipLimits(selectedChip, out int maxLines, out int maxBytes, out int maxStack, out int maxOps);

			if (!compiled.Success) {
				_budgetLabel.text = "COMPILE ERR";
				_budgetLabel.color = ScreenTheme.VariantDanger;
				SetStatusMessage(compiled.ErrorMessage, 4f);
			} else {
				_lastCompiledMap = compiled.SourceMap;
				if (!Ic10SyntaxHighlighter.ValidateSyntax(src, out int synErrLine, out string synErrMsg, maxStack)) {
					if (_highlightedErrorLine != synErrLine) {
						_highlightedErrorLine = synErrLine;
						RefreshLineNumbers();
					}
					SetStatusMessage(synErrMsg, 3f);
				}
				int rawLines = Ic10SyntaxHighlighter.CountLines(src);
				string delta = _minifyOnExport && compiled.LineCount != rawLines
					? $"MIN {rawLines}->{compiled.LineCount}/{maxLines}L"
					: $"{compiled.LineCount}/{maxLines}L";
				bool opsOver = compiled.EstimatedMaxOpsPerTick > maxOps;
				string opsWarn = opsOver ? $"  !{compiled.EstimatedMaxOpsPerTick}/{maxOps}op" : string.Empty;
				_budgetLabel.text = $"{delta}  {compiled.ByteCount}/{maxBytes}B{opsWarn}";
				bool over = compiled.LineCount > maxLines || compiled.ByteCount > maxBytes;
				_budgetLabel.color = over
					? ScreenTheme.VariantDanger
					: (opsOver ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted);
			}
			if (_previewCompiledOutput) {
				RefreshCompiledOutputPreview();
			}
		}

		RefreshChipErrorIndicator();
	}

	/// <summary>Polls the selected chip for compile or runtime errors and maps the raw line back via source maps.</summary>
	private void RefreshChipErrorIndicator() {
		if (_errorJumpBtn == null) return;
		ProgrammableChip chip = GetSelectedChip();
		if (chip == null) {
			_errorJumpBtn.gameObject.SetActive(false);
			return;
		}

		bool hasCompileErr = chip.CompilationError;
		bool hasRuntimeErr = chip._ErrorType != ProgrammableChipException.ICExceptionType.None;
		if (!hasCompileErr && !hasRuntimeErr) {
			_errorJumpBtn.gameObject.SetActive(false);
			if (_highlightedErrorLine >= 0) {
				_highlightedErrorLine = -1;
				RefreshLineNumbers();
			}
			return;
		}

		int rawLine = hasCompileErr ? chip.CompileErrorLineNumber : chip._ErrorLineNumber;
		string errName = hasCompileErr ? chip.CompileErrorType.ToString() : chip.ErrorTypeString;
		string label = $"ERR L{rawLine}: {errName}";
		_lastRawErrorLine = rawLine;
		_lastErrorLocation = null;

		if (SessionSourceMaps.TryGetValue(chip.ReferenceId, out Ic10SourceMap map) && map.TryResolve(rawLine, out Ic10SourceLocation loc)) {
			_lastErrorLocation = loc;
			label = $"ERR L{rawLine} -> {loc}";
			int newHighlight = string.Equals(loc.File, _currentBufferName, StringComparison.OrdinalIgnoreCase) ? loc.Line - 1 : -1;
			if (newHighlight != _highlightedErrorLine) {
				_highlightedErrorLine = newHighlight;
				RefreshLineNumbers();
			}
		}

		ScreenButtonBuilder.SetLabel(_errorJumpBtn, label);
		_errorJumpBtn.gameObject.SetActive(true);
	}

	/// <summary>Jumps the editor caret to the resolved or raw line of the active chip error.</summary>
	private void OnErrorJumpClicked() {
		if (_lastErrorLocation != null) {
			JumpToSourceLocation(_lastErrorLocation.Value);
			return;
		}
		if (_lastRawErrorLine >= 0) {
			_highlightedErrorLine = _lastRawErrorLine;
			RefreshLineNumbers();
			_codeInput?.JumpToLine(_lastRawErrorLine + 1);
		}
	}

	/// <summary>Resolves a typed raw chip line number through the active source map and scrolls to it.</summary>
	private void OnManualLineLookup(string text) {
		if (!int.TryParse((text ?? string.Empty).Trim(), out int rawLine) || rawLine < 0) return;

		ProgrammableChip chip = GetSelectedChip();
		Ic10SourceMap map = (chip != null && SessionSourceMaps.TryGetValue(chip.ReferenceId, out Ic10SourceMap chipMap))
			? chipMap
			: _lastCompiledMap;
		if (map != null && map.TryResolve(rawLine, out Ic10SourceLocation loc)) {
			SetStatusMessage($"L{rawLine} -> {loc}", 4f);
			JumpToSourceLocation(loc);
		} else {
			_codeInput?.JumpToLine(rawLine + 1);
		}
	}

	/// <summary>Highlights and scrolls to <paramref name="loc"/> when it belongs to the active buffer.</summary>
	private void JumpToSourceLocation(Ic10SourceLocation loc) {
		if (!string.Equals(loc.File, _currentBufferName, StringComparison.OrdinalIgnoreCase)) {
			SetStatusMessage($"Error in {loc} (File -> Open)", 4f);
			return;
		}
		_highlightedErrorLine = loc.Line - 1;
		RefreshLineNumbers();
		_codeInput?.JumpToLine(loc.Line);
	}

	private static Dictionary<string, int> _runtimeEnumLookup;

	/// <summary>Resolves prefixed game enums or unambiguous logic enum identifiers to their integer values.</summary>
	private static int? ResolveRuntimeEnum(string name) {
		if (string.IsNullOrEmpty(name)) return null;

		// Prefixed game enums (e.g. Color.Orange, GasType.CarbonDioxide, Sound.Alarm1) via ProgrammableChip.InternalEnums.
		if (name.IndexOf('.') > 0 && ProgrammableChip.InternalEnums != null) {
			bool isSet = false;
			int enumVal = 0;
			for (int i = 0; i < ProgrammableChip.InternalEnums.Count; i++) {
				ProgrammableChip.InternalEnums[i].Execute(ref isSet, ref enumVal, name, InstructionInclude.Enum);
				if (isSet) return enumVal;
			}
			return null;
		}

		_runtimeEnumLookup ??= BuildRuntimeEnumLookup();
		return _runtimeEnumLookup.TryGetValue(name, out int value) ? value : (int?)null;
	}

	/// <summary>Builds a cached lookup of unambiguous vanilla logic enum names to integer values.</summary>
	private static Dictionary<string, int> BuildRuntimeEnumLookup() {
		Dictionary<string, int> lookup = new(StringComparer.Ordinal);
		HashSet<string> ambiguous = new(StringComparer.Ordinal);
		Type[] enumTypes = {
			typeof(LogicType),
			typeof(LogicSlotType),
			typeof(LogicBatchMethod),
			typeof(LogicReagentMode)
		};

		for (int t = 0; t < enumTypes.Length; t++) {
			Array values = Enum.GetValues(enumTypes[t]);
			for (int i = 0; i < values.Length; i++) {
				object raw = values.GetValue(i);
				string key = Enum.GetName(enumTypes[t], raw);
				if (string.IsNullOrEmpty(key) || ambiguous.Contains(key)) continue;
				int intVal = Convert.ToInt32(raw);
				if (lookup.TryGetValue(key, out int existing)) {
					if (existing != intVal) {
						lookup.Remove(key);
						ambiguous.Add(key);
					}
				} else {
					lookup[key] = intVal;
				}
			}
		}

		return lookup;
	}

	/// <summary>Compiles <paramref name="source"/> with library include resolution and runtime enum folding.</summary>
	private Ic10CompileResult CompileCurrentBuffer(string source, bool aggressive) {
		EnsureScriptCacheLoaded();
		Ic10ChipLimitsApi.GetChipLimits(GetSelectedChip(), out int maxLines, out _, out int maxStack, out int maxOps);
		return Ic10Compiler.Compile(
			source,
			_currentBufferName,
			minify: _minifyOnExport,
			includeResolver: path => Ic10ScriptLibrary.ResolveInclude(_cachedScripts, path),
			enumResolver: ResolveRuntimeEnum,
			aggressive: aggressive,
			targetMaxLines: maxLines,
			targetStackSize: maxStack,
			targetOpsPerTick: maxOps
		);
	}

	/// <summary>Updates export minification from the toolbar checkbox and refreshes the budget display.</summary>
	private void OnMinifyChanged(bool enabled) {
		_minifyOnExport = enabled;
		_lastBudgetSig = string.Empty;
		if (_previewCompiledOutput) {
			RefreshCompiledOutputPreview();
		}
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	/// <summary>Toggles between editable IC10 source and the read-only compiled output preview.</summary>
	private void OnToggleViewModeClicked() {
		_previewCompiledOutput = !_previewCompiledOutput;
		if (_previewCompiledOutput) {
			CommitBufferToBoard();
			_codeInput?.Blur();
		}
		_sourceStageRow?.SetActive(!_previewCompiledOutput);
		_outputPreviewRoot?.SetActive(_previewCompiledOutput);
		if (_previewCompiledOutput) {
			RefreshCompiledOutputPreview();
		}
	}

	/// <summary>Renders the full aggressive compiled output into the read-only preview pane without altering source.</summary>
	private void RefreshCompiledOutputPreview() {
		if (_outputPreviewLabel == null) return;
		string src = _codeInput != null ? _codeInput.Value : string.Empty;
		Ic10CompileResult compiled = CompileCurrentBuffer(src, aggressive: true);
		if (!compiled.Success) {
			_outputPreviewLabel.text = $"<color=#E06C6C># Error:\n# {compiled.ErrorMessage}</color>";
			return;
		}
		string highlighted = Ic10SyntaxHighlighter.Highlight(compiled.Code);
		string[] lines = highlighted.Split('\n');
		StringBuilder sb = new(highlighted.Length + lines.Length * 24);
		sb.Append("<mspace=0.60em>");
		for (int i = 0; i < lines.Length; i++) {
			if (i > 0) sb.Append('\n');
			sb.Append("<color=#7A808A>").Append((i + 1).ToString().PadLeft(3)).Append(" </color>").Append(lines[i]);
		}
		sb.Append("</mspace>");
		_outputPreviewLabel.text = sb.ToString();
	}

	/// <summary>Adjusts the global IC10 editor text size by <paramref name="delta"/> and persists it.</summary>
	private void AdjustEditorFontSize(int delta) => SetEditorFontSize(DiegeticsConfig.GetIc10EditorFontSize() + delta);

	/// <summary>Sets the global IC10 editor text size and persists it in BepInEx config.</summary>
	private void SetEditorFontSize(int targetSize) {
		int next = Mathf.Clamp(targetSize, 11, 20);
		if (DiegeticsConfig.Ic10EditorFontSize != null) {
			DiegeticsConfig.Ic10EditorFontSize.Value = next;
		}
		_codeInput?.SetFontSize(next);
		if (_lineNumbersLabel != null) {
			_lineNumbersLabel.fontSize = next;
			RefreshLineNumbers();
		}
		if (_outputPreviewLabel != null) {
			_outputPreviewLabel.fontSize = next;
		}
		SetStatusMessage($"{next}px", 1.5f);
	}

	/// <summary>Opens a compact prompt to jump to a 1-based source line or resolve a chip error line.</summary>
	private void OnPromptGoToLine() {
		TextPromptModal.Show(
			"Go to Line",
			string.Empty,
			submitted => OnManualLineLookup(submitted),
			placeholder: "Line number...",
			owner: _pcmBoard
		);
	}

	/// <summary>Toggles the d0..d5 IC Housing device pin legend strip.</summary>
	private void OnTogglePinLegendClicked() {
		_showPinLegend = !_showPinLegend;
		RefreshPinLegend();
	}

	/// <summary>Updates the d0..d5 pin legend strip when the selected target is a <see cref="CircuitHousing"/>.</summary>
	private void RefreshPinLegend() {
		if (_pinLegendBar == null) return;
		CircuitHousing housing = GetSelectedCircuitHolder() as CircuitHousing;
		bool showBar = housing != null && _showPinLegend;
		if (_pinLegendBar.activeSelf != showBar) {
			_pinLegendBar.SetActive(showBar);
		}
		if (!showBar || _pinLegendLabel == null) return;

		StringBuilder sb = new(160);
		for (int i = 0; i < housing.Devices.Length; i++) {
			if (i > 0) sb.Append("  ");
			ILogicable dev = housing.Devices[i];
			string name = dev is Thing t ? t.DisplayName : "-";
			if (name.Length > 14) name = name.Substring(0, 13) + ".";
			sb.Append($"d{i}:{name}");
		}
		string text = sb.ToString();
		if (_pinLegendLabel.text != text) {
			_pinLegendLabel.text = text;
		}
	}

	/// <summary>Saves the current buffer back to its loaded script on disk, or opens Save As for untitled buffers.</summary>
	private void OnQuickSaveClicked() {
		CommitBufferToBoard();
		if (string.IsNullOrEmpty(_currentScriptDirName)) {
			OpenFilesView(FileDialogMode.SaveAs);
			return;
		}

		EnsureScriptCacheLoaded();
		Ic10ScriptEntry existing = null;
		for (int i = 0; i < _cachedScripts.Count; i++) {
			if (_cachedScripts[i].DirectoryName == _currentScriptDirName) {
				existing = _cachedScripts[i];
				break;
			}
		}
		if (existing == null) {
			_currentScriptDirName = null;
			OpenFilesView(FileDialogMode.SaveAs);
			return;
		}

		string code = _codeInput != null ? _codeInput.Value : string.Empty;
		if (!Ic10ScriptLibrary.SaveScript(
			existing.FullTitle,
			code,
			existing.DirectoryName,
			out _,
			out string error,
			existingDescription: existing.Description,
			existingAuthor: existing.Author)) {
			SetStatusMessage(error, 4f);
			return;
		}

		_savedBufferSnapshot = code;
		RefreshActiveFileHeader();
		SetStatusMessage($"Saved {existing.DisplayName}", 2.5f);
	}

	/// <summary>Switches from the code editor to the workstation file dialog in the requested mode.</summary>
	private void OpenFilesView(FileDialogMode mode) {
		CommitBufferToBoard();
		_codeInput?.Blur();
		_menuBar?.CloseMenu();
		_showingFilesView = true;
		_editorTabRoot?.SetActive(false);
		_filesTabRoot?.SetActive(true);
		EnterFileDialogMode(mode);
	}

	/// <summary>Returns from the Files / Backups browser back to the code editor.</summary>
	private void CloseFilesView() {
		BlurFilesTabInputs();
		_showingFilesView = false;
		_filesTabRoot?.SetActive(false);
		_editorTabRoot?.SetActive(true);
		_lastBudgetSig = string.Empty;
		RefreshLineNumbers();
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	/// <summary>Updates the footer active script label with a dirty asterisk when unsaved edits exist.</summary>
	private void RefreshActiveFileHeader() {
		if (_activeFileLabel == null) return;
		string current = _codeInput != null ? (_codeInput.Value ?? string.Empty) : string.Empty;
		bool dirty = !string.IsNullOrEmpty(_currentScriptDirName) && !string.Equals(current, _savedBufferSnapshot, StringComparison.Ordinal);
		string display = string.IsNullOrEmpty(_currentBufferName) ? "Buffer" : _currentBufferName;
		int slash = display.LastIndexOf('/');
		if (slash >= 0 && slash + 1 < display.Length) {
			display = display.Substring(slash + 1);
		}
		string label = dirty ? display + " *" : display;
		if (_activeFileLabel.text != label) {
			_activeFileLabel.text = label;
		}
	}

	/// <summary>Delegates to the vanilla/modded external IC10 editor modal.</summary>
	private void OnOpenExternalEditorClicked() {
		_pcmBoard?.OnEdit();
	}

	/// <summary>Imports source code from the selected IC chip into the editor buffer.</summary>
	private void OnImportClicked() {
		if (_pcmBoard == null) return;
		if (GetSelectedCircuitHolder() == null) {
			SetStatusMessage("No target IC chip", 3f);
			return;
		}
		_pcmBoard.Import();
		_pcmBoard.SendUpdate();
		string imported = _pcmBoard.GetSourceCode().ToString() ?? string.Empty;
		_lastBoardCode = imported;
		_currentBufferName = "Buffer";
		_codeInput?.SetValue(imported, notify: false);
		RefreshLineNumbers();
		_lastBudgetSig = string.Empty;
		SetStatusMessage("Imported from chip", 2.5f);
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	/// <summary>Compiles the buffer aggressively and flashes the resulting IC10 code to the selected chip.</summary>
	private void OnExportClicked() {
		if (_pcmBoard == null) return;
		if (_launcherMode) {
			if (GetSelectedCircuitHolder() != null) {
				_pcmBoard.Export();
			}
			return;
		}

		CommitBufferToBoard();
		ICircuitHolder holder = GetSelectedCircuitHolder();
		if (holder == null) {
			SetStatusMessage("No target IC chip", 3f);
			return;
		}

		string src = _codeInput != null ? _codeInput.Value : _pcmBoard.GetSourceCode().ToString();
		Ic10CompileResult compiled = CompileCurrentBuffer(src, aggressive: true);
		if (!compiled.Success) {
			SetStatusMessage(compiled.ErrorMessage, 4f);
			return;
		}

		ulong lastEditedBy = InventoryManager.ParentBrain?.ClientId ?? 0;
		holder.SetSourceCode(compiled.Code);
		holder.LastEditedBy = lastEditedBy;
		if (!string.IsNullOrEmpty(compiled.Code)) {
			Achievements.AchieveSomeAssemblyRequired();
		}

		ProgrammableChip chip = GetSelectedChip();
		if (chip != null && compiled.SourceMap != null) {
			SessionSourceMaps[chip.ReferenceId] = compiled.SourceMap;
		}

		_lastCompiledMap = compiled.SourceMap;
		Ic10ChipLimitsApi.GetChipLimits(chip, out int maxLines, out int maxBytes);
		if (compiled.LineCount > maxLines || compiled.ByteCount > maxBytes) {
			string code = Ic10ChipLimitsApi.GetShortCode(chip);
			SetStatusMessage($"Over {code} limit: {compiled.LineCount}/{maxLines}L, {compiled.ByteCount}/{maxBytes}B", 4f);
		} else {
			SetStatusMessage($"Exported {compiled.LineCount}L ({compiled.ByteCount}B)", 3f);
		}
		ConsoleBoardHost.NotifyDirty(_pcmBoard);
	}

	/// <summary>Copies the selected range or current buffer to the system clipboard.</summary>
	private void OnCopyClicked() {
		if (_codeInput == null) return;
		_codeInput.CopyToClipboard();
		SetStatusMessage("Copied", 2f);
	}

	/// <summary>Pastes clipboard text into the editor and commits it to the motherboard.</summary>
	private void OnPasteClicked() {
		if (_codeInput == null) return;
		_codeInput.PasteFromClipboard();
		CommitBufferToBoard();
		SetStatusMessage("Pasted", 2f);
	}

	/// <summary>Prompts for confirmation if non-empty, then clears the editor buffer and motherboard source code.</summary>
	private void OnClearConfirmed() {
		if (_codeInput == null || string.IsNullOrEmpty(_codeInput.Value)) {
			OnClearClicked();
			return;
		}
		ConfirmModal.Push(new ConfirmModal.Request {
			Title = "CLEAR BUFFER",
			Message = "Discard the current IC10 buffer?",
			Button1Text = "CLEAR",
			Button1Style = ButtonStyle.Primary,
			Button1Action = OnClearClicked,
			Button2Text = "CANCEL",
			Button2Style = ButtonStyle.Default,
			CloseOnEscape = true
		});
	}

	/// <summary>Clears the editor buffer and motherboard source code.</summary>
	private void OnClearClicked() {
		_currentBufferName = "Buffer";
		_currentScriptDirName = null;
		_savedBufferSnapshot = string.Empty;
		_codeInput?.SetValue(string.Empty, notify: false);
		_lastBoardCode = string.Empty;
		_pcmBoard?.SetSourceCode(string.Empty);
		_pcmBoard?.SendUpdate();
		RefreshLineNumbers();
		RefreshActiveFileHeader();
		_lastBudgetSig = string.Empty;
		SetStatusMessage("Cleared", 2f);
	}

	/// <summary>Displays a transient status toast in the editor footer.</summary>
	private void SetStatusMessage(string message, float durationSeconds) {
		_statusMessage = message ?? string.Empty;
		_statusMessageExpireTime = Time.unscaledTime + durationSeconds;
		RefreshStatusToast();
	}

	/// <summary>Updates or clears the footer status toast based on its expiry timestamp.</summary>
	private void RefreshStatusToast() {
		if (_statusMessageLabel == null) return;
		string visible = Time.unscaledTime <= _statusMessageExpireTime ? _statusMessage : string.Empty;
		if (_statusMessageLabel.text != visible) {
			_statusMessageLabel.text = visible;
		}
	}

	/// <summary>Returns the currently selected <see cref="ICircuitHolder"/> from the motherboard dropdown.</summary>
	private ICircuitHolder GetSelectedCircuitHolder() {
		if (_pcmBoard?._circuitHolders == null || _pcmBoard._circuitHolders.Count == 0) return null;
		int idx = _pcmBoard._dropdown != null ? _pcmBoard._dropdown.SelectedIndex : 0;
		if (idx < 0 || idx >= _pcmBoard._circuitHolders.Count) return null;
		return _pcmBoard._circuitHolders[idx];
	}

	/// <summary>Returns the <see cref="ProgrammableChip"/> seated inside the selected circuit holder, if any.</summary>
	private ProgrammableChip GetSelectedChip() => CircuitHolderHelper.GetChip(GetSelectedCircuitHolder());
}
