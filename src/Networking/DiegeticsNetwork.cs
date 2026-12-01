// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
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
	/// Configures required networking, Major.Minor version validation, and custom network messages
	/// on the booster mod instance.
	/// </summary>
	public static void Register(Mod mod) {
		mod.Networking.Required = true;
		mod.Networking.VersionValidator = new MajorMinorVersionValidator(DelightfulDiegeticsPlugin.PluginVersion);
		mod.Networking.RegisterMessage<CartridgeInspectMessage>();
		mod.Networking.RegisterMessage<SensoryAudioMessage>();
	}

	/// <summary>
	/// Broadcasts an external sensory audio cue for <paramref name="entityId"/> to multiplayer peers.
	/// </summary>
	public static void SendSensoryAudio(long entityId, SensoryCueKind cueKind, byte variant, float pitch, float volume) {
		if (entityId <= 0 || cueKind == SensoryCueKind.None) return;
		if (!NetworkManager.IsClient && !NetworkManager.IsServer) return;

		SensoryAudioMessage msg = new() {
			EntityId = entityId,
			CueKind = cueKind,
			Variant = variant,
			PitchByte = SensoryAudioMessage.EncodePitch(pitch),
			VolumeByte = SensoryAudioMessage.EncodeVolume(volume)
		};

		if (NetworkManager.IsServer) {
			msg.SendAll(-1);
		} else {
			msg.SendToHost();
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

		if (NetworkManager.IsServer) {
			msg.SendAll(-1);
		} else {
			msg.SendToHost();
		}
	}
}
