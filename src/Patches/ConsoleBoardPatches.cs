// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards;
using HarmonyLib;
using DelightfulDiegetics.Airlocks;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Harmony patches attaching <see cref="ConsoleBoardHost"/> overlays to supported
/// vanilla and optional compat <see cref="Motherboard"/> / <see cref="Circuitboard"/> screens,
/// and propagating board state changes to active overlays.
/// </summary>
[HarmonyPatch]
internal static class ConsoleBoardPatches {
	/// <summary>Clears tracked post-load rehydration tasks on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		ConsoleBoardRehydrator.ClearSessionState();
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
			ConsoleBoardRehydrator.ScheduleRehydrateAfterLoad(circuitboard);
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
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance == null || __instance.ParentComputer == null) {
			return;
		}
		ConsoleBoardHost.EnsureAttached(__instance);
	}

	/// <summary>Ensures overlays attach and refresh when switching between live and config modes.</summary>
	[HarmonyPatch(typeof(Circuitboard), nameof(Circuitboard.SetMode))]
	[HarmonyPostfix]
	private static void CircuitboardSetModePostfix(Circuitboard __instance) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance == null || __instance.ParentComputer == null) {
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
	[HarmonyPatch(typeof(SorterMotherboard), nameof(SorterMotherboard.RefreshSorterFilters), typeof(Assets.Scripts.UI.Motherboard.ScreenSorter))]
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
		ConsoleBoardHost.EnsureAttached(__instance);
		return !ConsoleBoardHost.IsOverlayActive(__instance);
	}

	/// <summary>Marks a Programmable Chip Motherboard host dirty when source code or linked chips update.</summary>
	[HarmonyPatch(typeof(ProgrammableChipMotherboard), nameof(ProgrammableChipMotherboard.SetSourceCode))]
	[HarmonyPatch(typeof(ProgrammableChipMotherboard), nameof(ProgrammableChipMotherboard.HandleDeviceListChange))]
	[HarmonyPostfix]
	private static void ProgrammableChipMotherboardUpdatedPostfix(ProgrammableChipMotherboard __instance) {
		ConsoleBoardHost.NotifyDirty(__instance);
	}

	/// <summary>
	/// Prevents unmounted or disconnected <see cref="LinkedCircuitboard"/> boards (e.g. a shelved
	/// Door Control board) from remotely unlocking or opening linked devices on load due to
	/// vanilla's inverted <c>IsDeviceConnected</c> guard.
	/// </summary>
	[HarmonyPatch(typeof(LinkedCircuitboard), nameof(LinkedCircuitboard.OnDeviceListChanged), typeof(Device))]
	[HarmonyPrefix]
	private static bool LinkedCircuitboardOnDeviceListChangedPrefix(LinkedCircuitboard __instance, Device device) {
		if (__instance == null) {
			return true;
		}
		bool unmountedOrDisconnected = __instance.ParentComputer == null
			|| (device != null && __instance.LinkedDevices.Contains(device) && !__instance.IsDeviceConnected(device));
		if (unmountedOrDisconnected) {
			__instance.ParentComputer?.CheckStatus();
			ConsoleBoardHost.NotifyDirty(__instance);
			return false;
		}
		return true;
	}

	/// <summary>
	/// Skips premature <see cref="AdvancedAirlockControl.OnDeviceListChanged"/> runs during world load
	/// before <c>DataCableNetwork</c> is populated.
	/// </summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), nameof(AdvancedAirlockControl.OnDeviceListChanged), new Type[0])]
	[HarmonyPrefix]
	private static bool AdvancedAirlockOnDeviceListChangedPrefix(AdvancedAirlockControl __instance) {
		if (__instance == null) {
			return true;
		}
		return GameManager.GameState != GameState.Loading && GameManager.GameState != GameState.None;
	}

	/// <summary>Keeps interior and exterior powered vent lock states aligned after an advanced airlock device-list change.</summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), nameof(AdvancedAirlockControl.OnDeviceListChanged), new Type[0])]
	[HarmonyPostfix]
	private static void AdvancedAirlockOnDeviceListChangedPostfix(AdvancedAirlockControl __instance) {
		if (__instance == null || !GameManager.RunSimulation || GameManager.GameState != GameState.Running || __instance.MasterMotherboard != null) {
			return;
		}
		AirlockInitialiser.SyncVentLock(__instance, __instance.InteriorPoweredVent);
		AirlockInitialiser.SyncVentLock(__instance, __instance.ExteriorPoweredVent);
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
		return GameManager.GameState != GameState.Loading && GameManager.GameState != GameState.None;
	}

	/// <summary>
	/// Fixes vanilla <see cref="AirlockControl.InitializeAirlock"/> double-starting pressurisation
	/// when both doors are open or both are closed.
	/// </summary>
	[HarmonyPatch(typeof(AirlockControl), nameof(AirlockControl.InitializeAirlock))]
	[HarmonyPrefix]
	private static bool StandardInitializeAirlockPrefix(AirlockControl __instance) {
		if (__instance == null) {
			return true;
		}
		AirlockInitialiser.InitializeStandardAirlock(__instance);
		return false;
	}

	/// <summary>
	/// Fixes vanilla <see cref="AdvancedAirlockControl.InitializeAirlock"/> aborting pressurisation
	/// immediately when both doors were saved open or closed.
	/// </summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), nameof(AdvancedAirlockControl.InitializeAirlock))]
	[HarmonyPrefix]
	private static bool AdvancedInitializeAirlockPrefix(AdvancedAirlockControl __instance) {
		if (__instance == null) {
			return true;
		}
		AirlockInitialiser.InitializeAdvancedAirlock(__instance);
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
	/// finished building after a save load.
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
		ConsoleBoardRehydrator.ScheduleRehydrateAfterLoad(circuitboard);
	}
}
