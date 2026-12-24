// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Boards;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Synchronises an Airlock circuitboard's <see cref="AirlockCrewPreset"/> selection across multiplayer peers.
/// </summary>
public sealed class AirlockPresetMessage : INetworkMessage {
	/// <summary>Reference ID of the configured Airlock circuitboard.</summary>
	public long BoardId { get; set; }

	/// <summary>Encoded <see cref="AirlockCrewPreset"/> value.</summary>
	public byte Preset { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(BoardId);
		writer.WriteByte(Preset);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		BoardId = reader.ReadInt64();
		Preset = reader.ReadByte();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (BoardId <= 0 || Preset > (byte)AirlockCrewPreset.Droid) {
			return;
		}
		if (NetworkManager.IsServer
			&& (!ThingLifetime.TryFindAlive(BoardId, out Thing target)
				|| target is not (AirlockControlBase or LogicAirlockControllerBase))) {
			return;
		}

		AirlockCrewPreset parsed = (AirlockCrewPreset)Preset;
		AirlockCrewPresets.SetLocal(BoardId, parsed);

		if (NetworkManager.IsServer) {
			this.SendAll(clientId);
		}
	}
}
