// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Electrical;
using DelightfulDiegetics.Boards.Ic10;
using DelightfulDiegetics.Compat;
using Stationeers.Compiler;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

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
			ScreenMenuItem.Command("Open...", () => callbacks.OnOpenFiles(Ic10FileDialogueMode.Open)),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Save", callbacks.OnQuickSave, shortcut: "Ctrl+S"),
			ScreenMenuItem.Command("Save As...", () => callbacks.OnOpenFiles(Ic10FileDialogueMode.SaveAs)),
			ScreenMenuItem.Divider(),
			ScreenMenuItem.Command("Backups...", () => callbacks.OnOpenFiles(Ic10FileDialogueMode.Backups))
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

/// <summary>Compiled output preview and line-gutter builder for <see cref="ProgrammableChipEditorView"/>.</summary>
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
		codeInput.MaxLength = Ic10Compiler.MaxRawInputBytes;
		codeInput.SubmitOnBlur = true;
		codeInput.RevertOnEscape = false;
		codeInput.CaptureTabKey = true;
		codeInput.UseMonospaceSpacing = true;
		codeInput.SyntaxHighlighter = code => Ic10SyntaxHighlighter.Highlight(code, allowLongStrings: Vt10Compat.IsInstalled);
		codeInput.OnScrollChanged = view.SyncLineGutterScroll;
		codeInput.OnCaretLineChanged = _ => view.RefreshLineNumbers();
		codeInput.OnSaveShortcut = callbacks.OnQuickSave;

		return (stageRow, lineNumbers, lnRect, codeInput);
	}
}
