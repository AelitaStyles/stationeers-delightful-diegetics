// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Threading;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Cysharp.Threading.Tasks;
using DelightfulDiegetics.Boards;
using HarmonyLib;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Harmony patches attaching <see cref="ConsoleBoardHost"/> overlays to supported
/// vanilla and optional compat <see cref="Motherboard"/> / <see cref="Circuitboard"/> screens,
/// and propagating board state changes to active overlays.
/// </summary>
[HarmonyPatch]
internal static class ConsoleBoardPatches {
	private static readonly HashSet<Circuitboard> RehydratingBoards = new();

	/// <summary>Clears tracked post-load rehydration tasks on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		RehydratingBoards.Clear();
	}

	/// <summary>Attaches a UIKit host when a board is inserted into a computer or console.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.OnInsertedToComputer))]
	[HarmonyPostfix]
	private static void OnInsertedToComputerPostfix(Motherboard __instance, IComputer computer) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || computer == null) {
			return;
		}
		ConsoleBoardHost.EnsureAttached(__instance);
	}

	/// <summary>Invalidates cached view state when a board is removed from a computer.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.OnRemovedFromComputer))]
	[HarmonyPostfix]
	private static void OnRemovedFromComputerPostfix(Motherboard __instance) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread) {
			return;
		}
		ConsoleBoardHost.NotifyRemoved(__instance);
	}

	/// <summary>Ensures boards already mounted in a saved world attach once loading finishes.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void OnFinishedLoadPostfix(Motherboard __instance) {
		if (__instance == null) {
			return;
		}
		if (GameManager.RunSimulation && __instance is Circuitboard circuitboard) {
			ScheduleRehydrateAfterLoad(circuitboard);
		}
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance.ParentComputer == null) {
			return;
		}
		ConsoleBoardHost.EnsureAttached(__instance);
	}

	/// <summary>Ensures boards synced on multiplayer join attach and refresh once links resolve.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.LinkDevicesOnJoinComplete))]
	[HarmonyPostfix]
	private static void LinkDevicesOnJoinCompletePostfix(Motherboard __instance) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance?.ParentComputer == null) {
			return;
		}
		ConsoleBoardHost.EnsureAttached(__instance);
	}

	/// <summary>Ensures overlays attach and refresh when switching between live and config modes.</summary>
	[HarmonyPatch(typeof(Circuitboard), nameof(Circuitboard.SetMode))]
	[HarmonyPostfix]
	private static void CircuitboardSetModePostfix(Circuitboard __instance) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance?.ParentComputer == null) {
			return;
		}
		ConsoleBoardHost.EnsureAttached(__instance);
	}

	/// <summary>Marks the host dirty when linked devices or slave relationships change.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.OnDeviceListChanged), new Type[0])]
	[HarmonyPostfix]
	private static void OnDeviceListChangedPostfix(Motherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Marks the host dirty when board flags (mode, lock, hash) change, including off-thread writes.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.OnFlagChanged))]
	[HarmonyPostfix]
	private static void OnFlagChangedPostfix(Motherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Re-enforces overlay tab visibility and marks the host dirty when vanilla refreshes a screen.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.RefreshScreen))]
	[HarmonyPostfix]
	private static void RefreshScreenPostfix(Motherboard __instance) {
		ConsoleBoardHost.OnVanillaRefreshScreen(__instance);
	}

	/// <summary>Marks the host dirty when a circuitboard is renamed.</summary>
	[HarmonyPatch(typeof(Circuitboard), nameof(Circuitboard.OnRenamed))]
	[HarmonyPostfix]
	private static void OnRenamedPostfix(Circuitboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Marks a Sorter Motherboard host dirty when filters refresh.</summary>
	[HarmonyPatch(typeof(SorterMotherboard), nameof(SorterMotherboard.RefreshSorterFilters), new[] { typeof(Assets.Scripts.UI.Motherboard.ScreenSorter) })]
	[HarmonyPostfix]
	private static void SorterRefreshFiltersPostfix(SorterMotherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Marks a Logic Motherboard host dirty when its state list, devices, active state, or network state updates.</summary>
	[HarmonyPatch(typeof(LogicMotherboard), nameof(LogicMotherboard.RebuildLogicList))]
	[HarmonyPatch(typeof(LogicMotherboard), nameof(LogicMotherboard.RebuildDeviceList))]
	[HarmonyPatch(typeof(LogicMotherboard), nameof(LogicMotherboard.SetCurrentLogicState))]
	[HarmonyPatch(typeof(LogicMotherboard), nameof(LogicMotherboard.ProcessRefresh))]
	[HarmonyPatch(typeof(LogicMotherboard), nameof(LogicMotherboard.Read))]
	[HarmonyPostfix]
	private static void LogicMotherboardStateChangedPostfix(LogicMotherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Marks a Comms Motherboard host dirty when display data or dish signals update.</summary>
	[HarmonyPatch(typeof(CommsMotherboard), nameof(CommsMotherboard.UpdateDisplayData))]
	[HarmonyPatch(typeof(CommsMotherboard), nameof(CommsMotherboard.SignalsUpdated))]
	[HarmonyPostfix]
	private static void CommsMotherboardStateChangedPostfix(CommsMotherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Marks a Map Motherboard host dirty when orbital scanning updates its fog mask.</summary>
	[HarmonyPatch(typeof(MapMotherboard), nameof(MapMotherboard.MapUpdate))]
	[HarmonyPostfix]
	private static void MapMotherboardUpdatedPostfix(MapMotherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Marks a Rocket Motherboard host dirty when connected rockets or network updates arrive.</summary>
	[HarmonyPatch(typeof(RocketMotherboard), nameof(RocketMotherboard.RefreshConnectedRockets))]
	[HarmonyPatch(typeof(RocketMotherboard), nameof(RocketMotherboard.ProcessUpdate))]
	[HarmonyPostfix]
	private static void RocketMotherboardStateChangedPostfix(RocketMotherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>Suppresses vanilla's 2D <c>RocketCanvas</c> popup while the 3D WorldSpace Rocket Motherboard screen is active.</summary>
	[HarmonyPatch(typeof(RocketMotherboard), nameof(RocketMotherboard.ToggleUI))]
	[HarmonyPrefix]
	private static bool RocketMotherboardToggleUiPrefix(RocketMotherboard __instance) {
		if (GameManager.IsBatchMode || !DiegeticsConfig.IsDiegeticConsoleScreensEnabled || __instance == null) {
			return true;
		}
		return false;
	}

	/// <summary>Marks a Programmable Chip Motherboard host dirty when source code or linked chips update.</summary>
	[HarmonyPatch(typeof(ProgrammableChipMotherboard), nameof(ProgrammableChipMotherboard.SetSourceCode))]
	[HarmonyPatch(typeof(ProgrammableChipMotherboard), nameof(ProgrammableChipMotherboard.HandleDeviceListChange))]
	[HarmonyPostfix]
	private static void ProgrammableChipMotherboardUpdatedPostfix(ProgrammableChipMotherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>
	/// Fixes two vanilla bugs in <see cref="AdvancedAirlockControl.OnDeviceListChanged"/>:
	/// 1) during save loading (<c>GameState.Loading</c>), <c>DataCableNetwork</c> is not populated yet, causing
	///    vanilla to think linked doors are disconnected and queue unlock interactions while <c>_initialize</c> is false;
	/// 2) vanilla passes its own <c>InteractLock</c> (null) instead of <c>ExteriorPoweredVent.InteractLock</c> /
	///    <c>InteriorPoweredVent.InteractLock</c> when locking vents.
	/// </summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), nameof(AdvancedAirlockControl.OnDeviceListChanged), new Type[0])]
	[HarmonyPrefix]
	private static bool AdvancedAirlockOnDeviceListChangedPrefix(AdvancedAirlockControl __instance) {
		if (__instance == null) {
			return true;
		}
		if (GameManager.GameState == GameState.Loading || GameManager.GameState == GameState.None) {
			return false;
		}
		return true;
	}

	/// <summary>Keeps interior and exterior powered vent lock states aligned after an advanced airlock device-list change.</summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), nameof(AdvancedAirlockControl.OnDeviceListChanged), new Type[0])]
	[HarmonyPostfix]
	private static void AdvancedAirlockOnDeviceListChangedPostfix(AdvancedAirlockControl __instance) {
		if (__instance == null || !GameManager.RunSimulation || GameManager.GameState != GameState.Running || __instance.MasterMotherboard != null) {
			return;
		}
		SyncVentLock(__instance, __instance.InteriorPoweredVent);
		SyncVentLock(__instance, __instance.ExteriorPoweredVent);
	}

	/// <summary>Aligns <paramref name="vent"/>'s lock state with whether it is linked and connected to <paramref name="board"/>.</summary>
	private static void SyncVentLock(AirlockControlBase board, IPoweredVent vent) {
		if (vent is not Device ventDevice || ventDevice == null || vent.InteractLock == null) {
			return;
		}
		bool connected = board.LinkedDevices.Contains(ventDevice) && board.IsDeviceConnected(ventDevice);
		if (connected != vent.IsLocked) {
			OnServer.Interact(vent.InteractLock, connected ? 1 : 0);
		}
	}

	/// <summary>
	/// Skips premature <see cref="AirlockControl.OnDeviceListChanged"/> runs during world load before
	/// cable networks and parent consoles have been initialised.
	/// </summary>
	[HarmonyPatch(typeof(AirlockControl), nameof(AirlockControl.OnDeviceListChanged), new Type[0])]
	[HarmonyPrefix]
	private static bool StandardAirlockOnDeviceListChangedPrefix(AirlockControl __instance) {
		if (__instance == null) {
			return true;
		}
		if (GameManager.GameState == GameState.Loading || GameManager.GameState == GameState.None) {
			return false;
		}
		return true;
	}

	/// <summary>
	/// Fixes vanilla <see cref="AirlockControl.InitializeAirlock"/> crashing with a <c>TaskSchedulerException</c>
	/// when both doors are open or both are closed (assigning <c>AirlockControlState = Pressurizing</c> starts
	/// <c>AirlockPressurize()</c> inside the setter, and vanilla then calls <c>AirlockPressurize()</c> a second time)
	/// and clearing the host computer's error light (<c>0</c> instead of <c>1</c>).
	/// </summary>
	[HarmonyPatch(typeof(AirlockControl), nameof(AirlockControl.InitializeAirlock))]
	[HarmonyPrefix]
	private static bool StandardInitializeAirlockPrefix(AirlockControl __instance) {
		if (__instance == null) {
			return true;
		}
		if (__instance.MasterMotherboard != null) {
			__instance.RefreshScreen();
			return false;
		}
		if (!__instance.IsOperable && GameManager.RunSimulation) {
			__instance.AirlockControlState = AirlockControlState.Disabled;
			__instance.ParentComputer?.CheckStatus();
			return false;
		}
		if (GameManager.RunSimulation && __instance.AirlockControlState == AirlockControlState.Disabled) {
			bool intOpen = __instance.InteriorAirlock.IsOpen;
			bool extOpen = __instance.ExteriorAirlock.IsOpen;
			if (!intOpen && extOpen) {
				__instance.AirlockControlState = AirlockControlState.Depressurized;
				StopAllVents(__instance);
			} else if (intOpen && !extOpen) {
				__instance.AirlockControlState = AirlockControlState.Pressurized;
				StopAllVents(__instance);
			} else {
				// AirlockControlState's setter starts AirlockPressurize() when GameState == Running;
				// only invoke it manually if the setter did not already start a pending task.
				__instance.AirlockControlState = AirlockControlState.Pressurizing;
				if (__instance.AirlockProcessing.Status != UniTaskStatus.Pending) {
					__instance.AirlockProcessing = __instance.AirlockPressurize();
				}
			}
		}
		if (GameManager.RunSimulation) {
			__instance.ParentComputer?.CheckStatus();
		}
		return false;
	}

	/// <summary>
	/// Fixes vanilla <see cref="AdvancedAirlockControl.InitializeAirlock"/> setting
	/// <c>AirlockControlState = PressurizedInternal</c> before calling <c>Pressurizing(PressurizingInternal, ...)</c>
	/// (which immediately aborts the pressurise loop and leaves both doors permanently open if saved open)
	/// and clearing the host computer's error light (<c>0</c> instead of <c>1</c>).
	/// </summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), nameof(AdvancedAirlockControl.InitializeAirlock))]
	[HarmonyPrefix]
	private static bool AdvancedInitializeAirlockPrefix(AdvancedAirlockControl __instance) {
		if (__instance == null) {
			return true;
		}
		if (__instance.MasterMotherboard != null) {
			__instance.RefreshScreen();
			return false;
		}
		if (!__instance.IsOperable && GameManager.RunSimulation) {
			__instance.AirlockControlState = AdvancedAirlockState.Disabled;
			__instance.ParentComputer?.CheckStatus();
			return false;
		}
		if (GameManager.RunSimulation && __instance.AirlockControlState == AdvancedAirlockState.Disabled) {
			bool intOpen = __instance.InteriorAirlock.IsOpen;
			bool extOpen = __instance.ExteriorAirlock.IsOpen;
			if (!intOpen && extOpen) {
				__instance.AirlockControlState = AdvancedAirlockState.PressurizedExternal;
				StopAllVents(__instance);
			} else if (intOpen && !extOpen) {
				__instance.AirlockControlState = AdvancedAirlockState.PressurizedInternal;
				StopAllVents(__instance);
			} else {
				__instance.AirlockControlState = AdvancedAirlockState.PressurizingInternal;
				if (__instance.AirlockProcessing.Status != UniTaskStatus.Pending) {
					__instance.AirlockProcessing = __instance.Pressurizing(
						AdvancedAirlockState.PressurizingInternal,
						AdvancedAirlockState.PressurizedInternal
					);
				}
			}
		}
		if (GameManager.RunSimulation) {
			__instance.ParentComputer?.CheckStatus();
		}
		return false;
	}

	/// <summary>Persists per-board <see cref="AirlockCrewPreset"/> into <see cref="ThingSaveData.States"/>.</summary>
	[HarmonyPatch(typeof(Thing), "InitialiseSaveData")]
	[HarmonyPostfix]
	private static void AirlockInitialiseSaveDataPostfix(Thing __instance, ref ThingSaveData savedData) {
		if (__instance is AirlockControlBase airlock) {
			AirlockCrewPresets.WriteToSaveData(airlock.ReferenceId, savedData);
		}
	}

	/// <summary>
	/// Re-synchronises saved circuitboard device lists once the console's data cable network has
	/// finished building after a save load, preventing Airlock, Air Control, and Solar boards from
	/// staying stuck in an unconfigured error state until a device is manually toggled.
	/// </summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.OnMotherboardDeserialized))]
	[HarmonyPostfix]
	private static void OnMotherboardDeserializedPostfix(Motherboard __instance, ThingSaveData saveData) {
		if (__instance is AirlockControlBase airlock) {
			AirlockCrewPresets.ReadFromSaveData(airlock.ReferenceId, saveData);
		}
		if (!GameManager.RunSimulation || __instance is not Circuitboard circuitboard) {
			return;
		}
		ScheduleRehydrateAfterLoad(circuitboard);
	}

	/// <summary>Queues a single post-load rehydration task for <paramref name="board"/> if not already running.</summary>
	private static void ScheduleRehydrateAfterLoad(Circuitboard board) {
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

			// Wait until world loading has completely finished and entered GameState.Running.
			while (board != null && GameManager.GameState != GameState.Running) {
				if (await UniTask.Delay(100, ignoreTimeScale: true, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
					return;
				}
			}

			// Wait until Motherboard.DeserializeWhenLoaded has populated LinkedDevices and
			// the console's data cable network has registered every linked device.
			float deadline = Time.unscaledTime + 6.0f;
			while (board != null && Time.unscaledTime < deadline) {
				if (await UniTask.Delay(100, ignoreTimeScale: true, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
					return;
				}
				if (board == null || board.ParentComputer == null) {
					continue;
				}
				if (board.ParentComputer.DataCableNetwork == null) {
					board.ParentComputer.AsDevice()?.InitializeDataConnection();
					continue;
				}
				if (board.LinkedDevices == null || board.LinkedDevices.Count == 0) {
					continue;
				}
				if (AreAllLinkedDevicesConnected(board)) {
					break;
				}
			}

			if (board == null || !GameManager.RunSimulation || GameManager.GameState != GameState.Running) {
				return;
			}
			if (board.ParentComputer == null || board.LinkedDevices == null || board.LinkedDevices.Count == 0) {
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

	/// <summary>
	/// Ensures linked airlock doors and vents are locked immediately (skipping animator gating during
	/// cold-start load), waits for lock states to settle if any animator deferred them, and initialises
	/// any airlock still sitting in <c>Disabled</c>.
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

		ForceLockConnectedAirlockDevices(airlock);

		// If a door animator deferred Lock via InteractWhenReady, wait briefly for IsLocked to settle.
		float lockDeadline = Time.unscaledTime + 1.5f;
		while (airlock != null && !airlock.IsOperable && Time.unscaledTime < lockDeadline) {
			if (await UniTask.Delay(50, ignoreTimeScale: true, PlayerLoopTiming.Update, token).SuppressCancellationThrow()) {
				return;
			}
			if (airlock == null || airlock.ParentComputer == null) {
				return;
			}
			ForceLockConnectedAirlockDevices(airlock);
		}

		if (airlock == null || airlock.ParentComputer == null || !GameManager.RunSimulation || GameManager.GameState != GameState.Running) {
			return;
		}

		if (board is AirlockControl stdAirlock) {
			if (stdAirlock.IsOperable && stdAirlock.AirlockControlState == AirlockControlState.Disabled) {
				stdAirlock.InitializeAirlock();
			}
		} else if (board is AdvancedAirlockControl advAirlock) {
			if (advAirlock.IsOperable && advAirlock.AirlockControlState == AdvancedAirlockState.Disabled) {
				advAirlock.InitializeAirlock();
			}
		}

		airlock.ParentComputer.CheckStatus();
		ConsoleBoardHost.NotifyDirty(airlock);
	}

	/// <summary>Locks connected airlock doors and powered vents immediately, bypassing animator gating during load.</summary>
	private static void ForceLockConnectedAirlockDevices(AirlockControlBase airlock) {
		LockDoorImmediate(airlock, airlock.ExteriorAirlock);
		LockDoorImmediate(airlock, airlock.InteriorAirlock);

		if (airlock.PoweredVents != null) {
			for (int i = 0; i < airlock.PoweredVents.Count; i++) {
				IPoweredVent vent = airlock.PoweredVents[i];
				if (vent is Device ventDevice && ventDevice != null && airlock.IsDeviceConnected(ventDevice) && !vent.IsLocked) {
					if (vent.InteractLock != null) {
						OnServer.Interact(vent.InteractLock, 1, skipAnimation: true);
					}
				}
			}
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

	/// <summary>Returns <c>true</c> once every non-null linked device on <paramref name="board"/> reports connected.</summary>
	private static bool AreAllLinkedDevicesConnected(Circuitboard board) {
		if (board.LinkedDevices == null || board.LinkedDevices.Count == 0) {
			return false;
		}
		for (int i = 0; i < board.LinkedDevices.Count; i++) {
			var device = board.LinkedDevices[i];
			if (device != null && !board.IsDeviceConnected(device)) {
				return false;
			}
		}
		return true;
	}
}
