// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Active file dialog presentation mode for the IC10 script browser.</summary>
internal enum Ic10FileDialogMode {
	Open,
	SaveAs,
	Backups
}

/// <summary>Callbacks exposed by <see cref="ProgrammableChipFilesDialog"/> to its parent adapter.</summary>
internal sealed class FilesDialogCallbacks {
	public Func<string> GetBufferCode;
	public Func<string> GetBufferName;
	public Func<string> GetScriptDirName;
	public Action<string, string, string, bool> OnScriptOpened;
	public Action<string, string, string, string> OnScriptSaved;
	public Action<string, string> OnActiveScriptRenamed;
	public Action<string> OnActiveScriptDeleted;
	public Action OnClosed;
}

/// <summary>
/// Workstation file browser and Open / Save As / Backups dialog for <see cref="ProgrammableChipMotherboardAdapter"/>.
/// </summary>
internal sealed class ProgrammableChipFilesDialog {
	private const float BrowserDoubleClickWindow = 0.35f;
	private const float FolderTransitionGuardWindow = 0.30f;

	private readonly ProgrammableChipMotherboard _pcmBoard;
	private readonly FilesDialogCallbacks _callbacks;

	private readonly GameObject _root;
	private readonly Button _upFolderBtn;
	private readonly RectTransform _breadcrumbHost;
	private readonly Button _newFolderBtn;
	private readonly ScreenInlineInput _fileSearchInput;
	private readonly ScrollRect _fileListScroll;
	private readonly RectTransform _fileListContent;
	private readonly ProgrammableChipFilesPreviewPane _previewPane;
	private readonly GameObject _browseFooterRow;
	private readonly TextMeshProUGUI _filesStatusLabel;
	private readonly Button _backupsSwitchBtn;
	private readonly Button _primaryOpenBtn;
	private readonly GameObject _saveFooterRow;
	private readonly ScreenInlineInput _saveNameInput;
	private readonly TextMeshProUGUI _saveStatusLabel;

	private List<Ic10ScriptEntry> _cachedScripts = new();
	private List<Ic10BackupEntry> _cachedBackups = new();
	private bool _scriptsLoaded;

	private Ic10FileDialogMode _mode = Ic10FileDialogMode.Open;
	private string _currentFolder = string.Empty;
	private Ic10ScriptEntry _selectedScript;
	private Ic10BackupEntry _selectedBackup;

	private string _lastClickedItemKey = string.Empty;
	private float _lastItemClickTime = -10f;
	private float _lastFolderNavTime = -10f;
	private int _lastFolderCount;
	private int _lastItemCount;
	private string _transientNotice = string.Empty;
	private float _transientNoticeExpiry;
	private string _lastFileListSig = string.Empty;
	private string _lastBreadcrumbSig = string.Empty;

	public ProgrammableChipFilesDialog(
		ProgrammableChipMotherboard pcmBoard,
		RectTransform parent,
		FilesDialogCallbacks callbacks
	) {
		_pcmBoard = pcmBoard;
		_callbacks = callbacks;

		var built = ProgrammableChipFilesBuilder.Build(parent, this, callbacks.OnClosed);
		_root = built.Root;
		_upFolderBtn = built.UpFolderBtn;
		_breadcrumbHost = built.BreadcrumbHost;
		_newFolderBtn = built.NewFolderBtn;
		_fileSearchInput = built.SearchInput;
		_fileListScroll = built.FileListScroll;
		_fileListContent = built.FileListContent;
		_previewPane = built.PreviewPane;
		_browseFooterRow = built.BrowseFooterRow;
		_filesStatusLabel = built.FilesStatusLabel;
		_backupsSwitchBtn = built.BackupsSwitchBtn;
		_primaryOpenBtn = built.PrimaryOpenBtn;
		_saveFooterRow = built.SaveFooterRow;
		_saveNameInput = built.SaveNameInput;
		_saveStatusLabel = built.SaveStatusLabel;
		_root.SetActive(false);
	}

	public void SetActive(bool active) => _root?.SetActive(active);

	public void BlurInputs() {
		_fileSearchInput?.Blur();
		_saveNameInput?.Blur();
	}

	public List<Ic10ScriptEntry> EnsureScriptCacheLoaded() {
		if (!_scriptsLoaded) {
			_scriptsLoaded = true;
			_cachedScripts = Ic10ScriptLibrary.LoadAllScripts();
		}
		return _cachedScripts;
	}

	public void EnterMode(Ic10FileDialogMode mode) {
		_mode = mode;
		_transientNotice = string.Empty;
		_lastFileListSig = string.Empty;
		_previewPane.Invalidate();
		_lastBreadcrumbSig = string.Empty;

		if (_fileSearchInput != null && !string.IsNullOrEmpty(_fileSearchInput.Value)) {
			_fileSearchInput.SetValue(string.Empty, notify: false);
		}

		_cachedScripts = Ic10ScriptLibrary.LoadAllScripts();
		_scriptsLoaded = true;

		if (mode == Ic10FileDialogMode.Backups) {
			_cachedBackups = Ic10ScriptLibrary.LoadBackups();
			_selectedBackup = _cachedBackups.Count > 0 ? _cachedBackups[0] : null;
		} else {
			SyncSelectionWithActiveBuffer(populateSaveInput: mode == Ic10FileDialogMode.SaveAs);
		}

		ApplyDialogModeChrome();
		Refresh();

		if (mode == Ic10FileDialogMode.SaveAs && _saveNameInput != null) {
			_saveNameInput.Focus(selectAllOnFocus: true);
		}
	}

	public void Refresh() {
		EnsureScriptCacheLoaded();
		ApplyDialogModeChrome();
		RefreshBreadcrumbs();
		RefreshFilesList();
		_previewPane.Refresh(_mode, _selectedScript, _selectedBackup, _primaryOpenBtn);
	}

	internal void OnSearchChanged() {
		_lastFileListSig = string.Empty;
		RefreshFilesList();
	}

	internal void OnFolderUpClicked() {
		if (_mode == Ic10FileDialogMode.Backups || string.IsNullOrEmpty(_currentFolder)) {
			return;
		}
		int lastSlash = _currentFolder.LastIndexOf('/');
		string parent = lastSlash >= 0 ? _currentFolder.Substring(0, lastSlash) : string.Empty;
		NavigateToFolder(parent);
	}

	internal void OnNewFolderClicked() {
		if (_mode == Ic10FileDialogMode.Backups) {
			return;
		}
		ProgrammableChipFileModals.PromptNewFolder(_pcmBoard, rawName => {
			if (!Ic10ScriptLibrary.CreateFolder(_currentFolder, rawName, out string createdPath, out string err)) {
				SetNotice(err);
				return;
			}
			NavigateToFolder(createdPath);
		});
	}

	internal void OnToggleBackupsModeClicked() =>
		EnterMode(_mode == Ic10FileDialogMode.Backups ? Ic10FileDialogMode.Open : Ic10FileDialogMode.Backups);

	internal void OnPrimaryOpenOrRestoreClicked() {
		bool isBackups = _mode == Ic10FileDialogMode.Backups;
		if (isBackups) {
			if (_selectedBackup == null) {
				return;
			}
			_callbacks.OnScriptOpened(_selectedBackup.Instructions, _selectedBackup.FullTitle, null, true);
			return;
		}

		if (_selectedScript == null) {
			return;
		}
		_callbacks.OnScriptOpened(_selectedScript.Instructions, _selectedScript.FullTitle, _selectedScript.DirectoryName, false);
	}

	internal void OnSaveAsConfirmClicked() {
		string typed = _saveNameInput != null ? _saveNameInput.Value : string.Empty;
		if (!Ic10VirtualFileSystem.ResolveSavePath(_currentFolder, typed, _cachedScripts, out string fullTitle, out Ic10ScriptEntry existing, out string err)) {
			if (_saveStatusLabel != null) {
				_saveStatusLabel.text = err;
			}
			return;
		}

		if (existing != null) {
			ProgrammableChipFileModals.ConfirmOverwrite(existing.DisplayName, () => ExecuteSaveAs(fullTitle, existing));
			return;
		}

		ExecuteSaveAs(fullTitle, existing: null);
	}

	internal void OnRenameSelectedFileClicked() {
		if (_selectedScript == null) {
			return;
		}
		Ic10ScriptEntry target = _selectedScript;
		ProgrammableChipFileModals.PromptRename(_pcmBoard, target.FullTitle, rawNew => ExecuteRename(target, rawNew));
	}

	internal void OnDeleteSelectedFileClicked() {
		if (_selectedScript == null) {
			return;
		}
		Ic10ScriptEntry target = _selectedScript;
		ProgrammableChipFileModals.ConfirmDelete(target.DisplayName, () => ExecuteDelete(target));
	}

	private void SyncSelectionWithActiveBuffer(bool populateSaveInput) {
		Ic10ScriptEntry active = FindScriptByDirectory(_callbacks.GetScriptDirName());
		if (active != null) {
			_currentFolder = active.FolderPath;
			_selectedScript = active;
			if (populateSaveInput) {
				_saveNameInput?.SetValue(active.DisplayName, notify: false);
			}
			return;
		}

		if (populateSaveInput) {
			_saveNameInput?.SetValue(ResolveFallbackSaveName(_callbacks.GetBufferName()), notify: false);
		}
	}

	private Ic10ScriptEntry FindScriptByDirectory(string dirName) {
		if (string.IsNullOrEmpty(dirName)) {
			return null;
		}
		for (int i = 0; i < _cachedScripts.Count; i++) {
			if (string.Equals(_cachedScripts[i].DirectoryName, dirName, StringComparison.OrdinalIgnoreCase)) {
				return _cachedScripts[i];
			}
		}
		return null;
	}

	private static string ResolveFallbackSaveName(string bufferName) {
		if (string.IsNullOrEmpty(bufferName) || bufferName == "Buffer") {
			return string.Empty;
		}
		Ic10VirtualFileSystem.SplitVirtualPath(bufferName, out _, out string leaf);
		return leaf;
	}

	private void ApplyDialogModeChrome() {
		bool isBackups = _mode == Ic10FileDialogMode.Backups;
		bool isSave = _mode == Ic10FileDialogMode.SaveAs;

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

	private void ReloadScriptsFromDisk() {
		_scriptsLoaded = true;
		_cachedScripts = Ic10ScriptLibrary.LoadAllScripts();
		if (_mode == Ic10FileDialogMode.Backups) {
			_cachedBackups = Ic10ScriptLibrary.LoadBackups();
		} else if (_selectedScript != null) {
			_selectedScript = FindScriptByDirectory(_selectedScript.DirectoryName);
		}
		_lastFileListSig = string.Empty;
		_previewPane.Invalidate();
		_lastBreadcrumbSig = string.Empty;
		Refresh();
	}

	private void RefreshBreadcrumbs() {
		if (_breadcrumbHost == null) {
			return;
		}
		bool isBackups = _mode == Ic10FileDialogMode.Backups;
		if (_upFolderBtn != null) {
			_upFolderBtn.interactable = !isBackups && !string.IsNullOrEmpty(_currentFolder);
		}

		string sig = isBackups ? "BACKUPS" : $"SCRIPTS|{_currentFolder}";
		if (sig == _lastBreadcrumbSig) {
			return;
		}
		_lastBreadcrumbSig = sig;
		ProgrammableChipFilesListPopulator.RebuildBreadcrumbs(_breadcrumbHost, isBackups, _currentFolder, NavigateToFolder);
	}

	private void RefreshFilesList() {
		if (_fileListContent == null) {
			return;
		}

		bool isBackups = _mode == Ic10FileDialogMode.Backups;
		string query = ReadSearchQuery();
		string sig = $"{(int)_mode}|{_currentFolder}|{query}|{ResolveSelectionKey(isBackups)}|{_cachedScripts.Count}|{_cachedBackups.Count}";
		if (sig == _lastFileListSig) {
			RefreshFooterSummary(-1, -1);
			return;
		}
		_lastFileListSig = sig;

		if (isBackups) {
			int shown = ProgrammableChipFilesListPopulator.PopulateBackupRows(
				_fileListContent, _cachedBackups, _selectedBackup, query, OnBackupRowClicked);
			RefreshFooterSummary(0, shown);
		} else {
			var (folderCount, scriptCount) = ProgrammableChipFilesListPopulator.PopulateScriptAndFolderRows(
				_fileListContent, _cachedScripts, _selectedScript, _currentFolder, query, OnFolderUpClicked, OnFolderRowClicked, OnScriptRowClicked);
			RefreshFooterSummary(folderCount, scriptCount);
		}
	}

	private string ReadSearchQuery() =>
		_fileSearchInput != null ? (_fileSearchInput.Value ?? string.Empty).Trim() : string.Empty;

	private string ResolveSelectionKey(bool isBackups) {
		if (isBackups) {
			return _selectedBackup?.FilePath ?? string.Empty;
		}
		return _selectedScript?.DirectoryName ?? string.Empty;
	}

	private void RefreshFooterSummary(int folderCount, int itemCount) {
		if (folderCount >= 0) _lastFolderCount = folderCount;
		if (itemCount >= 0) _lastItemCount = itemCount;
		if (_filesStatusLabel == null) {
			return;
		}
		if (!string.IsNullOrEmpty(_transientNotice) && Time.unscaledTime <= _transientNoticeExpiry) {
			_filesStatusLabel.text = _transientNotice;
			return;
		}
		_filesStatusLabel.text = FormatFooterCountSummary(_mode == Ic10FileDialogMode.Backups, _lastFolderCount, _lastItemCount);
	}

	private static string FormatFooterCountSummary(bool isBackups, int folderCount, int itemCount) {
		if (isBackups) {
			return itemCount == 1 ? "1 backup" : $"{itemCount} backups";
		}
		string scriptsPart = itemCount == 1 ? "1 script" : $"{itemCount} scripts";
		if (folderCount <= 0) {
			return scriptsPart;
		}
		string foldersPart = folderCount == 1 ? "1 folder" : $"{folderCount} folders";
		return $"{foldersPart}, {scriptsPart}";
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
		Refresh();
	}

	private void OnFolderRowClicked(string targetFolder) {
		if (Time.unscaledTime - _lastFolderNavTime < FolderTransitionGuardWindow) {
			return;
		}
		NavigateToFolder(targetFolder);
	}

	private void OnScriptRowClicked(Ic10ScriptEntry entry) {
		if (entry == null || Time.unscaledTime - _lastFolderNavTime < FolderTransitionGuardWindow) {
			return;
		}

		bool isDouble = TrackDoubleClick("S:" + entry.DirectoryName);
		_selectedScript = entry;
		if (_mode == Ic10FileDialogMode.SaveAs && _saveNameInput != null) {
			_saveNameInput.SetValue(entry.DisplayName, notify: false);
			if (_saveStatusLabel != null) _saveStatusLabel.text = string.Empty;
		}

		_lastFileListSig = string.Empty;
		Refresh();

		if (isDouble) {
			if (_mode == Ic10FileDialogMode.SaveAs) {
				OnSaveAsConfirmClicked();
			} else {
				OnPrimaryOpenOrRestoreClicked();
			}
		}
	}

	private void OnBackupRowClicked(Ic10BackupEntry backup) {
		if (backup == null) {
			return;
		}
		bool isDouble = TrackDoubleClick("B:" + backup.FilePath);
		_selectedBackup = backup;
		_lastFileListSig = string.Empty;
		Refresh();

		if (isDouble) {
			OnPrimaryOpenOrRestoreClicked();
		}
	}

	private bool TrackDoubleClick(string key) {
		float now = Time.unscaledTime;
		bool isDouble = key == _lastClickedItemKey && (now - _lastItemClickTime) <= BrowserDoubleClickWindow;
		_lastClickedItemKey = isDouble ? string.Empty : key;
		_lastItemClickTime = now;
		return isDouble;
	}

	private void ExecuteSaveAs(string fullTitle, Ic10ScriptEntry existing) {
		string code = _callbacks.GetBufferCode();
		if (!Ic10ScriptLibrary.SaveScript(
			fullTitle,
			code,
			existing?.DirectoryName,
			out string savedDirName,
			out string error,
			existingDescription: existing?.Description,
			existingAuthor: existing?.Author)) {
			if (_saveStatusLabel != null) {
				_saveStatusLabel.text = error;
			}
			return;
		}

		Ic10VirtualFileSystem.SplitVirtualPath(fullTitle, out string savedFolder, out string leafName);
		_currentFolder = savedFolder;
		_callbacks.OnScriptSaved(fullTitle, savedDirName, code, leafName);
	}

	private void ExecuteRename(Ic10ScriptEntry target, string rawNew) {
		if (!Ic10VirtualFileSystem.ResolveRenamePath(target, rawNew, _cachedScripts, out string newTitle, out string err)) {
			SetNotice(err);
			return;
		}
		if (string.Equals(newTitle, target.FullTitle, StringComparison.Ordinal)) {
			return;
		}
		if (!Ic10ScriptLibrary.RenameScript(target, newTitle, out string saveErr)) {
			SetNotice(saveErr);
			return;
		}

		_callbacks.OnActiveScriptRenamed(target.DirectoryName, newTitle);
		Ic10VirtualFileSystem.SplitVirtualPath(newTitle, out string destFolder, out string destLeaf);
		_currentFolder = destFolder;
		SetNotice($"Renamed to {destLeaf}");
		ReloadScriptsFromDisk();
	}

	private void ExecuteDelete(Ic10ScriptEntry target) {
		if (!Ic10ScriptLibrary.DeleteScript(target, out string error)) {
			SetNotice(error);
			return;
		}
		_callbacks.OnActiveScriptDeleted(target.DirectoryName);
		_selectedScript = null;
		SetNotice($"Deleted {target.DisplayName}");
		ReloadScriptsFromDisk();
	}

	private void SetNotice(string text) {
		_transientNotice = text ?? string.Empty;
		_transientNoticeExpiry = Time.unscaledTime + 4f;
		if (_filesStatusLabel != null) {
			_filesStatusLabel.text = _transientNotice;
		}
	}
}

/// <summary>Dialog shell and address-bar builder for <see cref="ProgrammableChipFilesDialog"/>.</summary>
internal static class ProgrammableChipFilesBuilder {
	public readonly struct BuiltFilesDialog {
		public readonly GameObject Root;
		public readonly Button UpFolderBtn;
		public readonly RectTransform BreadcrumbHost;
		public readonly Button NewFolderBtn;
		public readonly ScreenInlineInput SearchInput;
		public readonly ScrollRect FileListScroll;
		public readonly RectTransform FileListContent;
		public readonly ProgrammableChipFilesPreviewPane PreviewPane;
		public readonly GameObject BrowseFooterRow;
		public readonly TextMeshProUGUI FilesStatusLabel;
		public readonly Button BackupsSwitchBtn;
		public readonly Button PrimaryOpenBtn;
		public readonly GameObject SaveFooterRow;
		public readonly ScreenInlineInput SaveNameInput;
		public readonly TextMeshProUGUI SaveStatusLabel;

		public BuiltFilesDialog(
			GameObject root,
			Button upFolderBtn,
			RectTransform breadcrumbHost,
			Button newFolderBtn,
			ScreenInlineInput searchInput,
			ScrollRect fileListScroll,
			RectTransform fileListContent,
			ProgrammableChipFilesPreviewPane previewPane,
			GameObject browseFooterRow,
			TextMeshProUGUI filesStatusLabel,
			Button backupsSwitchBtn,
			Button primaryOpenBtn,
			GameObject saveFooterRow,
			ScreenInlineInput saveNameInput,
			TextMeshProUGUI saveStatusLabel
		) {
			Root = root;
			UpFolderBtn = upFolderBtn;
			BreadcrumbHost = breadcrumbHost;
			NewFolderBtn = newFolderBtn;
			SearchInput = searchInput;
			FileListScroll = fileListScroll;
			FileListContent = fileListContent;
			PreviewPane = previewPane;
			BrowseFooterRow = browseFooterRow;
			FilesStatusLabel = filesStatusLabel;
			BackupsSwitchBtn = backupsSwitchBtn;
			PrimaryOpenBtn = primaryOpenBtn;
			SaveFooterRow = saveFooterRow;
			SaveNameInput = saveNameInput;
			SaveStatusLabel = saveStatusLabel;
		}
	}

	public static BuiltFilesDialog Build(RectTransform parent, ProgrammableChipFilesDialog dialog, Action onClose) {
		GameObject root = ScreenBuilder.CreatePage(parent, "FilesTab", spacing: 5f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (upBtn, breadcrumbHost, newFolderBtn, searchInput) = ProgrammableChipAddressBarBuilder.BuildAddressBar(root.transform, dialog);

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			root.transform, leftWeight: 0.40f, leftMinWidth: 195f, leftPreferredWidth: 235f, rightMinWidth: 260f, rightPreferredWidth: 365f);
		var (listScroll, listContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: -1f, showFrame: true, showStepButtons: false, itemSpacing: 1f);

		ProgrammableChipFilesPreviewPane previewPane = ProgrammableChipFilesPreviewBuilder.BuildPreviewPane(rightPanel, dialog);
		var (browseFooter, filesStatus, backupsBtn, primaryOpenBtn) = ProgrammableChipFilesFooterBuilder.BuildBrowseFooter(root.transform, dialog, onClose);
		var (saveFooter, saveNameInput, saveStatus) = ProgrammableChipFilesFooterBuilder.BuildSaveFooter(root.transform, dialog, onClose);

		return new BuiltFilesDialog(
			root, upBtn, breadcrumbHost, newFolderBtn, searchInput, listScroll, listContent,
			previewPane, browseFooter, filesStatus, backupsBtn, primaryOpenBtn, saveFooter, saveNameInput, saveStatus);
	}
}

/// <summary>Address bar and search input builder for <see cref="ProgrammableChipFilesDialog"/>.</summary>
internal static class ProgrammableChipAddressBarBuilder {
	public static (Button UpBtn, RectTransform BreadcrumbHost, Button NewFolderBtn, ScreenInlineInput SearchInput)
		BuildAddressBar(Transform parent, ProgrammableChipFilesDialog dialog) {
		GameObject navBar = ScreenBuilder.CreateRow(parent, "AddressBar", height: 24f, spacing: 4f);
		Button upBtn = ScreenButtonBuilder.CreateIconButton(navBar.transform, "ParentFolderBtn", ScreenAssets.ArrowUp, dialog.OnFolderUpClicked, size: 24f);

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

		Button newFolderBtn = ScreenButtonBuilder.CreateCompactButton(navBar.transform, "NEW FOLDER", dialog.OnNewFolderClicked, width: 84f, height: 24f);

		ScreenInlineInput searchInput = ScreenInputBuilder.CreateInlineInput(
			navBar.transform, placeholder: "Filter...", initialValue: string.Empty, onValueChanged: _ => dialog.OnSearchChanged(),
			height: 24f, fontSize: 11.5f, unlockCursorWhenFocused: false);
		searchInput.MaxLength = 40;
		LayoutElement searchLe = searchInput.GetComponent<LayoutElement>();
		searchLe.minWidth = 105f;
		searchLe.preferredWidth = 132f;
		searchLe.flexibleWidth = 0f;

		return (upBtn, addressWell.GetComponent<RectTransform>(), newFolderBtn, searchInput);
	}
}

/// <summary>Populates breadcrumbs, folders, scripts, and backups inside <see cref="ProgrammableChipFilesDialog"/>.</summary>
internal static class ProgrammableChipFilesListPopulator {
	public static void RebuildBreadcrumbs(
		RectTransform breadcrumbHost,
		bool isBackups,
		string currentFolder,
		Action<string> onNavigate
	) {
		UiPrimitives.ClearChildren(breadcrumbHost);
		if (isBackups) {
			ProgrammableChipFilesRowBuilder.AddBreadcrumbSegment(breadcrumbHost, "backups", null, isCurrent: true, onNavigate);
			return;
		}

		List<(string Label, string FolderPath)> crumbs = Ic10VirtualFileSystem.GetBreadcrumbs(currentFolder, "scripts");
		for (int i = 0; i < crumbs.Count; i++) {
			if (i > 0) {
				ProgrammableChipFilesRowBuilder.AddBreadcrumbSeparator(breadcrumbHost);
			}
			bool isLast = i == crumbs.Count - 1;
			ProgrammableChipFilesRowBuilder.AddBreadcrumbSegment(breadcrumbHost, crumbs[i].Label, isLast ? null : crumbs[i].FolderPath, isLast, onNavigate);
		}
	}

	public static int PopulateBackupRows(
		RectTransform listContent,
		List<Ic10BackupEntry> backups,
		Ic10BackupEntry selectedBackup,
		string query,
		Action<Ic10BackupEntry> onClicked
	) {
		UiPrimitives.ClearChildren(listContent);
		int shown = 0;
		for (int i = 0; i < backups.Count; i++) {
			Ic10BackupEntry bk = backups[i];
			if (query.Length > 0 && bk.DisplayLabel.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) {
				continue;
			}
			shown++;
			Ic10BackupEntry captured = bk;
			bool isSel = selectedBackup != null && selectedBackup.FilePath == bk.FilePath;
			ProgrammableChipFilesRowBuilder.CreateBrowserRow(
				listContent, ScreenAssets.HistoryClock, bk.FullTitle, bk.StampText, isSel, bold: false, () => onClicked(captured));
		}
		if (shown == 0) {
			CommsUiHelpers.CreateMutedHint(listContent, query.Length > 0 ? "No matching backups" : "No backups yet");
		}
		return shown;
	}

	public static (int FolderCount, int ScriptCount) PopulateScriptAndFolderRows(
		RectTransform listContent,
		List<Ic10ScriptEntry> cachedScripts,
		Ic10ScriptEntry selectedScript,
		string currentFolder,
		string query,
		Action onFolderUp,
		Action<string> onFolderClicked,
		Action<Ic10ScriptEntry> onScriptClicked
	) {
		UiPrimitives.ClearChildren(listContent);
		var (folders, scripts) = Ic10ScriptLibrary.Browse(cachedScripts, currentFolder, query);
		if (query.Length == 0 && !string.IsNullOrEmpty(currentFolder)) {
			ProgrammableChipFilesRowBuilder.CreateBrowserRow(
				listContent, ScreenAssets.ArrowUp, "..", string.Empty, selected: false, bold: true, onFolderUp);
		}

		PopulateFolderRows(listContent, folders, onFolderClicked);
		PopulateScriptRows(listContent, scripts, selectedScript, query.Length == 0, onScriptClicked);

		if (folders.Count == 0 && scripts.Count == 0) {
			CommsUiHelpers.CreateMutedHint(listContent, query.Length > 0 ? "No matching scripts" : "Empty folder");
		}
		return (folders.Count, scripts.Count);
	}

	private static void PopulateFolderRows(RectTransform listContent, List<Ic10FolderEntry> folders, Action<string> onFolderClicked) {
		for (int i = 0; i < folders.Count; i++) {
			Ic10FolderEntry folder = folders[i];
			string targetPath = folder.FullPath;
			string countMeta = folder.ScriptCount > 0 ? folder.ScriptCount.ToString() : string.Empty;
			ProgrammableChipFilesRowBuilder.CreateBrowserRow(
				listContent, ScreenAssets.Folder, folder.Name, countMeta, selected: false, bold: true, () => onFolderClicked(targetPath));
		}
	}

	private static void PopulateScriptRows(
		RectTransform listContent,
		List<Ic10ScriptEntry> scripts,
		Ic10ScriptEntry selectedScript,
		bool useLeafName,
		Action<Ic10ScriptEntry> onScriptClicked
	) {
		for (int i = 0; i < scripts.Count; i++) {
			Ic10ScriptEntry entry = scripts[i];
			Ic10ScriptEntry captured = entry;
			bool isSel = selectedScript != null && selectedScript.DirectoryName == entry.DirectoryName;
			string label = useLeafName ? entry.DisplayName : entry.FullTitle;
			ProgrammableChipFilesRowBuilder.CreateBrowserRow(
				listContent, ScreenAssets.Document, label, $"{entry.LineCount}L", isSel, bold: false, () => onScriptClicked(captured));
		}
	}
}

/// <summary>Breadcrumb and browser list row widget builder for <see cref="ProgrammableChipFilesDialog"/>.</summary>
internal static class ProgrammableChipFilesRowBuilder {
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

	public static void AddBreadcrumbSeparator(Transform parent) {
		TextMeshProUGUI sep = UiPrimitives.CreateLabel(parent, "/", 11f, ScreenTheme.TextMuted, FontStyles.Normal);
		sep.raycastTarget = false;
		sep.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
	}

	public static void AddBreadcrumbSegment(
		Transform parent,
		string label,
		string targetFolder,
		bool isCurrent,
		Action<string> onNavigate
	) {
		if (targetFolder == null) {
			TextMeshProUGUI txt = UiPrimitives.CreateLabel(
				parent, label, 11.5f, isCurrent ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted, isCurrent ? FontStyles.Bold : FontStyles.Normal);
			txt.enableWordWrapping = false;
			txt.raycastTarget = false;
			txt.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			return;
		}

		GameObject segGo = UiPrimitives.CreateChild(
			parent, $"Crumb_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
		Image bg = UiPrimitives.ConfigureSlicedImage(segGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		UiPrimitives.ConfigureButton(segGo.GetComponent<Button>(), bg, BreadcrumbButtonColors, () => onNavigate(targetFolder));
		ScreenAudio.Attach(segGo);
		UiPrimitives.ConfigureHorizontalLayout(segGo.GetComponent<HorizontalLayoutGroup>(), spacing: 0f, padding: new RectOffset(4, 4, 1, 1));
		segGo.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

		TextMeshProUGUI btnLbl = UiPrimitives.CreateLabel(segGo.transform, label, 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		btnLbl.enableWordWrapping = false;
		btnLbl.raycastTarget = false;
	}

	public static void CreateBrowserRow(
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
		UiPrimitives.ConfigureButton(row.GetComponent<Button>(), bg, selected ? ScreenTheme.InteractiveColors(ScreenVariant.Light) : BrowserRowColors, onClick);
		ScreenAudio.Attach(row);
		UiPrimitives.SetFixedHeight(row.GetComponent<LayoutElement>(), 24f, flexibleWidth: 1f);

		CreateRowIcon(row.transform, icon, ResolveIconColor(selected, bold));

		float rightPad = string.IsNullOrEmpty(rightMeta) ? 8f : 58f;
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
			row.transform, labelText, 11.5f, selected ? ScreenTheme.TextDark : ScreenTheme.TextPrimary, bold ? FontStyles.Bold : FontStyles.Normal);
		lbl.enableWordWrapping = false;
		lbl.overflowMode = TextOverflowModes.Ellipsis;
		lbl.raycastTarget = false;
		UiPrimitives.StretchFull(lbl.rectTransform, new Vector2(26f, 1f), new Vector2(-rightPad, -1f));

		if (!string.IsNullOrEmpty(rightMeta)) {
			CreateRowMetaLabel(row.transform, rightMeta, selected);
		}
	}

	private static Color ResolveIconColor(bool selected, bool bold) {
		if (selected) {
			return ScreenTheme.TextDark;
		}
		return bold ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	private static void CreateRowIcon(Transform parent, Sprite icon, Color color) {
		GameObject iconGo = UiPrimitives.CreateChild(parent, "Icon", typeof(RectTransform), typeof(Image));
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
		iconImg.color = color;
	}

	private static void CreateRowMetaLabel(Transform parent, string rightMeta, bool selected) {
		TextMeshProUGUI meta = UiPrimitives.CreateLabel(
			parent, rightMeta, 10.5f, selected ? ScreenTheme.TextDark : ScreenTheme.TextMuted, FontStyles.Normal);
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

/// <summary>Modal prompt and confirmation helpers for <see cref="ProgrammableChipFilesDialog"/>.</summary>
internal static class ProgrammableChipFileModals {
	public static void PromptNewFolder(ProgrammableChipMotherboard owner, Action<string> onSubmit) {
		TextPromptModal.Show(
			"New Folder",
			string.Empty,
			onSubmit,
			placeholder: "Folder name...",
			characterLimit: 36,
			owner: owner
		);
	}

	public static void PromptRename(ProgrammableChipMotherboard owner, string currentTitle, Action<string> onSubmit) {
		TextPromptModal.Show(
			"Rename Script",
			currentTitle,
			onSubmit,
			placeholder: "Folder/Script name...",
			characterLimit: 48,
			owner: owner,
			selectAll: true
		);
	}

	public static void ConfirmOverwrite(string displayName, Action onConfirm) {
		ConfirmModal.Push(new ConfirmModal.Request {
			Title = "REPLACE SCRIPT",
			Message = $"Replace '{displayName}'? A backup copy is saved automatically.",
			Button1Text = "REPLACE",
			Button1Style = ButtonStyle.Primary,
			Button1Action = onConfirm,
			Button2Text = "CANCEL",
			Button2Style = ButtonStyle.Default,
			CloseOnEscape = true
		});
	}

	public static void ConfirmDelete(string displayName, Action onConfirm) {
		ConfirmModal.Push(new ConfirmModal.Request {
			Title = "DELETE SCRIPT",
			Message = $"Delete '{displayName}'? A copy will remain in Backups.",
			Button1Text = "DELETE",
			Button1Style = ButtonStyle.Primary,
			Button1Action = onConfirm,
			Button2Text = "CANCEL",
			Button2Style = ButtonStyle.Default,
			CloseOnEscape = true
		});
	}
}

/// <summary>Right-hand syntax-highlighted script and backup preview pane for <see cref="ProgrammableChipFilesDialog"/>.</summary>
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

	public void Invalidate() => _lastPreviewSig = string.Empty;

	public void Refresh(
		Ic10FileDialogMode mode,
		Ic10ScriptEntry selectedScript,
		Ic10BackupEntry selectedBackup,
		Button primaryOpenBtn
	) {
		bool isBackups = mode == Ic10FileDialogMode.Backups;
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
		Ic10FileDialogMode mode,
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
			_code.text = "<mspace=0.56em>" + Ic10SyntaxHighlighter.Highlight(code) + "</mspace>";
		}
		if (_scroll != null) {
			_scroll.verticalNormalizedPosition = 1f;
		}
	}
}

/// <summary>Preview pane header builder for <see cref="ProgrammableChipFilesDialog"/>.</summary>
internal static class ProgrammableChipFilesPreviewBuilder {
	public static ProgrammableChipFilesPreviewPane BuildPreviewPane(
		RectTransform rightPanel,
		ProgrammableChipFilesDialog dialog
	) {
		var (title, meta, renameBtn, deleteBtn) = BuildPreviewHeader(rightPanel, dialog);
		var (previewScroll, ln, code) = ProgrammableChipPreviewCodeBuilder.BuildPreviewCodeArea(rightPanel);
		return new ProgrammableChipFilesPreviewPane(title, meta, renameBtn, deleteBtn, previewScroll, ln, code);
	}

	private static (TextMeshProUGUI Title, TextMeshProUGUI Meta, Button RenameBtn, Button DeleteBtn)
		BuildPreviewHeader(RectTransform rightPanel, ProgrammableChipFilesDialog dialog) {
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

/// <summary>Preview pane code scroll area builder for <see cref="ProgrammableChipFilesDialog"/>.</summary>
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

/// <summary>Browse and Save As footer row widget builder for <see cref="ProgrammableChipFilesDialog"/>.</summary>
internal static class ProgrammableChipFilesFooterBuilder {
	public static (GameObject Row, TextMeshProUGUI StatusLabel, Button BackupsBtn, Button PrimaryOpenBtn)
		BuildBrowseFooter(Transform parent, ProgrammableChipFilesDialog dialog, Action onClose) {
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
		BuildSaveFooter(Transform parent, ProgrammableChipFilesDialog dialog, Action onClose) {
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
