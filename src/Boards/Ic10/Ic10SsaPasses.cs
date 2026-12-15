// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// SSA-based optimisation passes over <see cref="Ic10SsaGraph"/>:
/// Wegman-Zadeck Sparse Conditional Constant Propagation (SCCP) combined with
/// interval / finite / known-bits abstract interpretation, dominator-tree Global Value Numbering (GVN),
/// and Loop-Invariant Code Motion (LICM).
/// </summary>
internal static class Ic10SsaPasses {
	/// <summary>Three-point SCCP abstract interpretation lattice state.</summary>
	internal enum LatticeState {
		Top,
		Known,
		Bottom
	}

	/// <summary>Abstract value fact combining constant, interval, finiteness, boolean, and known-bits domains.</summary>
	internal struct ValueFact : IEquatable<ValueFact> {
		public LatticeState State;
		public bool IsConst;
		public double ConstVal;
		public double Min;
		public double Max;
		public bool IsFinite;
		public bool IsBoolean;
		public ulong KnownZeros; // bits guaranteed 0 in 53-bit unsigned int representation
		public ulong KnownOnes;  // bits guaranteed 1 in 53-bit unsigned int representation

		public static ValueFact Top => new() { State = LatticeState.Top };
		public static ValueFact Bottom => new() { State = LatticeState.Bottom, Min = double.NegativeInfinity, Max = double.PositiveInfinity };

		/// <summary>Creates a constant lattice fact for <paramref name="v"/>.</summary>
		public static ValueFact FromConst(double v) {
			bool finite = !double.IsNaN(v) && !double.IsInfinity(v);
			ulong kz = 0UL;
			ulong ko = 0UL;
			if (finite && v >= 0.0 && v <= 9007199254740991.0 && Math.Truncate(v) == v) {
				ulong uv = (ulong)(long)v;
				ko = uv;
				kz = (~uv) & 0x1FFFFFFFFFFFFFUL;
			}
			return new ValueFact {
				State = LatticeState.Known,
				IsConst = true,
				ConstVal = v,
				Min = v,
				Max = v,
				IsFinite = finite,
				IsBoolean = v == 0.0 || v == 1.0,
				KnownZeros = kz,
				KnownOnes = ko
			};
		}

		/// <summary>Creates a bounded lattice fact for a boolean 0/1 result.</summary>
		public static ValueFact BooleanRange() => new() {
			State = LatticeState.Known,
			IsConst = false,
			Min = 0.0,
			Max = 1.0,
			IsFinite = true,
			IsBoolean = true,
			KnownZeros = (~1UL) & 0x1FFFFFFFFFFFFFUL,
			KnownOnes = 0UL
		};

		/// <summary>Creates a finite interval lattice fact spanning [<paramref name="min"/>, <paramref name="max"/>].</summary>
		public static ValueFact FiniteRange(double min, double max) => new() {
			State = LatticeState.Known,
			IsConst = false,
			Min = min,
			Max = max,
			IsFinite = !double.IsNaN(min) && !double.IsNaN(max) && !double.IsInfinity(min) && !double.IsInfinity(max),
			IsBoolean = false,
			KnownZeros = 0UL,
			KnownOnes = 0UL
		};

		/// <summary>Computes the lattice meet (join) of two value facts at a control-flow merge point.</summary>
		public static ValueFact Meet(ValueFact a, ValueFact b) {
			if (a.State == LatticeState.Top) return b;
			if (b.State == LatticeState.Top) return a;
			if (a.State == LatticeState.Bottom || b.State == LatticeState.Bottom) return Bottom;

			if (a.IsConst && b.IsConst && BitConverter.DoubleToInt64Bits(a.ConstVal) == BitConverter.DoubleToInt64Bits(b.ConstVal)) {
				return a;
			}

			bool finite = a.IsFinite && b.IsFinite;
			if (!finite) return Bottom;

			return new ValueFact {
				State = LatticeState.Known,
				IsConst = false,
				Min = Math.Min(a.Min, b.Min),
				Max = Math.Max(a.Max, b.Max),
				IsFinite = true,
				IsBoolean = a.IsBoolean && b.IsBoolean,
				KnownZeros = a.KnownZeros & b.KnownZeros,
				KnownOnes = a.KnownOnes & b.KnownOnes
			};
		}

		/// <summary>Returns <c>true</c> if two lattice facts have identical kind, constant, and bounds.</summary>
		public bool Equals(ValueFact other) =>
			State == other.State
			&& IsConst == other.IsConst
			&& BitConverter.DoubleToInt64Bits(ConstVal) == BitConverter.DoubleToInt64Bits(other.ConstVal)
			&& BitConverter.DoubleToInt64Bits(Min) == BitConverter.DoubleToInt64Bits(other.Min)
			&& BitConverter.DoubleToInt64Bits(Max) == BitConverter.DoubleToInt64Bits(other.Max)
			&& IsFinite == other.IsFinite
			&& IsBoolean == other.IsBoolean
			&& KnownZeros == other.KnownZeros
			&& KnownOnes == other.KnownOnes;
	}

	/// <summary>Runs SCCP + Interval/Known-Bits, Dominator-Tree GVN, and LICM. Returns <c>true</c> if IR changed.</summary>
	public static bool Run(Ic10Program program) {
		Ic10SsaGraph ssa = Ic10SsaGraph.Build(program);
		if (ssa == null) return false;

		bool changed = false;
		changed |= RunSccpAndAbstractInterpretation(program, ssa, out _);
		if (changed) {
			ssa = Ic10SsaGraph.Build(program);
			if (ssa == null) return true;
		}
		changed |= RunDominatorGvn(ssa);
		changed |= RunLicm(program, ssa);
		return changed;
	}

	/// <summary>Runs Wegman-Zadeck sparse conditional constant propagation with interval abstract interpretation.</summary>
	private static bool RunSccpAndAbstractInterpretation(Ic10Program program, Ic10SsaGraph ssa, out ValueFact[] facts) {
		int valCount = ssa.Values.Count;
		facts = new ValueFact[valCount];
		for (int i = 0; i < valCount; i++) {
			facts[i] = ssa.Values[i].IsOpaqueDef ? ValueFact.Bottom : ValueFact.Top;
		}

		bool[] execBlock = new bool[ssa.Blocks.Count];
		HashSet<(int From, int To)> execEdge = new();
		execBlock[0] = true;

		bool iterating = true;
		int guard = 0;
		while (iterating && guard++ < 48) {
			iterating = false;

			for (int b = 0; b < ssa.Blocks.Count; b++) {
				if (!execBlock[b]) continue;
				Ic10SsaGraph.BasicBlock blk = ssa.Blocks[b];

				// Evaluate phis across executable incoming edges.
				foreach (Ic10SsaGraph.PhiNode phi in blk.Phis.Values) {
					ValueFact merged = ValueFact.Top;
					foreach (KeyValuePair<int, int> inc in phi.Incoming) {
						if (!execEdge.Contains((inc.Key, b))) continue;
						merged = ValueFact.Meet(merged, facts[inc.Value]);
					}
					if (!merged.Equals(facts[phi.ResultSsaId])) {
						facts[phi.ResultSsaId] = merged;
						iterating = true;
					}
				}

				// Evaluate instructions in block.
				for (int i = 0; i < blk.Instructions.Count; i++) {
					Ic10Instruction insn = blk.Instructions[i];
					if (ssa.DefSsaId.TryGetValue((b, i), out int defId) && !ssa.Values[defId].IsOpaqueDef) {
						ValueFact evaluated = EvaluateInstructionFact(insn, b, i, ssa, facts);
						if (!evaluated.Equals(facts[defId])) {
							facts[defId] = evaluated;
							iterating = true;
						}
					}
				}

				// Mark executable outgoing edges (pruning provably impossible branch targets).
				if (blk.Successors.Count == 1) {
					if (MarkEdge(b, blk.Successors[0], execBlock, execEdge)) iterating = true;
				} else if (blk.Successors.Count == 2 && blk.Instructions.Count > 0) {
					Ic10Instruction term = blk.Instructions[blk.Instructions.Count - 1];
					int termIdx = blk.Instructions.Count - 1;
					int? branchDir = EvaluateBranchDirection(term, b, termIdx, ssa, facts);
					if (branchDir == 1) {
						if (MarkEdge(b, blk.Successors[0], execBlock, execEdge)) iterating = true;
					} else if (branchDir == 0) {
						if (MarkEdge(b, blk.Successors[1], execBlock, execEdge)) iterating = true;
					} else {
						if (MarkEdge(b, blk.Successors[0], execBlock, execEdge)) iterating = true;
						if (MarkEdge(b, blk.Successors[1], execBlock, execEdge)) iterating = true;
					}
				} else {
					for (int s = 0; s < blk.Successors.Count; s++) {
						if (MarkEdge(b, blk.Successors[s], execBlock, execEdge)) iterating = true;
					}
				}
			}
		}

		// Apply sound rewrites unlocked by the converged lattice.
		bool changed = false;
		HashSet<int> toDeleteProgIdx = new();

		for (int b = 0; b < ssa.Blocks.Count; b++) {
			if (!execBlock[b]) continue;
			Ic10SsaGraph.BasicBlock blk = ssa.Blocks[b];

			for (int i = 0; i < blk.Instructions.Count; i++) {
				Ic10Instruction insn = blk.Instructions[i];
				if (insn.Keep) continue;

				// 1. Replace read operands whose SSA value is a proven finite constant (never replace destination Args[0]).
				int startRead = Ic10Isa.WritesFirstArg(insn.Opcode) ? 1 : 0;
				bool isBranch = Ic10Isa.IsBranchOrJump(insn.Opcode);
				for (int a = startRead; a < insn.Args.Count; a++) {
					if (isBranch && a == insn.Args.Count - 1) continue;
					if (!insn.Args[a].IsRegister0To15) continue;
					if (ssa.UseSsaId.TryGetValue((b, i, a), out int useId)) {
						ValueFact f = facts[useId];
						if (f.State == LatticeState.Known && f.IsConst && f.IsFinite) {
							insn.Args[a] = Ic10Operand.FromNumber(f.ConstVal);
							changed = true;
						}
					}
				}

				// 2. Unlock `mul rD x 0` -> `move rD 0` when x is proven finite (not NaN/Inf).
				if (insn.Opcode == "mul" && insn.Args.Count == 3 && insn.Args[0].IsRegister0To15) {
					if (insn.Args[2].IsNumber && insn.Args[2].NumberValue == 0.0 && GetOperandFact(insn.Args[1], b, i, 1, ssa, facts).IsFinite) {
						insn.Opcode = "move";
						insn.Args = new List<Ic10Operand> { insn.Args[0], Ic10Operand.FromNumber(0.0) };
						changed = true;
						continue;
					}
					if (insn.Args[1].IsNumber && insn.Args[1].NumberValue == 0.0 && GetOperandFact(insn.Args[2], b, i, 2, ssa, facts).IsFinite) {
						insn.Opcode = "move";
						insn.Args = new List<Ic10Operand> { insn.Args[0], Ic10Operand.FromNumber(0.0) };
						changed = true;
						continue;
					}
				}

				// 3. Strip redundant `clamp rD x lo hi` when x is proven within [lo, hi].
				if (insn.Opcode == "clamp" && insn.Args.Count == 4 && insn.Args[2].IsNumber && insn.Args[3].IsNumber) {
					ValueFact xf = GetOperandFact(insn.Args[1], b, i, 1, ssa, facts);
					double lo = insn.Args[2].NumberValue;
					double hi = insn.Args[3].NumberValue;
					if (xf.State == LatticeState.Known && xf.IsFinite && xf.Min >= lo && xf.Max <= hi) {
						insn.Opcode = "move";
						insn.Args = new List<Ic10Operand> { insn.Args[0], insn.Args[1] };
						changed = true;
						continue;
					}
				}

				// 4. Known-bits simplification: `and rD x mask` -> `move rD x` when x already has 0s outside mask.
				if (insn.Opcode == "and" && insn.Args.Count == 3 && insn.Args[2].IsNumber) {
					double mv = insn.Args[2].NumberValue;
					if (mv >= 0.0 && mv <= 9007199254740991.0 && Math.Truncate(mv) == mv) {
						ulong mask = (ulong)(long)mv;
						ulong clearedByMask = (~mask) & 0x1FFFFFFFFFFFFFUL;
						ValueFact xf = GetOperandFact(insn.Args[1], b, i, 1, ssa, facts);
						if (xf.State == LatticeState.Known && xf.IsFinite && (xf.KnownZeros & clearedByMask) == clearedByMask) {
							insn.Opcode = "move";
							insn.Args = new List<Ic10Operand> { insn.Args[0], insn.Args[1] };
							changed = true;
							continue;
						}
					}
				}

				// 5. Fold provably always-taken / never-taken conditional branches from interval facts.
				if (Ic10Isa.IsConditionalBranch(insn.Opcode) && !Ic10Isa.IsCall(insn.Opcode)) {
					int? dir = EvaluateBranchDirection(insn, b, i, ssa, facts);
					if (dir == 1) {
						Ic10Operand target = insn.Args[insn.Args.Count - 1];
						insn.Opcode = "j";
						insn.Args = new List<Ic10Operand> { target };
						changed = true;
					} else if (dir == 0) {
						toDeleteProgIdx.Add(blk.ProgramIndices[i]);
						changed = true;
					}
				}
			}
		}

		if (toDeleteProgIdx.Count > 0) {
			List<Ic10Instruction> kept = new(program.Instructions.Count);
			for (int i = 0; i < program.Instructions.Count; i++) {
				if (!toDeleteProgIdx.Contains(i)) kept.Add(program.Instructions[i]);
			}
			program.Instructions = kept;
		}

		return changed;
	}

	/// <summary>Runs dominator-tree global value numbering to eliminate redundant pure computations.</summary>
	private static bool RunDominatorGvn(Ic10SsaGraph ssa) {
		bool changed = false;
		Dictionary<string, (int SsaId, int OrigReg)> exprTable = new(StringComparer.Ordinal);
		VisitGvnBlock(0, ssa, exprTable, ref changed);
		return changed;
	}

	/// <summary>Recursively visits <paramref name="blockId"/> in dominator-tree order with a scoped GVN table.</summary>
	private static void VisitGvnBlock(
		int blockId,
		Ic10SsaGraph ssa,
		Dictionary<string, (int SsaId, int OrigReg)> exprTable,
		ref bool changed) {

		Ic10SsaGraph.BasicBlock blk = ssa.Blocks[blockId];
		List<string> addedKeys = new();

		for (int i = 0; i < blk.Instructions.Count; i++) {
			Ic10Instruction insn = blk.Instructions[i];
			if (insn.Keep || !Ic10Isa.IsPure(insn.Opcode) || insn.Opcode == "move" || insn.Opcode == "ins") continue;
			if (insn.Args.Count < 2 || !insn.Args[0].IsRegister0To15) continue;
			if (!ssa.DefSsaId.TryGetValue((blockId, i), out int defSsaId)) continue;

			string key = BuildCanonicalGvnKey(insn, blockId, i, ssa);
			if (key == null) continue;

			if (exprTable.TryGetValue(key, out var existing)) {
				// Only reuse existing.OrigReg if it STILL holds existing.SsaId at this exact instruction.
				if (ssa.LiveRegSsaAtInsn.TryGetValue((blockId, i, existing.OrigReg), out int curSsaInReg)
					&& curSsaInReg == existing.SsaId) {
					insn.Opcode = "move";
					insn.Args = new List<Ic10Operand> { insn.Args[0], Ic10Operand.FromRegister(existing.OrigReg) };
					changed = true;
					continue;
				}
			} else {
				exprTable[key] = (defSsaId, insn.Args[0].RegisterIndex);
				addedKeys.Add(key);
			}
		}

		for (int c = 0; c < blk.DomChildren.Count; c++) {
			VisitGvnBlock(blk.DomChildren[c], ssa, exprTable, ref changed);
		}

		for (int k = 0; k < addedKeys.Count; k++) {
			exprTable.Remove(addedKeys[k]);
		}
	}

	/// <summary>Hoists pure loop-invariant instructions out of single-preheader natural loops when safe.</summary>
	private static bool RunLicm(Ic10Program program, Ic10SsaGraph ssa) {
		if (ssa.Loops.Count == 0) return false;

		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);

		for (int l = 0; l < ssa.Loops.Count; l++) {
			Ic10SsaGraph.NaturalLoop loop = ssa.Loops[l];
			if (loop.PreheaderId < 0) continue;

			Ic10SsaGraph.BasicBlock preheader = ssa.Blocks[loop.PreheaderId];
			if (preheader.ProgramIndices.Count == 0) continue;

			// Find all registers written anywhere inside the loop body.
			int[] writeCountInLoop = new int[16];
			foreach (int bId in loop.BodyBlocks) {
				Ic10SsaGraph.BasicBlock blk = ssa.Blocks[bId];
				for (int i = 0; i < blk.Instructions.Count; i++) {
					uint wm = blk.Instructions[i].GetWriteMask() & Ic10Isa.AllGeneralRegistersMask;
					for (int r = 0; r < 16; r++) {
						if ((wm & (1u << r)) != 0u) writeCountInLoop[r]++;
					}
					if (Ic10Isa.IsCall(blk.Instructions[i].Opcode)) {
						for (int r = 0; r < 16; r++) writeCountInLoop[r] += 2;
					}
				}
			}

			// Check header instructions (always executed on loop entry) for loop-invariant pure expressions.
			Ic10SsaGraph.BasicBlock header = ssa.Blocks[loop.HeaderId];
			for (int i = 0; i < header.Instructions.Count; i++) {
				Ic10Instruction insn = header.Instructions[i];
				if (insn.Keep || !Ic10Isa.IsPure(insn.Opcode) || insn.Opcode == "ins") continue;
				if (insn.Args.Count < 2 || !insn.Args[0].IsRegister0To15) continue;

				int dstReg = insn.Args[0].RegisterIndex;
				if (writeCountInLoop[dstReg] != 1) continue;

				// Ensure every read operand is either a constant or defined strictly outside the loop.
				bool invariant = true;
				for (int a = 1; a < insn.Args.Count; a++) {
					Ic10Operand op = insn.Args[a];
					if (op.IsNumber) continue;
					if (!op.IsRegister0To15) { invariant = false; break; }
					if (!ssa.UseSsaId.TryGetValue((loop.HeaderId, i, a), out int useId)) { invariant = false; break; }
					int defBlk = ssa.Values[useId].DefBlockId;
					if (defBlk >= 0 && loop.BodyBlocks.Contains(defBlk)) {
						invariant = false;
						break;
					}
				}
				if (!invariant) continue;

				// Ensure dstReg is not live at the end of preheader (so hoisting cannot clobber a pre-loop value).
				int preLastProgIdx = preheader.ProgramIndices[preheader.ProgramIndices.Count - 1];
				if ((liveness.LiveOut[preLastProgIdx] & (1u << dstReg)) != 0u) continue;

				// Hoist: insert right before preheader terminator (or after last non-terminator) and remove from header.
				int srcProgIdx = header.ProgramIndices[i];
				Ic10Instruction preLast = program.Instructions[preLastProgIdx];
				int insertProgIdx = Ic10Isa.IsTerminator(preLast.Opcode) ? preLastProgIdx : (preLastProgIdx + 1);
				if (insertProgIdx == srcProgIdx) continue;

				Ic10Instruction hoisted = insn.Clone();
				program.Instructions.RemoveAt(srcProgIdx);
				if (insertProgIdx > srcProgIdx) insertProgIdx--;
				program.Instructions.Insert(insertProgIdx, hoisted);
				return true; // Rebuild SSA cleanly on next iteration.
			}
		}

		return false;
	}

	/// <summary>Abstractly evaluates a single instruction's output lattice fact from its operand facts.</summary>
	private static ValueFact EvaluateInstructionFact(
		Ic10Instruction insn,
		int blockId,
		int insnIdx,
		Ic10SsaGraph ssa,
		ValueFact[] facts) {

		string op = insn.Opcode;
		if (op == "move" && insn.Args.Count == 2) {
			return GetOperandFact(insn.Args[1], blockId, insnIdx, 1, ssa, facts);
		}

		// Boolean comparison outputs are always {0, 1} and finite.
		if (op == "seq" || op == "sne" || op == "slt" || op == "sgt" || op == "sle" || op == "sge"
			|| op == "sap" || op == "sna" || op == "seqz" || op == "snez" || op == "sltz"
			|| op == "sgtz" || op == "slez" || op == "sgez" || op == "sapz" || op == "snaz"
			|| op == "snan" || op == "snanz") {
			if (insn.Args.Count == 2) {
				ValueFact a = GetOperandFact(insn.Args[1], blockId, insnIdx, 1, ssa, facts);
				if (a.State == LatticeState.Top) return ValueFact.Top;
				if (a.IsConst && Ic10Isa.TryEvalUnary(op, a.ConstVal, out double c)) return ValueFact.FromConst(c);
			} else if (insn.Args.Count == 3) {
				ValueFact a = GetOperandFact(insn.Args[1], blockId, insnIdx, 1, ssa, facts);
				ValueFact b = GetOperandFact(insn.Args[2], blockId, insnIdx, 2, ssa, facts);
				if (a.State == LatticeState.Top || b.State == LatticeState.Top) return ValueFact.Top;
				if (a.IsConst && b.IsConst && Ic10Isa.TryEvalBinary(op, a.ConstVal, b.ConstVal, out double c)) return ValueFact.FromConst(c);
			}
			return ValueFact.BooleanRange();
		}

		if (insn.Args.Count == 2) {
			ValueFact a = GetOperandFact(insn.Args[1], blockId, insnIdx, 1, ssa, facts);
			if (a.State == LatticeState.Top) return ValueFact.Top;
			if (a.IsConst && Ic10Isa.TryEvalUnary(op, a.ConstVal, out double c)) return ValueFact.FromConst(c);
			if (op == "abs" && a.IsFinite) {
				double maxAbs = Math.Max(Math.Abs(a.Min), Math.Abs(a.Max));
				double minAbs = (a.Min <= 0.0 && a.Max >= 0.0) ? 0.0 : Math.Min(Math.Abs(a.Min), Math.Abs(a.Max));
				return ValueFact.FiniteRange(minAbs, maxAbs);
			}
			if (op == "sqrt" && a.IsFinite && a.Min >= 0.0) {
				return ValueFact.FiniteRange(Math.Sqrt(a.Min), Math.Sqrt(a.Max));
			}
			if (op == "sgn" && a.IsFinite) {
				return ValueFact.FiniteRange(a.Min > 0 ? 1 : (a.Min < 0 ? -1 : 0), a.Max > 0 ? 1 : (a.Max < 0 ? -1 : 0));
			}
			return ValueFact.Bottom;
		}

		if (insn.Args.Count == 3) {
			ValueFact a = GetOperandFact(insn.Args[1], blockId, insnIdx, 1, ssa, facts);
			ValueFact b = GetOperandFact(insn.Args[2], blockId, insnIdx, 2, ssa, facts);
			if (a.State == LatticeState.Top || b.State == LatticeState.Top) return ValueFact.Top;
			if (a.IsConst && b.IsConst && Ic10Isa.TryEvalBinary(op, a.ConstVal, b.ConstVal, out double c)) return ValueFact.FromConst(c);

			if (a.IsFinite && b.IsFinite) {
				switch (op) {
					case "add": return ValueFact.FiniteRange(a.Min + b.Min, a.Max + b.Max);
					case "sub": return ValueFact.FiniteRange(a.Min - b.Max, a.Max - b.Min);
					case "min": return ValueFact.FiniteRange(Math.Min(a.Min, b.Min), Math.Min(a.Max, b.Max));
					case "max": return ValueFact.FiniteRange(Math.Max(a.Min, b.Min), Math.Max(a.Max, b.Max));
					case "mul": {
						double p1 = a.Min * b.Min, p2 = a.Min * b.Max, p3 = a.Max * b.Min, p4 = a.Max * b.Max;
						return ValueFact.FiniteRange(Math.Min(Math.Min(p1, p2), Math.Min(p3, p4)), Math.Max(Math.Max(p1, p2), Math.Max(p3, p4)));
					}
					case "and": {
						ulong kz = a.KnownZeros | b.KnownZeros;
						ulong ko = a.KnownOnes & b.KnownOnes;
						// Two's-complement 54-bit AND is non-negative only when at least one operand is non-negative.
						double minVal = (a.Min >= 0.0 || b.Min >= 0.0) ? 0.0 : -9007199254740992.0;
						return new ValueFact {
							State = LatticeState.Known,
							IsFinite = true,
							IsBoolean = a.IsBoolean || b.IsBoolean || (b.IsConst && b.ConstVal == 1.0),
							Min = minVal,
							Max = 9007199254740991.0,
							KnownZeros = kz,
							KnownOnes = ko
						};
					}
				}
			}
			return ValueFact.Bottom;
		}

		if (insn.Args.Count == 4) {
			ValueFact a = GetOperandFact(insn.Args[1], blockId, insnIdx, 1, ssa, facts);
			ValueFact b = GetOperandFact(insn.Args[2], blockId, insnIdx, 2, ssa, facts);
			ValueFact c = GetOperandFact(insn.Args[3], blockId, insnIdx, 3, ssa, facts);
			if (a.State == LatticeState.Top || b.State == LatticeState.Top || c.State == LatticeState.Top) return ValueFact.Top;

			if (op == "clamp" && b.IsConst && c.IsConst && b.IsFinite && c.IsFinite && b.ConstVal <= c.ConstVal) {
				if (a.IsConst && a.IsFinite) return ValueFact.FromConst(Math.Min(Math.Max(a.ConstVal, b.ConstVal), c.ConstVal));
				if (a.IsFinite) {
					double lo = Math.Min(Math.Max(a.Min, b.ConstVal), c.ConstVal);
					double hi = Math.Min(Math.Max(a.Max, b.ConstVal), c.ConstVal);
					return ValueFact.FiniteRange(lo, hi);
				}
			}
			if (op == "select") {
				if (a.IsConst) return a.ConstVal != 0.0 ? b : c;
				return ValueFact.Meet(b, c);
			}
			if (op == "ext" && c.IsConst && c.ConstVal >= 1.0 && c.ConstVal <= 53.0) {
				int width = (int)c.ConstVal;
				ulong maxVal = width == 53 ? 9007199254740991UL : ((1UL << width) - 1UL);
				return new ValueFact {
					State = LatticeState.Known,
					IsFinite = true,
					IsBoolean = width == 1,
					Min = 0.0,
					Max = maxVal,
					KnownZeros = (~maxVal) & 0x1FFFFFFFFFFFFFUL,
					KnownOnes = 0UL
				};
			}
		}

		return ValueFact.Bottom;
	}

	/// <summary>Determines if a conditional branch outcome is statically known (1 = taken, 0 = fallthrough, null = unknown).</summary>
	private static int? EvaluateBranchDirection(
		Ic10Instruction br,
		int blockId,
		int insnIdx,
		Ic10SsaGraph ssa,
		ValueFact[] facts) {

		string op = br.Opcode;
		if (br.Args.Count == 2) {
			ValueFact a = GetOperandFact(br.Args[0], blockId, insnIdx, 0, ssa, facts);
			if (a.State != LatticeState.Known || !a.IsFinite) return null;
			return op switch {
				"beqz" => a.IsConst ? (a.ConstVal == 0.0 ? 1 : 0) : (a.Min > 0.0 || a.Max < 0.0 ? 0 : (int?)null),
				"bnez" => a.IsConst ? (a.ConstVal != 0.0 ? 1 : 0) : (a.Min > 0.0 || a.Max < 0.0 ? 1 : (int?)null),
				"bltz" => a.Max < 0.0 ? 1 : (a.Min >= 0.0 ? 0 : (int?)null),
				"bgtz" => a.Min > 0.0 ? 1 : (a.Max <= 0.0 ? 0 : (int?)null),
				"blez" => a.Max <= 0.0 ? 1 : (a.Min > 0.0 ? 0 : (int?)null),
				"bgez" => a.Min >= 0.0 ? 1 : (a.Max < 0.0 ? 0 : (int?)null),
				"bnan" => 0, // Proven finite -> never NaN
				_ => null
			};
		}

		if (br.Args.Count == 3) {
			ValueFact a = GetOperandFact(br.Args[0], blockId, insnIdx, 0, ssa, facts);
			ValueFact b = GetOperandFact(br.Args[1], blockId, insnIdx, 1, ssa, facts);
			if (a.State != LatticeState.Known || b.State != LatticeState.Known || !a.IsFinite || !b.IsFinite) return null;
			return op switch {
				"beq" => (a.IsConst && b.IsConst) ? (a.ConstVal == b.ConstVal ? 1 : 0) : (a.Max < b.Min || a.Min > b.Max ? 0 : (int?)null),
				"bne" => (a.IsConst && b.IsConst) ? (a.ConstVal != b.ConstVal ? 1 : 0) : (a.Max < b.Min || a.Min > b.Max ? 1 : (int?)null),
				"blt" => a.Max < b.Min ? 1 : (a.Min >= b.Max ? 0 : (int?)null),
				"bgt" => a.Min > b.Max ? 1 : (a.Max <= b.Min ? 0 : (int?)null),
				"ble" => a.Max <= b.Min ? 1 : (a.Min > b.Max ? 0 : (int?)null),
				"bge" => a.Min >= b.Max ? 1 : (a.Max < b.Min ? 0 : (int?)null),
				_ => null
			};
		}

		return null;
	}

	/// <summary>Resolves the current lattice fact for an operand from either a literal or its SSA use value.</summary>
	private static ValueFact GetOperandFact(Ic10Operand op, int blockId, int insnIdx, int argIdx, Ic10SsaGraph ssa, ValueFact[] facts) {
		if (op.IsNumber) return ValueFact.FromConst(op.NumberValue);
		if (op.IsRegister0To15 && ssa.UseSsaId.TryGetValue((blockId, insnIdx, argIdx), out int id)) {
			return facts[id];
		}
		return ValueFact.Bottom;
	}

	/// <summary>Marks CFG edge (<paramref name="from"/> -> <paramref name="to"/>) executable and returns <c>true</c> if newly discovered.</summary>
	private static bool MarkEdge(int from, int to, bool[] execBlock, HashSet<(int, int)> execEdge) {
		bool added = execEdge.Add((from, to));
		if (!execBlock[to]) {
			execBlock[to] = true;
			added = true;
		}
		return added;
	}

	/// <summary>Builds a canonical GVN expression key (commuting operand order for symmetric opcodes).</summary>
	private static string BuildCanonicalGvnKey(Ic10Instruction insn, int blockId, int insnIdx, Ic10SsaGraph ssa) {
		bool commutative = insn.Opcode == "add" || insn.Opcode == "mul" || insn.Opcode == "min"
			|| insn.Opcode == "max" || insn.Opcode == "and" || insn.Opcode == "or"
			|| insn.Opcode == "xor" || insn.Opcode == "nor" || insn.Opcode == "seq" || insn.Opcode == "sne";

		List<string> argKeys = new(insn.Args.Count - 1);
		for (int a = 1; a < insn.Args.Count; a++) {
			Ic10Operand op = insn.Args[a];
			if (op.IsNumber) {
				argKeys.Add("N:" + BitConverter.DoubleToInt64Bits(op.NumberValue));
			} else if (op.IsRegister0To15 && ssa.UseSsaId.TryGetValue((blockId, insnIdx, a), out int id)) {
				argKeys.Add("V:" + id);
			} else {
				return null;
			}
		}

		if (commutative && argKeys.Count == 2 && string.CompareOrdinal(argKeys[0], argKeys[1]) > 0) {
			(argKeys[0], argKeys[1]) = (argKeys[1], argKeys[0]);
		}

		StringBuilder sb = new(insn.Opcode);
		for (int i = 0; i < argKeys.Count; i++) {
			sb.Append('|').Append(argKeys[i]);
		}
		return sb.ToString();
	}
}
