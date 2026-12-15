// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using DelightfulDiegetics.Boards.Ic10;

namespace DelightfulDiegetics.Tests;

/// <summary>
/// Deterministic in-process IC10 virtual machine used to verify semantic equivalence
/// between unminified and optimised compiler outputs across multi-tick execution.
/// </summary>
internal sealed class Ic10ReferenceVm {
	public readonly double[] Registers = new double[18]; // 0..15 = r0..r15, 16 = sp, 17 = ra
	public readonly double[] Stack = new double[512];
	public readonly Dictionary<string, Dictionary<string, double>> Devices = new(StringComparer.Ordinal);
	public readonly List<(string Device, string Property, double Value)> WriteTrace = new();
	public int InstructionsExecuted { get; private set; }

	private readonly Dictionary<string, double> _defines = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _labels = new(StringComparer.Ordinal);
	private readonly List<string[]> _lines = new();
	private int _pc;

	public void SetDevice(string device, string property, double value) {
		if (!Devices.TryGetValue(device, out Dictionary<string, double> props)) {
			props = new Dictionary<string, double>(StringComparer.Ordinal);
			Devices[device] = props;
		}
		props[property] = value;
	}

	public double GetDevice(string device, string property) {
		if (Devices.TryGetValue(device, out Dictionary<string, double> props) && props.TryGetValue(property, out double val)) {
			return val;
		}
		return 0.0;
	}

	public void Load(string code) {
		_defines.Clear();
		_aliases.Clear();
		_labels.Clear();
		_lines.Clear();
		_pc = 0;
		InstructionsExecuted = 0;

		string[] rawLines = (code ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
		for (int i = 0; i < rawLines.Length; i++) {
			string raw = rawLines[i];
			int hash = FindUnquotedHash(raw);
			string cleaned = (hash >= 0 ? raw.Substring(0, hash) : raw).Trim();
			string[] tokens = Tokenise(cleaned);
			_lines.Add(tokens);

			if (tokens.Length == 1 && tokens[0].EndsWith(":", StringComparison.Ordinal)) {
				string lbl = tokens[0].TrimEnd(':');
				if (!string.IsNullOrEmpty(lbl)) _labels[lbl] = i;
			} else if (tokens.Length >= 3 && tokens[0].Equals("define", StringComparison.OrdinalIgnoreCase)) {
				if (TryEvalLiteral(tokens[2], out double val)) {
					_defines[tokens[1]] = val;
				}
			}
		}
	}

	/// <summary>Executes up to <paramref name="ticks"/> ticks (each tick runs up to 128 instructions or until <c>yield</c>).</summary>
	public void RunTicks(int ticks, Action<int, Ic10ReferenceVm> beforeTick = null) {
		for (int tick = 0; tick < ticks; tick++) {
			beforeTick?.Invoke(tick, this);
			int steps = 0;
			while (steps < 128 && _lines.Count > 0) {
				// Matches ProgrammableChip.Execute: running past EOF halts the chip permanently.
				if (_pc < 0 || _pc >= _lines.Count) {
					break;
				}

				string[] tok = _lines[_pc];
				int curPc = _pc;
				_pc++;
				steps++;
				InstructionsExecuted++;

				if (tok.Length == 0) continue;
				if (tok.Length == 1 && tok[0].EndsWith(":", StringComparison.Ordinal)) continue;

				string op = tok[0];
				if (op == "define") continue;
				if (op == "alias" && tok.Length >= 3) {
					_aliases[tok[1]] = tok[2];
					continue;
				}
				if (op == "yield" || op == "sleep") break;
				if (op == "hcf") return;

				ExecuteInstruction(op, tok, curPc);
			}
		}
	}

	private void ExecuteInstruction(string op, string[] tok, int curPc) {
		switch (op) {
			case "move": WriteReg(tok[1], ReadVal(tok[2])); break;
			case "add": WriteReg(tok[1], ReadVal(tok[2]) + ReadVal(tok[3])); break;
			case "sub": WriteReg(tok[1], ReadVal(tok[2]) - ReadVal(tok[3])); break;
			case "mul": WriteReg(tok[1], ReadVal(tok[2]) * ReadVal(tok[3])); break;
			case "div": WriteReg(tok[1], ReadVal(tok[2]) / ReadVal(tok[3])); break;
			case "mod": {
				double a = ReadVal(tok[2]);
				double b = ReadVal(tok[3]);
				double rem = a % b;
				WriteReg(tok[1], rem < 0 ? rem + Math.Abs(b) : rem);
				break;
			}
			case "pow": WriteReg(tok[1], Math.Pow(ReadVal(tok[2]), ReadVal(tok[3]))); break;
			case "min": WriteReg(tok[1], Math.Min(ReadVal(tok[2]), ReadVal(tok[3]))); break;
			case "max": WriteReg(tok[1], Math.Max(ReadVal(tok[2]), ReadVal(tok[3]))); break;
			case "abs": WriteReg(tok[1], Math.Abs(ReadVal(tok[2]))); break;
			case "sqrt": WriteReg(tok[1], Math.Sqrt(ReadVal(tok[2]))); break;
			case "round": WriteReg(tok[1], Math.Round(ReadVal(tok[2]))); break;
			case "trunc": WriteReg(tok[1], Math.Truncate(ReadVal(tok[2]))); break;
			case "ceil": WriteReg(tok[1], Math.Ceiling(ReadVal(tok[2]))); break;
			case "floor": WriteReg(tok[1], Math.Floor(ReadVal(tok[2]))); break;
			case "log": WriteReg(tok[1], Math.Log(ReadVal(tok[2]))); break;
			case "exp": WriteReg(tok[1], Math.Exp(ReadVal(tok[2]))); break;
			case "sin": WriteReg(tok[1], Math.Sin(ReadVal(tok[2]))); break;
			case "cos": WriteReg(tok[1], Math.Cos(ReadVal(tok[2]))); break;
			case "tan": WriteReg(tok[1], Math.Tan(ReadVal(tok[2]))); break;
			case "asin": WriteReg(tok[1], Math.Asin(ReadVal(tok[2]))); break;
			case "acos": WriteReg(tok[1], Math.Acos(ReadVal(tok[2]))); break;
			case "atan": WriteReg(tok[1], Math.Atan(ReadVal(tok[2]))); break;
			case "atan2": WriteReg(tok[1], Math.Atan2(ReadVal(tok[2]), ReadVal(tok[3]))); break;
			case "sgn": {
				double v = ReadVal(tok[2]);
				WriteReg(tok[1], v > 0 ? 1 : (v < 0 ? -1 : 0));
				break;
			}
			case "clamp": {
				double v = ReadVal(tok[2]);
				double lo = ReadVal(tok[3]);
				double hi = ReadVal(tok[4]);
				WriteReg(tok[1], Math.Min(Math.Max(v, lo), hi));
				break;
			}
			case "lerp": {
				double a = ReadVal(tok[2]);
				double b = ReadVal(tok[3]);
				double t = ReadVal(tok[4]);
				WriteReg(tok[1], a + (b - a) * Math.Max(0.0, Math.Min(1.0, t)));
				break;
			}
			case "select": {
				double c = ReadVal(tok[2]);
				WriteReg(tok[1], c != 0.0 ? ReadVal(tok[3]) : ReadVal(tok[4]));
				break;
			}
			case "and": WriteReg(tok[1], Ic10Isa.LongToDouble(Ic10Isa.DoubleToLong(ReadVal(tok[2])) & Ic10Isa.DoubleToLong(ReadVal(tok[3])))); break;
			case "or": WriteReg(tok[1], Ic10Isa.LongToDouble(Ic10Isa.DoubleToLong(ReadVal(tok[2])) | Ic10Isa.DoubleToLong(ReadVal(tok[3])))); break;
			case "xor": WriteReg(tok[1], Ic10Isa.LongToDouble(Ic10Isa.DoubleToLong(ReadVal(tok[2])) ^ Ic10Isa.DoubleToLong(ReadVal(tok[3])))); break;
			case "nor": WriteReg(tok[1], Ic10Isa.LongToDouble(~(Ic10Isa.DoubleToLong(ReadVal(tok[2])) | Ic10Isa.DoubleToLong(ReadVal(tok[3]))))); break;
			case "not": WriteReg(tok[1], Ic10Isa.LongToDouble(~Ic10Isa.DoubleToLong(ReadVal(tok[2])))); break;
			case "sll": case "sla": WriteReg(tok[1], Ic10Isa.LongToDouble(Ic10Isa.DoubleToLong(ReadVal(tok[2])) << (int)ReadVal(tok[3]))); break;
			case "srl": WriteReg(tok[1], Ic10Isa.LongToDouble(Ic10Isa.DoubleToLong(ReadVal(tok[2]), signed: false) >> (int)ReadVal(tok[3]))); break;
			case "sra": WriteReg(tok[1], Ic10Isa.LongToDouble(Ic10Isa.DoubleToLong(ReadVal(tok[2])) >> (int)ReadVal(tok[3]))); break;
			case "ext": {
				long raw = Ic10Isa.DoubleToLong(ReadVal(tok[2]), signed: false) & 0x1FFFFFFFFFFFFFL;
				int off = (int)ReadVal(tok[3]);
				int len = (int)ReadVal(tok[4]);
				if (off < 0 || off >= 53 || len <= 0 || off + len > 53) throw new InvalidOperationException("ext out of range");
				ulong mask = (ulong)(((len == 53) ? 9007199254740991L : ((1L << len) - 1)) << off);
				WriteReg(tok[1], Ic10Isa.LongToDouble((long)(((ulong)raw & mask) >> off)));
				break;
			}
			case "ins": {
				int dstIdx = ResolveRegisterIndex(tok[1]);
				long val = Ic10Isa.DoubleToLong(ReadVal(tok[2]), signed: false) & 0x1FFFFFFFFFFFFFL;
				int off = (int)ReadVal(tok[3]);
				int len = (int)ReadVal(tok[4]);
				if (off < 0 || off >= 53 || len <= 0 || off + len > 53) throw new InvalidOperationException("ins out of range");
				ulong full = 9007199254740991UL;
				long baseVal = Ic10Isa.DoubleToLong(Registers[dstIdx], signed: false) & (long)full;
				ulong fieldMask = len == 53 ? full : (ulong)((1L << len) - 1);
				ulong shiftedMask = fieldMask << off;
				ulong res = (((ulong)baseVal & ~shiftedMask) | ((((ulong)val & fieldMask) << off) & shiftedMask)) & full;
				Registers[dstIdx] = Ic10Isa.LongToDouble((long)res);
				break;
			}
			case "poke": {
				int addr = (int)ReadVal(tok[1]);
				if (addr < 0 || addr >= Stack.Length) throw new InvalidOperationException("poke out of bounds");
				Stack[addr] = ReadVal(tok[2]);
				break;
			}
			case "get": {
				int addr = (int)ReadVal(tok[3]);
				if (addr < 0 || addr >= Stack.Length) throw new InvalidOperationException("get out of bounds");
				WriteReg(tok[1], Stack[addr]);
				break;
			}
			case "put": {
				int addr = (int)ReadVal(tok[2]);
				if (addr < 0 || addr >= Stack.Length) throw new InvalidOperationException("put out of bounds");
				Stack[addr] = ReadVal(tok[3]);
				break;
			}

			case "seq": WriteReg(tok[1], ReadVal(tok[2]) == ReadVal(tok[3]) ? 1 : 0); break;
			case "sne": WriteReg(tok[1], ReadVal(tok[2]) != ReadVal(tok[3]) ? 1 : 0); break;
			case "slt": WriteReg(tok[1], ReadVal(tok[2]) < ReadVal(tok[3]) ? 1 : 0); break;
			case "sgt": WriteReg(tok[1], ReadVal(tok[2]) > ReadVal(tok[3]) ? 1 : 0); break;
			case "sle": WriteReg(tok[1], ReadVal(tok[2]) <= ReadVal(tok[3]) ? 1 : 0); break;
			case "sge": WriteReg(tok[1], ReadVal(tok[2]) >= ReadVal(tok[3]) ? 1 : 0); break;
			case "seqz": WriteReg(tok[1], ReadVal(tok[2]) == 0 ? 1 : 0); break;
			case "snez": WriteReg(tok[1], ReadVal(tok[2]) != 0 ? 1 : 0); break;
			case "sltz": WriteReg(tok[1], ReadVal(tok[2]) < 0 ? 1 : 0); break;
			case "sgtz": WriteReg(tok[1], ReadVal(tok[2]) > 0 ? 1 : 0); break;
			case "slez": WriteReg(tok[1], ReadVal(tok[2]) <= 0 ? 1 : 0); break;
			case "sgez": WriteReg(tok[1], ReadVal(tok[2]) >= 0 ? 1 : 0); break;
			case "snan": WriteReg(tok[1], double.IsNaN(ReadVal(tok[2])) ? 1 : 0); break;
			case "snanz": WriteReg(tok[1], !double.IsNaN(ReadVal(tok[2])) ? 1 : 0); break;

			case "l": {
				string dev = ResolveAlias(tok[2]);
				WriteReg(tok[1], GetDevice(dev, tok[3]));
				break;
			}
			case "s": {
				string dev = ResolveAlias(tok[1]);
				double val = ReadVal(tok[3]);
				SetDevice(dev, tok[2], val);
				WriteTrace.Add((dev, tok[2], val));
				break;
			}
			case "sb": {
				string dev = "batch:" + ReadVal(tok[1]).ToString(CultureInfo.InvariantCulture);
				double val = ReadVal(tok[3]);
				SetDevice(dev, tok[2], val);
				WriteTrace.Add((dev, tok[2], val));
				break;
			}
			case "lb": {
				string dev = "batch:" + ReadVal(tok[2]).ToString(CultureInfo.InvariantCulture);
				WriteReg(tok[1], GetDevice(dev, tok[3]));
				break;
			}

			case "push": {
				int sp = (int)Registers[Ic10Isa.RegSp];
				Stack[sp] = ReadVal(tok[1]);
				Registers[Ic10Isa.RegSp] = sp + 1;
				break;
			}
			case "pop": {
				int sp = (int)Registers[Ic10Isa.RegSp] - 1;
				Registers[Ic10Isa.RegSp] = sp;
				WriteReg(tok[1], Stack[sp]);
				break;
			}
			case "peek": {
				int sp = (int)Registers[Ic10Isa.RegSp] - 1;
				WriteReg(tok[1], Stack[sp]);
				break;
			}

			case "j": _pc = (int)ReadTarget(tok[1]); break;
			case "jr": _pc = curPc + (int)ReadTarget(tok[1]); break;
			case "jal":
				Registers[Ic10Isa.RegRa] = curPc + 1;
				_pc = (int)ReadTarget(tok[1]);
				break;

			case "beq": if (ReadVal(tok[1]) == ReadVal(tok[2])) _pc = (int)ReadTarget(tok[3]); break;
			case "bne": if (ReadVal(tok[1]) != ReadVal(tok[2])) _pc = (int)ReadTarget(tok[3]); break;
			case "blt": if (ReadVal(tok[1]) < ReadVal(tok[2])) _pc = (int)ReadTarget(tok[3]); break;
			case "bgt": if (ReadVal(tok[1]) > ReadVal(tok[2])) _pc = (int)ReadTarget(tok[3]); break;
			case "ble": if (ReadVal(tok[1]) <= ReadVal(tok[2])) _pc = (int)ReadTarget(tok[3]); break;
			case "bge": if (ReadVal(tok[1]) >= ReadVal(tok[2])) _pc = (int)ReadTarget(tok[3]); break;
			case "beqz": if (ReadVal(tok[1]) == 0) _pc = (int)ReadTarget(tok[2]); break;
			case "bnez": if (ReadVal(tok[1]) != 0) _pc = (int)ReadTarget(tok[2]); break;
			case "bltz": if (ReadVal(tok[1]) < 0) _pc = (int)ReadTarget(tok[2]); break;
			case "bgtz": if (ReadVal(tok[1]) > 0) _pc = (int)ReadTarget(tok[2]); break;
			case "blez": if (ReadVal(tok[1]) <= 0) _pc = (int)ReadTarget(tok[2]); break;
			case "bgez": if (ReadVal(tok[1]) >= 0) _pc = (int)ReadTarget(tok[2]); break;
			case "bnan": if (double.IsNaN(ReadVal(tok[1]))) _pc = (int)ReadTarget(tok[2]); break;

			case "breq": if (ReadVal(tok[1]) == ReadVal(tok[2])) _pc = curPc + (int)ReadTarget(tok[3]); break;
			case "brne": if (ReadVal(tok[1]) != ReadVal(tok[2])) _pc = curPc + (int)ReadTarget(tok[3]); break;
			case "brlt": if (ReadVal(tok[1]) < ReadVal(tok[2])) _pc = curPc + (int)ReadTarget(tok[3]); break;
			case "brgt": if (ReadVal(tok[1]) > ReadVal(tok[2])) _pc = curPc + (int)ReadTarget(tok[3]); break;
			case "brle": if (ReadVal(tok[1]) <= ReadVal(tok[2])) _pc = curPc + (int)ReadTarget(tok[3]); break;
			case "brge": if (ReadVal(tok[1]) >= ReadVal(tok[2])) _pc = curPc + (int)ReadTarget(tok[3]); break;
			case "breqz": if (ReadVal(tok[1]) == 0) _pc = curPc + (int)ReadTarget(tok[2]); break;
			case "brnez": if (ReadVal(tok[1]) != 0) _pc = curPc + (int)ReadTarget(tok[2]); break;
			case "brltz": if (ReadVal(tok[1]) < 0) _pc = curPc + (int)ReadTarget(tok[2]); break;
			case "brgtz": if (ReadVal(tok[1]) > 0) _pc = curPc + (int)ReadTarget(tok[2]); break;
			case "brlez": if (ReadVal(tok[1]) <= 0) _pc = curPc + (int)ReadTarget(tok[2]); break;
			case "brgez": if (ReadVal(tok[1]) >= 0) _pc = curPc + (int)ReadTarget(tok[2]); break;

			case "beqal": if (ReadVal(tok[1]) == ReadVal(tok[2])) { Registers[Ic10Isa.RegRa] = curPc + 1; _pc = (int)ReadTarget(tok[3]); } break;
			case "bneal": if (ReadVal(tok[1]) != ReadVal(tok[2])) { Registers[Ic10Isa.RegRa] = curPc + 1; _pc = (int)ReadTarget(tok[3]); } break;
			case "beqzal": if (ReadVal(tok[1]) == 0) { Registers[Ic10Isa.RegRa] = curPc + 1; _pc = (int)ReadTarget(tok[2]); } break;
			case "bnezal": if (ReadVal(tok[1]) != 0) { Registers[Ic10Isa.RegRa] = curPc + 1; _pc = (int)ReadTarget(tok[2]); } break;

			default:
				throw new NotSupportedException($"IC10 Reference VM does not implement opcode '{op}' at line {curPc}");
		}
	}

	private string ResolveAlias(string token) {
		string cur = token;
		int guard = 0;
		while (_aliases.TryGetValue(cur, out string next) && guard++ < 8) {
			cur = next;
		}
		return cur;
	}

	private int ResolveRegisterIndex(string token) {
		string resolved = ResolveAlias(token);
		if (Ic10Isa.TryParseRegister(resolved, out int idx)) {
			return idx;
		}
		// Indirect register addressing (rr0, rrr0, ...).
		if (resolved.Length >= 3 && resolved[0] == 'r' && resolved[1] == 'r') {
			int inner = ResolveRegisterIndex(resolved.Substring(1));
			return (int)Registers[inner];
		}
		throw new InvalidOperationException($"Invalid register '{token}' (resolved '{resolved}')");
	}

	private void WriteReg(string token, double value) {
		int idx = ResolveRegisterIndex(token);
		Registers[idx] = value;
	}

	private double ReadTarget(string token) {
		if (_labels.TryGetValue(token, out int lineIdx)) return lineIdx;
		return ReadVal(token);
	}

	private double ReadVal(string token) {
		string resolved = ResolveAlias(token);
		if (_defines.TryGetValue(resolved, out double defVal)) return defVal;
		if (_labels.TryGetValue(resolved, out int lblLine)) return lblLine;
		if (Ic10Isa.BuiltinConstants.TryGetValue(resolved, out double builtin)) return builtin;
		if (Ic10Isa.TryParseRegister(resolved, out int idx)) return Registers[idx];
		if (resolved.Length >= 3 && resolved[0] == 'r' && resolved[1] == 'r') {
			int indirectIdx = ResolveRegisterIndex(resolved);
			return Registers[indirectIdx];
		}
		if (TryEvalLiteral(resolved, out double lit)) return lit;
		throw new InvalidOperationException($"Cannot evaluate IC10 operand '{token}'");
	}

	private static bool TryEvalLiteral(string token, out double value) {
		value = 0.0;
		if (string.IsNullOrEmpty(token)) return false;

		if (token.StartsWith("HASH(\"", StringComparison.Ordinal) && token.EndsWith("\")", StringComparison.Ordinal)) {
			value = Ic10CodeGen.ComputeCrc32Signed(token.Substring(6, token.Length - 8));
			return true;
		}
		if (token.StartsWith("STR(\"", StringComparison.Ordinal) && token.EndsWith("\")", StringComparison.Ordinal)) {
			if (Ic10CodeGen.TryPackAsciiString(token.Substring(5, token.Length - 7), out long packed)) {
				value = packed;
				return true;
			}
			return false;
		}
		if (token[0] == '%' && token.Length > 1) {
			string bits = token.Substring(1).Replace("_", string.Empty);
			value = Convert.ToInt64(bits, 2);
			return true;
		}
		if (token[0] == '$' && token.Length > 1) {
			string hex = token.Substring(1).Replace("_", string.Empty);
			value = Convert.ToInt64(hex, 16);
			return true;
		}
		if (token.Length > 2 && token[0] == '-' && token[1] == '$') {
			string hex = token.Substring(2).Replace("_", string.Empty);
			value = -Convert.ToInt64(hex, 16);
			return true;
		}
		// Match ProgrammableChip.DoubleValueVariable: NumberStyles.Number rejects scientific notation (1e5).
		return double.TryParse(token, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
	}

	private static int FindUnquotedHash(string s) {
		bool inQuotes = false;
		for (int i = 0; i < s.Length; i++) {
			if (s[i] == '"') inQuotes = !inQuotes;
			else if (!inQuotes && s[i] == '#') return i;
		}
		return -1;
	}

	private static string[] Tokenise(string code) {
		if (string.IsNullOrWhiteSpace(code)) return Array.Empty<string>();
		List<string> tokens = new();
		int i = 0;
		while (i < code.Length) {
			while (i < code.Length && (code[i] == ' ' || code[i] == '\t')) i++;
			if (i >= code.Length) break;
			int start = i;
			bool inQuotes = false;
			while (i < code.Length) {
				char c = code[i];
				if (c == '"') { inQuotes = !inQuotes; i++; continue; }
				if (!inQuotes && (c == ' ' || c == '\t')) break;
				i++;
			}
			tokens.Add(code.Substring(start, i - start));
		}
		return tokens.ToArray();
	}
}
