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
	private static readonly AssemblyProbe _assemblyProbe = new();
	private static bool _isInstalled;

	/// <summary><c>true</c> when <c>StationeersIC10Editor</c> is loaded in the current session.</summary>
	public static bool IsInstalled {
		get {
			if (!_isInstalled && _assemblyProbe.ShouldProbe()) {
				_isInstalled = SoftModCompat.TryFindType("StationeersIC10Editor.IC10EditorPlugin", out _);
			}
			return _isInstalled;
		}
	}

	/// <summary>Resets cached detection state on plugin shutdown or prefab clear.</summary>
	public static void Reset() {
		_assemblyProbe.Reset();
		_isInstalled = false;
	}
}
