// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Tools;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Edge-triggered network message (9 bytes) notifying peers when a player raises or lowers
/// a held Tablet cartridge, Labeller, or Laptop for inspect zoom.
/// </summary>
public sealed class CartridgeInspectMessage : INetworkMessage {
	/// <summary>Reference ID of the inspected <see cref="Cartridge"/>, <see cref="Labeller"/>, or <see cref="Laptop"/>.</summary>
	public long CartridgeId { get; set; }

	/// <summary>Whether the holding player is currently inspecting the item.</summary>
	public bool IsInspecting { get; set; }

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
	public void Process(long clientId) {
		if (CartridgeId <= 0) {
			return;
		}

		if (!ThingLifetime.TryFindAlive(CartridgeId, out Thing target)) {
			return;
		}

		DynamicThing heldItem = target switch {
			Cartridge cartridge => cartridge.Tablet,
			Labeller labeller => labeller,
			Laptop laptop => laptop,
			_ => null
		};
		if (heldItem == null || !ValidateHeldBySender(heldItem, clientId, IsInspecting)) {
			return;
		}

		if (!GameManager.IsBatchMode) {
			ApplyRemoteInspectState(target, IsInspecting);
		}

		if (NetworkManager.IsServer) {
			this.SendAll(clientId);
		}
	}

	/// <summary>
	/// Verifies on the server that <paramref name="heldItem"/> belongs to the sending client when entering
	/// inspect mode, while still allowing exit notifications if the item was just dropped or stowed.
	/// </summary>
	private static bool ValidateHeldBySender(DynamicThing heldItem, long clientId, bool isInspecting) {
		if (!NetworkManager.IsServer) {
			return true;
		}
		Human senderHuman = Client.Find(clientId)?.RegisteredHuman;
		if (!senderHuman.IsAlive() || !heldItem.IsAlive()) {
			return false;
		}
		if (isInspecting) {
			return heldItem.RootParentHuman == senderHuman
				&& heldItem.ParentSlot != null
				&& heldItem.ParentSlot.IsHandSlot;
		}
		return heldItem.RootParentHuman == senderHuman || heldItem.RootParentHuman == null;
	}

	/// <summary>Routes the replicated inspect-pose state to the target cartridge, labeller, or laptop controller.</summary>
	private static void ApplyRemoteInspectState(Thing target, bool isInspecting) {
		if (target is Cartridge cartridge) {
			if (StationpediaCartridgeBehaviour.TryGet(cartridge, out StationpediaCartridgeBehaviour stationpedia)) {
				stationpedia.SetRemoteInspecting(isInspecting);
			} else if (CartridgeScreenHost.TryGet(cartridge, out CartridgeScreenHost host)) {
				host.SetRemoteInspecting(isInspecting);
			} else {
				CartridgeScreenHost.EnsureAttached(cartridge)?.SetRemoteInspecting(isInspecting);
			}
		} else if (target is Labeller labeller) {
			LabellerScreenController.EnsureAttached(labeller)?.SetRemoteInspecting(isInspecting);
		} else if (target is Laptop laptop) {
			LaptopInspectController.EnsureAttached(laptop)?.SetRemoteInspecting(isInspecting);
		}
	}
}
