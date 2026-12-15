// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Control-flow graph, call-graph reachability (<c>#include</c> tree-shaking), and iterative
/// backward register liveness analysis for <see cref="Ic10Program"/>.
/// </summary>
internal static class Ic10Cfg {
	/// <summary>Per-instruction liveness bitmasks (bits 0..15 = r0..r15, 16 = sp, 17 = ra).</summary>
	internal sealed class LivenessInfo {
		public uint[] LiveIn { get; }
		public uint[] LiveOut { get; }
		public List<int>[] Successors { get; }

		public LivenessInfo(int count) {
			LiveIn = new uint[count];
			LiveOut = new uint[count];
			Successors = new List<int>[count];
			for (int i = 0; i < count; i++) {
				Successors[i] = new List<int>(2);
			}
		}
	}

	/// <summary>Maps every label name in <paramref name="program"/> to its instruction index.</summary>
	public static Dictionary<string, int> BuildLabelMap(Ic10Program program) {
		Dictionary<string, int> map = new(StringComparer.Ordinal);
		List<Ic10Instruction> insns = program.Instructions;
		for (int i = 0; i < insns.Count; i++) {
			if (insns[i].IsLabel && !map.ContainsKey(insns[i].LabelName)) {
				map[insns[i].LabelName] = i;
			}
		}
		return map;
	}

	/// <summary>
	/// Computes exact instruction-level CFG edges and backward register liveness bitmasks.
	/// </summary>
	public static LivenessInfo ComputeLiveness(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		int n = insns.Count;
		LivenessInfo info = new(n);
		if (n == 0) return info;

		Dictionary<string, int> labelMap = BuildLabelMap(program);

		// Collect all call-return sites (instruction index immediately after any jal / b*al).
		List<int> callReturnSites = new();
		for (int i = 0; i < n; i++) {
			if (!insns[i].IsLabel && Ic10Isa.IsCall(insns[i].Opcode) && i + 1 < n) {
				callReturnSites.Add(i + 1);
			}
		}

		// Build instruction-level successor edges (EOF halts execution per ProgrammableChip.Execute).
		for (int i = 0; i < n; i++) {
			Ic10Instruction insn = insns[i];
			List<int> succ = info.Successors[i];
			int nextIdx = i + 1;

			if (insn.IsLabel) {
				if (nextIdx < n) succ.Add(nextIdx);
				continue;
			}

			if (insn.Opcode == "hcf") {
				continue;
			}

			if (insn.Opcode == "j" && insn.Args.Count == 1 && insn.Args[0].Kind == Ic10OperandKind.Register && insn.Args[0].RegisterIndex == Ic10Isa.RegRa) {
				for (int c = 0; c < callReturnSites.Count; c++) {
					if (!succ.Contains(callReturnSites[c])) succ.Add(callReturnSites[c]);
				}
				continue;
			}

			Ic10Operand target = insn.GetBranchTargetOperand();
			if (target != null) {
				bool resolved = false;
				if (target.Kind == Ic10OperandKind.LabelRef && labelMap.TryGetValue(target.Text, out int targetIdx)) {
					succ.Add(targetIdx);
					resolved = true;
				} else if (target.Kind == Ic10OperandKind.Number && !Ic10Isa.IsRelativeJump(insn.Opcode)) {
					int abs = (int)target.NumberValue;
					if (abs >= 0 && abs < n) {
						succ.Add(abs);
						resolved = true;
					}
				}

				if (!resolved && program.HasDynamicJumps) {
					foreach (int lblIdx in labelMap.Values) {
						if (!succ.Contains(lblIdx)) succ.Add(lblIdx);
					}
				}

				if ((Ic10Isa.IsConditionalBranch(insn.Opcode) || insn.Opcode == "jal") && nextIdx < n) {
					if (!succ.Contains(nextIdx)) succ.Add(nextIdx);
				}
				continue;
			}

			if (nextIdx < n) succ.Add(nextIdx);
		}

		// Iterative backward dataflow fixed-point: LiveIn[i] = Use[i] | (LiveOut[i] & ~Def[i]).
		uint[] useMasks = new uint[n];
		uint[] defMasks = new uint[n];
		for (int i = 0; i < n; i++) {
			useMasks[i] = insns[i].GetReadMask();
			defMasks[i] = insns[i].GetWriteMask();
		}

		bool changed = true;
		int guard = 0;
		while (changed && guard++ < 64) {
			changed = false;
			for (int i = n - 1; i >= 0; i--) {
				uint liveOut = 0u;
				List<int> succ = info.Successors[i];
				for (int s = 0; s < succ.Count; s++) {
					liveOut |= info.LiveIn[succ[s]];
				}
				uint liveIn = useMasks[i] | (liveOut & ~defMasks[i]);

				if (liveOut != info.LiveOut[i] || liveIn != info.LiveIn[i]) {
					info.LiveOut[i] = liveOut;
					info.LiveIn[i] = liveIn;
					changed = true;
				}
			}
		}

		return info;
	}

	/// <summary>
	/// Tree-shakes unreachable blocks and unused <c>#include</c> subroutines via BFS from entry (index 0).
	/// Returns <c>true</c> if any instruction was removed.
	/// </summary>
	public static bool PruneUnreachable(Ic10Program program) {
		if (program.HasDynamicJumps || program.Instructions.Count == 0) {
			return false;
		}

		List<Ic10Instruction> insns = program.Instructions;
		int n = insns.Count;
		LivenessInfo cfg = ComputeLiveness(program);

		bool[] reachable = new bool[n];
		Queue<int> queue = new();
		reachable[0] = true;
		queue.Enqueue(0);

		// Also keep any explicitly pinned (# KEEP) instructions reachable.
		for (int i = 0; i < n; i++) {
			if (insns[i].Keep && !reachable[i]) {
				reachable[i] = true;
				queue.Enqueue(i);
			}
		}

		while (queue.Count > 0) {
			int cur = queue.Dequeue();
			List<int> succ = cfg.Successors[cur];
			for (int s = 0; s < succ.Count; s++) {
				int next = succ[s];
				if (next >= 0 && next < n && !reachable[next]) {
					reachable[next] = true;
					queue.Enqueue(next);
				}
			}
		}

		bool removedAny = false;
		List<Ic10Instruction> kept = new(n);
		for (int i = 0; i < n; i++) {
			if (reachable[i]) {
				kept.Add(insns[i]);
			} else {
				removedAny = true;
			}
		}

		if (removedAny) {
			program.Instructions = kept;
		}
		return removedAny;
	}

	/// <summary>Per-subroutine interprocedural Mod/Ref summary over registers <c>r0..r15</c>.</summary>
	internal readonly struct SubroutineSummary {
		public readonly uint ReadMask;
		public readonly uint WriteMask;
		public readonly bool HasDeviceSideEffects;

		public SubroutineSummary(uint readMask, uint writeMask, bool hasDeviceSideEffects) {
			ReadMask = readMask;
			WriteMask = writeMask;
			HasDeviceSideEffects = hasDeviceSideEffects;
		}
	}

	/// <summary>
	/// Computes exact read/write register bitmasks for every non-recursive leaf/acyclic subroutine
	/// so dataflow and GVN passes can see across <c>jal</c> calls that leave other registers untouched.
	/// </summary>
	public static Dictionary<string, SubroutineSummary> ComputeSubroutineSummaries(Ic10Program program) {
		Dictionary<string, SubroutineSummary> summaries = new(StringComparer.Ordinal);
		if (program.HasDynamicJumps || program.HasIndirectRegisters || program.Instructions.Count == 0) {
			return summaries;
		}

		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> labelMap = BuildLabelMap(program);

		// Collect all labels targeted by `jal`.
		HashSet<string> callees = new(StringComparer.Ordinal);
		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (!insn.IsLabel && insn.Opcode == "jal" && insn.Args.Count == 1 && insn.Args[0].Kind == Ic10OperandKind.LabelRef) {
				callees.Add(insn.Args[0].Text);
			}
		}

		LivenessInfo cfg = ComputeLiveness(program);
		foreach (string callee in callees) {
			if (!labelMap.TryGetValue(callee, out int entryIdx)) continue;

			// BFS from entryIdx stopping at `j ra` (do not follow out of the subroutine).
			HashSet<int> visited = new();
			Queue<int> queue = new();
			visited.Add(entryIdx);
			queue.Enqueue(entryIdx);

			uint readMask = 0u;
			uint writeMask = 0u;
			bool hasSideEffects = false;
			bool exact = true;

			while (queue.Count > 0) {
				int cur = queue.Dequeue();
				Ic10Instruction insn = insns[cur];

				if (!insn.IsLabel) {
					if (insn.Opcode == "j" && insn.Args.Count == 1 && insn.Args[0].Kind == Ic10OperandKind.Register && insn.Args[0].RegisterIndex == Ic10Isa.RegRa) {
						continue;
					}
					if (Ic10Isa.IsCall(insn.Opcode)) {
						// Nested call: bail out conservatively for this callee.
						exact = false;
						break;
					}
					readMask |= insn.GetReadMask() & Ic10Isa.AllGeneralRegistersMask;
					writeMask |= insn.GetWriteMask() & Ic10Isa.AllGeneralRegistersMask;
					if (!Ic10Isa.IsPure(insn.Opcode) && !Ic10Isa.IsBranchOrJump(insn.Opcode)) {
						hasSideEffects = true;
					}
				}

				List<int> succ = cfg.Successors[cur];
				for (int s = 0; s < succ.Count; s++) {
					int next = succ[s];
					if (next >= 0 && next < insns.Count && visited.Add(next)) {
						queue.Enqueue(next);
					}
				}
			}

			if (exact) {
				summaries[callee] = new SubroutineSummary(readMask, writeMask, hasSideEffects);
			}
		}

		return summaries;
	}

	/// <summary>Counts label references across all operands in <paramref name="insns"/>.</summary>
	public static Dictionary<string, int> CountLabelReferences(List<Ic10Instruction> insns) {
		Dictionary<string, int> counts = new(StringComparer.Ordinal);
		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel) continue;
			for (int a = 0; a < insn.Args.Count; a++) {
				if (insn.Args[a].Kind == Ic10OperandKind.LabelRef) {
					string lbl = insn.Args[a].Text;
					counts[lbl] = counts.TryGetValue(lbl, out int c) ? c + 1 : 1;
				}
			}
		}
		return counts;
	}

	/// <summary>
	/// Estimates the worst-case acyclic instruction count executed in a single tick between program
	/// entry or <c>yield</c>/<c>sleep</c> boundaries. Loop back-edges are not traversed repeatedly,
	/// so this serves as a fast lower bound on single-tick execution length.
	/// </summary>
	public static int EstimateMaxOpsBetweenYields(Ic10Program program) {
		if (program == null || program.Instructions.Count == 0) {
			return 0;
		}

		List<Ic10Instruction> insns = program.Instructions;
		int n = insns.Count;
		Dictionary<string, int> labelMap = BuildLabelMap(program);
		int[] memo = new int[n];
		for (int i = 0; i < n; i++) memo[i] = -1;
		bool[] visiting = new bool[n];

		int Eval(int idx) {
			if (idx < 0 || idx >= n || visiting[idx]) return 0;
			if (memo[idx] >= 0) return memo[idx];

			Ic10Instruction insn = insns[idx];
			if (insn.IsLabel) {
				visiting[idx] = true;
				int next = Eval(idx + 1);
				visiting[idx] = false;
				memo[idx] = next;
				return next;
			}

			string op = insn.Opcode;
			if (op == "yield" || op == "sleep" || op == "hcf") {
				memo[idx] = 1;
				return 1;
			}

			visiting[idx] = true;
			int best = 0;

			if (op == "j" && insn.Args.Count == 1) {
				Ic10Operand target = insn.Args[0];
				if (target.Kind == Ic10OperandKind.LabelRef && labelMap.TryGetValue(target.Text, out int targetIdx)) {
					best = Eval(targetIdx);
				}
				// `j ra` or dynamic register jump ends the current acyclic trace.
			} else if (op == "jal" && insn.Args.Count == 1 && insn.Args[0].Kind == Ic10OperandKind.LabelRef) {
				int subCost = labelMap.TryGetValue(insn.Args[0].Text, out int subIdx) ? Eval(subIdx) : 0;
				int contCost = Eval(idx + 1);
				best = subCost + contCost;
			} else if (Ic10Isa.IsConditionalBranch(op)) {
				int fallthrough = Eval(idx + 1);
				int taken = 0;
				Ic10Operand target = insn.GetBranchTargetOperand();
				if (target != null && target.Kind == Ic10OperandKind.LabelRef && labelMap.TryGetValue(target.Text, out int targetIdx)) {
					taken = Eval(targetIdx);
				}
				best = Math.Max(fallthrough, taken);
			} else {
				best = Eval(idx + 1);
			}

			visiting[idx] = false;
			int total = 1 + best;
			memo[idx] = total;
			return total;
		}

		int maxOps = Eval(0);
		for (int i = 0; i < n - 1; i++) {
			if (!insns[i].IsLabel && (insns[i].Opcode == "yield" || insns[i].Opcode == "sleep")) {
				int afterYield = Eval(i + 1);
				if (afterYield > maxOps) maxOps = afterYield;
			}
		}

		return maxOps;
	}
}
