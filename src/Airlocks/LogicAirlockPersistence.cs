// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Doors;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Serialisable snapshot of linked device reference IDs, operational state, and target pressures
/// for a <see cref="LogicAirlockControllerBase"/>.
/// </summary>
internal sealed class LogicAirlockLinks {
	/// <summary>Linked interior <see cref="Assets.Scripts.Objects.Structures.Door"/> reference ID.</summary>
	public long InteriorDoorId;

	/// <summary>Linked exterior <see cref="Assets.Scripts.Objects.Structures.Door"/> reference ID.</summary>
	public long ExteriorDoorId;

	/// <summary>Linked primary (or interior) active vent reference ID.</summary>
	public long PrimaryVentId;

	/// <summary>Linked secondary (exterior) active vent reference ID (Advanced mode).</summary>
	public long SecondaryVentId;

	/// <summary>Linked chamber <see cref="Assets.Scripts.Objects.Electrical.GasSensor"/> reference ID.</summary>
	public long SensorId;

	/// <summary>Optional linked warning <see cref="Assets.Scripts.Objects.Electrical.WallLight"/> reference ID.</summary>
	public long LightId;

	/// <summary>Optional linked warning <see cref="Assets.Scripts.Objects.Electrical.Speaker"/> reference ID.</summary>
	public long SpeakerId;

	/// <summary>Current airlock state machine phase.</summary>
	public LogicAirlockState State;

	/// <summary>Target interior pressure (kPa).</summary>
	public double TargetInteriorKpa = 101.325;

	/// <summary>Target exterior pressure (kPa).</summary>
	public double TargetExteriorKpa;
}

/// <summary>
/// Persists and serialises linked device IDs, target pressures, and state for <see cref="LogicAirlockControllerBase"/>
/// across world saves, join snapshots, and live multiplayer updates.
/// </summary>
internal static class LogicAirlockPersistence {
	private const string SaveStatePrefix = "DD.LogicAirlock:";

	/// <summary>Writes linked device IDs, airlock permissions, and crew presets into <paramref name="data"/>.</summary>
	public static void WriteSave(long controllerId, ThingSaveData data, LogicAirlockLinks links) {
		if (data == null || links == null) {
			return;
		}
		DoorPermissionsStore.WriteAirlockToSaveData(controllerId, data);
		AirlockCrewPresets.WriteToSaveData(controllerId, data);
		string payload = string.Format(
			CultureInfo.InvariantCulture,
			"{0},{1},{2},{3},{4},{5},{6},{7},{8:F2},{9:F2}",
			links.InteriorDoorId,
			links.ExteriorDoorId,
			links.PrimaryVentId,
			links.SecondaryVentId,
			links.SensorId,
			links.LightId,
			links.SpeakerId,
			(byte)links.State,
			links.TargetInteriorKpa,
			links.TargetExteriorKpa
		);
		ThingStatePersistence.Write(data, SaveStatePrefix, payload);
	}

	/// <summary>Restores linked device IDs, permissions, and crew presets from <paramref name="data"/>.</summary>
	public static bool TryReadSave(long controllerId, ThingSaveData data, LogicAirlockLinks target) {
		DoorPermissionsStore.ReadAirlockFromSaveData(controllerId, data);
		AirlockCrewPresets.ReadFromSaveData(controllerId, data);
		if (data == null || target == null || !ThingStatePersistence.TryRead(data, SaveStatePrefix, out string raw) || string.IsNullOrEmpty(raw)) {
			return false;
		}
		string[] parts = raw.Split(',');
		if (parts.Length < 8) {
			return false;
		}
		long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out target.InteriorDoorId);
		long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out target.ExteriorDoorId);
		long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out target.PrimaryVentId);
		long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out target.SecondaryVentId);
		long.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out target.SensorId);
		long.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out target.LightId);
		long.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out target.SpeakerId);
		if (byte.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte st)) {
			target.State = (LogicAirlockState)st;
		}
		if (parts.Length >= 10) {
			double.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out target.TargetInteriorKpa);
			double.TryParse(parts[9], NumberStyles.Float, CultureInfo.InvariantCulture, out target.TargetExteriorKpa);
		}
		return true;
	}

	/// <summary>Serialises linked device IDs, state, and target pressures to a multiplayer stream.</summary>
	public static void WriteNetwork(RocketBinaryWriter writer, LogicAirlockLinks links) {
		writer.WriteInt64(links.InteriorDoorId);
		writer.WriteInt64(links.ExteriorDoorId);
		writer.WriteInt64(links.PrimaryVentId);
		writer.WriteInt64(links.SecondaryVentId);
		writer.WriteInt64(links.SensorId);
		writer.WriteInt64(links.LightId);
		writer.WriteInt64(links.SpeakerId);
		writer.WriteByte((byte)links.State);
		writer.WriteDouble(links.TargetInteriorKpa);
		writer.WriteDouble(links.TargetExteriorKpa);
	}

	/// <summary>Captures current linked device reference IDs, state, and target pressures from <paramref name="ctrl"/>.</summary>
	public static LogicAirlockLinks Capture(LogicAirlockControllerBase ctrl) => new() {
		InteriorDoorId = ctrl.InteriorDoor != null ? ctrl.InteriorDoor.ReferenceId : 0,
		ExteriorDoorId = ctrl.ExteriorDoor != null ? ctrl.ExteriorDoor.ReferenceId : 0,
		PrimaryVentId = ctrl.PrimaryVent is Assets.Scripts.Objects.Pipes.Device v1 ? v1.ReferenceId : 0,
		SecondaryVentId = ctrl.SecondaryVent is Assets.Scripts.Objects.Pipes.Device v2 ? v2.ReferenceId : 0,
		SensorId = ctrl.ChamberSensor != null ? ctrl.ChamberSensor.ReferenceId : 0,
		LightId = ctrl.WarningLight != null ? ctrl.WarningLight.ReferenceId : 0,
		SpeakerId = ctrl.WarningSpeaker != null ? ctrl.WarningSpeaker.ReferenceId : 0,
		State = ctrl.AirlockState,
		TargetInteriorKpa = ctrl.InteriorTargetPressureKpa,
		TargetExteriorKpa = ctrl.ExteriorTargetPressureKpa
	};

	/// <summary>Resolves all linked device references from <paramref name="saved"/> onto <paramref name="ctrl"/>, clearing unlinked slots.</summary>
	public static void ApplyLinks(LogicAirlockControllerBase ctrl, LogicAirlockLinks saved) {
		ctrl.ApplyResolvedLinks(
			saved.InteriorDoorId > 0 ? Thing.Find<Assets.Scripts.Objects.Structures.Door>(saved.InteriorDoorId) : null,
			saved.ExteriorDoorId > 0 ? Thing.Find<Assets.Scripts.Objects.Structures.Door>(saved.ExteriorDoorId) : null,
			saved.PrimaryVentId > 0 ? Thing.Find<Assets.Scripts.Objects.Pipes.Device>(saved.PrimaryVentId) : null,
			saved.SecondaryVentId > 0 ? Thing.Find<Assets.Scripts.Objects.Pipes.Device>(saved.SecondaryVentId) : null,
			saved.SensorId > 0 ? Thing.Find<Assets.Scripts.Objects.Electrical.GasSensor>(saved.SensorId) : null,
			saved.LightId > 0 ? Thing.Find<Assets.Scripts.Objects.Structures.WallLight>(saved.LightId) : null,
			saved.SpeakerId > 0 ? Thing.Find<Assets.Scripts.Objects.Electrical.Speaker>(saved.SpeakerId) : null
		);
	}

	/// <summary>Returns <c>true</c> if any non-zero saved link ID is not yet resolved on <paramref name="ctrl"/>.</summary>
	public static bool HasUnresolvedLinks(LogicAirlockControllerBase ctrl, LogicAirlockLinks saved) =>
		HasUnresolvedCoreLinks(ctrl, saved) || HasUnresolvedAuxLinks(ctrl, saved);

	private static bool HasUnresolvedCoreLinks(LogicAirlockControllerBase ctrl, LogicAirlockLinks saved) =>
		(saved.InteriorDoorId > 0 && ctrl.InteriorDoor == null)
		|| (saved.ExteriorDoorId > 0 && ctrl.ExteriorDoor == null)
		|| (saved.PrimaryVentId > 0 && ctrl.PrimaryVent == null)
		|| (saved.SecondaryVentId > 0 && ctrl.SecondaryVent == null);

	private static bool HasUnresolvedAuxLinks(LogicAirlockControllerBase ctrl, LogicAirlockLinks saved) =>
		(saved.SensorId > 0 && ctrl.ChamberSensor == null)
		|| (saved.LightId > 0 && ctrl.WarningLight == null)
		|| (saved.SpeakerId > 0 && ctrl.WarningSpeaker == null);

	/// <summary>Deserialises linked device IDs, state, and target pressures from a multiplayer stream.</summary>
	public static void ReadNetwork(RocketBinaryReader reader, LogicAirlockLinks target) {
		target.InteriorDoorId = reader.ReadInt64();
		target.ExteriorDoorId = reader.ReadInt64();
		target.PrimaryVentId = reader.ReadInt64();
		target.SecondaryVentId = reader.ReadInt64();
		target.SensorId = reader.ReadInt64();
		target.LightId = reader.ReadInt64();
		target.SpeakerId = reader.ReadInt64();
		target.State = (LogicAirlockState)reader.ReadByte();
		target.TargetInteriorKpa = reader.ReadDouble();
		target.TargetExteriorKpa = reader.ReadDouble();
	}
}
