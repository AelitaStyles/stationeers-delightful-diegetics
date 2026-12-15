// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>Operand classification inside the IC10 optimising compiler IR.</summary>
internal enum Ic10OperandKind {
	Raw,
	Register,
	Device,
	Number,
	LabelRef,
	Identifier
}

/// <summary>Typed operand in an <see cref="Ic10Instruction"/>.</summary>
internal sealed class Ic10Operand {
	public Ic10OperandKind Kind { get; set; }
	public string Text { get; set; } = string.Empty;
	public string Suffix { get; set; } = string.Empty;
	public int RegisterIndex { get; set; } = -1; // 0..15 = r0..r15, 16 = sp, 17 = ra
	public double NumberValue { get; set; }

	public bool IsRegister0To15 => Kind == Ic10OperandKind.Register && RegisterIndex >= 0 && RegisterIndex <= 15;
	public bool IsNumber => Kind == Ic10OperandKind.Number;

	/// <summary>Returns a deep copy of this operand.</summary>
	public Ic10Operand Clone() => new() {
		Kind = Kind,
		Text = Text,
		Suffix = Suffix,
		RegisterIndex = RegisterIndex,
		NumberValue = NumberValue
	};

	/// <summary>Creates a register operand for <paramref name="index"/> with optional indirect <paramref name="suffix"/>.</summary>
	public static Ic10Operand FromRegister(int index, string suffix = "") => new() {
		Kind = Ic10OperandKind.Register,
		RegisterIndex = index,
		Text = index switch {
			16 => "sp",
			17 => "ra",
			_ => "r" + index.ToString(CultureInfo.InvariantCulture)
		},
		Suffix = suffix ?? string.Empty
	};

	/// <summary>Creates a numeric literal operand for <paramref name="value"/>.</summary>
	public static Ic10Operand FromNumber(double value, string text = null) => new() {
		Kind = Ic10OperandKind.Number,
		NumberValue = value,
		Text = text ?? value.ToString("R", CultureInfo.InvariantCulture)
	};

	/// <summary>Creates a label reference operand for <paramref name="labelName"/>.</summary>
	public static Ic10Operand FromLabel(string labelName) => new() {
		Kind = Ic10OperandKind.LabelRef,
		Text = labelName ?? string.Empty
	};

	/// <summary>Returns <c>true</c> if <paramref name="other"/> represents the same operand value.</summary>
	public bool ValueEquals(Ic10Operand other) {
		if (other == null || Kind != other.Kind) return false;
		return Kind switch {
			Ic10OperandKind.Register => RegisterIndex == other.RegisterIndex
				&& string.Equals(Suffix, other.Suffix, StringComparison.Ordinal),
			Ic10OperandKind.Number => BitConverter.DoubleToInt64Bits(NumberValue) == BitConverter.DoubleToInt64Bits(other.NumberValue),
			_ => string.Equals(Text, other.Text, StringComparison.Ordinal)
		};
	}
}

/// <summary>Single IC10 IR instruction or label pseudo-node carrying original source provenance.</summary>
internal sealed class Ic10Instruction {
	public string Opcode { get; set; } = string.Empty;
	public List<Ic10Operand> Args { get; set; } = new();
	public Ic10SourceLocation Origin { get; set; }
	public bool Keep { get; set; }
	public string LabelName { get; set; }

	public bool IsLabel => !string.IsNullOrEmpty(LabelName);

	/// <summary>Returns a deep copy of this instruction and all its operands.</summary>
	public Ic10Instruction Clone() {
		List<Ic10Operand> clonedArgs = new(Args.Count);
		for (int i = 0; i < Args.Count; i++) {
			clonedArgs.Add(Args[i].Clone());
		}
		return new Ic10Instruction {
			Opcode = Opcode,
			Args = clonedArgs,
			Origin = Origin,
			Keep = Keep,
			LabelName = LabelName
		};
	}

	/// <summary>Returns the register bitmask (bits 0..17) written by this instruction.</summary>
	public uint GetWriteMask() {
		if (IsLabel) return 0u;
		uint mask = 0u;
		if (Ic10Isa.WritesFirstArg(Opcode) && Args.Count > 0 && Args[0].Kind == Ic10OperandKind.Register && Args[0].RegisterIndex >= 0) {
			mask |= 1u << Args[0].RegisterIndex;
		}
		if (Ic10Isa.IsCall(Opcode)) {
			mask |= 1u << Ic10Isa.RegRa;
		}
		if (Opcode == "push" || Opcode == "pop") {
			mask |= 1u << Ic10Isa.RegSp;
		}
		return mask;
	}

	/// <summary>Returns the register bitmask (bits 0..17) read by this instruction.</summary>
	public uint GetReadMask() {
		if (IsLabel) return 0u;
		uint mask = 0u;
		// `ins` is read-modify-write on Args[0] (reads the existing bitfield before inserting).
		int startArg = (Ic10Isa.WritesFirstArg(Opcode) && Opcode != "ins") ? 1 : 0;
		for (int i = startArg; i < Args.Count; i++) {
			if (Args[i].Kind == Ic10OperandKind.Register && Args[i].RegisterIndex >= 0) {
				mask |= 1u << Args[i].RegisterIndex;
			}
		}
		if (Opcode == "push" || Opcode == "pop" || Opcode == "peek") {
			mask |= 1u << Ic10Isa.RegSp;
		}
		return mask;
	}

	/// <summary>Returns the jump/branch target operand if this instruction is a jump, branch, or call.</summary>
	public Ic10Operand GetBranchTargetOperand() {
		if (IsLabel || Args.Count == 0) return null;
		return Ic10Isa.IsBranchOrJump(Opcode) ? Args[Args.Count - 1] : null;
	}
}

/// <summary>Mutable IC10 program IR passed through all optimisation passes.</summary>
internal sealed class Ic10Program {
	public List<Ic10Instruction> Instructions { get; set; } = new();
	public bool HasIndirectRegisters { get; set; }
	public bool HasDynamicJumps { get; set; }
	/// <summary>Number of stack slots reserved at addresses <c>0..N-1</c> by compiler-generated LUTs.</summary>
	public int CompilerAllocatedStackSlots { get; set; }
}

/// <summary>Static IC10 ISA metadata covering opcodes, purity, inversions, zero variants, and constants.</summary>
internal static class Ic10Isa {
	public const int RegSp = 16;
	public const int RegRa = 17;
	public const uint AllGeneralRegistersMask = 0xFFFFu; // r0..r15

	public static readonly Dictionary<string, double> BuiltinConstants = new(StringComparer.Ordinal) {
		["pi"] = Math.PI,
		["tau"] = Math.PI * 2.0,
		["deg2rad"] = 0.01745329238474369,
		["rad2deg"] = 57.295780181884766,
		["rgas"] = 8.31446261815324,
		["epsilon"] = double.Epsilon,
		["nan"] = double.NaN,
		["pinf"] = double.PositiveInfinity,
		["ninf"] = double.NegativeInfinity
	};

	/// <summary>Matches Stationeers <c>ProgrammableChip.LongToDouble</c> (54-bit two's complement).</summary>
	public static double LongToDouble(long l) {
		bool neg = (l & 0x20000000000000L) != 0;
		l &= 0x1FFFFFFFFFFFFFL;
		if (neg) {
			l |= -9007199254740992L;
		}
		return l;
	}

	/// <summary>Matches Stationeers <c>ProgrammableChip.DoubleToLong</c> (54-bit signed/unsigned).</summary>
	public static long DoubleToLong(double d, bool signed = true) {
		long num = (long)(d % 9007199254740992.0);
		if (!signed) {
			num &= 0x3FFFFFFFFFFFFFL;
		}
		return num;
	}

	private static readonly HashSet<string> PureFirstArgWriters = new(StringComparer.Ordinal) {
		"move", "add", "sub", "mul", "div", "mod", "pow",
		"sqrt", "round", "trunc", "ceil", "floor", "max", "min", "abs", "log", "exp", "sgn", "clamp", "lerp",
		"sin", "asin", "tan", "atan", "cos", "acos", "atan2",
		"and", "or", "xor", "nor", "not", "srl", "sra", "sll", "sla", "rol", "ror", "ext", "ins",
		"slt", "sgt", "sle", "sge", "seq", "sne", "sap", "sna",
		"sltz", "sgtz", "slez", "sgez", "seqz", "snez", "sapz", "snaz", "snan", "snanz",
		"select"
	};

	private static readonly HashSet<string> ImpureFirstArgWriters = new(StringComparer.Ordinal) {
		"l", "ls", "lr", "lb", "lbs", "lbn", "lbns", "ld",
		"sdse", "sdns", "rand", "peek", "pop", "get", "getd", "rmap"
	};

	private static readonly HashSet<string> UnconditionalJumps = new(StringComparer.Ordinal) {
		"j", "jr"
	};

	private static readonly HashSet<string> CallOps = new(StringComparer.Ordinal) {
		"jal", "bltzal", "bgezal", "blezal", "bgtzal", "beqal", "bneal",
		"bdseal", "bdnsal", "bltal", "bgtal", "bleal", "bgeal",
		"bapal", "bnaal", "beqzal", "bnezal", "bapzal", "bnazal"
	};

	private static readonly HashSet<string> RelativeJumps = new(StringComparer.Ordinal) {
		"jr", "brap", "brapz", "brdns", "brdse", "breq", "breqz", "brge", "brgez",
		"brgt", "brgtz", "brle", "brlez", "brlt", "brltz", "brna", "brnan", "brnaz",
		"brne", "brnez"
	};

	private static readonly HashSet<string> ConditionalBranches = new(StringComparer.Ordinal) {
		"bltz", "bgez", "blez", "bgtz", "bdse", "bdns", "beq", "bne", "bap", "bna",
		"blt", "bgt", "ble", "bge", "beqz", "bnez", "bapz", "bnaz", "bnan",
		"bdnvl", "bdnvs",
		"brdse", "brdns", "brltz", "brgez", "brlez", "brgtz", "breq", "brne", "brap", "brna",
		"brlt", "brgt", "brle", "brge", "breqz", "brnez", "brapz", "brnaz", "brnan",
		"bltzal", "bgezal", "blezal", "bgtzal", "beqal", "bneal",
		"bdseal", "bdnsal", "bltal", "bgtal", "bleal", "bgeal",
		"bapal", "bnaal", "beqzal", "bnezal", "bapzal", "bnazal"
	};

	public static readonly Dictionary<string, string> ZeroVariantBranches = new(StringComparer.Ordinal) {
		["beq"] = "beqz",
		["bne"] = "bnez",
		["blt"] = "bltz",
		["bgt"] = "bgtz",
		["ble"] = "blez",
		["bge"] = "bgez",
		["bap"] = "bapz",
		["bna"] = "bnaz",
		["breq"] = "breqz",
		["brne"] = "brnez",
		["brlt"] = "brltz",
		["brgt"] = "brgtz",
		["brle"] = "brlez",
		["brge"] = "brgez",
		// Note: vanilla ProgrammableChip._LineOfCode has an arity bug on brapz, brnaz, bapzal, bnazal
		// (checks Length != 3 then indexes array[3]), so never lower into those four opcodes.
		["beqal"] = "beqzal",
		["bneal"] = "bnezal",
		["bltal"] = "bltzal",
		["bgtal"] = "bgtzal",
		["bleal"] = "blezal",
		["bgeal"] = "bgezal"
	};

	public static readonly Dictionary<string, string> ZeroVariantSets = new(StringComparer.Ordinal) {
		["seq"] = "seqz",
		["sne"] = "snez",
		["slt"] = "sltz",
		["sgt"] = "sgtz",
		["sle"] = "slez",
		["sge"] = "sgez",
		["sap"] = "sapz",
		["sna"] = "snaz"
	};

	public static readonly Dictionary<string, string> InvertedBranches = new(StringComparer.Ordinal) {
		["beq"] = "bne", ["bne"] = "beq",
		["blt"] = "bge", ["bge"] = "blt",
		["bgt"] = "ble", ["ble"] = "bgt",
		["beqz"] = "bnez", ["bnez"] = "beqz",
		["bltz"] = "bgez", ["bgez"] = "bltz",
		["bgtz"] = "blez", ["blez"] = "bgtz",
		["bdse"] = "bdns", ["bdns"] = "bdse",
		["bap"] = "bna", ["bna"] = "bap",
		["bapz"] = "bnaz", ["bnaz"] = "bapz",
		["breq"] = "brne", ["brne"] = "breq",
		["brlt"] = "brge", ["brge"] = "brlt",
		["brgt"] = "brle", ["brle"] = "brgt",
		["breqz"] = "brnez", ["brnez"] = "breqz",
		["brltz"] = "brgez", ["brgez"] = "brltz",
		["brgtz"] = "brlez", ["brlez"] = "brgtz",
		["brdse"] = "brdns", ["brdns"] = "brdse",
		["brap"] = "brna", ["brna"] = "brap",
		["brapz"] = "brnaz", ["brnaz"] = "brapz"
	};

	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> is side-effect-free and writes its first argument.</summary>
	public static bool IsPure(string opcode) => PureFirstArgWriters.Contains(opcode);
	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> writes its first argument (pure or impure).</summary>
	public static bool WritesFirstArg(string opcode) => PureFirstArgWriters.Contains(opcode) || ImpureFirstArgWriters.Contains(opcode);
	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> is an unconditional jump.</summary>
	public static bool IsUnconditionalJump(string opcode) => UnconditionalJumps.Contains(opcode);
	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> is a link-and-jump call instruction.</summary>
	public static bool IsCall(string opcode) => CallOps.Contains(opcode);
	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> uses a PC-relative jump offset.</summary>
	public static bool IsRelativeJump(string opcode) => RelativeJumps.Contains(opcode);
	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> is a conditional branch.</summary>
	public static bool IsConditionalBranch(string opcode) => ConditionalBranches.Contains(opcode);
	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> is any branch or jump.</summary>
	public static bool IsBranchOrJump(string opcode) => UnconditionalJumps.Contains(opcode) || ConditionalBranches.Contains(opcode) || opcode == "jal";
	/// <summary>Returns <c>true</c> if <paramref name="opcode"/> terminates a basic block.</summary>
	public static bool IsTerminator(string opcode) => UnconditionalJumps.Contains(opcode) || ConditionalBranches.Contains(opcode) || opcode == "hcf";

	/// <summary>Converts a relative branch opcode to its absolute equivalent when rewriting targets to labels.</summary>
	public static string RelativeToAbsolute(string opcode) => opcode switch {
		"jr" => "j",
		"breq" => "beq",
		"brne" => "bne",
		"brlt" => "blt",
		"brgt" => "bgt",
		"brle" => "ble",
		"brge" => "bge",
		"breqz" => "beqz",
		"brnez" => "bnez",
		"brltz" => "bltz",
		"brgtz" => "bgtz",
		"brlez" => "blez",
		"brgez" => "bgez",
		"brdse" => "bdse",
		"brdns" => "bdns",
		"brap" => "bap",
		"brna" => "bna",
		"brapz" => "bapz",
		"brnaz" => "bnaz",
		"brnan" => "bnan",
		_ => opcode
	};

	/// <summary>Tries to parse a direct register token (<c>r0</c>.. <c>r15</c>, <c>sp</c>, <c>ra</c>).</summary>
	public static bool TryParseRegister(string token, out int regIndex) {
		regIndex = -1;
		if (string.IsNullOrEmpty(token)) return false;
		if (token == "sp") { regIndex = RegSp; return true; }
		if (token == "ra") { regIndex = RegRa; return true; }
		if (token.Length >= 2 && token[0] == 'r' && int.TryParse(token.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= 0 && n <= 15) {
			regIndex = n;
			return true;
		}
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="token"/> uses indirect register/device addressing (<c>rr*</c>, <c>dr*</c>).</summary>
	public static bool IsIndirectOperand(string token) {
		if (string.IsNullOrEmpty(token) || token.Length < 3) return false;
		return (token[0] == 'r' && token[1] == 'r') || (token[0] == 'd' && token[1] == 'r');
	}

	/// <summary>Returns <c>true</c> for direct device tokens (<c>db</c>, <c>d0</c>..<c>d5</c>).</summary>
	public static bool IsDirectDevice(string token) {
		if (string.IsNullOrEmpty(token)) return false;
		if (token == "db") return true;
		return token.Length == 2 && token[0] == 'd' && token[1] >= '0' && token[1] <= '5';
	}

	/// <summary>Evaluates a pure unary IC10 operation matching Stationeers <c>ProgrammableChip</c> semantics.</summary>
	public static bool TryEvalUnary(string op, double a, out double result) {
		result = 0.0;
		switch (op) {
			case "abs": result = Math.Abs(a); return true;
			case "ceil": result = Math.Ceiling(a); return true;
			case "floor": result = Math.Floor(a); return true;
			case "round": result = Math.Round(a); return true;
			case "trunc": result = Math.Truncate(a); return true;
			case "sqrt": if (a >= 0.0) { result = Math.Sqrt(a); return true; } return false;
			case "sin": result = Math.Sin(a); return true;
			case "cos": result = Math.Cos(a); return true;
			case "tan": result = Math.Tan(a); return true;
			case "asin": if (a >= -1.0 && a <= 1.0) { result = Math.Asin(a); return true; } return false;
			case "acos": if (a >= -1.0 && a <= 1.0) { result = Math.Acos(a); return true; } return false;
			case "atan": result = Math.Atan(a); return true;
			case "log": if (a > 0.0) { result = Math.Log(a); return true; } return false;
			case "exp": result = Math.Exp(a); return true;
			case "sgn": result = a > 0.0 ? 1.0 : (a < 0.0 ? -1.0 : 0.0); return true;
			case "not": result = LongToDouble(~DoubleToLong(a)); return true;
			case "seqz": result = a == 0.0 ? 1.0 : 0.0; return true;
			case "snez": result = a != 0.0 ? 1.0 : 0.0; return true;
			case "sltz": result = a < 0.0 ? 1.0 : 0.0; return true;
			case "sgtz": result = a > 0.0 ? 1.0 : 0.0; return true;
			case "slez": result = a <= 0.0 ? 1.0 : 0.0; return true;
			case "sgez": result = a >= 0.0 ? 1.0 : 0.0; return true;
			case "snan": result = double.IsNaN(a) ? 1.0 : 0.0; return true;
			case "snanz": result = double.IsNaN(a) ? 0.0 : 1.0; return true;
			default: return false;
		}
	}

	/// <summary>Evaluates a pure binary IC10 operation matching Stationeers <c>ProgrammableChip</c> semantics.</summary>
	public static bool TryEvalBinary(string op, double a, double b, out double result) {
		result = 0.0;
		switch (op) {
			case "add": result = a + b; return true;
			case "sub": result = a - b; return true;
			case "mul": result = a * b; return true;
			case "div": if (b != 0.0) { result = a / b; return true; } return false;
			case "mod": if (b != 0.0) { double m = a % b; result = m < 0.0 ? m + Math.Abs(b) : m; return true; } return false;
			case "pow": result = Math.Pow(a, b); return true;
			case "min": result = Math.Min(a, b); return true;
			case "max": result = Math.Max(a, b); return true;
			case "atan2": result = Math.Atan2(a, b); return true;
			case "and": result = LongToDouble(DoubleToLong(a) & DoubleToLong(b)); return true;
			case "or": result = LongToDouble(DoubleToLong(a) | DoubleToLong(b)); return true;
			case "xor": result = LongToDouble(DoubleToLong(a) ^ DoubleToLong(b)); return true;
			case "nor": result = LongToDouble(~(DoubleToLong(a) | DoubleToLong(b))); return true;
			case "sll": case "sla": result = LongToDouble(DoubleToLong(a) << (int)b); return true;
			case "sra": result = LongToDouble(DoubleToLong(a) >> (int)b); return true;
			case "srl": result = LongToDouble(DoubleToLong(a, signed: false) >> (int)b); return true;
			case "seq": result = a == b ? 1.0 : 0.0; return true;
			case "sne": result = a != b ? 1.0 : 0.0; return true;
			case "slt": result = a < b ? 1.0 : 0.0; return true;
			case "sgt": result = a > b ? 1.0 : 0.0; return true;
			case "sle": result = a <= b ? 1.0 : 0.0; return true;
			case "sge": result = a >= b ? 1.0 : 0.0; return true;
			default: return false;
		}
	}

	/// <summary>Evaluates a pure ternary IC10 operation matching Stationeers <c>ProgrammableChip</c> semantics.</summary>
	public static bool TryEvalTernary(string op, double a, double b, double c, out double result) {
		result = 0.0;
		switch (op) {
			case "select": result = a != 0.0 ? b : c; return true;
			case "clamp": result = Math.Min(Math.Max(a, b), c); return true;
			case "lerp": result = a + (b - a) * Math.Max(0.0, Math.Min(1.0, c)); return true;
			default: return false;
		}
	}
}
