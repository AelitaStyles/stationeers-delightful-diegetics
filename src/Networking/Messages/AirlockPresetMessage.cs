// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Boards;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Synchronises an Airlock circuitboard's <see cref="AirlockCrewPreset"/> selection across multiplayer peers.
/// </summary>
public sealed class AirlockPresetMessage : INetworkMessage {
	/// <summary>Reference ID of the configured Airlock circuitboard.</summary>
	public long BoardId;

	/// <summary>Encoded <see cref="AirlockCrewPreset"/> value.</summary>
	public byte Preset;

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
	public void Process(long hostId) {
		if (BoardId <= 0 || Preset > (byte)AirlockCrewPreset.Droid) {
			return;
		}
		if (NetworkManager.IsServer) {
			Thing target = Thing.Find(BoardId);
			if (target is not AirlockControlBase board || !board.IsAlive()) {
				return;
			}
		}

		AirlockCrewPreset parsed = (AirlockCrewPreset)Preset;
		AirlockCrewPresets.SetLocal(BoardId, parsed);

		if (NetworkManager.IsServer) {
			this.SendAll(hostId);
		}
	}
}
