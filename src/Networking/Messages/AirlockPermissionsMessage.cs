// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Doors;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Synchronises an airlock controller's <see cref="AirlockPermissionSettings"/> across multiplayer peers.
/// </summary>
public sealed class AirlockPermissionsMessage : INetworkMessage {
	/// <summary>Reference ID of the target airlock controller (circuitboard or logic unit).</summary>
	public long ControllerId { get; set; }

	/// <summary>Packed <see cref="AirlockPermissionSettings"/> byte.</summary>
	public byte PackedSettings { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(ControllerId);
		writer.WriteByte(PackedSettings);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		ControllerId = reader.ReadInt64();
		PackedSettings = reader.ReadByte();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (ControllerId <= 0) {
			return;
		}
		if (NetworkManager.IsServer) {
			if (!ThingLifetime.TryFindAlive(ControllerId, out Thing controller)
				|| controller is not (AirlockControlBase { MasterMotherboard: null } or LogicAirlockControllerBase)) {
				return;
			}
			AirlockPermissionSettings current = DoorPermissionsStore.GetAirlock(ControllerId);
			AirlockPermissionSettings next = AirlockPermissionSettings.UnpackByte(PackedSettings);
			if (!HeldItemValidation.TryResolveAliveSender(clientId, out Human sender)
				|| !IsSenderAuthorised(controller, sender, current, next)) {
				// Resync authoritative settings so the rejected client snaps back cleanly.
				new AirlockPermissionsMessage {
					ControllerId = ControllerId,
					PackedSettings = current.PackByte()
				}.SendToClientId(clientId);
				return;
			}
		}

		DoorPermissionsStore.SetAirlockLocal(ControllerId, AirlockPermissionSettings.UnpackByte(PackedSettings));

		if (NetworkManager.IsServer) {
			this.SendAll(clientId);
		}
	}

	/// <summary>
	/// Validates whether <paramref name="sender"/> can apply <paramref name="next"/> on <paramref name="controller"/>,
	/// requiring Admin clearance for clearance changes and lock-toggle clearance for lock mode changes.
	/// </summary>
	private static bool IsSenderAuthorised(
		Thing controller,
		Human sender,
		AirlockPermissionSettings current,
		AirlockPermissionSettings next
	) {
		bool clearanceChanged = current.LockClearance != next.LockClearance;
		if (clearanceChanged) {
			return CanAdministerController(controller, sender);
		}
		return CanAdministerController(controller, sender)
			|| CanUseControllerLock(controller, sender, current.LockClearance);
	}

	/// <summary>Checks Admin clearance on <paramref name="controller"/> and, for headless logic units, its linked doors.</summary>
	private static bool CanAdministerController(Thing controller, Human sender) {
		if (!DiegeticAccessApi.CanAdminister(controller, sender)) {
			return false;
		}
		if (controller is LogicAirlockControllerBase logic) {
			if (logic.InteriorDoor != null && !DiegeticAccessApi.CanAdminister(logic.InteriorDoor, sender)) {
				return false;
			}
			if (logic.ExteriorDoor != null && !DiegeticAccessApi.CanAdminister(logic.ExteriorDoor, sender)) {
				return false;
			}
		}
		return true;
	}

	/// <summary>Checks lock-toggle clearance on <paramref name="controller"/> and, for headless logic units, its linked doors.</summary>
	private static bool CanUseControllerLock(Thing controller, Human sender, DoorLockClearance clearance) {
		if (!DiegeticAccessApi.CanUseLock(controller, sender, clearance)) {
			return false;
		}
		if (controller is LogicAirlockControllerBase logic) {
			if (logic.InteriorDoor != null && !DiegeticAccessApi.CanUseLock(logic.InteriorDoor, sender, clearance)) {
				return false;
			}
			if (logic.ExteriorDoor != null && !DiegeticAccessApi.CanUseLock(logic.ExteriorDoor, sender, clearance)) {
				return false;
			}
		}
		return true;
	}
}
