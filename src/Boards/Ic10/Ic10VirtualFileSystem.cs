// Copyright (c) 2026 Aelita Styles
// Virtual directory title convention compatible with StationeersIC10Editor by aproposmath (MIT License)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>Represents a saved IC10 script entry on disk under Stationeers' <c>scripts/</c> directory.</summary>
internal sealed class Ic10ScriptEntry {
	/// <summary>Physical subdirectory name under <c>scripts/</c>.</summary>
	public string DirectoryName { get; set; } = string.Empty;

	/// <summary>Full virtual path and script title stored in <c>InstructionData.Title</c>.</summary>
	public string FullTitle { get; set; } = string.Empty;

	/// <summary>Normalised parent virtual folder path (empty string at root).</summary>
	public string FolderPath { get; set; } = string.Empty;

	/// <summary>Leaf script name without folder prefix.</summary>
	public string DisplayName { get; set; } = string.Empty;

	/// <summary>Script description metadata preserved across saves and renames.</summary>
	public string Description { get; set; } = string.Empty;

	/// <summary>Script author metadata preserved across saves and renames.</summary>
	public string Author { get; set; } = string.Empty;

	/// <summary>Raw IC10 source code stored in <c>instruction.xml</c>.</summary>
	public string Instructions { get; set; } = string.Empty;

	/// <summary>Total line count of <see cref="Instructions"/>.</summary>
	public int LineCount { get; set; }
}

/// <summary>Represents a virtual folder row inside the IC10 file browser.</summary>
internal readonly struct Ic10FolderEntry {
	/// <summary>Leaf folder name displayed on the directory row.</summary>
	public string Name { get; }

	/// <summary>Normalised full virtual folder path from root.</summary>
	public string FullPath { get; }

	/// <summary>Number of saved scripts stored anywhere inside this folder subtree.</summary>
	public int ScriptCount { get; }

	/// <summary>Creates a virtual folder listing entry.</summary>
	public Ic10FolderEntry(string name, string fullPath, int scriptCount) {
		Name = name ?? string.Empty;
		FullPath = fullPath ?? string.Empty;
		ScriptCount = scriptCount;
	}
}

/// <summary>Represents a timestamped backup snapshot stored under <c>scripts/.backups/</c>.</summary>
internal sealed class Ic10BackupEntry {
	/// <summary>Absolute path to the backup XML file on disk.</summary>
	public string FilePath { get; set; } = string.Empty;

	/// <summary>Formatted display label combining script title and timestamp.</summary>
	public string DisplayLabel { get; set; } = string.Empty;

	/// <summary>Original script title at backup time.</summary>
	public string FullTitle { get; set; } = string.Empty;

	/// <summary>Formatted local timestamp string (<c>MM-dd HH:mm</c>).</summary>
	public string StampText { get; set; } = string.Empty;

	/// <summary>Raw IC10 source code captured in the snapshot.</summary>
	public string Instructions { get; set; } = string.Empty;

	/// <summary>Total line count of <see cref="Instructions"/>.</summary>
	public int LineCount { get; set; }

	/// <summary>UTC write timestamp used for newest-first sorting.</summary>
	public DateTime TimestampUtc { get; set; }
}

/// <summary>
/// Pure virtual-directory navigation, breadcrumb splitting, folder creation, rename validation,
/// and save-target resolution over flat Stationeers IC10 script titles.
/// </summary>
internal static class Ic10VirtualFileSystem {
	/// <summary>
	/// Lists immediate child folders and scripts inside <paramref name="currentFolder"/>, or matching scripts
	/// across all folders when <paramref name="searchQuery"/> is non-empty.
	/// </summary>
	public static (List<Ic10FolderEntry> Folders, List<Ic10ScriptEntry> Scripts) Browse(
		IReadOnlyList<Ic10ScriptEntry> allScripts,
		IEnumerable<string> virtualFolders,
		string currentFolder,
		string searchQuery
	) {
		string query = (searchQuery ?? string.Empty).Trim();
		if (query.Length > 0) {
			return (new List<Ic10FolderEntry>(), SearchScripts(allScripts, query));
		}

		string normCurrent = NormalizeFolderPath(currentFolder);
		List<Ic10ScriptEntry> scripts = new();
		Dictionary<string, (string CanonicalName, int Count)> childFolders = new(StringComparer.OrdinalIgnoreCase);

		CollectScriptEntries(allScripts, normCurrent, scripts, childFolders);
		CollectVirtualFolders(virtualFolders, normCurrent, childFolders);

		List<Ic10FolderEntry> folders = BuildSortedFolderEntries(normCurrent, childFolders);
		scripts.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
		return (folders, scripts);
	}

	private static List<Ic10ScriptEntry> SearchScripts(IReadOnlyList<Ic10ScriptEntry> allScripts, string query) {
		List<Ic10ScriptEntry> scripts = new();
		if (allScripts != null) {
			for (int i = 0; i < allScripts.Count; i++) {
				Ic10ScriptEntry entry = allScripts[i];
				if (entry.FullTitle.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) {
					scripts.Add(entry);
				}
			}
		}
		scripts.Sort((a, b) => string.Compare(a.FullTitle, b.FullTitle, StringComparison.OrdinalIgnoreCase));
		return scripts;
	}

	private static void CollectScriptEntries(
		IReadOnlyList<Ic10ScriptEntry> allScripts,
		string normCurrent,
		List<Ic10ScriptEntry> scripts,
		Dictionary<string, (string CanonicalName, int Count)> childFolders
	) {
		if (allScripts == null) return;
		for (int i = 0; i < allScripts.Count; i++) {
			Ic10ScriptEntry entry = allScripts[i];
			string entryFolder = NormalizeFolderPath(entry.FolderPath);
			if (string.Equals(entryFolder, normCurrent, StringComparison.OrdinalIgnoreCase)) {
				scripts.Add(entry);
			} else if (TryGetRelativeChildSegment(normCurrent, entryFolder, out string childName)) {
				IncrementChildFolderCount(childFolders, childName);
			}
		}
	}

	private static void IncrementChildFolderCount(
		Dictionary<string, (string CanonicalName, int Count)> childFolders,
		string childName
	) {
		if (childFolders.TryGetValue(childName, out var existing)) {
			childFolders[childName] = (existing.CanonicalName, existing.Count + 1);
		} else {
			childFolders[childName] = (childName, 1);
		}
	}

	private static void CollectVirtualFolders(
		IEnumerable<string> virtualFolders,
		string normCurrent,
		Dictionary<string, (string CanonicalName, int Count)> childFolders
	) {
		if (virtualFolders == null) return;
		foreach (string rawFolder in virtualFolders) {
			string vFolder = NormalizeFolderPath(rawFolder);
			if (vFolder.Length > 0
				&& TryGetRelativeChildSegment(normCurrent, vFolder, out string childName)
				&& !childFolders.ContainsKey(childName)) {
				childFolders[childName] = (childName, 0);
			}
		}
	}

	private static List<Ic10FolderEntry> BuildSortedFolderEntries(
		string normCurrent,
		Dictionary<string, (string CanonicalName, int Count)> childFolders
	) {
		List<Ic10FolderEntry> folders = new(childFolders.Count);
		foreach (var info in childFolders.Values) {
			string fullPath = normCurrent.Length == 0 ? info.CanonicalName : $"{normCurrent}/{info.CanonicalName}";
			folders.Add(new Ic10FolderEntry(info.CanonicalName, fullPath, info.Count));
		}
		folders.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
		return folders;
	}

	/// <summary>Builds ordered clickable breadcrumb segments from root to <paramref name="currentFolder"/>.</summary>
	public static List<(string Label, string FolderPath)> GetBreadcrumbs(string currentFolder, string rootLabel = "scripts") {
		List<(string Label, string FolderPath)> crumbs = new() { (rootLabel, string.Empty) };
		string norm = NormalizeFolderPath(currentFolder);
		if (norm.Length == 0) return crumbs;

		string[] parts = norm.Split('/');
		string running = string.Empty;
		for (int i = 0; i < parts.Length; i++) {
			if (string.IsNullOrWhiteSpace(parts[i])) continue;
			running = running.Length == 0 ? parts[i] : $"{running}/{parts[i]}";
			crumbs.Add((parts[i], running));
		}
		return crumbs;
	}

	/// <summary>Validates and registers a new virtual subfolder inside <paramref name="currentFolder"/>.</summary>
	public static bool TryCreateFolder(
		ISet<string> virtualFolders,
		string currentFolder,
		string rawFolderName,
		out string createdFullPath,
		out string error
	) {
		createdFullPath = string.Empty;
		error = string.Empty;

		if (!ValidateRelativePath(rawFolderName, out string cleanSegment, out error, "Folder name")) {
			return false;
		}

		string normCurrent = NormalizeFolderPath(currentFolder);
		createdFullPath = normCurrent.Length == 0 ? cleanSegment : $"{normCurrent}/{cleanSegment}";
		virtualFolders?.Add(createdFullPath);
		return true;
	}

	/// <summary>
	/// Resolves a user-entered file name inside <paramref name="currentFolder"/> to a canonical script title
	/// and detects any existing script at that path for overwrite confirmation.
	/// </summary>
	public static bool ResolveSavePath(
		string currentFolder,
		string rawInputName,
		IReadOnlyList<Ic10ScriptEntry> allScripts,
		out string fullTitle,
		out Ic10ScriptEntry existingEntry,
		out string error
	) {
		fullTitle = string.Empty;
		existingEntry = null;
		error = string.Empty;

		string trimmed = (rawInputName ?? string.Empty).Trim().Replace('\\', '/');
		bool rootRelative = trimmed.StartsWith("/", StringComparison.Ordinal);
		if (!ValidateRelativePath(trimmed, out string cleanRel, out error, "File name")) {
			return false;
		}

		string normCurrent = NormalizeFolderPath(currentFolder);
		fullTitle = rootRelative || normCurrent.Length == 0
			? cleanRel
			: $"{normCurrent}/{cleanRel}";

		if (allScripts != null) {
			for (int i = 0; i < allScripts.Count; i++) {
				if (string.Equals(NormalizeFolderPath(allScripts[i].FullTitle), fullTitle, StringComparison.OrdinalIgnoreCase)) {
					existingEntry = allScripts[i];
					break;
				}
			}
		}

		return true;
	}

	/// <summary>
	/// Validates a rename or folder-move target for <paramref name="target"/> and rejects collisions with other scripts.
	/// Prefixing with <c>/</c> moves to root; including <c>/</c> moves to the specified virtual folder path;
	/// entering a plain name keeps the script in its current folder.
	/// </summary>
	public static bool ResolveRenamePath(
		Ic10ScriptEntry target,
		string rawNewName,
		IReadOnlyList<Ic10ScriptEntry> allScripts,
		out string newFullTitle,
		out string error
	) {
		newFullTitle = string.Empty;
		error = string.Empty;
		if (target == null) {
			error = "No script selected";
			return false;
		}

		string trimmed = (rawNewName ?? string.Empty).Trim().Replace('\\', '/');
		bool hasSlash = trimmed.Contains("/");
		if (!ValidateRelativePath(trimmed, out string cleanRel, out error, "Script name")) {
			return false;
		}

		string currentFolder = NormalizeFolderPath(target.FolderPath);
		newFullTitle = hasSlash || currentFolder.Length == 0
			? cleanRel
			: $"{currentFolder}/{cleanRel}";

		if (allScripts != null) {
			for (int i = 0; i < allScripts.Count; i++) {
				Ic10ScriptEntry other = allScripts[i];
				if (string.Equals(other.DirectoryName, target.DirectoryName, StringComparison.OrdinalIgnoreCase)) {
					continue;
				}
				if (string.Equals(NormalizeFolderPath(other.FullTitle), newFullTitle, StringComparison.OrdinalIgnoreCase)) {
					error = $"'{newFullTitle}' already exists";
					return false;
				}
			}
		}

		return true;
	}

	/// <summary>Splits a virtual <c>folder/name</c> title into its normalised folder path and leaf script name.</summary>
	public static void SplitVirtualPath(string fullTitle, out string folderPath, out string name) {
		string norm = NormalizeFolderPath(fullTitle);
		int lastSlash = norm.LastIndexOf('/');
		if (lastSlash < 0) {
			folderPath = string.Empty;
			name = norm;
		} else {
			folderPath = norm.Substring(0, lastSlash);
			name = norm.Substring(lastSlash + 1);
		}
	}

	/// <summary>Normalises slashes and trims leading/trailing separators on a virtual path.</summary>
	public static string NormalizeFolderPath(string path) {
		if (string.IsNullOrWhiteSpace(path)) return string.Empty;
		string cleaned = path.Trim().Replace('\\', '/');
		while (cleaned.Contains("//")) {
			cleaned = cleaned.Replace("//", "/");
		}
		return cleaned.Trim('/');
	}

	private static bool TryGetRelativeChildSegment(string normCurrent, string candidateFolder, out string childSegment) {
		childSegment = string.Empty;
		string remainder;
		if (normCurrent.Length == 0) {
			remainder = candidateFolder;
		} else if (candidateFolder.Length > normCurrent.Length
			&& candidateFolder.StartsWith(normCurrent + "/", StringComparison.OrdinalIgnoreCase)) {
			remainder = candidateFolder.Substring(normCurrent.Length + 1);
		} else {
			return false;
		}

		if (remainder.Length == 0) return false;
		int slash = remainder.IndexOf('/');
		childSegment = slash >= 0 ? remainder.Substring(0, slash) : remainder;
		return childSegment.Length > 0;
	}

	private static bool ValidateRelativePath(string rawInput, out string normalized, out string error, string fieldLabel) {
		normalized = NormalizeFolderPath(rawInput);
		error = string.Empty;
		if (string.IsNullOrWhiteSpace(normalized)) {
			error = $"{fieldLabel} cannot be empty";
			return false;
		}

		string[] parts = normalized.Split('/');
		for (int i = 0; i < parts.Length; i++) {
			string seg = parts[i].Trim();
			if (seg.Length == 0 || seg == "." || seg == "..") {
				error = $"Invalid {fieldLabel.ToLowerInvariant()}";
				return false;
			}
			parts[i] = seg;
		}
		normalized = string.Join("/", parts);
		return true;
	}
}
