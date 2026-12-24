// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Doors;
using Stationeers.ModKit;
using Stationeers.UiKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Unified airlock controller interface implemented by both vanilla console <see cref="AirlockControlBase"/>
/// adapters and headless logic-kit airlock controllers so door displays and permissions work identically.
/// </summary>
internal interface IDiegeticAirlockController {
	/// <summary>Authoritative controller <see cref="Thing.ReferenceId"/>.</summary>
	long ControllerId { get; }

	/// <summary>Underlying <see cref="Thing"/> for access/permission checks.</summary>
	Thing ControllerThing { get; }

	/// <summary>Linked interior <see cref="Door"/>, if any.</summary>
	Door InteriorDoor { get; }

	/// <summary>Linked exterior <see cref="Door"/>, if any.</summary>
	Door ExteriorDoor { get; }

	/// <summary>Whether the governing console or logic airlock controller itself is powered and switched on.</summary>
	bool IsControllerPowered { get; }

	/// <summary>Whether the airlock is powered and has all required devices linked.</summary>
	bool IsOperable { get; }

	/// <summary>Whether the airlock is actively pressurising or depressurising.</summary>
	bool IsInTransit { get; }

	/// <summary>Whether a new cycle can currently be initiated.</summary>
	bool CanStartCycle { get; }

	/// <summary>Short chamber state caption (e.g. <c>INTERIOR</c>, <c>EXTERIOR</c>, <c>PRESSURISING</c>).</summary>
	string StateCaption { get; }

	/// <summary>Short action label for a narrow door display button.</summary>
	string CycleActionLabel { get; }

	/// <summary>Visual variant for the primary cycle button.</summary>
	ScreenVariant CycleActionVariant { get; }

	/// <summary>Samples chamber pressure, temperature, gauge fill, and crew hazard text.</summary>
	AirlockChamberSnapshot SampleChamber();

	/// <summary>Initiates a normal airlock cycle from the specified door side.</summary>
	void TriggerCycle(bool fromExterior, bool fromInsideChamber = false);

	/// <summary>Aborts an active cycle safely back to interior.</summary>
	void TriggerSafeCancel();

	/// <summary>Aborts an active cycle and immediately opens the destination door.</summary>
	void TriggerEmergencyOverride();
}

/// <summary>
/// Resolves the active <see cref="IDiegeticAirlockController"/> controlling a given <see cref="Door"/>,
/// checking headless logic airlock controllers first and falling back to vanilla <see cref="Door.AirlockController"/>.
/// </summary>
internal static class DiegeticAirlockLookup {
	private static readonly ConcurrentDictionary<long, IDiegeticAirlockController> LogicControllersByDoorId = new();

	/// <summary>Registers a headless logic airlock controller as owner of <paramref name="doorId"/>.</summary>
	public static void RegisterDoorController(long doorId, IDiegeticAirlockController controller) {
		if (doorId <= 0 || controller == null) {
			return;
		}
		LogicControllersByDoorId[doorId] = controller;
	}

	/// <summary>Unregisters a headless logic airlock controller from <paramref name="doorId"/> if it matches.</summary>
	public static void UnregisterDoorController(long doorId, IDiegeticAirlockController controller) {
		if (doorId <= 0) {
			return;
		}
		if (LogicControllersByDoorId.TryGetValue(doorId, out IDiegeticAirlockController existing)
			&& ReferenceEquals(existing, controller)) {
			LogicControllersByDoorId.TryRemove(doorId, out _);
		}
	}

	/// <summary>Removes any registered logic controller mapping for <paramref name="doorId"/>.</summary>
	public static void RemoveDoor(long doorId) {
		if (doorId > 0) {
			LogicControllersByDoorId.TryRemove(doorId, out _);
		}
	}

	/// <summary>Resets <paramref name="door"/> back to a normal standalone door.</summary>
	public static void ReleaseDoorToStandalone(Door door) => ReleaseDoorToStandalone(door, oldBoard: null);

	/// <summary>
	/// Resets <paramref name="door"/> back to a normal standalone door when its governing airlock
	/// controller is destroyed, removed from a console, or unlinked.
	/// </summary>
	public static void ReleaseDoorToStandalone(Door door, AirlockControlBase oldBoard) {
		if (!ThingLifetime.IsAlive(door)) {
			return;
		}
		if (oldBoard != null && !ReferenceEquals(door.AirlockController, oldBoard)) {
			return;
		}
		door.AirlockController = null;
		if (Assets.Scripts.GameManager.RunSimulation) {
			if (door.IsLocked) {
				global::OnServer.Interact(door.InteractLock, 0);
			}
			if (!door.OnOff) {
				global::OnServer.Interact(door.InteractOnOff, 1);
			}
		}
		DoorScreenManager.NotifyDirty(door.ReferenceId);
	}

	/// <summary>Releases both linked doors of an authoritative master <see cref="AirlockControlBase"/> back to standalone operation.</summary>
	public static void ReleaseBoardDoors(AirlockControlBase board) {
		if (board == null || board.MasterMotherboard != null) {
			return;
		}
		ReleaseDoorToStandalone(board.InteriorAirlock, board);
		ReleaseDoorToStandalone(board.ExteriorAirlock, board);
	}

	/// <summary>Clears all door-to-controller mappings on world teardown.</summary>
	public static void Clear() {
		LogicControllersByDoorId.Clear();
	}

	/// <summary>
	/// Resolves the <see cref="IDiegeticAirlockController"/> currently governing <paramref name="door"/>,
	/// or <c>null</c> if <paramref name="door"/> is a standalone door.
	/// </summary>
	public static IDiegeticAirlockController Resolve(Door door, out bool isExteriorDoor) {
		isExteriorDoor = false;
		if (!ThingLifetime.IsAlive(door)) {
			return null;
		}

		if (LogicControllersByDoorId.TryGetValue(door.ReferenceId, out IDiegeticAirlockController logicCtrl)) {
			if (!ThingLifetime.IsAlive(logicCtrl.ControllerThing)) {
				LogicControllersByDoorId.TryRemove(door.ReferenceId, out _);
			} else if (ReferenceEquals(logicCtrl.ExteriorDoor, door) || ReferenceEquals(logicCtrl.InteriorDoor, door)) {
				isExteriorDoor = ReferenceEquals(logicCtrl.ExteriorDoor, door);
				return logicCtrl;
			}
		}

		return ResolveBoardController(door, out isExteriorDoor);
	}

	private static IDiegeticAirlockController ResolveBoardController(Door door, out bool isExteriorDoor) {
		isExteriorDoor = false;
		AirlockControlBase board = door.AirlockController;
		if (!ThingLifetime.IsAlive(board)) {
			return null;
		}

		AirlockControlBase master = board.MasterMotherboard is AirlockControlBase m && ThingLifetime.IsAlive(m)
			? m
			: board;
		if (master.ParentComputer is not Thing host || !ThingLifetime.IsAlive(host)) {
			return null;
		}
		bool isExt = ReferenceEquals(master.ExteriorAirlock, door);
		if (!isExt && !ReferenceEquals(master.InteriorAirlock, door)) {
			return null;
		}
		isExteriorDoor = isExt;
		return new BoardAirlockControllerAdapter(master);
	}
}

/// <summary>
/// Wraps a vanilla <see cref="AirlockControlBase"/> (<see cref="AirlockControl"/> or <see cref="AdvancedAirlockControl"/>)
/// behind <see cref="IDiegeticAirlockController"/>.
/// </summary>
internal sealed class BoardAirlockControllerAdapter : IDiegeticAirlockController {
	private readonly AirlockControlBase _board;

	/// <summary>Creates an adapter around the authoritative master <see cref="AirlockControlBase"/>.</summary>
	public BoardAirlockControllerAdapter(AirlockControlBase masterBoard) {
		_board = masterBoard;
	}

	/// <inheritdoc />
	public long ControllerId => _board != null ? _board.ReferenceId : 0;

	/// <inheritdoc />
	public Thing ControllerThing => _board;

	/// <inheritdoc />
	public Door InteriorDoor => _board?.InteriorAirlock;

	/// <inheritdoc />
	public Door ExteriorDoor => _board?.ExteriorAirlock;

	/// <inheritdoc />
	public bool IsControllerPowered =>
		_board?.ParentComputer is Device host && host.Powered && host.OnOff;

	/// <inheritdoc />
	public bool IsOperable => _board != null && _board.IsOperable;

	/// <inheritdoc />
	public bool IsInTransit => DescribeState().IsTransit;

	/// <inheritdoc />
	public bool CanStartCycle => DescribeState().CanStart;

	/// <inheritdoc />
	public string StateCaption => DescribeState().StateCaption;

	/// <inheritdoc />
	public string CycleActionLabel => DescribeState().ButtonLabel;

	/// <inheritdoc />
	public ScreenVariant CycleActionVariant => DescribeState().Variant;

	/// <inheritdoc />
	public AirlockChamberSnapshot SampleChamber() {
		if (_board == null) {
			return new AirlockChamberSnapshot(false, "-", 0f, ScreenVariant.Neutral, "-", null);
		}
		var state = DescribeState();
		return AirlockSensorSampler.Sample(_board, state.IsTransit, state.StateCaption);
	}

	/// <inheritdoc />
	public void TriggerCycle(bool fromExterior, bool fromInsideChamber = false) {
		if (_board == null) {
			return;
		}
		AirlockBoardLayoutHelper.ExecuteCycleAction(_board, isTransit: false);
		ConsoleBoardHost.NotifyDirty(_board);
	}

	/// <inheritdoc />
	public void TriggerSafeCancel() {
		if (_board == null) {
			return;
		}
		AirlockBoardLayoutHelper.ExecuteCycleAction(_board, isTransit: true);
		ConsoleBoardHost.NotifyDirty(_board);
	}

	/// <inheritdoc />
	public void TriggerEmergencyOverride() {
		if (_board == null) {
			return;
		}
		AirlockBoardLayoutHelper.ExecuteEmergencyOverride(_board);
		ConsoleBoardHost.NotifyDirty(_board);
	}

	/// <summary>Maps the underlying board's operational state to door display button labels and captions.</summary>
	private (string ButtonLabel, ScreenVariant Variant, bool CanStart, bool IsTransit, string StateCaption) DescribeState() {
		if (_board == null || !_board.IsOperable) {
			return ("NOT\nSET UP", ScreenVariant.Neutral, false, false, "NOT SET UP");
		}
		if (_board is AdvancedAirlockControl adv) {
			return DescribeAdvanced(adv.AirlockControlState);
		}
		if (_board is AirlockControl std) {
			return DescribeStandard(std.AirlockControlState);
		}
		return ("CYCLE", ScreenVariant.Light, _board.CanToggle, false, "READY");
	}

	/// <summary>Maps a standard <see cref="AirlockControlState"/> to door display button labels and captions.</summary>
	private static (string, ScreenVariant, bool, bool, string) DescribeStandard(AirlockControlState state) {
		return state switch {
			AirlockControlState.Pressurized => ("CYCLE TO\nEXTERIOR", ScreenVariant.Light, true, false, "INTERIOR"),
			AirlockControlState.Depressurized => ("CYCLE TO\nINTERIOR", ScreenVariant.Light, true, false, "EXTERIOR"),
			AirlockControlState.Depressurizing => ("CANCEL", ScreenVariant.Warning, false, true, "DEPRESSURISING"),
			AirlockControlState.Pressurizing => ("CANCEL", ScreenVariant.Warning, false, true, "PRESSURISING"),
			_ => ("NOT\nSET UP", ScreenVariant.Neutral, false, false, "DISABLED")
		};
	}

	/// <summary>Maps an <see cref="AdvancedAirlockState"/> to door display button labels and captions.</summary>
	private static (string, ScreenVariant, bool, bool, string) DescribeAdvanced(AdvancedAirlockState state) {
		return state switch {
			AdvancedAirlockState.PressurizedInternal => ("CYCLE TO\nEXTERIOR", ScreenVariant.Light, true, false, "INTERIOR"),
			AdvancedAirlockState.PressurizedExternal => ("CYCLE TO\nINTERIOR", ScreenVariant.Light, true, false, "EXTERIOR"),
			AdvancedAirlockState.DepressurizingInternal or AdvancedAirlockState.DepressurizingExternal =>
				("CANCEL", ScreenVariant.Warning, false, true, "DEPRESSURISING"),
			AdvancedAirlockState.PressurizingInternal or AdvancedAirlockState.PressurizingExternal =>
				("CANCEL", ScreenVariant.Warning, false, true, "PRESSURISING"),
			_ => ("NOT\nSET UP", ScreenVariant.Neutral, false, false, "DISABLED")
		};
	}
}
