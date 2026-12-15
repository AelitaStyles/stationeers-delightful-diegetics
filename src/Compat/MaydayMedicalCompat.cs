// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Detects Mayday Medical. When it is installed it owns the status-effect audio and visuals,
/// so Delightful Diegetics' copy of the sensory kit stays idle.
/// </summary>
internal static class MaydayMedicalCompat {
	private const string PluginTypeName = "MaydayMedical.MaydayMedicalPlugin";

	/// <summary>
	/// Whether Mayday Medical is loaded.
	/// </summary>
	public static bool IsInstalled() => SoftModCompat.TryFindType(PluginTypeName, out _);
}
