// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Cartridges;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Edge-triggered network message (9 bytes) notifying peers when a player raises or lowers
/// a Tablet holding <c>CartridgeStationpedia</c>.
/// </summary>
public sealed class CartridgeInspectMessage : INetworkMessage {
	public long CartridgeId;
	public bool IsInspecting;

	/// <summary>
	/// Writes the cartridge ID and inspect flag to the network stream.
	/// </summary>
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(CartridgeId);
		writer.WriteBoolean(IsInspecting);
	}

	/// <summary>
	/// Reads the cartridge ID and inspect flag from the network stream.
	/// </summary>
	public void Deserialize(RocketBinaryReader reader) {
		CartridgeId = reader.ReadInt64();
		IsInspecting = reader.ReadBoolean();
	}

	/// <summary>
	/// Validates ownership on the server, applies the inspect state, and relays it to other clients.
	/// </summary>
	public void Process(long hostId) {
		if (CartridgeId <= 0) {
			return;
		}

		Cartridge cartridge = Thing.Find<Cartridge>(CartridgeId);
		if (!cartridge.IsAlive() || !StationpediaCartridgeBehaviour.TryGet(cartridge, out StationpediaCartridgeBehaviour behaviour)) {
			return;
		}

		if (NetworkManager.IsServer) {
			Human senderHuman = Client.Find(hostId)?.RegisteredHuman;
			Tablet tablet = cartridge.Tablet;
			if (!senderHuman.IsAlive() || !tablet.IsAlive() || tablet.RootParentHuman != senderHuman) {
				return;
			}
			if (IsInspecting && (tablet.ParentSlot == null || !tablet.ParentSlot.IsHandSlot)) {
				return;
			}
		}

		behaviour.SetRemoteInspecting(IsInspecting);

		if (NetworkManager.IsServer) {
			this.SendAll(hostId);
		}
	}
}
