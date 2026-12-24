// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Pure, Unity-free geometry and title-formatting helpers for <see cref="CrewModuleScreenHost"/>.
/// </summary>
internal static class CrewModuleScreenMaths {
	/// <summary>Clearance offset in metres applied when seating a floating canvas onto its bezel mesh.</summary>
	internal const float SurfaceClearanceMetres = 0.0014f;

	/// <summary>Distance threshold in metres above the bezel mesh front face treated as floating.</summary>
	internal const float FloatingThresholdMetres = 0.0020f;

	/// <summary>Fallback wattage drawn by a built <c>CrewModuleScreen</c> when its prefab leaves <c>UsedPower</c> at zero.</summary>
	internal const float DefaultUsedPowerWatts = 10f;

	/// <summary>
	/// Seats a forward-floating canvas plane flush against <paramref name="meshFrontZ"/> inside the
	/// monitor bezel recess while leaving already-seated or custom offsets untouched.
	/// </summary>
	public static float ComputeSeatedLocalZ(float vanillaLocalZ, float meshFrontZ) =>
		vanillaLocalZ > meshFrontZ + FloatingThresholdMetres
			? meshFrontZ + SurfaceClearanceMetres
			: vanillaLocalZ;

	/// <summary>
	/// Converts a world-space screen dimension into the mount parent's local units along the mounted canvas axis,
	/// falling back to unscaled world metres when the axis scale is degenerate.
	/// </summary>
	public static float ComputeHoistedLocalDimension(float worldSizeMetres, float axisWorldScale) =>
		axisWorldScale > 0.0001f ? worldSizeMetres / axisWorldScale : worldSizeMetres;

	/// <summary>Formats an optional rocket display name into an uppercase header title, defaulting to <c>ROCKET</c>.</summary>
	public static string FormatHeaderTitle(string rocketName) =>
		!string.IsNullOrWhiteSpace(rocketName) ? rocketName.Trim().ToUpperInvariant() : "ROCKET";

	/// <summary>
	/// Computes the power draw in watts for a <c>CrewModuleScreen</c> on <c>cableNetwork</c>.
	/// Unlike vanilla <c>Device.GetUsedPower</c>, this does not require an <c>OnOff</c> switch
	/// when the prefab has no <c>OnOff</c> state.
	/// </summary>
	public static float ComputeUsedPower(
		bool isConnectedToNetwork,
		bool isStructureCompleted,
		bool hasOnOffState,
		bool onOff,
		float configuredUsedPower
	) {
		if (!isConnectedToNetwork) {
			return -1f;
		}
		if (!isStructureCompleted || (hasOnOffState && !onOff)) {
			return 0f;
		}
		return configuredUsedPower > 0f ? configuredUsedPower : DefaultUsedPowerWatts;
	}

	/// <summary>
	/// Returns whether a <c>CrewModuleScreen</c> is built, switched on (when an <c>OnOff</c> state exists),
	/// and powered (independently of whether an <c>OnOff</c> switch exists).
	/// </summary>
	public static bool IsOperational(
		bool isStructureCompleted,
		bool hasOnOffState,
		bool onOff,
		bool hasPowerState,
		bool powered
	) =>
		isStructureCompleted
		&& (!hasOnOffState || onOff)
		&& (!hasPowerState || powered);
}
