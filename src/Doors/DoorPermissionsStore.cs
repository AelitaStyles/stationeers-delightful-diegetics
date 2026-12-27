// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Networking;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Runtime store, save persistence, and join-prefix sync for door and airlock display permissions,
/// backed by <see cref="ThingByteSettingStore{T}"/>.
/// </summary>
internal static class DoorPermissionsStore {
	private static readonly ThingByteSettingStore<DoorPermissionSettings> DoorPerms = new(
		"DD.DoorPerm:",
		DoorPermissionSettings.Default,
		s => s.IsDefault,
		s => s.PackByte(),
		DoorPermissionSettings.UnpackByte
	);

	private static readonly ThingByteSettingStore<AirlockPermissionSettings> AirlockPerms = new(
		"DD.AirlockPerm:",
		AirlockPermissionSettings.Default,
		s => s.IsDefault,
		s => s.PackByte(),
		AirlockPermissionSettings.UnpackByte
	);

	private static readonly Dictionary<long, AirlockLockMode> DirectionalAirlocks = new();
	private static readonly object DirectionalLock = new();

	private static readonly Dictionary<long, DoorAutoCloseDelay> AutoCloseDoors = new();
	private static readonly object AutoCloseLock = new();

	/// <summary>Copies all standalone doors with auto-close enabled into <paramref name="destination"/>.</summary>
	public static void CopyAutoCloseDoors(List<(long DoorId, DoorAutoCloseDelay Delay)> destination) {
		destination.Clear();
		lock (AutoCloseLock) {
			foreach (KeyValuePair<long, DoorAutoCloseDelay> kvp in AutoCloseDoors) {
				destination.Add((kvp.Key, kvp.Value));
			}
		}
	}

	private static void TrackAutoClose(long doorId, DoorAutoCloseDelay delay) {
		if (doorId <= 0) {
			return;
		}
		lock (AutoCloseLock) {
			if (delay != DoorAutoCloseDelay.Off) {
				AutoCloseDoors[doorId] = delay;
			} else {
				AutoCloseDoors.Remove(doorId);
			}
		}
	}

	/// <summary>Copies all airlock controllers currently set to Exit Only or Entry Only into <paramref name="destination"/>.</summary>
	public static void CopyDirectionalAirlocks(List<(long ControllerId, AirlockLockMode Mode)> destination) {
		destination.Clear();
		lock (DirectionalLock) {
			foreach (KeyValuePair<long, AirlockLockMode> kvp in DirectionalAirlocks) {
				destination.Add((kvp.Key, kvp.Value));
			}
		}
	}

	private static void TrackDirectionalMode(long controllerId, AirlockLockMode mode) {
		if (controllerId <= 0) {
			return;
		}
		lock (DirectionalLock) {
			if (mode is AirlockLockMode.InteriorOnly or AirlockLockMode.ExteriorOnly) {
				DirectionalAirlocks[controllerId] = mode;
			} else {
				DirectionalAirlocks.Remove(controllerId);
			}
		}
	}

	/// <summary>Returns the active permissions for <paramref name="doorId"/>.</summary>
	public static DoorPermissionSettings GetDoor(long doorId) => DoorPerms.Get(doorId);

	/// <summary>Updates a door's permissions locally and broadcasts to multiplayer peers.</summary>
	public static void SetDoor(long doorId, DoorPermissionSettings settings) {
		if (doorId <= 0) {
			return;
		}
		SetDoorLocal(doorId, settings);
		DiegeticsNetwork.SendDoorPermissions(doorId, settings);
	}

	/// <summary>Applies a door's permissions locally without broadcasting.</summary>
	public static void SetDoorLocal(long doorId, DoorPermissionSettings settings) {
		DoorPerms.SetLocal(doorId, settings);
		TrackAutoClose(doorId, settings.AutoClose);
		if (GameManager.IsMainThread && !GameManager.IsBatchMode && doorId > 0) {
			DoorScreenManager.NotifyDirty(doorId);
		}
	}

	/// <summary>Returns the active permissions for <paramref name="controllerId"/>.</summary>
	public static AirlockPermissionSettings GetAirlock(long controllerId) => AirlockPerms.Get(controllerId);

	/// <summary>Updates an airlock controller's permissions locally and broadcasts to multiplayer peers.</summary>
	public static void SetAirlock(long controllerId, AirlockPermissionSettings settings) {
		if (controllerId <= 0) {
			return;
		}
		SetAirlockLocal(controllerId, settings);
		DiegeticsNetwork.SendAirlockPermissions(controllerId, settings);
	}

	/// <summary>Applies an airlock controller's permissions locally without broadcasting.</summary>
	public static void SetAirlockLocal(long controllerId, AirlockPermissionSettings settings) {
		AirlockPerms.SetLocal(controllerId, settings);
		TrackDirectionalMode(controllerId, settings.LockMode);
		NotifyAirlockDisplays(controllerId);
	}

	/// <summary>Evicts stored permissions when a door or airlock controller is deregistered.</summary>
	public static void Remove(long referenceId) {
		DoorPerms.Remove(referenceId);
		AirlockPerms.Remove(referenceId);
		TrackAutoClose(referenceId, DoorAutoCloseDelay.Off);
		TrackDirectionalMode(referenceId, AirlockLockMode.Open);
	}

	/// <summary>Writes non-default door permissions into <paramref name="saveData"/>.</summary>
	public static void WriteDoorToSaveData(long doorId, ThingSaveData saveData) =>
		DoorPerms.WriteToSaveData(doorId, saveData);

	/// <summary>Restores door permissions from <paramref name="saveData"/>.</summary>
	public static void ReadDoorFromSaveData(long doorId, ThingSaveData saveData) =>
		DoorPerms.ReadFromSaveData(doorId, saveData, (id, settings) => {
			TrackAutoClose(id, settings.AutoClose);
			if (GameManager.IsMainThread && !GameManager.IsBatchMode) {
				DoorScreenManager.NotifyDirty(id);
			}
		});

	/// <summary>Writes non-default airlock permissions into <paramref name="saveData"/>.</summary>
	public static void WriteAirlockToSaveData(long controllerId, ThingSaveData saveData) =>
		AirlockPerms.WriteToSaveData(controllerId, saveData);

	/// <summary>Restores airlock permissions from <paramref name="saveData"/>.</summary>
	public static void ReadAirlockFromSaveData(long controllerId, ThingSaveData saveData) =>
		AirlockPerms.ReadFromSaveData(controllerId, saveData, (id, settings) => {
			TrackDirectionalMode(id, settings.LockMode);
			NotifyAirlockDisplays(id);
		});

	/// <summary>Serialises all non-default door and airlock permissions into the join-prefix stream.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) {
		DoorPerms.SerializeJoinSnapshot(writer);
		AirlockPerms.SerializeJoinSnapshot(writer);
	}

	/// <summary>Deserialises door and airlock permissions from the join-prefix stream on multiplayer join.</summary>
	public static void DeserializeJoinSnapshot(RocketBinaryReader reader) {
		if (!DoorPerms.DeserializeJoinSnapshot(reader, (id, settings) => {
			TrackAutoClose(id, settings.AutoClose);
			DoorScreenManager.NotifyDirty(id);
		})) {
			return;
		}
		AirlockPerms.DeserializeJoinSnapshot(reader, (id, settings) => {
			TrackDirectionalMode(id, settings.LockMode);
			NotifyAirlockDisplays(id);
		});
	}

	/// <summary>Clears all cached permissions on world unload or plugin shutdown.</summary>
	public static void Clear() {
		DoorPerms.Clear();
		AirlockPerms.Clear();
		lock (AutoCloseLock) {
			AutoCloseDoors.Clear();
		}
		lock (DirectionalLock) {
			DirectionalAirlocks.Clear();
		}
	}

	private static void NotifyAirlockDisplays(long controllerId) {
		if (!GameManager.IsMainThread || GameManager.IsBatchMode || controllerId <= 0) {
			return;
		}
		if (ThingLifetime.TryFindAlive(controllerId, out Motherboard mb)) {
			ConsoleBoardHost.NotifyDirty(mb);
			if (mb is AirlockControlBase board) {
				if (board.InteriorAirlock != null) DoorScreenManager.NotifyDirty(board.InteriorAirlock.ReferenceId);
				if (board.ExteriorAirlock != null) DoorScreenManager.NotifyDirty(board.ExteriorAirlock.ReferenceId);
			}
		} else if (ThingLifetime.TryFindAlive(controllerId, out LogicAirlockControllerBase logic)) {
			logic.NotifyDoorDisplays();
		}
	}
}
