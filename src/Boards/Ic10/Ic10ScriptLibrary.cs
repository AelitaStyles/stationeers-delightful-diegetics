// Copyright (c) 2026 Aelita Styles
// Virtual directory title convention compatible with StationeersIC10Editor by aproposmath (MIT License)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Assets.Scripts.Networking;
using Assets.Scripts.UI;
using Assets.Scripts.Util;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Manages local IC10 scripts stored in vanilla's <c>scripts/&lt;dir&gt;/instruction.xml</c>
/// (<see cref="InstructionData"/>), supporting virtual folders via <c>/</c> in
/// <see cref="InstructionData.Title"/> and automatic overwrite/delete backups in <c>scripts/.backups/</c>.
/// </summary>
internal static class Ic10ScriptLibrary {
	private const string BackupsFolderName = ".backups";
	private const int MaxBackupsPerScript = 10;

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
				DirectoryInfo dir = dirs[i];
				if (dir.Name.StartsWith(".", StringComparison.Ordinal)) continue;

				string xmlPath = Path.Combine(dir.FullName, "instruction.xml");
				if (!File.Exists(xmlPath)) continue;

				InstructionData data;
				try {
					data = InstructionData.GetFromFile(xmlPath);
				} catch (Exception ex) {
					DelightfulDiegeticsPlugin.Log?.LogWarning($"Skipping corrupt IC10 script '{dir.Name}': {ex.Message}");
					continue;
				}
				if (data == null) continue;

				string rawTitle = string.IsNullOrWhiteSpace(data.Title) ? dir.Name : data.Title.Trim();
				Ic10VirtualFileSystem.SplitVirtualPath(rawTitle, out string folder, out string name);
				string code = data.Instructions ?? string.Empty;

				results.Add(new Ic10ScriptEntry {
					DirectoryName = dir.Name,
					FullTitle = rawTitle,
					FolderPath = folder,
					DisplayName = name,
					Description = data.Description ?? string.Empty,
					Author = data.Author ?? string.Empty,
					Instructions = code,
					LineCount = Ic10SyntaxHighlighter.CountLines(code)
				});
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

			string dirName;
			if (!string.IsNullOrWhiteSpace(existingDirectoryName)) {
				if (existingDirectoryName.Contains("..") || existingDirectoryName.Contains("/") || existingDirectoryName.Contains("\\")) {
					error = "Invalid script directory name";
					return false;
				}
				dirName = existingDirectoryName;
			} else {
				dirName = AllocateDirectoryName(root, cleanTitle);
			}
			if (string.IsNullOrWhiteSpace(dirName)) {
				error = "Invalid script directory name";
				return false;
			}

			string targetDirPath = Path.Combine(root.FullName, dirName);
			DirectoryInfo targetDir = new(targetDirPath);
			if (!targetDir.Exists) {
				targetDir.Create();
			} else {
				BackupExistingFile(root, Path.Combine(targetDir.FullName, "instruction.xml"), dirName);
			}

			string author = !string.IsNullOrWhiteSpace(existingAuthor)
				? existingAuthor
				: (NetworkManager.CurrentTransport?.IsInitialised == true ? NetworkManager.Username : "Player");
			InstructionData data = new() {
				Title = cleanTitle,
				Description = existingDescription ?? string.Empty,
				Author = author,
				Instructions = code ?? string.Empty
			};
			data.SaveToFile(targetDir);
			savedDirectoryName = dirName;

			Ic10VirtualFileSystem.SplitVirtualPath(cleanTitle, out string parentFolder, out _);
			if (parentFolder.Length > 0) {
				SessionFolders.Add(parentFolder);
			}

			if (ScriptHelpWindow.ScriptLibraryWindow != null) {
				ScriptHelpWindow.ScriptLibraryWindow.ReloadFileList();
			}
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
		if (entry == null || string.IsNullOrWhiteSpace(entry.DirectoryName)) {
			error = "Invalid script entry";
			return false;
		}
		if (entry.DirectoryName.Contains("..") || entry.DirectoryName.Contains("/") || entry.DirectoryName.Contains("\\")) {
			error = "Invalid script directory name";
			return false;
		}

		DirectoryInfo root = GetScriptsRoot();
		if (root == null || !root.Exists) {
			error = "Scripts directory unavailable";
			return false;
		}

		try {
			DirectoryInfo targetDir = new(Path.Combine(root.FullName, entry.DirectoryName));
			if (!targetDir.Exists) {
				error = "Script no longer exists on disk";
				return false;
			}

			string cleanTitle = Ic10VirtualFileSystem.NormalizeFolderPath(newFullTitle);
			InstructionData data = new() {
				Title = cleanTitle,
				Description = entry.Description ?? string.Empty,
				Author = string.IsNullOrWhiteSpace(entry.Author) ? "Player" : entry.Author,
				Instructions = entry.Instructions ?? string.Empty
			};
			data.SaveToFile(targetDir);

			if (!string.IsNullOrEmpty(entry.FolderPath)) {
				SessionFolders.Add(entry.FolderPath);
			}
			Ic10VirtualFileSystem.SplitVirtualPath(cleanTitle, out string newFolder, out _);
			if (newFolder.Length > 0) {
				SessionFolders.Add(newFolder);
			}

			if (ScriptHelpWindow.ScriptLibraryWindow != null) {
				ScriptHelpWindow.ScriptLibraryWindow.ReloadFileList();
			}
			return true;
		} catch (Exception ex) {
			error = $"Rename failed: {ex.Message}";
			return false;
		}
	}

	/// <summary>Backs up and deletes a saved script directory safely under <c>scripts/</c>.</summary>
	public static bool DeleteScript(Ic10ScriptEntry entry, out string error) {
		error = string.Empty;
		string directoryName = entry?.DirectoryName;
		if (string.IsNullOrWhiteSpace(directoryName) || directoryName.Contains("..") || directoryName.Contains("/") || directoryName.Contains("\\")) {
			error = "Invalid directory name";
			return false;
		}

		DirectoryInfo root = GetScriptsRoot();
		if (root == null || !root.Exists) {
			error = "Scripts directory unavailable";
			return false;
		}

		try {
			if (!string.IsNullOrEmpty(entry.FolderPath)) {
				SessionFolders.Add(entry.FolderPath);
			}

			string fullPath = Path.Combine(root.FullName, directoryName);
			if (!Directory.Exists(fullPath)) {
				return true;
			}
			BackupExistingFile(root, Path.Combine(fullPath, "instruction.xml"), directoryName);
			Directory.Delete(fullPath, recursive: true);
			if (ScriptHelpWindow.ScriptLibraryWindow != null) {
				ScriptHelpWindow.ScriptLibraryWindow.ReloadFileList();
			}
			return true;
		} catch (Exception ex) {
			error = $"Delete failed: {ex.Message}";
			return false;
		}
	}

	/// <summary>Loads recent timestamped backup snapshots from <c>scripts/.backups/</c>.</summary>
	public static List<Ic10BackupEntry> LoadBackups() {
		List<Ic10BackupEntry> list = new();
		DirectoryInfo root = GetScriptsRoot();
		if (root == null) return list;

		string backupsDir = Path.Combine(root.FullName, BackupsFolderName);
		if (!Directory.Exists(backupsDir)) return list;

		try {
			FileInfo[] files = new DirectoryInfo(backupsDir).GetFiles("*.xml");
			Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));

			for (int i = 0; i < files.Length; i++) {
				FileInfo file = files[i];
				InstructionData data;
				try {
					data = InstructionData.GetFromFile(file.FullName);
				} catch (Exception ex) {
					DelightfulDiegeticsPlugin.Log?.LogWarning($"Skipping corrupt IC10 backup '{file.Name}': {ex.Message}");
					continue;
				}
				if (data == null) continue;

				string title = string.IsNullOrWhiteSpace(data.Title) ? Path.GetFileNameWithoutExtension(file.Name) : data.Title;
				string stamp = file.LastWriteTime.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
				string code = data.Instructions ?? string.Empty;
				list.Add(new Ic10BackupEntry {
					FilePath = file.FullName,
					FullTitle = title,
					StampText = stamp,
					DisplayLabel = $"{title} ({stamp})",
					Instructions = code,
					LineCount = Ic10SyntaxHighlighter.CountLines(code),
					TimestampUtc = file.LastWriteTimeUtc
				});
			}
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Failed reading IC10 backups: {ex.Message}");
		}

		return list;
	}

	private static void BackupExistingFile(DirectoryInfo scriptsRoot, string xmlPath, string baseName) {
		if (!File.Exists(xmlPath)) return;
		string backupsDir = Path.Combine(scriptsRoot.FullName, BackupsFolderName);
		Directory.CreateDirectory(backupsDir);

		string safePrefix = SanitizeDirectoryName(baseName);
		string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
		string dest = Path.Combine(backupsDir, $"{safePrefix}_{stamp}.xml");
		File.Copy(xmlPath, dest, overwrite: true);

		FileInfo[] matches = new DirectoryInfo(backupsDir).GetFiles($"{safePrefix}_*.xml")
			.OrderByDescending(f => f.LastWriteTimeUtc)
			.ToArray();
		for (int i = MaxBackupsPerScript; i < matches.Length; i++) {
			try {
				matches[i].Delete();
			} catch {
				// Best-effort pruning.
			}
		}
	}

	private static DirectoryInfo GetScriptsRoot() {
		try {
			return StationSaveUtils.GetSavePathScriptsSubDir();
		} catch {
			return null;
		}
	}

	private static string AllocateDirectoryName(DirectoryInfo root, string cleanTitle) {
		string baseDir = SanitizeDirectoryName(cleanTitle);
		if (string.IsNullOrWhiteSpace(baseDir)) return string.Empty;
		if (!Directory.Exists(Path.Combine(root.FullName, baseDir))) {
			return baseDir;
		}
		// Avoid colliding on disk if an unrelated renamed script still occupies the sanitized directory name.
		for (int suffix = 2; suffix <= 999; suffix++) {
			string candidate = $"{baseDir}_{suffix}";
			if (!Directory.Exists(Path.Combine(root.FullName, candidate))) {
				return candidate;
			}
		}
		return $"{baseDir}_{Guid.NewGuid():N}".Substring(0, 48);
	}

	private static string SanitizeDirectoryName(string input) {
		string raw = (input ?? string.Empty).Replace('/', '_').Replace('\\', '_');
		char[] invalid = Path.GetInvalidFileNameChars();
		char[] chars = raw.ToCharArray();
		for (int i = 0; i < chars.Length; i++) {
			if (Array.IndexOf(invalid, chars[i]) >= 0 || chars[i] == ':') {
				chars[i] = '_';
			}
		}
		string cleaned = new string(chars).Trim().Trim('.');
		return cleaned.Length > 48 ? cleaned.Substring(0, 48) : cleaned;
	}
}
