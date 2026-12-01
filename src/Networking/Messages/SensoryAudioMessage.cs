// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using DelightfulDiegetics.Sensory;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// External sensory audio cues audible to nearby players in multiplayer.
/// Internal cues (heartbeat, stomach rumble, tinnitus, Geiger, visor static) stay local.
/// </summary>
public enum SensoryCueKind : byte {
	None = 0,
	DryCough = 1,
	ColdShiver = 2,
	BruteHit = 3,
	BurnSizzle = 4,
	DroidServo = 5,
	DroidFault = 6
}

/// <summary>
/// Compact network message (12 bytes) broadcasting an external sensory audio cue from a player
/// so nearby peers hear it in 3D space.
/// </summary>
public sealed class SensoryAudioMessage : INetworkMessage {
	private const float ServerMinIntervalSeconds = 0.18f;
	private static readonly Dictionary<(long HostId, SensoryCueKind Kind), float> LastRelayTimeByHostAndKind = new();

	public long EntityId;
	public SensoryCueKind CueKind;
	public byte Variant;
	public byte PitchByte;
	public byte VolumeByte;

	/// <summary>
	/// Encodes a pitch in [0.5, 1.5] into a single byte.
	/// </summary>
	public static byte EncodePitch(float pitch) =>
		(byte)Mathf.RoundToInt(Mathf.InverseLerp(0.5f, 1.5f, Mathf.Clamp(pitch, 0.5f, 1.5f)) * 255f);

	/// <summary>
	/// Decodes a quantised pitch byte back to [0.5, 1.5].
	/// </summary>
	public static float DecodePitch(byte encoded) =>
		Mathf.Lerp(0.5f, 1.5f, encoded / 255f);

	/// <summary>
	/// Encodes a normalised volume in [0, 1] into a single byte.
	/// </summary>
	public static byte EncodeVolume(float volume) =>
		(byte)Mathf.RoundToInt(Mathf.Clamp01(volume) * 255f);

	/// <summary>
	/// Decodes a quantised volume byte back to [0, 1].
	/// </summary>
	public static float DecodeVolume(byte encoded) => encoded / 255f;

	/// <summary>
	/// Clears server-side relay rate-limit tracking on world teardown.
	/// </summary>
	internal static void ClearSessionState() => LastRelayTimeByHostAndKind.Clear();

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(EntityId);
		writer.WriteByte((byte)CueKind);
		writer.WriteByte(Variant);
		writer.WriteByte(PitchByte);
		writer.WriteByte(VolumeByte);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		EntityId = reader.ReadInt64();
		byte rawKind = reader.ReadByte();
		CueKind = rawKind <= (byte)SensoryCueKind.DroidFault ? (SensoryCueKind)rawKind : SensoryCueKind.None;
		Variant = reader.ReadByte();
		PitchByte = reader.ReadByte();
		VolumeByte = reader.ReadByte();
	}

	/// <inheritdoc />
	public void Process(long hostId) {
		if (EntityId <= 0 || CueKind == SensoryCueKind.None) return;

		Human sourceHuman = Thing.Find<Human>(EntityId);
		if (!sourceHuman.IsAlive()) return;

		if (NetworkManager.IsServer) {
			Human senderHuman = Client.Find(hostId)?.RegisteredHuman;
			bool ownsEntity = (senderHuman.IsAlive() && senderHuman.ReferenceId == EntityId)
				|| (hostId >= 0 && sourceHuman.OrganBrain != null && sourceHuman.OrganBrain.ClientId == (ulong)hostId);
			if (!ownsEntity) return;

			float now = Time.unscaledTime;
			var rateKey = (hostId, CueKind);
			if (LastRelayTimeByHostAndKind.TryGetValue(rateKey, out float lastTime) && now - lastTime < ServerMinIntervalSeconds) {
				return;
			}
			LastRelayTimeByHostAndKind[rateKey] = now;
		}

		if (!GameManager.IsBatchMode && !ReferenceEquals(sourceHuman, InventoryManager.ParentHuman)) {
			SensoryFeedbackController.PlayRemoteCue(
				sourceHuman,
				CueKind,
				Variant,
				DecodePitch(PitchByte),
				DecodeVolume(VolumeByte)
			);
		}

		if (NetworkManager.IsServer) {
			this.SendAll(hostId);
		}
	}
}
