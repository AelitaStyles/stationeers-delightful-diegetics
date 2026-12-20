// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Threading;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Cysharp.Threading.Tasks;
using DelightfulDiegetics.Boards;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Handles post-load circuitboard rehydration for <see cref="ConsoleBoardPatches"/>,
/// waiting for the console data cable network and linked devices to finish deserialising.
/// </summary>
internal static class ConsoleBoardRehydrator {
	private static readonly HashSet<Circuitboard> RehydratingBoards = new();

	/// <summary>Clears tracked post-load rehydration tasks on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		RehydratingBoards.Clear();
	}

	/// <summary>Queues a single post-load rehydration task for <paramref name="board"/> if not already running.</summary>
	public static void ScheduleRehydrateAfterLoad(Circuitboard board) {
		if (board == null || !RehydratingBoards.Add(board)) {
			return;
		}
		RehydrateAfterLoadAsync(board).Forget();
	}

	/// <summary>
	/// Waits for world loading to reach <see cref="GameState.Running"/> and for the console's data
	/// cable network and linked devices to finish deserialising, then restores board state.
	/// </summary>
	private static async UniTaskVoid RehydrateAfterLoadAsync(Circuitboard board) {
		try {
			CancellationToken token = board.GetCancellationTokenOnDestroy();
			if (!await WaitForRunningStateAsync(board, token)) {
				return;
			}
			if (!await WaitForLinkedDevicesAsync(board, token)) {
				return;
			}
			if (!IsReadyForRehydration(board)) {
				return;
			}

			if (board is AirlockControlBase airlockBoard) {
				airlockBoard._initialize = true;
			}

			// First pass populates door/vent/sensor slots from LinkedDevices.
			board.OnDeviceListChanged();
			await LockAirlockDevicesAndInitialiseAsync(board, token);
		} finally {
			if (!ReferenceEquals(board, null)) {
				RehydratingBoards.Remove(board);
			}
		}
	}

	/// <summary>Waits until world loading has reached <see cref="GameState.Running"/>.</summary>
	private static async UniTask<bool> WaitForRunningStateAsync(Circuitboard board, CancellationToken token) {
		while (board != null && GameManager.GameState != GameState.Running) {
			if (await UniTask.Delay(100, ignoreTimeScale: true, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return false;
			}
		}
		return board != null;
	}

	/// <summary>Waits up to 6 seconds for linked devices and the console data cable network to finish connecting.</summary>
	private static async UniTask<bool> WaitForLinkedDevicesAsync(Circuitboard board, CancellationToken token) {
		float deadline = Time.unscaledTime + 6.0f;
		while (board != null && Time.unscaledTime < deadline) {
			if (await UniTask.Delay(100, ignoreTimeScale: true, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return false;
			}
			if (PollNetworkConnection(board)) {
				return true;
			}
		}
		return board != null;
	}

	/// <summary>Checks whether <paramref name="board"/>'s data cable network is ready and all linked devices are connected.</summary>
	private static bool PollNetworkConnection(Circuitboard board) {
		if (board == null || board.ParentComputer == null) {
			return false;
		}
		if (board.ParentComputer.DataCableNetwork == null) {
			Device computerDevice = board.ParentComputer.AsDevice();
			if (computerDevice != null) {
				computerDevice.InitializeDataConnection();
			}
			return false;
		}
		return board.LinkedDevices != null && board.LinkedDevices.Count > 0 && AreAllLinkedDevicesConnected(board);
	}

	/// <summary>Returns whether simulation is running and <paramref name="board"/> still has a parent console and linked devices.</summary>
	private static bool IsReadyForRehydration(Circuitboard board) {
		return board != null
			&& GameManager.RunSimulation
			&& GameManager.GameState == GameState.Running
			&& board.ParentComputer != null
			&& board.LinkedDevices != null
			&& board.LinkedDevices.Count > 0;
	}

	/// <summary>
	/// Ensures linked airlock doors and vents are locked immediately, waits for lock states to settle,
	/// and initialises any airlock still sitting in <c>Disabled</c>.
	/// </summary>
	private static async UniTask LockAirlockDevicesAndInitialiseAsync(Circuitboard board, CancellationToken token) {
		if (board == null || board.ParentComputer == null) {
			return;
		}

		if (board is not AirlockControlBase airlock || airlock.MasterMotherboard != null) {
			board.ParentComputer.CheckStatus();
			ConsoleBoardHost.NotifyDirty(board);
			return;
		}

		if (!await WaitForAirlockLocksAsync(airlock, token)) {
			return;
		}
		if (airlock == null || airlock.ParentComputer == null || !GameManager.RunSimulation || GameManager.GameState != GameState.Running) {
			return;
		}

		AirlockInitialiser.InitialiseDisabledAirlock(board);
		airlock.ParentComputer.CheckStatus();
		ConsoleBoardHost.NotifyDirty(airlock);
	}

	/// <summary>Locks connected airlock doors/vents and polls briefly until <c>IsOperable</c> settles.</summary>
	private static async UniTask<bool> WaitForAirlockLocksAsync(AirlockControlBase airlock, CancellationToken token) {
		AirlockInitialiser.ForceLockConnectedAirlockDevices(airlock);
		float lockDeadline = Time.unscaledTime + 1.5f;
		while (airlock != null && !airlock.IsOperable && Time.unscaledTime < lockDeadline) {
			if (await UniTask.Delay(50, ignoreTimeScale: true, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return false;
			}
			if (airlock == null || airlock.ParentComputer == null) {
				return false;
			}
			AirlockInitialiser.ForceLockConnectedAirlockDevices(airlock);
		}
		return airlock != null;
	}

	/// <summary>Returns <c>true</c> once every non-null linked device on <paramref name="board"/> reports connected.</summary>
	private static bool AreAllLinkedDevicesConnected(Circuitboard board) {
		if (board.LinkedDevices == null || board.LinkedDevices.Count == 0) {
			return false;
		}
		for (int i = 0; i < board.LinkedDevices.Count; i++) {
			Device device = board.LinkedDevices[i];
			if (device != null && !board.IsDeviceConnected(device)) {
				return false;
			}
		}
		return true;
	}
}

/// <summary>
/// Handles synchronous airlock initialisation fixes and door/vent lock synchronisation.
/// </summary>
internal static class AirlockInitialiser {
	/// <summary>Aligns <paramref name="vent"/>'s lock state with whether it is linked and connected to <paramref name="board"/>.</summary>
	public static void SyncVentLock(AirlockControlBase board, IPoweredVent vent) {
		if (vent is not Device ventDevice || ventDevice == null || vent.InteractLock == null) {
			return;
		}
		bool connected = board.LinkedDevices.Contains(ventDevice) && board.IsDeviceConnected(ventDevice);
		if (connected != vent.IsLocked) {
			OnServer.Interact(vent.InteractLock, connected ? 1 : 0);
		}
	}

	/// <summary>Initialises a standard <see cref="AirlockControl"/> board safely without double-starting pressurisation.</summary>
	public static void InitializeStandardAirlock(AirlockControl board) {
		if (board.MasterMotherboard != null) {
			board.RefreshScreen();
			return;
		}
		if (!GameManager.RunSimulation) {
			return;
		}
		if (!board.IsOperable) {
			board.AirlockControlState = AirlockControlState.Disabled;
			board.ParentComputer?.CheckStatus();
			return;
		}
		if (board.AirlockControlState == AirlockControlState.Disabled) {
			InitialiseStandardAirlockDoors(board);
		}
		board.ParentComputer?.CheckStatus();
	}

	/// <summary>Initialises an <see cref="AdvancedAirlockControl"/> board safely without aborting pressurisation.</summary>
	public static void InitializeAdvancedAirlock(AdvancedAirlockControl board) {
		if (board.MasterMotherboard != null) {
			board.RefreshScreen();
			return;
		}
		if (!GameManager.RunSimulation) {
			return;
		}
		if (!board.IsOperable) {
			board.AirlockControlState = AdvancedAirlockState.Disabled;
			board.ParentComputer?.CheckStatus();
			return;
		}
		if (board.AirlockControlState == AdvancedAirlockState.Disabled) {
			InitialiseAdvancedAirlockDoors(board);
		}
		board.ParentComputer?.CheckStatus();
	}

	/// <summary>Invokes <c>InitializeAirlock</c> on operable airlocks still in the <c>Disabled</c> state.</summary>
	public static void InitialiseDisabledAirlock(Circuitboard board) {
		if (board is AirlockControl stdAirlock && stdAirlock.IsOperable && stdAirlock.AirlockControlState == AirlockControlState.Disabled) {
			stdAirlock.InitializeAirlock();
		} else if (board is AdvancedAirlockControl advAirlock && advAirlock.IsOperable && advAirlock.AirlockControlState == AdvancedAirlockState.Disabled) {
			advAirlock.InitializeAirlock();
		}
	}

	/// <summary>Locks connected airlock doors and powered vents immediately, bypassing animator gating during load.</summary>
	public static void ForceLockConnectedAirlockDevices(AirlockControlBase airlock) {
		LockDoorImmediate(airlock, airlock.ExteriorAirlock);
		LockDoorImmediate(airlock, airlock.InteriorAirlock);

		if (airlock.PoweredVents == null) {
			return;
		}
		for (int i = 0; i < airlock.PoweredVents.Count; i++) {
			IPoweredVent vent = airlock.PoweredVents[i];
			if (vent is Device ventDevice && ventDevice != null && airlock.IsDeviceConnected(ventDevice) && !vent.IsLocked && vent.InteractLock != null) {
				OnServer.Interact(vent.InteractLock, 1, skipAnimation: true);
			}
		}
	}

	/// <summary>Resolves initial standard airlock state from current door open states.</summary>
	private static void InitialiseStandardAirlockDoors(AirlockControl board) {
		bool intOpen = board.InteriorAirlock.IsOpen;
		bool extOpen = board.ExteriorAirlock.IsOpen;
		if (!intOpen && extOpen) {
			board.AirlockControlState = AirlockControlState.Depressurized;
			StopAllVents(board);
			return;
		}
		if (intOpen && !extOpen) {
			board.AirlockControlState = AirlockControlState.Pressurized;
			StopAllVents(board);
			return;
		}

		// The state setter starts pressurisation while running; only invoke it manually if no pending task was started.
		board.AirlockControlState = AirlockControlState.Pressurizing;
		if (board.AirlockProcessing.Status != UniTaskStatus.Pending) {
			board.AirlockProcessing = board.AirlockPressurize();
		}
	}

	/// <summary>Resolves initial advanced airlock state from current door open states.</summary>
	private static void InitialiseAdvancedAirlockDoors(AdvancedAirlockControl board) {
		bool intOpen = board.InteriorAirlock.IsOpen;
		bool extOpen = board.ExteriorAirlock.IsOpen;
		if (!intOpen && extOpen) {
			board.AirlockControlState = AdvancedAirlockState.PressurizedExternal;
			StopAllVents(board);
			return;
		}
		if (intOpen && !extOpen) {
			board.AirlockControlState = AdvancedAirlockState.PressurizedInternal;
			StopAllVents(board);
			return;
		}

		board.AirlockControlState = AdvancedAirlockState.PressurizingInternal;
		if (board.AirlockProcessing.Status != UniTaskStatus.Pending) {
			board.AirlockProcessing = board.Pressurizing(
				AdvancedAirlockState.PressurizingInternal,
				AdvancedAirlockState.PressurizedInternal
			);
		}
	}

	/// <summary>Locks a single connected airlock door immediately when unlocked.</summary>
	private static void LockDoorImmediate(AirlockControlBase airlock, Door door) {
		if (door == null || !airlock.IsDeviceConnected(door) || door.IsLocked) {
			return;
		}
		if (door.InteractLock != null) {
			OnServer.Interact(door.InteractLock, 1, skipAnimation: true);
		} else {
			OnServer.Interact(door, InteractableType.Lock, 1, skipAnimation: true);
		}
	}

	/// <summary>Switches off all powered vents linked to <paramref name="airlock"/>.</summary>
	private static void StopAllVents(AirlockControlBase airlock) {
		if (airlock.PoweredVents == null) {
			return;
		}
		for (int i = 0; i < airlock.PoweredVents.Count; i++) {
			IPoweredVent vent = airlock.PoweredVents[i];
			if (vent is UnityEngine.Object obj && obj != null && vent.InteractOnOff != null) {
				OnServer.Interact(vent.InteractOnOff, 0);
			}
		}
	}
}
