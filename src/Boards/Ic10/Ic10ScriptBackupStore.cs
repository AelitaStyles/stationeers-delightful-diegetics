// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Assets.Scripts.Networking;
using Assets.Scripts.UI;

using Stationeers.Compiler;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Manages IC10 script backup snapshots under <c>scripts/.backups/</c>, directory name sanitisation,
/// and author resolution for <see cref="Ic10ScriptLibrary"/>.
/// </summary>
internal static class Ic10ScriptBackupStore {
	/// <summary>Name of the hidden folder that holds backups.</summary>
	private const string BackupsFolderName = ".backups";
	/// <summary>Maximum number of backups kept for each script.</summary>
	private const int MaxBackupsPerScript = 10;

	/// <summary>Returns <c>true</c> if <paramref name="directoryName"/> is a safe single-segment folder name.</summary>
	public static bool IsValidDirectoryName(string directoryName) =>
		!string.IsNullOrWhiteSpace(directoryName)
		&& !directoryName.Contains("..")
		&& !directoryName.Contains("/")
		&& !directoryName.Contains("\\");

	/// <summary>Resolves the author name for a saved script, falling back to the active network username or <c>"Player"</c>.</summary>
	public static string ResolveAuthor(string existingAuthor) {
		if (!string.IsNullOrWhiteSpace(existingAuthor)) {
			return existingAuthor;
		}
		if (NetworkManager.CurrentTransport?.IsInitialised == true) {
			return NetworkManager.Username;
		}
		return "Player";
	}

	/// <summary>Copies an existing <c>instruction.xml</c> into <c>scripts/.backups/</c> and prunes older snapshots.</summary>
	public static void BackupExistingFile(DirectoryInfo scriptsRoot, string xmlPath, string baseName) {
		if (!File.Exists(xmlPath)) return;
		string backupsDir = Path.Combine(scriptsRoot.FullName, BackupsFolderName);
		Directory.CreateDirectory(backupsDir);

		string safePrefix = SanitizeDirectoryName(baseName);
		string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
		string dest = Path.Combine(backupsDir, $"{safePrefix}_{stamp}.xml");
		File.Copy(xmlPath, dest, overwrite: true);

		PruneOldBackups(backupsDir, safePrefix);
	}

	/// <summary>Loads recent timestamped backup snapshots from <c>scripts/.backups/</c>.</summary>
	public static List<Ic10BackupEntry> LoadBackups(DirectoryInfo root) {
		List<Ic10BackupEntry> list = new();
		if (root == null) return list;

		string backupsDir = Path.Combine(root.FullName, BackupsFolderName);
		if (!Directory.Exists(backupsDir)) return list;

		try {
			FileInfo[] files = new DirectoryInfo(backupsDir).GetFiles("*.xml");
			Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));

			for (int i = 0; i < files.Length; i++) {
				Ic10BackupEntry entry = TryLoadBackupEntry(files[i]);
				if (entry != null) {
					list.Add(entry);
				}
			}
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Failed reading IC10 backups: {ex.Message}");
		}

		return list;
	}

	/// <summary>Allocates a non-colliding physical directory name under <paramref name="root"/> for <paramref name="cleanTitle"/>.</summary>
	public static string AllocateDirectoryName(DirectoryInfo root, string cleanTitle) {
		string baseDir = SanitizeDirectoryName(cleanTitle);
		if (string.IsNullOrWhiteSpace(baseDir)) return string.Empty;
		if (!Directory.Exists(Path.Combine(root.FullName, baseDir))) {
			return baseDir;
		}
		for (int suffix = 2; suffix <= 999; suffix++) {
			string candidate = $"{baseDir}_{suffix}";
			if (!Directory.Exists(Path.Combine(root.FullName, candidate))) {
				return candidate;
			}
		}
		return $"{baseDir}_{Guid.NewGuid():N}".Substring(0, 48);
	}

	/// <summary>Sanitises a script title into a safe filesystem folder name capped at 48 characters.</summary>
	public static string SanitizeDirectoryName(string input) {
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

	/// <summary>Loads one backup file, returning null if it is corrupt or empty.</summary>
	private static Ic10BackupEntry TryLoadBackupEntry(FileInfo file) {
		InstructionData data;
		try {
			data = InstructionData.GetFromFile(file.FullName);
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Skipping corrupt IC10 backup '{file.Name}': {ex.Message}");
			return null;
		}
		if (data == null) return null;

		string title = string.IsNullOrWhiteSpace(data.Title) ? Path.GetFileNameWithoutExtension(file.Name) : data.Title;
		string stamp = file.LastWriteTime.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
		string code = data.Instructions ?? string.Empty;
		return new Ic10BackupEntry {
			FilePath = file.FullName,
			FullTitle = title,
			StampText = stamp,
			DisplayLabel = $"{title} ({stamp})",
			Instructions = code,
			LineCount = Ic10SyntaxHighlighter.CountLines(code),
			TimestampUtc = file.LastWriteTimeUtc
		};
	}

	/// <summary>Deletes the oldest backups for a script beyond the retention limit.</summary>
	private static void PruneOldBackups(string backupsDir, string safePrefix) {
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
}
