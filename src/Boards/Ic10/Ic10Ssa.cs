// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Basic-block CFG, Cooper-Harvey-Kennedy dominator tree, natural loop detection, and
/// Cytron et al. Static Single Assignment (SSA) view over <see cref="Ic10Program"/>.
/// </summary>
internal sealed class Ic10SsaGraph {
	/// <summary>SSA phi-function merging register values across incoming CFG predecessors.</summary>
	internal sealed class PhiNode {
		public int Reg;
		public int ResultSsaId;
		public readonly Dictionary<int, int> Incoming = new(); // predBlockId -> ssaId
	}

	/// <summary>Metadata for a single SSA value definition.</summary>
	internal sealed class SsaValue {
		public int Id;
		public int OrigReg; // 0..15
		public int DefBlockId;
		public int DefInsnIndex; // -1 for phi / entry / call-clobber
		public bool IsEntryValue;
		public bool IsOpaqueDef; // true for entry values or call clobbers
	}

	/// <summary>Control-flow basic block with dominator tree links and phi nodes.</summary>
	internal sealed class BasicBlock {
		public int Id;
		public readonly List<string> Labels = new();
		public readonly List<Ic10Instruction> Instructions = new();
		public readonly List<int> ProgramIndices = new(); // original index in Ic10Program.Instructions
		public readonly List<int> Predecessors = new();
		public readonly List<int> Successors = new();
		public int IDom = -1;
		public readonly List<int> DomChildren = new();
		public readonly HashSet<int> DomFrontier = new();
		public readonly Dictionary<int, PhiNode> Phis = new();
	}

	/// <summary>Detected natural loop with header block, body set, and optional preheader.</summary>
	internal sealed class NaturalLoop {
		public int HeaderId;
		public readonly HashSet<int> BodyBlocks = new();
		public int PreheaderId = -1;
	}

	public readonly List<BasicBlock> Blocks = new();
	public readonly List<SsaValue> Values = new();
	public readonly Dictionary<(int BlockId, int InsnIdx), int> DefSsaId = new();
	public readonly Dictionary<(int BlockId, int InsnIdx, int ArgIdx), int> UseSsaId = new();
	public readonly Dictionary<(int BlockId, int InsnIdx, int Reg), int> LiveRegSsaAtInsn = new();
	public readonly List<NaturalLoop> Loops = new();
	public readonly Dictionary<string, Ic10Cfg.SubroutineSummary> SubSummaries;

	private Ic10SsaGraph(Dictionary<string, Ic10Cfg.SubroutineSummary> subSummaries) {
		SubSummaries = subSummaries;
	}

	/// <summary>
	/// Builds the intraprocedural basic-block CFG, dominator tree, natural loops, and Cytron SSA
	/// renaming for <paramref name="program"/>. Returns <c>null</c> if the program uses indirect
	/// registers or dynamic jumps.
	/// </summary>
	public static Ic10SsaGraph Build(Ic10Program program) {
		if (program.HasIndirectRegisters || program.HasDynamicJumps || program.Instructions.Count == 0) {
			return null;
		}

		Dictionary<string, Ic10Cfg.SubroutineSummary> summaries = Ic10Cfg.ComputeSubroutineSummaries(program);
		Ic10SsaGraph graph = new(summaries);

		graph.BuildBasicBlocks(program);
		if (graph.Blocks.Count == 0) return null;

		graph.ComputeDominators();
		graph.ComputeDominanceFrontiers();
		graph.DetectNaturalLoops();
		graph.InsertPhiNodes();
		graph.RenameToSsa();
		return graph;
	}

	/// <summary>Returns <c>true</c> if block <paramref name="dom"/> dominates block <paramref name="node"/>.</summary>
	public bool Dominates(int dom, int node) {
		int cur = node;
		int guard = 0;
		while (cur >= 0 && guard++ <= Blocks.Count) {
			if (cur == dom) return true;
			if (cur == 0) return false;
			cur = Blocks[cur].IDom;
		}
		return false;
	}

	/// <summary>Partitions <paramref name="program"/> into basic blocks and wires CFG predecessor/successor edges.</summary>
	private void BuildBasicBlocks(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> labelToBlock = new(StringComparer.Ordinal);

		// Determine leader indices (instruction 0, any label, any instruction after a terminator).
		BasicBlock current = new() { Id = 0 };
		Blocks.Add(current);

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel) {
				if (current.Instructions.Count > 0) {
					current = new BasicBlock { Id = Blocks.Count };
					Blocks.Add(current);
				}
				current.Labels.Add(insn.LabelName);
				if (!labelToBlock.ContainsKey(insn.LabelName)) {
					labelToBlock[insn.LabelName] = current.Id;
				}
				continue;
			}

			current.Instructions.Add(insn);
			current.ProgramIndices.Add(i);

			if (Ic10Isa.IsTerminator(insn.Opcode)) {
				if (i + 1 < insns.Count) {
					current = new BasicBlock { Id = Blocks.Count };
					Blocks.Add(current);
				}
			}
		}

		// Link block successors and predecessors (intraprocedural: jal falls through to next block; j ra terminates).
		for (int b = 0; b < Blocks.Count; b++) {
			BasicBlock blk = Blocks[b];
			if (blk.Instructions.Count == 0) {
				if (b + 1 < Blocks.Count) AddEdge(b, b + 1);
				continue;
			}

			Ic10Instruction last = blk.Instructions[blk.Instructions.Count - 1];
			if (last.Opcode == "hcf") {
				continue;
			}
			if (last.Opcode == "j" && last.Args.Count == 1 && last.Args[0].Kind == Ic10OperandKind.Register && last.Args[0].RegisterIndex == Ic10Isa.RegRa) {
				continue;
			}

			if (Ic10Isa.IsBranchOrJump(last.Opcode) && !Ic10Isa.IsCall(last.Opcode)) {
				Ic10Operand target = last.GetBranchTargetOperand();
				if (target != null && target.Kind == Ic10OperandKind.LabelRef && labelToBlock.TryGetValue(target.Text, out int targetBlk)) {
					AddEdge(b, targetBlk);
				}
				if (Ic10Isa.IsConditionalBranch(last.Opcode) && b + 1 < Blocks.Count) {
					AddEdge(b, b + 1);
				}
			} else if (b + 1 < Blocks.Count) {
				AddEdge(b, b + 1);
			}
		}
	}

	/// <summary>Adds a directed CFG edge from block <paramref name="from"/> to block <paramref name="to"/> if not already present.</summary>
	private void AddEdge(int from, int to) {
		if (!Blocks[from].Successors.Contains(to)) {
			Blocks[from].Successors.Add(to);
		}
		if (!Blocks[to].Predecessors.Contains(from)) {
			Blocks[to].Predecessors.Add(from);
		}
	}

	/// <summary>Cooper-Harvey-Kennedy iterative dominator algorithm.</summary>
	private void ComputeDominators() {
		int n = Blocks.Count;
		int[] rpoOrder = ComputeReversePostOrder();
		int[] rpoNum = new int[n];
		for (int i = 0; i < n; i++) rpoNum[i] = -1;
		for (int i = 0; i < rpoOrder.Length; i++) rpoNum[rpoOrder[i]] = i;

		Blocks[0].IDom = 0;
		bool changed = true;
		int guard = 0;

		while (changed && guard++ < 64) {
			changed = false;
			for (int idx = 1; idx < rpoOrder.Length; idx++) {
				int b = rpoOrder[idx];
				int newIdom = -1;
				List<int> preds = Blocks[b].Predecessors;
				for (int p = 0; p < preds.Count; p++) {
					int pred = preds[p];
					if (rpoNum[pred] < 0 || Blocks[pred].IDom < 0) continue;
					if (newIdom < 0) {
						newIdom = pred;
					} else {
						newIdom = IntersectDom(pred, newIdom, rpoNum);
					}
				}
				if (newIdom >= 0 && Blocks[b].IDom != newIdom) {
					Blocks[b].IDom = newIdom;
					changed = true;
				}
			}
		}

		for (int b = 1; b < n; b++) {
			int idom = Blocks[b].IDom;
			if (idom >= 0 && idom != b) {
				Blocks[idom].DomChildren.Add(b);
			}
		}
	}

	/// <summary>Finds the lowest common dominator of blocks <paramref name="b1"/> and <paramref name="b2"/> using Cooper-Harvey-Kennedy.</summary>
	private int IntersectDom(int b1, int b2, int[] rpoNum) {
		int f1 = b1;
		int f2 = b2;
		int guard = 0;
		while (f1 != f2 && guard++ < Blocks.Count * 2) {
			while (rpoNum[f1] > rpoNum[f2]) f1 = Blocks[f1].IDom;
			while (rpoNum[f2] > rpoNum[f1]) f2 = Blocks[f2].IDom;
		}
		return f1;
	}

	/// <summary>Computes reverse post-order traversal indices for all reachable CFG blocks.</summary>
	private int[] ComputeReversePostOrder() {
		bool[] visited = new bool[Blocks.Count];
		List<int> postOrder = new(Blocks.Count);
		Stack<(int Block, int NextSucc)> stack = new();
		visited[0] = true;
		stack.Push((0, 0));

		while (stack.Count > 0) {
			var top = stack.Pop();
			List<int> succ = Blocks[top.Block].Successors;
			if (top.NextSucc < succ.Count) {
				stack.Push((top.Block, top.NextSucc + 1));
				int next = succ[top.NextSucc];
				if (!visited[next]) {
					visited[next] = true;
					stack.Push((next, 0));
				}
			} else {
				postOrder.Add(top.Block);
			}
		}

		postOrder.Reverse();
		return postOrder.ToArray();
	}

	/// <summary>Computes the dominance frontier of every reachable basic block for phi placement.</summary>
	private void ComputeDominanceFrontiers() {
		for (int b = 0; b < Blocks.Count; b++) {
			if (Blocks[b].IDom < 0) continue;
			List<int> preds = Blocks[b].Predecessors;
			if (preds.Count < 2) continue;

			for (int p = 0; p < preds.Count; p++) {
				int runner = preds[p];
				if (Blocks[runner].IDom < 0) continue;
				int guard = 0;
				while (runner != Blocks[b].IDom && runner >= 0 && guard++ <= Blocks.Count) {
					Blocks[runner].DomFrontier.Add(b);
					if (runner == 0) break;
					runner = Blocks[runner].IDom;
				}
			}
		}
	}

	/// <summary>Identifies natural loops from back-edges where the target dominates the source.</summary>
	private void DetectNaturalLoops() {
		Dictionary<int, NaturalLoop> byHeader = new();
		for (int u = 0; u < Blocks.Count; u++) {
			if (Blocks[u].IDom < 0) continue;
			List<int> succ = Blocks[u].Successors;
			for (int s = 0; s < succ.Count; s++) {
				int h = succ[s];
				if (!Dominates(h, u)) continue;

				if (!byHeader.TryGetValue(h, out NaturalLoop loop)) {
					loop = new NaturalLoop { HeaderId = h };
					loop.BodyBlocks.Add(h);
					byHeader[h] = loop;
				}

				// Reverse DFS from u to h to collect all loop body blocks.
				Stack<int> work = new();
				if (loop.BodyBlocks.Add(u)) work.Push(u);
				while (work.Count > 0) {
					int cur = work.Pop();
					List<int> preds = Blocks[cur].Predecessors;
					for (int p = 0; p < preds.Count; p++) {
						int pred = preds[p];
						if (loop.BodyBlocks.Add(pred)) {
							work.Push(pred);
						}
					}
				}
			}
		}

		foreach (NaturalLoop loop in byHeader.Values) {
			// Check for a unique external preheader whose only successor is the loop header.
			int extPred = -1;
			int extCount = 0;
			List<int> hPreds = Blocks[loop.HeaderId].Predecessors;
			for (int p = 0; p < hPreds.Count; p++) {
				if (!loop.BodyBlocks.Contains(hPreds[p])) {
					extPred = hPreds[p];
					extCount++;
				}
			}
			if (extCount == 1 && Blocks[extPred].Successors.Count == 1 && Blocks[extPred].Successors[0] == loop.HeaderId) {
				loop.PreheaderId = extPred;
			}
			Loops.Add(loop);
		}
	}

	/// <summary>Inserts minimal SSA phi nodes at iterated dominance frontiers for every written register.</summary>
	private void InsertPhiNodes() {
		HashSet<int>[] defBlocks = new HashSet<int>[16];
		for (int r = 0; r < 16; r++) defBlocks[r] = new HashSet<int>();

		for (int b = 0; b < Blocks.Count; b++) {
			if (Blocks[b].IDom < 0) continue;
			List<Ic10Instruction> insns = Blocks[b].Instructions;
			for (int i = 0; i < insns.Count; i++) {
				uint wMask = GetEffectiveWriteMask(insns[i]);
				for (int r = 0; r < 16; r++) {
					if ((wMask & (1u << r)) != 0u) defBlocks[r].Add(b);
				}
			}
		}

		for (int r = 0; r < 16; r++) {
			HashSet<int> hasPhi = new();
			Queue<int> work = new(defBlocks[r]);
			while (work.Count > 0) {
				int b = work.Dequeue();
				foreach (int df in Blocks[b].DomFrontier) {
					if (!hasPhi.Add(df)) continue;
					Blocks[df].Phis[r] = new PhiNode { Reg = r };
					if (defBlocks[r].Add(df)) {
						work.Enqueue(df);
					}
				}
			}
		}
	}

	/// <summary>Renames register definitions and uses across the dominator tree into unique SSA value IDs.</summary>
	private void RenameToSsa() {
		Stack<int>[] stacks = new Stack<int>[16];
		for (int r = 0; r < 16; r++) {
			stacks[r] = new Stack<int>();
			int entryId = NewValue(r, defBlockId: -1, defInsnIdx: -1, isEntry: true, isOpaque: true);
			stacks[r].Push(entryId);
		}

		RenameBlock(0, stacks);
	}

	/// <summary>Recursively renames phis, instruction uses/defs, and successor phi arguments for <paramref name="blockId"/>.</summary>
	private void RenameBlock(int blockId, Stack<int>[] stacks) {
		BasicBlock blk = Blocks[blockId];
		List<int> pushedRegs = new();

		foreach (KeyValuePair<int, PhiNode> kvp in blk.Phis) {
			int r = kvp.Key;
			int phiVal = NewValue(r, blockId, -1, isEntry: false, isOpaque: false);
			kvp.Value.ResultSsaId = phiVal;
			stacks[r].Push(phiVal);
			pushedRegs.Add(r);
		}

		for (int i = 0; i < blk.Instructions.Count; i++) {
			Ic10Instruction insn = blk.Instructions[i];

			// Record active SSA ID for all 16 registers at this instruction (used by GVN safety checks).
			for (int r = 0; r < 16; r++) {
				LiveRegSsaAtInsn[(blockId, i, r)] = stacks[r].Peek();
			}

			int startRead = (Ic10Isa.WritesFirstArg(insn.Opcode) && insn.Opcode != "ins") ? 1 : 0;
			for (int a = startRead; a < insn.Args.Count; a++) {
				if (insn.Args[a].IsRegister0To15) {
					UseSsaId[(blockId, i, a)] = stacks[insn.Args[a].RegisterIndex].Peek();
				}
			}

			if (Ic10Isa.WritesFirstArg(insn.Opcode) && insn.Args.Count > 0 && insn.Args[0].IsRegister0To15) {
				int dstReg = insn.Args[0].RegisterIndex;
				int defId = NewValue(dstReg, blockId, i, isEntry: false, isOpaque: !Ic10Isa.IsPure(insn.Opcode));
				DefSsaId[(blockId, i)] = defId;
				stacks[dstReg].Push(defId);
				pushedRegs.Add(dstReg);
			} else if (Ic10Isa.IsCall(insn.Opcode)) {
				uint clobbered = GetEffectiveWriteMask(insn);
				for (int r = 0; r < 16; r++) {
					if ((clobbered & (1u << r)) == 0u) continue;
					int clobId = NewValue(r, blockId, -1, isEntry: false, isOpaque: true);
					stacks[r].Push(clobId);
					pushedRegs.Add(r);
				}
			}
		}

		// Populate outgoing phi operands on successor blocks.
		for (int s = 0; s < blk.Successors.Count; s++) {
			BasicBlock succ = Blocks[blk.Successors[s]];
			foreach (KeyValuePair<int, PhiNode> kvp in succ.Phis) {
				kvp.Value.Incoming[blockId] = stacks[kvp.Key].Peek();
			}
		}

		// Recurse down dominator tree children.
		for (int c = 0; c < blk.DomChildren.Count; c++) {
			RenameBlock(blk.DomChildren[c], stacks);
		}

		for (int p = pushedRegs.Count - 1; p >= 0; p--) {
			stacks[pushedRegs[p]].Pop();
		}
	}

	/// <summary>Returns the register write bitmask for <paramref name="insn"/>, treating calls conservatively.</summary>
	private uint GetEffectiveWriteMask(Ic10Instruction insn) {
		if (Ic10Isa.IsCall(insn.Opcode)) {
			if (insn.Opcode == "jal" && insn.Args.Count == 1 && insn.Args[0].Kind == Ic10OperandKind.LabelRef
				&& SubSummaries.TryGetValue(insn.Args[0].Text, out Ic10Cfg.SubroutineSummary sum)) {
				return sum.WriteMask;
			}
			return Ic10Isa.AllGeneralRegistersMask;
		}
		return insn.GetWriteMask() & Ic10Isa.AllGeneralRegistersMask;
	}

	/// <summary>Allocates and records a new SSA value ID for <paramref name="origReg"/>.</summary>
	private int NewValue(int origReg, int defBlockId, int defInsnIdx, bool isEntry, bool isOpaque) {
		int id = Values.Count;
		Values.Add(new SsaValue {
			Id = id,
			OrigReg = origReg,
			DefBlockId = defBlockId,
			DefInsnIndex = defInsnIdx,
			IsEntryValue = isEntry,
			IsOpaqueDef = isOpaque
		});
		return id;
	}
}
