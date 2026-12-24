// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Cysharp.Threading.Tasks;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Doors;
using DelightfulDiegetics.Networking;
using DelightfulDiegetics.Networking.Messages;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Thread-safe registry of in-flight cycle <see cref="CancellationTokenSource"/> instances keyed by controller ID.
/// </summary>
internal static class LogicAirlockCycleStore {
	private static readonly ConcurrentDictionary<long, CancellationTokenSource> ActiveCycles = new();

	/// <summary>Returns <c>true</c> while <paramref name="controllerId"/> has an active cycle token.</summary>
	public static bool Contains(long controllerId) => ActiveCycles.ContainsKey(controllerId);

	/// <summary>Cancels and disposes all active cycle tokens.</summary>
	public static void ClearAll() {
		foreach (long id in ActiveCycles.Keys) {
			Cancel(id);
		}
		ActiveCycles.Clear();
	}

	/// <summary>Cancels and disposes any active cycle token for <paramref name="controllerId"/>.</summary>
	public static void Cancel(long controllerId) {
		if (!ActiveCycles.TryRemove(controllerId, out CancellationTokenSource cts) || cts == null) {
			return;
		}
		try {
			cts.Cancel();
			cts.Dispose();
		} catch {
			// Ignore already-disposed CTS.
		}
	}

	/// <summary>Atomically removes and disposes <paramref name="cts"/> if it is still the registered token for <paramref name="controllerId"/>.</summary>
	public static void Complete(long controllerId, CancellationTokenSource cts) {
		if (cts == null) {
			return;
		}
		var pair = new KeyValuePair<long, CancellationTokenSource>(controllerId, cts);
		if (((ICollection<KeyValuePair<long, CancellationTokenSource>>)ActiveCycles).Remove(pair)) {
			try {
				cts.Dispose();
			} catch {
				// Ignore already-disposed CTS.
			}
		}
	}

	/// <summary>Cancels any prior token for <paramref name="controllerId"/> and registers a fresh one.</summary>
	public static CancellationTokenSource Replace(long controllerId) {
		Cancel(controllerId);
		CancellationTokenSource cts = new();
		ActiveCycles[controllerId] = cts;
		return cts;
	}
}

/// <summary>
/// Coordinates server-side cycle execution, cancellation tokens, door/vent interactions,
/// and network broadcasts for <see cref="LogicAirlockControllerBase"/> instances.
/// </summary>
internal static class LogicAirlockCoordinator {
	/// <summary>Returns <c>true</c> when <paramref name="state"/> is an active transit phase.</summary>
	public static bool IsInTransit(LogicAirlockState state) => LogicAirlockPolicy.IsInTransit(state);

	/// <summary>Cancels and disposes all active logic airlock cycles on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		LogicAirlockLinkHelper.ClearPendingInits();
		LogicAirlockCycleStore.ClearAll();
	}

	/// <summary>Executes <paramref name="command"/> locally on the host or forwards it to the server on multiplayer clients.</summary>
	public static void DispatchCommand(
		LogicAirlockControllerBase ctrl,
		LogicAirlockCommand command,
		bool fromExterior = false,
		bool fromInsideChamber = false
	) {
		if (GameManager.RunSimulation) {
			ExecuteServerCommand(ctrl, command);
		} else {
			DiegeticsNetwork.SendLogicAirlockCommand(ctrl.ReferenceId, command, fromExterior, fromInsideChamber);
		}
	}

	/// <summary>Dispatches a validated cycle, safe cancel, or emergency override command on the server.</summary>
	public static void ExecuteServerCommand(LogicAirlockControllerBase ctrl, LogicAirlockCommand command) {
		if (!GameManager.RunSimulation || !ThingLifetime.IsAlive(ctrl)) {
			return;
		}
		switch (command) {
			case LogicAirlockCommand.Cycle:
				StartCycle(ctrl);
				break;
			case LogicAirlockCommand.SafeCancel:
				HandleSafeCancel(ctrl);
				break;
			case LogicAirlockCommand.EmergencyOverride:
				HandleEmergencyOverride(ctrl);
				break;
		}
	}

	/// <summary>Updates the controller state on the server, broadcasts it to multiplayer clients, and refreshes door screens.</summary>
	public static void SetStateServer(LogicAirlockControllerBase ctrl, LogicAirlockState state) {
		ctrl.ApplyStateLocal(state);
		if (NetworkManager.IsServer) {
			DiegeticsNetwork.BroadcastLogicAirlockState(ctrl.ReferenceId, state);
		}
		NotifyDoorDisplays(ctrl);
	}

	/// <summary>Stops vents, turns off warnings, closes the opposite door, opens the destination door, and records end state.</summary>
	public static void FinishOpenDoorServer(LogicAirlockControllerBase ctrl, bool openInterior, LogicAirlockState endState) {
		StopAllVents(ctrl);
		SetWarningsServer(ctrl, false);
		Door target = openInterior ? ctrl.InteriorDoor : ctrl.ExteriorDoor;
		Door other = openInterior ? ctrl.ExteriorDoor : ctrl.InteriorDoor;
		if (ThingLifetime.IsAlive(other)) {
			OnServer.Interact(other.InteractOpen, 0);
		}
		if (ThingLifetime.IsAlive(target)) {
			OnServer.Interact(target.InteractOpen, 1);
		}
		SetStateServer(ctrl, endState);
	}

	/// <summary>Turns linked warning lights and speakers on or off on the server.</summary>
	public static void SetWarningsServer(LogicAirlockControllerBase ctrl, bool active) {
		if (ThingLifetime.IsAlive(ctrl.WarningLight)) {
			OnServer.Interact(ctrl.WarningLight.InteractOnOff, active ? 1 : 0);
		}
		if (ThingLifetime.IsAlive(ctrl.WarningSpeaker)) {
			OnServer.Interact(ctrl.WarningSpeaker.InteractOnOff, active ? 1 : 0);
		}
	}

	/// <summary>Marks both linked doors dirty so their WorldSpace displays refresh on the next update.</summary>
	public static void NotifyDoorDisplays(LogicAirlockControllerBase ctrl) {
		if (ctrl.InteriorDoor != null) {
			DoorScreenManager.NotifyDirty(ctrl.InteriorDoor.ReferenceId);
		}
		if (ctrl.ExteriorDoor != null) {
			DoorScreenManager.NotifyDirty(ctrl.ExteriorDoor.ReferenceId);
		}
	}

	/// <summary>Cancels and disposes any in-flight cycle task for <paramref name="controllerId"/>.</summary>
	public static void CancelActiveCycle(long controllerId) => LogicAirlockCycleStore.Cancel(controllerId);

	/// <summary>
	/// Atomically removes and disposes <paramref name="cts"/> when a cycle task
	/// finishes naturally, leaving newer replacement cycle tokens untouched.
	/// </summary>
	public static void CompleteCycle(long controllerId, CancellationTokenSource cts) =>
		LogicAirlockCycleStore.Complete(controllerId, cts);

	/// <summary>Locks <paramref name="door"/> on the server so manual door controls yield to the airlock controller.</summary>
	public static void LockDoor(Door door) {
		if (GameManager.RunSimulation && ThingLifetime.IsAlive(door) && !door.IsLocked) {
			OnServer.Interact(door.InteractLock, 1);
		}
	}

	/// <summary>Updates a door slot on <paramref name="ctrl"/>, refreshing <see cref="DiegeticAirlockLookup"/> and both old and new door displays.</summary>
	public static void RebindDoor(LogicAirlockControllerBase ctrl, ref Door field, Door next) {
		if (ReferenceEquals(field, next)) {
			return;
		}
		Door previous = field;
		field = next;

		if (previous != null) {
			bool stillBound = ReferenceEquals(ctrl.InteriorDoor, previous) || ReferenceEquals(ctrl.ExteriorDoor, previous);
			if (!stillBound) {
				DiegeticAirlockLookup.UnregisterDoorController(previous.ReferenceId, ctrl);
				DiegeticAirlockLookup.ReleaseDoorToStandalone(previous);
			} else {
				DoorScreenManager.NotifyDirty(previous.ReferenceId);
			}
		}

		if (ThingLifetime.IsAlive(field)) {
			DiegeticAirlockLookup.RegisterDoorController(field.ReferenceId, ctrl);
			LockDoor(field);
			DoorScreenManager.NotifyDirty(field.ReferenceId);
		}
	}

	/// <summary>Removes both linked doors from <see cref="DiegeticAirlockLookup"/> and resets them to standalone operation.</summary>
	public static void UnbindDoors(LogicAirlockControllerBase ctrl) {
		if (ctrl.InteriorDoor != null) {
			DiegeticAirlockLookup.UnregisterDoorController(ctrl.InteriorDoor.ReferenceId, ctrl);
			DiegeticAirlockLookup.ReleaseDoorToStandalone(ctrl.InteriorDoor);
		}
		if (ctrl.ExteriorDoor != null) {
			DiegeticAirlockLookup.UnregisterDoorController(ctrl.ExteriorDoor.ReferenceId, ctrl);
			DiegeticAirlockLookup.ReleaseDoorToStandalone(ctrl.ExteriorDoor);
		}
	}

	/// <summary>Returns <c>true</c> when <paramref name="ctrl"/> is switched on, powered, and has all required devices linked.</summary>
	public static bool IsOperable(LogicAirlockControllerBase ctrl) =>
		ctrl.OnOff && ctrl.Powered && AreDoorsValid(ctrl) && AreVentsValid(ctrl);

	/// <summary>Cleans up any active cycle, vents, warnings, and door bindings when a controller is deregistered.</summary>
	public static void OnControllerDeregistered(LogicAirlockControllerBase ctrl) {
		if (ctrl == null) {
			return;
		}
		bool wasInTransit = ctrl.IsInTransit;
		CancelActiveCycle(ctrl.ReferenceId);
		if (wasInTransit && GameManager.RunSimulation) {
			StopAllVents(ctrl);
			SetWarningsServer(ctrl, false);
		}
		UnbindDoors(ctrl);
	}

	/// <summary>
	/// Synchronises the controller's vanilla flashing error LED (<see cref="Assets.Scripts.Objects.Electrical.LogicUnitBase.Error"/>)
	/// and operational state on the Unity main thread.
	/// </summary>
	public static void SyncOperationalStateOnMainThread(LogicAirlockControllerBase ctrl) {
		if (!GameManager.RunSimulation || !LogicAirlockLinkHelper.IsWorldRunning || !ThingLifetime.IsAlive(ctrl)) {
			return;
		}

		bool poweredAndOn = ctrl.OnOff && ctrl.Powered;
		bool operable = ctrl.IsOperable;
		int desiredError = poweredAndOn && !operable ? 1 : 0;
		if (ctrl.Error != desiredError) {
			OnServer.Interact(ctrl.InteractError, desiredError);
		}

		if (operable) {
			SyncOperableController(ctrl);
		} else {
			ResetInoperableController(ctrl);
		}
	}

	/// <summary>Infers the settled idle state from current interior/exterior door open states.</summary>
	internal static LogicAirlockState ResolveInitialStateFromDoors(bool interiorOpen, bool exteriorOpen) =>
		LogicAirlockPolicy.ResolveInitialStateFromDoors(interiorOpen, exteriorOpen);

	private static void SyncOperableController(LogicAirlockControllerBase ctrl) {
		LockDoor(ctrl.InteriorDoor);
		LockDoor(ctrl.ExteriorDoor);
		bool stuckInTransit = ctrl.IsInTransit && !LogicAirlockCycleStore.Contains(ctrl.ReferenceId);
		if (ctrl.AirlockState != LogicAirlockState.Disabled && !stuckInTransit) {
			return;
		}
		if (stuckInTransit) {
			StopAllVents(ctrl);
			SetWarningsServer(ctrl, false);
		}
		bool intOpen = ThingLifetime.IsAlive(ctrl.InteriorDoor) && ctrl.InteriorDoor.IsOpen;
		bool extOpen = ThingLifetime.IsAlive(ctrl.ExteriorDoor) && ctrl.ExteriorDoor.IsOpen;
		SetStateServer(ctrl, ResolveInitialStateFromDoors(intOpen, extOpen));
	}

	private static void ResetInoperableController(LogicAirlockControllerBase ctrl) {
		if (ctrl.AirlockState == LogicAirlockState.Disabled) {
			return;
		}
		if (ctrl.IsInTransit) {
			CancelActiveCycle(ctrl.ReferenceId);
			StopAllVents(ctrl);
			SetWarningsServer(ctrl, false);
		}
		SetStateServer(ctrl, LogicAirlockState.Disabled);
	}

	/// <summary>Samples chamber telemetry and crew hazard status via the shared <see cref="AirlockSensorSampler"/>.</summary>
	public static AirlockChamberSnapshot SampleChamber(LogicAirlockControllerBase ctrl) =>
		AirlockSensorSampler.SampleSingleSensor(
			ctrl.ReferenceId,
			ctrl.ChamberSensor,
			ctrl.InteriorTargetPressureKpa,
			checkBreathability: ctrl.AirlockState == LogicAirlockState.PressurizedInterior,
			isTransit: ctrl.IsInTransit
		);

	/// <summary>Returns <c>true</c> when both interior and exterior doors are alive and distinct.</summary>
	private static bool AreDoorsValid(LogicAirlockControllerBase ctrl) =>
		ThingLifetime.IsAlive(ctrl.InteriorDoor)
		&& ThingLifetime.IsAlive(ctrl.ExteriorDoor)
		&& ctrl.InteriorDoor != ctrl.ExteriorDoor;

	/// <summary>Returns <c>true</c> when the chamber sensor and required active vent(s) are alive and distinct.</summary>
	private static bool AreVentsValid(LogicAirlockControllerBase ctrl) {
		if (!ThingLifetime.IsAlive(ctrl.ChamberSensor) || ctrl.PrimaryVent is not Device d1 || !ThingLifetime.IsAlive(d1)) {
			return false;
		}
		if (!ctrl.IsAdvancedVariant) {
			return true;
		}
		return ctrl.SecondaryVent is Device d2 && ThingLifetime.IsAlive(d2) && !ReferenceEquals(d1, d2);
	}

	/// <summary>Starts a new airlock cycle towards the opposite side.</summary>
	private static void StartCycle(LogicAirlockControllerBase ctrl) {
		if (!ctrl.CanStartCycle) {
			return;
		}
		bool goingExterior = ctrl.AirlockState != LogicAirlockState.PressurizedExterior;
		CancellationTokenSource cts = ReplaceCycleCts(ctrl.ReferenceId);
		LogicAirlockRuntime.RunCycleAsync(
			ctrl, goingExterior, ctrl.IsAdvancedVariant, ctrl.InteriorTargetPressureKpa, ctrl.ExteriorTargetPressureKpa, cts
		).Forget();
	}

	/// <summary>
	/// Aborts an active cycle safely without cross-contaminating interior and exterior gases,
	/// delegating state-transition rules to <see cref="LogicAirlockPolicy.ResolveSafeCancel"/>.
	/// </summary>
	private static void HandleSafeCancel(LogicAirlockControllerBase ctrl) {
		bool interiorOpen = ThingLifetime.IsAlive(ctrl.InteriorDoor) && ctrl.InteriorDoor.IsOpen;
		bool exteriorOpen = ThingLifetime.IsAlive(ctrl.ExteriorDoor) && ctrl.ExteriorDoor.IsOpen;
		AirlockSafeCancelAction action = LogicAirlockPolicy.ResolveSafeCancel(
			ctrl.AirlockState,
			ctrl.IsOperable,
			ctrl.IsAdvancedVariant,
			interiorOpen,
			exteriorOpen
		);

		switch (action) {
			case AirlockSafeCancelAction.Ignore:
				return;

			case AirlockSafeCancelAction.DisableWithoutOpening:
				CancelActiveCycle(ctrl.ReferenceId);
				StopAllVents(ctrl);
				SetWarningsServer(ctrl, false);
				SetStateServer(ctrl, LogicAirlockState.Disabled);
				return;

			case AirlockSafeCancelAction.OpenInteriorImmediately:
				CancelActiveCycle(ctrl.ReferenceId);
				StopAllVents(ctrl);
				FinishOpenDoorServer(ctrl, openInterior: true, LogicAirlockState.PressurizedInterior);
				return;

			case AirlockSafeCancelAction.RepressurizeToInterior:
			case AirlockSafeCancelAction.EvacuateExternalThenRepressurizeToInterior:
				CancelActiveCycle(ctrl.ReferenceId);
				StopAllVents(ctrl);
				bool evacuateExternalFirst = action == AirlockSafeCancelAction.EvacuateExternalThenRepressurizeToInterior;
				CancellationTokenSource cts = ReplaceCycleCts(ctrl.ReferenceId);
				LogicAirlockRuntime.RunSafeCancelToInteriorAsync(
					ctrl, ctrl.InteriorTargetPressureKpa, evacuateExternalFirst, cts
				).Forget();
				return;
		}
	}

	/// <summary>Immediately aborts an active cycle and opens the destination door.</summary>
	private static void HandleEmergencyOverride(LogicAirlockControllerBase ctrl) {
		if (!ctrl.IsInTransit) {
			return;
		}
		bool openExterior = ctrl.AirlockState is LogicAirlockState.DepressurizingToExterior or LogicAirlockState.PressurizingToExterior;
		CancelActiveCycle(ctrl.ReferenceId);
		StopAllVents(ctrl);
		FinishOpenDoorServer(
			ctrl,
			openInterior: !openExterior,
			openExterior ? LogicAirlockState.PressurizedExterior : LogicAirlockState.PressurizedInterior
		);
	}

	/// <summary>Cancels any existing cycle token for <paramref name="controllerId"/> and registers a fresh one.</summary>
	private static CancellationTokenSource ReplaceCycleCts(long controllerId) =>
		LogicAirlockCycleStore.Replace(controllerId);

	/// <summary>Switches off both linked vents on the server if alive and resets their pressure targets to safe defaults.</summary>
	public static void StopAllVents(LogicAirlockControllerBase ctrl) => LogicAirlockRuntime.StopAllVents(ctrl);
}
