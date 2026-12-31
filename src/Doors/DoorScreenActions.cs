// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Boards;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Executes validated user interactions and permission checks for <see cref="DoorScreenView"/>
/// and <see cref="DoorPermissionsSubView"/> across singleplayer and multiplayer.
/// </summary>
internal static class DoorScreenActions {
	/// <summary>Returns whether <paramref name="actor"/> has Admin clearance on both <paramref name="door"/> and its <paramref name="airlock"/>.</summary>
	public static bool CanAdministerAirlock(Door door, IDiegeticAirlockController airlock, Thing actor) =>
		DiegeticAccessApi.CanAdminister(door, actor)
		&& (airlock?.ControllerThing == null || DiegeticAccessApi.CanAdminister(airlock.ControllerThing, actor));

	/// <summary>Returns whether <paramref name="actor"/> satisfies <paramref name="clearance"/> to toggle the airlock lock mode.</summary>
	public static bool CanUseAirlockLock(Door door, IDiegeticAirlockController airlock, Thing actor, DoorLockClearance clearance) =>
		DiegeticAccessApi.CanUseLock(door, actor, clearance)
		&& (airlock?.ControllerThing == null || DiegeticAccessApi.CanUseLock(airlock.ControllerThing, actor, clearance));

	/// <summary>
	/// Attempts to interact with <paramref name="door"/>'s open interactable via vanilla <see cref="Door.InteractWith"/>
	/// (supporting <see cref="ButtonMode.Operate"/>, <see cref="ButtonMode.Logic"/>, vanilla access cards, and
	/// third-party <see cref="Door.InteractWith"/> hooks), returning an error message when access is denied.
	/// </summary>
	public static bool TryToggleOpen(Door door, out string deniedMessage) {
		deniedMessage = null;
		if (!ThingLifetime.IsAlive(door)) {
			return false;
		}
		if (!door.UnPowered && (!door.Powered || !door.OnOff)) {
			return false;
		}
		DoorPermissionSettings perms = DoorPermissionsStore.GetDoor(door.ReferenceId);
		if (!door.IsOpen
			&& perms.AccessMode == DoorAccessMode.Restricted
			&& !DiegeticAccessApi.CanOperate(door, InventoryManager.ParentHuman)) {
			deniedMessage = "DENIED";
			return false;
		}
		return DoorInteractDispatcher.DispatchOpenPress(door, out deniedMessage);
	}

	/// <summary>Attempts to lock or unlock <paramref name="door"/> from <paramref name="sideIndex"/>, returning an error message when denied.</summary>
	public static bool TryToggleLock(Door door, int sideIndex, out string deniedMessage) {
		deniedMessage = null;
		if (!ThingLifetime.IsAlive(door)) {
			return false;
		}
		DoorPermissionSettings perms = DoorPermissionsStore.GetDoor(door.ReferenceId);
		if (!perms.CanLockFromSide(sideIndex)) {
			return false;
		}
		if (!DiegeticAccessApi.CanUseLock(door, InventoryManager.ParentHuman, perms.LockClearance)) {
			deniedMessage = "DENIED";
			return false;
		}
		InteractionHelper.DispatchInteract(door.InteractLock, door.IsLocked ? 0 : 1);
		return true;
	}

	/// <summary>
	/// Handles the airlock door padlock button: puts an active airlock into Out of Service and closes
	/// <paramref name="door"/>, or toggles <paramref name="door"/> open/closed for maintenance while
	/// keeping the airlock Out of Service.
	/// </summary>
	public static bool TryToggleAirlockDoorLock(Door door, IDiegeticAirlockController airlock, out string deniedMessage) {
		deniedMessage = null;
		if (!ThingLifetime.IsAlive(door) || airlock == null) {
			return false;
		}
		Human actor = InventoryManager.ParentHuman;
		AirlockPermissionSettings current = DoorPermissionsStore.GetAirlock(airlock.ControllerId);
		if (!CanAdministerAirlock(door, airlock, actor) && !CanUseAirlockLock(door, airlock, actor, current.LockClearance)) {
			deniedMessage = current.LockClearance == DoorLockClearance.AdminOnly ? "ADMIN ONLY" : "DENIED";
			return false;
		}

		if (current.LockMode != AirlockLockMode.OutOfService) {
			DoorPermissionsStore.SetAirlock(airlock.ControllerId, current.WithLockMode(AirlockLockMode.OutOfService));
			if (door.IsOpen) {
				InteractionHelper.DispatchInteract(door.InteractOpen, 0);
			}
			return true;
		}

		InteractionHelper.DispatchInteract(door.InteractOpen, door.IsOpen ? 0 : 1);
		return true;
	}

	/// <summary>Attempts to cycle or safe-cancel the airlock governing <paramref name="door"/> from <paramref name="sideIndex"/>.</summary>
	public static bool TryCycleAirlock(Door door, int sideIndex, out string deniedMessage) {
		deniedMessage = null;
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(door, out bool isExteriorDoor);
		if (airlock == null) {
			return false;
		}
		if (airlock.IsInTransit) {
			if (!DiegeticsConfig.IsSafeAirlockCancelEnabled) {
				return false;
			}
			airlock.TriggerSafeCancel();
			return true;
		}

		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(airlock.ControllerId);
		bool isInsideChamber = DoorPermissionsStore.GetDoor(door.ReferenceId).IsInsideAirlockChamber(sideIndex);
		if (IsAirlockCycleBlockedFromSide(door, perms, isExteriorDoor, isInsideChamber, out deniedMessage)) {
			return false;
		}

		if (perms.LockMode == AirlockLockMode.Restricted) {
			Human actor = InventoryManager.ParentHuman;
			if (!DiegeticAccessApi.CanOperate(door, actor) || !DiegeticAccessApi.CanOperate(airlock.ControllerThing, actor)) {
				deniedMessage = "DENIED";
				return false;
			}
		}
		airlock.TriggerCycle(isExteriorDoor, isInsideChamber);
		return true;
	}

	private static bool IsAirlockCycleBlockedFromSide(
		Door door,
		AirlockPermissionSettings perms,
		bool isExteriorDoor,
		bool isInsideChamber,
		out string deniedMessage
	) {
		deniedMessage = null;
		if (perms.LockMode == AirlockLockMode.OutOfService) {
			deniedMessage = "LOCKED";
			return true;
		}
		if (isInsideChamber) {
			return false;
		}
		if (door.IsOpen) {
			return true;
		}
		if (perms.IsCycleBlockedFromDoor(isExteriorDoor)) {
			deniedMessage = "LOCKED";
			return true;
		}
		return false;
	}

	/// <summary>Sets whether locking is enabled on <paramref name="targetSideIndex"/> of a standalone door.</summary>
	public static void SetSideLockEnabled(Door door, int targetSideIndex, bool enabled) {
		if (!ThingLifetime.IsAlive(door) || !DiegeticAccessApi.CanAdminister(door, InventoryManager.ParentHuman)) {
			return;
		}
		DoorPermissionSettings updated = DoorPermissionsStore.GetDoor(door.ReferenceId).WithSideLockEnabled(targetSideIndex, enabled);
		DoorPermissionsStore.SetDoor(door.ReferenceId, updated);
	}

	/// <summary>Sets whether <paramref name="sideIndex"/> faces inside the airlock or custom checkpoint chamber.</summary>
	public static void SetAirlockChamberSide(Door door, int sideIndex, bool thisSideInside) {
		if (!ThingLifetime.IsAlive(door)) {
			return;
		}
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(door, out _);
		if (airlock != null) {
			if (!CanAdministerAirlock(door, airlock, InventoryManager.ParentHuman)) {
				return;
			}
		} else if (DiegeticDoorApi.ResolveCustomController(door) == null
			|| !DiegeticAccessApi.CanAdminister(door, InventoryManager.ParentHuman)) {
			return;
		}
		int insideSide = thisSideInside ? sideIndex : (1 - sideIndex);
		DoorPermissionSettings updated = DoorPermissionsStore.GetDoor(door.ReferenceId).WithAirlockChamberSide(insideSide);
		DoorPermissionsStore.SetDoor(door.ReferenceId, updated);
	}

	/// <summary>Steps the door access mode or airlock operational mode by <paramref name="delta"/> when permitted.</summary>
	public static void StepMode(Door door, int delta) {
		if (!ThingLifetime.IsAlive(door)) {
			return;
		}
		Human actor = InventoryManager.ParentHuman;
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(door, out _);
		if (airlock == null) {
			if (DiegeticAccessApi.CanAdminister(door, actor)) {
				DoorPermissionsStore.SetDoor(door.ReferenceId, DoorPermissionsStore.GetDoor(door.ReferenceId).WithAccessModeStep(delta));
			}
			return;
		}
		AirlockPermissionSettings current = DoorPermissionsStore.GetAirlock(airlock.ControllerId);
		if (CanAdministerAirlock(door, airlock, actor) || CanUseAirlockLock(door, airlock, actor, current.LockClearance)) {
			DoorPermissionsStore.SetAirlock(airlock.ControllerId, current.WithLockModeStep(delta));
		}
	}

	/// <summary>Steps the standalone door auto-close delay by <paramref name="delta"/> when permitted.</summary>
	public static void StepAutoClose(Door door, int delta) {
		if (!ThingLifetime.IsAlive(door)
			|| DiegeticAirlockLookup.Resolve(door, out _) != null
			|| !DiegeticAccessApi.CanAdminister(door, InventoryManager.ParentHuman)) {
			return;
		}
		DoorPermissionSettings updated = DoorPermissionsStore.GetDoor(door.ReferenceId).WithAutoCloseStep(delta);
		DoorPermissionsStore.SetDoor(door.ReferenceId, updated);
	}

	/// <summary>Steps the lock clearance level by <paramref name="delta"/> when an admin system is active.</summary>
	public static void StepLockClearance(Door door, int delta) {
		if (!ThingLifetime.IsAlive(door) || !DiegeticAccessApi.HasAdminSystem) {
			return;
		}
		Human actor = InventoryManager.ParentHuman;
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(door, out _);
		if (airlock == null) {
			if (DiegeticAccessApi.CanAdminister(door, actor)) {
				DoorPermissionsStore.SetDoor(door.ReferenceId, DoorPermissionsStore.GetDoor(door.ReferenceId).WithClearanceStep(delta));
			}
			return;
		}
		if (CanAdministerAirlock(door, airlock, actor)) {
			DoorPermissionsStore.SetAirlock(airlock.ControllerId, DoorPermissionsStore.GetAirlock(airlock.ControllerId).WithClearanceStep(delta));
		}
	}

	/// <summary>Describes the primary open/close pad for a standalone door.</summary>
	public static DoorPrimaryPadState DescribeNormalOpenPad(Door door, bool hasPower) {
		if (!hasPower) {
			return new("OFF", Stationeers.ScreenKit.ScreenVariant.Neutral, interactable: false);
		}
		if (door.IsLocked) {
			return new("LOCKED", Stationeers.ScreenKit.ScreenVariant.Neutral, interactable: true, DoorIconKind.Locked);
		}
		if (door.IsOpen) {
			return new("CLOSE", Stationeers.ScreenKit.ScreenVariant.Neutral, interactable: true);
		}
		if (DoorPermissionsStore.GetDoor(door.ReferenceId).AccessMode == DoorAccessMode.Restricted) {
			return new("RESTRICTED", Stationeers.ScreenKit.ScreenVariant.Accent, interactable: true, DoorIconKind.Locked);
		}
		return new("OPEN", Stationeers.ScreenKit.ScreenVariant.Light, interactable: true);
	}

	/// <summary>Describes the primary action pad for an airlock-controlled door side.</summary>
	public static DoorPrimaryPadState DescribeAirlockPrimaryPad(
		Door door,
		int sideIndex,
		IDiegeticAirlockController airlock,
		AirlockPermissionSettings perms,
		bool isExteriorDoor,
		bool hasPower
	) {
		if (!hasPower) {
			return new("OFF", Stationeers.ScreenKit.ScreenVariant.Neutral, interactable: false);
		}
		if (airlock.IsInTransit) {
			return new("CANCEL", Stationeers.ScreenKit.ScreenVariant.Warning, DiegeticsConfig.IsSafeAirlockCancelEnabled);
		}
		if (!airlock.IsOperable) {
			return new("NOT\nSET UP", Stationeers.ScreenKit.ScreenVariant.Neutral, interactable: false);
		}
		if (perms.LockMode == AirlockLockMode.OutOfService) {
			return new("OUT OF\nSERVICE", Stationeers.ScreenKit.ScreenVariant.Danger, interactable: false, DoorIconKind.Override);
		}

		bool isInsideChamber = DoorPermissionsStore.GetDoor(door.ReferenceId).IsInsideAirlockChamber(sideIndex);
		return DescribeIdleAirlockDoorPad(door, airlock, perms, isExteriorDoor, isInsideChamber);
	}

	private static DoorPrimaryPadState DescribeIdleAirlockDoorPad(
		Door door,
		IDiegeticAirlockController airlock,
		AirlockPermissionSettings perms,
		bool isExteriorDoor,
		bool isInsideChamber
	) {
		bool restricted = perms.LockMode == AirlockLockMode.Restricted;
		if (isInsideChamber) {
			Stationeers.ScreenKit.ScreenVariant variant = restricted ? Stationeers.ScreenKit.ScreenVariant.Accent : airlock.CycleActionVariant;
			return new(
				airlock.CycleActionLabel,
				variant,
				airlock.CanStartCycle,
				restricted ? DoorIconKind.Locked : null,
				DoorIconKind.Airlock
			);
		}
		if (door.IsOpen) {
			return new("AIRLOCK", Stationeers.ScreenKit.ScreenVariant.Neutral, interactable: false, DoorIconKind.ArrowIn, DoorIconKind.Airlock);
		}
		if (perms.IsCycleBlockedFromDoor(isExteriorDoor)) {
			return new(
				DoorPermissionsFormatting.FormatDoorAirlockBlockLabel(perms.LockMode),
				Stationeers.ScreenKit.ScreenVariant.Warning,
				interactable: false,
				DoorIconKind.Forbidden
			);
		}
		return new(
			"CYCLE\nAIRLOCK",
			restricted ? Stationeers.ScreenKit.ScreenVariant.Accent : Stationeers.ScreenKit.ScreenVariant.Light,
			airlock.CanStartCycle,
			restricted ? DoorIconKind.Locked : null,
			DoorIconKind.Airlock
		);
	}

	/// <summary>Describes the access-control button (MkII codes or vanilla colour keys) for <see cref="DoorPermissionsSubView"/>.</summary>
	public static (bool Visible, string Label, Stationeers.ScreenKit.ScreenVariant Variant, bool Interactable) DescribeAccessButton(
		Door door,
		IDiegeticAirlockController airlock
	) {
		if (!ThingLifetime.IsAlive(door) || !door.HasAccessState) {
			return (false, string.Empty, Stationeers.ScreenKit.ScreenVariant.Neutral, false);
		}
		Human actor = InventoryManager.ParentHuman;
		bool canAdmin = airlock == null
			? DiegeticAccessApi.CanAdminister(door, actor)
			: CanAdministerAirlock(door, airlock, actor);

		if (DiegeticAccessApi.HasMaskEditor) {
			string summary = DiegeticAccessApi.DescribeAccessSummary(door);
			bool hasLock = DiegeticAccessApi.HasAdminLock(door);
			string label = hasLock && !string.IsNullOrEmpty(summary) ? summary : "ACCESS";
			return (true, label, Stationeers.ScreenKit.ScreenVariant.Neutral, canAdmin);
		}

		int granted = DoorAccessColourSubView.CountGrantedKeys(door);
		string keyLabel = granted > 0 ? $"KEYS ({granted})" : "KEYS";
		return (true, keyLabel, Stationeers.ScreenKit.ScreenVariant.Neutral, canAdmin);
	}

	/// <summary>Returns whether the local player can open the diegetic access editor on <paramref name="door"/>.</summary>
	public static bool CanEditAccess(Door door, IDiegeticAirlockController airlock) {
		if (!ThingLifetime.IsAlive(door) || !door.HasAccessState) {
			return false;
		}
		Human actor = InventoryManager.ParentHuman;
		return airlock == null
			? DiegeticAccessApi.CanAdminister(door, actor)
			: CanAdministerAirlock(door, airlock, actor);
	}

	/// <summary>Checks whether the local player may open the permissions sub-view on <paramref name="door"/>.</summary>
	public static bool CanOpenPermissions(Door door, out string deniedMessage) {
		deniedMessage = null;
		if (!ThingLifetime.IsAlive(door)) {
			return false;
		}
		Human actor = InventoryManager.ParentHuman;
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(door, out _);
		if (airlock == null) {
			if (!DiegeticAccessApi.CanAdminister(door, actor)) {
				deniedMessage = "ADMIN ONLY";
				return false;
			}
			return true;
		}

		AirlockPermissionSettings airPerms = DoorPermissionsStore.GetAirlock(airlock.ControllerId);
		if (!CanAdministerAirlock(door, airlock, actor) && !CanUseAirlockLock(door, airlock, actor, airPerms.LockClearance)) {
			deniedMessage = airPerms.LockClearance == DoorLockClearance.AdminOnly ? "ADMIN ONLY" : "DENIED";
			return false;
		}
		return true;
	}

	/// <summary>Describes the live state for <see cref="DoorPermissionsSubView"/>.</summary>
	public static DoorSettingsSnapshot DescribeSettings(Door door, int sideIndex, IDiegeticAirlockController airlock, bool isCustomControlled = false) {
		Human actor = InventoryManager.ParentHuman;
		DoorPermissionSettings doorPerms = DoorPermissionsStore.GetDoor(door.ReferenceId);
		bool hasAdmin = DiegeticAccessApi.HasAdminSystem;
		if (airlock == null) {
			bool canAdmin = DiegeticAccessApi.CanAdminister(door, actor);
			return new DoorSettingsSnapshot(
				isAirlock: false,
				isCustomControlled: isCustomControlled,
				lockThisSide: doorPerms.CanLockFromSide(sideIndex),
				lockOtherSide: doorPerms.CanLockFromSide(1 - sideIndex),
				thisSideInside: doorPerms.IsInsideAirlockChamber(sideIndex),
				doorMode: doorPerms.AccessMode,
				airlockMode: AirlockLockMode.Open,
				autoClose: doorPerms.AutoClose,
				canToggleMode: canAdmin,
				canAdmin: canAdmin,
				showClearance: hasAdmin,
				clearanceText: DoorPermissionsFormatting.FormatClearance(doorPerms.LockClearance)
			);
		}

		AirlockPermissionSettings airPerms = DoorPermissionsStore.GetAirlock(airlock.ControllerId);
		bool canAdminAirlock = CanAdministerAirlock(door, airlock, actor);
		bool canToggleLock = canAdminAirlock || CanUseAirlockLock(door, airlock, actor, airPerms.LockClearance);
		return new DoorSettingsSnapshot(
			isAirlock: true,
			isCustomControlled: false,
			lockThisSide: false,
			lockOtherSide: false,
			thisSideInside: doorPerms.IsInsideAirlockChamber(sideIndex),
			doorMode: DoorAccessMode.Normal,
			airlockMode: airPerms.LockMode,
			autoClose: DoorAutoCloseDelay.Off,
			canToggleMode: canToggleLock,
			canAdmin: canAdminAirlock,
			showClearance: hasAdmin,
			clearanceText: DoorPermissionsFormatting.FormatClearance(airPerms.LockClearance)
		);
	}
}

/// <summary>Snapshot of settings state for <see cref="DoorPermissionsSubView"/>.</summary>
internal readonly struct DoorSettingsSnapshot {
	public readonly bool IsAirlock;
	public readonly bool IsCustomControlled;
	public readonly bool LockThisSide;
	public readonly bool LockOtherSide;
	public readonly bool ThisSideInside;
	public readonly DoorAccessMode DoorMode;
	public readonly AirlockLockMode AirlockMode;
	public readonly DoorAutoCloseDelay AutoClose;
	public readonly bool CanToggleMode;
	public readonly bool CanAdmin;
	public readonly bool ShowClearance;
	public readonly string ClearanceText;

	public DoorSettingsSnapshot(
		bool isAirlock,
		bool isCustomControlled,
		bool lockThisSide,
		bool lockOtherSide,
		bool thisSideInside,
		DoorAccessMode doorMode,
		AirlockLockMode airlockMode,
		DoorAutoCloseDelay autoClose,
		bool canToggleMode,
		bool canAdmin,
		bool showClearance,
		string clearanceText
	) {
		IsAirlock = isAirlock;
		IsCustomControlled = isCustomControlled;
		LockThisSide = lockThisSide;
		LockOtherSide = lockOtherSide;
		ThisSideInside = thisSideInside;
		DoorMode = doorMode;
		AirlockMode = airlockMode;
		AutoClose = autoClose;
		CanToggleMode = canToggleMode;
		CanAdmin = canAdmin;
		ShowClearance = showClearance;
		ClearanceText = clearanceText;
	}
}

/// <summary>
/// Dispatches diegetic door open/close button presses through vanilla <see cref="Door.InteractWith"/>
/// (and <see cref="NetworkClient.InteractWith"/> on multiplayer clients) so <see cref="ButtonMode.Operate"/>,
/// <see cref="ButtonMode.Logic"/>, vanilla access cards, and third-party door hooks all execute canonically.
/// </summary>
internal static class DoorInteractDispatcher {
	/// <summary>Dispatches a canonical <see cref="Door.InteractWith"/> press on <paramref name="door"/>'s open interactable.</summary>
	public static bool DispatchOpenPress(Door door, out string deniedMessage) {
		deniedMessage = null;
		if (door.InteractOpen == null) {
			return false;
		}

		Thing actor = InventoryManager.ParentHuman;
		Slot slot = InventoryManager.ActiveHandSlot;
		if (actor == null || slot == null) {
			return false;
		}
		Interaction interaction = new(actor, slot, door, altKey: false);
		return ExecuteInteraction(door, interaction, out deniedMessage);
	}

	private static bool ExecuteInteraction(Door door, Interaction interaction, out string deniedMessage) {
		deniedMessage = null;
		if (GameManager.RunSimulation) {
			Thing.DelayedActionInstance result = door.InteractWith(door.InteractOpen, interaction, doAction: true);
			if (result != null && result.IsDisabled) {
				deniedMessage = door.IsLocked ? null : "DENIED";
				return false;
			}
			return true;
		}
		if (NetworkManager.IsClient) {
			Thing.DelayedActionInstance preview = door.InteractWith(door.InteractOpen, interaction, doAction: false);
			if (preview != null && preview.IsDisabled) {
				deniedMessage = door.IsLocked ? null : "DENIED";
				return false;
			}
			NetworkClient.InteractWith(door.InteractOpen, interaction);
			return true;
		}
		return false;
	}
}
