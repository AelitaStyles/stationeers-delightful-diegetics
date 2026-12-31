// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.ScreenKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Active file dialogue presentation mode for the IC10 script browser.</summary>
internal enum Ic10FileDialogueMode {
	Open,
	SaveAs,
	Backups
}

/// <summary>Callbacks exposed by <see cref="ProgrammableChipFilesDialogue"/> to its parent adapter.</summary>
internal sealed class FilesDialogueCallbacks {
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
/// Workstation file browser and Open / Save As / Backups dialogue for <see cref="ProgrammableChipMotherboardAdapter"/>.
/// </summary>
internal sealed class ProgrammableChipFilesDialogue {
	private const float BrowserDoubleClickWindow = 0.35f;
	private const float FolderTransitionGuardWindow = 0.30f;

	private readonly FilesDialogueCallbacks _callbacks;
	private readonly ScreenDialogOverlay _dialog;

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

	private Ic10FileDialogueMode _mode = Ic10FileDialogueMode.Open;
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

	public ProgrammableChipFilesDialogue(
		RectTransform parent,
		FilesDialogueCallbacks callbacks
	) {
		_callbacks = callbacks;
		_dialog = ScreenDialogOverlay.Create(parent);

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

	/// <summary>Shows or hides the file browser dialogue overlay.</summary>
	public void SetActive(bool active) => _root?.SetActive(active);

	/// <summary>Blurs search and Save As text inputs and dismisses any active dialog without committing changes.</summary>
	public void BlurInputs() {
		_dialog?.Dismiss();
		_fileSearchInput?.Blur();
		_saveNameInput?.Blur();
	}

	/// <summary>Lazily loads the on-disk IC10 script library once per dialogue session.</summary>
	public List<Ic10ScriptEntry> EnsureScriptCacheLoaded() {
		if (!_scriptsLoaded) {
			_scriptsLoaded = true;
			_cachedScripts = Ic10ScriptLibrary.LoadAllScripts();
		}
		return _cachedScripts;
	}

	/// <summary>Switches the dialogue into Open, Save As, or Backups mode and refreshes its listing.</summary>
	public void EnterMode(Ic10FileDialogueMode mode) {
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

		if (mode == Ic10FileDialogueMode.Backups) {
			_cachedBackups = Ic10ScriptLibrary.LoadBackups();
			_selectedBackup = _cachedBackups.Count > 0 ? _cachedBackups[0] : null;
		} else {
			SyncSelectionWithActiveBuffer(populateSaveInput: mode == Ic10FileDialogueMode.SaveAs);
		}

		ApplyDialogModeChrome();
		Refresh();

		if (mode == Ic10FileDialogueMode.SaveAs && _saveNameInput != null) {
			_saveNameInput.Focus(selectAllOnFocus: true);
		}
	}

	/// <summary>Refreshes dialogue chrome, breadcrumbs, file listing, and preview pane.</summary>
	public void Refresh() {
		EnsureScriptCacheLoaded();
		ApplyDialogModeChrome();
		RefreshBreadcrumbs();
		RefreshFilesList();
		_previewPane.Refresh(_mode, _selectedScript, _selectedBackup, _primaryOpenBtn);
	}

	/// <summary>Re-filters the visible file or backup listing when the search query changes.</summary>
	internal void OnSearchChanged() {
		_lastFileListSig = string.Empty;
		RefreshFilesList();
	}

	/// <summary>Navigates one virtual folder level up towards the root library.</summary>
	internal void OnFolderUpClicked() {
		if (_mode == Ic10FileDialogueMode.Backups || string.IsNullOrEmpty(_currentFolder)) {
			return;
		}
		int lastSlash = _currentFolder.LastIndexOf('/');
		string parent = lastSlash >= 0 ? _currentFolder.Substring(0, lastSlash) : string.Empty;
		NavigateToFolder(parent);
	}

	/// <summary>Prompts the user to create a new virtual script subfolder.</summary>
	internal void OnNewFolderClicked() {
		if (_mode == Ic10FileDialogueMode.Backups) {
			return;
		}
		_dialog?.ShowPrompt(
			"New Folder",
			"Folder name...",
			string.Empty,
			rawName => {
				if (!Ic10ScriptLibrary.CreateFolder(_currentFolder, rawName, out string createdPath, out string err)) {
					SetNotice(err);
					return;
				}
				NavigateToFolder(createdPath);
			},
			confirmLabel: "CREATE",
			characterLimit: 36
		);
	}

	/// <summary>Toggles the browser between saved scripts and automatic backups.</summary>
	internal void OnToggleBackupsModeClicked() =>
		EnterMode(_mode == Ic10FileDialogueMode.Backups ? Ic10FileDialogueMode.Open : Ic10FileDialogueMode.Backups);

	/// <summary>Opens the selected script or restores the selected backup into the editor buffer.</summary>
	internal void OnPrimaryOpenOrRestoreClicked() {
		bool isBackups = _mode == Ic10FileDialogueMode.Backups;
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

	/// <summary>Validates the Save As path and commits (or prompts overwrite for) the current script buffer.</summary>
	internal void OnSaveAsConfirmClicked() {
		string typed = _saveNameInput != null ? _saveNameInput.Value : string.Empty;
		if (!Ic10VirtualFileSystem.ResolveSavePath(_currentFolder, typed, _cachedScripts, out string fullTitle, out Ic10ScriptEntry existing, out string err)) {
			if (_saveStatusLabel != null) {
				_saveStatusLabel.text = err;
			}
			return;
		}

		if (existing != null) {
			_dialog?.ShowConfirm(
				"Replace Script",
				$"Replace '{existing.DisplayName}'? A backup copy is saved automatically.",
				"REPLACE",
				() => ExecuteSaveAs(fullTitle, existing),
				ScreenVariant.Light
			);
			return;
		}

		ExecuteSaveAs(fullTitle, existing: null);
	}

	/// <summary>Prompts to rename or move the currently selected library script.</summary>
	internal void OnRenameSelectedFileClicked() {
		if (_selectedScript == null) {
			return;
		}
		Ic10ScriptEntry target = _selectedScript;
		_dialog?.ShowPrompt(
			"Rename Script",
			"Folder/Script name...",
			target.FullTitle,
			rawNew => ExecuteRename(target, rawNew),
			confirmLabel: "RENAME",
			characterLimit: 48
		);
	}

	/// <summary>Prompts to confirm deleting the currently selected library script.</summary>
	internal void OnDeleteSelectedFileClicked() {
		if (_selectedScript == null) {
			return;
		}
		Ic10ScriptEntry target = _selectedScript;
		_dialog?.ShowConfirm(
			"Delete Script",
			$"Delete '{target.DisplayName}'? A copy will remain in Backups.",
			"DELETE",
			() => ExecuteDelete(target),
			ScreenVariant.Danger
		);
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
		bool isBackups = _mode == Ic10FileDialogueMode.Backups;
		bool isSave = _mode == Ic10FileDialogueMode.SaveAs;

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
		if (_mode == Ic10FileDialogueMode.Backups) {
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
		bool isBackups = _mode == Ic10FileDialogueMode.Backups;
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

		bool isBackups = _mode == Ic10FileDialogueMode.Backups;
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
		_filesStatusLabel.text = FormatFooterCountSummary(_mode == Ic10FileDialogueMode.Backups, _lastFolderCount, _lastItemCount);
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
		if (_mode == Ic10FileDialogueMode.SaveAs && _saveNameInput != null) {
			_saveNameInput.SetValue(entry.DisplayName, notify: false);
			if (_saveStatusLabel != null) _saveStatusLabel.text = string.Empty;
		}

		_lastFileListSig = string.Empty;
		Refresh();

		if (isDouble) {
			if (_mode == Ic10FileDialogueMode.SaveAs) {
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
