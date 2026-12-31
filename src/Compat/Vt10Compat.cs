// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Cached soft-reflection detector for the <c>VT10</c> serial terminal mod (zero compile-time dependency).
/// When installed, the diegetic IC10 editor opts into VT10 extended <c>STR("...")</c> linting and highlighting.
/// </summary>
internal static class Vt10Compat {
	private static readonly SoftTypeProbe Probe = new("Vt10.Vt10Api");

	/// <summary><c>true</c> when <c>VT10</c> is loaded in the current session.</summary>
	public static bool IsInstalled => Probe.IsPresent;

	/// <summary>Resets cached detection state on plugin shutdown or prefab clear.</summary>
	public static void Reset() => Probe.Reset();
}
