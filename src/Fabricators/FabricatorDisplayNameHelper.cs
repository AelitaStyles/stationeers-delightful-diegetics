// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Text;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Resolves readable item names for fabricator screens, falling back to a humanised prefab name
/// when a modded item lacks a localisation entry and returns a vanilla sentinel such as
/// <c>&lt;N:EN:ItemKitLaunchSilo&gt;</c>.
/// </summary>
internal static class FabricatorDisplayNameHelper {
	/// <summary>
	/// Returns <paramref name="rawDisplayName"/> when it is a valid localised name, or a humanised
	/// fallback derived from the sentinel key / <paramref name="prefabName"/> when missing.
	/// </summary>
	public static string ResolveDisplayName(string rawDisplayName, string prefabName) {
		bool isSentinel = TryExtractSentinelKey(rawDisplayName, out string sentinelKey);
		if (!string.IsNullOrWhiteSpace(rawDisplayName) && !isSentinel) {
			return rawDisplayName;
		}

		string fallbackSource = !string.IsNullOrWhiteSpace(prefabName) ? prefabName : sentinelKey;
		if (string.IsNullOrWhiteSpace(fallbackSource)) {
			return rawDisplayName ?? string.Empty;
		}
		return HumanisePrefabName(fallbackSource);
	}

	/// <summary>
	/// Detects vanilla missing-localisation sentinels such as <c>&lt;N:EN:ItemKitLaunchSilo&gt;</c>,
	/// <c>&lt;D:EN:Key&gt;</c>, or <c>N:EN:Key</c>, extracting the trailing key.
	/// </summary>
	public static bool TryExtractSentinelKey(string text, out string key) {
		key = null;
		if (string.IsNullOrEmpty(text)) {
			return false;
		}

		string trimmed = text.Trim();
		if (trimmed.Length >= 7 && trimmed[0] == '<' && trimmed[trimmed.Length - 1] == '>') {
			trimmed = trimmed.Substring(1, trimmed.Length - 2);
		}
		if (trimmed.Length < 5 || trimmed[1] != ':' || !IsSentinelPrefix(trimmed[0])) {
			return false;
		}

		int secondColon = trimmed.IndexOf(':', 2);
		if (secondColon <= 2 || secondColon >= trimmed.Length - 1) {
			return false;
		}

		key = trimmed.Substring(secondColon + 1);
		return !string.IsNullOrWhiteSpace(key);
	}

	/// <summary>
	/// Converts an internal Stationeers prefab identifier such as <c>ItemKitLaunchSilo</c> into
	/// a readable fabricator label (<c>Kit (Launch Silo)</c>).
	/// </summary>
	public static string HumanisePrefabName(string prefabName) {
		if (string.IsNullOrWhiteSpace(prefabName)) {
			return string.Empty;
		}

		string body = prefabName.Trim();
		if (TryStripPrefix(body, "ItemKit", out string kitSubject)) {
			return $"Kit ({SplitIdentifierWords(kitSubject)})";
		}
		if (TryStripPrefix(body, "Kit", out string plainKitSubject)) {
			return $"Kit ({SplitIdentifierWords(plainKitSubject)})";
		}
		if (TryStripPrefix(body, "Structure", out string structureBody)) {
			return SplitIdentifierWords(structureBody);
		}
		if (TryStripPrefix(body, "Item", out string itemBody)) {
			return SplitIdentifierWords(itemBody);
		}
		return SplitIdentifierWords(body);
	}

	private static bool IsSentinelPrefix(char c) => c == 'N' || c == 'D' || c == 'I' || c == 'A';

	private static bool TryStripPrefix(string value, string prefix, out string remainder) {
		if (value.Length > prefix.Length && value.StartsWith(prefix, StringComparison.Ordinal)) {
			remainder = value.Substring(prefix.Length);
			return true;
		}
		remainder = null;
		return false;
	}

	private static string SplitIdentifierWords(string identifier) {
		StringBuilder sb = new(identifier.Length + 6);
		for (int i = 0; i < identifier.Length; i++) {
			AppendIdentifierChar(sb, identifier, i);
		}
		return sb.ToString().Trim();
	}

	private static void AppendIdentifierChar(StringBuilder sb, string source, int index) {
		char c = source[index];
		if (c == '_') {
			if (sb.Length > 0 && sb[sb.Length - 1] != ' ') {
				sb.Append(' ');
			}
			return;
		}
		if (NeedsWordSpace(source, index, c)) {
			sb.Append(' ');
		}
		sb.Append(c);
	}

	private static bool NeedsWordSpace(string source, int index, char current) {
		if (index <= 0) {
			return false;
		}
		char prev = source[index - 1];
		if (prev == ' ' || prev == '_') {
			return false;
		}
		if (char.IsUpper(current)) {
			return char.IsLower(prev) || char.IsDigit(prev)
				|| (char.IsUpper(prev) && index + 1 < source.Length && char.IsLower(source[index + 1]));
		}
		return char.IsDigit(current) && char.IsLetter(prev);
	}
}
