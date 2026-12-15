// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Per-block mini E-Graph (equality saturation with union-find and cost extraction) and
/// exception-safe bounded enumerative superoptimiser for pure IC10 scalar slices.
/// </summary>
internal static class Ic10EGraph {
	private const int MaxNodesPerBlock = 128;
	private const int MaxSaturationRounds = 4;

	private static readonly double[] SuperoptTestVector = {
		double.NaN, double.PositiveInfinity, double.NegativeInfinity,
		0.0, -0.0, 1.0, -1.0, 0.5, -0.5, 2.0, -2.0, 3.0, -3.0,
		0.25, -0.25, 0.75, -0.75, 0.001, -0.001, 10.0, -10.0,
		42.5, -42.5, 100.0, -100.0, 3.141592653589793, -3.141592653589793,
		255.0, -255.0, 1000.0, -1000.0, 65535.0
	};

	/// <summary>Single expression node inside a <see cref="MiniEGraph"/> e-class.</summary>
	private sealed class ENode {
		public string Op; // "__input", "__const", or IC10 opcode
		public int InputReg = -1;
		public double ConstVal;
		public int[] Children = Array.Empty<int>();
	}

	/// <summary>Lightweight per-block equality-saturation e-graph with union-find and cost extraction.</summary>
	private sealed class MiniEGraph {
		private readonly List<int> _parent = new();
		private readonly List<List<ENode>> _classes = new();
		private readonly Dictionary<string, int> _hashCons = new(StringComparer.Ordinal);
		public int TotalNodes { get; private set; }

		/// <summary>Returns the canonical representative e-class ID for <paramref name="id"/> with path compression.</summary>
		public int Find(int id) {
			while (_parent[id] != id) {
				_parent[id] = _parent[_parent[id]];
				id = _parent[id];
			}
			return id;
		}

		/// <summary>Interns <paramref name="node"/> into the e-graph, returning its existing or new e-class ID.</summary>
		public int AddNode(ENode node) {
			if (TotalNodes >= MaxNodesPerBlock) return -1;
			for (int i = 0; i < node.Children.Length; i++) {
				node.Children[i] = Find(node.Children[i]);
			}
			string key = MakeKey(node);
			if (_hashCons.TryGetValue(key, out int existing)) {
				return Find(existing);
			}
			int id = _parent.Count;
			_parent.Add(id);
			_classes.Add(new List<ENode> { node });
			_hashCons[key] = id;
			TotalNodes++;
			return id;
		}

		/// <summary>Merges e-classes <paramref name="a"/> and <paramref name="b"/> and returns the unified representative ID.</summary>
		public int Union(int a, int b) {
			a = Find(a);
			b = Find(b);
			if (a == b) return a;
			_parent[b] = a;
			_classes[a].AddRange(_classes[b]);
			_classes[b].Clear();
			return a;
		}

		/// <summary>Returns all e-nodes currently belonging to the e-class of <paramref name="classId"/>.</summary>
		public List<ENode> GetNodes(int classId) => _classes[Find(classId)];
		public int ClassCount => _classes.Count;

		/// <summary>Retrieves a constant value from <paramref name="classId"/> if a constant e-node is present.</summary>
		public bool TryGetConst(int classId, out double val) {
			List<ENode> nodes = GetNodes(classId);
			for (int i = 0; i < nodes.Count; i++) {
				if (nodes[i].Op == "__const") {
					val = nodes[i].ConstVal;
					return true;
				}
			}
			val = 0.0;
			return false;
		}

		public (int Cost, ENode BestNode)[] ExtractBest() {
			int n = _classes.Count;
			(int Cost, ENode BestNode)[] best = new (int, ENode)[n];
			for (int i = 0; i < n; i++) best[i] = (1000000, null);

			bool changed = true;
			int guard = 0;
			while (changed && guard++ < 16) {
				changed = false;
				for (int c = 0; c < n; c++) {
					if (Find(c) != c) continue;
					List<ENode> nodes = _classes[c];
					for (int i = 0; i < nodes.Count; i++) {
						ENode node = nodes[i];
						int cost = (node.Op == "__input" || node.Op == "__const") ? 0 : 1;
						bool ok = true;
						for (int k = 0; k < node.Children.Length; k++) {
							int childCost = best[Find(node.Children[k])].Cost;
							if (childCost >= 1000000) { ok = false; break; }
							cost += childCost;
						}
						if (ok && cost < best[c].Cost) {
							best[c] = (cost, node);
							changed = true;
						}
					}
				}
			}

			return best;
		}

		/// <summary>Builds a hash-consing key for a canonicalised e-node.</summary>
		private static string MakeKey(ENode node) {
			if (node.Op == "__input") return "I:" + node.InputReg;
			if (node.Op == "__const") return "C:" + BitConverter.DoubleToInt64Bits(node.ConstVal);
			if (node.Children.Length == 1) return $"{node.Op}({node.Children[0]})";
			if (node.Children.Length == 2) return $"{node.Op}({node.Children[0]},{node.Children[1]})";
			if (node.Children.Length == 3) return $"{node.Op}({node.Children[0]},{node.Children[1]},{node.Children[2]})";
			return node.Op;
		}
	}

	/// <summary>Runs mini e-graph equality saturation and bounded superoptimisation. Returns <c>true</c> if IR changed.</summary>
	public static bool Run(Ic10Program program) {
		if (program.HasIndirectRegisters || program.HasDynamicJumps || program.Instructions.Count < 2) return false;
		bool changed = false;
		changed |= SaturatePureSlices(program);
		changed |= SuperoptimiseSlices(program);
		return changed;
	}

	/// <summary>
	/// Builds a mini e-graph over pure single-output slices (2..6 instructions), saturates with
	/// exact IC10 rewrite rules, and replaces the slice whenever extraction yields strictly fewer lines.
	/// </summary>
	public static bool SaturatePureSlices(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		bool changed = false;

		for (int start = 0; start + 1 < insns.Count; start++) {
			if (!IsPureEGraphInsn(insns[start])) continue;

			// Try slice lengths 2..4 ending at an output register where all earlier temps are dead.
			for (int len = Math.Min(4, insns.Count - start); len >= 2; len--) {
				int end = start + len - 1;
				bool allPure = true;
				for (int k = start; k <= end; k++) {
					if (!IsPureEGraphInsn(insns[k])) { allPure = false; break; }
				}
				if (!allPure) continue;

				int outReg = insns[end].Args[0].RegisterIndex;
				uint writtenInSlice = 0u;
				for (int k = start; k <= end; k++) writtenInSlice |= 1u << insns[k].Args[0].RegisterIndex;
				uint deadMask = writtenInSlice & ~(1u << outReg);
				if ((liveness.LiveOut[end] & deadMask) != 0u) continue;

				if (TrySaturateAndExtract(insns, start, len, outReg, out List<Ic10Instruction> replacement) && replacement.Count < len) {
					insns.RemoveRange(start, len);
					insns.InsertRange(start, replacement);
					changed = true;
					liveness = Ic10Cfg.ComputeLiveness(program);
					break;
				}
			}
		}

		return changed;
	}

	/// <summary>
	/// Bounded enumerative superoptimiser: searches exception-free 1-instruction IC10 replacements
	/// for 2..4 instruction single-input, single-output pure slices verified on 32 edge+random floats.
	/// </summary>
	public static bool SuperoptimiseSlices(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);
		bool changed = false;

		for (int start = 0; start + 1 < insns.Count; start++) {
			if (!IsPureEGraphInsn(insns[start])) continue;

			for (int len = Math.Min(4, insns.Count - start); len >= 2; len--) {
				int end = start + len - 1;
				bool allPure = true;
				for (int k = start; k <= end; k++) {
					if (!IsPureEGraphInsn(insns[k])) { allPure = false; break; }
				}
				if (!allPure) continue;

				int outReg = insns[end].Args[0].RegisterIndex;
				uint writtenMask = 0u;
				uint readBeforeWrite = 0u;
				List<double> sliceConsts = new();

				for (int k = start; k <= end; k++) {
					Ic10Instruction cur = insns[k];
					for (int a = 1; a < cur.Args.Count; a++) {
						if (cur.Args[a].IsRegister0To15) {
							int r = cur.Args[a].RegisterIndex;
							if ((writtenMask & (1u << r)) == 0u) readBeforeWrite |= 1u << r;
						} else if (cur.Args[a].IsNumber) {
							sliceConsts.Add(cur.Args[a].NumberValue);
						}
					}
					writtenMask |= 1u << cur.Args[0].RegisterIndex;
				}

				// Require single external input register and all intermediate temps dead after end.
				if (PopCount(readBeforeWrite) != 1) continue;
				uint deadMask = writtenMask & ~(1u << outReg);
				if ((liveness.LiveOut[end] & deadMask) != 0u) continue;

				int inReg = FirstSetBit(readBeforeWrite);
				if (TrySynthesiseSingleInstruction(insns, start, len, inReg, outReg, sliceConsts, out Ic10Instruction synth)) {
					insns.RemoveRange(start, len);
					insns.Insert(start, synth);
					changed = true;
					liveness = Ic10Cfg.ComputeLiveness(program);
					break;
				}
			}
		}

		return changed;
	}

	/// <summary>Saturates a pure slice in a mini e-graph and extracts a shorter instruction sequence if found.</summary>
	private static bool TrySaturateAndExtract(
		List<Ic10Instruction> insns,
		int start,
		int len,
		int outReg,
		out List<Ic10Instruction> emitted) {

		emitted = null;
		MiniEGraph eg = new();
		Dictionary<int, int> regClass = new();

		for (int k = start; k < start + len; k++) {
			Ic10Instruction cur = insns[k];
			int[] childIds = new int[cur.Args.Count - 1];
			for (int a = 1; a < cur.Args.Count; a++) {
				Ic10Operand op = cur.Args[a];
				if (op.IsNumber) {
					childIds[a - 1] = eg.AddNode(new ENode { Op = "__const", ConstVal = op.NumberValue });
				} else if (op.IsRegister0To15) {
					int r = op.RegisterIndex;
					if (!regClass.TryGetValue(r, out int cls)) {
						cls = eg.AddNode(new ENode { Op = "__input", InputReg = r });
						regClass[r] = cls;
					}
					childIds[a - 1] = cls;
				} else {
					return false;
				}
				if (childIds[a - 1] < 0) return false;
			}

			int dstReg = cur.Args[0].RegisterIndex;
			if (cur.Opcode == "move" && childIds.Length == 1) {
				regClass[dstReg] = childIds[0];
			} else {
				int resCls = eg.AddNode(new ENode { Op = cur.Opcode, Children = childIds });
				if (resCls < 0) return false;
				regClass[dstReg] = resCls;
			}
		}

		if (!regClass.TryGetValue(outReg, out int rootClass)) return false;

		// Run bounded equality saturation rounds.
		for (int round = 0; round < MaxSaturationRounds && eg.TotalNodes < MaxNodesPerBlock; round++) {
			ApplyExactRewrites(eg);
		}

		var best = eg.ExtractBest();
		rootClass = eg.Find(rootClass);
		if (best[rootClass].Cost >= len) return false;

		// Emit single-instruction or leaf extraction directly into outReg (zero extra scratch registers needed!).
		ENode rootNode = best[rootClass].BestNode;
		if (rootNode == null) return false;

		Ic10SourceLocation origin = insns[start].Origin;
		if (rootNode.Op == "__input") {
			emitted = new List<Ic10Instruction> {
				new() {
					Opcode = "move",
					Args = new List<Ic10Operand> { Ic10Operand.FromRegister(outReg), Ic10Operand.FromRegister(rootNode.InputReg) },
					Origin = origin
				}
			};
			return true;
		}
		if (rootNode.Op == "__const") {
			emitted = new List<Ic10Instruction> {
				new() {
					Opcode = "move",
					Args = new List<Ic10Operand> { Ic10Operand.FromRegister(outReg), Ic10Operand.FromNumber(rootNode.ConstVal) },
					Origin = origin
				}
			};
			return true;
		}

		// If rootNode's children are all leaves (cost == 1), emit the single winning instruction directly!
		if (best[rootClass].Cost == 1) {
			List<Ic10Operand> args = new(rootNode.Children.Length + 1) { Ic10Operand.FromRegister(outReg) };
			for (int c = 0; c < rootNode.Children.Length; c++) {
				ENode child = best[eg.Find(rootNode.Children[c])].BestNode;
				if (child == null) return false;
				if (child.Op == "__input") args.Add(Ic10Operand.FromRegister(child.InputReg));
				else if (child.Op == "__const") args.Add(Ic10Operand.FromNumber(child.ConstVal));
				else return false;
			}
			emitted = new List<Ic10Instruction> {
				new() { Opcode = rootNode.Op, Args = args, Origin = origin }
			};
			return true;
		}

		return false;
	}

	/// <summary>Applies exact algebraic, min/max, and clamp rewrite rules across the mini e-graph.</summary>
	private static void ApplyExactRewrites(MiniEGraph eg) {
		int classCount = eg.ClassCount;
		for (int c = 0; c < classCount && eg.TotalNodes < MaxNodesPerBlock; c++) {
			if (eg.Find(c) != c) continue;
			List<ENode> snapshot = new(eg.GetNodes(c));

			for (int i = 0; i < snapshot.Count && eg.TotalNodes < MaxNodesPerBlock; i++) {
				ENode n = snapshot[i];

				// 1. Idempotence: abs(abs(x)) == abs(x), min(x,x) == x, max(x,x) == x.
				if (n.Op == "abs" && n.Children.Length == 1) {
					foreach (ENode inner in new List<ENode>(eg.GetNodes(n.Children[0]))) {
						if (inner.Op == "abs") eg.Union(c, n.Children[0]);
					}
				}
				if ((n.Op == "min" || n.Op == "max") && n.Children.Length == 2 && eg.Find(n.Children[0]) == eg.Find(n.Children[1])) {
					eg.Union(c, n.Children[0]);
				}

				// 2. Boolean double-negation & idempotence: snez(snez(x)) == snez(x), seqz(seqz(x)) == snez(x), seqz(snez(x)) == seqz(x), snez(seqz(x)) == seqz(x).
				if (n.Op == "snez" && n.Children.Length == 1) {
					foreach (ENode inner in new List<ENode>(eg.GetNodes(n.Children[0]))) {
						if (inner.Op == "snez" || inner.Op == "seqz") eg.Union(c, n.Children[0]);
					}
				}
				if (n.Op == "seqz" && n.Children.Length == 1) {
					foreach (ENode inner in new List<ENode>(eg.GetNodes(n.Children[0]))) {
						if (inner.Op == "seqz") {
							int rep = eg.AddNode(new ENode { Op = "snez", Children = new[] { inner.Children[0] } });
							if (rep >= 0) eg.Union(c, rep);
						} else if (inner.Op == "snez") {
							int rep = eg.AddNode(new ENode { Op = "seqz", Children = new[] { inner.Children[0] } });
							if (rep >= 0) eg.Union(c, rep);
						}
					}
				}

				// 3. select(c, x, x) == x, select(seqz(k), a, b) == select(k, b, a), select(snez(k), a, b) == select(k, a, b).
				if (n.Op == "select" && n.Children.Length == 3) {
					if (eg.Find(n.Children[1]) == eg.Find(n.Children[2])) {
						eg.Union(c, n.Children[1]);
					}
					foreach (ENode cond in new List<ENode>(eg.GetNodes(n.Children[0]))) {
						if (cond.Op == "seqz") {
							int rep = eg.AddNode(new ENode { Op = "select", Children = new[] { cond.Children[0], n.Children[2], n.Children[1] } });
							if (rep >= 0) eg.Union(c, rep);
						} else if (cond.Op == "snez") {
							int rep = eg.AddNode(new ENode { Op = "select", Children = new[] { cond.Children[0], n.Children[1], n.Children[2] } });
							if (rep >= 0) eg.Union(c, rep);
						}
					}
				}

				// 4. Native nor: not(or(a, b)) == nor(a, b).
				if (n.Op == "not" && n.Children.Length == 1) {
					foreach (ENode inner in new List<ENode>(eg.GetNodes(n.Children[0]))) {
						if (inner.Op == "or" && inner.Children.Length == 2) {
							int rep = eg.AddNode(new ENode { Op = "nor", Children = new[] { inner.Children[0], inner.Children[1] } });
							if (rep >= 0) eg.Union(c, rep);
						}
					}
				}

				// 5. Double negation: sub(0, sub(0, x)) == x.
				if (n.Op == "sub" && n.Children.Length == 2 && eg.TryGetConst(n.Children[0], out double z1) && z1 == 0.0) {
					foreach (ENode inner in new List<ENode>(eg.GetNodes(n.Children[1]))) {
						if (inner.Op == "sub" && inner.Children.Length == 2 && eg.TryGetConst(inner.Children[0], out double z2) && z2 == 0.0) {
							eg.Union(c, inner.Children[1]);
						}
					}
				}

				// 6. min(max(x, lo), hi) == clamp(x, lo, hi) when lo <= hi.
				if (n.Op == "min" && n.Children.Length == 2) {
					TryUnionClamp(eg, c, n.Children[0], n.Children[1], outerIsMin: true);
					TryUnionClamp(eg, c, n.Children[1], n.Children[0], outerIsMin: true);
				}
				if (n.Op == "max" && n.Children.Length == 2) {
					TryUnionClamp(eg, c, n.Children[0], n.Children[1], outerIsMin: false);
					TryUnionClamp(eg, c, n.Children[1], n.Children[0], outerIsMin: false);
				}
			}
		}
	}

	/// <summary>Merges nested <c>min</c>/<c>max</c> bounds into a single <c>clamp</c> e-node when valid.</summary>
	private static void TryUnionClamp(MiniEGraph eg, int outerClass, int innerCand, int boundCand, bool outerIsMin) {
		if (!eg.TryGetConst(boundCand, out double outerBound) || double.IsNaN(outerBound)) return;
		string expectedInnerOp = outerIsMin ? "max" : "min";

		foreach (ENode inner in new List<ENode>(eg.GetNodes(innerCand))) {
			if (inner.Op != expectedInnerOp || inner.Children.Length != 2) continue;
			for (int side = 0; side < 2; side++) {
				int innerBoundCls = inner.Children[side];
				int xCls = inner.Children[1 - side];
				if (!eg.TryGetConst(innerBoundCls, out double innerBound) || double.IsNaN(innerBound)) continue;

				double lo = outerIsMin ? innerBound : outerBound;
				double hi = outerIsMin ? outerBound : innerBound;
				if (lo <= hi) {
					int loCls = outerIsMin ? innerBoundCls : boundCand;
					int hiCls = outerIsMin ? boundCand : innerBoundCls;
					int rep = eg.AddNode(new ENode { Op = "clamp", Children = new[] { xCls, loCls, hiCls } });
					if (rep >= 0) eg.Union(outerClass, rep);
				}
			}
		}
	}

	/// <summary>Searches single-instruction IC10 candidates that match the slice across all probe inputs.</summary>
	private static bool TrySynthesiseSingleInstruction(
		List<Ic10Instruction> insns,
		int start,
		int len,
		int inReg,
		int outReg,
		List<double> sliceConsts,
		out Ic10Instruction synthesised) {

		synthesised = null;

		// Augment the base 32-point vector with boundary probes around every constant appearing in the slice
		// so small thresholds (e.g. `sub r1 r0 0.0001; sgtz r1 r1`) are never misidentified as `sgtz r1 r0`.
		List<double> testInputs = new(SuperoptTestVector.Length + sliceConsts.Count * 5);
		for (int t = 0; t < SuperoptTestVector.Length; t++) {
			testInputs.Add(SuperoptTestVector[t]);
		}
		for (int i = 0; i < sliceConsts.Count; i++) {
			double c = sliceConsts[i];
			if (double.IsNaN(c) || double.IsInfinity(c)) continue;
			double eps = Math.Max(Math.Abs(c) * 1e-6, 1e-12);
			testInputs.Add(c);
			testInputs.Add(-c);
			testInputs.Add(c * 0.5);
			testInputs.Add(c + eps);
			testInputs.Add(c - eps);
		}

		// Evaluate original slice across all test inputs.
		double[] expected = new double[testInputs.Count];
		double[] regs = new double[16];
		for (int t = 0; t < testInputs.Count; t++) {
			Array.Clear(regs, 0, regs.Length);
			regs[inReg] = testInputs[t];
			for (int k = start; k < start + len; k++) {
				if (!TryEvalInsn(insns[k], regs)) return false;
			}
			expected[t] = regs[outReg];
		}

		// Build deduplicated candidate constant pool from {0, 1, -1} + constants in the slice.
		List<double> pool = new() { 0.0, 1.0, -1.0 };
		for (int i = 0; i < sliceConsts.Count && pool.Count < 8; i++) {
			double c = sliceConsts[i];
			if (!double.IsNaN(c) && !double.IsInfinity(c) && !pool.Contains(c)) pool.Add(c);
		}

		Ic10SourceLocation origin = insns[start].Origin;

		// 1. Check constant output (`move outReg c`).
		for (int i = 0; i < pool.Count; i++) {
			double c = pool[i];
			if (MatchesAll(testInputs, expected, _ => c)) {
				synthesised = new Ic10Instruction {
					Opcode = "move",
					Args = new List<Ic10Operand> { Ic10Operand.FromRegister(outReg), Ic10Operand.FromNumber(c) },
					Origin = origin
				};
				return true;
			}
		}

		// 2. Check identity (`move outReg inReg`).
		if (MatchesAll(testInputs, expected, x => x)) {
			synthesised = new Ic10Instruction {
				Opcode = "move",
				Args = new List<Ic10Operand> { Ic10Operand.FromRegister(outReg), Ic10Operand.FromRegister(inReg) },
				Origin = origin
			};
			return true;
		}

		// 3. Exception-free unary opcodes.
		(string Op, Func<double, double> Fn)[] unaries = {
			("abs", x => Math.Abs(x)),
			("sgn", x => x > 0.0 ? 1.0 : (x < 0.0 ? -1.0 : 0.0)),
			("floor", x => Math.Floor(x)),
			("ceil", x => Math.Ceiling(x)),
			("round", x => Math.Round(x)),
			("trunc", x => Math.Truncate(x)),
			("seqz", x => x == 0.0 ? 1.0 : 0.0),
			("snez", x => x != 0.0 ? 1.0 : 0.0),
			("sltz", x => x < 0.0 ? 1.0 : 0.0),
			("sgtz", x => x > 0.0 ? 1.0 : 0.0),
			("slez", x => x <= 0.0 ? 1.0 : 0.0),
			("sgez", x => x >= 0.0 ? 1.0 : 0.0),
			("snan", x => double.IsNaN(x) ? 1.0 : 0.0),
			("snanz", x => double.IsNaN(x) ? 0.0 : 1.0)
		};

		for (int u = 0; u < unaries.Length; u++) {
			if (MatchesAll(testInputs, expected, unaries[u].Fn)) {
				synthesised = new Ic10Instruction {
					Opcode = unaries[u].Op,
					Args = new List<Ic10Operand> { Ic10Operand.FromRegister(outReg), Ic10Operand.FromRegister(inReg) },
					Origin = origin
				};
				return true;
			}
		}

		// 4. Exception-free 3-operand clamp(x, lo, hi) and select(x, a, b).
		for (int a = 0; a < pool.Count; a++) {
			for (int b = 0; b < pool.Count; b++) {
				double va = pool[a];
				double vb = pool[b];
				if (va <= vb && MatchesAll(testInputs, expected, x => Math.Min(Math.Max(x, va), vb))) {
					synthesised = new Ic10Instruction {
						Opcode = "clamp",
						Args = new List<Ic10Operand> {
							Ic10Operand.FromRegister(outReg),
							Ic10Operand.FromRegister(inReg),
							Ic10Operand.FromNumber(va),
							Ic10Operand.FromNumber(vb)
						},
						Origin = origin
					};
					return true;
				}
				if (MatchesAll(testInputs, expected, x => x != 0.0 ? va : vb)) {
					synthesised = new Ic10Instruction {
						Opcode = "select",
						Args = new List<Ic10Operand> {
							Ic10Operand.FromRegister(outReg),
							Ic10Operand.FromRegister(inReg),
							Ic10Operand.FromNumber(va),
							Ic10Operand.FromNumber(vb)
						},
						Origin = origin
					};
					return true;
				}
			}
		}

		return false;
	}

	/// <summary>Checks whether <paramref name="candidate"/> reproduces <paramref name="expected"/> bit-for-bit on all inputs.</summary>
	private static bool MatchesAll(List<double> testInputs, double[] expected, Func<double, double> candidate) {
		for (int i = 0; i < testInputs.Count; i++) {
			double actual = candidate(testInputs[i]);
			double exp = expected[i];
			if (double.IsNaN(exp)) {
				if (!double.IsNaN(actual)) return false;
			} else if (double.IsNaN(actual)) {
				return false;
			} else if (exp != actual) {
				return false;
			}
		}
		return true;
	}

	/// <summary>Evaluates a single pure IC10 instruction against a scratch register file.</summary>
	private static bool TryEvalInsn(Ic10Instruction insn, double[] regs) {
		int dst = insn.Args[0].RegisterIndex;
		double Read(int idx) => insn.Args[idx].IsNumber ? insn.Args[idx].NumberValue : regs[insn.Args[idx].RegisterIndex];

		if (insn.Opcode == "move" && insn.Args.Count == 2) {
			regs[dst] = Read(1);
			return true;
		}
		if (insn.Args.Count == 2 && Ic10Isa.TryEvalUnary(insn.Opcode, Read(1), out double u)) {
			regs[dst] = u;
			return true;
		}
		if (insn.Args.Count == 3 && Ic10Isa.TryEvalBinary(insn.Opcode, Read(1), Read(2), out double b)) {
			regs[dst] = b;
			return true;
		}
		if (insn.Args.Count == 4 && Ic10Isa.TryEvalTernary(insn.Opcode, Read(1), Read(2), Read(3), out double t)) {
			regs[dst] = t;
			return true;
		}
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="insn"/> is a pure scalar instruction supported by the mini e-graph.</summary>
	private static bool IsPureEGraphInsn(Ic10Instruction insn) {
		if (insn.IsLabel || insn.Keep || !Ic10Isa.IsPure(insn.Opcode) || insn.Opcode == "ins") return false;
		if (insn.Args.Count < 2 || !insn.Args[0].IsRegister0To15) return false;
		for (int a = 1; a < insn.Args.Count; a++) {
			if (!insn.Args[a].IsRegister0To15 && !insn.Args[a].IsNumber) return false;
		}
		return true;
	}

	/// <summary>Returns the number of set bits in <paramref name="v"/>.</summary>
	private static int PopCount(uint v) {
		int c = 0;
		while (v != 0u) { v &= v - 1u; c++; }
		return c;
	}

	/// <summary>Returns the zero-based index of the lowest set bit in <paramref name="v"/>, or -1 if zero.</summary>
	private static int FirstSetBit(uint v) {
		for (int i = 0; i < 16; i++) {
			if ((v & (1u << i)) != 0u) return i;
		}
		return -1;
	}
}
