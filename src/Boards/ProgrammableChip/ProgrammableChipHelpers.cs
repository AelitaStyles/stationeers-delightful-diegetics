// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using DelightfulDiegetics.Boards.Ic10;
using DelightfulDiegetics.Compat;
using Stationeers.Compiler;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Boards;

/// <summary>Result of evaluating the selected chip's compile or runtime error state.</summary>
internal readonly struct ChipErrorInfo {
	public readonly bool HasError;
	public readonly int RawLine;
	public readonly string Label;
	public readonly Ic10SourceLocation? Location;

	public ChipErrorInfo(bool hasError, int rawLine, string label, Ic10SourceLocation? location) {
		HasError = hasError;
		RawLine = rawLine;
		Label = label;
		Location = location;
	}
}

/// <summary>Result of evaluating the current buffer's compile budget and syntax validation.</summary>
internal readonly struct EditorBudgetSnapshot {
	public readonly bool CompileSuccess;
	public readonly string BudgetText;
	public readonly Color BudgetColor;
	public readonly string StatusToast;
	public readonly float StatusToastDuration;
	public readonly int SyntaxErrorLine;
	public readonly Ic10SourceMap SourceMap;

	public EditorBudgetSnapshot(
		bool compileSuccess,
		string budgetText,
		Color budgetColor,
		string statusToast,
		float statusToastDuration,
		int syntaxErrorLine,
		Ic10SourceMap sourceMap
	) {
		CompileSuccess = compileSuccess;
		BudgetText = budgetText;
		BudgetColor = budgetColor;
		StatusToast = statusToast;
		StatusToastDuration = statusToastDuration;
		SyntaxErrorLine = syntaxErrorLine;
		SourceMap = sourceMap;
	}
}

/// <summary>
/// Runtime compilation, sourcemap caching, enum folding, chip flashing, and housing pin helpers
/// for <see cref="ProgrammableChipMotherboardAdapter"/>.
/// </summary>
internal static class ProgrammableChipRuntimeHelper {
	private static readonly Dictionary<long, Ic10SourceMap> SessionSourceMaps = new();

	/// <summary>Clears cached per-chip session sourcemaps and virtual folders on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		SessionSourceMaps.Clear();
		Ic10ScriptLibrary.ClearSessionFolders();
	}

	/// <summary>Compiles <paramref name="source"/> with library include resolution and runtime enum folding.</summary>
	public static Ic10CompileResult CompileBuffer(
		string source,
		string bufferName,
		bool minify,
		bool aggressive,
		ProgrammableChip chip,
		List<Ic10ScriptEntry> cachedScripts
	) {
		Ic10ChipProfile profile = Ic10ChipLimitsApi.GetChipProfile(chip);
		return Ic10Compiler.Compile(
			source,
			rootFileName: bufferName,
			profile: profile,
			minify: minify,
			includeResolver: path => Ic10ScriptLibrary.ResolveInclude(cachedScripts, path),
			enumResolver: ProgrammableChipEnumLookup.ResolveRuntimeEnum,
			aggressive: aggressive
		);
	}

	/// <summary>Evaluates buffer line/byte/op budget and static lint diagnostics in fast preview mode.</summary>
	public static EditorBudgetSnapshot EvaluateBudget(
		string source,
		string bufferName,
		bool minify,
		ProgrammableChip chip,
		List<Ic10ScriptEntry> cachedScripts
	) {
		Ic10ChipProfile profile = Ic10ChipLimitsApi.GetChipProfile(chip);
		Ic10CompileResult compiled = Ic10Compiler.Compile(
			source,
			rootFileName: bufferName,
			profile: profile,
			minify: minify,
			includeResolver: path => Ic10ScriptLibrary.ResolveInclude(cachedScripts, path),
			enumResolver: ProgrammableChipEnumLookup.ResolveRuntimeEnum,
			aggressive: false
		);

		if (!compiled.Success) {
			return new EditorBudgetSnapshot(
				false, "COMPILE ERR", ScreenTheme.VariantDanger, compiled.ErrorMessage, 4f, -1, null);
		}

		ProgrammableChipLintHelper.SelectPrimaryDiagnostic(source, bufferName, profile, out int synErrLine, out string synErrMsg);

		int rawLines = Ic10SyntaxHighlighter.CountLines(source);
		string delta = minify && compiled.LineCount != rawLines
			? $"MIN {rawLines}->{compiled.LineCount}/{profile.MaxLines}L"
			: $"{compiled.LineCount}/{profile.MaxLines}L";
		bool opsOver = compiled.EstimatedMaxOpsPerTick > profile.OpsPerTick;
		string opsWarn = opsOver ? $"  !{compiled.EstimatedMaxOpsPerTick}/{profile.OpsPerTick}op" : string.Empty;
		string budgetText = $"{delta}  {compiled.ByteCount}/{profile.MaxBytes}B{opsWarn}";
		bool over = compiled.LineCount > profile.MaxLines || compiled.ByteCount > profile.MaxBytes;
		Color budgetColor = ResolveBudgetColor(over, opsOver);

		return new EditorBudgetSnapshot(
			true, budgetText, budgetColor, synErrMsg, synErrMsg != null ? 3f : 0f, synErrLine, compiled.SourceMap);
	}

	/// <summary>Flashes aggressively compiled code to <paramref name="holder"/> and returns a status toast message.</summary>
	public static string ExportToHolder(
		ICircuitHolder holder,
		ProgrammableChip chip,
		string source,
		string bufferName,
		bool minify,
		List<Ic10ScriptEntry> cachedScripts,
		out Ic10SourceMap sourceMap
	) {
		sourceMap = null;
		Ic10CompileResult compiled = CompileBuffer(source, bufferName, minify, aggressive: true, chip, cachedScripts);
		if (!compiled.Success) {
			return compiled.ErrorMessage;
		}

		holder.SetSourceCode(compiled.Code);
		holder.LastEditedBy = InventoryManager.ParentBrain?.ClientId ?? 0;
		if (!string.IsNullOrEmpty(compiled.Code)) {
			Achievements.AchieveSomeAssemblyRequired();
		}

		sourceMap = compiled.SourceMap;
		if (chip != null && sourceMap != null) {
			SessionSourceMaps[chip.ReferenceId] = sourceMap;
		}

		Ic10ChipLimitsApi.GetChipLimits(chip, out int maxLines, out int maxBytes);
		if (compiled.LineCount > maxLines || compiled.ByteCount > maxBytes) {
			string code = Ic10ChipLimitsApi.GetShortCode(chip);
			return $"Over {code} limit: {compiled.LineCount}/{maxLines}L, {compiled.ByteCount}/{maxBytes}B";
		}
		return $"Exported {compiled.LineCount}L ({compiled.ByteCount}B)";
	}

	/// <summary>Inspects <paramref name="chip"/> for active compile or runtime errors and resolves sourcemaps.</summary>
	public static ChipErrorInfo EvaluateChipError(ProgrammableChip chip) {
		if (chip == null) {
			return default;
		}
		bool hasCompileErr = chip.CompilationError;
		bool hasRuntimeErr = chip._ErrorType != ProgrammableChipException.ICExceptionType.None;
		if (!hasCompileErr && !hasRuntimeErr) {
			return default;
		}

		int rawLine = hasCompileErr ? chip.CompileErrorLineNumber : chip._ErrorLineNumber;
		string errName = hasCompileErr ? chip.CompileErrorType.ToString() : chip.ErrorTypeString;
		string label = $"ERR L{rawLine}: {errName}";
		Ic10SourceLocation? loc = null;

		if (SessionSourceMaps.TryGetValue(chip.ReferenceId, out Ic10SourceMap map) && map.TryResolve(rawLine, out Ic10SourceLocation resolved)) {
			loc = resolved;
			label = $"ERR L{rawLine} -> {resolved}";
		}
		return new ChipErrorInfo(true, rawLine, label, loc);
	}

	/// <summary>Attempts to resolve a raw chip line number via session or last-compiled sourcemaps.</summary>
	public static bool TryResolveLine(ProgrammableChip chip, Ic10SourceMap fallbackMap, int rawLine, out Ic10SourceLocation loc) {
		Ic10SourceMap map = (chip != null && SessionSourceMaps.TryGetValue(chip.ReferenceId, out Ic10SourceMap chipMap))
			? chipMap
			: fallbackMap;
		if (map != null && map.TryResolve(rawLine, out loc)) {
			return true;
		}
		loc = default;
		return false;
	}

	/// <summary>Formats the compiled IC10 output with numbered syntax-highlighted lines.</summary>
	public static string BuildCompiledOutputMarkup(Ic10CompileResult compiled) {
		if (!compiled.Success) {
			return $"<color=#E06C6C># Error:\n# {compiled.ErrorMessage}</color>";
		}
		string highlighted = Ic10SyntaxHighlighter.Highlight(compiled.Code, allowLongStrings: Vt10Compat.IsInstalled);
		string[] lines = highlighted.Split('\n');
		StringBuilder sb = new(highlighted.Length + lines.Length * 24);
		sb.Append("<mspace=0.60em>");
		for (int i = 0; i < lines.Length; i++) {
			if (i > 0) {
				sb.Append('\n');
			}
			sb.Append("<color=#7A808A>").Append((i + 1).ToString().PadLeft(3)).Append(" </color>").Append(lines[i]);
		}
		sb.Append("</mspace>");
		return sb.ToString();
	}

	private static Color ResolveBudgetColor(bool overLimit, bool opsOver) {
		if (overLimit) {
			return ScreenTheme.VariantDanger;
		}
		return opsOver ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
	}
}

/// <summary>Selects the primary live linter diagnostic for the diegetic IC10 editor.</summary>
internal static class ProgrammableChipLintHelper {
	public static void SelectPrimaryDiagnostic(
		string source,
		string bufferName,
		Ic10ChipProfile profile,
		out int errorLineZeroBased,
		out string message
	) {
		errorLineZeroBased = -1;
		message = null;
		List<Ic10Diagnostic> diagnostics = Ic10Linter.Lint(
			source,
			bufferName,
			profile,
			includeBudgetChecks: false,
			allowLongStrings: Vt10Compat.IsInstalled
		);
		if (diagnostics == null || diagnostics.Count == 0) {
			return;
		}
		Ic10Diagnostic chosen = null;
		for (int i = 0; i < diagnostics.Count; i++) {
			Ic10Diagnostic diag = diagnostics[i];
			if (diag.Severity == Ic10DiagnosticSeverity.Error) {
				chosen = diag;
				break;
			}
			chosen ??= diag.Severity == Ic10DiagnosticSeverity.Warning ? diag : null;
		}
		if (chosen != null) {
			errorLineZeroBased = Math.Max(0, chosen.Line - 1);
			message = $"L{chosen.Line}: {chosen.Message}";
		}
	}
}

/// <summary>
/// Resolves runtime Stationeers IC10 enum names for compile-time constant folding.
/// </summary>
internal static class ProgrammableChipEnumLookup {
	private static Dictionary<string, int> _runtimeEnumLookup;

	/// <summary>Resolves a prefixed or bare Stationeers enum constant name to its integer value.</summary>
	public static int? ResolveRuntimeEnum(string name) {
		if (string.IsNullOrEmpty(name)) {
			return null;
		}
		if (name.IndexOf('.') > 0 && ProgrammableChip.InternalEnums != null) {
			return ResolvePrefixedEnum(name);
		}
		_runtimeEnumLookup ??= BuildRuntimeEnumLookup();
		return _runtimeEnumLookup.TryGetValue(name, out int value) ? value : (int?)null;
	}

	private static int? ResolvePrefixedEnum(string name) {
		bool isSet = false;
		int enumVal = 0;
		for (int i = 0; i < ProgrammableChip.InternalEnums.Count; i++) {
			ProgrammableChip.InternalEnums[i].Execute(ref isSet, ref enumVal, name, InstructionInclude.Enum);
			if (isSet) {
				return enumVal;
			}
		}
		return null;
	}

	private static Dictionary<string, int> BuildRuntimeEnumLookup() {
		Dictionary<string, int> lookup = new(StringComparer.Ordinal);
		HashSet<string> ambiguous = new(StringComparer.Ordinal);
		Type[] enumTypes = {
			typeof(LogicType),
			typeof(LogicSlotType),
			typeof(LogicBatchMethod),
			typeof(LogicReagentMode)
		};

		for (int t = 0; t < enumTypes.Length; t++) {
			RegisterEnumType(enumTypes[t], lookup, ambiguous);
		}
		return lookup;
	}

	private static void RegisterEnumType(Type enumType, Dictionary<string, int> lookup, HashSet<string> ambiguous) {
		Array values = Enum.GetValues(enumType);
		for (int i = 0; i < values.Length; i++) {
			object raw = values.GetValue(i);
			string key = Enum.GetName(enumType, raw);
			if (string.IsNullOrEmpty(key) || ambiguous.Contains(key)) {
				continue;
			}
			int intVal = Convert.ToInt32(raw);
			if (!lookup.TryGetValue(key, out int existing)) {
				lookup[key] = intVal;
			} else if (existing != intVal) {
				lookup.Remove(key);
				ambiguous.Add(key);
			}
		}
	}
}

/// <summary>
/// Circuit holder lookup, pin-legend formatting, quick-save, and confirmation helpers for
/// <see cref="ProgrammableChipMotherboardAdapter"/>.
/// </summary>
internal static class ProgrammableChipHolderHelper {
	/// <summary>Returns the currently selected <see cref="ICircuitHolder"/> on <paramref name="board"/>.</summary>
	public static ICircuitHolder GetSelectedCircuitHolder(ProgrammableChipMotherboard board) {
		if (board?._circuitHolders == null || board._circuitHolders.Count == 0) {
			return null;
		}
		int idx = board._dropdown != null ? board._dropdown.SelectedIndex : 0;
		return idx >= 0 && idx < board._circuitHolders.Count ? board._circuitHolders[idx] : null;
	}

	/// <summary>Returns the inserted <see cref="ProgrammableChip"/> for the selected holder on <paramref name="board"/>.</summary>
	public static ProgrammableChip GetSelectedChip(ProgrammableChipMotherboard board) =>
		CircuitHolderHelper.GetChip(GetSelectedCircuitHolder(board));

	/// <summary>Formats the <c>d0..d5</c> pin legend string for a <see cref="CircuitHousing"/>.</summary>
	public static string FormatPinLegend(CircuitHousing housing) {
		StringBuilder sb = new(160);
		for (int i = 0; i < housing.Devices.Length; i++) {
			if (i > 0) {
				sb.Append("  ");
			}
			string name = housing.Devices[i] is Thing t ? t.DisplayName : "-";
			if (name.Length > 14) {
				name = name.Substring(0, 13) + ".";
			}
			sb.Append($"d{i}:{name}");
		}
		return sb.ToString();
	}

	/// <summary>Builds a change-detection signature for the connected circuit holders list.</summary>
	public static string BuildHoldersSignature(StringBuilder sb, List<ICircuitHolder> holders, int selectedIndex) {
		sb.Clear();
		sb.Append(selectedIndex).Append('|');
		if (holders == null) {
			return sb.ToString();
		}
		for (int i = 0; i < holders.Count; i++) {
			Thing t = holders[i] as Thing;
			bool hasChip = CircuitHolderHelper.GetChip(holders[i]) != null;
			sb.Append(t != null ? t.ReferenceId : -1L)
				.Append(':').Append(t != null ? t.DisplayName : string.Empty)
				.Append(':').Append(hasChip ? '1' : '0').Append(',');
		}
		return sb.ToString();
	}

	/// <summary>Formats a single dropdown option label for a circuit holder.</summary>
	public static string FormatHolderOption(ICircuitHolder holder, int index) {
		string name = holder is Thing t ? t.DisplayName : $"Chip {index + 1}";
		return CircuitHolderHelper.GetChip(holder) != null ? name : name + " [Empty]";
	}

	/// <summary>Saves <paramref name="code"/> back into the existing script directory, returning a status message.</summary>
	public static bool TryQuickSave(
		List<Ic10ScriptEntry> scripts,
		string dirName,
		string code,
		out bool missingEntry,
		out string statusMessage
	) {
		Ic10ScriptEntry existing = FindScriptByDir(scripts, dirName);
		if (existing == null) {
			missingEntry = true;
			statusMessage = null;
			return false;
		}
		missingEntry = false;
		if (!Ic10ScriptLibrary.SaveScript(
			existing.FullTitle, code, existing.DirectoryName, out _, out string error,
			existingDescription: existing.Description, existingAuthor: existing.Author)) {
			statusMessage = error;
			return false;
		}
		statusMessage = $"Saved {existing.DisplayName}";
		return true;
	}

	private static Ic10ScriptEntry FindScriptByDir(List<Ic10ScriptEntry> scripts, string dirName) {
		for (int i = 0; i < scripts.Count; i++) {
			if (scripts[i].DirectoryName == dirName) {
				return scripts[i];
			}
		}
		return null;
	}
}
