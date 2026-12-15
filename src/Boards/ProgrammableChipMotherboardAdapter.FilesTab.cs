// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Workstation file browser and Open / Save As / Backups dialog partial for <see cref="ProgrammableChipMotherboardAdapter"/>.</summary>
internal sealed partial class ProgrammableChipMotherboardAdapter {
	private const float BrowserDoubleClickWindow = 0.35f;
	private const float FolderTransitionGuardWindow = 0.30f;

	/// <summary>Active file dialog presentation mode.</summary>
	private enum FileDialogMode {
		Open,
		SaveAs,
		Backups
	}

	private static readonly ColorBlock BrowserRowColors = new() {
		normalColor = new Color(1f, 1f, 1f, 0f),
		highlightedColor = new Color32(52, 55, 64, 255),
		pressedColor = new Color32(68, 72, 84, 255),
		selectedColor = new Color(1f, 1f, 1f, 0f),
		disabledColor = new Color(1f, 1f, 1f, 0f),
		colorMultiplier = 1f,
		fadeDuration = 0.04f
	};

	private static readonly ColorBlock BreadcrumbButtonColors = new() {
		normalColor = new Color(1f, 1f, 1f, 0f),
		highlightedColor = new Color32(58, 62, 72, 255),
		pressedColor = new Color32(76, 80, 92, 255),
		selectedColor = new Color(1f, 1f, 1f, 0f),
		disabledColor = new Color(1f, 1f, 1f, 0f),
		colorMultiplier = 1f,
		fadeDuration = 0.04f
	};

	private List<Ic10ScriptEntry> _cachedScripts = new();
	private List<Ic10BackupEntry> _cachedBackups = new();
	private bool _scriptsLoaded;

	private FileDialogMode _fileDialogMode = FileDialogMode.Open;
	private string _currentFolder = string.Empty;
	private Ic10ScriptEntry _selectedScript;
	private Ic10BackupEntry _selectedBackup;

	private string _lastClickedItemKey = string.Empty;
	private float _lastItemClickTime = -10f;
	private float _lastFolderNavTime = -10f;

	// Top address & filter bar
	private Button _upFolderBtn;
	private RectTransform _breadcrumbHost;
	private Button _newFolderBtn;
	private ScreenInlineInput _fileSearchInput;

	// Left directory listing well
	private ScrollRect _fileListScroll;
	private RectTransform _fileListContent;

	// Right code preview & file inspector
	private TextMeshProUGUI _filePreviewTitle;
	private TextMeshProUGUI _filePreviewMeta;
	private Button _fileRenameBtn;
	private Button _fileDeleteBtn;
	private ScrollRect _filePreviewScroll;
	private TextMeshProUGUI _filePreviewLineNumbers;
	private TextMeshProUGUI _filePreviewCode;

	// Bottom dialog action bars (Open/Backups vs Save As)
	private GameObject _browseFooterRow;
	private TextMeshProUGUI _filesStatusLabel;
	private Button _backupsSwitchBtn;
	private Button _primaryOpenBtn;

	private GameObject _saveFooterRow;
	private ScreenInlineInput _saveNameInput;
	private TextMeshProUGUI _saveStatusLabel;

	private string _transientFilesNotice = string.Empty;
	private float _transientFilesNoticeExpiry;
	private string _lastFileListSig = string.Empty;
	private string _lastPreviewSig = string.Empty;
	private string _lastBreadcrumbSig = string.Empty;

	/// <summary>Builds the workstation file dialog with an address bar, icon directory list, syntax preview, and mode-aware footer.</summary>
	private void BuildFilesTab(RectTransform parent) {
		_filesTabRoot = ScreenBuilder.CreatePage(parent, "FilesTab", spacing: 5f);
		_filesTabRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		// 1. Top Navigation & Address Bar: [↑]  [ / scripts / folder ]  [NEW FOLDER]  [Filter...]
		GameObject navBar = ScreenBuilder.CreateRow(_filesTabRoot.transform, "AddressBar", height: 24f, spacing: 4f);

		_upFolderBtn = ScreenButtonBuilder.CreateIconButton(
			navBar.transform, "ParentFolderBtn", ScreenAssets.ArrowUp, OnFolderUpClicked, size: 24f);

		GameObject addressWell = UiPrimitives.CreateChild(
			navBar.transform, "BreadcrumbWell", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(addressWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white);
		HorizontalLayoutGroup bcLayout = addressWell.GetComponent<HorizontalLayoutGroup>();
		UiPrimitives.ConfigureHorizontalLayout(bcLayout, spacing: 1f, padding: new RectOffset(6, 6, 2, 2));
		bcLayout.childAlignment = TextAnchor.MiddleLeft;
		bcLayout.childForceExpandWidth = false;
		LayoutElement bcWellLe = addressWell.GetComponent<LayoutElement>();
		bcWellLe.minWidth = 100f;
		bcWellLe.flexibleWidth = 1f;
		bcWellLe.preferredHeight = 24f;
		_breadcrumbHost = addressWell.GetComponent<RectTransform>();

		_newFolderBtn = ScreenButtonBuilder.CreateCompactButton(
			navBar.transform, "NEW FOLDER", OnNewFolderClicked, width: 84f, height: 24f);

		_fileSearchInput = ScreenInputBuilder.CreateInlineInput(
			navBar.transform,
			placeholder: "Filter...",
			initialValue: string.Empty,
			onValueChanged: _ => {
				_lastFileListSig = string.Empty;
				RefreshFilesList();
			},
			height: 24f,
			fontSize: 11.5f,
			unlockCursorWhenFocused: false
		);
		_fileSearchInput.MaxLength = 40;
		LayoutElement searchLe = _fileSearchInput.GetComponent<LayoutElement>();
		searchLe.minWidth = 105f;
		searchLe.preferredWidth = 132f;
		searchLe.flexibleWidth = 0f;

		// 2. Main Split View: Directory Well (left) + Code Preview (right)
		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			_filesTabRoot.transform,
			leftWeight: 0.40f,
			leftMinWidth: 195f,
			leftPreferredWidth: 235f,
			rightMinWidth: 260f,
			rightPreferredWidth: 365f
		);

		var (listScroll, listContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: -1f, showFrame: true, showStepButtons: false, itemSpacing: 1f);
		_fileListScroll = listScroll;
		_fileListContent = listContent;

		// Right pane: filename + line count + Rename / Delete, above numbered code preview well
		GameObject prevHeader = ScreenBuilder.CreateRow(rightPanel, "PreviewHeader", height: 24f, spacing: 4f);
		_filePreviewTitle = UiPrimitives.CreateLabel(
			prevHeader.transform, "No file selected", 12.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_filePreviewTitle.enableWordWrapping = false;
		_filePreviewTitle.overflowMode = TextOverflowModes.Ellipsis;
		_filePreviewTitle.raycastTarget = false;
		LayoutElement ptLe = _filePreviewTitle.gameObject.AddComponent<LayoutElement>();
		ptLe.preferredWidth = 0f;
		ptLe.flexibleWidth = 1f;

		_filePreviewMeta = UiPrimitives.CreateLabel(
			prevHeader.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		_filePreviewMeta.alignment = TextAlignmentOptions.MidlineRight;
		_filePreviewMeta.enableWordWrapping = false;
		_filePreviewMeta.raycastTarget = false;
		ContentSizeFitter metaFitter = _filePreviewMeta.gameObject.AddComponent<ContentSizeFitter>();
		metaFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

		_fileRenameBtn = ScreenButtonBuilder.CreateCompactButton(
			prevHeader.transform, "RENAME", OnRenameSelectedFileClicked, width: 58f, height: 22f);
		_fileDeleteBtn = ScreenButtonBuilder.CreateIconButton(
			prevHeader.transform, "DeleteFileBtn", ScreenAssets.TrashCan, OnDeleteSelectedFileClicked, size: 22f);

		var (previewScroll, previewContent, _, _) = ScreenListBuilder.Create(
			rightPanel, height: -1f, showFrame: true, showStepButtons: false, itemSpacing: 0f);
		_filePreviewScroll = previewScroll;
		GameObject previewBackdrop = UiPrimitives.CreateChild(previewScroll.transform, "CodeBackdrop", typeof(RectTransform), typeof(Image));
		previewBackdrop.transform.SetAsFirstSibling();
		Image previewBackdropImg = previewBackdrop.GetComponent<Image>();
		previewBackdropImg.color = ScreenTheme.LcdBlack;
		previewBackdropImg.raycastTarget = false;
		UiPrimitives.StretchFull(previewBackdrop.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(-1f, -1f));

		GameObject codeColumns = UiPrimitives.CreateChild(
			previewContent, "PreviewColumns", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
		HorizontalLayoutGroup colLayout = codeColumns.GetComponent<HorizontalLayoutGroup>();
		UiPrimitives.ConfigureHorizontalLayout(colLayout, spacing: 6f, padding: new RectOffset(2, 2, 2, 2));
		colLayout.childAlignment = TextAnchor.UpperLeft;
		colLayout.childForceExpandWidth = false;
		colLayout.childForceExpandHeight = false;
		ContentSizeFitter colFitter = codeColumns.GetComponent<ContentSizeFitter>();
		colFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		codeColumns.GetComponent<LayoutElement>().flexibleWidth = 1f;

		_filePreviewLineNumbers = UiPrimitives.CreateLabel(
			codeColumns.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Normal);
		_filePreviewLineNumbers.alignment = TextAlignmentOptions.TopRight;
		_filePreviewLineNumbers.enableWordWrapping = false;
		_filePreviewLineNumbers.lineSpacing = 8f;
		_filePreviewLineNumbers.raycastTarget = false;
		LayoutElement lnLe = _filePreviewLineNumbers.gameObject.AddComponent<LayoutElement>();
		lnLe.minWidth = 24f;
		lnLe.preferredWidth = 24f;
		lnLe.flexibleWidth = 0f;

		_filePreviewCode = UiPrimitives.CreateLabel(
			codeColumns.transform, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Normal);
		_filePreviewCode.enableWordWrapping = false;
		_filePreviewCode.richText = true;
		_filePreviewCode.lineSpacing = 8f;
		_filePreviewCode.alignment = TextAlignmentOptions.TopLeft;
		_filePreviewCode.raycastTarget = false;
		_filePreviewCode.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		// 3A. Bottom Dialog Footer for Open & Backups modes
		_browseFooterRow = ScreenBuilder.CreateRow(_filesTabRoot.transform, "BrowseFooter", height: 26f, spacing: 5f);
		_filesStatusLabel = UiPrimitives.CreateLabel(
			_browseFooterRow.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Normal);
		_filesStatusLabel.enableWordWrapping = false;
		_filesStatusLabel.overflowMode = TextOverflowModes.Ellipsis;
		_filesStatusLabel.raycastTarget = false;
		LayoutElement fsLe = _filesStatusLabel.gameObject.AddComponent<LayoutElement>();
		fsLe.preferredWidth = 0f;
		fsLe.flexibleWidth = 1f;

		_backupsSwitchBtn = ScreenButtonBuilder.CreateCompactButton(
			_browseFooterRow.transform, "BACKUPS", OnToggleBackupsModeClicked, width: 72f, height: 24f);
		_primaryOpenBtn = ScreenButtonBuilder.CreateCompactButton(
			_browseFooterRow.transform, "OPEN", OnPrimaryOpenOrRestoreClicked, width: 72f, height: 24f);
		ScreenButtonBuilder.SetVariant(_primaryOpenBtn, ScreenVariant.Light);
		ScreenButtonBuilder.CreateCompactButton(
			_browseFooterRow.transform, "CANCEL", CloseFilesView, width: 64f, height: 24f);

		// 3B. Bottom Dialog Footer for Save As mode
		_saveFooterRow = ScreenBuilder.CreateRow(_filesTabRoot.transform, "SaveFooter", height: 26f, spacing: 5f);
		TextMeshProUGUI namePrompt = UiPrimitives.CreateLabel(
			_saveFooterRow.transform, "File name", 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		namePrompt.enableWordWrapping = false;
		namePrompt.raycastTarget = false;
		LayoutElement npLe = namePrompt.gameObject.AddComponent<LayoutElement>();
		npLe.minWidth = 58f;
		npLe.preferredWidth = 58f;

		_saveNameInput = ScreenInputBuilder.CreateInlineInput(
			_saveFooterRow.transform,
			placeholder: "Script name...",
			initialValue: string.Empty,
			onSubmitted: _ => OnSaveAsConfirmClicked(),
			height: 25f,
			fontSize: 11.5f,
			unlockCursorWhenFocused: false
		);
		_saveNameInput.MaxLength = 48;

		_saveStatusLabel = UiPrimitives.CreateLabel(
			_saveFooterRow.transform, string.Empty, 10.5f, ScreenTheme.VariantDanger, FontStyles.Normal);
		_saveStatusLabel.enableWordWrapping = false;
		_saveStatusLabel.raycastTarget = false;
		ContentSizeFitter ssFitter = _saveStatusLabel.gameObject.AddComponent<ContentSizeFitter>();
		ssFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

		Button saveBtn = ScreenButtonBuilder.CreateCompactButton(
			_saveFooterRow.transform, "SAVE", OnSaveAsConfirmClicked, width: 68f, height: 24f);
		ScreenButtonBuilder.SetVariant(saveBtn, ScreenVariant.Light);
		ScreenButtonBuilder.CreateCompactButton(
			_saveFooterRow.transform, "CANCEL", CloseFilesView, width: 64f, height: 24f);
		_saveFooterRow.SetActive(false);
	}

	/// <summary>Configures dialog mode, defaults folder/selection to the active script, and refreshes the listing.</summary>
	private void EnterFileDialogMode(FileDialogMode mode) {
		_fileDialogMode = mode;
		_transientFilesNotice = string.Empty;
		_lastFileListSig = string.Empty;
		_lastPreviewSig = string.Empty;
		_lastBreadcrumbSig = string.Empty;

		if (_fileSearchInput != null && !string.IsNullOrEmpty(_fileSearchInput.Value)) {
			_fileSearchInput.SetValue(string.Empty, notify: false);
		}

		_cachedScripts = Ic10ScriptLibrary.LoadAllScripts();
		_scriptsLoaded = true;

		if (mode == FileDialogMode.Backups) {
			_cachedBackups = Ic10ScriptLibrary.LoadBackups();
			_selectedBackup = _cachedBackups.Count > 0 ? _cachedBackups[0] : null;
		} else {
			SyncSelectionWithActiveBuffer(populateSaveInput: mode == FileDialogMode.SaveAs);
		}

		ApplyDialogModeChrome();
		RefreshFilesTab();

		if (mode == FileDialogMode.SaveAs && _saveNameInput != null) {
			_saveNameInput.Focus(selectAllOnFocus: true);
		}
	}

	private void SyncSelectionWithActiveBuffer(bool populateSaveInput) {
		Ic10ScriptEntry active = null;
		if (!string.IsNullOrEmpty(_currentScriptDirName)) {
			for (int i = 0; i < _cachedScripts.Count; i++) {
				if (string.Equals(_cachedScripts[i].DirectoryName, _currentScriptDirName, StringComparison.OrdinalIgnoreCase)) {
					active = _cachedScripts[i];
					break;
				}
			}
		}

		if (active != null) {
			_currentFolder = active.FolderPath;
			_selectedScript = active;
			if (populateSaveInput) {
				_saveNameInput?.SetValue(active.DisplayName, notify: false);
			}
		} else if (populateSaveInput) {
			string fallback = !string.IsNullOrEmpty(_currentBufferName) && _currentBufferName != "Buffer"
				? _currentBufferName
				: string.Empty;
			if (!string.IsNullOrEmpty(fallback)) {
				Ic10VirtualFileSystem.SplitVirtualPath(fallback, out _, out fallback);
			}
			_saveNameInput?.SetValue(fallback, notify: false);
		}
	}

	private void ApplyDialogModeChrome() {
		bool isBackups = _fileDialogMode == FileDialogMode.Backups;
		bool isSave = _fileDialogMode == FileDialogMode.SaveAs;

		_newFolderBtn?.gameObject.SetActive(!isBackups);
		_browseFooterRow?.SetActive(!isSave);
		_saveFooterRow?.SetActive(isSave);
		if (_saveStatusLabel != null) {
			_saveStatusLabel.text = string.Empty;
		}
		if (_backupsSwitchBtn != null) {
			ScreenButtonBuilder.SetLabel(_backupsSwitchBtn, isBackups ? "SCRIPTS" : "BACKUPS");
		}
		if (_primaryOpenBtn != null) {
			ScreenButtonBuilder.SetLabel(_primaryOpenBtn, isBackups ? "RESTORE" : "OPEN");
		}
	}

	/// <summary>Lazily populates the cached script library on first access.</summary>
	private void EnsureScriptCacheLoaded() {
		if (_scriptsLoaded) return;
		_scriptsLoaded = true;
		_cachedScripts = Ic10ScriptLibrary.LoadAllScripts();
	}

	/// <summary>Reloads scripts (and backups when active) from disk and redraws the file browser.</summary>
	private void ReloadScriptsFromDisk() {
		_scriptsLoaded = true;
		_cachedScripts = Ic10ScriptLibrary.LoadAllScripts();
		if (_fileDialogMode == FileDialogMode.Backups) {
			_cachedBackups = Ic10ScriptLibrary.LoadBackups();
		} else if (_selectedScript != null) {
			string dir = _selectedScript.DirectoryName;
			_selectedScript = null;
			for (int i = 0; i < _cachedScripts.Count; i++) {
				if (string.Equals(_cachedScripts[i].DirectoryName, dir, StringComparison.OrdinalIgnoreCase)) {
					_selectedScript = _cachedScripts[i];
					break;
				}
			}
		}
		_lastFileListSig = string.Empty;
		_lastPreviewSig = string.Empty;
		_lastBreadcrumbSig = string.Empty;
		RefreshFilesTab();
	}

	/// <summary>Refreshes the address bar, directory listing, right-hand code preview, and footer status.</summary>
	private void RefreshFilesTab() {
		EnsureScriptCacheLoaded();
		ApplyDialogModeChrome();
		RefreshBreadcrumbs();
		RefreshFilesList();
		RefreshFilePreview();
	}

	private void RefreshBreadcrumbs() {
		if (_breadcrumbHost == null) return;
		bool isBackups = _fileDialogMode == FileDialogMode.Backups;
		if (_upFolderBtn != null) {
			_upFolderBtn.interactable = !isBackups && !string.IsNullOrEmpty(_currentFolder);
		}

		string sig = isBackups ? "BACKUPS" : $"SCRIPTS|{_currentFolder}";
		if (sig == _lastBreadcrumbSig) return;
		_lastBreadcrumbSig = sig;

		UiPrimitives.ClearChildren(_breadcrumbHost);

		if (isBackups) {
			AddBreadcrumbSegment("backups", targetFolder: null, isCurrent: true);
			return;
		}

		List<(string Label, string FolderPath)> crumbs = Ic10VirtualFileSystem.GetBreadcrumbs(_currentFolder, "scripts");
		for (int i = 0; i < crumbs.Count; i++) {
			if (i > 0) {
				TextMeshProUGUI sep = UiPrimitives.CreateLabel(
					_breadcrumbHost, "/", 11f, ScreenTheme.TextMuted, FontStyles.Normal);
				sep.raycastTarget = false;
				sep.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			}
			bool isLast = i == crumbs.Count - 1;
			string target = crumbs[i].FolderPath;
			AddBreadcrumbSegment(crumbs[i].Label, isLast ? null : target, isCurrent: isLast);
		}
	}

	private void AddBreadcrumbSegment(string label, string targetFolder, bool isCurrent) {
		if (targetFolder == null) {
			TextMeshProUGUI txt = UiPrimitives.CreateLabel(
				_breadcrumbHost,
				label,
				11.5f,
				isCurrent ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted,
				isCurrent ? FontStyles.Bold : FontStyles.Normal
			);
			txt.enableWordWrapping = false;
			txt.raycastTarget = false;
			txt.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			return;
		}

		GameObject segGo = UiPrimitives.CreateChild(
			_breadcrumbHost, $"Crumb_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
		Image bg = UiPrimitives.ConfigureSlicedImage(segGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		UiPrimitives.ConfigureButton(segGo.GetComponent<Button>(), bg, BreadcrumbButtonColors, () => NavigateToFolder(targetFolder));
		ScreenAudio.Attach(segGo);
		HorizontalLayoutGroup hlg = segGo.GetComponent<HorizontalLayoutGroup>();
		UiPrimitives.ConfigureHorizontalLayout(hlg, spacing: 0f, padding: new RectOffset(4, 4, 1, 1));
		segGo.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

		TextMeshProUGUI btnLbl = UiPrimitives.CreateLabel(
			segGo.transform, label, 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		btnLbl.enableWordWrapping = false;
		btnLbl.raycastTarget = false;
	}

	private void RefreshFilesList() {
		if (_fileListContent == null) return;

		bool isBackups = _fileDialogMode == FileDialogMode.Backups;
		string query = _fileSearchInput != null ? (_fileSearchInput.Value ?? string.Empty).Trim() : string.Empty;
		string selKey = isBackups
			? (_selectedBackup?.FilePath ?? string.Empty)
			: (_selectedScript?.DirectoryName ?? string.Empty);
		string sig = $"{(int)_fileDialogMode}|{_currentFolder}|{query}|{selKey}|{_cachedScripts.Count}|{_cachedBackups.Count}";
		if (sig == _lastFileListSig) {
			RefreshFooterSummary(folderCount: -1, itemCount: -1);
			return;
		}
		_lastFileListSig = sig;

		UiPrimitives.ClearChildren(_fileListContent);

		if (isBackups) {
			int shown = 0;
			for (int i = 0; i < _cachedBackups.Count; i++) {
				Ic10BackupEntry bk = _cachedBackups[i];
				if (query.Length > 0 && bk.DisplayLabel.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) {
					continue;
				}
				shown++;
				Ic10BackupEntry captured = bk;
				bool isSel = _selectedBackup != null && _selectedBackup.FilePath == bk.FilePath;
				CreateBrowserRow(
					_fileListContent,
					ScreenAssets.HistoryClock,
					bk.FullTitle,
					bk.StampText,
					selected: isSel,
					bold: false,
					onClick: () => OnBackupRowClicked(captured)
				);
			}
			if (shown == 0) {
				CreateMutedHint(_fileListContent, query.Length > 0 ? "No matching backups" : "No backups yet");
			}
			RefreshFooterSummary(0, shown);
			return;
		}

		var (folders, scripts) = Ic10ScriptLibrary.Browse(_cachedScripts, _currentFolder, query);

		if (query.Length == 0 && !string.IsNullOrEmpty(_currentFolder)) {
			CreateBrowserRow(
				_fileListContent,
				ScreenAssets.ArrowUp,
				"..",
				string.Empty,
				selected: false,
				bold: true,
				onClick: OnFolderUpClicked
			);
		}

		for (int i = 0; i < folders.Count; i++) {
			Ic10FolderEntry folder = folders[i];
			string targetPath = folder.FullPath;
			string countMeta = folder.ScriptCount > 0 ? folder.ScriptCount.ToString() : string.Empty;
			CreateBrowserRow(
				_fileListContent,
				ScreenAssets.Folder,
				folder.Name,
				countMeta,
				selected: false,
				bold: true,
				onClick: () => OnFolderRowClicked(targetPath)
			);
		}

		for (int i = 0; i < scripts.Count; i++) {
			Ic10ScriptEntry entry = scripts[i];
			Ic10ScriptEntry captured = entry;
			bool isSel = _selectedScript != null && _selectedScript.DirectoryName == entry.DirectoryName;
			string label = query.Length == 0 ? entry.DisplayName : entry.FullTitle;
			CreateBrowserRow(
				_fileListContent,
				ScreenAssets.Document,
				label,
				$"{entry.LineCount}L",
				selected: isSel,
				bold: false,
				onClick: () => OnScriptRowClicked(captured)
			);
		}

		if (folders.Count == 0 && scripts.Count == 0) {
			CreateMutedHint(_fileListContent, query.Length > 0 ? "No matching scripts" : "Empty folder");
		}
		RefreshFooterSummary(folders.Count, scripts.Count);
	}

	private static void CreateBrowserRow(
		Transform parent,
		Sprite icon,
		string labelText,
		string rightMeta,
		bool selected,
		bool bold,
		Action onClick
	) {
		GameObject row = UiPrimitives.CreateChild(
			parent, $"Row_{labelText}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(row.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		UiPrimitives.ConfigureButton(
			row.GetComponent<Button>(),
			bg,
			selected ? ScreenTheme.InteractiveColors(ScreenVariant.Light) : BrowserRowColors,
			onClick
		);
		ScreenAudio.Attach(row);
		UiPrimitives.SetFixedHeight(row.GetComponent<LayoutElement>(), 24f, flexibleWidth: 1f);

		GameObject iconGo = UiPrimitives.CreateChild(row.transform, "Icon", typeof(RectTransform), typeof(Image));
		RectTransform iconRt = iconGo.GetComponent<RectTransform>();
		iconRt.anchorMin = new Vector2(0f, 0.5f);
		iconRt.anchorMax = new Vector2(0f, 0.5f);
		iconRt.pivot = new Vector2(0.5f, 0.5f);
		iconRt.anchoredPosition = new Vector2(13f, 0f);
		iconRt.sizeDelta = new Vector2(14f, 14f);
		Image iconImg = iconGo.GetComponent<Image>();
		iconImg.sprite = icon;
		iconImg.preserveAspect = true;
		iconImg.raycastTarget = false;
		iconImg.color = selected
			? ScreenTheme.TextDark
			: (bold ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted);

		float rightPad = string.IsNullOrEmpty(rightMeta) ? 8f : 58f;
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
			row.transform,
			labelText,
			11.5f,
			selected ? ScreenTheme.TextDark : ScreenTheme.TextPrimary,
			bold ? FontStyles.Bold : FontStyles.Normal
		);
		lbl.enableWordWrapping = false;
		lbl.overflowMode = TextOverflowModes.Ellipsis;
		lbl.raycastTarget = false;
		UiPrimitives.StretchFull(lbl.rectTransform, new Vector2(26f, 1f), new Vector2(-rightPad, -1f));

		if (!string.IsNullOrEmpty(rightMeta)) {
			TextMeshProUGUI meta = UiPrimitives.CreateLabel(
				row.transform,
				rightMeta,
				10.5f,
				selected ? ScreenTheme.TextDark : ScreenTheme.TextMuted,
				FontStyles.Normal
			);
			meta.alignment = TextAlignmentOptions.MidlineRight;
			meta.enableWordWrapping = false;
			meta.raycastTarget = false;
			RectTransform metaRt = meta.rectTransform;
			metaRt.anchorMin = new Vector2(1f, 0f);
			metaRt.anchorMax = new Vector2(1f, 1f);
			metaRt.offsetMin = new Vector2(-56f, 1f);
			metaRt.offsetMax = new Vector2(-6f, -1f);
		}
	}

	private int _lastFolderCount;
	private int _lastItemCount;

	private void RefreshFooterSummary(int folderCount, int itemCount) {
		if (folderCount >= 0) _lastFolderCount = folderCount;
		if (itemCount >= 0) _lastItemCount = itemCount;
		if (_filesStatusLabel == null) return;

		if (!string.IsNullOrEmpty(_transientFilesNotice) && Time.unscaledTime <= _transientFilesNoticeExpiry) {
			_filesStatusLabel.text = _transientFilesNotice;
			return;
		}

		if (_fileDialogMode == FileDialogMode.Backups) {
			_filesStatusLabel.text = _lastItemCount == 1 ? "1 backup" : $"{_lastItemCount} backups";
			return;
		}

		string foldersPart = _lastFolderCount == 0
			? string.Empty
			: (_lastFolderCount == 1 ? "1 folder" : $"{_lastFolderCount} folders");
		string scriptsPart = _lastItemCount == 1 ? "1 script" : $"{_lastItemCount} scripts";
		_filesStatusLabel.text = foldersPart.Length > 0 ? $"{foldersPart}, {scriptsPart}" : scriptsPart;
	}

	private void RefreshFilePreview() {
		bool isBackups = _fileDialogMode == FileDialogMode.Backups;
		string previewKey = isBackups
			? $"B:{_selectedBackup?.FilePath ?? string.Empty}"
			: $"S:{(int)_fileDialogMode}:{_selectedScript?.DirectoryName ?? string.Empty}:{_selectedScript?.FullTitle ?? string.Empty}:{_selectedScript?.Instructions?.GetHashCode() ?? 0}";
		if (previewKey == _lastPreviewSig) return;
		_lastPreviewSig = previewKey;

		if (isBackups) {
			bool hasBk = _selectedBackup != null;
			if (_filePreviewTitle != null) {
				_filePreviewTitle.text = hasBk ? _selectedBackup.FullTitle : "Select a backup";
			}
			if (_filePreviewMeta != null) {
				_filePreviewMeta.text = hasBk ? $"{_selectedBackup.StampText}  {_selectedBackup.LineCount}L" : string.Empty;
			}
			SetPreviewCode(hasBk ? _selectedBackup.Instructions : null, "Select a backup snapshot to preview");
			_fileRenameBtn?.gameObject.SetActive(false);
			_fileDeleteBtn?.gameObject.SetActive(false);
			if (_primaryOpenBtn != null) {
				_primaryOpenBtn.interactable = hasBk;
			}
			return;
		}

		bool hasSel = _selectedScript != null;
		if (_filePreviewTitle != null) {
			_filePreviewTitle.text = hasSel ? _selectedScript.DisplayName : "No file selected";
		}
		if (_filePreviewMeta != null) {
			_filePreviewMeta.text = hasSel ? $"{_selectedScript.LineCount} lines" : string.Empty;
		}
		SetPreviewCode(hasSel ? _selectedScript.Instructions : null, "Select a script to preview");

		_fileRenameBtn?.gameObject.SetActive(hasSel);
		_fileDeleteBtn?.gameObject.SetActive(hasSel);
		if (_primaryOpenBtn != null) {
			_primaryOpenBtn.interactable = hasSel;
		}
	}

	private void SetPreviewCode(string code, string emptyHint) {
		if (_filePreviewCode == null || _filePreviewLineNumbers == null) return;
		if (code == null) {
			_filePreviewLineNumbers.text = string.Empty;
			_filePreviewCode.color = ScreenTheme.TextMuted;
			_filePreviewCode.text = emptyHint;
		} else {
			_filePreviewLineNumbers.text = Ic10SyntaxHighlighter.BuildLineNumbers(code);
			_filePreviewCode.color = ScreenTheme.TextPrimary;
			_filePreviewCode.text = "<mspace=0.56em>" + Ic10SyntaxHighlighter.Highlight(code) + "</mspace>";
		}
		if (_filePreviewScroll != null) {
			_filePreviewScroll.verticalNormalizedPosition = 1f;
		}
	}

	private void NavigateToFolder(string targetFolder) {
		_currentFolder = Ic10VirtualFileSystem.NormalizeFolderPath(targetFolder);
		_selectedScript = null;
		_lastClickedItemKey = string.Empty;
		_lastFolderNavTime = Time.unscaledTime;
		if (_fileListScroll != null) {
			_fileListScroll.verticalNormalizedPosition = 1f;
		}
		_lastFileListSig = string.Empty;
		RefreshFilesTab();
	}

	private void OnFolderRowClicked(string targetFolder) {
		if (Time.unscaledTime - _lastFolderNavTime < FolderTransitionGuardWindow) return;
		NavigateToFolder(targetFolder);
	}

	private void OnFolderUpClicked() {
		if (_fileDialogMode == FileDialogMode.Backups || string.IsNullOrEmpty(_currentFolder)) return;
		int lastSlash = _currentFolder.LastIndexOf('/');
		string parent = lastSlash >= 0 ? _currentFolder.Substring(0, lastSlash) : string.Empty;
		NavigateToFolder(parent);
	}

	private void OnScriptRowClicked(Ic10ScriptEntry entry) {
		if (entry == null || Time.unscaledTime - _lastFolderNavTime < FolderTransitionGuardWindow) return;

		float now = Time.unscaledTime;
		string key = "S:" + entry.DirectoryName;
		bool isDouble = key == _lastClickedItemKey && (now - _lastItemClickTime) <= BrowserDoubleClickWindow;
		_lastClickedItemKey = key;
		_lastItemClickTime = now;

		_selectedScript = entry;
		if (_fileDialogMode == FileDialogMode.SaveAs && _saveNameInput != null) {
			_saveNameInput.SetValue(entry.DisplayName, notify: false);
			if (_saveStatusLabel != null) _saveStatusLabel.text = string.Empty;
		}

		_lastFileListSig = string.Empty;
		RefreshFilesTab();

		if (isDouble) {
			_lastClickedItemKey = string.Empty;
			if (_fileDialogMode == FileDialogMode.SaveAs) {
				OnSaveAsConfirmClicked();
			} else {
				OnPrimaryOpenOrRestoreClicked();
			}
		}
	}

	private void OnBackupRowClicked(Ic10BackupEntry backup) {
		if (backup == null) return;

		float now = Time.unscaledTime;
		string key = "B:" + backup.FilePath;
		bool isDouble = key == _lastClickedItemKey && (now - _lastItemClickTime) <= BrowserDoubleClickWindow;
		_lastClickedItemKey = key;
		_lastItemClickTime = now;

		_selectedBackup = backup;
		_lastFileListSig = string.Empty;
		RefreshFilesTab();

		if (isDouble) {
			_lastClickedItemKey = string.Empty;
			OnPrimaryOpenOrRestoreClicked();
		}
	}

	private void OnNewFolderClicked() {
		if (_fileDialogMode == FileDialogMode.Backups) return;
		TextPromptModal.Show(
			"New Folder",
			string.Empty,
			rawName => {
				if (!Ic10ScriptLibrary.CreateFolder(_currentFolder, rawName, out string createdPath, out string err)) {
					SetFilesNotice(err);
					return;
				}
				NavigateToFolder(createdPath);
			},
			placeholder: "Folder name...",
			characterLimit: 36,
			owner: _pcmBoard
		);
	}

	private void OnToggleBackupsModeClicked() {
		EnterFileDialogMode(_fileDialogMode == FileDialogMode.Backups ? FileDialogMode.Open : FileDialogMode.Backups);
	}

	private void OnPrimaryOpenOrRestoreClicked() {
		string code;
		string name;
		string dirName;

		if (_fileDialogMode == FileDialogMode.Backups) {
			if (_selectedBackup == null) return;
			code = _selectedBackup.Instructions;
			name = _selectedBackup.FullTitle;
			dirName = null;
		} else {
			if (_selectedScript == null) return;
			code = _selectedScript.Instructions;
			name = _selectedScript.FullTitle;
			dirName = _selectedScript.DirectoryName;
		}

		_currentBufferName = name;
		_currentScriptDirName = dirName;
		_savedBufferSnapshot = code;
		_lastBoardCode = code;
		_codeInput?.SetValue(code, notify: false);
		_pcmBoard?.SetSourceCode(code);
		_pcmBoard?.SendUpdate();
		RefreshLineNumbers();
		RefreshActiveFileHeader();
		_lastBudgetSig = string.Empty;
		SetStatusMessage(_fileDialogMode == FileDialogMode.Backups ? $"Restored {name}" : $"Opened {name}", 3f);
		CloseFilesView();
	}

	private void OnSaveAsConfirmClicked() {
		string typed = _saveNameInput != null ? _saveNameInput.Value : string.Empty;
		if (!Ic10VirtualFileSystem.ResolveSavePath(_currentFolder, typed, _cachedScripts, out string fullTitle, out Ic10ScriptEntry existing, out string err)) {
			if (_saveStatusLabel != null) _saveStatusLabel.text = err;
			return;
		}

		if (existing != null) {
			ConfirmModal.Push(new ConfirmModal.Request {
				Title = "REPLACE SCRIPT",
				Message = $"Replace '{existing.DisplayName}'? A backup copy is saved automatically.",
				Button1Text = "REPLACE",
				Button1Style = ButtonStyle.Primary,
				Button1Action = () => ExecuteSaveAs(fullTitle, existing),
				Button2Text = "CANCEL",
				Button2Style = ButtonStyle.Default,
				CloseOnEscape = true
			});
			return;
		}

		ExecuteSaveAs(fullTitle, existing: null);
	}

	private void ExecuteSaveAs(string fullTitle, Ic10ScriptEntry existing) {
		string code = _codeInput != null ? _codeInput.Value : string.Empty;
		if (!Ic10ScriptLibrary.SaveScript(
			fullTitle,
			code,
			existing?.DirectoryName,
			out string savedDirName,
			out string error,
			existingDescription: existing?.Description,
			existingAuthor: existing?.Author)) {
			if (_saveStatusLabel != null) _saveStatusLabel.text = error;
			return;
		}

		_currentBufferName = fullTitle;
		_currentScriptDirName = savedDirName;
		_savedBufferSnapshot = code;
		Ic10VirtualFileSystem.SplitVirtualPath(fullTitle, out string savedFolder, out string leafName);
		_currentFolder = savedFolder;
		RefreshActiveFileHeader();
		SetStatusMessage($"Saved {leafName}", 2.5f);
		CloseFilesView();
	}

	private void OnRenameSelectedFileClicked() {
		if (_selectedScript == null) return;
		Ic10ScriptEntry target = _selectedScript;
		TextPromptModal.Show(
			"Rename Script",
			target.FullTitle,
			rawNew => {
				if (!Ic10VirtualFileSystem.ResolveRenamePath(target, rawNew, _cachedScripts, out string newTitle, out string err)) {
					SetFilesNotice(err);
					return;
				}
				if (string.Equals(newTitle, target.FullTitle, StringComparison.Ordinal)) return;
				if (!Ic10ScriptLibrary.RenameScript(target, newTitle, out string saveErr)) {
					SetFilesNotice(saveErr);
					return;
				}

				if (string.Equals(_currentScriptDirName, target.DirectoryName, StringComparison.OrdinalIgnoreCase)) {
					_currentBufferName = newTitle;
					RefreshActiveFileHeader();
				}
				Ic10VirtualFileSystem.SplitVirtualPath(newTitle, out string destFolder, out string destLeaf);
				_currentFolder = destFolder;
				SetFilesNotice($"Renamed to {destLeaf}");
				ReloadScriptsFromDisk();
			},
			placeholder: "Folder/Script name...",
			characterLimit: 48,
			owner: _pcmBoard,
			selectAll: true
		);
	}

	private void OnDeleteSelectedFileClicked() {
		if (_selectedScript == null) return;
		Ic10ScriptEntry target = _selectedScript;
		ConfirmModal.Push(new ConfirmModal.Request {
			Title = "DELETE SCRIPT",
			Message = $"Delete '{target.DisplayName}'? A copy will remain in Backups.",
			Button1Text = "DELETE",
			Button1Style = ButtonStyle.Primary,
			Button1Action = () => {
				if (!Ic10ScriptLibrary.DeleteScript(target, out string error)) {
					SetFilesNotice(error);
					return;
				}
				if (string.Equals(_currentScriptDirName, target.DirectoryName, StringComparison.OrdinalIgnoreCase)) {
					_currentScriptDirName = null;
					RefreshActiveFileHeader();
				}
				_selectedScript = null;
				SetFilesNotice($"Deleted {target.DisplayName}");
				ReloadScriptsFromDisk();
			},
			Button2Text = "CANCEL",
			Button2Style = ButtonStyle.Default,
			CloseOnEscape = true
		});
	}

	private void SetFilesNotice(string text) {
		_transientFilesNotice = text ?? string.Empty;
		_transientFilesNoticeExpiry = Time.unscaledTime + 4f;
		if (_filesStatusLabel != null) {
			_filesStatusLabel.text = _transientFilesNotice;
		}
	}

	/// <summary>Blurs inline filter and save-name inputs when leaving the console.</summary>
	private void BlurFilesTabInputs() {
		_fileSearchInput?.Blur();
		_saveNameInput?.Blur();
	}
}
