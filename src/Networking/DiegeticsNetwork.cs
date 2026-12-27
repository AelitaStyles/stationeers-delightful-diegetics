// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Doors;
using DelightfulDiegetics.Networking.Messages;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit.Networking;

namespace DelightfulDiegetics.Networking;

/// <summary>
/// Multiplayer networking facade for Delightful Diegetics via <see cref="LaunchPadBooster"/>.
/// </summary>
internal static class DiegeticsNetwork {
	/// <summary>
	/// Configures required networking, Major.Minor version validation, join-prefix config sync,
	/// and custom network messages on the booster mod instance.
	/// </summary>
	public static void Register(Mod mod) {
		mod.Networking.Required = true;
		mod.Networking.VersionValidator = VersionValidators.SameMinor(mod);
		mod.Networking.JoinPrefixSerializer = new DiegeticsJoinPrefixSerializer();
		mod.Networking.RegisterMessage<CartridgeInspectMessage>();
		mod.Networking.RegisterMessage<AirlockPresetMessage>();
		mod.Networking.RegisterMessage<DoorPermissionsMessage>();
		mod.Networking.RegisterMessage<AirlockPermissionsMessage>();
		mod.Networking.RegisterMessage<LogicAirlockCommandMessage>();
		mod.Networking.RegisterMessage<LabellerScrewSelectMessage>();
	}

	/// <summary>
	/// Syncs server-authoritative gameplay settings (such as <see cref="DiegeticsConfig.SafeAirlockCancel"/>)
	/// to joining multiplayer clients.
	/// </summary>
	private sealed class DiegeticsJoinPrefixSerializer : IJoinPrefixSerializer {
		/// <inheritdoc />
		public void SerializeJoinPrefix(RocketBinaryWriter writer) {
			writer.WriteBoolean(DiegeticsConfig.SafeAirlockCancel?.Value ?? true);
			AirlockCrewPresets.SerializeJoinSnapshot(writer);
			DoorPermissionsStore.SerializeJoinSnapshot(writer);
		}

		/// <inheritdoc />
		public void DeserializeJoinPrefix(RocketBinaryReader reader) {
			bool safeAirlockCancel = reader.ReadBoolean();
			if (NetworkManager.IsClient) {
				DiegeticsConfig.SetServerSafeAirlockCancelOverride(safeAirlockCancel);
			}
			AirlockCrewPresets.DeserializeJoinSnapshot(reader);
			DoorPermissionsStore.DeserializeJoinSnapshot(reader);
		}
	}

	/// <summary>
	/// Sends an edge-triggered tablet inspect state update to multiplayer peers.
	/// </summary>
	public static void SendCartridgeInspect(long cartridgeId, bool isInspecting) {
		if (cartridgeId <= 0) return;
		if (!NetworkManager.IsClient && !NetworkManager.IsServer) return;

		CartridgeInspectMessage msg = new() {
			CartridgeId = cartridgeId,
			IsInspecting = isInspecting
		};

		msg.SendToPeers();
	}

	/// <summary>
	/// Broadcasts an Airlock circuitboard's <see cref="AirlockCrewPreset"/> selection to multiplayer peers.
	/// </summary>
	public static void SendAirlockPreset(long boardId, AirlockCrewPreset preset) {
		if (boardId <= 0) return;
		if (!NetworkManager.IsClient && !NetworkManager.IsServer) return;

		AirlockPresetMessage msg = new() {
			BoardId = boardId,
			Preset = (byte)preset
		};
		msg.SendToPeers();
	}

	/// <summary>
	/// Broadcasts a door's <see cref="DoorPermissionSettings"/> to multiplayer peers.
	/// </summary>
	public static void SendDoorPermissions(long doorId, DoorPermissionSettings settings) {
		if (doorId <= 0) return;
		if (!NetworkManager.IsClient && !NetworkManager.IsServer) return;

		DoorPermissionsMessage msg = new() {
			DoorId = doorId,
			PackedSettings = settings.PackByte()
		};
		msg.SendToPeers();
	}

	/// <summary>
	/// Broadcasts an airlock controller's <see cref="AirlockPermissionSettings"/> to multiplayer peers.
	/// </summary>
	public static void SendAirlockPermissions(long controllerId, AirlockPermissionSettings settings) {
		if (controllerId <= 0) return;
		if (!NetworkManager.IsClient && !NetworkManager.IsServer) return;

		AirlockPermissionsMessage msg = new() {
			ControllerId = controllerId,
			PackedSettings = settings.PackByte()
		};
		msg.SendToPeers();
	}

	/// <summary>Sends a Labeller device screw selection from a multiplayer client to the server.</summary>
	public static bool SendLabellerScrewSelection(Interactable interactable, Interaction interaction, long selectedThingId) {
		if (!NetworkManager.IsClient
			|| interactable?.Parent == null
			|| interaction.SourceThing == null
			|| interaction.DestinationThing == null
			|| interaction.SourceSlot == null
			|| selectedThingId < 0) {
			return false;
		}

		LabellerScrewSelectMessage msg = new() {
			DestinationId = interaction.DestinationThing.ReferenceId,
			InteractableId = interactable.InteractableId,
			SourceId = interaction.SourceThing.ReferenceId,
			SourceSlotIndex = interaction.SourceSlot.SlotIndex,
			SelectedThingId = selectedThingId
		};
		msg.SendToPeers();
		return true;
	}

	/// <summary>Sends a Cycle, SafeCancel, or EmergencyOverride command to a headless logic airlock controller.</summary>
	public static void SendLogicAirlockCommand(
		long controllerId,
		LogicAirlockCommand command,
		bool fromExterior = false,
		bool fromInsideChamber = false
	) {
		if (controllerId <= 0 || (!NetworkManager.IsClient && !NetworkManager.IsServer)) {
			return;
		}
		LogicAirlockCommandMessage msg = new() {
			ControllerId = controllerId,
			Command = (byte)command,
			State = command == LogicAirlockCommand.Cycle && fromInsideChamber ? (byte)1 : (byte)0,
			FromExterior = fromExterior
		};
		msg.SendToPeers();
	}

	/// <summary>Broadcasts a headless logic airlock controller's authoritative state to clients.</summary>
	public static void BroadcastLogicAirlockState(long controllerId, LogicAirlockState state) {
		if (controllerId <= 0 || !NetworkManager.IsServer) {
			return;
		}
		LogicAirlockCommandMessage msg = new() {
			ControllerId = controllerId,
			Command = (byte)LogicAirlockCommand.StateSync,
			State = (byte)state
		};
		msg.SendToPeers();
	}
}
