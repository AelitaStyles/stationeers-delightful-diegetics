// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Doors;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace DelightfulDiegetics.Networking.Messages;

/// <summary>
/// Command codes sent between door displays and headless <see cref="LogicAirlockControllerBase"/> units.
/// </summary>
public enum LogicAirlockCommand : byte {
	/// <summary>Initiate a normal airlock cycle.</summary>
	Cycle = 0,

	/// <summary>Safely abort an in-transit cycle and repressurise to interior.</summary>
	SafeCancel = 1,

	/// <summary>Abort an in-transit cycle and open the destination door immediately.</summary>
	EmergencyOverride = 2,

	/// <summary>Server-to-client authoritative state replication.</summary>
	StateSync = 3
}

/// <summary>
/// Synchronises cycle/cancel/override commands and authoritative state transitions for
/// headless <see cref="LogicAirlockControllerBase"/> units across multiplayer peers.
/// </summary>
public sealed class LogicAirlockCommandMessage : INetworkMessage {
	/// <summary>Reference ID of the target <see cref="LogicAirlockControllerBase"/>.</summary>
	public long ControllerId { get; set; }

	/// <summary>Encoded <see cref="LogicAirlockCommand"/>.</summary>
	public byte Command { get; set; }

	/// <summary>
	/// Encoded <see cref="LogicAirlockState"/> when <see cref="Command"/> is <see cref="LogicAirlockCommand.StateSync"/>,
	/// or non-zero when a <see cref="LogicAirlockCommand.Cycle"/> request originated from inside the airlock chamber.
	/// </summary>
	public byte State { get; set; }

	/// <summary><c>true</c> when a <see cref="LogicAirlockCommand.Cycle"/> request was triggered from the exterior door.</summary>
	public bool FromExterior { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(ControllerId);
		writer.WriteByte(Command);
		writer.WriteByte(State);
		writer.WriteBoolean(FromExterior);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		ControllerId = reader.ReadInt64();
		Command = reader.ReadByte();
		State = reader.ReadByte();
		FromExterior = reader.ReadBoolean();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (ControllerId <= 0 || !ThingLifetime.TryFindAlive(ControllerId, out LogicAirlockControllerBase controller)) {
			return;
		}

		LogicAirlockCommand cmd = (LogicAirlockCommand)Command;
		if (cmd == LogicAirlockCommand.StateSync) {
			if (NetworkManager.IsClient) {
				controller.ApplyReplicatedState((LogicAirlockState)State);
			}
			return;
		}

		if (!NetworkManager.IsServer) {
			return;
		}

		ProcessServerCommand(controller, cmd, clientId);
	}

	/// <summary>Validates and executes a client-sent cycle, safe cancel, or emergency override on the server.</summary>
	private void ProcessServerCommand(LogicAirlockControllerBase controller, LogicAirlockCommand cmd, long clientId) {
		if (cmd is LogicAirlockCommand.SafeCancel or LogicAirlockCommand.EmergencyOverride
			&& !DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			return;
		}

		if (!HeldItemValidation.TryResolveAliveSender(clientId, out Human sender)) {
			return;
		}
		if (cmd == LogicAirlockCommand.Cycle && !CanSenderCycle(controller, sender, FromExterior, fromInsideChamber: State != 0)) {
			return;
		}

		controller.ExecuteServerCommand(cmd);
	}

	/// <summary>Validates airlock lock-mode permissions and access clearance for a cycle request on the server.</summary>
	private static bool CanSenderCycle(
		LogicAirlockControllerBase controller,
		Human sender,
		bool fromExterior,
		bool fromInsideChamber
	) {
		AirlockPermissionSettings perms = DoorPermissionsStore.GetAirlock(controller.ReferenceId);
		if (perms.LockMode == AirlockLockMode.OutOfService) {
			return false;
		}
		if (!fromInsideChamber && perms.IsCycleBlockedFromDoor(fromExterior)) {
			return false;
		}
		if (perms.LockMode != AirlockLockMode.Restricted) {
			return true;
		}
		if (!DiegeticAccessApi.CanOperate(controller, sender)) {
			return false;
		}
		Door initiatingDoor = fromExterior ? controller.ExteriorDoor : controller.InteriorDoor;
		return initiatingDoor == null || DiegeticAccessApi.CanOperate(initiatingDoor, sender);
	}
}
