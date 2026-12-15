// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// High-level CFG transformations for <see cref="Ic10Program"/>:
/// loop rotation (while-to-do-while inversion), bounded constant-trip loop unrolling,
/// leaf subroutine specialisation (partial evaluation), and bounds-safe <c>poke</c> switch-to-stack-LUT lowering.
/// </summary>
internal static class Ic10TransformPasses {
	private static int _labelCounter;

	/// <summary>Runs all high-level loop/call/switch transforms once. Returns <c>true</c> if IR changed.</summary>
	public static bool Run(Ic10Program program, int targetMaxLines = 128, int targetStackSize = 512) {
		if (program.HasDynamicJumps || program.HasIndirectRegisters || program.Instructions.Count == 0) {
			return false;
		}

		bool changed = false;
		changed |= RotateLoops(program);
		changed |= UnrollSmallCountedLoops(program, targetMaxLines);
		changed |= SpecialiseConstantCalls(program);
		changed |= LowerSwitchesToPokeLut(program, targetStackSize);
		return changed;
	}

	/// <summary>
	/// Rotates simple single-block while-loops (<c>loop: bCOND exit; body; j loop; exit:</c>) into
	/// guarded do-while loops (<c>bCOND exit; bodyLbl: body; bINVCOND bodyLbl; exit:</c>),
	/// removing the unconditional <c>j</c> inside the hot loop.
	/// </summary>
	public static bool RotateLoops(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> refCounts = Ic10Cfg.CountLabelReferences(insns);

		for (int i = 0; i + 3 < insns.Count; i++) {
			if (!insns[i].IsLabel || insns[i].Keep) continue;
			string loopLbl = insns[i].LabelName;
			if (!refCounts.TryGetValue(loopLbl, out int refs) || refs != 1) continue;

			Ic10Instruction headerBr = insns[i + 1];
			if (headerBr.IsLabel || headerBr.Keep || Ic10Isa.IsCall(headerBr.Opcode)) continue;
			if (!Ic10Isa.InvertedBranches.TryGetValue(headerBr.Opcode, out string invOp)) continue;

			Ic10Operand exitTarget = headerBr.GetBranchTargetOperand();
			if (exitTarget == null || exitTarget.Kind != Ic10OperandKind.LabelRef) continue;
			string exitLbl = exitTarget.Text;

			// Scan forward for matching `j loopLbl` with no intervening labels/branches/keep.
			int backJumpIdx = -1;
			for (int k = i + 2; k < insns.Count; k++) {
				Ic10Instruction cur = insns[k];
				if (cur.IsLabel || cur.Keep) break;
				if (cur.Opcode == "j" && cur.Args.Count == 1 && cur.Args[0].Kind == Ic10OperandKind.LabelRef
					&& string.Equals(cur.Args[0].Text, loopLbl, StringComparison.Ordinal)) {
					backJumpIdx = k;
					break;
				}
				if (Ic10Isa.IsBranchOrJump(cur.Opcode) || cur.Opcode == "hcf") break;
			}
			if (backJumpIdx < i + 3) continue; // Need at least 1 body instruction.

			// Verify exitLbl sits immediately after backJumpIdx.
			bool hasExit = false;
			for (int k = backJumpIdx + 1; k < insns.Count && insns[k].IsLabel; k++) {
				if (string.Equals(insns[k].LabelName, exitLbl, StringComparison.Ordinal)) {
					hasExit = true;
					break;
				}
			}
			if (!hasExit) continue;

			// Build rotated loop: headerBr (guard), bodyLbl:, body..., inverted branch back to bodyLbl.
			string bodyLbl = "__rot_" + (++_labelCounter).ToString(CultureInfo.InvariantCulture);
			Ic10Instruction guardBr = headerBr.Clone();
			Ic10Instruction latchBr = headerBr.Clone();
			latchBr.Opcode = Ic10Isa.RelativeToAbsolute(invOp);
			latchBr.Args[latchBr.Args.Count - 1] = Ic10Operand.FromLabel(bodyLbl);

			insns[i] = guardBr;
			insns[i + 1] = new Ic10Instruction { LabelName = bodyLbl, Origin = insns[i + 2].Origin };
			insns[backJumpIdx] = latchBr;
			return true;
		}

		return false;
	}

	/// <summary>
	/// Unrolls small constant-trip counted do-while loops (<c>move rI start; loop: body; add rI rI step; b* rI end loop</c>)
	/// when trip count is 1..6 and total unrolled instructions &lt;= 24, exposing the body to constant folding.
	/// </summary>
	public static bool UnrollSmallCountedLoops(Ic10Program program, int targetMaxLines = 128) {
		List<Ic10Instruction> insns = program.Instructions;
		int effectiveMaxLines = targetMaxLines > 0 ? targetMaxLines : 128;
		int currentRealLines = 0;
		for (int idx = 0; idx < insns.Count; idx++) {
			if (!insns[idx].IsLabel) currentRealLines++;
		}
		Dictionary<string, int> refCounts = Ic10Cfg.CountLabelReferences(insns);

		for (int i = 1; i + 3 < insns.Count; i++) {
			if (!insns[i].IsLabel || insns[i].Keep) continue;
			string loopLbl = insns[i].LabelName;
			if (!refCounts.TryGetValue(loopLbl, out int refs) || refs != 1) continue;

			Ic10Instruction init = insns[i - 1];
			if (init.IsLabel || init.Keep || init.Opcode != "move" || init.Args.Count != 2) continue;
			if (!init.Args[0].IsRegister0To15 || !init.Args[1].IsNumber) continue;

			int indReg = init.Args[0].RegisterIndex;
			double startVal = init.Args[1].NumberValue;
			if (double.IsNaN(startVal) || double.IsInfinity(startVal)) continue;

			// Find closing conditional branch to loopLbl.
			int latchIdx = -1;
			for (int k = i + 1; k < insns.Count && k <= i + 7; k++) {
				Ic10Instruction cur = insns[k];
				if (cur.IsLabel || cur.Keep) break;
				if (Ic10Isa.IsConditionalBranch(cur.Opcode) && !Ic10Isa.IsCall(cur.Opcode)) {
					Ic10Operand target = cur.GetBranchTargetOperand();
					if (target != null && target.Kind == Ic10OperandKind.LabelRef && string.Equals(target.Text, loopLbl, StringComparison.Ordinal)) {
						latchIdx = k;
					}
					break;
				}
				if (Ic10Isa.IsBranchOrJump(cur.Opcode) || cur.Opcode == "hcf") break;
			}
			if (latchIdx < i + 2) continue;

			// Check step instruction immediately before latchIdx: `add rI rI stepConst` or `sub rI rI stepConst`.
			Ic10Instruction stepInsn = insns[latchIdx - 1];
			if ((stepInsn.Opcode != "add" && stepInsn.Opcode != "sub") || stepInsn.Args.Count != 3) continue;
			if (!stepInsn.Args[0].IsRegister0To15 || stepInsn.Args[0].RegisterIndex != indReg) continue;
			if (!stepInsn.Args[1].IsRegister0To15 || stepInsn.Args[1].RegisterIndex != indReg) continue;
			if (!stepInsn.Args[2].IsNumber) continue;

			double step = stepInsn.Opcode == "add" ? stepInsn.Args[2].NumberValue : -stepInsn.Args[2].NumberValue;
			if (step == 0.0 || double.IsNaN(step) || double.IsInfinity(step)) continue;

			// Verify body (i+1 .. latchIdx-2) does not modify indReg.
			int bodyLen = (latchIdx - 1) - (i + 1);
			if (bodyLen <= 0 || bodyLen > 4) continue;
			bool bodyModifiesInd = false;
			for (int k = i + 1; k < latchIdx - 1; k++) {
				if ((insns[k].GetWriteMask() & (1u << indReg)) != 0u) {
					bodyModifiesInd = true;
					break;
				}
			}
			if (bodyModifiesInd) continue;

			// Verify latch branch compares indReg against a constant.
			Ic10Instruction latch = insns[latchIdx];
			if (latch.Args.Count != 3 || !latch.Args[0].IsRegister0To15 || latch.Args[0].RegisterIndex != indReg || !latch.Args[1].IsNumber) {
				continue;
			}
			double bound = latch.Args[1].NumberValue;
			if (!TryComputeExactTripCount(startVal, step, latch.Opcode, bound, out int tripCount)) continue;
			if (tripCount < 1 || tripCount > 6 || tripCount * (bodyLen + 1) > 24) continue;
			int addedLines = tripCount * (bodyLen + 1) - (bodyLen + 2);
			if (addedLines > 0 && currentRealLines + addedLines > effectiveMaxLines) continue;

			List<Ic10Instruction> unrolled = new(tripCount * (bodyLen + 1));
			for (int t = 0; t < tripCount; t++) {
				for (int k = i + 1; k <= latchIdx - 1; k++) {
					unrolled.Add(insns[k].Clone());
				}
			}

			insns.RemoveRange(i, latchIdx - i + 1);
			insns.InsertRange(i, unrolled);
			return true;
		}

		return false;
	}

	/// <summary>
	/// Partial evaluation: specialises a <c>jal sub</c> call site when preceded by constant register
	/// setup and folding the specialised copy produces &lt;= 2 instructions.
	/// </summary>
	public static bool SpecialiseConstantCalls(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> labelMap = Ic10Cfg.BuildLabelMap(program);

		for (int i = 1; i < insns.Count; i++) {
			Ic10Instruction call = insns[i];
			if (call.IsLabel || call.Keep || call.Opcode != "jal" || call.Args.Count != 1 || call.Args[0].Kind != Ic10OperandKind.LabelRef) {
				continue;
			}

			Ic10Instruction prev = insns[i - 1];
			if (prev.IsLabel || prev.Keep || prev.Opcode != "move" || prev.Args.Count != 2 || !prev.Args[0].IsRegister0To15 || !prev.Args[1].IsNumber) {
				continue;
			}

			string subName = call.Args[0].Text;
			if (!labelMap.TryGetValue(subName, out int subIdx)) continue;
			if (!TryExtractSimplePureLeaf(insns, subIdx, out List<Ic10Instruction> body)) continue;

			// Build a mini trial program with `prev` + `body` plus a sentinel keeping all written
			// registers live so dead-store elimination only removes dead temporaries, not outputs.
			Ic10Program trial = new();
			trial.Instructions.Add(prev.Clone());
			uint writtenMask = prev.GetWriteMask() & Ic10Isa.AllGeneralRegistersMask;
			for (int b = 0; b < body.Count; b++) {
				Ic10Instruction cloned = body[b].Clone();
				writtenMask |= cloned.GetWriteMask() & Ic10Isa.AllGeneralRegistersMask;
				trial.Instructions.Add(cloned);
			}
			List<Ic10Operand> sentinelArgs = new();
			for (int r = 0; r < 16; r++) {
				if ((writtenMask & (1u << r)) != 0u) {
					sentinelArgs.Add(Ic10Operand.FromRegister(r));
				}
			}
			Ic10Instruction sentinel = new() { Opcode = "__keep_live", Args = sentinelArgs, Keep = true };
			trial.Instructions.Add(sentinel);
			Ic10DataflowPasses.Run(trial);
			trial.Instructions.Remove(sentinel);

			// Only specialise if the entire call + setup collapses to <= 2 instructions (strict win or equal).
			if (trial.Instructions.Count > 0 && trial.Instructions.Count <= 2) {
				insns.RemoveRange(i - 1, 2);
				insns.InsertRange(i - 1, trial.Instructions);
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Lowers dense contiguous integer switch ladders (<c>base..base+K-1</c>, <c>K &gt;= 5</c>) in
	/// originally stack-free scripts into one-time startup <c>poke</c> lookup tables + bounds-guarded
	/// <c>get rD db rAddr</c>, respecting <paramref name="targetStackSize"/> and packing multiple LUTs consecutively.
	/// </summary>
	public static bool LowerSwitchesToPokeLut(Ic10Program program, int targetStackSize = 512) {
		List<Ic10Instruction> insns = program.Instructions;
		int effectiveStackSize = targetStackSize > 0 ? targetStackSize : 512;
		if (insns.Count < 15) return false;
		if (program.CompilerAllocatedStackSlots == 0 && UsesAnyStackOps(insns)) return false;

		int lutBase = program.CompilerAllocatedStackSlots;
		if (lutBase >= effectiveStackSize) return false;

		Dictionary<string, int> labelMap = Ic10Cfg.BuildLabelMap(program);
		Dictionary<string, int> refCounts = Ic10Cfg.CountLabelReferences(insns);

		for (int i = 0; i + 5 < insns.Count; i++) {
			if (!TryMatchAnyIntegerSwitchBranch(insns[i], out int firstCase, out int selReg, out _)) continue;

			List<(int CaseIdx, int BranchIdx, string ArmLbl, int ArmLblIdx, double ConstVal)> cases = new();
			int dstReg = -1;
			string endLbl = null;

			int cur = i;
			int expectedCase = firstCase;
			while (cur < insns.Count && TryMatchSwitchCaseBranch(insns[cur], expectedCase, out int sReg, out string armLbl) && sReg == selReg) {
				if (!refCounts.TryGetValue(armLbl, out int armRefs) || armRefs != 1) break;
				if (!labelMap.TryGetValue(armLbl, out int armIdx)) break;
				if (!TryMatchConstSwitchArm(insns, armIdx, out int dReg, out double cVal, out string eLbl)) break;
				if (dstReg < 0) dstReg = dReg;
				else if (dstReg != dReg) break;
				if (endLbl == null) endLbl = eLbl;
				else if (!string.Equals(endLbl, eLbl, StringComparison.Ordinal)) break;

				cases.Add((expectedCase, cur, armLbl, armIdx, cVal));
				cur++;
				expectedCase++;
			}

			int k = cases.Count;
			if (k < 5 || dstReg < 0 || string.IsNullOrEmpty(endLbl)) continue;
			if (lutBase + k > effectiveStackSize) continue;
			if (selReg == dstReg) continue; // Avoid clobbering selector before bounds check.

			// Find an unused general register for exact integer + NaN checking (`trunc rTmp rSel; bne rTmp rSel fallthrough`).
			uint usedMask = 0u;
			for (int u = 0; u < insns.Count; u++) {
				if (!insns[u].IsLabel) {
					usedMask |= insns[u].GetReadMask() | insns[u].GetWriteMask();
				}
			}
			int scratchReg = -1;
			for (int r = 0; r < 16; r++) {
				if (r != selReg && r != dstReg && (usedMask & (1u << r)) == 0u) {
					scratchReg = r;
					break;
				}
			}
			if (scratchReg < 0) continue;

			// Net savings check: removing k `beq` + 2*k arm lines = 3*k lines; adding k `poke` + 6..8 dispatch lines.
			// For k >= 5: 15 lines -> 11..13 lines (strict win with full NaN and non-integer parity).
			string fallthroughLbl = "__swdef_" + (++_labelCounter).ToString(CultureInfo.InvariantCulture);
			Ic10SourceLocation origin = insns[i].Origin;

			List<Ic10Instruction> dispatch = new() {
				new Ic10Instruction { Opcode = "trunc", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(scratchReg), Ic10Operand.FromRegister(selReg) }, Origin = origin },
				new Ic10Instruction { Opcode = "bne", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(scratchReg), Ic10Operand.FromRegister(selReg), Ic10Operand.FromLabel(fallthroughLbl) }, Origin = origin }
			};

			if (firstCase == 0 && lutBase == 0) {
				dispatch.Add(new Ic10Instruction { Opcode = "bltz", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(selReg), Ic10Operand.FromLabel(fallthroughLbl) }, Origin = origin });
				dispatch.Add(new Ic10Instruction { Opcode = "bge", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(selReg), Ic10Operand.FromNumber(k), Ic10Operand.FromLabel(fallthroughLbl) }, Origin = origin });
				dispatch.Add(new Ic10Instruction { Opcode = "get", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(dstReg), new Ic10Operand { Kind = Ic10OperandKind.Device, Text = "db" }, Ic10Operand.FromRegister(selReg) }, Origin = origin });
			} else {
				if (firstCase != 0) {
					dispatch.Add(new Ic10Instruction { Opcode = "sub", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(scratchReg), Ic10Operand.FromRegister(selReg), Ic10Operand.FromNumber(firstCase) }, Origin = origin });
				}
				dispatch.Add(new Ic10Instruction { Opcode = "bltz", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(scratchReg), Ic10Operand.FromLabel(fallthroughLbl) }, Origin = origin });
				dispatch.Add(new Ic10Instruction { Opcode = "bge", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(scratchReg), Ic10Operand.FromNumber(k), Ic10Operand.FromLabel(fallthroughLbl) }, Origin = origin });
				if (lutBase != 0) {
					dispatch.Add(new Ic10Instruction { Opcode = "add", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(scratchReg), Ic10Operand.FromRegister(scratchReg), Ic10Operand.FromNumber(lutBase) }, Origin = origin });
				}
				dispatch.Add(new Ic10Instruction { Opcode = "get", Args = new List<Ic10Operand> { Ic10Operand.FromRegister(dstReg), new Ic10Operand { Kind = Ic10OperandKind.Device, Text = "db" }, Ic10Operand.FromRegister(scratchReg) }, Origin = origin });
			}

			dispatch.Add(new Ic10Instruction { Opcode = "j", Args = new List<Ic10Operand> { Ic10Operand.FromLabel(endLbl) }, Origin = origin });
			dispatch.Add(new Ic10Instruction { LabelName = fallthroughLbl, Origin = origin });

			insns.RemoveRange(i, k);
			insns.InsertRange(i, dispatch);

			// Prepend one-time startup `poke addr val` instructions at index 0 (before any main: label!).
			List<Ic10Instruction> pokes = new(k);
			for (int c = 0; c < k; c++) {
				pokes.Add(new Ic10Instruction {
					Opcode = "poke",
					Args = new List<Ic10Operand> { Ic10Operand.FromNumber(lutBase + c), Ic10Operand.FromNumber(cases[c].ConstVal) },
					Origin = origin
				});
			}
			insns.InsertRange(0, pokes);
			program.CompilerAllocatedStackSlots = lutBase + k;
			return true; // Dead switch arms will be cleaned up immediately by PruneUnreachable.
		}

		return false;
	}

	/// <summary>Computes the exact constant iteration count of a counted loop, or returns <c>false</c> if non-constant/unbounded.</summary>
	private static bool TryComputeExactTripCount(double start, double step, string cmpOp, double bound, out int trips) {
		trips = 0;
		double cur = start;
		for (int iter = 1; iter <= 8; iter++) {
			cur += step;
			bool cont = cmpOp switch {
				"blt" => cur < bound,
				"ble" => cur <= bound,
				"bgt" => cur > bound,
				"bge" => cur >= bound,
				"bne" => cur != bound,
				_ => false
			};
			if (!cont) {
				trips = iter;
				return true;
			}
		}
		return false;
	}

	/// <summary>Extracts the body of a short pure leaf subroutine ending in <c>j ra</c> for loop/call specialisation.</summary>
	private static bool TryExtractSimplePureLeaf(List<Ic10Instruction> insns, int subIdx, out List<Ic10Instruction> body) {
		body = null;
		const uint raMask = 1u << Ic10Isa.RegRa;
		List<Ic10Instruction> list = new();

		for (int i = subIdx + 1; i < insns.Count && list.Count <= 8; i++) {
			Ic10Instruction cur = insns[i];
			if (cur.IsLabel || cur.Keep) return false;
			if (cur.Opcode == "j" && cur.Args.Count == 1 && cur.Args[0].Kind == Ic10OperandKind.Register && cur.Args[0].RegisterIndex == Ic10Isa.RegRa) {
				body = list;
				return list.Count > 0;
			}
			if (!Ic10Isa.IsPure(cur.Opcode)) return false;
			if ((cur.GetReadMask() & raMask) != 0u || (cur.GetWriteMask() & raMask) != 0u) return false;
			list.Add(cur);
		}
		return false;
	}

	/// <summary>Returns <c>true</c> if any instruction in the program touches the IC10 stack (<c>push</c>/<c>pop</c>/<c>peek</c>/<c>poke</c>/<c>get</c>/<c>put</c>/<c>sp</c>).</summary>
	private static bool UsesAnyStackOps(List<Ic10Instruction> insns) {
		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel) continue;
			string op = insn.Opcode;
			if (op == "push" || op == "pop" || op == "peek" || op == "poke"
				|| op == "get" || op == "put" || op == "getd" || op == "putd"
				|| op == "clr" || op == "clrd") {
				return true;
			}
			if ((insn.GetReadMask() & (1u << Ic10Isa.RegSp)) != 0u || (insn.GetWriteMask() & (1u << Ic10Isa.RegSp)) != 0u) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Matches a <c>beqz</c> or <c>beq</c> switch dispatch branch against any integer constant.</summary>
	private static bool TryMatchAnyIntegerSwitchBranch(Ic10Instruction insn, out int caseVal, out int selReg, out string armLbl) {
		caseVal = 0;
		selReg = -1;
		armLbl = null;
		if (insn.IsLabel || insn.Keep) return false;

		if (insn.Opcode == "beqz" && insn.Args.Count == 2
			&& insn.Args[0].IsRegister0To15 && insn.Args[1].Kind == Ic10OperandKind.LabelRef) {
			caseVal = 0;
			selReg = insn.Args[0].RegisterIndex;
			armLbl = insn.Args[1].Text;
			return true;
		}
		if (insn.Opcode == "beq" && insn.Args.Count == 3 && insn.Args[2].Kind == Ic10OperandKind.LabelRef) {
			if (insn.Args[0].IsRegister0To15 && insn.Args[1].IsNumber && TryGetSafeInt(insn.Args[1].NumberValue, out caseVal)) {
				selReg = insn.Args[0].RegisterIndex;
				armLbl = insn.Args[2].Text;
				return true;
			}
			if (insn.Args[1].IsRegister0To15 && insn.Args[0].IsNumber && TryGetSafeInt(insn.Args[0].NumberValue, out caseVal)) {
				selReg = insn.Args[1].RegisterIndex;
				armLbl = insn.Args[2].Text;
				return true;
			}
		}
		return false;
	}

	private static bool TryGetSafeInt(double val, out int intVal) {
		if (!double.IsNaN(val) && !double.IsInfinity(val) && Math.Truncate(val) == val && val >= -1000000.0 && val <= 1000000.0) {
			intVal = (int)val;
			return true;
		}
		intVal = 0;
		return false;
	}

	/// <summary>Matches a <c>beq rSel expectedCase armLbl</c> switch dispatch branch.</summary>
	private static bool TryMatchSwitchCaseBranch(Ic10Instruction insn, int expectedCase, out int selReg, out string armLbl) {
		selReg = -1;
		armLbl = null;
		if (insn.IsLabel || insn.Keep) return false;

		if (expectedCase == 0 && insn.Opcode == "beqz" && insn.Args.Count == 2
			&& insn.Args[0].IsRegister0To15 && insn.Args[1].Kind == Ic10OperandKind.LabelRef) {
			selReg = insn.Args[0].RegisterIndex;
			armLbl = insn.Args[1].Text;
			return true;
		}
		if (insn.Opcode == "beq" && insn.Args.Count == 3 && insn.Args[2].Kind == Ic10OperandKind.LabelRef) {
			if (insn.Args[0].IsRegister0To15 && insn.Args[1].IsNumber && insn.Args[1].NumberValue == expectedCase) {
				selReg = insn.Args[0].RegisterIndex;
				armLbl = insn.Args[2].Text;
				return true;
			}
			if (insn.Args[1].IsRegister0To15 && insn.Args[0].IsNumber && insn.Args[0].NumberValue == expectedCase) {
				selReg = insn.Args[1].RegisterIndex;
				armLbl = insn.Args[2].Text;
				return true;
			}
		}
		return false;
	}

	/// <summary>Matches a switch arm of the form <c>move rDst const; j endLbl</c>.</summary>
	private static bool TryMatchConstSwitchArm(List<Ic10Instruction> insns, int armLblIdx, out int dstReg, out double constVal, out string endLbl) {
		dstReg = -1;
		constVal = 0.0;
		endLbl = null;
		if (armLblIdx + 2 >= insns.Count) return false;

		Ic10Instruction mov = insns[armLblIdx + 1];
		Ic10Instruction next = insns[armLblIdx + 2];
		if (mov.IsLabel || mov.Keep) return false;
		if (mov.Opcode != "move" || mov.Args.Count != 2 || !mov.Args[0].IsRegister0To15 || !mov.Args[1].IsNumber) return false;

		if (!next.IsLabel && !next.Keep && next.Opcode == "j" && next.Args.Count == 1 && next.Args[0].Kind == Ic10OperandKind.LabelRef) {
			endLbl = next.Args[0].Text;
		} else if (next.IsLabel) {
			// Final arm may have had its fallthrough `j endLbl` eliminated by CFG passes.
			endLbl = next.LabelName;
		} else {
			return false;
		}

		dstReg = mov.Args[0].RegisterIndex;
		constVal = mov.Args[1].NumberValue;
		return !double.IsNaN(constVal) && !double.IsInfinity(constVal);
	}
}
