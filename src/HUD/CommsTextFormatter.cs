// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Sanitises and formats multiplayer chat transmissions wrapped in TextMeshPro <c>&lt;noparse&gt;</c>
/// tags for both the 3D visor <c>COMMS</c> panel and unhelmeted subtitles.
/// </summary>
internal static class CommsTextFormatter {
	private const string NoParseCloseTag = "</noparse>";

	/// <summary>
	/// Strips all <c>&lt;/noparse&gt;</c> closing tags case-insensitively and iteratively so
	/// untrusted player names or chat messages cannot break out of a <c>&lt;noparse&gt;</c> span
	/// even via nested payloads such as <c>&lt;/no&lt;/noparse&gt;parse&gt;</c>.
	/// </summary>
	public static string StripNoParseCloseTags(string input) {
		if (string.IsNullOrEmpty(input)) {
			return string.Empty;
		}

		string current = input;
		while (true) {
			int idx = current.IndexOf(NoParseCloseTag, StringComparison.OrdinalIgnoreCase);
			if (idx < 0) {
				return current;
			}
			current = current.Remove(idx, NoParseCloseTag.Length);
		}
	}

	/// <summary>
	/// Trims, strips <c>&lt;/noparse&gt;</c> tags, and optionally truncates <paramref name="input"/>
	/// to <paramref name="maxLength"/> characters (including a trailing <c>...</c> ellipsis).
	/// </summary>
	public static string SanitiseSegment(string input, int maxLength = 0) {
		if (string.IsNullOrEmpty(input)) {
			return string.Empty;
		}

		string clean = StripNoParseCloseTags(input.Trim());
		if (maxLength >= 4 && clean.Length > maxLength) {
			clean = clean.Substring(0, maxLength - 3) + "...";
		}
		return clean;
	}

	/// <summary>
	/// Formats a chat transmission for the unhelmeted subtitle overlay.
	/// </summary>
	public static string FormatSubtitleLine(string displayName, string chatText, bool isLocal) {
		string cleanSender = string.IsNullOrWhiteSpace(displayName)
			? "Speaker"
			: SanitiseSegment(displayName);
		if (string.IsNullOrWhiteSpace(cleanSender)) {
			cleanSender = "Speaker";
		}

		string cleanText = SanitiseSegment(chatText, maxLength: 180);
		string senderHex = isLocal ? "#D8DFE8CC" : "#F6B46AFF";
		return $"<b><color={senderHex}><noparse>{cleanSender}</noparse>:</color></b>  <noparse>{cleanText}</noparse>";
	}

	/// <summary>
	/// Formats a chat transmission for the 3D visor <c>COMMS</c> panel.
	/// </summary>
	public static string FormatVisorCommsLine(string displayName, string chatText, bool isLocal) {
		string cleanSender = string.IsNullOrWhiteSpace(displayName)
			? "COMMS"
			: SanitiseSegment(displayName).ToUpperInvariant();
		if (string.IsNullOrWhiteSpace(cleanSender)) {
			cleanSender = "COMMS";
		}

		string cleanText = SanitiseSegment(chatText, maxLength: 140);
		string senderHex = isLocal ? "#FFAE36CC" : "#FFB63EFF";
		return $"<b><color={senderHex}><noparse>{cleanSender}</noparse></color></b>  <noparse>{cleanText}</noparse>";
	}
}
