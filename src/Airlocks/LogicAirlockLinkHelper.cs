// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Tooltip formatting and screwdriver device-cycling facade for <see cref="LogicAirlockControllerBase"/>,
/// delegating cable-network cycling to <see cref="LogicScrewHelper"/>.
/// </summary>
internal static class LogicAirlockLinkHelper {
	private static readonly MainThreadFlushQueue<long> PendingInits = new();
	private static readonly MainThreadFlushQueue<long> PendingClientLinkResolves = new();

	/// <summary>Returns <c>true</c> once the world has finished loading and is actively running.</summary>
	public static bool IsWorldRunning => Assets.Scripts.GameManager.GameState == Assets.Scripts.GridSystem.GameState.Running;

	/// <summary>Enqueues <paramref name="controllerId"/> for main-thread sync when running on the simulation host.</summary>
	public static void EnqueueInitIfSimulation(long controllerId) {
		if (Assets.Scripts.GameManager.RunSimulation && controllerId > 0) {
			PendingInits.Enqueue(controllerId);
		}
	}

	/// <summary>
	/// Enqueues <paramref name="controllerId"/> to re-resolve its saved linked devices once a multiplayer
	/// join finishes spawning all world things (since <c>OnFinishedLoad</c> does not run on joining clients).
	/// </summary>
	public static void EnqueueClientLinkResolve(long controllerId) {
		if (controllerId > 0) {
			PendingClientLinkResolves.Enqueue(controllerId);
		}
	}

	/// <summary>Synchronises error LED and operational state when power or switch state changes on the host.</summary>
	public static void OnInteractableUpdated(LogicAirlockControllerBase ctrl, Interactable interactable) {
		if (!Assets.Scripts.GameManager.RunSimulation
			|| !IsWorldRunning
			|| interactable?.Action is not (InteractableType.OnOff or InteractableType.Powered)) {
			return;
		}
		if (Assets.Scripts.GameManager.IsMainThread) {
			LogicAirlockCoordinator.SyncOperationalStateOnMainThread(ctrl);
		} else if (!ReferenceEquals(ctrl, null)) {
			EnqueueInitIfSimulation(ctrl.ReferenceId);
		}
	}

	/// <summary>Drains queued logic airlock operational state syncs and client link resolutions on the Unity main thread.</summary>
	public static void FlushPendingInits() {
		if (!IsWorldRunning) {
			return;
		}
		PendingInits.FlushAll(id => {
			if (ThingLifetime.TryFindAlive(id, out LogicAirlockControllerBase ctrl)) {
				LogicAirlockCoordinator.SyncOperationalStateOnMainThread(ctrl);
			}
		});
		PendingClientLinkResolves.FlushAll(id => {
			if (ThingLifetime.TryFindAlive(id, out LogicAirlockControllerBase ctrl)) {
				ctrl.ResolveSavedLinksFromJoin();
			}
		});
	}

	/// <summary>Clears any queued initialisations and client link resolutions on world teardown or shutdown.</summary>
	public static void ClearPendingInits() {
		PendingInits.Clear();
		PendingClientLinkResolves.Clear();
	}
	/// <summary>Formats a screw-terminal contextual name showing either the linked device or <c>No Device</c>.</summary>
	public static string FormatSlotName(string slotLabel, Device device) =>
		ThingLifetime.IsAlive(device)
			? $"{slotLabel}: {device.DisplayName}"
			: $"{slotLabel}: <color=red>{InterfaceStrings.LogicNoDevice}</color>";

	/// <summary>Formats extended chamber status tooltip text for <paramref name="ctrl"/> when not hovering a cable pin.</summary>
	public static void ApplyExtendedTooltip(
		LogicAirlockControllerBase ctrl,
		UnityEngine.Collider hitCollider,
		PassiveTooltip tooltip
	) {
		if (!ctrl.IsStructureCompleted || IsConnectionCollider(ctrl, hitCollider)) {
			return;
		}
		var snap = ctrl.SampleChamber();
		string pressure = snap.HasSensors ? snap.FormattedPressure : "No Sensor";
		tooltip.Extended = $"State: <color=yellow>{ctrl.StateCaption}</color>\nChamber: <color=yellow>{pressure}</color>";
	}

	/// <summary>
	/// Processes a screwdriver interaction on a device-link screw via <see cref="LogicScrewHelper"/>,
	/// marking replicated links and door displays dirty on assignment.
	/// </summary>
	public static Thing.DelayedActionInstance HandleDeviceScrew<TDevice>(
		LogicAirlockControllerBase ctrl,
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		TDevice current,
		Action<TDevice> assign,
		bool allowClear,
		Func<TDevice, bool> filter
	) where TDevice : Device =>
		LogicScrewHelper.HandleDeviceScrew(
			ctrl,
			interactable,
			interaction,
			doAction,
			current,
			assign,
			allowClear,
			filter,
			onAssigned: () => {
				ctrl.MarkLinksDirty();
				LogicAirlockCoordinator.SyncOperationalStateOnMainThread(ctrl);
				ctrl.NotifyDoorDisplays();
			}
		);

	private static bool IsConnectionCollider(LogicAirlockControllerBase ctrl, UnityEngine.Collider hitCollider) {
		if (hitCollider == null || ctrl.OpenEnds == null) {
			return false;
		}
		for (int i = 0; i < ctrl.OpenEnds.Count; i++) {
			if (ctrl.OpenEnds[i].Collider == hitCollider) {
				return true;
			}
		}
		return false;
	}
}
