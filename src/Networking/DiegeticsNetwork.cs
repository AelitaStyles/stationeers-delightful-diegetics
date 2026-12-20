// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using DelightfulDiegetics.Boards;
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
		}

		/// <inheritdoc />
		public void DeserializeJoinPrefix(RocketBinaryReader reader) {
			bool safeAirlockCancel = reader.ReadBoolean();
			if (NetworkManager.IsClient) {
				DiegeticsConfig.SetServerSafeAirlockCancelOverride(safeAirlockCancel);
			}
			AirlockCrewPresets.DeserializeJoinSnapshot(reader);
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
}
