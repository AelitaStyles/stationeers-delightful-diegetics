// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Peephole fusion and idiom recognition passes for <see cref="Ic10Program"/>:
/// compare-and-branch fusion, sub-and-branch fusion, <c>clamp</c> and clamped-<c>lerp</c> recognition,
/// native <c>nor</c> synthesis, tail-call optimisation, same-tick dead device-write elimination,
/// arithmetic if-conversion, and exact IEEE-754 strength reduction.
/// </summary>
internal static class Ic10PeepholePasses {
	private static readonly Dictionary<string, string> SetToDirectBranch = new(StringComparer.Ordinal) {
		["seq"] = "beq", ["sne"] = "bne",
		["slt"] = "blt", ["sgt"] = "bgt",
		["sle"] = "ble", ["sge"] = "bge",
		["sap"] = "bap", ["sna"] = "bna",
		["seqz"] = "beqz", ["snez"] = "bnez",
		["sltz"] = "bltz", ["sgtz"] = "bgtz",
		["slez"] = "blez", ["sgez"] = "bgez",
		["sapz"] = "bapz", ["snaz"] = "bnaz",
		["snan"] = "bnan"
	};

	private static readonly Dictionary<string, string> SetToInvertedBranch = new(StringComparer.Ordinal) {
		["seq"] = "bne", ["sne"] = "beq",
		["slt"] = "bge", ["sgt"] = "ble",
		["sle"] = "bgt", ["sge"] = "blt",
		["sap"] = "bna", ["sna"] = "bap",
		["seqz"] = "bnez", ["snez"] = "beqz",
		["sltz"] = "bgez", ["sgtz"] = "blez",
		["slez"] = "bgtz", ["sgez"] = "bltz",
		["sapz"] = "bnaz", ["snaz"] = "bapz",
		["snanz"] = "bnan"
	};

	private static readonly Dictionary<string, string> SubZeroBranchToDirect = new(StringComparer.Ordinal) {
		["beqz"] = "beq",
		["bnez"] = "bne",
		["bltz"] = "blt",
		["bgtz"] = "bgt",
		["blez"] = "ble",
		["bgez"] = "bge"
	};

	private static readonly HashSet<string> ArithmeticDiamondOps = new(StringComparer.Ordinal) {
		"add", "sub", "mul", "min", "max", "and", "or", "xor"
	};

	/// <summary>Runs all peephole fusion and idiom passes once. Returns <c>true</c> if IR changed.</summary>
	public static bool Run(Ic10Program program) {
		bool changed = false;
		if (!program.HasDynamicJumps) {
			if (!program.HasIndirectRegisters) {
				changed |= FuseCompareAndBranch(program);
				changed |= FuseSubAndBranch(program);
				changed |= RecogniseClampIdioms(program);
				changed |= RecogniseClampedLerp(program);
				changed |= SynthesiseNor(program);
				changed |= ConvertArithmeticDiamonds(program);
			}
			changed |= OptimiseTailCalls(program);
			changed |= EliminateDeadDeviceWrites(program);
		}
		changed |= ReduceStrength(program);
		return changed;
	}

	/// <summary>Fuses <c>sCOND rT ...; beqz/bnez rT L</c> into a single branch when <c>rT</c> is dead afterwards.</summary>
	public static bool FuseCompareAndBranch(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		if (insns.Count < 2) return false;

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		bool changed = false;

		for (int i = 0; i + 1 < insns.Count; i++) {
			Ic10Instruction cmp = insns[i];
			Ic10Instruction br = insns[i + 1];
			if (cmp.IsLabel || cmp.Keep || br.IsLabel || br.Keep) continue;
			if (cmp.Args.Count < 2 || !cmp.Args[0].IsRegister0To15) continue;
			if (br.Args.Count != 2 || !br.Args[0].IsRegister0To15) continue;

			bool isBnez = br.Opcode == "bnez";
			bool isBeqz = br.Opcode == "beqz";
			if (!isBnez && !isBeqz) continue;

			int tempReg = cmp.Args[0].RegisterIndex;
			if (br.Args[0].RegisterIndex != tempReg) continue;
			if ((liveness.LiveOut[i + 1] & (1u << tempReg)) != 0u) continue;

			Dictionary<string, string> table = isBnez ? SetToDirectBranch : SetToInvertedBranch;
			if (!table.TryGetValue(cmp.Opcode, out string fusedOp)) continue;

			List<Ic10Operand> newArgs = new(cmp.Args.Count);
			for (int a = 1; a < cmp.Args.Count; a++) {
				newArgs.Add(cmp.Args[a].Clone());
			}
			newArgs.Add(br.Args[1].Clone());

			insns[i] = new Ic10Instruction {
				Opcode = fusedOp,
				Args = newArgs,
				Origin = cmp.Origin
			};
			insns.RemoveAt(i + 1);
			changed = true;
			liveness = Ic10Cfg.ComputeLiveness(program);
		}

		return changed;
	}

	/// <summary>Fuses <c>sub rT a b; b*z rT L</c> into <c>b* a b L</c> when <c>rT</c> is dead afterwards.</summary>
	public static bool FuseSubAndBranch(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		if (insns.Count < 2) return false;

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		bool changed = false;

		for (int i = 0; i + 1 < insns.Count; i++) {
			Ic10Instruction sub = insns[i];
			Ic10Instruction br = insns[i + 1];
			if (sub.IsLabel || sub.Keep || br.IsLabel || br.Keep) continue;
			if (sub.Opcode != "sub" || sub.Args.Count != 3 || !sub.Args[0].IsRegister0To15) continue;
			if (br.Args.Count != 2 || !br.Args[0].IsRegister0To15) continue;
			if (!SubZeroBranchToDirect.TryGetValue(br.Opcode, out string fusedOp)) continue;

			int tempReg = sub.Args[0].RegisterIndex;
			if (br.Args[0].RegisterIndex != tempReg) continue;
			if ((liveness.LiveOut[i + 1] & (1u << tempReg)) != 0u) continue;

			insns[i] = new Ic10Instruction {
				Opcode = fusedOp,
				Args = new List<Ic10Operand> { sub.Args[1].Clone(), sub.Args[2].Clone(), br.Args[1].Clone() },
				Origin = sub.Origin
			};
			insns.RemoveAt(i + 1);
			changed = true;
			liveness = Ic10Cfg.ComputeLiveness(program);
		}

		return changed;
	}

	/// <summary>Fuses <c>max rT x lo; min rD rT hi</c> (or swapped) into <c>clamp rD x lo hi</c> when <c>lo &lt;= hi</c>.</summary>
	public static bool RecogniseClampIdioms(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		if (insns.Count < 2) return false;

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		bool changed = false;

		for (int i = 0; i + 1 < insns.Count; i++) {
			Ic10Instruction first = insns[i];
			Ic10Instruction second = insns[i + 1];
			if (first.IsLabel || first.Keep || second.IsLabel || second.Keep) continue;
			if (first.Args.Count != 3 || second.Args.Count != 3) continue;
			if (!first.Args[0].IsRegister0To15 || !second.Args[0].IsRegister0To15) continue;

			bool maxThenMin = first.Opcode == "max" && second.Opcode == "min";
			bool minThenMax = first.Opcode == "min" && second.Opcode == "max";
			if (!maxThenMin && !minThenMax) continue;

			int tempReg = first.Args[0].RegisterIndex;
			int dstReg = second.Args[0].RegisterIndex;
			if (tempReg != dstReg && (liveness.LiveOut[i + 1] & (1u << tempReg)) != 0u) continue;

			if (!TrySplitValueAndConst(first.Args[1], first.Args[2], out Ic10Operand xOp, out double c1)) continue;
			if (!TrySplitRegAndConst(second.Args[1], second.Args[2], tempReg, out double c2)) continue;

			double lo = maxThenMin ? c1 : c2;
			double hi = maxThenMin ? c2 : c1;
			if (double.IsNaN(lo) || double.IsNaN(hi) || lo > hi) continue;

			insns[i] = new Ic10Instruction {
				Opcode = "clamp",
				Args = new List<Ic10Operand> {
					second.Args[0].Clone(),
					xOp.Clone(),
					Ic10Operand.FromNumber(lo),
					Ic10Operand.FromNumber(hi)
				},
				Origin = first.Origin
			};
			insns.RemoveAt(i + 1);
			changed = true;
			liveness = Ic10Cfg.ComputeLiveness(program);
		}

		return changed;
	}

	/// <summary>
	/// Recognises clamped linear interpolation idioms:
	/// 4-line variable endpoints (<c>clamp rF rawF 0 1; sub rT b a; mul rT rT rF; add rD a rT</c>) and
	/// 3-line constant endpoints (<c>clamp rF rawF 0 1; mul rT delta rF; add rD a rT</c>), collapsing
	/// them into a single native <c>lerp rD a b rawF</c> (matching <c>RocketMath.Lerp</c> semantics).
	/// </summary>
	public static bool RecogniseClampedLerp(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		if (insns.Count < 3) return false;

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		bool changed = false;

		for (int i = 0; i + 2 < insns.Count; i++) {
			Ic10Instruction clp = insns[i];
			if (clp.IsLabel || clp.Keep || clp.Opcode != "clamp" || clp.Args.Count != 4 || !clp.Args[0].IsRegister0To15) continue;
			if (!clp.Args[2].IsNumber || clp.Args[2].NumberValue != 0.0) continue;
			if (!clp.Args[3].IsNumber || clp.Args[3].NumberValue != 1.0) continue;

			int rF = clp.Args[0].RegisterIndex;

			// 4-line form: clamp rF rawF 0 1; sub rT b a; mul rMul rT rF; add rD a rMul
			if (i + 3 < insns.Count) {
				Ic10Instruction sub = insns[i + 1];
				Ic10Instruction mul = insns[i + 2];
				Ic10Instruction add = insns[i + 3];

				if (!sub.IsLabel && !sub.Keep && !mul.IsLabel && !mul.Keep && !add.IsLabel && !add.Keep
					&& sub.Opcode == "sub" && sub.Args.Count == 3 && sub.Args[0].IsRegister0To15
					&& mul.Opcode == "mul" && mul.Args.Count == 3 && mul.Args[0].IsRegister0To15
					&& add.Opcode == "add" && add.Args.Count == 3 && add.Args[0].IsRegister0To15) {
					int rT = sub.Args[0].RegisterIndex;
					int rMul = mul.Args[0].RegisterIndex;
					int rD = add.Args[0].RegisterIndex;
					Ic10Operand bOp = sub.Args[1];
					Ic10Operand aOp = sub.Args[2];

					if (OperandsMatchPair(mul.Args[1], mul.Args[2], rT, rF)
						&& OperandsMatchRegAndOp(add.Args[1], add.Args[2], rMul, aOp)
						&& !OperandUsesReg(aOp, rF) && !OperandUsesReg(bOp, rF)
						&& !OperandUsesReg(aOp, rT) && rT != rF) {
						uint liveAfter = liveness.LiveOut[i + 3];
						if ((rF == rD || (liveAfter & (1u << rF)) == 0u)
							&& (rT == rD || (liveAfter & (1u << rT)) == 0u)
							&& (rMul == rD || (liveAfter & (1u << rMul)) == 0u)) {
							insns[i] = new Ic10Instruction {
								Opcode = "lerp",
								Args = new List<Ic10Operand> { add.Args[0].Clone(), aOp.Clone(), bOp.Clone(), clp.Args[1].Clone() },
								Origin = clp.Origin
							};
							insns.RemoveRange(i + 1, 3);
							changed = true;
							liveness = Ic10Cfg.ComputeLiveness(program);
							continue;
						}
					}
				}
			}

			// 3-line constant-endpoint form (after `sub b a` folded to `delta`):
			// clamp rF rawF 0 1; mul rMul delta rF; add rD aConst rMul -> lerp rD aConst (aConst+delta) rawF
			{
				Ic10Instruction mul = insns[i + 1];
				Ic10Instruction add = insns[i + 2];
				if (!mul.IsLabel && !mul.Keep && !add.IsLabel && !add.Keep
					&& mul.Opcode == "mul" && mul.Args.Count == 3 && mul.Args[0].IsRegister0To15
					&& add.Opcode == "add" && add.Args.Count == 3 && add.Args[0].IsRegister0To15) {
					int rMul = mul.Args[0].RegisterIndex;
					int rD = add.Args[0].RegisterIndex;
					if (TrySplitRegAndConst(mul.Args[1], mul.Args[2], rF, out double delta)
						&& TrySplitRegAndConst(add.Args[1], add.Args[2], rMul, out double aConst)) {
						double bConst = aConst + delta;
						uint liveAfter = liveness.LiveOut[i + 2];
						if (!double.IsNaN(bConst) && !double.IsInfinity(bConst)
							&& (rF == rD || (liveAfter & (1u << rF)) == 0u)
							&& (rMul == rD || (liveAfter & (1u << rMul)) == 0u)) {
							insns[i] = new Ic10Instruction {
								Opcode = "lerp",
								Args = new List<Ic10Operand> {
									add.Args[0].Clone(),
									Ic10Operand.FromNumber(aConst),
									Ic10Operand.FromNumber(bConst),
									clp.Args[1].Clone()
								},
								Origin = clp.Origin
							};
							insns.RemoveRange(i + 1, 2);
							changed = true;
							liveness = Ic10Cfg.ComputeLiveness(program);
						}
					}
				}
			}
		}

		return changed;
	}

	/// <summary>Collapses <c>or rT a b; not rD rT</c> into IC10's native single-line <c>nor rD a b</c>.</summary>
	public static bool SynthesiseNor(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		if (insns.Count < 2) return false;

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		bool changed = false;

		for (int i = 0; i + 1 < insns.Count; i++) {
			Ic10Instruction orInsn = insns[i];
			Ic10Instruction notInsn = insns[i + 1];
			if (orInsn.IsLabel || orInsn.Keep || notInsn.IsLabel || notInsn.Keep) continue;
			if (orInsn.Opcode != "or" || orInsn.Args.Count != 3 || !orInsn.Args[0].IsRegister0To15) continue;
			if (notInsn.Opcode != "not" || notInsn.Args.Count != 2 || !notInsn.Args[0].IsRegister0To15 || !notInsn.Args[1].IsRegister0To15) continue;

			int rT = orInsn.Args[0].RegisterIndex;
			int rD = notInsn.Args[0].RegisterIndex;
			if (notInsn.Args[1].RegisterIndex != rT) continue;
			if (rT != rD && (liveness.LiveOut[i + 1] & (1u << rT)) != 0u) continue;

			insns[i] = new Ic10Instruction {
				Opcode = "nor",
				Args = new List<Ic10Operand> { notInsn.Args[0].Clone(), orInsn.Args[1].Clone(), orInsn.Args[2].Clone() },
				Origin = orInsn.Origin
			};
			insns.RemoveAt(i + 1);
			changed = true;
			liveness = Ic10Cfg.ComputeLiveness(program);
		}

		return changed;
	}

	/// <summary>Tail-call optimisation: collapses <c>jal target; j ra</c> into <c>j target</c>.</summary>
	public static bool OptimiseTailCalls(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		bool changed = false;

		for (int i = 0; i + 1 < insns.Count; i++) {
			Ic10Instruction call = insns[i];
			Ic10Instruction ret = insns[i + 1];
			if (call.IsLabel || call.Keep || ret.IsLabel || ret.Keep) continue;
			if (call.Opcode != "jal" || call.Args.Count != 1 || call.Args[0].Kind != Ic10OperandKind.LabelRef) continue;
			if (ret.Opcode != "j" || ret.Args.Count != 1 || ret.Args[0].Kind != Ic10OperandKind.Register || ret.Args[0].RegisterIndex != Ic10Isa.RegRa) continue;

			call.Opcode = "j";
			insns.RemoveAt(i + 1);
			changed = true;
		}

		return changed;
	}

	/// <summary>
	/// Deletes an earlier <c>s dev prop A</c> within the same basic block when a later <c>s dev prop B</c>
	/// overwrites the exact same device and property before any read, barrier, branch, or <c>yield</c>.
	/// </summary>
	public static bool EliminateDeadDeviceWrites(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		if (insns.Count < 2) return false;

		Dictionary<string, int> pendingWrites = new(StringComparer.Ordinal);
		HashSet<int> toDelete = new();

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel || Ic10Isa.IsBranchOrJump(insn.Opcode) || insn.Opcode == "yield" || insn.Opcode == "sleep" || insn.Opcode == "hcf") {
				pendingWrites.Clear();
				continue;
			}

			// Any batch or indirect device read/write conservatively flushes pending writes.
			if (insn.Opcode == "lb" || insn.Opcode == "lbs" || insn.Opcode == "lbn" || insn.Opcode == "lbns"
				|| insn.Opcode == "ld" || insn.Opcode == "sd" || insn.Opcode == "sb" || insn.Opcode == "sbn"
				|| insn.Opcode == "sbs" || insn.Opcode == "get" || insn.Opcode == "getd" || insn.Opcode == "put" || insn.Opcode == "putd") {
				pendingWrites.Clear();
				continue;
			}

			if (insn.Opcode == "l" || insn.Opcode == "ls" || insn.Opcode == "lr") {
				// Invalidate pending writes for this specific device.
				if (insn.Args.Count >= 2) {
					RemoveDeviceFromPending(pendingWrites, insn.Args[1].Text + insn.Args[1].Suffix);
				}
				continue;
			}

			if (insn.Opcode == "s" && insn.Args.Count == 3 && insn.Args[0].Kind == Ic10OperandKind.Device && !insn.Keep) {
				string devKey = insn.Args[0].Text + insn.Args[0].Suffix;
				string fullKey = devKey + "\t" + insn.Args[1].Text;
				if (pendingWrites.TryGetValue(fullKey, out int prevIdx)) {
					toDelete.Add(prevIdx);
				}
				pendingWrites[fullKey] = i;
			}
		}

		if (toDelete.Count == 0) return false;

		List<Ic10Instruction> kept = new(insns.Count - toDelete.Count);
		for (int i = 0; i < insns.Count; i++) {
			if (!toDelete.Contains(i)) kept.Add(insns[i]);
		}
		program.Instructions = kept;
		return true;
	}

	/// <summary>
	/// Converts arithmetic diamonds (<c>beqz/bnez c else; op rD rD A; j end; else: op rD rD B; end:</c>)
	/// into branchless <c>select rS c A B; op rD rD rS</c> when a spare register <c>rS</c> is dead across the diamond.
	/// </summary>
	public static bool ConvertArithmeticDiamonds(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		if (insns.Count < 6) return false;

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		Dictionary<string, int> refCounts = Ic10Cfg.CountLabelReferences(insns);
		bool changed = false;

		for (int i = 0; i + 5 < insns.Count; i++) {
			Ic10Instruction br = insns[i];
			Ic10Instruction armA = insns[i + 1];
			Ic10Instruction jmpEnd = insns[i + 2];
			Ic10Instruction elseLbl = insns[i + 3];
			Ic10Instruction armB = insns[i + 4];

			if (br.IsLabel || br.Keep || armA.IsLabel || armA.Keep || jmpEnd.IsLabel || jmpEnd.Keep) continue;
			if (!elseLbl.IsLabel || elseLbl.Keep || armB.IsLabel || armB.Keep) continue;

			bool isBeqz = br.Opcode == "beqz";
			bool isBnez = br.Opcode == "bnez";
			if (!isBeqz && !isBnez) continue;
			if (br.Args.Count != 2 || br.Args[1].Kind != Ic10OperandKind.LabelRef) continue;
			if (!string.Equals(br.Args[1].Text, elseLbl.LabelName, StringComparison.Ordinal)) continue;
			if (!refCounts.TryGetValue(elseLbl.LabelName, out int elseRefs) || elseRefs != 1) continue;

			if (!ArithmeticDiamondOps.Contains(armA.Opcode) || armA.Opcode != armB.Opcode) continue;
			if (armA.Args.Count != 3 || armB.Args.Count != 3) continue;
			if (!armA.Args[0].IsRegister0To15 || !armB.Args[0].IsRegister0To15) continue;

			int rD = armA.Args[0].RegisterIndex;
			if (armB.Args[0].RegisterIndex != rD) continue;
			if (!armA.Args[1].IsRegister0To15 || armA.Args[1].RegisterIndex != rD) continue;
			if (!armB.Args[1].IsRegister0To15 || armB.Args[1].RegisterIndex != rD) continue;
			if (!IsScalar(br.Args[0]) || !IsScalar(armA.Args[2]) || !IsScalar(armB.Args[2])) continue;

			if (jmpEnd.Opcode != "j" || jmpEnd.Args.Count != 1 || jmpEnd.Args[0].Kind != Ic10OperandKind.LabelRef) continue;
			string endName = jmpEnd.Args[0].Text;
			bool hasEnd = false;
			for (int k = i + 5; k < insns.Count && insns[k].IsLabel; k++) {
				if (string.Equals(insns[k].LabelName, endName, StringComparison.Ordinal)) {
					hasEnd = true;
					break;
				}
			}
			if (!hasEnd) continue;

			// Find a spare register rS dead across the entire diamond (and not rD or any operand).
			uint busy = liveness.LiveIn[i] | liveness.LiveOut[i + 4] | (1u << rD)
				| armA.GetReadMask() | armB.GetReadMask() | br.GetReadMask();
			int scratchReg = -1;
			for (int r = 0; r < 16; r++) {
				if ((busy & (1u << r)) == 0u) {
					scratchReg = r;
					break;
				}
			}
			if (scratchReg < 0) continue;

			Ic10Operand valNonZero = isBeqz ? armA.Args[2].Clone() : armB.Args[2].Clone();
			Ic10Operand valZero = isBeqz ? armB.Args[2].Clone() : armA.Args[2].Clone();

			Ic10Instruction sel = new() {
				Opcode = "select",
				Args = new List<Ic10Operand> { Ic10Operand.FromRegister(scratchReg), br.Args[0].Clone(), valNonZero, valZero },
				Origin = br.Origin
			};
			Ic10Instruction opInsn = new() {
				Opcode = armA.Opcode,
				Args = new List<Ic10Operand> { Ic10Operand.FromRegister(rD), Ic10Operand.FromRegister(rD), Ic10Operand.FromRegister(scratchReg) },
				Origin = armA.Origin
			};

			insns[i] = sel;
			insns[i + 1] = opInsn;
			insns.RemoveRange(i + 2, 3);
			changed = true;
			liveness = Ic10Cfg.ComputeLiveness(program);
			refCounts = Ic10Cfg.CountLabelReferences(insns);
		}

		return changed;
	}

	/// <summary>Rewrites exact binary power-of-two divisions into strictly shorter multiplications (e.g. <c>div x .5</c> -&gt; <c>mul x 2</c>).</summary>
	public static bool ReduceStrength(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		bool changed = false;

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel || insn.Keep || insn.Opcode != "div" || insn.Args.Count != 3 || !insn.Args[2].IsNumber) continue;

			double d = insn.Args[2].NumberValue;
			if (d == 0.0 || double.IsNaN(d) || double.IsInfinity(d)) continue;

			// Exact binary reciprocals for negative powers of two (0.5 -> 2, 0.25 -> 4, 0.125 -> 8, 0.0625 -> 16, etc.).
			double inv = 1.0 / d;
			if (IsExactPowerOfTwo(Math.Abs(inv)) && 1.0 / inv == d) {
				string oldTok = Ic10CodeGen.FormatShortestNumber(d, insn.Args[2].Text);
				string newTok = Ic10CodeGen.FormatShortestNumber(inv);
				if (newTok.Length < oldTok.Length) {
					insn.Opcode = "mul";
					insn.Args[2] = Ic10Operand.FromNumber(inv, newTok);
					changed = true;
				}
			}
		}

		return changed;
	}

	/// <summary>Returns <c>true</c> if <paramref name="v"/> is a positive exact power of two.</summary>
	private static bool IsExactPowerOfTwo(double v) {
		if (v < 2.0 || v > 1048576.0 || Math.Truncate(v) != v) return false;
		long lv = (long)v;
		return (lv & (lv - 1)) == 0;
	}

	/// <summary>Splits two commutative operands into one non-constant value and one numeric literal.</summary>
	private static bool TrySplitValueAndConst(Ic10Operand a, Ic10Operand b, out Ic10Operand val, out double c) {
		if (b.IsNumber && !a.IsNumber) { val = a; c = b.NumberValue; return true; }
		if (a.IsNumber && !b.IsNumber) { val = b; c = a.NumberValue; return true; }
		val = null;
		c = 0.0;
		return false;
	}

	/// <summary>Splits two operands into register <paramref name="regIndex"/> and a numeric literal.</summary>
	private static bool TrySplitRegAndConst(Ic10Operand a, Ic10Operand b, int regIndex, out double c) {
		if (a.IsRegister0To15 && a.RegisterIndex == regIndex && b.IsNumber) { c = b.NumberValue; return true; }
		if (b.IsRegister0To15 && b.RegisterIndex == regIndex && a.IsNumber) { c = a.NumberValue; return true; }
		c = 0.0;
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="a"/> and <paramref name="b"/> match registers <paramref name="reg1"/> and <paramref name="reg2"/> in either order.</summary>
	private static bool OperandsMatchPair(Ic10Operand a, Ic10Operand b, int reg1, int reg2) {
		if (!a.IsRegister0To15 || !b.IsRegister0To15) return false;
		return (a.RegisterIndex == reg1 && b.RegisterIndex == reg2) || (a.RegisterIndex == reg2 && b.RegisterIndex == reg1);
	}

	/// <summary>Returns <c>true</c> if <paramref name="a"/> and <paramref name="b"/> match <paramref name="reg"/> and <paramref name="expected"/> in either order.</summary>
	private static bool OperandsMatchRegAndOp(Ic10Operand a, Ic10Operand b, int reg, Ic10Operand expected) {
		if (a.IsRegister0To15 && a.RegisterIndex == reg && b.ValueEquals(expected)) return true;
		if (b.IsRegister0To15 && b.RegisterIndex == reg && a.ValueEquals(expected)) return true;
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="op"/> references register <paramref name="regIndex"/>.</summary>
	private static bool OperandUsesReg(Ic10Operand op, int regIndex) =>
		op.IsRegister0To15 && op.RegisterIndex == regIndex;

	/// <summary>Returns <c>true</c> if <paramref name="op"/> is a numeric literal or register operand.</summary>
	private static bool IsScalar(Ic10Operand op) => op.IsNumber || op.Kind == Ic10OperandKind.Register;

	/// <summary>Removes any tracked pending device writes matching <paramref name="devPrefix"/>.</summary>
	private static void RemoveDeviceFromPending(Dictionary<string, int> pending, string devPrefix) {
		string prefix = devPrefix + "\t";
		List<string> stale = null;
		foreach (string key in pending.Keys) {
			if (key.StartsWith(prefix, StringComparison.Ordinal)) {
				stale ??= new List<string>();
				stale.Add(key);
			}
		}
		if (stale != null) {
			for (int i = 0; i < stale.Count; i++) pending.Remove(stale[i]);
		}
	}
}
