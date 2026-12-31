// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Threading;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Cysharp.Threading.Tasks;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Cancellable UniTask cycle runner for headless <see cref="LogicAirlockControllerBase"/> units.
/// </summary>
internal static class LogicAirlockRuntime {
	private static readonly PressurekPa DefaultDepressurizeInternalMax = new(50662.5);
	private const float VacuumThresholdKpa = 0.05f;
	private const int WarningDelayMs = 2000;
	private const int DoorDelayMs = 200;
	private const int PollDelayMs = 100;

	/// <summary>Switches off both linked vents on the server if alive and resets their pressure targets to safe defaults.</summary>
	public static void StopAllVents(LogicAirlockControllerBase ctrl) {
		StopAndResetVent(ctrl.PrimaryVent);
		StopAndResetVent(ctrl.SecondaryVent);
	}

	private static void StopAndResetVent(IPoweredVent vent) {
		if (vent is Device dev && ThingLifetime.IsAlive(dev)) {
			vent.ExternalPressure = Chemistry.OneAtmosphere;
			vent.InternalPressure = PressurekPa.Zero;
			OnServer.Interact(vent.InteractOnOff, 0);
		}
	}

	/// <summary>Runs a full depressurise and optional destination pressurise cycle on <paramref name="ctrl"/>.</summary>
	public static async UniTask RunCycleAsync(
		LogicAirlockControllerBase ctrl,
		bool goingExterior,
		bool isAdvanced,
		double targetInteriorKpa,
		double targetExteriorKpa,
		CancellationTokenSource cts
	) {
		CancellationToken token = cts.Token;
		long controllerId = ctrl.ReferenceId;
		try {
			ctrl.SetStateServer(goingExterior ? LogicAirlockState.DepressurizingToExterior : LogicAirlockState.DepressurizingToInterior);
			await CloseDoorsAndWarnAsync(ctrl, token);
			if (AbortIfCancelledOrInoperable(ctrl, token)) {
				return;
			}

			IPoweredVent evVent = !goingExterior && isAdvanced ? ctrl.SecondaryVent : ctrl.PrimaryVent;
			await DepressurizeChamberAsync(ctrl, evVent, token);
			if (AbortIfCancelledOrInoperable(ctrl, token)) {
				return;
			}

			await PressurizeDestinationIfNeededAsync(ctrl, goingExterior, isAdvanced, targetInteriorKpa, targetExteriorKpa, token);
			if (AbortIfCancelledOrInoperable(ctrl, token)) {
				return;
			}

			LogicAirlockState endState = goingExterior ? LogicAirlockState.PressurizedExterior : LogicAirlockState.PressurizedInterior;
			ctrl.FinishOpenDoorServer(openInterior: !goingExterior, endState);
		} catch (OperationCanceledException) {
			// Expected on cancel or teardown.
		} finally {
			LogicAirlockCoordinator.CompleteCycle(controllerId, cts);
		}
	}

	/// <summary>
	/// Returns the chamber safely to interior pressure during a safe cancel, ensuring both doors are
	/// closed first and optionally evacuating external gas through the secondary vent on advanced airlocks.
	/// </summary>
	public static async UniTask RunSafeCancelToInteriorAsync(
		LogicAirlockControllerBase ctrl,
		double targetInteriorKpa,
		bool evacuateExternalFirst,
		CancellationTokenSource cts
	) {
		CancellationToken token = cts.Token;
		long controllerId = ctrl.ReferenceId;
		try {
			if (evacuateExternalFirst) {
				ctrl.SetStateServer(LogicAirlockState.DepressurizingToInterior);
			}
			await EnsureDoorsClosedAsync(ctrl, token);
			if (AbortIfCancelledOrInoperable(ctrl, token)) {
				return;
			}
			if (evacuateExternalFirst) {
				await DepressurizeChamberAsync(ctrl, ctrl.SecondaryVent, token);
				if (AbortIfCancelledOrInoperable(ctrl, token)) {
					return;
				}
			}
			if (targetInteriorKpa > VacuumThresholdKpa) {
				ctrl.SetStateServer(LogicAirlockState.PressurizingToInterior);
				await PressurizeChamberAsync(ctrl, ctrl.PrimaryVent, targetInteriorKpa, token);
				if (AbortIfCancelledOrInoperable(ctrl, token)) {
					return;
				}
			}
			ctrl.FinishOpenDoorServer(openInterior: true, LogicAirlockState.PressurizedInterior);
		} catch (OperationCanceledException) {
			// Expected on cancel or teardown.
		} finally {
			LogicAirlockCoordinator.CompleteCycle(controllerId, cts);
		}
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="token"/> was cancelled or <paramref name="ctrl"/> lost power/links mid-cycle,
	/// resetting the controller to <see cref="LogicAirlockState.Disabled"/> without opening doors when inoperable.
	/// </summary>
	private static bool AbortIfCancelledOrInoperable(LogicAirlockControllerBase ctrl, CancellationToken token) {
		if (token.IsCancellationRequested) {
			return true;
		}
		if (ctrl.IsOperable) {
			return false;
		}
		ctrl.StopAllVentsServer();
		ctrl.SetWarningsServer(false);
		ctrl.SetStateServer(LogicAirlockState.Disabled);
		return true;
	}

	/// <summary>Pressurises the chamber to the destination target pressure when required by the mode.</summary>
	private static async UniTask PressurizeDestinationIfNeededAsync(
		LogicAirlockControllerBase ctrl,
		bool goingExterior,
		bool isAdvanced,
		double targetInteriorKpa,
		double targetExteriorKpa,
		CancellationToken token
	) {
		double targetKpa = goingExterior ? targetExteriorKpa : targetInteriorKpa;
		IPoweredVent fillVent;
		if (!goingExterior) {
			fillVent = ctrl.PrimaryVent;
		} else {
			fillVent = isAdvanced ? ctrl.SecondaryVent : null;
		}
		if (fillVent == null || targetKpa <= VacuumThresholdKpa) {
			return;
		}
		ctrl.SetStateServer(goingExterior ? LogicAirlockState.PressurizingToExterior : LogicAirlockState.PressurizingToInterior);
		await PressurizeChamberAsync(ctrl, fillVent, targetKpa, token);
	}

	/// <summary>Closes either door if still open or animating without replaying warning delays.</summary>
	private static async UniTask EnsureDoorsClosedAsync(LogicAirlockControllerBase ctrl, CancellationToken token) {
		bool interiorNeedsClose = ThingLifetime.IsAlive(ctrl.InteriorDoor) && (ctrl.InteriorDoor.IsOpen || ctrl.InteriorDoor.IsDeviceActive);
		bool exteriorNeedsClose = ThingLifetime.IsAlive(ctrl.ExteriorDoor) && (ctrl.ExteriorDoor.IsOpen || ctrl.ExteriorDoor.IsDeviceActive);
		if (!interiorNeedsClose && !exteriorNeedsClose) {
			return;
		}
		CloseDoor(ctrl.InteriorDoor);
		CloseDoor(ctrl.ExteriorDoor);
		await UniTask.Delay(DoorDelayMs, ignoreTimeScale: false, PlayerLoopTiming.Update, token);
		while (!token.IsCancellationRequested && IsEitherDoorMoving(ctrl)) {
			await UniTask.NextFrame(token);
		}
	}

	/// <summary>Activates optional warning lights/speakers, closes both airlock doors, and waits until they finish closing.</summary>
	private static async UniTask CloseDoorsAndWarnAsync(LogicAirlockControllerBase ctrl, CancellationToken token) {
		if (ThingLifetime.IsAlive(ctrl.WarningLight) || ThingLifetime.IsAlive(ctrl.WarningSpeaker)) {
			ctrl.SetWarningsServer(true);
			await UniTask.Delay(WarningDelayMs, ignoreTimeScale: false, PlayerLoopTiming.Update, token);
		}
		if (token.IsCancellationRequested) {
			return;
		}
		CloseDoor(ctrl.InteriorDoor);
		CloseDoor(ctrl.ExteriorDoor);
		await UniTask.Delay(DoorDelayMs, ignoreTimeScale: false, PlayerLoopTiming.Update, token);
		while (!token.IsCancellationRequested && IsEitherDoorMoving(ctrl)) {
			await UniTask.NextFrame(token);
		}
	}

	/// <summary>Returns <c>true</c> while either linked airlock door is still animating.</summary>
	private static bool IsEitherDoorMoving(LogicAirlockControllerBase ctrl) =>
		(ThingLifetime.IsAlive(ctrl.InteriorDoor) && ctrl.InteriorDoor.IsDeviceActive)
		|| (ThingLifetime.IsAlive(ctrl.ExteriorDoor) && ctrl.ExteriorDoor.IsDeviceActive);

	/// <summary>Opens or closes <paramref name="door"/> on the server if it is still alive.</summary>
	internal static void SetDoorOpen(Door door, bool open) => DoorControlHelper.SetOpen(door, open);

	/// <summary>Locks <paramref name="door"/> on the server so manual door controls yield to the airlock controller.</summary>
	internal static void LockDoor(Door door) => DoorControlHelper.SetLocked(door, locked: true);

	/// <summary>Closes <paramref name="door"/> on the server if it is still alive.</summary>
	private static void CloseDoor(Door door) => DoorControlHelper.SetOpen(door, open: false);

	/// <summary>Runs <paramref name="vent"/> inward until the chamber reaches vacuum or the cycle is interrupted.</summary>
	private static async UniTask DepressurizeChamberAsync(LogicAirlockControllerBase ctrl, IPoweredVent vent, CancellationToken token) {
		if (vent == null) {
			return;
		}
		vent.ExternalPressure = PressurekPa.Zero;
		vent.InternalPressure = DefaultDepressurizeInternalMax;
		OnServer.Interact(vent.InteractMode, 1);
		OnServer.Interact(vent.InteractOnOff, 1);
		while (!token.IsCancellationRequested && ctrl.IsOperable && ctrl.ChamberSensor.AirPressure.ToDouble() > VacuumThresholdKpa) {
			await UniTask.Delay(PollDelayMs, ignoreTimeScale: false, PlayerLoopTiming.Update, token);
		}
		if (vent is Device vd && ThingLifetime.IsAlive(vd)) {
			vent.ExternalPressure = Chemistry.OneAtmosphere;
			vent.InternalPressure = PressurekPa.Zero;
			OnServer.Interact(vent.InteractOnOff, 0);
		}
	}

	/// <summary>Runs <paramref name="vent"/> outward until the chamber reaches <paramref name="targetKpa"/> or the cycle is interrupted.</summary>
	private static async UniTask PressurizeChamberAsync(
		LogicAirlockControllerBase ctrl,
		IPoweredVent vent,
		double targetKpa,
		CancellationToken token
	) {
		if (vent == null) {
			return;
		}
		vent.ExternalPressure = new PressurekPa(targetKpa);
		vent.InternalPressure = PressurekPa.Zero;
		OnServer.Interact(vent.InteractMode, 0);
		OnServer.Interact(vent.InteractOnOff, 1);
		double threshold = targetKpa * 0.985;
		while (!token.IsCancellationRequested && ctrl.IsOperable && ctrl.ChamberSensor.AirPressure.ToDouble() < threshold) {
			await UniTask.Delay(PollDelayMs, ignoreTimeScale: false, PlayerLoopTiming.Update, token);
		}
		if (vent is Device vd && ThingLifetime.IsAlive(vd)) {
			OnServer.Interact(vent.InteractOnOff, 0);
		}
	}
}
