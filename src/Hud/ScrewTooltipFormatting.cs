// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Text;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Pure tooltip text helpers for screw-terminal current-selection lines and plain-pipe label stripping.
/// </summary>
internal static class ScrewTooltipFormatting {
	/// <summary>
	/// Prepends a <c>Current: ...</c> line built from <paramref name="action"/> to <paramref name="state"/>
	/// unless <paramref name="action"/> is blank or already shown as <paramref name="title"/>.
	/// </summary>
	public static string PrependCurrentSelection(string title, string action, string state) {
		if (string.IsNullOrWhiteSpace(action)) {
			return state;
		}

		string trimmedAction = action.Trim();
		if (string.Equals(trimmedAction, title?.Trim(), StringComparison.Ordinal)) {
			return state;
		}

		string currentLine = $"Current: <b>{trimmedAction}</b>";
		if (string.IsNullOrWhiteSpace(state)) {
			return currentLine;
		}

		if (state.StartsWith(currentLine, StringComparison.Ordinal)) {
			return state;
		}

		return $"{currentLine}\n{state}";
	}

	/// <summary>
	/// Removes a trailing line from <paramref name="builder"/> when it matches any non-empty entry in
	/// <paramref name="labels"/>, preserving any earlier warning lines.
	/// </summary>
	public static void StripTrailingMatchingLine(StringBuilder builder, string[] labels) {
		if (builder == null || builder.Length == 0 || labels == null || labels.Length == 0) {
			return;
		}

		int end = FindTrimmedEnd(builder);
		if (end == 0) {
			return;
		}

		int lineStart = FindLineStart(builder, end);
		if (MatchesAnyLabel(builder, lineStart, end - lineStart, labels)) {
			builder.Length = lineStart;
		}
	}

	private static int FindTrimmedEnd(StringBuilder builder) {
		int end = builder.Length;
		while (end > 0 && IsLineBreak(builder[end - 1])) {
			end--;
		}
		return end;
	}

	private static int FindLineStart(StringBuilder builder, int end) {
		int start = end;
		while (start > 0 && !IsLineBreak(builder[start - 1])) {
			start--;
		}
		return start;
	}

	private static bool IsLineBreak(char c) => c == '\n' || c == '\r';

	private static bool MatchesAnyLabel(StringBuilder builder, int start, int length, string[] labels) {
		for (int i = 0; i < labels.Length; i++) {
			string label = labels[i];
			if (!string.IsNullOrEmpty(label) && EqualsSlice(builder, start, length, label)) {
				return true;
			}
		}
		return false;
	}

	private static bool EqualsSlice(StringBuilder builder, int start, int length, string expected) {
		if (length != expected.Length) {
			return false;
		}
		for (int i = 0; i < length; i++) {
			if (builder[start + i] != expected[i]) {
				return false;
			}
		}
		return true;
	}
}
