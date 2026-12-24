// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Cysharp.Threading.Tasks;
using DelightfulDiegetics.Boards;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Executes cancellable standard and advanced airlock pressurisation/depressurisation cycles
/// for <see cref="AirlockControlPatches"/>.
/// </summary>
internal static class AirlockCycleRunner {
	/// <summary>Cancels and disposes all tracked airlock cycle tokens on world teardown or shutdown.</summary>
	public static void ClearSessionState() => AirlockCycleTokenStore.ClearSessionState();

	/// <summary>Cancels and disposes the active cycle token for <paramref name="board"/> and invalidates pending broadcasts.</summary>
	public static void CancelActiveCycle(AirlockControlBase board) => AirlockCycleTokenStore.CancelActiveCycle(board);

	/// <summary>Turns off all linked powered vents and resets their pressure targets to safe defaults.</summary>
	public static void StopAndResetVents(AirlockControlBase board) => AirlockVentController.StopAndResetVents(board);

	/// <summary>Closes the opposite door, opens the chosen door, turns off warning indicators, and broadcasts the settled state.</summary>
	public static void FinishImmediateOpen(AirlockControlBase board, bool openInterior, int finalStateFlag) {
		AirlockVentController.CloseAirlockDoor(board, closeInterior: !openInterior);
		AirlockVentController.OpenAirlockDoor(board, openInterior);
		board.SetLights(isOn: false);
		board.SetSpeakers(isOn: false);
		AirlockCycleTokenStore.BroadcastState(board, finalStateFlag);
	}

	/// <summary>Turns off warning indicators and broadcasts a disabled state without opening either door.</summary>
	public static void FinishDisabledWithoutOpening(AirlockControlBase board, int disabledStateFlag) {
		board.SetLights(isOn: false);
		board.SetSpeakers(isOn: false);
		AirlockCycleTokenStore.BroadcastState(board, disabledStateFlag);
	}

	/// <summary>Broadcasts <paramref name="stateFlag"/> to all clients and marks the board dirty for UI refresh.</summary>
	public static void BroadcastState(AirlockControlBase board, int stateFlag) => AirlockCycleTokenStore.BroadcastState(board, stateFlag);

	/// <summary>Logs diagnostic device state when a cycle or cancel command is blocked by <c>IsOperable == false</c>.</summary>
	public static void LogInoperableState(string context, AirlockControlBase board) => AirlockVentController.LogInoperableState(context, board);

	/// <summary>Runs the cancellable standard airlock pressurisation sequence.</summary>
	public static async UniTask RunStandardPressurize(AirlockControl board, bool skipDoorDelay) {
		if (!CanStartMasterCycle("RunStandardPressurize", board)) {
			return;
		}

		var (cts, cycleId) = AirlockCycleTokenStore.BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosedAsync(board, skipDoorDelay, token)) {
				return;
			}
			if (!IsStandardInState(board, AirlockControlState.Pressurizing)) {
				AbortMidCycle(board, cycleId);
				return;
			}

			AirlockVentController.ConfigureStandardPressurizeVents(board);

			PressurekPa target = Chemistry.OneAtmosphere * 0.9900000095367432;
			if (!await WaitForPressureAsync(board, target, () => board.AirlockControlState == AirlockControlState.Pressurizing, token)) {
				return;
			}
			if (!await FinaliseStandardCycleAsync(board, AirlockControlState.Pressurizing, AirlockControlBase.END_DELAY, stopPostPressurize: true, cycleId, token)) {
				return;
			}

			CompleteCycleAndOpenDoor(board, openInterior: true, (int)AirlockControlState.Pressurized, cycleId);
		} finally {
			AirlockCycleTokenStore.ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Runs the cancellable standard airlock depressurisation sequence.</summary>
	public static async UniTask RunStandardDepressurize(AirlockControl board) {
		if (!CanStartMasterCycle("RunStandardDepressurize", board)) {
			return;
		}

		var (cts, cycleId) = AirlockCycleTokenStore.BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosedAsync(board, skipDoorDelay: false, token)) {
				return;
			}
			if (!IsStandardInState(board, AirlockControlState.Depressurizing)) {
				AbortMidCycle(board, cycleId);
				return;
			}

			AirlockVentController.ConfigureStandardDepressurizeVents(board);

			if (!await WaitForVacuumAsync(board, () => board.AirlockControlState == AirlockControlState.Depressurizing, token)) {
				return;
			}
			if (!await FinaliseStandardCycleAsync(board, AirlockControlState.Depressurizing, 1000, stopPostPressurize: false, cycleId, token)) {
				return;
			}

			CompleteCycleAndOpenDoor(board, openInterior: false, (int)AirlockControlState.Depressurized, cycleId);
		} finally {
			AirlockCycleTokenStore.ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Runs the cancellable advanced airlock pressurisation sequence for interior or exterior gas.</summary>
	public static async UniTask RunAdvancedPressurize(
		AdvancedAirlockControl board,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState,
		bool skipDoorDelay
	) {
		if (!CanStartMasterCycle("RunAdvancedPressurize", board)) {
			return;
		}

		var (cts, cycleId) = AirlockCycleTokenStore.BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosedAsync(board, skipDoorDelay, token)) {
				return;
			}
			if (!IsAdvancedOperableWithVents(board, transitState, endState)) {
				AbortMidCycle(board, cycleId);
				return;
			}

			PressurekPa targetPressure = AirlockVentController.ConfigureAdvancedPressurizeVents(board, transitState);
			PressurekPa threshold = targetPressure * 0.9900000095367432;
			if (!await WaitForPressureAsync(board, threshold, () => board.AirlockControlState == transitState, token)) {
				return;
			}
			if (!await FinaliseAdvancedPressurizeAsync(board, transitState, endState, cycleId, token)) {
				return;
			}

			bool openInterior = endState == AdvancedAirlockState.PressurizedInternal;
			if (openInterior || endState == AdvancedAirlockState.PressurizedExternal) {
				AirlockVentController.OpenAirlockDoor(board, openInterior);
			}
			board.SetLights(isOn: false);
			board.SetSpeakers(isOn: false);
			AirlockCycleTokenStore.BroadcastStateAfterFrame(board, (int)endState, cycleId).Forget();
		} finally {
			AirlockCycleTokenStore.ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Runs the cancellable advanced airlock depressurisation sequence into the matching pipe network.</summary>
	public static async UniTask RunAdvancedDepressurize(
		AdvancedAirlockControl board,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState,
		bool skipDoorDelay
	) {
		if (!CanStartMasterCycle("RunAdvancedDepressurize", board)) {
			return;
		}

		var (cts, cycleId) = AirlockCycleTokenStore.BeginCycleToken(board);
		CancellationToken token = cts.Token;
		try {
			if (!await WaitDoorsClosedAsync(board, skipDoorDelay, token)) {
				return;
			}
			if (!IsAdvancedOperableWithVents(board, transitState, transitState)) {
				AbortMidCycle(board, cycleId);
				return;
			}

			AirlockVentController.ConfigureAdvancedDepressurizeVents(board, transitState);

			if (!await WaitForVacuumAsync(board, () => board.AirlockControlState == transitState, token)) {
				return;
			}
			if (!board.IsOperable || board.AirlockControlState != transitState) {
				AbortMidCycle(board, cycleId);
				return;
			}

			AirlockVentController.StopAndResetVents(board);
			AirlockCycleTokenStore.BroadcastStateAfterFrame(board, (int)endState, cycleId).Forget();
		} finally {
			AirlockCycleTokenStore.ReleaseCycleToken(board, cts);
		}
	}

	/// <summary>Returns whether a standard airlock is still alive, operable, and in <paramref name="expected"/>.</summary>
	private static bool IsStandardInState(AirlockControl board, AirlockControlState expected) {
		return board != null && board.IsOperable && board.AirlockControlState == expected;
	}

	/// <summary>Returns whether an advanced airlock is operable, in one of the expected states, and has both vents alive.</summary>
	private static bool IsAdvancedOperableWithVents(
		AdvancedAirlockControl board,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState
	) {
		return board != null
			&& board.IsOperable
			&& (board.AirlockControlState == transitState || board.AirlockControlState == endState)
			&& AirlockVentController.IsVentAlive(board.InteriorPoweredVent)
			&& AirlockVentController.IsVentAlive(board.ExteriorPoweredVent);
	}

	/// <summary>Opens the destination door, clears indicators, and schedules the final state broadcast.</summary>
	private static void CompleteCycleAndOpenDoor(AirlockControlBase board, bool openInterior, int finalState, long cycleId) {
		AirlockVentController.OpenAirlockDoor(board, openInterior);
		board.SetLights(isOn: false);
		board.SetSpeakers(isOn: false);
		AirlockCycleTokenStore.BroadcastStateAfterFrame(board, finalState, cycleId).Forget();
	}

	/// <summary>Stops vents, waits for the settling delay, and verifies the standard airlock state remained intact.</summary>
	private static async UniTask<bool> FinaliseStandardCycleAsync(
		AirlockControl board,
		AirlockControlState expectedState,
		int delayMs,
		bool stopPostPressurize,
		long cycleId,
		CancellationToken token
	) {
		if (!IsStandardInState(board, expectedState)) {
			AbortMidCycle(board, cycleId);
			return false;
		}
		if (stopPostPressurize) {
			AirlockVentController.StopVentsPostPressurize(board);
		} else {
			AirlockVentController.StopAndResetVents(board);
		}
		if (await UniTask.Delay(delayMs, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
			return false;
		}
		if (!IsStandardInState(board, expectedState)) {
			AbortMidCycle(board, cycleId);
			return false;
		}
		return true;
	}

	/// <summary>Stops vents, waits 1 second, and verifies the advanced airlock remained in transit or end state.</summary>
	private static async UniTask<bool> FinaliseAdvancedPressurizeAsync(
		AdvancedAirlockControl board,
		AdvancedAirlockState transitState,
		AdvancedAirlockState endState,
		long cycleId,
		CancellationToken token
	) {
		if (!board.IsOperable || (board.AirlockControlState != transitState && board.AirlockControlState != endState)) {
			AbortMidCycle(board, cycleId);
			return false;
		}
		AirlockVentController.StopVentsPostPressurize(board);
		if (await UniTask.Delay(1000, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
			return false;
		}
		if (board == null || !board.IsOperable || (board.AirlockControlState != transitState && board.AirlockControlState != endState)) {
			AbortMidCycle(board, cycleId);
			return false;
		}
		return true;
	}

	/// <summary>Activates warning lights/speakers, closes both airlock doors, and awaits their completion.</summary>
	private static async UniTask<bool> WaitDoorsClosedAsync(AirlockControlBase board, bool skipDoorDelay, CancellationToken token) {
		if (skipDoorDelay && AirlockVentController.AreBothDoorsClosed(board)) {
			return !token.IsCancellationRequested;
		}
		if (!await ActivateWarningsAsync(board, skipDoorDelay, token)) {
			return false;
		}
		AirlockVentController.CloseBothDoors(board);
		if (await UniTask.Delay(AirlockControlBase.DOOR_DELAY, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
			return false;
		}
		return await WaitDoorsIdleAsync(board, token);
	}

	/// <summary>Turns on warning lights and speakers and waits for the pre-close warning delay when configured.</summary>
	private static async UniTask<bool> ActivateWarningsAsync(AirlockControlBase board, bool skipDoorDelay, CancellationToken token) {
		if (board.WarningLights.Count == 0 && board.Speakers.Count == 0) {
			return true;
		}
		board.SetLights(isOn: true);
		board.SetSpeakers(isOn: true);
		if (skipDoorDelay) {
			return true;
		}
		return !await UniTask.Delay(AirlockControlBase.WARNING_DELAY, ignoreTimeScale: false, PlayerLoopTiming.Update, token).SuppressCancellationThrow();
	}

	/// <summary>Awaits frame-by-frame until neither airlock door is animating.</summary>
	private static async UniTask<bool> WaitDoorsIdleAsync(AirlockControlBase board, CancellationToken token) {
		while ((board.ExteriorAirlock != null && board.ExteriorAirlock.IsDeviceActive)
			|| (board.InteriorAirlock != null && board.InteriorAirlock.IsDeviceActive)) {
			if (await UniTask.NextFrame(token).SuppressCancellationThrow()) {
				return false;
			}
		}
		return !token.IsCancellationRequested;
	}

	/// <summary>Verifies simulation authority, master status, and operability before starting a cycle.</summary>
	private static bool CanStartMasterCycle(string context, AirlockControlBase board) {
		if (board == null || !GameManager.RunSimulation || !board.IsOperable || board.MasterMotherboard != null) {
			if (board != null && GameManager.RunSimulation && board.MasterMotherboard == null && !board.IsOperable) {
				AirlockVentController.LogInoperableState(context, board);
			}
			if (board != null) {
				board.RefreshScreen();
			}
			return false;
		}
		return true;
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
		return !token.IsCancellationRequested && board != null;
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
		return !token.IsCancellationRequested && board != null;
	}

	/// <summary>Resets vents, lights, and speakers when a cycle terminates unexpectedly mid-flight, transitioning to Disabled if inoperable.</summary>
	private static void AbortMidCycle(AirlockControlBase board, long cycleId) {
		if (board == null) {
			return;
		}
		AirlockVentController.StopAndResetVents(board);
		board.SetLights(isOn: false);
		board.SetSpeakers(isOn: false);
		if (!board.IsOperable) {
			int disabledFlag = board is AdvancedAirlockControl
				? (int)AdvancedAirlockState.Disabled
				: (int)AirlockControlState.Disabled;
			AirlockCycleTokenStore.BroadcastStateAfterFrame(board, disabledFlag, cycleId).Forget();
		}
		ConsoleBoardHost.NotifyDirty(board);
	}
}

/// <summary>
/// Manages per-board airlock cycle cancellation tokens and deferred state broadcasts.
/// </summary>
internal static class AirlockCycleTokenStore {
	private static readonly Dictionary<AirlockControlBase, CancellationTokenSource> ActiveCycles = new();
	private static ConditionalWeakTable<AirlockControlBase, CycleIdBox> _latestCycleIds = new();
	private static long _nextCycleId;

	/// <summary>Reference-type wrapper storing the latest airlock cycle token ID in a <see cref="ConditionalWeakTable{TKey, TValue}"/>.</summary>
	private sealed class CycleIdBox {
		public long Value;
	}

	/// <summary>Cancels and disposes all tracked airlock cycle tokens on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		foreach (CancellationTokenSource cts in ActiveCycles.Values) {
			try {
				cts.Cancel();
				cts.Dispose();
			} catch {
				// Ignore teardown races on destroyed Unity objects.
			}
		}
		ActiveCycles.Clear();
		_latestCycleIds = new ConditionalWeakTable<AirlockControlBase, CycleIdBox>();
	}

	/// <summary>Cancels any prior cycle and creates a new destroy-linked cancellation token and cycle ID for <paramref name="board"/>.</summary>
	public static (CancellationTokenSource cts, long cycleId) BeginCycleToken(AirlockControlBase board) {
		CancelActiveCycle(board);
		long cycleId = ++_nextCycleId;
		_latestCycleIds.GetOrCreateValue(board).Value = cycleId;
		CancellationToken destroyToken = board.GetCancellationTokenOnDestroy();
		CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(destroyToken);
		ActiveCycles[board] = cts;
		return (cts, cycleId);
	}

	/// <summary>Cancels and disposes the active cycle token for <paramref name="board"/> and invalidates pending broadcasts.</summary>
	public static void CancelActiveCycle(AirlockControlBase board) {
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
	public static void ReleaseCycleToken(AirlockControlBase board, CancellationTokenSource cts) {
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

	/// <summary>Broadcasts <paramref name="stateFlag"/> to all clients and marks the board dirty for UI refresh.</summary>
	public static void BroadcastState(AirlockControlBase board, int stateFlag) {
		Motherboard.UseComputer(3, board.ReferenceId, board.ReferenceId, stateFlag, sendToAll: true);
		ConsoleBoardHost.NotifyDirty(board);
	}

	/// <summary>Defers the final state broadcast until <c>AirlockProcessing</c> settles so chained transitions start cleanly.</summary>
	public static async UniTaskVoid BroadcastStateAfterFrame(AirlockControlBase board, int stateFlag, long cycleId) {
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
}

/// <summary>
/// Controls powered vents, airlock doors, and inoperable-state diagnostics for <see cref="AirlockCycleRunner"/>.
/// </summary>
internal static class AirlockVentController {
	private static readonly PressurekPa DefaultDepressurizeInternalMax = new(50662.5);

	/// <summary>Returns <c>true</c> if <paramref name="vent"/> is a live Unity object.</summary>
	public static bool IsVentAlive(IPoweredVent vent) => vent is UnityEngine.Object obj && obj != null;

	/// <summary>Returns whether both exterior and interior doors exist and are already closed.</summary>
	public static bool AreBothDoorsClosed(AirlockControlBase board) {
		return board.ExteriorAirlock != null && !board.ExteriorAirlock.IsOpen
			&& board.InteriorAirlock != null && !board.InteriorAirlock.IsOpen;
	}

	/// <summary>Closes either the interior or exterior airlock door when present.</summary>
	public static void CloseAirlockDoor(AirlockControlBase board, bool closeInterior) {
		Door door = closeInterior ? board.InteriorAirlock : board.ExteriorAirlock;
		if (door != null && door.IsOpen) {
			OnServer.Interact(door.InteractOpen, 0);
		}
	}

	/// <summary>Opens either the interior or exterior airlock door when present.</summary>
	public static void OpenAirlockDoor(AirlockControlBase board, bool openInterior) {
		Door door = openInterior ? board.InteriorAirlock : board.ExteriorAirlock;
		if (door != null) {
			OnServer.Interact(door.InteractOpen, 1);
		}
	}

	/// <summary>Issues close commands to both airlock doors if present.</summary>
	public static void CloseBothDoors(AirlockControlBase board) {
		if (board.ExteriorAirlock != null) {
			OnServer.Interact(board.ExteriorAirlock.InteractOpen, 0);
		}
		if (board.InteriorAirlock != null) {
			OnServer.Interact(board.InteriorAirlock.InteractOpen, 0);
		}
	}

	/// <summary>Turns off all linked powered vents and resets their pressure targets to safe defaults.</summary>
	public static void StopAndResetVents(AirlockControlBase board) {
		if (board == null || board.PoweredVents == null) {
			return;
		}
		for (int i = 0; i < board.PoweredVents.Count; i++) {
			IPoweredVent vent = board.PoweredVents[i];
			if (!IsVentAlive(vent)) continue;
			vent.ExternalPressure = Chemistry.OneAtmosphere;
			vent.InternalPressure = PressurekPa.Zero;
			OnServer.Interact(vent.InteractOnOff, 0);
			OnServer.Interact(vent.InteractMode, 0);
		}
	}

	/// <summary>Turns off linked vents in inward mode after pressurisation completes (matching vanilla).</summary>
	public static void StopVentsPostPressurize(AirlockControlBase board) {
		if (board == null || board.PoweredVents == null) {
			return;
		}
		foreach (IPoweredVent vent in board.PoweredVents) {
			if (!IsVentAlive(vent)) continue;
			OnServer.Interact(vent.InteractOnOff, 0);
			OnServer.Interact(vent.InteractMode, 1);
		}
	}

	/// <summary>Switches all standard airlock vents to outward pressurisation mode.</summary>
	public static void ConfigureStandardPressurizeVents(AirlockControl board) {
		foreach (IPoweredVent vent in board.PoweredVents) {
			if (!IsVentAlive(vent)) continue;
			vent.ExternalPressure = Chemistry.OneAtmosphere;
			vent.InternalPressure = PressurekPa.Zero;
			OnServer.Interact(vent.InteractOnOff, 1);
			OnServer.Interact(vent.InteractMode, 0);
		}
	}

	/// <summary>Switches all standard airlock vents to inward depressurisation mode.</summary>
	public static void ConfigureStandardDepressurizeVents(AirlockControl board) {
		foreach (IPoweredVent vent in board.PoweredVents) {
			if (!IsVentAlive(vent)) continue;
			vent.ExternalPressure = PressurekPa.Zero;
			OnServer.Interact(vent.InteractOnOff, 1);
			OnServer.Interact(vent.InteractMode, 1);
			vent.InternalPressure = DefaultDepressurizeInternalMax;
		}
	}

	/// <summary>Activates the appropriate interior or exterior vent for advanced pressurisation and returns its target pressure.</summary>
	public static PressurekPa ConfigureAdvancedPressurizeVents(AdvancedAirlockControl board, AdvancedAirlockState transitState) {
		if (transitState == AdvancedAirlockState.PressurizingInternal) {
			PressurekPa target = board.PressureInternal;
			EnableVentOutward(board.InteriorPoweredVent, board.ExteriorPoweredVent, target);
			return target;
		}
		if (transitState == AdvancedAirlockState.PressurizingExternal) {
			PressurekPa target = board.PressureExternal;
			EnableVentOutward(board.ExteriorPoweredVent, board.InteriorPoweredVent, target);
			return target;
		}
		return Chemistry.OneAtmosphere;
	}

	/// <summary>Activates the appropriate interior or exterior vent for advanced depressurisation.</summary>
	public static void ConfigureAdvancedDepressurizeVents(AdvancedAirlockControl board, AdvancedAirlockState transitState) {
		if (transitState == AdvancedAirlockState.DepressurizingInternal) {
			EnableVentInward(board.InteriorPoweredVent, board.ExteriorPoweredVent);
		} else if (transitState == AdvancedAirlockState.DepressurizingExternal) {
			EnableVentInward(board.ExteriorPoweredVent, board.InteriorPoweredVent);
		}
	}

	/// <summary>Logs diagnostic device state when a cycle or cancel command is blocked by <c>IsOperable == false</c>.</summary>
	public static void LogInoperableState(string context, AirlockControlBase board) {
		string ventDetail = FormatVentDiagnostic(board);
		string extDoor = FormatDoorDiagnostic(board.ExteriorAirlock);
		string intDoor = FormatDoorDiagnostic(board.InteriorAirlock);
		DelightfulDiegeticsPlugin.Log?.LogWarning(
			$"[Airlock] {context} blocked (IsOperable=false) on {board.GetType().Name}#{board.ReferenceId}: " +
			$"state={board.GetStateString()}, linked={board.LinkedDevices?.Count ?? 0}, " +
			$"extDoor={extDoor}, intDoor={intDoor}, sensors={board.GasSensors?.Count ?? 0}, {ventDetail}"
		);
	}

	/// <summary>Turns <paramref name="activeVent"/> on in outward mode to <paramref name="targetPressure"/> and turns <paramref name="inactiveVent"/> off.</summary>
	private static void EnableVentOutward(IPoweredVent activeVent, IPoweredVent inactiveVent, PressurekPa targetPressure) {
		OnServer.Interact(activeVent.InteractOnOff, 1);
		OnServer.Interact(activeVent.InteractMode, 0);
		OnServer.Interact(inactiveVent.InteractOnOff, 0);
		activeVent.ExternalPressure = targetPressure;
		activeVent.InternalPressure = PressurekPa.Zero;
	}

	/// <summary>Turns <paramref name="activeVent"/> on in inward vacuum mode and turns <paramref name="inactiveVent"/> off.</summary>
	private static void EnableVentInward(IPoweredVent activeVent, IPoweredVent inactiveVent) {
		activeVent.ExternalPressure = PressurekPa.Zero;
		activeVent.InternalPressure = DefaultDepressurizeInternalMax;
		OnServer.Interact(activeVent.InteractOnOff, 1);
		OnServer.Interact(activeVent.InteractMode, 1);
		OnServer.Interact(inactiveVent.InteractOnOff, 0);
	}

	/// <summary>Formats a door's null, lock, and power state for diagnostic logging.</summary>
	private static string FormatDoorDiagnostic(Door door) {
		if (door == null) {
			return "False";
		}
		return $"True(locked={door.IsLocked}, state={door.InteractLock?.State}, pwr={door.Powered})";
	}

	/// <summary>Formats linked vent diagnostics for standard or advanced airlocks.</summary>
	private static string FormatVentDiagnostic(AirlockControlBase board) {
		if (board is AdvancedAirlockControl adv) {
			return $"extVent={IsVentAlive(adv.ExteriorPoweredVent)}, intVent={IsVentAlive(adv.InteriorPoweredVent)}";
		}
		return $"vents={board.PoweredVents?.Count ?? 0}";
	}
}
