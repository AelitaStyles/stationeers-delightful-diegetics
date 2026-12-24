// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Dialogue shell and address-bar builder for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal static class ProgrammableChipFilesBuilder {
	/// <summary>Widget handles returned by <see cref="Build"/> for wiring <see cref="ProgrammableChipFilesDialogue"/>.</summary>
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

		/// <summary>Creates a widget bundle for the constructed files dialogue.</summary>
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

	/// <summary>Builds the full Open/Save As/Backups file browser dialogue hierarchy under <paramref name="parent"/>.</summary>
	public static BuiltFilesDialog Build(RectTransform parent, ProgrammableChipFilesDialogue dialog, Action onClose) {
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

/// <summary>Address bar and search input builder for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal static class ProgrammableChipAddressBarBuilder {
	/// <summary>Builds the top folder navigation bar, breadcrumb trail, new-folder button, and filter input.</summary>
	public static (Button UpBtn, RectTransform BreadcrumbHost, Button NewFolderBtn, ScreenInlineInput SearchInput)
		BuildAddressBar(Transform parent, ProgrammableChipFilesDialogue dialog) {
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

/// <summary>Populates breadcrumbs, folders, scripts, and backups inside <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal static class ProgrammableChipFilesListPopulator {
	/// <summary>Rebuilds the interactive folder breadcrumb segments inside <paramref name="breadcrumbHost"/>.</summary>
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

	/// <summary>Populates matching automatic backup rows into <paramref name="listContent"/> and returns the visible count.</summary>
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

	/// <summary>Populates matching subfolder and script rows into <paramref name="listContent"/>.</summary>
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

/// <summary>Breadcrumb and browser list row widget builder for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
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

	/// <summary>Appends a slash separator label between breadcrumb segments.</summary>
	public static void AddBreadcrumbSeparator(Transform parent) {
		TextMeshProUGUI sep = UiPrimitives.CreateLabel(parent, "/", 11f, ScreenTheme.TextMuted, FontStyles.Normal);
		sep.raycastTarget = false;
		sep.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
	}

	/// <summary>Appends either a clickable parent breadcrumb segment or the bold current-folder label.</summary>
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

	/// <summary>Creates a single icon-and-metadata row button in the file browser list.</summary>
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

/// <summary>Modal prompt and confirmation helpers for <see cref="ProgrammableChipFilesDialogue"/>.</summary>
internal static class ProgrammableChipFileModals {
	/// <summary>Shows a modal text prompt for naming a new virtual script folder.</summary>
	public static void PromptNewFolder(Motherboard owner, Action<string> onSubmit) {
		TextPromptModal.Show(
			"New Folder",
			string.Empty,
			onSubmit,
			placeholder: "Folder name...",
			characterLimit: 36,
			owner: owner
		);
	}

	/// <summary>Shows a modal text prompt for renaming or moving an existing script.</summary>
	public static void PromptRename(Motherboard owner, string currentTitle, Action<string> onSubmit) {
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

	/// <summary>Shows a confirmation modal before overwriting an existing saved script.</summary>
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

	/// <summary>Shows a confirmation modal before deleting a saved script.</summary>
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
