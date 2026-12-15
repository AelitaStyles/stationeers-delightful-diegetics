// Copyright (c) 2026 Aelita Styles
// IC10 preprocessing and define/alias rules adapted from StationeersIC10Editor by aproposmath (MIT License)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Expands <c>#include</c> directives (with deduplication and cycle detection), parses IC10 lines
/// into typed <see cref="Ic10Program"/> IR, substitutes safe <c>define</c>/<c>alias</c> bindings,
/// and lifts hardcoded numeric relative jump offsets into synthetic labels so later passes can
/// freely insert or delete instructions without breaking jumps.
/// </summary>
internal static class Ic10Preprocessor {
	/// <summary>Single expanded source line with provenance and lexical classification flags.</summary>
	internal sealed class RawLine {
		public string RawText;
		public Ic10SourceLocation Origin;
		public List<string> Tokens;
		public bool Keep;
		public bool IsLabel;
		public bool IsDefine;
		public bool IsAlias;
	}

	/// <summary>Expands all <c>#include</c> directives into a flat list of parsed raw lines.</summary>
	public static bool Expand(
		string source,
		string rootFileName,
		Func<string, string> includeResolver,
		out List<RawLine> expanded,
		out string error
	) {
		expanded = new List<RawLine>();
		HashSet<string> stack = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> includedOnce = new(StringComparer.OrdinalIgnoreCase);
		return ExpandRecursive(source ?? string.Empty, rootFileName ?? "Buffer", includeResolver, stack, includedOnce, expanded, out error);
	}

	/// <summary>Lowers expanded raw lines into a typed <see cref="Ic10Program"/> ready for optimisation passes.</summary>
	public static Ic10Program LowerToIr(List<RawLine> expanded) {
		// Pass 1: Discover all label names, defines, and reassigned aliases.
		HashSet<string> definedLabels = new(StringComparer.Ordinal);
		Dictionary<string, string> defines = new(StringComparer.Ordinal);
		HashSet<string> reassignedAliases = new(StringComparer.Ordinal);
		HashSet<string> seenAliases = new(StringComparer.Ordinal);

		for (int i = 0; i < expanded.Count; i++) {
			RawLine line = expanded[i];
			if (line.IsLabel) {
				string lbl = line.Tokens[0].TrimEnd(':');
				if (!string.IsNullOrEmpty(lbl)) definedLabels.Add(lbl);
			}
			if (line.Keep) continue;

			if (line.IsDefine && line.Tokens.Count >= 3) {
				defines[line.Tokens[1]] = line.Tokens[2];
			} else if (line.IsAlias && line.Tokens.Count >= 3) {
				string name = line.Tokens[1];
				if (!seenAliases.Add(name) || defines.ContainsKey(name)) {
					reassignedAliases.Add(name);
					defines.Remove(name);
				} else {
					defines[name] = line.Tokens[2];
				}
			}
		}

		// Pass 2: Pre-scan for hardcoded numeric relative jumps (e.g. `jr 2`) and create synthetic labels at their target lines.
		Dictionary<int, string> syntheticLabelsAtLine = new();
		int syntheticId = 0;
		for (int i = 0; i < expanded.Count; i++) {
			RawLine line = expanded[i];
			if (line.Tokens.Count < 2) continue;
			string op = line.Tokens[0].ToLowerInvariant();
			if (!Ic10Isa.IsRelativeJump(op)) continue;

			string lastTok = line.Tokens[line.Tokens.Count - 1];
			if (defines.TryGetValue(lastTok, out string rep) && rep != null) lastTok = rep;
			if (int.TryParse(lastTok, NumberStyles.Integer, CultureInfo.InvariantCulture, out int relOffset)) {
				int targetIdx = Math.Max(0, Math.Min(expanded.Count, i + relOffset));
				if (!syntheticLabelsAtLine.ContainsKey(targetIdx)) {
					string synName = $"__rel_{syntheticId++}";
					syntheticLabelsAtLine[targetIdx] = synName;
					definedLabels.Add(synName);
				}
			}
		}

		// Pass 3: Emit typed IR instructions and label pseudo-nodes.
		Ic10Program program = new();
		for (int i = 0; i < expanded.Count; i++) {
			if (syntheticLabelsAtLine.TryGetValue(i, out string synLabel)) {
				program.Instructions.Add(new Ic10Instruction {
					LabelName = synLabel,
					Origin = expanded[i].Origin
				});
			}

			RawLine line = expanded[i];
			if (line.Tokens.Count == 0) continue;

			if (line.IsLabel) {
				program.Instructions.Add(new Ic10Instruction {
					LabelName = line.Tokens[0].TrimEnd(':'),
					Origin = line.Origin,
					Keep = line.Keep
				});
				continue;
			}

			if (!line.Keep && line.IsDefine && line.Tokens.Count >= 3) {
				continue;
			}
			if (!line.Keep && line.IsAlias && line.Tokens.Count >= 3 && !reassignedAliases.Contains(line.Tokens[1])) {
				continue;
			}

			string opcode = line.Tokens[0].ToLowerInvariant();
			bool isRelJump = Ic10Isa.IsRelativeJump(opcode);

			// Convert relative jumps with numeric offsets to absolute jumps targeting the synthetic label.
			string effectiveOpcode = opcode;
			List<Ic10Operand> args = new(line.Tokens.Count - 1);

			for (int t = 1; t < line.Tokens.Count; t++) {
				string rawTok = line.Tokens[t];
				bool isLast = t == line.Tokens.Count - 1;

				string tok = rawTok;
				string suffix = string.Empty;
				int colon = tok.IndexOf(':');
				if (colon > 0 && !IsMacroLiteral(tok)) {
					suffix = tok.Substring(colon);
					tok = tok.Substring(0, colon);
				}

				if (defines.TryGetValue(tok, out string replacement) && replacement != null) {
					tok = replacement;
				}

				if (isRelJump && isLast && int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out int relOff)) {
					int targetIdx = Math.Max(0, Math.Min(expanded.Count, i + relOff));
					if (syntheticLabelsAtLine.TryGetValue(targetIdx, out string targetLbl)) {
						effectiveOpcode = Ic10Isa.RelativeToAbsolute(opcode);
						args.Add(Ic10Operand.FromLabel(targetLbl));
						continue;
					}
				}

				// If a relative jump targets a known label, lift it to the absolute equivalent so CFG/reordering works freely.
				if (isRelJump && isLast && definedLabels.Contains(tok)) {
					effectiveOpcode = Ic10Isa.RelativeToAbsolute(opcode);
					args.Add(Ic10Operand.FromLabel(tok));
					continue;
				}

				Ic10Operand operand = ParseOperand(tok, suffix, definedLabels, program);
				if (Ic10Isa.IsBranchOrJump(effectiveOpcode) && isLast && operand.Kind == Ic10OperandKind.Register && operand.RegisterIndex != Ic10Isa.RegRa) {
					program.HasDynamicJumps = true;
				}
				args.Add(operand);
			}

			program.Instructions.Add(new Ic10Instruction {
				Opcode = effectiveOpcode,
				Args = args,
				Origin = line.Origin,
				Keep = line.Keep
			});
		}

		if (syntheticLabelsAtLine.TryGetValue(expanded.Count, out string endSynLabel)) {
			Ic10SourceLocation endOrigin = expanded.Count > 0 ? expanded[expanded.Count - 1].Origin : new Ic10SourceLocation("Buffer", 1);
			program.Instructions.Add(new Ic10Instruction {
				LabelName = endSynLabel,
				Origin = endOrigin
			});
		}

		return program;
	}

	/// <summary>Parses a single raw IC10 operand token into a typed <see cref="Ic10Operand"/>.</summary>
	private static Ic10Operand ParseOperand(string tok, string suffix, HashSet<string> definedLabels, Ic10Program program) {
		if (Ic10Isa.IsIndirectOperand(tok)) {
			program.HasIndirectRegisters = true;
			return new Ic10Operand { Kind = Ic10OperandKind.Raw, Text = tok, Suffix = suffix };
		}

		if (Ic10Isa.TryParseRegister(tok, out int regIdx)) {
			return Ic10Operand.FromRegister(regIdx, suffix);
		}

		if (Ic10Isa.IsDirectDevice(tok)) {
			return new Ic10Operand { Kind = Ic10OperandKind.Device, Text = tok, Suffix = suffix };
		}

		if (definedLabels.Contains(tok)) {
			return Ic10Operand.FromLabel(tok);
		}

		if (TryParseIc10Number(tok, out double numVal)) {
			return Ic10Operand.FromNumber(numVal, tok);
		}

		if (Ic10Isa.BuiltinConstants.TryGetValue(tok, out double constVal)) {
			return Ic10Operand.FromNumber(constVal, tok);
		}

		return new Ic10Operand { Kind = Ic10OperandKind.Identifier, Text = tok, Suffix = suffix };
	}

	/// <summary>Parses Stationeers IC10 decimal, hex (<c>$</c>), and binary (<c>%</c>) numeric literals.</summary>
	internal static bool TryParseIc10Number(string tok, out double value) {
		value = 0.0;
		if (string.IsNullOrEmpty(tok)) return false;

		if (tok.Length > 1 && tok[0] == '%') {
			string bits = tok.Substring(1).Replace("_", string.Empty);
			if (bits.Length > 0 && bits.Length <= 63) {
				try {
					value = Convert.ToInt64(bits, 2);
					return true;
				} catch {
					return false;
				}
			}
			return false;
		}

		if (tok.Length > 1 && tok[0] == '$') {
			string hex = tok.Substring(1).Replace("_", string.Empty);
			if (long.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hexVal)) {
				value = hexVal;
				return true;
			}
			return false;
		}

		if (tok.Length > 2 && tok[0] == '-' && tok[1] == '$') {
			string hex = tok.Substring(2).Replace("_", string.Empty);
			if (long.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hexVal)) {
				value = -hexVal;
				return true;
			}
			return false;
		}

		if (tok.StartsWith("HASH(\"", StringComparison.Ordinal) && tok.EndsWith("\")", StringComparison.Ordinal) && tok.Length >= 8) {
			string inner = tok.Substring(6, tok.Length - 8);
			value = Ic10CodeGen.ComputeCrc32Signed(inner);
			return true;
		}

		if (tok.StartsWith("STR(\"", StringComparison.Ordinal) && tok.EndsWith("\")", StringComparison.Ordinal) && tok.Length >= 7) {
			string inner = tok.Substring(5, tok.Length - 7);
			if (inner.Length <= 6 && Ic10CodeGen.TryPackAsciiString(inner, out long packed)) {
				value = packed;
				return true;
			}
			return false;
		}

		return double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
	}

	/// <summary>Recursively expands <c>#include</c> directives while detecting include cycles and depth limits.</summary>
	private static bool ExpandRecursive(
		string text,
		string fileName,
		Func<string, string> resolver,
		HashSet<string> stack,
		HashSet<string> includedOnce,
		List<RawLine> output,
		out string error
	) {
		error = string.Empty;
		string[] rawLines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');

		for (int i = 0; i < rawLines.Length; i++) {
			string raw = rawLines[i];
			string trimmed = raw.Trim();

			if (TryParseIncludeTarget(trimmed, out string includeTarget)) {
				if (string.IsNullOrWhiteSpace(includeTarget)) {
					error = $"{fileName}:{i + 1}: Empty #include path";
					return false;
				}
				if (stack.Contains(includeTarget)) {
					error = $"{fileName}:{i + 1}: Circular #include '{includeTarget}'";
					return false;
				}
				if (includedOnce.Contains(includeTarget)) {
					continue;
				}
				if (resolver == null) {
					error = $"{fileName}:{i + 1}: Cannot resolve #include '{includeTarget}'";
					return false;
				}
				string includedCode = resolver(includeTarget);
				if (includedCode == null) {
					error = $"{fileName}:{i + 1}: Include not found '{includeTarget}'";
					return false;
				}

				includedOnce.Add(includeTarget);
				stack.Add(includeTarget);
				bool ok = ExpandRecursive(includedCode, includeTarget, resolver, stack, includedOnce, output, out error);
				stack.Remove(includeTarget);
				if (!ok) return false;
				continue;
			}

			output.Add(ParseRawLine(raw, new Ic10SourceLocation(fileName, i + 1)));
		}

		return true;
	}

	/// <summary>Extracts the include path from a <c>#include "..."</c> directive line.</summary>
	internal static bool TryParseIncludeTarget(string trimmedLine, out string target) {
		target = string.Empty;
		if (!Ic10SyntaxHighlighter.StartsWithInclude(trimmedLine, 0, trimmedLine.Length)) {
			return false;
		}
		string rest = trimmedLine.Substring(8).Trim();
		int commentIdx = FindUnquotedHash(rest);
		if (commentIdx >= 0) {
			rest = rest.Substring(0, commentIdx).Trim();
		}
		if (rest.Length >= 2 && rest[0] == '"' && rest[rest.Length - 1] == '"') {
			rest = rest.Substring(1, rest.Length - 2).Trim();
		}
		target = rest;
		return true;
	}

	/// <summary>Strips comments, parses <c># KEEP</c> markers, and tokenises a single source line.</summary>
	private static RawLine ParseRawLine(string raw, Ic10SourceLocation origin) {
		bool keep = raw.TrimEnd().EndsWith("# KEEP", StringComparison.OrdinalIgnoreCase);
		int commentIdx = FindUnquotedHash(raw);
		string codePart = commentIdx >= 0 ? raw.Substring(0, commentIdx) : raw;
		List<string> tokens = TokeniseCode(codePart);

		bool isLabel = tokens.Count == 1 && tokens[0].EndsWith(":", StringComparison.Ordinal);
		bool isDefine = tokens.Count >= 3 && tokens[0].Equals("define", StringComparison.OrdinalIgnoreCase);
		bool isAlias = tokens.Count >= 3 && tokens[0].Equals("alias", StringComparison.OrdinalIgnoreCase);

		return new RawLine {
			RawText = raw,
			Origin = origin,
			Tokens = tokens,
			Keep = keep && tokens.Count > 0,
			IsLabel = isLabel,
			IsDefine = isDefine,
			IsAlias = isAlias
		};
	}

	/// <summary>Returns <c>true</c> if <paramref name="tok"/> is a <c>HASH(...)</c> or <c>STR(...)</c> compile-time macro.</summary>
	private static bool IsMacroLiteral(string tok) =>
		tok.StartsWith("HASH(\"", StringComparison.Ordinal) || tok.StartsWith("STR(\"", StringComparison.Ordinal);

	/// <summary>Returns the index of the first <c>#</c> comment delimiter outside quoted strings, or -1.</summary>
	private static int FindUnquotedHash(string s) {
		bool inQuotes = false;
		for (int i = 0; i < s.Length; i++) {
			if (s[i] == '"') inQuotes = !inQuotes;
			else if (!inQuotes && s[i] == '#') return i;
		}
		return -1;
	}

	/// <summary>Splits a comment-free IC10 line into tokens while preserving quoted macro arguments.</summary>
	private static List<string> TokeniseCode(string code) {
		List<string> tokens = new();
		int i = 0;
		int len = code.Length;
		while (i < len) {
			while (i < len && (code[i] == ' ' || code[i] == '\t')) i++;
			if (i >= len) break;

			int start = i;
			bool inQuotes = false;
			while (i < len) {
				char c = code[i];
				if (c == '"') {
					inQuotes = !inQuotes;
					i++;
					continue;
				}
				if (!inQuotes && (c == ' ' || c == '\t')) break;
				i++;
			}
			tokens.Add(code.Substring(start, i - start));
		}
		return tokens;
	}
}
