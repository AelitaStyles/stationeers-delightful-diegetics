// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Tools;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Client-to-server message applying a device choice (or clear when <see cref="SelectedThingId"/> is <c>0</c>)
/// selected from the diegetic Labeller monochrome LCD screw picker.
/// </summary>
public sealed class LabellerScrewSelectMessage : INetworkMessage {
	private const float MaxReachMetres = 8f;
	/// <summary>ReferenceId of the logic unit owning the target screw.</summary>
	public long DestinationId { get; set; }

	/// <summary>Interactable index on <see cref="DestinationId"/> identifying the screw.</summary>
	public int InteractableId { get; set; }

	/// <summary>ReferenceId of the player/entity holding the Labeller.</summary>
	public long SourceId { get; set; }

	/// <summary>Slot index on <see cref="SourceId"/> containing the Labeller.</summary>
	public int SourceSlotIndex { get; set; }

	/// <summary>ReferenceId of the chosen target device, or <c>0</c> to clear the screw.</summary>
	public long SelectedThingId { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(DestinationId);
		writer.WriteInt32(InteractableId);
		writer.WriteInt64(SourceId);
		writer.WriteInt32(SourceSlotIndex);
		writer.WriteInt64(SelectedThingId);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		DestinationId = reader.ReadInt64();
		InteractableId = reader.ReadInt32();
		SourceId = reader.ReadInt64();
		SourceSlotIndex = reader.ReadInt32();
		SelectedThingId = reader.ReadInt64();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || !GameManager.RunSimulation || SelectedThingId < 0) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(DestinationId, out Thing destination)
			|| !ThingLifetime.TryFindAlive(SourceId, out Thing source)) {
			return;
		}
		if (!ValidateSenderAndIndices(clientId, destination, source)) {
			return;
		}

		Interactable interactable = destination.Interactables[InteractableId];
		Slot sourceSlot = source.Slots[SourceSlotIndex];
		if (interactable == null || sourceSlot == null || sourceSlot.Get() is not Labeller) {
			return;
		}

		Interaction interaction = new(source, sourceSlot, destination, altKey: false);
		LabellerScrewBridge.ProcessSelection(SelectedThingId, () => OnServer.InteractWith(interactable, interaction));
	}

	private bool ValidateSenderAndIndices(long clientId, Thing destination, Thing source) {
		if (!HeldItemValidation.TryValidateSenderInRange(clientId, destination.Position, MaxReachMetres, out Human sender)
			|| source != sender) {
			return false;
		}
		if (InteractableId < 0 || destination.Interactables == null || InteractableId >= destination.Interactables.Count) {
			return false;
		}
		return SourceSlotIndex >= 0 && source.Slots != null && SourceSlotIndex < source.Slots.Count;
	}
}
