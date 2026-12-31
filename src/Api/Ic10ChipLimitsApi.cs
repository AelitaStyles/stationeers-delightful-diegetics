// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.UI;
using Stationeers.Compiler;
using UnityEngine;

namespace DelightfulDiegetics;

/// <summary>
/// Public registration API allowing third-party microprocessor mods to declare per-chip line,
/// byte, stack, and clock-speed limits for Delightful Diegetics' diegetic IC10 editor, live budget
/// counter, static validator, and optimising compiler.
/// Designed with primitive parameters so companion mods can invoke it directly or via soft reflection
/// without taking a compile-time dependency on Delightful Diegetics.
/// </summary>
public static class Ic10ChipLimitsApi {
	/// <summary>Default vanilla IC10 stack capacity (512 slots).</summary>
	public const int DefaultStackSize = 512;

	/// <summary>Default vanilla IC10 execution budget (128 instructions per tick).</summary>
	public const int DefaultOpsPerTick = CircuitHousing.RUN_COUNT;

	/// <summary>Registered hardware limits for a microprocessor prefab.</summary>
	private readonly struct ChipLimitEntry {
		public readonly int MaxLines;
		public readonly int MaxBytes;
		public readonly int StackSize;
		public readonly int OpsPerTick;
		public readonly string ShortCode;

		/// <summary>Creates a chip limit entry with the specified resource budgets.</summary>
		public ChipLimitEntry(int maxLines, int maxBytes, int stackSize, int opsPerTick, string shortCode) {
			MaxLines = maxLines;
			MaxBytes = maxBytes;
			StackSize = stackSize;
			OpsPerTick = opsPerTick;
			ShortCode = shortCode;
		}
	}

	private static readonly ConcurrentDictionary<string, ChipLimitEntry> ByPrefabName = new(StringComparer.Ordinal);
	private static readonly ConcurrentDictionary<int, ChipLimitEntry> ByPrefabHash = new();

	/// <summary>
	/// Registers or updates the line and byte limits for <paramref name="prefabName"/>,
	/// using vanilla defaults for stack size (512) and execution speed (128 ops/tick).
	/// </summary>
	public static void RegisterChipLimits(string prefabName, int maxLines, int maxBytes, string shortCode = null) {
		RegisterChipLimits(prefabName, maxLines, maxBytes, DefaultStackSize, DefaultOpsPerTick, shortCode);
	}

	/// <summary>
	/// Registers or updates the line, byte, and stack limits for <paramref name="prefabName"/>,
	/// using the vanilla default execution speed (128 ops/tick).
	/// </summary>
	public static void RegisterChipLimits(
		string prefabName,
		int maxLines,
		int maxBytes,
		int stackSize,
		string shortCode = null
	) {
		RegisterChipLimits(prefabName, maxLines, maxBytes, stackSize, DefaultOpsPerTick, shortCode);
	}

	/// <summary>
	/// Registers or updates the full hardware profile (lines, bytes, stack, ops/tick) for <paramref name="prefabName"/>.
	/// </summary>
	public static void RegisterChipLimits(
		string prefabName,
		int maxLines,
		int maxBytes,
		int stackSize,
		int opsPerTick,
		string shortCode = null
	) {
		if (string.IsNullOrEmpty(prefabName) || maxLines <= 0 || maxBytes <= 0 || stackSize <= 0 || opsPerTick <= 0) {
			return;
		}

		ChipLimitEntry entry = new(maxLines, maxBytes, stackSize, opsPerTick, string.IsNullOrEmpty(shortCode) ? null : shortCode);
		ByPrefabName[prefabName] = entry;
		ByPrefabHash[Animator.StringToHash(prefabName)] = entry;
	}

	/// <summary>
	/// Removes any registered limits for <paramref name="prefabName"/>.
	/// </summary>
	public static bool UnregisterChipLimits(string prefabName) {
		if (string.IsNullOrEmpty(prefabName)) {
			return false;
		}

		bool removedName = ByPrefabName.TryRemove(prefabName, out _);
		bool removedHash = ByPrefabHash.TryRemove(Animator.StringToHash(prefabName), out _);
		return removedName || removedHash;
	}

	/// <summary>
	/// Attempts to resolve registered limits for <paramref name="chip"/>.
	/// </summary>
	public static bool TryGetChipLimits(
		ProgrammableChip chip,
		out int maxLines,
		out int maxBytes,
		out int stackSize,
		out int opsPerTick,
		out string shortCode
	) {
		if (chip != null) {
			if (ByPrefabHash.TryGetValue(chip.PrefabHash, out ChipLimitEntry byHash)) {
				maxLines = byHash.MaxLines;
				maxBytes = byHash.MaxBytes;
				stackSize = byHash.StackSize;
				opsPerTick = byHash.OpsPerTick;
				shortCode = byHash.ShortCode;
				return true;
			}
			if (!string.IsNullOrEmpty(chip.PrefabName) && ByPrefabName.TryGetValue(chip.PrefabName, out ChipLimitEntry byName)) {
				maxLines = byName.MaxLines;
				maxBytes = byName.MaxBytes;
				stackSize = byName.StackSize;
				opsPerTick = byName.OpsPerTick;
				shortCode = byName.ShortCode;
				return true;
			}
		}

		maxLines = 0;
		maxBytes = 0;
		stackSize = 0;
		opsPerTick = 0;
		shortCode = null;
		return false;
	}

	/// <summary>
	/// Resolves the effective line and byte budgets for <paramref name="chip"/>.
	/// </summary>
	public static void GetChipLimits(ProgrammableChip chip, out int maxLines, out int maxBytes) {
		GetChipLimits(chip, out maxLines, out maxBytes, out _, out _);
	}

	/// <summary>
	/// Resolves the effective line, byte, and stack budgets for <paramref name="chip"/>.
	/// </summary>
	public static void GetChipLimits(ProgrammableChip chip, out int maxLines, out int maxBytes, out int stackSize) {
		GetChipLimits(chip, out maxLines, out maxBytes, out stackSize, out _);
	}

	/// <summary>
	/// Resolves the full hardware budgets for <paramref name="chip"/>, falling back to vanilla
	/// limits and <see cref="ProgrammableChip.GetStackSize"/> when unregistered.
	/// </summary>
	public static void GetChipLimits(
		ProgrammableChip chip,
		out int maxLines,
		out int maxBytes,
		out int stackSize,
		out int opsPerTick
	) {
		if (TryGetChipLimits(chip, out maxLines, out maxBytes, out stackSize, out opsPerTick, out _)) {
			return;
		}

		maxLines = InputSourceCode.MAX_LINES;
		maxBytes = InputSourceCode.MAX_FILE_SIZE;
		int liveStack = chip != null ? chip.GetStackSize() : 0;
		stackSize = liveStack > 0 ? liveStack : DefaultStackSize;
		opsPerTick = DefaultOpsPerTick;
	}

	/// <summary>
	/// Returns the registered short model code (e.g. <c>IC08</c>, <c>IC1X</c>) for <paramref name="chip"/>,
	/// or <c>"IC10"</c> if unregistered.
	/// </summary>
	public static string GetShortCode(ProgrammableChip chip) {
		if (TryGetChipLimits(chip, out _, out _, out _, out _, out string code) && !string.IsNullOrEmpty(code)) {
			return code;
		}
		return "IC10";
	}

	/// <summary>
	/// Returns a shared <see cref="Ic10ChipProfile"/> populated from the effective limits for <paramref name="chip"/>.
	/// </summary>
	internal static Ic10ChipProfile GetChipProfile(ProgrammableChip chip) {
		GetChipLimits(chip, out int maxLines, out int maxBytes, out int stackSize, out int opsPerTick);
		return new Ic10ChipProfile(GetShortCode(chip), maxLines, maxBytes, opsPerTick, stackSize);
	}

	/// <summary>Clears all registered chip limits on plugin shutdown.</summary>
	internal static void Clear() {
		ByPrefabName.Clear();
		ByPrefabHash.Clear();
	}
}
