// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DelightfulDiegetics.Boards.Ic10;

/// <summary>
/// Control-flow graph optimisation passes for <see cref="Ic10Program"/>:
/// zero-variant lowering, jump threading, fallthrough elimination, branch inversion,
/// branchless <c>select</c> if-conversion, leaf inlining, tail merging, and machine outlining.
/// </summary>
internal static class Ic10CfgPasses {
	private static int _inlineCounter;
	private static int _outlineCounter;

	/// <summary>Runs one iteration of all non-outlining CFG passes. Returns <c>true</c> if IR changed.</summary>
	public static bool Run(Ic10Program program) {
		bool changed = false;
		changed |= LowerZeroVariants(program);
		if (!program.HasDynamicJumps) {
			changed |= ThreadJumps(program);
			changed |= MergeTails(program);
			changed |= EliminateFallthroughJumps(program);
			changed |= InvertBranchesOverJumps(program);
			changed |= ConvertDiamondsToSelect(program);
			changed |= InlineLeafSubroutines(program);
			changed |= RemoveUnusedLabels(program);
		}
		return changed;
	}

	/// <summary>Rewrites two-operand comparisons against literal <c>0</c> into single-operand <c>*z</c> variants.</summary>
	public static bool LowerZeroVariants(Ic10Program program) {
		bool changed = false;
		List<Ic10Instruction> insns = program.Instructions;

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel || insn.Keep) continue;

			if (Ic10Isa.ZeroVariantBranches.TryGetValue(insn.Opcode, out string zeroBranch)) {
				if (insn.Args.Count == 3) {
					if (IsLiteralZero(insn.Args[1])) {
						insn.Opcode = zeroBranch;
						insn.Args.RemoveAt(1);
						changed = true;
					} else if (IsLiteralZero(insn.Args[0]) && TryFlipZeroComparisonOpcode(insn.Opcode, out string flipped)) {
						insn.Opcode = flipped;
						insn.Args.RemoveAt(0);
						changed = true;
					}
				} else if (insn.Args.Count == 4) {
					// bap/bna/brap/brna/bapal/bnaal: a, b, tolerance, target (symmetric in a, b).
					if (IsLiteralZero(insn.Args[1])) {
						insn.Opcode = zeroBranch;
						insn.Args.RemoveAt(1);
						changed = true;
					} else if (IsLiteralZero(insn.Args[0])) {
						insn.Opcode = zeroBranch;
						insn.Args.RemoveAt(0);
						changed = true;
					}
				}
			} else if (Ic10Isa.ZeroVariantSets.TryGetValue(insn.Opcode, out string zeroSet)) {
				if (insn.Args.Count == 3) {
					if (IsLiteralZero(insn.Args[2])) {
						insn.Opcode = zeroSet;
						insn.Args.RemoveAt(2);
						changed = true;
					} else if (IsLiteralZero(insn.Args[1]) && TryFlipZeroComparisonOpcode(insn.Opcode, out string flipped)) {
						insn.Opcode = flipped;
						insn.Args.RemoveAt(1);
						changed = true;
					}
				} else if (insn.Args.Count == 4) {
					// sap/sna: rD, a, b, tolerance (symmetric in a, b).
					if (IsLiteralZero(insn.Args[2])) {
						insn.Opcode = zeroSet;
						insn.Args.RemoveAt(2);
						changed = true;
					} else if (IsLiteralZero(insn.Args[1])) {
						insn.Opcode = zeroSet;
						insn.Args.RemoveAt(1);
						changed = true;
					}
				}
			}
		}

		return changed;
	}

	/// <summary>Retargets jumps and branches that land on an immediate unconditional <c>j L2</c> trampoline.</summary>
	public static bool ThreadJumps(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, string> redirects = new(StringComparer.Ordinal);

		for (int i = 0; i < insns.Count; i++) {
			if (!insns[i].IsLabel) continue;
			int firstReal = FindNextRealInstructionIndex(insns, i + 1);
			if (firstReal < 0) continue;

			Ic10Instruction next = insns[firstReal];
			if (!next.Keep && next.Opcode == "j" && next.Args.Count == 1 && next.Args[0].Kind == Ic10OperandKind.LabelRef) {
				string dest = next.Args[0].Text;
				if (!string.Equals(dest, insns[i].LabelName, StringComparison.Ordinal)) {
					redirects[insns[i].LabelName] = dest;
				}
			}
		}

		if (redirects.Count == 0) return false;

		bool changed = false;
		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel || insn.Keep) continue;

			Ic10Operand target = insn.GetBranchTargetOperand();
			if (target == null || target.Kind != Ic10OperandKind.LabelRef) continue;

			string resolved = ResolveRedirectChain(target.Text, redirects);
			if (!string.Equals(resolved, target.Text, StringComparison.Ordinal)) {
				target.Text = resolved;
				changed = true;
			}
		}

		return changed;
	}

	/// <summary>Deletes non-call jumps and conditional branches whose target is the immediately following instruction.</summary>
	public static bool EliminateFallthroughJumps(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		bool changed = false;

		for (int i = insns.Count - 1; i >= 0; i--) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel || insn.Keep || Ic10Isa.IsCall(insn.Opcode)) continue;
			if (!Ic10Isa.IsBranchOrJump(insn.Opcode)) continue;

			Ic10Operand target = insn.GetBranchTargetOperand();
			if (target == null || target.Kind != Ic10OperandKind.LabelRef) continue;

			// Scan consecutive labels immediately following i (do not wrap past EOF to preserve tick semantics).
			bool isFallthrough = false;
			for (int j = i + 1; j < insns.Count && insns[j].IsLabel; j++) {
				if (string.Equals(insns[j].LabelName, target.Text, StringComparison.Ordinal)) {
					isFallthrough = true;
					break;
				}
			}

			if (isFallthrough) {
				insns.RemoveAt(i);
				changed = true;
			}
		}

		return changed;
	}

	/// <summary>Collapses <c>bCOND ... skip; j far; skip:</c> into <c>bINVCOND ... far</c>.</summary>
	public static bool InvertBranchesOverJumps(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		bool changed = false;

		for (int i = 0; i + 2 < insns.Count; i++) {
			Ic10Instruction br = insns[i];
			Ic10Instruction jmp = insns[i + 1];
			if (br.IsLabel || br.Keep || jmp.IsLabel || jmp.Keep) continue;
			if (Ic10Isa.IsCall(br.Opcode)) continue;
			if (!Ic10Isa.InvertedBranches.TryGetValue(br.Opcode, out string inverted)) continue;
			if (jmp.Opcode != "j" || jmp.Args.Count != 1 || jmp.Args[0].Kind != Ic10OperandKind.LabelRef) continue;

			Ic10Operand brTarget = br.GetBranchTargetOperand();
			if (brTarget == null || brTarget.Kind != Ic10OperandKind.LabelRef) continue;

			bool landsAfterJump = false;
			for (int k = i + 2; k < insns.Count && insns[k].IsLabel; k++) {
				if (string.Equals(insns[k].LabelName, brTarget.Text, StringComparison.Ordinal)) {
					landsAfterJump = true;
					break;
				}
			}

			if (!landsAfterJump) continue;

			br.Opcode = Ic10Isa.RelativeToAbsolute(inverted);
			brTarget.Text = jmp.Args[0].Text;
			insns.RemoveAt(i + 1);
			changed = true;
		}

		return changed;
	}

	/// <summary>
	/// Converts 4-instruction <c>beqz/bnez + move + j + else: move + end:</c> diamonds
	/// into a single branchless <c>select</c> instruction.
	/// </summary>
	public static bool ConvertDiamondsToSelect(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> refCounts = Ic10Cfg.CountLabelReferences(insns);
		bool changed = false;

		for (int i = 0; i + 5 < insns.Count; i++) {
			Ic10Instruction br = insns[i];
			Ic10Instruction moveThen = insns[i + 1];
			Ic10Instruction jmpEnd = insns[i + 2];
			Ic10Instruction elseLbl = insns[i + 3];
			Ic10Instruction moveElse = insns[i + 4];

			if (br.IsLabel || br.Keep || moveThen.IsLabel || moveThen.Keep || jmpEnd.IsLabel || jmpEnd.Keep) continue;
			if (!elseLbl.IsLabel || elseLbl.Keep || moveElse.IsLabel || moveElse.Keep) continue;

			bool isBeqz = br.Opcode == "beqz";
			bool isBnez = br.Opcode == "bnez";
			if (!isBeqz && !isBnez) continue;
			if (br.Args.Count != 2 || br.Args[1].Kind != Ic10OperandKind.LabelRef) continue;
			if (!string.Equals(br.Args[1].Text, elseLbl.LabelName, StringComparison.Ordinal)) continue;
			if (!refCounts.TryGetValue(elseLbl.LabelName, out int elseRefs) || elseRefs != 1) continue;

			if (moveThen.Opcode != "move" || moveThen.Args.Count != 2 || !moveThen.Args[0].IsRegister0To15) continue;
			if (moveElse.Opcode != "move" || moveElse.Args.Count != 2 || !moveElse.Args[0].IsRegister0To15) continue;
			if (moveThen.Args[0].RegisterIndex != moveElse.Args[0].RegisterIndex) continue;
			if (!IsScalarValueOperand(br.Args[0]) || !IsScalarValueOperand(moveThen.Args[1]) || !IsScalarValueOperand(moveElse.Args[1])) continue;

			if (jmpEnd.Opcode != "j" || jmpEnd.Args.Count != 1 || jmpEnd.Args[0].Kind != Ic10OperandKind.LabelRef) continue;
			string endLabelName = jmpEnd.Args[0].Text;

			bool hasEndLabel = false;
			for (int k = i + 5; k < insns.Count && insns[k].IsLabel; k++) {
				if (string.Equals(insns[k].LabelName, endLabelName, StringComparison.Ordinal)) {
					hasEndLabel = true;
					break;
				}
			}
			if (!hasEndLabel) continue;

			// select rD cond valIfNonZero valIfZero
			Ic10Operand cond = br.Args[0].Clone();
			Ic10Operand valNonZero = isBeqz ? moveThen.Args[1].Clone() : moveElse.Args[1].Clone();
			Ic10Operand valZero = isBeqz ? moveElse.Args[1].Clone() : moveThen.Args[1].Clone();

			Ic10Instruction selectInsn = new() {
				Opcode = "select",
				Args = new List<Ic10Operand> { moveThen.Args[0].Clone(), cond, valNonZero, valZero },
				Origin = br.Origin
			};

			insns[i] = selectInsn;
			insns.RemoveRange(i + 1, 4);
			changed = true;
		}

		return changed;
	}

	/// <summary>
	/// Inlines non-recursive leaf subroutines (<c>sub: ... j ra</c>) when called once
	/// or when their body is at most 2 instructions and inlining does not grow code size.
	/// </summary>
	public static bool InlineLeafSubroutines(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> totalRefs = Ic10Cfg.CountLabelReferences(insns);
		Dictionary<string, int> jalRefs = new(StringComparer.Ordinal);

		for (int i = 0; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (!insn.IsLabel && insn.Opcode == "jal" && insn.Args.Count == 1 && insn.Args[0].Kind == Ic10OperandKind.LabelRef) {
				string target = insn.Args[0].Text;
				jalRefs.TryGetValue(target, out int count);
				jalRefs[target] = count + 1;
			}
		}

		if (jalRefs.Count == 0) return false;

		// Identify eligible leaf subroutine bodies.
		Dictionary<string, List<Ic10Instruction>> inlineBodies = new(StringComparer.Ordinal);
		for (int i = 0; i < insns.Count; i++) {
			if (!insns[i].IsLabel || insns[i].Keep) continue;
			string subName = insns[i].LabelName;
			if (!jalRefs.TryGetValue(subName, out int callCount) || callCount == 0) continue;
			if (!totalRefs.TryGetValue(subName, out int allRefs) || allRefs != callCount) continue;

			// Ensure control cannot fall through into the subroutine from the preceding instruction.
			if (!PrecededByUnconditionalTerminator(insns, i)) continue;

			if (!TryExtractLeafBody(insns, i, totalRefs, out List<Ic10Instruction> body, out int realCount)) continue;

			// Inline if called once (always shrinks by at least 1 line: j ra) or tiny body that saves/breaks even.
			bool shouldInline = callCount == 1 || (realCount <= 2 && callCount * realCount <= callCount + realCount + 1);
			if (shouldInline) {
				inlineBodies[subName] = body;
			}
		}

		if (inlineBodies.Count == 0) return false;

		bool changed = false;
		for (int i = insns.Count - 1; i >= 0; i--) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel || insn.Keep || insn.Opcode != "jal" || insn.Args.Count != 1 || insn.Args[0].Kind != Ic10OperandKind.LabelRef) {
				continue;
			}
			if (!inlineBodies.TryGetValue(insn.Args[0].Text, out List<Ic10Instruction> body)) {
				continue;
			}

			int id = ++_inlineCounter;
			List<Ic10Instruction> cloned = CloneBodyWithSuffixedLabels(body, "__inl" + id.ToString(CultureInfo.InvariantCulture));
			insns.RemoveAt(i);
			insns.InsertRange(i, cloned);
			changed = true;
		}

		return changed;
	}

	/// <summary>
	/// Hoists identical instructions immediately preceding every unconditional <c>j mergeLbl</c>
	/// into <c>mergeLbl:</c> when all incoming paths to <c>mergeLbl</c> are unconditional jumps.
	/// </summary>
	public static bool MergeTails(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> labelMap = Ic10Cfg.BuildLabelMap(program);
		bool changed = false;

		foreach (KeyValuePair<string, int> kvp in labelMap) {
			string mergeLbl = kvp.Key;
			int lblIdx = kvp.Value;
			if (lblIdx < 0 || lblIdx >= insns.Count || insns[lblIdx].Keep) continue;

			// Never hoist into a program entry label (no real instructions before it),
			// because startup enters at index 0 without passing through any predecessor.
			int firstRealBefore = lblIdx - 1;
			while (firstRealBefore >= 0 && insns[firstRealBefore].IsLabel) firstRealBefore--;
			if (firstRealBefore < 0) continue;

			// Collect all predecessor instruction indices: either immediately before `j mergeLbl`,
			// or (if control falls through into mergeLbl) the real instruction immediately before mergeLbl.
			List<int> predIndicesList = new();
			bool hasFallthrough = lblIdx > 0 && !PrecededByUnconditionalTerminator(insns, lblIdx);
			if (hasFallthrough) {
				int ftIdx = lblIdx - 1;
				while (ftIdx >= 0 && insns[ftIdx].IsLabel) ftIdx--;
				if (ftIdx < 0) continue;
				predIndicesList.Add(ftIdx);
			}

			// Gather every instruction referencing mergeLbl; all must be unconditional `j mergeLbl`.
			bool valid = true;
			for (int i = 0; i < insns.Count; i++) {
				Ic10Instruction insn = insns[i];
				if (insn.IsLabel) continue;
				Ic10Operand target = insn.GetBranchTargetOperand();
				if (target == null || target.Kind != Ic10OperandKind.LabelRef || !string.Equals(target.Text, mergeLbl, StringComparison.Ordinal)) {
					continue;
				}
				if (insn.Keep || insn.Opcode != "j") {
					valid = false;
					break;
				}
				int predIdx = i - 1;
				if (predIdx < 0) {
					valid = false;
					break;
				}
				predIndicesList.Add(predIdx);
			}

			if (!valid || predIndicesList.Count < 2) continue;

			// Verify every predecessor has an identical, hoistable instruction.
			Ic10Instruction template = null;
			HashSet<int> predIndices = new();
			for (int s = 0; s < predIndicesList.Count; s++) {
				int predIdx = predIndicesList[s];
				if (!predIndices.Add(predIdx)) {
					valid = false;
					break;
				}
				Ic10Instruction pred = insns[predIdx];
				if (pred.IsLabel || pred.Keep || Ic10Isa.IsBranchOrJump(pred.Opcode) || pred.Opcode == "hcf") {
					valid = false;
					break;
				}
				if (template == null) {
					template = pred;
				} else if (!InstructionsEqual(template, pred)) {
					valid = false;
					break;
				}
			}

			if (!valid || template == null) continue;

			// Skip if another sibling label shares this block; callers targeting that label must not run the hoisted op.
			if ((lblIdx > 0 && insns[lblIdx - 1].IsLabel) || (lblIdx + 1 < insns.Count && insns[lblIdx + 1].IsLabel)) {
				continue;
			}

			int insertPos = lblIdx + 1;
			Ic10Instruction hoisted = template.Clone();
			insns.Insert(insertPos, hoisted);

			List<int> removeList = new(predIndices);
			removeList.Sort();
			for (int r = removeList.Count - 1; r >= 0; r--) {
				int idx = removeList[r];
				if (idx >= insertPos) idx++;
				insns.RemoveAt(idx);
			}

			changed = true;
			break; // Rebuild label map cleanly on next pass.
		}

		return changed;
	}

	/// <summary>
	/// Size-driven machine outliner: factors repeated contiguous sequences of pure/side-effect
	/// straight-line instructions into a shared <c>__out_N:</c> subroutine when <c>ra</c> is dead
	/// across every occurrence and net line count strictly decreases.
	/// </summary>
	public static bool OutlineRepeatedBlocks(Ic10Program program, int targetMaxLines = 128, int targetOpsPerTick = 128) {
		if (program.HasDynamicJumps || program.Instructions.Count < 10) return false;

		// On high-ROM, base-clock chips (e.g. IC10 512L/128ops, IC20 1024L/128ops), avoid spending
		// precious per-tick cycles on `jal`/`j ra` outlining when code size has comfortable headroom.
		if (targetMaxLines >= 512 && targetOpsPerTick <= 128) {
			int realLines = 0;
			for (int idx = 0; idx < program.Instructions.Count; idx++) {
				if (!program.Instructions[idx].IsLabel) realLines++;
			}
			if (realLines <= (int)(targetMaxLines * 0.85)) {
				return false;
			}
		}

		// Appending a subroutine at EOF is only safe if EOF cannot fall through into it.
		int lastReal = FindLastRealInstructionIndex(program.Instructions);
		if (lastReal < 0 || !IsUnconditionalTerminator(program.Instructions[lastReal])) {
			return false;
		}

		bool outlinedAny = false;
		const uint raMask = 1u << Ic10Isa.RegRa;

		for (int round = 0; round < 4; round++) {
			List<Ic10Instruction> insns = program.Instructions;
			int n = insns.Count;
			Ic10Cfg.LivenessInfo liveness = Ic10Cfg.ComputeLiveness(program);

			bool[] eligible = new bool[n];
			string[] keys = new string[n];
			for (int i = 0; i < n; i++) {
				Ic10Instruction insn = insns[i];
				if (insn.IsLabel || insn.Keep || Ic10Isa.IsBranchOrJump(insn.Opcode) || insn.Opcode == "hcf") continue;
				if ((insn.GetReadMask() & raMask) != 0 || (insn.GetWriteMask() & raMask) != 0) continue;
				if ((liveness.LiveIn[i] & raMask) != 0 || (liveness.LiveOut[i] & raMask) != 0) continue;

				eligible[i] = true;
				keys[i] = BuildInstructionKey(insn);
			}

			int bestSavings = 0;
			int bestLen = 0;
			List<int> bestStarts = null;

			int maxLen = Math.Min(12, n / 2);
			for (int len = maxLen; len >= 3; len--) {
				Dictionary<string, List<int>> buckets = new(StringComparer.Ordinal);
				for (int start = 0; start + len <= n; start++) {
					bool allEligible = true;
					for (int k = 0; k < len; k++) {
						if (!eligible[start + k]) {
							allEligible = false;
							break;
						}
					}
					if (!allEligible) continue;

					StringBuilder sb = new();
					for (int k = 0; k < len; k++) {
						if (k > 0) sb.Append('\n');
						sb.Append(keys[start + k]);
					}
					string sig = sb.ToString();
					if (!buckets.TryGetValue(sig, out List<int> starts)) {
						starts = new List<int>();
						buckets[sig] = starts;
					}
					// Keep only non-overlapping occurrences.
					if (starts.Count == 0 || start >= starts[starts.Count - 1] + len) {
						starts.Add(start);
					}
				}

				foreach (List<int> starts in buckets.Values) {
					int k = starts.Count;
					if (k < 2) continue;
					// Replacing k occurrences of len lines with k `jal` calls + (len + 1) subroutine lines.
					int savings = k * len - (k + len + 1);
					if (savings > bestSavings) {
						bestSavings = savings;
						bestLen = len;
						bestStarts = starts;
					}
				}
			}

			if (bestSavings <= 0 || bestStarts == null) break;

			string subLabel = "__out_" + (++_outlineCounter).ToString(CultureInfo.InvariantCulture);
			List<Ic10Instruction> subBody = new(bestLen + 2) {
				new Ic10Instruction { LabelName = subLabel, Origin = insns[bestStarts[0]].Origin }
			};
			for (int k = 0; k < bestLen; k++) {
				subBody.Add(insns[bestStarts[0] + k].Clone());
			}
			subBody.Add(new Ic10Instruction {
				Opcode = "j",
				Args = new List<Ic10Operand> { Ic10Operand.FromRegister(Ic10Isa.RegRa) },
				Origin = insns[bestStarts[0] + bestLen - 1].Origin
			});

			// Replace occurrences from back to front so earlier indices remain valid.
			for (int s = bestStarts.Count - 1; s >= 0; s--) {
				int start = bestStarts[s];
				Ic10SourceLocation callOrigin = insns[start].Origin;
				insns.RemoveRange(start, bestLen);
				insns.Insert(start, new Ic10Instruction {
					Opcode = "jal",
					Args = new List<Ic10Operand> { Ic10Operand.FromLabel(subLabel) },
					Origin = callOrigin
				});
			}

			insns.AddRange(subBody);
			outlinedAny = true;
		}

		return outlinedAny;
	}

	/// <summary>Removes label pseudo-instructions that are no longer referenced by any branch or jump.</summary>
	public static bool RemoveUnusedLabels(Ic10Program program) {
		List<Ic10Instruction> insns = program.Instructions;
		Dictionary<string, int> refs = Ic10Cfg.CountLabelReferences(insns);
		bool changed = false;

		for (int i = insns.Count - 1; i >= 0; i--) {
			Ic10Instruction insn = insns[i];
			if (!insn.IsLabel || insn.Keep) continue;
			if (!refs.ContainsKey(insn.LabelName)) {
				insns.RemoveAt(i);
				changed = true;
			}
		}

		return changed;
	}

	/// <summary>Returns <c>true</c> if <paramref name="op"/> is the numeric literal zero.</summary>
	private static bool IsLiteralZero(Ic10Operand op) => op.IsNumber && op.NumberValue == 0.0;

	/// <summary>Returns <c>true</c> if <paramref name="op"/> is a numeric literal or register operand.</summary>
	private static bool IsScalarValueOperand(Ic10Operand op) =>
		op.IsNumber || op.Kind == Ic10OperandKind.Register;

	/// <summary>Maps a two-operand zero comparison opcode to its operand-swapped equivalent.</summary>
	private static bool TryFlipZeroComparisonOpcode(string opcode, out string flipped) {
		flipped = opcode switch {
			"beq" => "beqz",
			"bne" => "bnez",
			"blt" => "bgtz",
			"bgt" => "bltz",
			"ble" => "bgez",
			"bge" => "blez",
			"breq" => "breqz",
			"brne" => "brnez",
			"brlt" => "brgtz",
			"brgt" => "brltz",
			"brle" => "brgez",
			"brge" => "brlez",
			"beqal" => "beqzal",
			"bneal" => "bnezal",
			"bltal" => "bgtzal",
			"bgtal" => "bltzal",
			"bleal" => "bgezal",
			"bgeal" => "blezal",
			"seq" => "seqz",
			"sne" => "snez",
			"slt" => "sgtz",
			"sgt" => "sltz",
			"sle" => "sgez",
			"sge" => "slez",
			_ => null
		};
		return flipped != null;
	}

	/// <summary>Returns the index of the next non-label instruction at or after <paramref name="startIndex"/>, or -1.</summary>
	private static int FindNextRealInstructionIndex(List<Ic10Instruction> insns, int startIndex) {
		for (int i = startIndex; i < insns.Count; i++) {
			if (!insns[i].IsLabel) return i;
		}
		return -1;
	}

	/// <summary>Returns the index of the last non-label instruction in <paramref name="insns"/>, or -1.</summary>
	private static int FindLastRealInstructionIndex(List<Ic10Instruction> insns) {
		for (int i = insns.Count - 1; i >= 0; i--) {
			if (!insns[i].IsLabel) return i;
		}
		return -1;
	}

	/// <summary>Returns <c>true</c> if <paramref name="insn"/> unconditionally transfers control.</summary>
	private static bool IsUnconditionalTerminator(Ic10Instruction insn) {
		if (insn.IsLabel) return false;
		return insn.Opcode == "j" || insn.Opcode == "jr" || insn.Opcode == "hcf";
	}

	/// <summary>Returns <c>true</c> if the nearest preceding non-label instruction is an unconditional terminator.</summary>
	private static bool PrecededByUnconditionalTerminator(List<Ic10Instruction> insns, int index) {
		for (int i = index - 1; i >= 0; i--) {
			if (!insns[i].IsLabel) {
				return IsUnconditionalTerminator(insns[i]);
			}
		}
		return false;
	}

	/// <summary>Follows label alias redirections to their terminal target while guarding against cycles.</summary>
	private static string ResolveRedirectChain(string label, Dictionary<string, string> redirects) {
		string cur = label;
		HashSet<string> visited = new(StringComparer.Ordinal);
		while (redirects.TryGetValue(cur, out string next) && visited.Add(cur)) {
			cur = next;
		}
		return cur;
	}

	/// <summary>Extracts the instruction body of a leaf subroutine ending in <c>j ra</c>, if eligible for inlining.</summary>
	private static bool TryExtractLeafBody(
		List<Ic10Instruction> insns,
		int labelIdx,
		Dictionary<string, int> totalRefs,
		out List<Ic10Instruction> body,
		out int realCount) {

		body = null;
		realCount = 0;
		const uint raMask = 1u << Ic10Isa.RegRa;

		int retIdx = -1;
		HashSet<string> internalLabels = new(StringComparer.Ordinal);

		for (int i = labelIdx + 1; i < insns.Count; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.Keep) return false;

			if (insn.IsLabel) {
				internalLabels.Add(insn.LabelName);
				continue;
			}

			if (insn.Opcode == "j" && insn.Args.Count == 1 && insn.Args[0].Kind == Ic10OperandKind.Register && insn.Args[0].RegisterIndex == Ic10Isa.RegRa) {
				retIdx = i;
				break;
			}

			if (Ic10Isa.IsCall(insn.Opcode)) return false;
			if ((insn.GetReadMask() & raMask) != 0 || (insn.GetWriteMask() & raMask) != 0) return false;

			realCount++;
			if (realCount > 24) return false;
		}

		if (retIdx < 0) return false;

		// Ensure internal labels are only referenced from inside this body, and all jumps stay inside.
		Dictionary<string, int> internalRefCounts = new(StringComparer.Ordinal);
		for (int i = labelIdx + 1; i < retIdx; i++) {
			Ic10Instruction insn = insns[i];
			if (insn.IsLabel) continue;
			Ic10Operand target = insn.GetBranchTargetOperand();
			if (target != null) {
				if (target.Kind != Ic10OperandKind.LabelRef || !internalLabels.Contains(target.Text)) {
					return false;
				}
				internalRefCounts.TryGetValue(target.Text, out int c);
				internalRefCounts[target.Text] = c + 1;
			}
		}

		foreach (string internalLbl in internalLabels) {
			totalRefs.TryGetValue(internalLbl, out int allCount);
			internalRefCounts.TryGetValue(internalLbl, out int localCount);
			if (allCount != localCount) return false;
		}

		body = new List<Ic10Instruction>(retIdx - labelIdx - 1);
		for (int i = labelIdx + 1; i < retIdx; i++) {
			body.Add(insns[i]);
		}
		return true;
	}

	/// <summary>Clones a subroutine body while suffixing any internal labels to avoid collisions.</summary>
	private static List<Ic10Instruction> CloneBodyWithSuffixedLabels(List<Ic10Instruction> body, string suffix) {
		HashSet<string> localLabels = new(StringComparer.Ordinal);
		for (int i = 0; i < body.Count; i++) {
			if (body[i].IsLabel) localLabels.Add(body[i].LabelName);
		}

		List<Ic10Instruction> cloned = new(body.Count);
		for (int i = 0; i < body.Count; i++) {
			Ic10Instruction copy = body[i].Clone();
			if (copy.IsLabel) {
				copy.LabelName += suffix;
			} else {
				for (int a = 0; a < copy.Args.Count; a++) {
					if (copy.Args[a].Kind == Ic10OperandKind.LabelRef && localLabels.Contains(copy.Args[a].Text)) {
						copy.Args[a].Text += suffix;
					}
				}
			}
			cloned.Add(copy);
		}
		return cloned;
	}

	/// <summary>Returns <c>true</c> when two non-label instructions have identical opcodes and operands.</summary>
	private static bool InstructionsEqual(Ic10Instruction a, Ic10Instruction b) {
		if (!string.Equals(a.Opcode, b.Opcode, StringComparison.Ordinal)) return false;
		if (a.Args.Count != b.Args.Count) return false;
		for (int i = 0; i < a.Args.Count; i++) {
			if (!a.Args[i].ValueEquals(b.Args[i])) return false;
		}
		return true;
	}

	/// <summary>Builds a canonical string key for value/instruction deduplication.</summary>
	private static string BuildInstructionKey(Ic10Instruction insn) {
		StringBuilder sb = new(insn.Opcode);
		for (int i = 0; i < insn.Args.Count; i++) {
			sb.Append('\t');
			Ic10Operand op = insn.Args[i];
			sb.Append((int)op.Kind);
			sb.Append(':');
			if (op.Kind == Ic10OperandKind.Register) {
				sb.Append(op.RegisterIndex);
				sb.Append(op.Suffix);
			} else if (op.Kind == Ic10OperandKind.Number) {
				sb.Append(BitConverter.DoubleToInt64Bits(op.NumberValue));
			} else {
				sb.Append(op.Text);
			}
		}
		return sb.ToString();
	}
}
