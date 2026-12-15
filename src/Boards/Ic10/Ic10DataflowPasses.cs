// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Dataflow optimisation passes on <see cref="Ic10Program"/>: local constant/copy propagation,
/// compile-time constant folding, algebraic simplification, constant branch folding, and
/// liveness-driven dead-store elimination.
/// </summary>
internal static class Ic10DataflowPasses {
	/// <summary>Runs all dataflow passes once; returns <c>true</c> if the program changed.</summary>
	public static bool Run(Ic10Program program) {
		bool changed = false;
		changed |= PropagateAndFoldBlocks(program);
		changed |= EliminateDeadStores(program);
		return changed;
	}

	/// <summary>
	/// Performs intra-block constant propagation, copy propagation, constant folding, algebraic
	/// identities, and constant branch folding.
	/// </summary>
	private static bool PropagateAndFoldBlocks(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		bool changed = false;

		Dictionary<int, double> knownConst = new();
		Dictionary<int, int> knownCopy = new(); // reg -> source reg

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel) {
				knownConst.Clear();
				knownCopy.Clear();
				continue;
			}

			// Substitute known constants or register copies into read operands (safe when no indirect regs or dynamic jumps).
			if (!program.HasIndirectRegisters && !program.HasDynamicJumps && !insn.Keep) {
				int startArg = Ic10Isa.WritesFirstArg(insn.Opcode) ? 1 : 0;
				bool isJumpTargetLast = Ic10Isa.IsBranchOrJump(insn.Opcode);
				for (int a = startArg; a < insn.Args.Count; a++) {
					if (isJumpTargetLast && a == insn.Args.Count - 1) continue;
					Ic10Operand arg = insn.Args[a];
					if (!arg.IsRegister0To15) continue;

					if (knownConst.TryGetValue(arg.RegisterIndex, out double cVal) && !double.IsNaN(cVal) && !double.IsInfinity(cVal)) {
						insn.Args[a] = Ic10Operand.FromNumber(cVal);
						changed = true;
					} else if (knownCopy.TryGetValue(arg.RegisterIndex, out int srcReg)) {
						insn.Args[a] = Ic10Operand.FromRegister(srcReg);
						changed = true;
					}
				}
			}

			// Try constant folding and algebraic identities on pure instructions.
			if (!insn.Keep && Ic10Isa.IsPure(insn.Opcode) && insn.Args.Count >= 2 && insn.Args[0].IsRegister0To15) {
				if (TryFoldPureInstruction(insn, out double folded)) {
					Ic10Operand dst = insn.Args[0];
					insn.Opcode = "move";
					insn.Args = new List<Ic10Operand> { dst, Ic10Operand.FromNumber(folded) };
					changed = true;
				} else if (TrySimplifyAlgebraic(insn)) {
					changed = true;
				}

				// Delete self-moves (`move r0 r0`) immediately when line indices are not pinned by dynamic/numeric jumps.
				if (!program.HasDynamicJumps
					&& insn.Opcode == "move" && insn.Args.Count == 2
					&& insn.Args[0].Kind == Ic10OperandKind.Register
					&& insn.Args[1].Kind == Ic10OperandKind.Register
					&& insn.Args[0].RegisterIndex == insn.Args[1].RegisterIndex) {
					insns.RemoveAt(i--);
					changed = true;
					continue;
				}
			}

			// Try folding conditional branches with constant predicates.
			if (!insn.Keep && Ic10Isa.IsConditionalBranch(insn.Opcode) && !Ic10Isa.IsCall(insn.Opcode)) {
				if (TryEvaluateConstantBranch(insn, out bool alwaysTaken)) {
					if (alwaysTaken) {
						Ic10Operand target = insn.Args[insn.Args.Count - 1];
						insn.Opcode = Ic10Isa.IsRelativeJump(insn.Opcode) ? "jr" : "j";
						insn.Args = new List<Ic10Operand> { target };
						changed = true;
						knownConst.Clear();
						knownCopy.Clear();
						continue;
					} else if (!program.HasDynamicJumps) {
						insns.RemoveAt(i--);
						changed = true;
						knownConst.Clear();
						knownCopy.Clear();
						continue;
					}
				}
			}

			// Update dataflow state for written registers or control-flow barriers.
			if (Ic10Isa.IsTerminator(insn.Opcode) || Ic10Isa.IsCall(insn.Opcode) || insn.Opcode == "yield" || insn.Opcode == "sleep") {
				knownConst.Clear();
				knownCopy.Clear();
				continue;
			}

			uint written = insn.GetWriteMask();
			if (written != 0u) {
				InvalidateWritten(written, knownConst, knownCopy);
				if (insn.Opcode == "move" && insn.Args.Count == 2 && insn.Args[0].IsRegister0To15) {
					int dstReg = insn.Args[0].RegisterIndex;
					if (insn.Args[1].IsNumber) {
						knownConst[dstReg] = insn.Args[1].NumberValue;
					} else if (insn.Args[1].IsRegister0To15 && insn.Args[1].RegisterIndex != dstReg) {
						knownCopy[dstReg] = insn.Args[1].RegisterIndex;
					}
				}
			}
		}

		return changed;
	}

	/// <summary>Clears constant and copy facts for any register written in <paramref name="writeMask"/>.</summary>
	private static void InvalidateWritten(uint writeMask, Dictionary<int, double> knownConst, Dictionary<int, int> knownCopy) {
		for (int r = 0; r < 16; r++) {
			if ((writeMask & (1u << r)) == 0u) continue;
			knownConst.Remove(r);
			knownCopy.Remove(r);

			List<int> stale = null;
			foreach (var kvp in knownCopy) {
				if (kvp.Value == r) {
					stale ??= new List<int>();
					stale.Add(kvp.Key);
				}
			}
			if (stale != null) {
				for (int s = 0; s < stale.Count; s++) knownCopy.Remove(stale[s]);
			}
		}
	}

	/// <summary>Evaluates a pure instruction with all-constant inputs at compile time.</summary>
	private static bool TryFoldPureInstruction(Ic10Instruction insn, out double result) {
		result = 0.0;
		List<Ic10Operand> args = insn.Args;

		if (args.Count == 2 && args[1].IsNumber) {
			return Ic10Isa.TryEvalUnary(insn.Opcode, args[1].NumberValue, out result);
		}
		if (args.Count == 3 && args[1].IsNumber && args[2].IsNumber) {
			return Ic10Isa.TryEvalBinary(insn.Opcode, args[1].NumberValue, args[2].NumberValue, out result);
		}
		if (args.Count == 4 && args[1].IsNumber && args[2].IsNumber && args[3].IsNumber) {
			return Ic10Isa.TryEvalTernary(insn.Opcode, args[1].NumberValue, args[2].NumberValue, args[3].NumberValue, out result);
		}

		return false;
	}

	/// <summary>Applies exact algebraic identities (e.g. <c>add r x 0</c>, <c>mul r x 1</c>) in place.</summary>
	private static bool TrySimplifyAlgebraic(Ic10Instruction insn) {
		string op = insn.Opcode;
		List<Ic10Operand> args = insn.Args;

		if (args.Count == 3) {
			Ic10Operand dst = args[0];
			Ic10Operand a = args[1];
			Ic10Operand b = args[2];

			// Note: `or` and `xor` with 0 truncate fractional doubles to 54-bit integers in Stationeers IC10,
			// so they must not be rewritten to `move`.
			if (op == "add" && b.IsNumber && b.NumberValue == 0.0) {
				insn.Opcode = "move";
				insn.Args = new List<Ic10Operand> { dst, a };
				return true;
			}
			if (op == "add" && a.IsNumber && a.NumberValue == 0.0) {
				insn.Opcode = "move";
				insn.Args = new List<Ic10Operand> { dst, b };
				return true;
			}
			if (op == "sub" && b.IsNumber && b.NumberValue == 0.0) {
				insn.Opcode = "move";
				insn.Args = new List<Ic10Operand> { dst, a };
				return true;
			}
			if (op == "mul" && b.IsNumber && b.NumberValue == 1.0) {
				insn.Opcode = "move";
				insn.Args = new List<Ic10Operand> { dst, a };
				return true;
			}
			if (op == "mul" && a.IsNumber && a.NumberValue == 1.0) {
				insn.Opcode = "move";
				insn.Args = new List<Ic10Operand> { dst, b };
				return true;
			}
			if (op == "div" && b.IsNumber && b.NumberValue == 1.0) {
				insn.Opcode = "move";
				insn.Args = new List<Ic10Operand> { dst, a };
				return true;
			}
		}

		if (op == "select" && args.Count == 4 && args[1].IsNumber) {
			bool takeFirst = args[1].NumberValue != 0.0;
			insn.Opcode = "move";
			insn.Args = new List<Ic10Operand> { args[0], takeFirst ? args[2] : args[3] };
			return true;
		}

		return false;
	}

	/// <summary>Evaluates a conditional branch whose compared operands are compile-time constants.</summary>
	private static bool TryEvaluateConstantBranch(Ic10Instruction insn, out bool taken) {
		taken = false;
		string op = Ic10Isa.RelativeToAbsolute(insn.Opcode);
		List<Ic10Operand> args = insn.Args;

		if (args.Count == 2 && args[0].IsNumber) {
			double a = args[0].NumberValue;
			switch (op) {
				case "beqz": taken = a == 0.0; return true;
				case "bnez": taken = a != 0.0; return true;
				case "bltz": taken = a < 0.0; return true;
				case "bgtz": taken = a > 0.0; return true;
				case "blez": taken = a <= 0.0; return true;
				case "bgez": taken = a >= 0.0; return true;
				case "bnan": taken = double.IsNaN(a); return true;
				default: return false;
			}
		}

		if (args.Count == 3 && args[0].IsNumber && args[1].IsNumber) {
			double a = args[0].NumberValue;
			double b = args[1].NumberValue;
			switch (op) {
				case "beq": taken = a == b; return true;
				case "bne": taken = a != b; return true;
				case "blt": taken = a < b; return true;
				case "bgt": taken = a > b; return true;
				case "ble": taken = a <= b; return true;
				case "bge": taken = a >= b; return true;
				default: return false;
			}
		}

		return false;
	}

	/// <summary>
	/// Deletes any pure instruction whose destination register is not live in <c>LiveOut</c>.
	/// Guarded against indirect register addressing (<c>rr*</c>).
	/// </summary>
	private static bool EliminateDeadStores(Ic10Program program) {
		if (program.HasIndirectRegisters || program.HasDynamicJumps || program.Instructions.Count == 0) {
			return false;
		}

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		List<Ic10Instruction> insns = program.Instructions;
		bool removedAny = false;
		List<Ic10Instruction> kept = new(insns.Count);

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (!insn.IsLabel
				&& !insn.Keep
				&& Ic10Isa.IsPure(insn.Opcode)
				&& insn.Args.Count > 0
				&& insn.Args[0].IsRegister0To15) {
				uint dstBit = 1u << insn.Args[0].RegisterIndex;
				if ((liveness.LiveOut[i] & dstBit) == 0u) {
					removedAny = true;
					continue;
				}
			}
			kept.Add(insn);
		}

		if (removedAny) {
			program.Instructions = kept;
		}
		return removedAny;
	}
}
