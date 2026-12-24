// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Prefabs;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Maps supported vanilla <see cref="Motherboard"/> types (and opted-in optional mod compat boards)
/// to their <see cref="ConsoleBoardAdapter"/> factories.
/// Any third-party board not explicitly registered is left untouched.
/// </summary>
internal static class ConsoleBoardRegistry {
	/// <summary>
	/// Attempts to create a <see cref="ConsoleBoardAdapter"/> for <paramref name="board"/>.
	/// Matches vanilla boards by both CLR type and exact <see cref="Thing.PrefabName"/> so modded
	/// circuitboards cloned from vanilla prefabs are never hijacked.
	/// </summary>
	public static ConsoleBoardAdapter TryCreateAdapter(Motherboard board) {
		if (board == null) {
			return null;
		}

		Type boardType = board.GetType();
		if (boardType.Assembly == typeof(Motherboard).Assembly && !string.IsNullOrEmpty(board.PrefabName)) {
			return ControlBoardFactories.TryCreate(boardType, board.PrefabName, board)
				?? MotherboardFactories.TryCreate(boardType, board.PrefabName, board);
		}

		return DiegeticEmbedApi.TryCreateBoardAdapter(board)
			?? CctvCompat.TryCreateAdapter(board);
	}
}

/// <summary>Factory table for vanilla control and display circuitboards.</summary>
internal static class ControlBoardFactories {
	private static readonly Dictionary<(Type Type, string PrefabName), Func<Motherboard, ConsoleBoardAdapter>> Factories = new() {
		[(typeof(GasDisplay), "CircuitboardGasDisplay")] = board => new GasDisplayAdapter((GasDisplay)board),
		[(typeof(GasDisplay), StationpediaCircuitboardPrefabBuilder.PrefabName)] = board => new StationpediaBoardAdapter(board),
		[(typeof(PowerControl), "CircuitboardPowerControl")] = board => new PowerControlAdapter((PowerControl)board),
		[(typeof(HashDisplay), "CircuitboardHashDisplay")] = board => new HashDisplayAdapter((HashDisplay)board),
		[(typeof(GraphDisplay), "CircuitboardGraphDisplay")] = board => new GraphDisplayAdapter((GraphDisplay)board),
		[(typeof(DoorControl), "CircuitboardDoorControl")] = board => new DoorControlAdapter((DoorControl)board),
		[(typeof(ModeControl), "CircuitboardModeControl")] = board => new ModeControlAdapter((ModeControl)board),
		[(typeof(SolarControl), "CircuitboardSolarControl")] = board => new SolarControlAdapter((SolarControl)board),
		[(typeof(AirControl), "CircuitboardAirControl")] = board => new AirControlAdapter((AirControl)board),
		[(typeof(AirlockControl), "CircuitboardAirlockControl")] = board => new AirlockControlAdapter((AirlockControl)board),
		[(typeof(AdvancedAirlockControl), "CircuitboardAdvAirlockControl")] = board => new AdvancedAirlockControlAdapter((AdvancedAirlockControl)board)
	};

	/// <summary>Attempts to create a control or display circuitboard adapter.</summary>
	public static ConsoleBoardAdapter TryCreate(Type boardType, string prefabName, Motherboard board) =>
		Factories.TryGetValue((boardType, prefabName), out var factory) ? factory(board) : null;
}

/// <summary>Factory table for vanilla multi-panel motherboards.</summary>
internal static class MotherboardFactories {
	private static readonly Dictionary<(Type Type, string PrefabName), Func<Motherboard, ConsoleBoardAdapter>> Factories = new() {
		[(typeof(SorterMotherboard), "MotherboardSorter")] = board => new SorterMotherboardAdapter((SorterMotherboard)board),
		[(typeof(LogicMotherboard), "MotherboardLogic")] = board => new LogicMotherboardAdapter((LogicMotherboard)board),
		[(typeof(CommsMotherboard), "MotherboardComms")] = board => new CommsMotherboardAdapter((CommsMotherboard)board),
		[(typeof(MapMotherboard), "MotherboardMap")] = board => DynamicStormsCompat.IsInstalled
			? null
			: new MapMotherboardAdapter((MapMotherboard)board),
		[(typeof(RocketMotherboard), "MotherboardRockets")] = board => new RocketMotherboardAdapter((RocketMotherboard)board),
		[(typeof(ProgrammableChipMotherboard), "MotherboardProgrammableChip")] = board => new ProgrammableChipMotherboardAdapter((ProgrammableChipMotherboard)board)
	};

	/// <summary>Attempts to create a heavy motherboard adapter.</summary>
	public static ConsoleBoardAdapter TryCreate(Type boardType, string prefabName, Motherboard board) =>
		Factories.TryGetValue((boardType, prefabName), out var factory) ? factory(board) : null;
}
