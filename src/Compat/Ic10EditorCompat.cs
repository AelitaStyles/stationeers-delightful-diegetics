// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Cached soft-reflection detector for <c>StationeersIC10Editor</c> (zero compile-time dependency).
/// When installed, <c>ProgrammableChipMotherboardAdapter</c> yields full code editing to
/// <c>StationeersIC10Editor</c> and displays a clean diegetic launcher instead.
/// </summary>
internal static class Ic10EditorCompat {
	private static readonly SoftTypeProbe Probe = new("StationeersIC10Editor.IC10EditorPlugin");

	/// <summary><c>true</c> when <c>StationeersIC10Editor</c> is loaded in the current session.</summary>
	public static bool IsInstalled => Probe.IsPresent;

	/// <summary>Resets cached detection state on plugin shutdown or prefab clear.</summary>
	public static void Reset() => Probe.Reset();
}
