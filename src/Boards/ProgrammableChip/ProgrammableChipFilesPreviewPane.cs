// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Boards.Ic10;
using DelightfulDiegetics.Compat;
using Stationeers.Compiler;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Right-hand syntax-highlighted script and backup preview pane for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal sealed class ProgrammableChipFilesPreviewPane {
	private readonly TextMeshProUGUI _title;
	private readonly TextMeshProUGUI _meta;
	private readonly Button _renameBtn;
	private readonly Button _deleteBtn;
	private readonly ScrollRect _scroll;
	private readonly TextMeshProUGUI _lineNumbers;
	private readonly TextMeshProUGUI _code;
	private string _lastPreviewSig = string.Empty;

	public ProgrammableChipFilesPreviewPane(
		TextMeshProUGUI title,
		TextMeshProUGUI meta,
		Button renameBtn,
		Button deleteBtn,
		ScrollRect scroll,
		TextMeshProUGUI lineNumbers,
		TextMeshProUGUI code
	) {
		_title = title;
		_meta = meta;
		_renameBtn = renameBtn;
		_deleteBtn = deleteBtn;
		_scroll = scroll;
		_lineNumbers = lineNumbers;
		_code = code;
	}

	/// <summary>Forces the syntax-highlighted code preview to re-render on the next refresh.</summary>
	public void Invalidate() => _lastPreviewSig = string.Empty;

	/// <summary>Refreshes preview metadata, syntax-highlighted source, and action button availability.</summary>
	public void Refresh(
		Ic10FileDialogueMode mode,
		Ic10ScriptEntry selectedScript,
		Ic10BackupEntry selectedBackup,
		Button primaryOpenBtn
	) {
		bool isBackups = mode == Ic10FileDialogueMode.Backups;
		string previewKey = BuildPreviewSignature(mode, isBackups, selectedScript, selectedBackup);
		if (previewKey == _lastPreviewSig) {
			return;
		}
		_lastPreviewSig = previewKey;

		if (isBackups) {
			ApplyBackupPreview(selectedBackup, primaryOpenBtn);
		} else {
			ApplyScriptPreview(selectedScript, primaryOpenBtn);
		}
	}

	private static string BuildPreviewSignature(
		Ic10FileDialogueMode mode,
		bool isBackups,
		Ic10ScriptEntry script,
		Ic10BackupEntry backup
	) {
		if (isBackups) {
			return backup != null ? $"B:{backup.FilePath}" : "B:";
		}
		if (script == null) {
			return $"S:{(int)mode}:NONE";
		}
		int codeHash = script.Instructions != null ? script.Instructions.GetHashCode() : 0;
		return $"S:{(int)mode}:{script.DirectoryName}:{script.FullTitle}:{codeHash}";
	}

	private void ApplyBackupPreview(Ic10BackupEntry backup, Button primaryOpenBtn) {
		bool hasBk = backup != null;
		ApplyChrome(
			title: hasBk ? backup.FullTitle : "Select a backup",
			meta: hasBk ? $"{backup.StampText}  {backup.LineCount}L" : string.Empty,
			code: hasBk ? backup.Instructions : null,
			emptyHint: "Select a backup snapshot to preview",
			canMutate: false,
			canOpen: hasBk,
			primaryOpenBtn: primaryOpenBtn
		);
	}

	private void ApplyScriptPreview(Ic10ScriptEntry script, Button primaryOpenBtn) {
		bool hasSel = script != null;
		ApplyChrome(
			title: hasSel ? script.DisplayName : "No file selected",
			meta: hasSel ? $"{script.LineCount} lines" : string.Empty,
			code: hasSel ? script.Instructions : null,
			emptyHint: "Select a script to preview",
			canMutate: hasSel,
			canOpen: hasSel,
			primaryOpenBtn: primaryOpenBtn
		);
	}

	private void ApplyChrome(
		string title,
		string meta,
		string code,
		string emptyHint,
		bool canMutate,
		bool canOpen,
		Button primaryOpenBtn
	) {
		if (_title != null) _title.text = title;
		if (_meta != null) _meta.text = meta;
		SetPreviewCode(code, emptyHint);
		_renameBtn?.gameObject.SetActive(canMutate);
		_deleteBtn?.gameObject.SetActive(canMutate);
		if (primaryOpenBtn != null) {
			primaryOpenBtn.interactable = canOpen;
		}
	}

	private void SetPreviewCode(string code, string emptyHint) {
		if (_code == null || _lineNumbers == null) {
			return;
		}
		if (code == null) {
			_lineNumbers.text = string.Empty;
			_code.color = ScreenTheme.TextMuted;
			_code.text = emptyHint;
		} else {
			_lineNumbers.text = Ic10SyntaxHighlighter.BuildLineNumbers(code);
			_code.color = ScreenTheme.TextPrimary;
			_code.text = "<mspace=0.56em>" + Ic10SyntaxHighlighter.Highlight(code, allowLongStrings: Vt10Compat.IsInstalled) + "</mspace>";
		}
		if (_scroll != null) {
			_scroll.verticalNormalizedPosition = 1f;
		}
	}
}

/// <summary>Preview pane header builder for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal static class ProgrammableChipFilesPreviewBuilder {
	/// <summary>Builds the right-hand script preview header and scrolling monospace code pane.</summary>
	public static ProgrammableChipFilesPreviewPane BuildPreviewPane(
		RectTransform rightPanel,
		ProgrammableChipFilesDialogue dialog
	) {
		var (title, meta, renameBtn, deleteBtn) = BuildPreviewHeader(rightPanel, dialog);
		var (previewScroll, ln, code) = ProgrammableChipPreviewCodeBuilder.BuildPreviewCodeArea(rightPanel);
		return new ProgrammableChipFilesPreviewPane(title, meta, renameBtn, deleteBtn, previewScroll, ln, code);
	}

	private static (TextMeshProUGUI Title, TextMeshProUGUI Meta, Button RenameBtn, Button DeleteBtn)
		BuildPreviewHeader(RectTransform rightPanel, ProgrammableChipFilesDialogue dialog) {
		GameObject prevHeader = ScreenBuilder.CreateRow(rightPanel, "PreviewHeader", height: 24f, spacing: 4f);
		TextMeshProUGUI title = UiPrimitives.CreateLabel(prevHeader.transform, "No file selected", 12.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		title.enableWordWrapping = false;
		title.overflowMode = TextOverflowModes.Ellipsis;
		title.raycastTarget = false;
		LayoutElement ptLe = title.gameObject.AddComponent<LayoutElement>();
		ptLe.preferredWidth = 0f;
		ptLe.flexibleWidth = 1f;

		TextMeshProUGUI meta = UiPrimitives.CreateLabel(prevHeader.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		meta.alignment = TextAlignmentOptions.MidlineRight;
		meta.enableWordWrapping = false;
		meta.raycastTarget = false;
		meta.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

		Button renameBtn = ScreenButtonBuilder.CreateCompactButton(prevHeader.transform, "RENAME", dialog.OnRenameSelectedFileClicked, width: 58f, height: 22f);
		Button deleteBtn = ScreenButtonBuilder.CreateIconButton(prevHeader.transform, "DeleteFileBtn", ScreenAssets.TrashCan, dialog.OnDeleteSelectedFileClicked, size: 22f);
		return (title, meta, renameBtn, deleteBtn);
	}
}

/// <summary>Preview pane code scroll area builder for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal static class ProgrammableChipPreviewCodeBuilder {
	public static (ScrollRect PreviewScroll, TextMeshProUGUI LineNumbers, TextMeshProUGUI Code)
		BuildPreviewCodeArea(RectTransform rightPanel) {
		var (previewScroll, previewContent, _, _) = ScreenListBuilder.Create(rightPanel, height: -1f, showFrame: true, showStepButtons: false, itemSpacing: 0f);
		GameObject backdrop = UiPrimitives.CreateChild(previewScroll.transform, "CodeBackdrop", typeof(RectTransform), typeof(Image));
		backdrop.transform.SetAsFirstSibling();
		Image backdropImg = backdrop.GetComponent<Image>();
		backdropImg.color = ScreenTheme.LcdBlack;
		backdropImg.raycastTarget = false;
		UiPrimitives.StretchFull(backdrop.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(-1f, -1f));

		GameObject codeColumns = UiPrimitives.CreateChild(
			previewContent, "PreviewColumns", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
		HorizontalLayoutGroup colLayout = codeColumns.GetComponent<HorizontalLayoutGroup>();
		UiPrimitives.ConfigureHorizontalLayout(colLayout, spacing: 6f, padding: new RectOffset(2, 2, 2, 2));
		colLayout.childAlignment = TextAnchor.UpperLeft;
		colLayout.childForceExpandWidth = false;
		colLayout.childForceExpandHeight = false;
		codeColumns.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		codeColumns.GetComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI ln = UiPrimitives.CreateLabel(codeColumns.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Normal);
		ln.alignment = TextAlignmentOptions.TopRight;
		ln.enableWordWrapping = false;
		ln.lineSpacing = 8f;
		ln.raycastTarget = false;
		LayoutElement lnLe = ln.gameObject.AddComponent<LayoutElement>();
		lnLe.minWidth = 24f;
		lnLe.preferredWidth = 24f;
		lnLe.flexibleWidth = 0f;

		TextMeshProUGUI code = UiPrimitives.CreateLabel(codeColumns.transform, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Normal);
		code.enableWordWrapping = false;
		code.richText = true;
		code.lineSpacing = 8f;
		code.alignment = TextAlignmentOptions.TopLeft;
		code.raycastTarget = false;
		code.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		return (previewScroll, ln, code);
	}
}

/// <summary>Browse and Save As footer row widget builder for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal static class ProgrammableChipFilesFooterBuilder {
	public static (GameObject Row, TextMeshProUGUI StatusLabel, Button BackupsBtn, Button PrimaryOpenBtn)
		BuildBrowseFooter(Transform parent, ProgrammableChipFilesDialogue dialog, Action onClose) {
		GameObject row = ScreenBuilder.CreateRow(parent, "BrowseFooter", height: 26f, spacing: 5f);
		TextMeshProUGUI status = UiPrimitives.CreateLabel(row.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Normal);
		status.enableWordWrapping = false;
		status.overflowMode = TextOverflowModes.Ellipsis;
		status.raycastTarget = false;
		LayoutElement fsLe = status.gameObject.AddComponent<LayoutElement>();
		fsLe.preferredWidth = 0f;
		fsLe.flexibleWidth = 1f;

		Button backupsBtn = ScreenButtonBuilder.CreateCompactButton(row.transform, "BACKUPS", dialog.OnToggleBackupsModeClicked, width: 72f, height: 24f);
		Button openBtn = ScreenButtonBuilder.CreateCompactButton(row.transform, "OPEN", dialog.OnPrimaryOpenOrRestoreClicked, width: 72f, height: 24f);
		ScreenButtonBuilder.SetVariant(openBtn, ScreenVariant.Light);
		ScreenButtonBuilder.CreateCompactButton(row.transform, "CANCEL", onClose, width: 64f, height: 24f);
		return (row, status, backupsBtn, openBtn);
	}

	public static (GameObject Row, ScreenInlineInput SaveNameInput, TextMeshProUGUI SaveStatusLabel)
		BuildSaveFooter(Transform parent, ProgrammableChipFilesDialogue dialog, Action onClose) {
		GameObject row = ScreenBuilder.CreateRow(parent, "SaveFooter", height: 26f, spacing: 5f);
		TextMeshProUGUI prompt = UiPrimitives.CreateLabel(row.transform, "File name", 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		prompt.enableWordWrapping = false;
		prompt.raycastTarget = false;
		LayoutElement npLe = prompt.gameObject.AddComponent<LayoutElement>();
		npLe.minWidth = 58f;
		npLe.preferredWidth = 58f;

		ScreenInlineInput saveNameInput = ScreenInputBuilder.CreateInlineInput(
			row.transform, placeholder: "Script name...", initialValue: string.Empty, onSubmitted: _ => dialog.OnSaveAsConfirmClicked(),
			height: 25f, fontSize: 11.5f, unlockCursorWhenFocused: false);
		saveNameInput.MaxLength = 48;

		TextMeshProUGUI status = UiPrimitives.CreateLabel(row.transform, string.Empty, 10.5f, ScreenTheme.VariantDanger, FontStyles.Normal);
		status.enableWordWrapping = false;
		status.raycastTarget = false;
		status.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

		Button saveBtn = ScreenButtonBuilder.CreateCompactButton(row.transform, "SAVE", dialog.OnSaveAsConfirmClicked, width: 68f, height: 24f);
		ScreenButtonBuilder.SetVariant(saveBtn, ScreenVariant.Light);
		ScreenButtonBuilder.CreateCompactButton(row.transform, "CANCEL", onClose, width: 64f, height: 24f);
		row.SetActive(false);
		return (row, saveNameInput, status);
	}
}
