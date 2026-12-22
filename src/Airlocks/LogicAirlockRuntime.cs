// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Threading;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Cysharp.Threading.Tasks;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Cancellable UniTask cycle runner for headless <see cref="LogicAirlockControllerBase"/> units.
/// </summary>
internal static class LogicAirlockRuntime {
	private const float VacuumThresholdKpa = 0.05f;
	private const int WarningDelayMs = 2000;
	private const int DoorDelayMs = 200;
	private const int PollDelayMs = 100;

	/// <summary>Runs a full depressurise and optional destination pressurise cycle on <paramref name="ctrl"/>.</summary>
	public static async UniTask RunCycleAsync(
		LogicAirlockControllerBase ctrl,
		bool goingExterior,
		bool isAdvanced,
		double targetInteriorKpa,
		double targetExteriorKpa,
		CancellationToken token
	) {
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
		}
	}

	/// <summary>Repressurises the chamber back to the interior target pressure during a safe cancel.</summary>
	public static async UniTask RunRepressurizeToInteriorAsync(
		LogicAirlockControllerBase ctrl,
		double targetInteriorKpa,
		CancellationToken token
	) {
		try {
			ctrl.SetStateServer(LogicAirlockState.PressurizingToInterior);
			await PressurizeChamberAsync(ctrl, ctrl.PrimaryVent, targetInteriorKpa, token);
			if (AbortIfCancelledOrInoperable(ctrl, token)) {
				return;
			}
			ctrl.FinishOpenDoorServer(openInterior: true, LogicAirlockState.PressurizedInterior);
		} catch (OperationCanceledException) {
			// Expected on cancel or teardown.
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

	/// <summary>Closes <paramref name="door"/> on the server if it is still alive.</summary>
	private static void CloseDoor(Door door) {
		if (ThingLifetime.IsAlive(door)) {
			OnServer.Interact(door.InteractOpen, 0);
		}
	}

	/// <summary>Runs <paramref name="vent"/> inward until the chamber reaches vacuum or the cycle is interrupted.</summary>
	private static async UniTask DepressurizeChamberAsync(LogicAirlockControllerBase ctrl, IPoweredVent vent, CancellationToken token) {
		if (vent == null) {
			return;
		}
		OnServer.Interact(vent.InteractMode, 1);
		OnServer.Interact(vent.InteractOnOff, 1);
		while (!token.IsCancellationRequested && ctrl.IsOperable && ctrl.ChamberSensor.AirPressure.ToDouble() > VacuumThresholdKpa) {
			await UniTask.Delay(PollDelayMs, ignoreTimeScale: false, PlayerLoopTiming.Update, token);
		}
		if (vent is Device vd && ThingLifetime.IsAlive(vd)) {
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
