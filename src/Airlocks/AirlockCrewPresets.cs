// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using DelightfulDiegetics.Networking;
using Stationeers.ModKit;

using DelightfulDiegetics.Boards;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Per-board storage, <see cref="ThingStatePersistence"/> persistence, and multiplayer sync helpers
/// for <see cref="AirlockCrewPreset"/> settings on Airlock and Advanced Airlock circuitboards.
/// </summary>
internal static class AirlockCrewPresets {
	private const string StatePrefix = "DD.AirlockPreset:";

	private static readonly ConcurrentDictionary<long, AirlockCrewPreset> ByBoardId = new();

	/// <summary>Returns the configured crew alert preset for <paramref name="boardId"/>.</summary>
	public static AirlockCrewPreset Get(long boardId) {
		if (boardId <= 0) {
			return AirlockCrewPreset.Off;
		}
		return ByBoardId.TryGetValue(boardId, out AirlockCrewPreset preset) ? preset : AirlockCrewPreset.Off;
	}

	/// <summary>Cycles to the next <see cref="AirlockCrewPreset"/> and broadcasts the change in multiplayer.</summary>
	public static AirlockCrewPreset CycleNext(Thing board) => Step(board, 1);

	/// <summary>Steps the <see cref="AirlockCrewPreset"/> by <paramref name="delta"/> (wrapping) and broadcasts in multiplayer.</summary>
	public static AirlockCrewPreset Step(Thing board, int delta) {
		if (board == null || board.ReferenceId <= 0) {
			return AirlockCrewPreset.Off;
		}
		AirlockCrewPreset current = Get(board.ReferenceId);
		int count = 4;
		int nextIdx = (((int)current + delta) % count + count) % count;
		AirlockCrewPreset next = (AirlockCrewPreset)nextIdx;
		SetLocal(board.ReferenceId, next);
		DiegeticsNetwork.SendAirlockPreset(board.ReferenceId, next);
		return next;
	}

	/// <summary>Applies a preset locally (from save load or network message) and marks the board host dirty.</summary>
	public static void SetLocal(long boardId, AirlockCrewPreset preset) {
		if (boardId <= 0) {
			return;
		}
		if (!Enum.IsDefined(typeof(AirlockCrewPreset), preset) || preset == AirlockCrewPreset.Off) {
			ByBoardId.TryRemove(boardId, out _);
		} else {
			ByBoardId[boardId] = preset;
		}

		if (GameManager.IsMainThread && !GameManager.IsBatchMode
			&& ThingLifetime.TryFindAlive(boardId, out Assets.Scripts.Objects.Items.Motherboard mb)) {
			ConsoleBoardHost.NotifyDirty(mb);
		}
	}

	/// <summary>Writes the board's preset into <paramref name="saveData"/> during world save.</summary>
	public static void WriteToSaveData(long boardId, ThingSaveData saveData) {
		if (saveData == null) {
			return;
		}
		AirlockCrewPreset preset = Get(boardId);
		if (preset == AirlockCrewPreset.Off) {
			return;
		}
		ThingStatePersistence.Write(saveData, StatePrefix, ((byte)preset).ToString());
	}

	/// <summary>Restores a board's preset from <paramref name="saveData"/> during world load.</summary>
	public static void ReadFromSaveData(long boardId, ThingSaveData saveData) {
		if (boardId <= 0 || saveData == null) {
			return;
		}
		if (ThingStatePersistence.TryRead(saveData, StatePrefix, out string raw)
			&& byte.TryParse(raw, out byte val)
			&& val <= (byte)AirlockCrewPreset.Droid) {
			SetLocal(boardId, (AirlockCrewPreset)val);
		}
	}

	/// <summary>Serialises all non-default airlock presets into the multiplayer join prefix stream.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) {
		List<KeyValuePair<long, AirlockCrewPreset>> entries = new();
		foreach (var kvp in ByBoardId) {
			if (kvp.Key > 0 && kvp.Value != AirlockCrewPreset.Off) {
				entries.Add(kvp);
			}
		}
		writer.WriteInt32(entries.Count);
		for (int i = 0; i < entries.Count; i++) {
			writer.WriteInt64(entries[i].Key);
			writer.WriteByte((byte)entries[i].Value);
		}
	}

	/// <summary>Deserialises airlock presets received from the server on multiplayer join.</summary>
	public static void DeserializeJoinSnapshot(RocketBinaryReader reader) {
		int count = reader.ReadInt32();
		if (count < 0 || count > 16384) {
			return;
		}
		if (NetworkManager.IsClient) {
			ByBoardId.Clear();
		}
		for (int i = 0; i < count; i++) {
			long id = reader.ReadInt64();
			byte raw = reader.ReadByte();
			if (NetworkManager.IsClient && id > 0 && raw <= (byte)AirlockCrewPreset.Droid) {
				SetLocal(id, (AirlockCrewPreset)raw);
			}
		}
	}

	/// <summary>Clears cached presets on world teardown or shutdown.</summary>
	public static void Clear() {
		ByBoardId.Clear();
	}
}
