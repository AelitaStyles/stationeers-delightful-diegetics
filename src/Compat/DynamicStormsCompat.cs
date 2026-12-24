// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Cached soft-reflection detector for Dynamic Storms (<c>RealisticStorms</c>, zero compile-time dependency).
/// When installed, <c>ConsoleBoardRegistry</c> yields <c>MotherboardMap</c> so Dynamic Storms'
/// <c>WeatherMapOverlay</c> renders its storm radar and device markers unobstructed.
/// </summary>
internal static class DynamicStormsCompat {
	private static readonly SoftTypeProbe Probe = new("RealisticStorms.WeatherMapOverlay");

	/// <summary><c>true</c> when Dynamic Storms' weather map overlay is loaded in the current session.</summary>
	public static bool IsInstalled => Probe.IsPresent;

	/// <summary>Resets cached detection state on plugin shutdown or prefab clear.</summary>
	public static void Reset() => Probe.Reset();
}
