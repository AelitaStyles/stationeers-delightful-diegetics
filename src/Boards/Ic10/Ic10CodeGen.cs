// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Final IC10 code emission, label-to-line resolution, IEEE CRC-32 <c>HASH("...")</c> evaluation,
/// <c>STR("...")</c> big-endian packing, Stationeers-valid shortest numeric formatting (no scientific
/// notation, prefix-safe <c>$HEX</c> / <c>-$HEX</c>), and exact source map emission.
/// </summary>
internal static class Ic10CodeGen {
	private static readonly uint[] Crc32Table = BuildCrc32Table();

	/// <summary>
	/// Computes the signed 32-bit IEEE CRC-32 hash matching <c>UnityEngine.Animator.StringToHash</c>
	/// and Stationeers <c>HASH("...")</c>.
	/// </summary>
	public static int ComputeCrc32Signed(string text) {
		if (string.IsNullOrEmpty(text)) {
			return 0;
		}
		byte[] bytes = Encoding.UTF8.GetBytes(text);
		uint crc = 0xFFFFFFFFu;
		for (int i = 0; i < bytes.Length; i++) {
			crc = (crc >> 8) ^ Crc32Table[(crc ^ bytes[i]) & 0xFFu];
		}
		return unchecked((int)(crc ^ 0xFFFFFFFFu));
	}

	/// <summary>
	/// Packs up to 6 ASCII characters big-endian into a 48-bit integer matching Stationeers <c>STR("...")</c>.
	/// </summary>
	public static bool TryPackAsciiString(string text, out long packed) {
		packed = 0;
		if (text == null || text.Length > 6) {
			return false;
		}
		long acc = 0;
		for (int i = 0; i < text.Length; i++) {
			char c = text[i];
			if (c > 127) {
				return false;
			}
			acc = (acc << 8) | (byte)c;
		}
		packed = acc;
		return true;
	}

	/// <summary>
	/// Formats <paramref name="value"/> into the shortest valid Stationeers IC10 numeric literal
	/// that parses via <see cref="NumberStyles.Number"/> (no scientific <c>e</c>-notation) or
	/// <c>$HEX</c> / <c>-$HEX</c> preprocessing back to the exact same <see cref="double"/> value.
	/// </summary>
	public static string FormatShortestNumber(double value, string originalText = null, bool allowHex = true) {
		if (double.IsNaN(value)) return "nan";
		if (double.IsPositiveInfinity(value)) return "pinf";
		if (double.IsNegativeInfinity(value)) return "ninf";
		if (value == 0.0) return "0";

		// Start with an exact non-scientific decimal representation.
		string best = ToExactPlainDecimal(value);

		if (!string.IsNullOrEmpty(originalText) && ParsesAsStationeersNumber(originalText, value)) {
			best = PickShorter(best, originalText);
		}

		// Standard round-trip string (only if it has no 'E'/'e', because NumberStyles.Number forbids exponents).
		string rt = value.ToString("R", CultureInfo.InvariantCulture);
		if (rt.IndexOf('E') < 0 && rt.IndexOf('e') < 0 && ParsesAsStationeersNumber(rt, value)) {
			best = PickShorter(best, rt);
		}

		// Strip leading zero on fractional values: 0.5 -> .5, -0.5 -> -.5.
		TryShorterDecimalVariants(value, ref best);

		// Exact 53-bit integer decimal and $HEX / -$HEX candidates.
		if (value >= -9007199254740992.0 && value <= 9007199254740992.0 && Math.Truncate(value) == value) {
			long lv = (long)value;
			string dec = lv.ToString(CultureInfo.InvariantCulture);
			if (ParsesAsStationeersNumber(dec, value)) {
				best = PickShorter(best, dec);
			}

			if (allowHex && lv != long.MinValue) {
				long abs = Math.Abs(lv);
				if (abs >= 16) {
					string hex = (lv < 0 ? "-$" : "$") + abs.ToString("X", CultureInfo.InvariantCulture);
					if (hex.Length < best.Length) {
						best = hex;
					}
				}
			}
		}

		return best;
	}

	/// <summary>
	/// Emits final minified IC10 text, resolves all labels to 0-based line indices (or relative offsets),
	/// optionally lowers enum names to integers, avoids vanilla's same-line <c>$HEX</c> prefix-replace bug,
	/// and builds the exact <see cref="Ic10SourceMap"/>.
	/// </summary>
	public static Ic10CompileResult Emit(Ic10Program program, Func<string, int?> enumResolver = null) {
		List<Ic10Instruction> insns = program.Instructions;

		// Pass 1: bind each label to the 0-based line index of the next real instruction
		// (or total line count for trailing EOF labels, which halts per ProgrammableChip.Execute).
		Dictionary<string, int> labelLines = new(StringComparer.Ordinal);
		int runningLine = 0;
		for (int i = 0; i < insns.Count; i++) {
			if (insns[i].IsLabel) {
				if (!labelLines.ContainsKey(insns[i].LabelName)) {
					labelLines[insns[i].LabelName] = runningLine;
				}
			} else {
				runningLine++;
			}
		}

		// Pass 2: emit instructions and build exact line-by-line source map.
		StringBuilder sb = new();
		Ic10SourceMap sourceMap = new();
		List<string> emittedTokens = new(8);
		int curLine = 0;

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel) continue;

			emittedTokens.Clear();
			bool isRelative = Ic10Isa.IsRelativeJump(insn.Opcode);
			bool preserveFirstIdent = insn.Opcode == "define" || insn.Opcode == "alias";
			int hexCountOnLine = 0;

			for (int a = 0; a < insn.Args.Count; a++) {
				Ic10Operand op = insn.Args[a];
				string tok;
				switch (op.Kind) {
					case Ic10OperandKind.LabelRef:
						if (labelLines.TryGetValue(op.Text, out int targetLine)) {
							int value = isRelative ? (targetLine - curLine) : targetLine;
							tok = value.ToString(CultureInfo.InvariantCulture);
						} else {
							tok = op.Text;
						}
						break;

					case Ic10OperandKind.Number:
						tok = FormatShortestNumber(op.NumberValue, op.Text, allowHex: true);
						if (tok.IndexOf('$') >= 0) hexCountOnLine++;
						break;

					case Ic10OperandKind.Register:
						tok = string.IsNullOrEmpty(op.Suffix) ? op.Text : (op.Text + op.Suffix);
						break;

					case Ic10OperandKind.Identifier:
						tok = op.Text;
						if (!insn.Keep && enumResolver != null && !(a == 0 && preserveFirstIdent)) {
							int? enumVal = enumResolver(op.Text);
							if (enumVal.HasValue) {
								string intText = enumVal.Value.ToString(CultureInfo.InvariantCulture);
								if (intText.Length < op.Text.Length) {
									tok = intText;
								}
							}
						}
						break;

					default:
						tok = op.Text;
						break;
				}
				emittedTokens.Add(tok);
			}

			// Guard against vanilla ProgrammableChip._LineOfCode's naive string.Replace bug when
			// two $HEX literals on the same line share a prefix (e.g. $F and $FF -> "15F").
			if (hexCountOnLine > 1 && HasSameLineHexPrefixCollision(emittedTokens)) {
				for (int a = 0; a < insn.Args.Count; a++) {
					if (insn.Args[a].Kind == Ic10OperandKind.Number && emittedTokens[a].IndexOf('$') >= 0) {
						emittedTokens[a] = FormatShortestNumber(insn.Args[a].NumberValue, insn.Args[a].Text, allowHex: false);
					}
				}
			}

			if (curLine > 0) sb.Append('\n');
			sb.Append(insn.Opcode);
			for (int a = 0; a < emittedTokens.Count; a++) {
				sb.Append(' ').Append(emittedTokens[a]);
			}

			sourceMap.AddMapping(insn.Origin);
			curLine++;
		}

		string code = sb.ToString();
		return new Ic10CompileResult {
			Success = true,
			Code = code,
			LineCount = curLine,
			ByteCount = Encoding.UTF8.GetByteCount(code),
			SourceMap = sourceMap
		};
	}

	/// <summary>Returns <c>true</c> if a <c>$</c> hex literal collides with a vanilla same-line prefix bug.</summary>
	private static bool HasSameLineHexPrefixCollision(List<string> tokens) {
		List<string> hexParts = new(4);
		for (int i = 0; i < tokens.Count; i++) {
			int idx = tokens[i].IndexOf('$');
			if (idx >= 0) hexParts.Add(tokens[i].Substring(idx));
		}
		for (int i = 0; i < hexParts.Count; i++) {
			for (int j = 0; j < hexParts.Count; j++) {
				if (i != j && hexParts[j].StartsWith(hexParts[i], StringComparison.Ordinal)) {
					return true;
				}
			}
		}
		return false;
	}

	/// <summary>Formats <paramref name="value"/> as an exact plain decimal string without scientific notation.</summary>
	private static string ToExactPlainDecimal(double value) {
		string s = value.ToString("G17", CultureInfo.InvariantCulture);
		if (s.IndexOf('E') < 0 && s.IndexOf('e') < 0) {
			return s;
		}
		// Expand scientific notation into a plain fixed-point string accepted by NumberStyles.Number.
		string fixedStr = value.ToString("0." + new string('#', 339), CultureInfo.InvariantCulture);
		return fixedStr;
	}

	/// <summary>Tests shorter scientific and trimmed decimal spellings that round-trip identically in Stationeers.</summary>
	private static void TryShorterDecimalVariants(double value, ref string best) {
		string s = best;
		if (s.StartsWith("0.", StringComparison.Ordinal)) {
			string trimmed = s.Substring(1);
			if (ParsesAsStationeersNumber(trimmed, value)) {
				best = PickShorter(best, trimmed);
			}
		} else if (s.StartsWith("-0.", StringComparison.Ordinal)) {
			string trimmed = "-" + s.Substring(2);
			if (ParsesAsStationeersNumber(trimmed, value)) {
				best = PickShorter(best, trimmed);
			}
		}
	}

	/// <summary>Verifies that <paramref name="text"/> parses back to the exact <paramref name="expected"/> double.</summary>
	private static bool ParsesAsStationeersNumber(string text, double expected) {
		if (string.IsNullOrEmpty(text) || text.IndexOf('e') >= 0 || text.IndexOf('E') >= 0) {
			return false;
		}
		if (!double.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out double parsed)) {
			return false;
		}
		return parsed == expected;
	}

	/// <summary>Returns <paramref name="candidate"/> if it is strictly shorter than <paramref name="current"/>.</summary>
	private static string PickShorter(string current, string candidate) =>
		candidate.Length < current.Length ? candidate : current;

	/// <summary>Builds the standard IEEE 802.3 CRC-32 lookup table used for <c>HASH(...)</c> folding.</summary>
	private static uint[] BuildCrc32Table() {
		uint[] table = new uint[256];
		for (uint i = 0; i < 256; i++) {
			uint c = i;
			for (int k = 0; k < 8; k++) {
				c = (c & 1u) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
			}
			table[i] = c;
		}
		return table;
	}
}
