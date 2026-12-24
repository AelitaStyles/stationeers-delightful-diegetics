// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Util;
using Cysharp.Threading.Tasks;
using DelightfulDiegetics.Airlocks;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Replaces vanilla airlock transit loops with cleanly cancellable equivalents and handles
/// custom multiplayer-safe <c>SafeCancel</c> (always return safely to Interior) and
/// <c>EmergencyOverride</c> (immediately open the destination door opposite entry) commands.
/// </summary>
[HarmonyPatch]
internal static class AirlockControlPatches {
	/// <summary>Custom <see cref="Motherboard.UseComputer"/> command: safely abort and return to interior.</summary>
	public const int CommandSafeCancel = 2001;

	/// <summary>Custom <see cref="Motherboard.UseComputer"/> command: stop vents and open destination door immediately.</summary>
	public const int CommandEmergencyOverride = 2002;

	/// <summary>
	/// Sends a <see cref="CommandSafeCancel"/> command to the authoritative master airlock board.
	/// </summary>
	public static void SendSafeCancel(AirlockControlBase board) {
		SendAirlockCommand(board, CommandSafeCancel);
	}

	/// <summary>
	/// Sends a <see cref="CommandEmergencyOverride"/> command to the authoritative master airlock board.
	/// </summary>
	public static void SendEmergencyOverride(AirlockControlBase board) {
		SendAirlockCommand(board, CommandEmergencyOverride);
	}

	/// <summary>Routes a custom airlock command to the authoritative master board via <see cref="Motherboard.UseComputer"/>.</summary>
	private static void SendAirlockCommand(AirlockControlBase board, int command) {
		if (board == null) {
			return;
		}
		long masterId = board.MasterMotherboard != null ? board.MasterMotherboard.ReferenceId : board.ReferenceId;
		Achievements.AchieveHurryUp();
		Motherboard.UseComputer(command, masterId, board.ReferenceId, 0, sendToAll: false);
	}

	/// <summary>Cancels and disposes all tracked airlock cycle tokens on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		AirlockCycleRunner.ClearSessionState();
	}

	/// <summary>Replaces vanilla <c>AirlockControl.AirlockPressurize</c> with a cancellable cycle when Safe Cancel is enabled.</summary>
	[HarmonyPatch(typeof(AirlockControl), "AirlockPressurize")]
	[HarmonyPrefix]
	private static bool AirlockPressurizePrefix(AirlockControl __instance, ref UniTask __result) {
		if (!DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return true;
		}
		__result = AirlockCycleRunner.RunStandardPressurize(__instance, skipDoorDelay: false);
		return false;
	}

	/// <summary>Replaces vanilla <c>AirlockControl.AirlockDepressurize</c> with a cancellable cycle when Safe Cancel is enabled.</summary>
	[HarmonyPatch(typeof(AirlockControl), "AirlockDepressurize")]
	[HarmonyPrefix]
	private static bool AirlockDepressurizePrefix(AirlockControl __instance, ref UniTask __result) {
		if (!DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return true;
		}
		__result = AirlockCycleRunner.RunStandardDepressurize(__instance);
		return false;
	}

	/// <summary>Replaces vanilla <c>AdvancedAirlockControl.Pressurizing</c> with a cancellable cycle when Safe Cancel is enabled.</summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), "Pressurizing")]
	[HarmonyPrefix]
	private static bool AdvancedPressurizingPrefix(
		AdvancedAirlockControl __instance,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState,
		ref UniTask __result
	) {
		if (!DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return true;
		}
		__result = AirlockCycleRunner.RunAdvancedPressurize(__instance, transitState, endState, skipDoorDelay: false);
		return false;
	}

	/// <summary>Replaces vanilla <c>AdvancedAirlockControl.Depressurizing</c> with a cancellable cycle when Safe Cancel is enabled.</summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), "Depressurizing")]
	[HarmonyPrefix]
	private static bool AdvancedDepressurizingPrefix(
		AdvancedAirlockControl __instance,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState,
		ref UniTask __result
	) {
		if (!DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return true;
		}
		__result = AirlockCycleRunner.RunAdvancedDepressurize(__instance, transitState, endState, skipDoorDelay: false);
		return false;
	}

	/// <summary>Dispatches <see cref="CommandSafeCancel"/> and <see cref="CommandEmergencyOverride"/> on the authoritative master board.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.MotherboardCommand))]
	[HarmonyPostfix]
	private static void MotherboardCommandPostfix(Motherboard __instance, int command) {
		if (!GameManager.RunSimulation || !DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return;
		}
		if (command != CommandSafeCancel && command != CommandEmergencyOverride) {
			return;
		}
		DispatchCustomCommand(__instance, command == CommandSafeCancel);
	}

	/// <summary>Routes a validated safe-cancel or emergency-override command to a standard or advanced airlock.</summary>
	private static void DispatchCustomCommand(Motherboard board, bool isSafeCancel) {
		if (board is AirlockControl stdAirlock) {
			if (isSafeCancel) {
				HandleStandardSafeCancel(stdAirlock);
			} else {
				HandleStandardEmergencyOverride(stdAirlock);
			}
		} else if (board is AdvancedAirlockControl advAirlock) {
			if (isSafeCancel) {
				HandleAdvancedSafeCancel(advAirlock);
			} else {
				HandleAdvancedEmergencyOverride(advAirlock);
			}
		}
	}

	/// <summary>Safely cancels a standard airlock cycle by repressurising to interior or opening interior immediately.</summary>
	private static void HandleStandardSafeCancel(AirlockControl board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		AirlockControlState state = board.AirlockControlState;
		bool interiorOpen = board.InteriorAirlock != null && board.InteriorAirlock.IsOpen;
		bool exteriorOpen = board.ExteriorAirlock != null && board.ExteriorAirlock.IsOpen;
		AirlockSafeCancelAction action = LogicAirlockPolicy.ResolveStandardBoardSafeCancel(
			isDepressurizing: state == AirlockControlState.Depressurizing,
			isPressurizing: state == AirlockControlState.Pressurizing,
			isOperable: board.IsOperable,
			interiorDoorOpen: interiorOpen,
			exteriorDoorOpen: exteriorOpen
		);

		switch (action) {
			case AirlockSafeCancelAction.Ignore:
				return;

			case AirlockSafeCancelAction.DisableWithoutOpening:
				AirlockCycleRunner.LogInoperableState("StandardSafeCancel", board);
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishDisabledWithoutOpening(board, (int)AirlockControlState.Disabled);
				return;

			case AirlockSafeCancelAction.RepressurizeToInterior:
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				board.Flag = (int)AirlockControlState.Pressurizing;
				board.AirlockProcessing = AirlockCycleRunner.RunStandardPressurize(board, skipDoorDelay: true);
				AirlockCycleRunner.BroadcastState(board, (int)AirlockControlState.Pressurizing);
				return;

			case AirlockSafeCancelAction.OpenInteriorImmediately:
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishImmediateOpen(board, openInterior: true, (int)AirlockControlState.Pressurized);
				return;
		}
	}

	/// <summary>Immediately aborts a standard airlock cycle and opens the opposite (destination) door.</summary>
	private static void HandleStandardEmergencyOverride(AirlockControl board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		if (!board.IsOperable) {
			AirlockCycleRunner.LogInoperableState("StandardEmergencyOverride", board);
		}

		switch (board.AirlockControlState) {
			case AirlockControlState.Depressurizing:
				// Entry was Interior -> open opposite door (Exterior).
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishImmediateOpen(board, openInterior: false, (int)AirlockControlState.Depressurized);
				break;

			case AirlockControlState.Pressurizing:
				// Entry was Exterior -> open opposite door (Interior).
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishImmediateOpen(board, openInterior: true, (int)AirlockControlState.Pressurized);
				break;
		}
	}

	/// <summary>Safely cancels an advanced airlock cycle without cross-contaminating interior and exterior gases.</summary>
	private static void HandleAdvancedSafeCancel(AdvancedAirlockControl board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		AdvancedAirlockState state = board.AirlockControlState;
		bool interiorOpen = board.InteriorAirlock != null && board.InteriorAirlock.IsOpen;
		bool exteriorOpen = board.ExteriorAirlock != null && board.ExteriorAirlock.IsOpen;
		AirlockSafeCancelAction action = LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(
			isDepressurizingInternal: state == AdvancedAirlockState.DepressurizingInternal,
			isDepressurizingExternal: state == AdvancedAirlockState.DepressurizingExternal,
			isPressurizingInternal: state == AdvancedAirlockState.PressurizingInternal,
			isPressurizingExternal: state == AdvancedAirlockState.PressurizingExternal,
			isOperable: board.IsOperable,
			interiorDoorOpen: interiorOpen,
			exteriorDoorOpen: exteriorOpen
		);

		switch (action) {
			case AirlockSafeCancelAction.Ignore:
				return;

			case AirlockSafeCancelAction.DisableWithoutOpening:
				AirlockCycleRunner.LogInoperableState("AdvancedSafeCancel", board);
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishDisabledWithoutOpening(board, (int)AdvancedAirlockState.Disabled);
				return;

			case AirlockSafeCancelAction.RepressurizeToInterior:
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				board.Flag = (int)AdvancedAirlockState.PressurizingInternal;
				board.AirlockProcessing = AirlockCycleRunner.RunAdvancedPressurize(
					board, AdvancedAirlockState.PressurizingInternal, AdvancedAirlockState.PressurizedInternal, skipDoorDelay: true);
				AirlockCycleRunner.BroadcastState(board, (int)AdvancedAirlockState.PressurizingInternal);
				return;

			case AirlockSafeCancelAction.OpenInteriorImmediately:
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishImmediateOpen(board, openInterior: true, (int)AdvancedAirlockState.PressurizedInternal);
				return;

			case AirlockSafeCancelAction.EvacuateExternalThenRepressurizeToInterior:
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				board.Flag = (int)AdvancedAirlockState.DepressurizingExternal;
				board.AirlockProcessing = AirlockCycleRunner.RunAdvancedDepressurize(
					board, AdvancedAirlockState.DepressurizingExternal, AdvancedAirlockState.PressurizingInternal, skipDoorDelay: true);
				AirlockCycleRunner.BroadcastState(board, (int)AdvancedAirlockState.DepressurizingExternal);
				return;
		}
	}

	/// <summary>Immediately aborts an advanced airlock cycle and opens the destination door.</summary>
	private static void HandleAdvancedEmergencyOverride(AdvancedAirlockControl board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		if (!board.IsOperable) {
			AirlockCycleRunner.LogInoperableState("AdvancedEmergencyOverride", board);
		}

		switch (board.AirlockControlState) {
			case AdvancedAirlockState.DepressurizingInternal:
			case AdvancedAirlockState.PressurizingExternal:
				// Entry was Interior -> open opposite door (Exterior).
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishImmediateOpen(board, openInterior: false, (int)AdvancedAirlockState.PressurizedExternal);
				break;

			case AdvancedAirlockState.DepressurizingExternal:
			case AdvancedAirlockState.PressurizingInternal:
				// Entry was Exterior -> open opposite door (Interior).
				AirlockCycleRunner.CancelActiveCycle(board);
				AirlockCycleRunner.StopAndResetVents(board);
				AirlockCycleRunner.FinishImmediateOpen(board, openInterior: true, (int)AdvancedAirlockState.PressurizedInternal);
				break;
		}
	}
}
