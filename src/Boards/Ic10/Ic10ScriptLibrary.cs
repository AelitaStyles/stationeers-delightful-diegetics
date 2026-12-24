// Copyright (c) 2026 Aelita Styles
// Virtual directory title convention compatible with StationeersIC10Editor by aproposmath (MIT License)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using Assets.Scripts.UI;
using Assets.Scripts.Util;

using Stationeers.Compiler;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Manages local IC10 scripts stored in vanilla's <c>scripts/&lt;dir&gt;/instruction.xml</c>
/// (<see cref="InstructionData"/>), supporting virtual folders via <c>/</c> in
/// <see cref="InstructionData.Title"/> and automatic overwrite/delete backups in <c>scripts/.backups/</c>.
/// </summary>
internal static class Ic10ScriptLibrary {
	/// <summary>Session-scoped empty virtual folders created via "New Folder" or retained after deleting the last script in a folder.</summary>
	private static readonly HashSet<string> SessionFolders = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Clears session-scoped virtual folders on world unload.</summary>
	public static void ClearSessionFolders() => SessionFolders.Clear();

	/// <summary>Returns all saved scripts from Stationeers' local <c>scripts/</c> folder.</summary>
	public static List<Ic10ScriptEntry> LoadAllScripts() {
		List<Ic10ScriptEntry> results = new();
		DirectoryInfo root = GetScriptsRoot();
		if (root == null || !root.Exists) return results;

		try {
			DirectoryInfo[] dirs = root.GetDirectories();
			for (int i = 0; i < dirs.Length; i++) {
				Ic10ScriptEntry entry = TryLoadScriptEntry(dirs[i]);
				if (entry != null) {
					results.Add(entry);
				}
			}
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Failed reading IC10 script library: {ex.Message}");
		}

		results.Sort((a, b) => string.Compare(a.FullTitle, b.FullTitle, StringComparison.OrdinalIgnoreCase));
		return results;
	}

	/// <summary>Lists immediate child folders (including newly created virtual folders) and scripts inside <paramref name="currentFolder"/>.</summary>
	public static (List<Ic10FolderEntry> Folders, List<Ic10ScriptEntry> Scripts) Browse(
		IReadOnlyList<Ic10ScriptEntry> allScripts,
		string currentFolder,
		string searchQuery
	) => Ic10VirtualFileSystem.Browse(allScripts, SessionFolders, currentFolder, searchQuery);

	/// <summary>Creates a new virtual folder inside <paramref name="currentFolder"/> for the active session.</summary>
	public static bool CreateFolder(string currentFolder, string newFolderName, out string createdFullPath, out string error) =>
		Ic10VirtualFileSystem.TryCreateFolder(SessionFolders, currentFolder, newFolderName, out createdFullPath, out error);

	/// <summary>Resolves a <c>#include</c> target against saved scripts by full title or short name.</summary>
	public static string ResolveInclude(IReadOnlyList<Ic10ScriptEntry> allScripts, string targetPath) {
		if (allScripts == null || string.IsNullOrWhiteSpace(targetPath)) return null;
		string norm = Ic10VirtualFileSystem.NormalizeFolderPath(targetPath);

		for (int i = 0; i < allScripts.Count; i++) {
			if (string.Equals(Ic10VirtualFileSystem.NormalizeFolderPath(allScripts[i].FullTitle), norm, StringComparison.OrdinalIgnoreCase)) {
				return allScripts[i].Instructions;
			}
		}
		for (int i = 0; i < allScripts.Count; i++) {
			if (string.Equals(allScripts[i].DisplayName, norm, StringComparison.OrdinalIgnoreCase)) {
				return allScripts[i].Instructions;
			}
		}
		return null;
	}

	/// <summary>
	/// Saves a script into vanilla's <c>scripts/</c> directory, automatically backing up any previous
	/// <c>instruction.xml</c> to <c>scripts/.backups/</c> and outputting the physical <paramref name="savedDirectoryName"/>.
	/// </summary>
	public static bool SaveScript(
		string fullTitle,
		string code,
		string existingDirectoryName,
		out string savedDirectoryName,
		out string error,
		string existingDescription = null,
		string existingAuthor = null
	) {
		savedDirectoryName = string.Empty;
		error = string.Empty;

		string cleanTitle = Ic10VirtualFileSystem.NormalizeFolderPath(fullTitle);
		if (string.IsNullOrWhiteSpace(cleanTitle)) {
			error = "File name cannot be empty";
			return false;
		}

		DirectoryInfo root = GetScriptsRoot();
		if (root == null) {
			error = "Scripts directory unavailable";
			return false;
		}

		try {
			if (!root.Exists) root.Create();
			if (!TryResolveSaveDirectoryName(root, cleanTitle, existingDirectoryName, out string dirName, out error)) {
				return false;
			}

			WriteScriptToDisk(root, dirName, cleanTitle, code, existingDescription, existingAuthor);
			savedDirectoryName = dirName;
			RecordParentFolder(cleanTitle);
			ReloadVanillaLibraryWindow();
			return true;
		} catch (Exception ex) {
			error = $"Save failed: {ex.Message}";
			return false;
		}
	}

	/// <summary>Updates a saved script's virtual path/title in-place while preserving its physical folder, code, and metadata.</summary>
	public static bool RenameScript(
		Ic10ScriptEntry entry,
		string newFullTitle,
		out string error
	) {
		error = string.Empty;
		if (!TryValidateExistingScript(entry, out DirectoryInfo root, out error)) {
			return false;
		}

		try {
			DirectoryInfo targetDir = new(Path.Combine(root.FullName, entry.DirectoryName));
			if (!targetDir.Exists) {
				error = "Script no longer exists on disk";
				return false;
			}

			string cleanTitle = Ic10VirtualFileSystem.NormalizeFolderPath(newFullTitle);
			SaveInstructionData(targetDir, cleanTitle, entry.Description, entry.Author, entry.Instructions);
			RecordRenameFolders(entry.FolderPath, cleanTitle);
			ReloadVanillaLibraryWindow();
			return true;
		} catch (Exception ex) {
			error = $"Rename failed: {ex.Message}";
			return false;
		}
	}

	/// <summary>Backs up and deletes a saved script directory safely under <c>scripts/</c>.</summary>
	public static bool DeleteScript(Ic10ScriptEntry entry, out string error) {
		error = string.Empty;
		if (!TryValidateExistingScript(entry, out DirectoryInfo root, out error)) {
			return false;
		}

		try {
			if (!string.IsNullOrEmpty(entry.FolderPath)) {
				SessionFolders.Add(entry.FolderPath);
			}

			string fullPath = Path.Combine(root.FullName, entry.DirectoryName);
			if (!Directory.Exists(fullPath)) {
				return true;
			}
			Ic10ScriptBackupStore.BackupExistingFile(root, Path.Combine(fullPath, "instruction.xml"), entry.DirectoryName);
			Directory.Delete(fullPath, recursive: true);
			ReloadVanillaLibraryWindow();
			return true;
		} catch (Exception ex) {
			error = $"Delete failed: {ex.Message}";
			return false;
		}
	}

	/// <summary>Loads recent timestamped backup snapshots from <c>scripts/.backups/</c>.</summary>
	public static List<Ic10BackupEntry> LoadBackups() => Ic10ScriptBackupStore.LoadBackups(GetScriptsRoot());

	private static Ic10ScriptEntry TryLoadScriptEntry(DirectoryInfo dir) {
		if (dir.Name.StartsWith(".", StringComparison.Ordinal)) return null;

		string xmlPath = Path.Combine(dir.FullName, "instruction.xml");
		if (!File.Exists(xmlPath)) return null;

		InstructionData data;
		try {
			data = InstructionData.GetFromFile(xmlPath);
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Skipping corrupt IC10 script '{dir.Name}': {ex.Message}");
			return null;
		}
		if (data == null) return null;

		string rawTitle = string.IsNullOrWhiteSpace(data.Title) ? dir.Name : data.Title.Trim();
		Ic10VirtualFileSystem.SplitVirtualPath(rawTitle, out string folder, out string name);
		string code = data.Instructions ?? string.Empty;

		return new Ic10ScriptEntry {
			DirectoryName = dir.Name,
			FullTitle = rawTitle,
			FolderPath = folder,
			DisplayName = name,
			Description = data.Description ?? string.Empty,
			Author = data.Author ?? string.Empty,
			Instructions = code,
			LineCount = Ic10SyntaxHighlighter.CountLines(code)
		};
	}

	private static bool TryResolveSaveDirectoryName(
		DirectoryInfo root,
		string cleanTitle,
		string existingDirectoryName,
		out string dirName,
		out string error
	) {
		error = string.Empty;
		if (!string.IsNullOrWhiteSpace(existingDirectoryName)) {
			if (!Ic10ScriptBackupStore.IsValidDirectoryName(existingDirectoryName)) {
				dirName = string.Empty;
				error = "Invalid script directory name";
				return false;
			}
			dirName = existingDirectoryName;
			return true;
		}

		dirName = Ic10ScriptBackupStore.AllocateDirectoryName(root, cleanTitle);
		if (string.IsNullOrWhiteSpace(dirName)) {
			error = "Invalid script directory name";
			return false;
		}
		return true;
	}

	private static void WriteScriptToDisk(
		DirectoryInfo root,
		string dirName,
		string cleanTitle,
		string code,
		string existingDescription,
		string existingAuthor
	) {
		DirectoryInfo targetDir = new(Path.Combine(root.FullName, dirName));
		if (!targetDir.Exists) {
			targetDir.Create();
		} else {
			Ic10ScriptBackupStore.BackupExistingFile(root, Path.Combine(targetDir.FullName, "instruction.xml"), dirName);
		}

		string author = Ic10ScriptBackupStore.ResolveAuthor(existingAuthor);
		SaveInstructionData(targetDir, cleanTitle, existingDescription, author, code);
	}

	private static void SaveInstructionData(DirectoryInfo targetDir, string title, string description, string author, string code) {
		InstructionData data = new() {
			Title = title,
			Description = description ?? string.Empty,
			Author = string.IsNullOrWhiteSpace(author) ? "Player" : author,
			Instructions = code ?? string.Empty
		};
		data.SaveToFile(targetDir);
	}

	private static bool TryValidateExistingScript(Ic10ScriptEntry entry, out DirectoryInfo root, out string error) {
		root = null;
		error = string.Empty;
		if (entry == null || !Ic10ScriptBackupStore.IsValidDirectoryName(entry.DirectoryName)) {
			error = "Invalid script directory name";
			return false;
		}
		root = GetScriptsRoot();
		if (root == null || !root.Exists) {
			error = "Scripts directory unavailable";
			return false;
		}
		return true;
	}

	private static void RecordParentFolder(string cleanTitle) {
		Ic10VirtualFileSystem.SplitVirtualPath(cleanTitle, out string parentFolder, out _);
		if (parentFolder.Length > 0) {
			SessionFolders.Add(parentFolder);
		}
	}

	private static void RecordRenameFolders(string oldFolderPath, string newCleanTitle) {
		if (!string.IsNullOrEmpty(oldFolderPath)) {
			SessionFolders.Add(oldFolderPath);
		}
		RecordParentFolder(newCleanTitle);
	}

	private static void ReloadVanillaLibraryWindow() {
		if (ScriptHelpWindow.ScriptLibraryWindow != null) {
			ScriptHelpWindow.ScriptLibraryWindow.ReloadFileList();
		}
	}

	private static DirectoryInfo GetScriptsRoot() {
		try {
			return StationSaveUtils.GetSavePathScriptsSubDir();
		} catch {
			return null;
		}
	}
}
