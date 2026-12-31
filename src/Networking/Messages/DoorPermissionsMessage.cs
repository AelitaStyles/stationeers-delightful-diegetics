// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Doors;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Synchronises a door's <see cref="DoorPermissionSettings"/> across multiplayer peers.
/// </summary>
public sealed class DoorPermissionsMessage : INetworkMessage {
	/// <summary>Reference ID of the target <see cref="Door"/>.</summary>
	public long DoorId { get; set; }

	/// <summary>Packed <see cref="DoorPermissionSettings"/> byte.</summary>
	public byte PackedSettings { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(DoorId);
		writer.WriteByte(PackedSettings);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		DoorId = reader.ReadInt64();
		PackedSettings = reader.ReadByte();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (DoorId <= 0) {
			return;
		}
		if (NetworkManager.IsServer) {
			if (!ThingLifetime.TryFindAlive(DoorId, out Door door)) {
				return;
			}
			if (!HeldItemValidation.TryResolveAliveSender(clientId, out Human sender)
				|| !DiegeticAccessApi.CanAdminister(door, sender)) {
				// Resync authoritative settings so the rejected client snaps back cleanly.
				new DoorPermissionsMessage {
					DoorId = DoorId,
					PackedSettings = DoorPermissionsStore.GetDoor(DoorId).PackByte()
				}.SendToClientId(clientId);
				return;
			}
		}

		DoorPermissionsStore.SetDoorLocal(DoorId, DoorPermissionSettings.UnpackByte(PackedSettings));

		if (NetworkManager.IsServer) {
			this.SendAll(clientId);
		}
	}
}
