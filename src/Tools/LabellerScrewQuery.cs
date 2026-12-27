// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// One selectable device (or <c>[CLEAR]</c>) entry displayed in the Labeller monochrome LCD screw picker.
/// </summary>
internal readonly struct ScrewDeviceOption {
	/// <summary>Network/world ReferenceId of the target <c>Thing</c>, or <c>0</c> for <see cref="IsClearOption"/>.</summary>
	public readonly long ReferenceId;

	/// <summary>Prefab hash of the target device (used for batch type deduplication).</summary>
	public readonly int PrefabHash;

	/// <summary>Visible label shown in the picker list.</summary>
	public readonly string DisplayName;

	/// <summary>Underlying prefab display name used as a secondary search token.</summary>
	public readonly string PrefabName;

	/// <summary>Euclidean distance in metres from the player when the picker opened.</summary>
	public readonly float DistanceMetres;

	/// <summary><c>true</c> when this entry clears the screw instead of assigning a device.</summary>
	public readonly bool IsClearOption;

	/// <summary><c>true</c> when this entry matches the device or type currently assigned to the screw.</summary>
	public readonly bool IsCurrent;

	/// <summary>Initialises a selectable device screw option.</summary>
	public ScrewDeviceOption(
		long referenceId,
		int prefabHash,
		string displayName,
		string prefabName,
		float distanceMetres,
		bool isClearOption = false,
		bool isCurrent = false
	) {
		ReferenceId = referenceId;
		PrefabHash = prefabHash;
		DisplayName = displayName ?? string.Empty;
		PrefabName = prefabName ?? string.Empty;
		DistanceMetres = distanceMetres;
		IsClearOption = isClearOption;
		IsCurrent = isCurrent;
	}
}

/// <summary>
/// Pure-logic sorting, deduplication, multi-token filtering, and distance formatting for the
/// Labeller device screw picker.
/// </summary>
internal static class LabellerScrewQuery {
	/// <summary>
	/// Deduplicates type-mode candidates by <see cref="ScrewDeviceOption.PrefabHash"/> (keeping the
	/// closest instance), sorts ascending by distance from the player (tie-breaking by name then ID),
	/// and appends a <c>[CLEAR]</c> entry when <paramref name="canClear"/> is <c>true</c>.
	/// </summary>
	public static List<ScrewDeviceOption> BuildSortedOptions(
		IReadOnlyList<ScrewDeviceOption> rawCandidates,
		bool deduplicateByPrefab,
		bool canClear
	) {
		List<ScrewDeviceOption> result = new();
		if (rawCandidates != null && rawCandidates.Count > 0) {
			if (deduplicateByPrefab) {
				CollectClosestByPrefab(rawCandidates, result);
			} else {
				for (int i = 0; i < rawCandidates.Count; i++) {
					result.Add(rawCandidates[i]);
				}
			}
			result.Sort(CompareByDistanceThenName);
			if (!deduplicateByPrefab) {
				DisambiguateDuplicateNames(result);
			}
		}

		if (canClear) {
			result.Add(new ScrewDeviceOption(0L, 0, "[CLEAR]", string.Empty, float.PositiveInfinity, isClearOption: true));
		}
		return result;
	}

	/// <summary>
	/// Filters <paramref name="options"/> using space-separated case-insensitive substrings matched
	/// against both <see cref="ScrewDeviceOption.DisplayName"/> and <see cref="ScrewDeviceOption.PrefabName"/>.
	/// </summary>
	public static List<ScrewDeviceOption> Filter(IReadOnlyList<ScrewDeviceOption> options, string query) {
		List<ScrewDeviceOption> filtered = new();
		if (options == null || options.Count == 0) {
			return filtered;
		}
		if (string.IsNullOrWhiteSpace(query)) {
			for (int i = 0; i < options.Count; i++) {
				filtered.Add(options[i]);
			}
			return filtered;
		}

		string[] tokens = query.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < options.Count; i++) {
			if (MatchesAllTokens(options[i], tokens)) {
				filtered.Add(options[i]);
			}
		}
		return filtered;
	}

	/// <summary>
	/// Returns the initial highlight index for <paramref name="options"/>: the currently assigned
	/// option when present, <c>0</c> otherwise, or <c>-1</c> if the list is empty.
	/// </summary>
	public static int FindInitialSelectionIndex(IReadOnlyList<ScrewDeviceOption> options) {
		if (options == null || options.Count == 0) {
			return -1;
		}
		for (int i = 0; i < options.Count; i++) {
			if (options[i].IsCurrent) {
				return i;
			}
		}
		return 0;
	}

	/// <summary>Formats a distance in metres into a compact metric readout (e.g. <c>2.4m</c>, <c>18m</c>, <c>1.2km</c>).</summary>
	public static string FormatDistance(float metres) => UnitFormatting.FormatDistanceCompact(metres);

	private static void DisambiguateDuplicateNames(List<ScrewDeviceOption> options) {
		Dictionary<string, int> nameCounts = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < options.Count; i++) {
			string key = options[i].DisplayName;
			nameCounts[key] = nameCounts.TryGetValue(key, out int count) ? count + 1 : 1;
		}

		for (int i = 0; i < options.Count; i++) {
			ScrewDeviceOption opt = options[i];
			if (!nameCounts.TryGetValue(opt.DisplayName, out int count) || count <= 1) {
				continue;
			}
			if (!string.IsNullOrEmpty(opt.PrefabName)
				&& !string.Equals(opt.DisplayName, opt.PrefabName, StringComparison.OrdinalIgnoreCase)) {
				options[i] = new ScrewDeviceOption(
					opt.ReferenceId,
					opt.PrefabHash,
					$"{opt.DisplayName} ({opt.PrefabName})",
					opt.PrefabName,
					opt.DistanceMetres,
					opt.IsClearOption,
					opt.IsCurrent
				);
			}
		}
	}

	private static void CollectClosestByPrefab(IReadOnlyList<ScrewDeviceOption> raw, List<ScrewDeviceOption> output) {
		Dictionary<int, int> indexByHash = new();
		for (int i = 0; i < raw.Count; i++) {
			ScrewDeviceOption entry = raw[i];
			if (!indexByHash.TryGetValue(entry.PrefabHash, out int existingIdx)) {
				indexByHash[entry.PrefabHash] = output.Count;
				output.Add(entry);
				continue;
			}
			ScrewDeviceOption existing = output[existingIdx];
			bool isCurrent = existing.IsCurrent || entry.IsCurrent;
			ScrewDeviceOption winner = entry.DistanceMetres < existing.DistanceMetres ? entry : existing;
			if (winner.IsCurrent != isCurrent) {
				winner = new ScrewDeviceOption(
					winner.ReferenceId,
					winner.PrefabHash,
					winner.DisplayName,
					winner.PrefabName,
					winner.DistanceMetres,
					winner.IsClearOption,
					isCurrent
				);
			}
			output[existingIdx] = winner;
		}
	}

	private static int CompareByDistanceThenName(ScrewDeviceOption a, ScrewDeviceOption b) {
		int distCmp = a.DistanceMetres.CompareTo(b.DistanceMetres);
		if (distCmp != 0) {
			return distCmp;
		}
		int nameCmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
		if (nameCmp != 0) {
			return nameCmp;
		}
		return a.ReferenceId.CompareTo(b.ReferenceId);
	}

	private static bool MatchesAllTokens(ScrewDeviceOption option, string[] tokens) {
		for (int t = 0; t < tokens.Length; t++) {
			string token = tokens[t];
			bool inDisplay = option.DisplayName.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
			bool inPrefab = option.PrefabName.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
			if (!inDisplay && !inPrefab) {
				return false;
			}
		}
		return true;
	}
}
