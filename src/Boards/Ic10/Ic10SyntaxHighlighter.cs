// Copyright (c) 2026 Aelita Styles
// IC10 token classification concepts adapted from StationeersIC10Editor by aproposmath (MIT License)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Single-pass IC10 syntax highlighter emitting TextMeshPro <c>&lt;color=#...&gt;</c> markup in a
/// restrained terminal palette while preserving exact 1:1 visible character counts and line breaks.
/// </summary>
internal static class Ic10SyntaxHighlighter {
	public const int MaxVanillaLineLength = 90;

	private const string ColorOpcode = "#F0F2F5";
	private const string ColorRegisterDevice = "#E2C08D";
	private const string ColorLiteralDirective = "#E5A55D";
	private const string ColorLabel = "#AEB8C8";
	private const string ColorComment = "#7EA888";
	private const string ColorError = "#E06C6C";
	private const string ColorActiveLine = "#F5A64B";

	private static readonly HashSet<string> Directives = new(StringComparer.OrdinalIgnoreCase) {
		"define", "alias"
	};

	/// <summary>
	/// Formats IC10 source into TMP rich text for live editing or read-only preview.
	/// </summary>
	public static string Highlight(string source) {
		if (string.IsNullOrEmpty(source)) {
			return string.Empty;
		}

		StringBuilder sb = new(source.Length * 2);
		int pos = 0;
		int len = source.Length;

		while (pos < len) {
			int lineEnd = source.IndexOf('\n', pos);
			bool hasNewline = lineEnd >= 0;
			int end = hasNewline ? lineEnd : len;

			HighlightLine(source, pos, end, sb);
			if (hasNewline) {
				sb.Append('\n');
				pos = lineEnd + 1;
			} else {
				break;
			}
		}

		return sb.ToString();
	}

	/// <summary>Builds a 1-based line-number gutter string matching the number of lines in <paramref name="source"/>.</summary>
	public static string BuildLineNumbers(string source, int highlightZeroBasedLine = -1, int activeZeroBasedLine = -1) {
		int lines = CountLines(source);
		StringBuilder sb = new(lines * 5);
		for (int i = 0; i < lines; i++) {
			if (i > 0) sb.Append('\n');
			if (i == highlightZeroBasedLine) {
				sb.Append("<b><color=").Append(ColorError).Append('>').Append(i + 1).Append("</color></b>");
			} else if (i == activeZeroBasedLine) {
				sb.Append("<b><color=").Append(ColorActiveLine).Append('>').Append(i + 1).Append("</color></b>");
			} else {
				sb.Append(i + 1);
			}
		}
		return sb.ToString();
	}

	/// <summary>
	/// Runs a fast syntax pass checking for unclosed quotes or lines exceeding vanilla's 90-character limit.
	/// Returns <c>true</c> when no syntax warnings are found.
	/// </summary>
	public static bool ValidateSyntax(
		string source,
		out int errorLineZeroBased,
		out string errorMessage,
		int maxStackSize = 512
	) {
		errorLineZeroBased = -1;
		errorMessage = string.Empty;
		if (string.IsNullOrEmpty(source)) return true;

		int effectiveStack = maxStackSize > 0 ? maxStackSize : 512;
		int line = 0;
		int pos = 0;
		int len = source.Length;
		while (pos < len) {
			int lineEnd = source.IndexOf('\n', pos);
			int end = lineEnd >= 0 ? lineEnd : len;
			int lineLen = end - pos;

			bool inQuotes = false;
			int codeEnd = end;
			for (int i = pos; i < end; i++) {
				char c = source[i];
				if (c == '"') {
					inQuotes = !inQuotes;
				} else if (c == '#' && !inQuotes) {
					codeEnd = i;
					break;
				}
			}
			if (inQuotes) {
				errorLineZeroBased = line;
				errorMessage = $"L{line + 1}: Unclosed string quote";
				return false;
			}
			if (lineLen > MaxVanillaLineLength) {
				errorLineZeroBased = line;
				errorMessage = $"L{line + 1}: Exceeds {MaxVanillaLineLength} chars ({lineLen})";
				return false;
			}

			if (!ValidateLocalStackAddress(source, pos, codeEnd, effectiveStack, out double badAddr)) {
				errorLineZeroBased = line;
				errorMessage = $"L{line + 1}: Stack address {badAddr:0.##} out of range (0..{effectiveStack - 1})";
				return false;
			}

			if (lineEnd < 0) break;
			pos = lineEnd + 1;
			line++;
		}
		return true;
	}

	private static bool ValidateLocalStackAddress(string source, int start, int end, int maxStackSize, out double badAddr) {
		badAddr = 0.0;
		if (end <= start) return true;

		string slice = source.Substring(start, end - start).Trim();
		if (slice.Length == 0) return true;

		string[] tokens = slice.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		if (tokens.Length < 3) return true;

		string op = tokens[0];
		string addrToken = null;
		if (op == "poke" && tokens.Length >= 3) {
			addrToken = tokens[1];
		} else if (op == "get" && tokens.Length >= 4 && tokens[2] == "db") {
			addrToken = tokens[3];
		} else if (op == "put" && tokens.Length >= 4 && tokens[1] == "db") {
			addrToken = tokens[2];
		}

		if (addrToken == null) return true;

		if (double.TryParse(addrToken, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double addr)) {
			if (double.IsNaN(addr) || double.IsInfinity(addr) || addr < 0.0 || addr >= maxStackSize) {
				badAddr = addr;
				return false;
			}
		}

		return true;
	}

	/// <summary>Counts logical lines in <paramref name="source"/> (minimum 1).</summary>
	public static int CountLines(string source) {
		if (string.IsNullOrEmpty(source)) return 1;
		int count = 1;
		for (int i = 0; i < source.Length; i++) {
			if (source[i] == '\n') count++;
		}
		return count;
	}

	/// <summary>Appends TMP colour-tagged tokens for a single line slice [<paramref name="start"/>, <paramref name="end"/>).</summary>
	private static void HighlightLine(string source, int start, int end, StringBuilder sb) {
		int lineLen = end - start;
		if (lineLen <= 0) return;

		bool overLength = lineLen > MaxVanillaLineLength;
		int i = start;

		// Emit leading whitespace unchanged
		while (i < end && (source[i] == ' ' || source[i] == '\t')) {
			sb.Append(source[i++]);
		}
		if (i >= end) return;

		// Preprocessor #include directive
		if (StartsWithInclude(source, i, end)) {
			AppendColored(sb, source, i, end, ColorLiteralDirective);
			return;
		}

		bool isFirstToken = true;
		while (i < end) {
			char ch = source[i];
			if (ch == ' ' || ch == '\t') {
				sb.Append(ch);
				i++;
				continue;
			}

			// Comment to end of line
			if (ch == '#') {
				AppendColored(sb, source, i, end, ColorComment);
				return;
			}

			// Read token, keeping HASH("...") and STR("...") intact even if they contain spaces or #
			int tokStart = i;
			int tokEnd = ReadTokenEnd(source, i, end);
			string color = ClassifyToken(source, start, tokStart, tokEnd, isFirstToken, overLength);
			AppendColored(sb, source, tokStart, tokEnd, color);
			isFirstToken = false;
			i = tokEnd;
		}
	}

	/// <summary>Scans forward from <paramref name="start"/> to find the end of the current token, preserving quoted macro strings.</summary>
	private static int ReadTokenEnd(string s, int start, int end) {
		int i = start;
		bool inQuotes = false;
		while (i < end) {
			char c = s[i];
			if (c == '"') {
				inQuotes = !inQuotes;
				i++;
				continue;
			}
			if (!inQuotes && (c == ' ' || c == '\t' || c == '#')) {
				break;
			}
			i++;
		}
		return i;
	}

	/// <summary>Returns the hex highlight colour for a token based on its role (opcode, label, register, number, or identifier).</summary>
	private static string ClassifyToken(string s, int lineStart, int start, int end, bool isFirstToken, bool overLength) {
		if (overLength && end - lineStart > MaxVanillaLineLength) {
			return ColorError;
		}

		string tok = s.Substring(start, end - start);
		if (isFirstToken) {
			if (tok.EndsWith(":", StringComparison.Ordinal)) {
				return ColorLabel;
			}
			if (Directives.Contains(tok)) {
				return ColorLiteralDirective;
			}
			return ColorOpcode;
		}

		if (IsRegisterOrDevice(tok)) {
			return ColorRegisterDevice;
		}
		if (IsNumericOrHashLiteral(tok)) {
			return ColorLiteralDirective;
		}
		return ColorLabel;
	}

	/// <summary>Returns <c>true</c> if the line slice starts with a <c>#include</c> directive.</summary>
	internal static bool StartsWithInclude(string s, int start, int end) {
		const string prefix = "#include";
		if (end - start < prefix.Length) return false;
		for (int k = 0; k < prefix.Length; k++) {
			if (char.ToLowerInvariant(s[start + k]) != prefix[k]) return false;
		}
		return end - start == prefix.Length || s[start + prefix.Length] == ' ' || s[start + prefix.Length] == '\t';
	}

	/// <summary>Returns <c>true</c> if <paramref name="tok"/> is an IC10 register (<c>r*</c>, <c>ra</c>, <c>sp</c>) or device pin (<c>d*</c>).</summary>
	internal static bool IsRegisterOrDevice(string tok) {
		if (string.IsNullOrEmpty(tok)) return false;
		if (tok.Equals("sp", StringComparison.Ordinal) || tok.Equals("ra", StringComparison.Ordinal) || tok.Equals("db", StringComparison.Ordinal)) {
			return true;
		}

		// Registers: r0..r15, rr0..rra, etc.
		if (tok[0] == 'r') {
			int idx = 1;
			while (idx < tok.Length && tok[idx] == 'r') idx++;
			if (idx < tok.Length) {
				if (idx == tok.Length - 2 && tok[idx] == 's' && tok[idx + 1] == 'p') return true;
				if (idx >= 2 && idx == tok.Length - 1 && tok[idx] == 'a') return true;
				if (int.TryParse(tok.Substring(idx), out int regNum) && regNum >= 0 && regNum <= 15) return true;
			}
		}

		// Devices: d0..d5, dr0..dr15, d0:0..
		if (tok[0] == 'd') {
			int colon = tok.IndexOf(':');
			string head = colon >= 0 ? tok.Substring(0, colon) : tok;
			if (head.Length >= 2) {
				int idx = 1;
				while (idx < head.Length && head[idx] == 'r') idx++;
				if (idx < head.Length && int.TryParse(head.Substring(idx), out int devNum) && devNum >= 0 && devNum <= 15) {
					return true;
				}
			}
		}

		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="tok"/> is a numeric literal, hex/binary constant, or <c>HASH(...)</c>/<c>STR(...)</c> macro.</summary>
	internal static bool IsNumericOrHashLiteral(string tok) {
		if (string.IsNullOrEmpty(tok)) return false;
		char c = tok[0];
		if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '$' || c == '%') {
			return true;
		}
		if (tok.StartsWith("HASH(\"", StringComparison.Ordinal) || tok.StartsWith("STR(\"", StringComparison.Ordinal)) {
			return true;
		}
		return false;
	}

	/// <summary>Wraps a source slice in a TextMeshPro <c>&lt;color&gt;</c> tag and appends it to <paramref name="sb"/>.</summary>
	private static void AppendColored(StringBuilder sb, string source, int start, int end, string hexColor) {
		sb.Append("<color=").Append(hexColor).Append('>');
		for (int i = start; i < end; i++) {
			char c = source[i];
			if (c == '<') {
				// Zero-width nop keeps 1:1 visible character index while preventing TMP tag injection.
				sb.Append("<noparse><</noparse>");
			} else {
				sb.Append(c);
			}
		}
		sb.Append("</color>");
	}
}
