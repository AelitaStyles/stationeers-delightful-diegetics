// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using Cysharp.Threading.Tasks;
using DelightfulDiegetics.Boards;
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

	/// <summary>Reference-type wrapper storing the latest airlock cycle token ID in a <see cref="ConditionalWeakTable{TKey, TValue}"/>.</summary>
	private sealed class CycleIdBox {
		public long Value;
	}

	private static readonly PressurekPa DefaultDepressurizeInternalMax = new(50662.5);
	private static readonly Dictionary<AirlockControlBase, CancellationTokenSource> ActiveCycles = new();
	private static ConditionalWeakTable<AirlockControlBase, CycleIdBox> _latestCycleIds = new();
	private static long _nextCycleId;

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
		foreach (var kvp in ActiveCycles) {
			try {
				kvp.Value.Cancel();
				kvp.Value.Dispose();
			} catch {
				// Ignore teardown races on destroyed Unity objects.
			}
		}
		ActiveCycles.Clear();
		_latestCycleIds = new ConditionalWeakTable<AirlockControlBase, CycleIdBox>();
	}

	/// <summary>Replaces vanilla <c>AirlockControl.AirlockPressurize</c> with a cancellable cycle when Safe Cancel is enabled.</summary>
	[HarmonyPatch(typeof(AirlockControl), "AirlockPressurize")]
	[HarmonyPrefix]
	private static bool AirlockPressurizePrefix(AirlockControl __instance, ref UniTask __result) {
		if (!DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return true;
		}
		__result = RunStandardPressurize(__instance, skipDoorDelay: false);
		return false;
	}

	/// <summary>Replaces vanilla <c>AirlockControl.AirlockDepressurize</c> with a cancellable cycle when Safe Cancel is enabled.</summary>
	[HarmonyPatch(typeof(AirlockControl), "AirlockDepressurize")]
	[HarmonyPrefix]
	private static bool AirlockDepressurizePrefix(AirlockControl __instance, ref UniTask __result) {
		if (!DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return true;
		}
		__result = RunStandardDepressurize(__instance);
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
		__result = RunAdvancedPressurize(__instance, transitState, endState, skipDoorDelay: false);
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
		__result = RunAdvancedDepressurize(__instance, transitState, endState, skipDoorDelay: false);
		return false;
	}

	/// <summary>Dispatches <see cref="CommandSafeCancel"/> and <see cref="CommandEmergencyOverride"/> on the authoritative master board.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.MotherboardCommand))]
	[HarmonyPostfix]
	private static void MotherboardCommandPostfix(Motherboard __instance, int command) {
		if (!GameManager.RunSimulation
			|| !DiegeticsConfig.IsSafeAirlockCancelEnabled
			|| (__instance is not AirlockControl && __instance is not AdvancedAirlockControl)) {
			return;
		}
		if (command != CommandSafeCancel && command != CommandEmergencyOverride) {
			return;
		}

		if (__instance is AirlockControl stdAirlock) {
			if (command == CommandSafeCancel) {
				HandleStandardSafeCancel(stdAirlock);
			} else {
				HandleStandardEmergencyOverride(stdAirlock);
			}
		} else if (__instance is AdvancedAirlockControl advAirlock) {
			if (command == CommandSafeCancel) {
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
		if (!board.IsOperable) {
			LogInoperableState("StandardSafeCancel", board);
			CancelActiveCycle(board);
			StopAndResetVents(board);
			FinishImmediateOpen(board, openInterior: true, (int)AirlockControlState.Disabled);
			return;
		}

		switch (board.AirlockControlState) {
			case AirlockControlState.Depressurizing:
				CancelActiveCycle(board);
				StopAndResetVents(board);
				board.Flag = (int)AirlockControlState.Pressurizing;
				board.AirlockProcessing = RunStandardPressurize(board, skipDoorDelay: true);
				BroadcastState(board, (int)AirlockControlState.Pressurizing);
				break;

			case AirlockControlState.Pressurizing:
				CancelActiveCycle(board);
				StopAndResetVents(board);
				FinishImmediateOpen(board, openInterior: true, (int)AirlockControlState.Pressurized);
				break;
		}
	}

	/// <summary>Immediately aborts a standard airlock cycle and opens the opposite (destination) door.</summary>
	private static void HandleStandardEmergencyOverride(AirlockControl board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		if (!board.IsOperable) {
			LogInoperableState("StandardEmergencyOverride", board);
		}

		switch (board.AirlockControlState) {
			case AirlockControlState.Depressurizing:
				// Entry was Interior -> open opposite door (Exterior).
				CancelActiveCycle(board);
				StopAndResetVents(board);
				FinishImmediateOpen(board, openInterior: false, (int)AirlockControlState.Depressurized);
				break;

			case AirlockControlState.Pressurizing:
				// Entry was Exterior -> open opposite door (Interior).
				CancelActiveCycle(board);
				StopAndResetVents(board);
				FinishImmediateOpen(board, openInterior: true, (int)AirlockControlState.Pressurized);
				break;
		}
	}

	/// <summary>Safely cancels an advanced airlock cycle without cross-contaminating interior and exterior gases.</summary>
	private static void HandleAdvancedSafeCancel(AdvancedAirlockControl board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		if (!board.IsOperable) {
			LogInoperableState("AdvancedSafeCancel", board);
			CancelActiveCycle(board);
			StopAndResetVents(board);
			FinishImmediateOpen(board, openInterior: true, (int)AdvancedAirlockState.Disabled);
			return;
		}

		switch (board.AirlockControlState) {
			case AdvancedAirlockState.DepressurizingInternal:
			case AdvancedAirlockState.DepressurizingExternal:
				// Safe cancel during depressurise: repressurise for interior.
				CancelActiveCycle(board);
				StopAndResetVents(board);
				board.Flag = (int)AdvancedAirlockState.PressurizingInternal;
				board.AirlockProcessing = RunAdvancedPressurize(
					board, AdvancedAirlockState.PressurizingInternal, AdvancedAirlockState.PressurizedInternal, skipDoorDelay: true);
				BroadcastState(board, (int)AdvancedAirlockState.PressurizingInternal);
				break;

			case AdvancedAirlockState.PressurizingInternal:
				// Already pressurising for interior: open interior immediately.
				CancelActiveCycle(board);
				StopAndResetVents(board);
				FinishImmediateOpen(board, openInterior: true, (int)AdvancedAirlockState.PressurizedInternal);
				break;

			case AdvancedAirlockState.PressurizingExternal:
				// Pressurising for exterior: evacuate external gas first, then repressurise for interior.
				CancelActiveCycle(board);
				StopAndResetVents(board);
				board.Flag = (int)AdvancedAirlockState.DepressurizingExternal;
				board.AirlockProcessing = RunAdvancedDepressurize(
					board, AdvancedAirlockState.DepressurizingExternal, AdvancedAirlockState.PressurizingInternal, skipDoorDelay: true);
				BroadcastState(board, (int)AdvancedAirlockState.DepressurizingExternal);
				break;
		}
	}

	/// <summary>Immediately aborts an advanced airlock cycle and opens the destination door.</summary>
	private static void HandleAdvancedEmergencyOverride(AdvancedAirlockControl board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		if (!board.IsOperable) {
			LogInoperableState("AdvancedEmergencyOverride", board);
		}

		switch (board.AirlockControlState) {
			case AdvancedAirlockState.DepressurizingInternal:
			case AdvancedAirlockState.PressurizingExternal:
				// Entry was Interior -> open opposite door (Exterior).
				CancelActiveCycle(board);
				StopAndResetVents(board);
				FinishImmediateOpen(board, openInterior: false, (int)AdvancedAirlockState.PressurizedExternal);
				break;

			case AdvancedAirlockState.DepressurizingExternal:
			case AdvancedAirlockState.PressurizingInternal:
				// Entry was Exterior -> open opposite door (Interior).
				CancelActiveCycle(board);
				StopAndResetVents(board);
				FinishImmediateOpen(board, openInterior: true, (int)AdvancedAirlockState.PressurizedInternal);
				break;
		}
	}

	/// <summary>Opens the chosen door, turns off warning indicators, and broadcasts the settled state.</summary>
	private static void FinishImmediateOpen(AirlockControlBase board, bool openInterior, int finalStateFlag) {
		if (openInterior && board.InteriorAirlock != null) {
			OnServer.Interact(board.InteriorAirlock.InteractOpen, 1);
		} else if (!openInterior && board.ExteriorAirlock != null) {
			OnServer.Interact(board.ExteriorAirlock.InteractOpen, 1);
		}
		board.SetLights(isOn: false);
		board.SetSpeakers(isOn: false);
		BroadcastState(board, finalStateFlag);
	}

	/// <summary>Turns off all linked powered vents and resets their pressure targets to safe defaults.</summary>
	private static void StopAndResetVents(AirlockControlBase board) {
		if (board == null || board.PoweredVents == null) {
			return;
		}
		for (int i = 0; i < board.PoweredVents.Count; i++) {
			IPoweredVent vent = board.PoweredVents[i];
			if (!IsVentAlive(vent)) {
				continue;
			}
			vent.ExternalPressure = Chemistry.OneAtmosphere;
			vent.InternalPressure = PressurekPa.Zero;
			OnServer.Interact(vent.InteractOnOff, 0);
			OnServer.Interact(vent.InteractMode, 0);
		}
	}

	/// <summary>Returns <c>true</c> if <paramref name="vent"/> is a live Unity object.</summary>
	private static bool IsVentAlive(IPoweredVent vent) {
		return vent is UnityEngine.Object obj && obj != null;
	}

	/// <summary>Broadcasts <paramref name="stateFlag"/> to all clients and marks the board dirty for UI refresh.</summary>
	private static void BroadcastState(AirlockControlBase board, int stateFlag) {
		Motherboard.UseComputer(3, board.ReferenceId, board.ReferenceId, stateFlag, sendToAll: true);
		ConsoleBoardHost.NotifyDirty(board);
	}

	/// <summary>Cancels any prior cycle and creates a new destroy-linked cancellation token and cycle ID for <paramref name="board"/>.</summary>
	private static (CancellationTokenSource cts, long cycleId) BeginCycleToken(AirlockControlBase board) {
		CancelActiveCycle(board);
		long cycleId = ++_nextCycleId;
		_latestCycleIds.GetOrCreateValue(board).Value = cycleId;
		CancellationToken destroyToken = board.GetCancellationTokenOnDestroy();
		CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(destroyToken);
		ActiveCycles[board] = cts;
		return (cts, cycleId);
	}

	/// <summary>Cancels and disposes the active cycle token for <paramref name="board"/> and invalidates pending broadcasts.</summary>
	private static void CancelActiveCycle(AirlockControlBase board) {
		if (ReferenceEquals(board, null)) {
			return;
		}
		_latestCycleIds.GetOrCreateValue(board).Value = ++_nextCycleId;
		if (ActiveCycles.TryGetValue(board, out CancellationTokenSource existing)) {
			ActiveCycles.Remove(board);
			try {
				existing.Cancel();
				existing.Dispose();
			} catch {
				// Ignore disposal races.
			}
		}
	}

	/// <summary>Detaches and disposes <paramref name="cts"/> after a cycle completes or aborts.</summary>
	private static void ReleaseCycleToken(AirlockControlBase board, CancellationTokenSource cts) {
		if (!ReferenceEquals(board, null)) {
			if (ActiveCycles.TryGetValue(board, out CancellationTokenSource current) && ReferenceEquals(current, cts)) {
				ActiveCycles.Remove(board);
			}
			if (board == null) {
				_latestCycleIds.Remove(board);
			}
		}
		try {
			cts.Dispose();
		} catch {
			// Ignore disposal races.
		}
	}

	/// <summary>Activates warning lights/speakers, closes both airlock doors, and awaits their completion.</summary>
	private static async UniTask<bool> WaitDoorsClosed(AirlockControlBase board, bool skipDoorDelay, CancellationToken token) {
		bool doorsAlreadyClosed = board.ExteriorAirlock != null && !board.ExteriorAirlock.IsOpen
			&& board.InteriorAirlock != null && !board.InteriorAirlock.IsOpen;

		if (!skipDoorDelay || !doorsAlreadyClosed) {
			if (board.WarningLights.Count > 0 || board.Speakers.Count > 0) {
				board.SetLights(isOn: true);
				board.SetSpeakers(isOn: true);
				if (!skipDoorDelay && await UniTask.Delay(AirlockControlBase.WARNING_DELAY, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
					return false;
				}
			}
			if (board.ExteriorAirlock != null) {
				OnServer.Interact(board.ExteriorAirlock.InteractOpen, 0);
			}
			if (board.InteriorAirlock != null) {
				OnServer.Interact(board.InteriorAirlock.InteractOpen, 0);
			}
			if (await UniTask.Delay(AirlockControlBase.DOOR_DELAY, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return false;
			}
			while ((board.ExteriorAirlock != null && board.ExteriorAirlock.IsDeviceActive)
				|| (board.InteriorAirlock != null && board.InteriorAirlock.IsDeviceActive)) {
				if (await UniTask.NextFrame(token).SuppressCancellationThrow()) {
					return false;
				}
			}
		}

#pragma warning disable Harmony003
		return !token.IsCancellationRequested;
#pragma warning restore Harmony003
	}

	/// <summary>Verifies simulation authority, master status, and operability before starting a cycle.</summary>
	private static bool CanStartMasterCycle(string context, AirlockControlBase board) {
		if (board == null || !GameManager.RunSimulation || !board.IsOperable || board.MasterMotherboard != null) {
			if (board != null && GameManager.RunSimulation && board.MasterMotherboard == null && !board.IsOperable) {
				LogInoperableState(context, board);
			}
			board?.RefreshScreen();
			return false;
		}
		return true;
	}

	/// <summary>Turns off linked vents in inward mode after pressurisation completes (matching vanilla).</summary>
	private static void StopVentsPostPressurize(AirlockControlBase board) {
		if (board == null || board.PoweredVents == null) {
			return;
		}
		foreach (IPoweredVent vent in board.PoweredVents) {
			if (!IsVentAlive(vent)) {
				continue;
			}
			OnServer.Interact(vent.InteractOnOff, 0);
			OnServer.Interact(vent.InteractMode, 1);
		}
	}

	/// <summary>Polls chamber pressure until it reaches <paramref name="threshold"/> or the cycle is cancelled.</summary>
	private static async UniTask<bool> WaitForPressureAsync(
		AirlockControlBase board,
		PressurekPa threshold,
		Func<bool> isStillInState,
		CancellationToken token
	) {
		while (board != null && board.IsOperable && isStillInState() && board.AirPressure < threshold) {
			if (await UniTask.Delay(AirlockControlBase.BUSY_DELAY, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return false;
			}
		}
#pragma warning disable Harmony003
		return !token.IsCancellationRequested && board != null;
#pragma warning restore Harmony003
	}

	/// <summary>Polls chamber pressure until vacuum holds for one second or the cycle is cancelled.</summary>
	private static async UniTask<bool> WaitForVacuumAsync(
		AirlockControlBase board,
		Func<bool> isStillInState,
		CancellationToken token
	) {
		float vacuumCountdown = 1f;
		while (board != null && board.IsOperable && isStillInState()) {
			vacuumCountdown = board.AirPressure <= AirlockControlBase.VacuumPressure ? vacuumCountdown - 0.1f : 1f;
			if (vacuumCountdown <= 0f) {
				break;
			}
			if (await UniTask.Delay(AirlockControlBase.BUSY_DELAY, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return false;
			}
		}
#pragma warning disable Harmony003
		return !token.IsCancellationRequested && board != null;
#pragma warning restore Harmony003
	}

	/// <summary>Runs the cancellable standard airlock pressurisation sequence.</summary>
	private static async UniTask RunStandardPressurize(AirlockControl board, bool skipDoorDelay) {
		if (!CanStartMasterCycle("RunStandardPressurize", board)) {
			return;
		}

		var (cts, cycleId) = BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosed(board, skipDoorDelay, token)) {
				return;
			}
			if (board == null || !board.IsOperable || board.AirlockControlState != AirlockControlState.Pressurizing) {
				AbortMidCycle(board);
				return;
			}

			foreach (IPoweredVent vent in board.PoweredVents) {
				if (!IsVentAlive(vent)) {
					continue;
				}
				vent.ExternalPressure = Chemistry.OneAtmosphere;
				vent.InternalPressure = PressurekPa.Zero;
				OnServer.Interact(vent.InteractOnOff, 1);
				OnServer.Interact(vent.InteractMode, 0);
			}

			PressurekPa target = Chemistry.OneAtmosphere * 0.9900000095367432;
			if (!await WaitForPressureAsync(board, target, () => board.AirlockControlState == AirlockControlState.Pressurizing, token)) {
				return;
			}
			if (!board.IsOperable || board.AirlockControlState != AirlockControlState.Pressurizing) {
				AbortMidCycle(board);
				return;
			}

			StopVentsPostPressurize(board);

			if (await UniTask.Delay(AirlockControlBase.END_DELAY, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return;
			}
			if (board == null || !board.IsOperable || board.AirlockControlState != AirlockControlState.Pressurizing) {
				AbortMidCycle(board);
				return;
			}

			if (board.InteriorAirlock != null) {
				OnServer.Interact(board.InteriorAirlock.InteractOpen, 1);
			}
			board.SetLights(isOn: false);
			board.SetSpeakers(isOn: false);
			BroadcastStateAfterFrame(board, (int)AirlockControlState.Pressurized, cycleId).Forget();
		} finally {
			ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Runs the cancellable standard airlock depressurisation sequence.</summary>
	private static async UniTask RunStandardDepressurize(AirlockControl board) {
		if (!CanStartMasterCycle("RunStandardDepressurize", board)) {
			return;
		}

		var (cts, cycleId) = BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosed(board, skipDoorDelay: false, token)) {
				return;
			}
			if (board == null || !board.IsOperable || board.AirlockControlState != AirlockControlState.Depressurizing) {
				AbortMidCycle(board);
				return;
			}

			foreach (IPoweredVent vent in board.PoweredVents) {
				if (!IsVentAlive(vent)) {
					continue;
				}
				vent.ExternalPressure = PressurekPa.Zero;
				OnServer.Interact(vent.InteractOnOff, 1);
				OnServer.Interact(vent.InteractMode, 1);
				vent.InternalPressure = DefaultDepressurizeInternalMax;
			}

			if (!await WaitForVacuumAsync(board, () => board.AirlockControlState == AirlockControlState.Depressurizing, token)) {
				return;
			}
			if (!board.IsOperable || board.AirlockControlState != AirlockControlState.Depressurizing) {
				AbortMidCycle(board);
				return;
			}

			StopAndResetVents(board);

			if (await UniTask.Delay(1000, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return;
			}
			if (board == null || !board.IsOperable || board.AirlockControlState != AirlockControlState.Depressurizing) {
				AbortMidCycle(board);
				return;
			}

			if (board.ExteriorAirlock != null) {
				OnServer.Interact(board.ExteriorAirlock.InteractOpen, 1);
			}
			board.SetLights(isOn: false);
			board.SetSpeakers(isOn: false);
			BroadcastStateAfterFrame(board, (int)AirlockControlState.Depressurized, cycleId).Forget();
		} finally {
			ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Runs the cancellable advanced airlock pressurisation sequence for interior or exterior gas.</summary>
	private static async UniTask RunAdvancedPressurize(
		AdvancedAirlockControl board,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState,
		bool skipDoorDelay
	) {
		if (!CanStartMasterCycle("RunAdvancedPressurize", board)) {
			return;
		}

		var (cts, cycleId) = BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosed(board, skipDoorDelay, token)) {
				return;
			}
			if (board == null || !board.IsOperable
				|| (board.AirlockControlState != transitState && board.AirlockControlState != endState)
				|| !IsVentAlive(board.InteriorPoweredVent) || !IsVentAlive(board.ExteriorPoweredVent)) {
				AbortMidCycle(board);
				return;
			}

			PressurekPa targetPressure = Chemistry.OneAtmosphere;
			if (transitState == AdvancedAirlockState.PressurizingInternal) {
				targetPressure = board.PressureInternal;
				OnServer.Interact(board.InteriorPoweredVent.InteractOnOff, 1);
				OnServer.Interact(board.InteriorPoweredVent.InteractMode, 0);
				OnServer.Interact(board.ExteriorPoweredVent.InteractOnOff, 0);
				board.InteriorPoweredVent.ExternalPressure = targetPressure;
				board.InteriorPoweredVent.InternalPressure = PressurekPa.Zero;
			} else if (transitState == AdvancedAirlockState.PressurizingExternal) {
				targetPressure = board.PressureExternal;
				OnServer.Interact(board.ExteriorPoweredVent.InteractOnOff, 1);
				OnServer.Interact(board.ExteriorPoweredVent.InteractMode, 0);
				OnServer.Interact(board.InteriorPoweredVent.InteractOnOff, 0);
				board.ExteriorPoweredVent.ExternalPressure = targetPressure;
				board.ExteriorPoweredVent.InternalPressure = PressurekPa.Zero;
			}

			PressurekPa threshold = targetPressure * 0.9900000095367432;
			if (!await WaitForPressureAsync(board, threshold, () => board.AirlockControlState == transitState, token)) {
				return;
			}
			if (!board.IsOperable || (board.AirlockControlState != transitState && board.AirlockControlState != endState)) {
				AbortMidCycle(board);
				return;
			}

			StopVentsPostPressurize(board);

			if (await UniTask.Delay(1000, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return;
			}
			if (board == null || !board.IsOperable || (board.AirlockControlState != transitState && board.AirlockControlState != endState)) {
				AbortMidCycle(board);
				return;
			}

			if (endState == AdvancedAirlockState.PressurizedInternal && board.InteriorAirlock != null) {
				OnServer.Interact(board.InteriorAirlock.InteractOpen, 1);
			} else if (endState == AdvancedAirlockState.PressurizedExternal && board.ExteriorAirlock != null) {
				OnServer.Interact(board.ExteriorAirlock.InteractOpen, 1);
			}
			board.SetLights(isOn: false);
			board.SetSpeakers(isOn: false);
			BroadcastStateAfterFrame(board, (int)endState, cycleId).Forget();
		} finally {
			ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Runs the cancellable advanced airlock depressurisation sequence into the matching pipe network.</summary>
	private static async UniTask RunAdvancedDepressurize(
		AdvancedAirlockControl board,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState,
		bool skipDoorDelay
	) {
		if (!CanStartMasterCycle("RunAdvancedDepressurize", board)) {
			return;
		}

		var (cts, cycleId) = BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosed(board, skipDoorDelay, token)) {
				return;
			}
			if (board == null || !board.IsOperable || board.AirlockControlState != transitState
				|| !IsVentAlive(board.InteriorPoweredVent) || !IsVentAlive(board.ExteriorPoweredVent)) {
				AbortMidCycle(board);
				return;
			}

			if (transitState == AdvancedAirlockState.DepressurizingInternal) {
				board.InteriorPoweredVent.ExternalPressure = PressurekPa.Zero;
				board.InteriorPoweredVent.InternalPressure = DefaultDepressurizeInternalMax;
				OnServer.Interact(board.InteriorPoweredVent.InteractOnOff, 1);
				OnServer.Interact(board.InteriorPoweredVent.InteractMode, 1);
				OnServer.Interact(board.ExteriorPoweredVent.InteractOnOff, 0);
			} else if (transitState == AdvancedAirlockState.DepressurizingExternal) {
				board.ExteriorPoweredVent.ExternalPressure = PressurekPa.Zero;
				board.ExteriorPoweredVent.InternalPressure = DefaultDepressurizeInternalMax;
				OnServer.Interact(board.ExteriorPoweredVent.InteractOnOff, 1);
				OnServer.Interact(board.ExteriorPoweredVent.InteractMode, 1);
				OnServer.Interact(board.InteriorPoweredVent.InteractOnOff, 0);
			}

			if (!await WaitForVacuumAsync(board, () => board.AirlockControlState == transitState, token)) {
				return;
			}
			if (!board.IsOperable || board.AirlockControlState != transitState) {
				AbortMidCycle(board);
				return;
			}

			StopAndResetVents(board);
			BroadcastStateAfterFrame(board, (int)endState, cycleId).Forget();
		} finally {
			ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Resets vents, lights, and speakers when a cycle terminates unexpectedly mid-flight.</summary>
	private static void AbortMidCycle(AirlockControlBase board) {
		if (board == null) {
			return;
		}
		StopAndResetVents(board);
		board.SetLights(isOn: false);
		board.SetSpeakers(isOn: false);
		ConsoleBoardHost.NotifyDirty(board);
	}

	/// <summary>Defers the final state broadcast until <c>AirlockProcessing</c> settles so chained transitions start cleanly.</summary>
	private static async UniTaskVoid BroadcastStateAfterFrame(AirlockControlBase board, int stateFlag, long cycleId) {
		CancellationToken destroyToken = board.GetCancellationTokenOnDestroy();
		while (board != null && board.AirlockProcessing.Status == UniTaskStatus.Pending) {
			if (await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate, destroyToken).SuppressCancellationThrow()) {
				PruneCycleId(board, cycleId);
				return;
			}
		}
		if (board == null || destroyToken.IsCancellationRequested) {
			PruneCycleId(board, cycleId);
			return;
		}
		if (_latestCycleIds.TryGetValue(board, out CycleIdBox current) && current.Value == cycleId) {
			_latestCycleIds.Remove(board);
			BroadcastState(board, stateFlag);
		}
	}

	/// <summary>Removes <paramref name="cycleId"/> from the latest-cycle table if no newer cycle replaced it.</summary>
	private static void PruneCycleId(AirlockControlBase board, long cycleId) {
		if (!ReferenceEquals(board, null) && _latestCycleIds.TryGetValue(board, out CycleIdBox current) && current.Value == cycleId) {
			_latestCycleIds.Remove(board);
		}
	}

	/// <summary>Logs diagnostic device state when a cycle or cancel command is blocked by <c>IsOperable == false</c>.</summary>
	private static void LogInoperableState(string context, AirlockControlBase board) {
		string ventDetail = board is AdvancedAirlockControl adv
			? $"extVent={IsVentAlive(adv.ExteriorPoweredVent)}, intVent={IsVentAlive(adv.InteriorPoweredVent)}"
			: $"vents={board.PoweredVents?.Count ?? 0}";
		DelightfulDiegeticsPlugin.Log?.LogWarning(
			$"[Airlock] {context} blocked (IsOperable=false) on {board.GetType().Name}#{board.ReferenceId}: " +
			$"state={board.GetStateString()}, linked={board.LinkedDevices?.Count ?? 0}, " +
			$"extDoor={board.ExteriorAirlock != null}(locked={board.ExteriorAirlock?.IsLocked}, state={board.ExteriorAirlock?.InteractLock?.State}, pwr={board.ExteriorAirlock?.Powered}), " +
			$"intDoor={board.InteriorAirlock != null}(locked={board.InteriorAirlock?.IsLocked}, state={board.InteriorAirlock?.InteractLock?.State}, pwr={board.InteriorAirlock?.Powered}), " +
			$"sensors={board.GasSensors?.Count ?? 0}, {ventDetail}"
		);
	}
}
