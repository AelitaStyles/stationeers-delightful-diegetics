// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Doors;
using HarmonyLib;
using Stationeers.ModKit;
using DelightfulDiegetics.Airlocks;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Hooks <see cref="Door"/> lifecycle, build-state visualiser updates, vanilla airlock cycle paths,
/// and save/load persistence for custom door models, dual-sided WorldSpace displays, and permissions.
/// </summary>
[HarmonyPatch]
internal static class DoorPatches {
	/// <summary>Registers newly placed doors for custom mesh overrides and diegetic displays.</summary>
	[HarmonyPatch(typeof(Door), nameof(Door.OnRegistered), typeof(Cell))]
	[HarmonyPostfix]
	private static void Door_OnRegistered_Postfix(Door __instance) {
		TryRegisterDoor(__instance);
	}

	/// <summary>Ensures doors restored from save files are registered once world deserialisation completes.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void Thing_OnFinishedLoad_Postfix(Thing __instance) {
		if (__instance is Door door) {
			TryRegisterDoor(door);
		}
	}

	/// <summary>Re-enforces custom door display bezels and hidden vanilla keypad colliders after build-state changes.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.UpdateStateVisualizer))]
	[HarmonyPostfix]
	private static void Structure_UpdateStateVisualizer_Postfix(Structure __instance) {
		if (GameManager.IsBatchMode || __instance is not Door door || !ThingLifetime.IsAlive(door) || door.IsCursor) {
			return;
		}
		DoorScreenManager.Register(door);
		DoorMeshOverrides.EnforceOverrides(door);
		DoorScreenManager.NotifyDirty(door.ReferenceId);
	}

	/// <summary>Enforces <see cref="AirlockPermissionSettings"/> when cycling an airlock via vanilla <see cref="Door.InteractWith"/>.</summary>
	[HarmonyPatch(typeof(Door), nameof(Door.InteractWith))]
	[HarmonyPrefix]
	private static bool Door_InteractWith_Prefix(
		Door __instance,
		Interactable interactable,
		ref Thing.DelayedActionInstance __result
	) {
		if (!ThingLifetime.IsAlive(__instance) || interactable == null || interactable.Action != InteractableType.Open) {
			return true;
		}
		if (!__instance.IsLocked) {
			return true;
		}

		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(__instance, out bool isExteriorDoor);
		if (airlock == null || airlock.IsInTransit) {
			return true;
		}

		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(airlock.ControllerId);
		if (!perms.IsCycleBlockedFromDoor(isExteriorDoor)) {
			return true;
		}

		__result = new Thing.DelayedActionInstance {
			Duration = 0f,
			ActionMessage = interactable.ContextualName
		}.Fail(GameStrings.DeviceLocked);
		return false;
	}

	/// <summary>Blocks starting a new cycle on an Out-of-Service standard airlock console via vanilla paths.</summary>
	[HarmonyPatch(typeof(AirlockControl), nameof(AirlockControl.ButtonCycleAirlock))]
	[HarmonyPrefix]
	private static bool AirlockControl_ButtonCycleAirlock_Prefix(AirlockControl __instance) {
		return !IsConsoleCycleBlocked(__instance, isTransit: __instance != null && __instance.AirlockControlState is AirlockControlState.Depressurizing or AirlockControlState.Pressurizing);
	}

	/// <summary>Blocks starting a new cycle on an Out-of-Service advanced airlock console via vanilla paths.</summary>
	[HarmonyPatch(typeof(AdvancedAirlockControl), nameof(AdvancedAirlockControl.ButtonCycleAirlock))]
	[HarmonyPrefix]
	private static bool AdvancedAirlockControl_ButtonCycleAirlock_Prefix(AdvancedAirlockControl __instance) {
		bool isTransit = __instance != null && __instance.AirlockControlState is
			AdvancedAirlockState.DepressurizingInternal
			or AdvancedAirlockState.DepressurizingExternal
			or AdvancedAirlockState.PressurizingInternal
			or AdvancedAirlockState.PressurizingExternal;
		return !IsConsoleCycleBlocked(__instance, isTransit);
	}

	/// <summary>Unregisters door screens, releases orphaned airlock doors, and clears permissions on deregistration.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnDeregistered))]
	[HarmonyPostfix]
	private static void Thing_OnDeregistered_Postfix(Thing __instance) {
		if (__instance == null || __instance.ReferenceId <= 0) {
			return;
		}
		if (__instance is Door door) {
			DoorScreenManager.Unregister(door);
			DiegeticAirlockLookup.RemoveDoor(door.ReferenceId);
		} else if (__instance is AirlockControlBase board) {
			DiegeticAirlockLookup.ReleaseBoardDoors(board);
		}
		DoorPermissionsStore.Remove(__instance.ReferenceId);
	}

	/// <summary>Resets linked airlock doors to standalone when an airlock circuitboard is removed or its console is deconstructed.</summary>
	[HarmonyPatch(typeof(Motherboard), nameof(Motherboard.OnRemovedFromComputer))]
	[HarmonyPostfix]
	private static void Motherboard_OnRemovedFromComputer_Postfix(Motherboard __instance) {
		if (__instance is AirlockControlBase board) {
			DiegeticAirlockLookup.ReleaseBoardDoors(board);
		}
	}

	/// <summary>Persists door and airlock permissions inside <see cref="ThingSaveData.States"/> for all subclasses.</summary>
	[HarmonyPatch(typeof(Thing), "InitialiseSaveData")]
	[HarmonyPostfix]
	private static void Thing_InitialiseSaveData_Postfix(Thing __instance, ref ThingSaveData savedData) {
		if (__instance == null || __instance.ReferenceId <= 0 || savedData == null) {
			return;
		}
		if (__instance is Door door) {
			DoorPermissionsStore.WriteDoorToSaveData(door.ReferenceId, savedData);
		} else if (__instance is AirlockControlBase airlock) {
			DoorPermissionsStore.WriteAirlockToSaveData(airlock.ReferenceId, savedData);
		}
	}

	/// <summary>Restores door and airlock permissions from <see cref="ThingSaveData.States"/> on world load.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.DeserializeSave))]
	[HarmonyPostfix]
	private static void Thing_DeserializeSave_Postfix(Thing __instance, ThingSaveData saveData) {
		if (__instance == null || __instance.ReferenceId <= 0 || saveData == null) {
			return;
		}
		if (__instance is Door door) {
			DoorPermissionsStore.ReadDoorFromSaveData(door.ReferenceId, saveData);
		} else if (__instance is AirlockControlBase airlock) {
			DoorPermissionsStore.ReadAirlockFromSaveData(airlock.ReferenceId, saveData);
		}
	}

	/// <summary>Registers <paramref name="door"/> with <see cref="DoorScreenManager"/> on non-headless builds.</summary>
	private static void TryRegisterDoor(Door door) {
		if (GameManager.IsBatchMode || !ThingLifetime.IsAlive(door) || door.IsCursor) {
			return;
		}
		DoorScreenManager.Register(door);
	}

	/// <summary>Returns <c>true</c> when starting a new cycle on <paramref name="board"/> is blocked by Out-of-Service lock mode.</summary>
	private static bool IsConsoleCycleBlocked(AirlockControlBase board, bool isTransit) {
		if (isTransit || !ThingLifetime.IsAlive(board)) {
			return false;
		}
		AirlockControlBase effective = board.MasterMotherboard is AirlockControlBase master && ThingLifetime.IsAlive(master)
			? master
			: board;
		return DoorPermissionsStore.GetAirlock(effective.ReferenceId).IsCycleBlockedFromConsole();
	}
}

/// <summary>
/// Preserves <see cref="DoorAccessMode.Normal"/> (and closing already-open doors) on standalone diegetic doors
/// when an Admin lock or vanilla access mask is configured to protect settings and lock controls.
/// </summary>
[HarmonyPatch]
internal static class DoorAuthorizationPatches {
	[HarmonyPatch(typeof(Thing), nameof(Thing.IsAuthorized))]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.High)]
	private static bool Thing_IsAuthorized_Prefix(Thing __instance, ref bool __result) {
		if (__instance is not Door door
			|| !ThingLifetime.IsAlive(door)
			|| !door.HasAccessState
			|| !DoorMeshAssetCache.HasOverrideForPrefab(door.PrefabName)
			|| DiegeticAirlockLookup.Resolve(door, out _) != null) {
			return true;
		}
		if (door.IsOpen || DoorPermissionsStore.GetDoor(door.ReferenceId).AccessMode == DoorAccessMode.Normal) {
			__result = true;
			return false;
		}
		return true;
	}
}
