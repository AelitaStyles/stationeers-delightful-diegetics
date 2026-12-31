// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Networking;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Per-board storage, <see cref="ThingStatePersistence"/> persistence, and multiplayer sync helpers
/// for <see cref="AirlockCrewPreset"/> settings on Airlock and Advanced Airlock circuitboards.
/// </summary>
internal static class AirlockCrewPresets {
	private static readonly ThingByteSettingStore<AirlockCrewPreset> Store = new(
		statePrefix: "DD.AirlockPreset:",
		defaultValue: AirlockCrewPreset.Off,
		isDefault: preset => !Enum.IsDefined(typeof(AirlockCrewPreset), preset) || preset == AirlockCrewPreset.Off,
		pack: preset => (byte)preset,
		unpack: raw => raw <= (byte)AirlockCrewPreset.Droid ? (AirlockCrewPreset)raw : AirlockCrewPreset.Off,
		maxJoinEntries: 16384
	);

	/// <summary>Returns the configured crew alert preset for <paramref name="boardId"/>.</summary>
	public static AirlockCrewPreset Get(long boardId) => Store.Get(boardId);

	/// <summary>Steps the <see cref="AirlockCrewPreset"/> by <paramref name="delta"/> (wrapping) and broadcasts in multiplayer.</summary>
	public static AirlockCrewPreset Step(Thing board, int delta) {
		if (board == null || board.ReferenceId <= 0) {
			return AirlockCrewPreset.Off;
		}
		AirlockCrewPreset current = Get(board.ReferenceId);
		const int count = 4;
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
		Store.SetLocal(boardId, preset);
		NotifyBoardDirty(boardId);
	}

	/// <summary>Writes the board's preset into <paramref name="saveData"/> during world save.</summary>
	public static void WriteToSaveData(long boardId, ThingSaveData saveData) =>
		Store.WriteToSaveData(boardId, saveData);

	/// <summary>Restores a board's preset from <paramref name="saveData"/> during world load.</summary>
	public static void ReadFromSaveData(long boardId, ThingSaveData saveData) =>
		Store.ReadFromSaveData(boardId, saveData, (id, _) => NotifyBoardDirty(id));

	/// <summary>Serialises all non-default airlock presets into the multiplayer join prefix stream.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) =>
		Store.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises airlock presets received from the server on multiplayer join.</summary>
	public static void DeserializeJoinSnapshot(RocketBinaryReader reader) =>
		Store.DeserializeJoinSnapshot(reader, (id, _) => NotifyBoardDirty(id));

	/// <summary>Clears cached presets on world teardown or shutdown.</summary>
	public static void Clear() => Store.Clear();

	private static void NotifyBoardDirty(long boardId) {
		if (GameManager.IsMainThread && !GameManager.IsBatchMode
			&& ThingLifetime.TryFindAlive(boardId, out Assets.Scripts.Objects.Items.Motherboard mb)) {
			ConsoleBoardHost.NotifyDirty(mb);
		}
	}
}
