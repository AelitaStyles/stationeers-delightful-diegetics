// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Operational state for a headless <see cref="LogicAirlockControllerBase"/>.
/// </summary>
public enum LogicAirlockState : byte {
	/// <summary>Unconfigured, unpowered, or missing required linked devices.</summary>
	Disabled = 0,

	/// <summary>Chamber is pressurised for the interior side.</summary>
	PressurizedInterior = 1,

	/// <summary>Chamber is pressurised (or evacuated) for the exterior side.</summary>
	PressurizedExterior = 2,

	/// <summary>Evacuating chamber gas before cycling to the exterior.</summary>
	DepressurizingToExterior = 3,

	/// <summary>Pressurising chamber to the exterior target pressure.</summary>
	PressurizingToExterior = 4,

	/// <summary>Evacuating chamber gas before cycling to the interior.</summary>
	DepressurizingToInterior = 5,

	/// <summary>Pressurising chamber to the interior target pressure.</summary>
	PressurizingToInterior = 6
}

/// <summary>
/// Safe-cancel transition chosen by <see cref="LogicAirlockPolicy"/> for an in-flight airlock cycle.
/// </summary>
internal enum AirlockSafeCancelAction : byte {
	/// <summary>Take no action (idle, or already safely evacuating exterior gas toward the interior).</summary>
	Ignore = 0,

	/// <summary>Abort vents and warnings and mark the airlock disabled without opening doors.</summary>
	DisableWithoutOpening = 1,

	/// <summary>Abort vents and open the interior door immediately (chamber only holds interior gas).</summary>
	OpenInteriorImmediately = 2,

	/// <summary>Abort active cycle, ensure doors are closed, and pressurise directly to interior.</summary>
	RepressurizeToInterior = 3,

	/// <summary>Abort active cycle, ensure doors are closed, evacuate exterior gas first, then pressurise to interior.</summary>
	EvacuateExternalThenRepressurizeToInterior = 4
}

/// <summary>
/// Pure, Unity-free state-transition policy for headless logic airlocks and vanilla console airlock safe-cancel.
/// </summary>
internal static class LogicAirlockPolicy {
	/// <summary>Returns <c>true</c> when <paramref name="state"/> is an active transit phase.</summary>
	public static bool IsInTransit(LogicAirlockState state) =>
		state is LogicAirlockState.DepressurizingToExterior
			or LogicAirlockState.PressurizingToExterior
			or LogicAirlockState.DepressurizingToInterior
			or LogicAirlockState.PressurizingToInterior;

	/// <summary>Infers the settled idle state from current interior/exterior door open states.</summary>
	public static LogicAirlockState ResolveInitialStateFromDoors(bool interiorOpen, bool exteriorOpen) =>
		!interiorOpen && exteriorOpen
			? LogicAirlockState.PressurizedExterior
			: LogicAirlockState.PressurizedInterior;

	/// <summary>
	/// Determines the safe-cancel transition for a headless <see cref="LogicAirlockControllerBase"/>
	/// without cross-contaminating interior and exterior atmospheres or trapping crew on a dry tank.
	/// </summary>
	public static AirlockSafeCancelAction ResolveSafeCancel(
		LogicAirlockState state,
		bool isOperable,
		bool isAdvancedVariant,
		bool interiorDoorOpen,
		bool exteriorDoorOpen
	) {
		if (!IsInTransit(state)) {
			return AirlockSafeCancelAction.Ignore;
		}
		if (!isOperable) {
			return AirlockSafeCancelAction.DisableWithoutOpening;
		}
		return state switch {
			LogicAirlockState.PressurizingToInterior => AirlockSafeCancelAction.OpenInteriorImmediately,
			LogicAirlockState.DepressurizingToInterior => AirlockSafeCancelAction.Ignore,
			LogicAirlockState.DepressurizingToExterior => ResolveDepressurizeInternalAction(interiorDoorOpen, exteriorDoorOpen),
			LogicAirlockState.PressurizingToExterior => isAdvancedVariant
				? AirlockSafeCancelAction.EvacuateExternalThenRepressurizeToInterior
				: AirlockSafeCancelAction.RepressurizeToInterior,
			_ => AirlockSafeCancelAction.Ignore
		};
	}

	/// <summary>
	/// Determines the safe-cancel transition for a standard console <c>AirlockControl</c> board.
	/// </summary>
	public static AirlockSafeCancelAction ResolveStandardBoardSafeCancel(
		bool isDepressurizing,
		bool isPressurizing,
		bool isOperable,
		bool interiorDoorOpen = false,
		bool exteriorDoorOpen = false
	) {
		if (!isDepressurizing && !isPressurizing) {
			return AirlockSafeCancelAction.Ignore;
		}
		if (!isOperable) {
			return AirlockSafeCancelAction.DisableWithoutOpening;
		}
		return isPressurizing
			? AirlockSafeCancelAction.OpenInteriorImmediately
			: ResolveDepressurizeInternalAction(interiorDoorOpen, exteriorDoorOpen);
	}

	/// <summary>
	/// Determines the safe-cancel transition for an advanced console <c>AdvancedAirlockControl</c> board.
	/// Leaves <c>DepressurizingExternal</c> running so exterior gas finishes evacuating before interior fill.
	/// </summary>
	public static AirlockSafeCancelAction ResolveAdvancedBoardSafeCancel(
		bool isDepressurizingInternal,
		bool isDepressurizingExternal,
		bool isPressurizingInternal,
		bool isPressurizingExternal,
		bool isOperable,
		bool interiorDoorOpen = false,
		bool exteriorDoorOpen = false
	) {
		bool inTransit = isDepressurizingInternal || isDepressurizingExternal || isPressurizingInternal || isPressurizingExternal;
		if (!inTransit) {
			return AirlockSafeCancelAction.Ignore;
		}
		if (!isOperable) {
			return AirlockSafeCancelAction.DisableWithoutOpening;
		}
		if (isPressurizingInternal) {
			return AirlockSafeCancelAction.OpenInteriorImmediately;
		}
		if (isDepressurizingInternal) {
			return ResolveDepressurizeInternalAction(interiorDoorOpen, exteriorDoorOpen);
		}
		if (isPressurizingExternal) {
			return AirlockSafeCancelAction.EvacuateExternalThenRepressurizeToInterior;
		}
		// DepressurizingExternal is already safely evacuating exterior gas toward PressurizingInternal.
		return AirlockSafeCancelAction.Ignore;
	}

	private static AirlockSafeCancelAction ResolveDepressurizeInternalAction(bool interiorDoorOpen, bool exteriorDoorOpen) =>
		interiorDoorOpen && !exteriorDoorOpen
			? AirlockSafeCancelAction.OpenInteriorImmediately
			: AirlockSafeCancelAction.RepressurizeToInterior;
}
