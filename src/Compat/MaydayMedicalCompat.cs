// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Detects Mayday Medical. When it is installed it owns the status-effect audio and visuals,
/// so Delightful Diegetics' copy of the sensory kit stays idle.
/// </summary>
internal static class MaydayMedicalCompat {
	private static readonly SoftTypeProbe Probe = new("MaydayMedical.MaydayMedicalPlugin");

	/// <summary>
	/// Whether Mayday Medical is loaded.
	/// </summary>
	public static bool IsInstalled() => Probe.IsPresent;

	/// <summary>
	/// Unsubscribes the assembly load probe and clears cached detection state on plugin shutdown.
	/// </summary>
	public static void Reset() => Probe.Dispose();
}
