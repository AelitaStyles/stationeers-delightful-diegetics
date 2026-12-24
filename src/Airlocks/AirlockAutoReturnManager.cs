// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Doors;
using DelightfulDiegetics.Networking.Messages;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Simulation-host controller that automatically returns Entry Only and Exit Only airlocks
/// to their home side after sitting idle on the opposite side for 30 seconds.
/// </summary>
internal sealed class AirlockAutoReturnManager : MonoBehaviour {
	private const float AutoReturnDelaySeconds = 30f;
	private const float PollIntervalSeconds = 0.5f;

	private static readonly SingletonHost<AirlockAutoReturnManager> Host = new("DelightfulDiegetics_AirlockAutoReturn");

	private readonly Dictionary<long, float> _returnDeadlines = new();
	private readonly List<(long ControllerId, AirlockLockMode Mode)> _directionalBuffer = new();
	private readonly HashSet<long> _activeIds = new();
	private readonly List<long> _staleIds = new();
	private float _nextPollTime;

	/// <summary>Ensures the persistent auto-return manager exists.</summary>
	public static void EnsureInitialized() => Host.GetOrCreate();

	/// <summary>Clears pending return timers on world teardown.</summary>
	public static void ClearSessionState() => Host.Instance?.ResetAll();

	/// <summary>Destroys the manager GameObject on plugin unload.</summary>
	public static void Shutdown() {
		Host.Instance?.ResetAll();
		Host.Destroy();
	}

	private void OnDestroy() => Host.NotifyDestroyed(this);

	private void ResetAll() {
		_returnDeadlines.Clear();
		_directionalBuffer.Clear();
		_activeIds.Clear();
		_staleIds.Clear();
		_nextPollTime = 0f;
	}

	private void Update() {
		if (!GameManager.RunSimulation || WorldManager.IsGamePaused) {
			return;
		}
		float now = Time.time;
		if (now < _nextPollTime) {
			return;
		}
		_nextPollTime = now + PollIntervalSeconds;

		DoorPermissionsStore.CopyDirectionalAirlocks(_directionalBuffer);
		if (_directionalBuffer.Count == 0) {
			_returnDeadlines.Clear();
			return;
		}

		_activeIds.Clear();
		for (int i = 0; i < _directionalBuffer.Count; i++) {
			(long id, AirlockLockMode mode) = _directionalBuffer[i];
			_activeIds.Add(id);
			EvaluateController(id, mode, now);
		}
		PruneInactiveDeadlines();
	}

	private void EvaluateController(long controllerId, AirlockLockMode mode, float now) {
		if (!ThingLifetime.TryFindAlive(controllerId, out Thing controller) || !AirlockAutoReturnPolicy.NeedsReturn(controller, mode)) {
			_returnDeadlines.Remove(controllerId);
			return;
		}

		if (!_returnDeadlines.TryGetValue(controllerId, out float deadline)) {
			_returnDeadlines[controllerId] = now + AutoReturnDelaySeconds;
			return;
		}

		if (now >= deadline) {
			_returnDeadlines.Remove(controllerId);
			AirlockAutoReturnPolicy.TriggerReturn(controller);
		}
	}

	private void PruneInactiveDeadlines() {
		if (_returnDeadlines.Count == 0) {
			return;
		}
		_staleIds.Clear();
		foreach (long id in _returnDeadlines.Keys.Where(k => !_activeIds.Contains(k))) {
			_staleIds.Add(id);
		}
		for (int i = 0; i < _staleIds.Count; i++) {
			_returnDeadlines.Remove(_staleIds[i]);
		}
	}
}

/// <summary>
/// Evaluates and triggers home-side auto-return cycles for Entry Only and Exit Only airlock controllers.
/// </summary>
internal static class AirlockAutoReturnPolicy {
	/// <summary>Returns <c>true</c> if <paramref name="controller"/> is sitting idle on the non-home side for <paramref name="mode"/>.</summary>
	public static bool NeedsReturn(Thing controller, AirlockLockMode mode) {
		if (controller is AirlockControl std) {
			return IsBoardPoweredAndOperable(std) && NeedsStandardBoardReturn(std.AirlockControlState, mode);
		}
		if (controller is AdvancedAirlockControl adv) {
			return IsBoardPoweredAndOperable(adv) && NeedsAdvancedBoardReturn(adv.AirlockControlState, mode);
		}
		if (controller is LogicAirlockControllerBase logic) {
			return logic.IsOperable && NeedsLogicReturn(logic.AirlockState, mode);
		}
		return false;
	}

	/// <summary>Initiates a return cycle on <paramref name="controller"/> toward its home side.</summary>
	public static void TriggerReturn(Thing controller) {
		if (controller is AirlockControlBase board) {
			board.ButtonCycleAirlock();
			ConsoleBoardHost.NotifyDirty(board);
		} else if (controller is LogicAirlockControllerBase logic) {
			LogicAirlockCoordinator.ExecuteServerCommand(logic, LogicAirlockCommand.Cycle);
		}
	}

	private static bool IsBoardPoweredAndOperable(AirlockControlBase board) =>
		board.MasterMotherboard == null && board.IsOperable && board.ParentComputer is Device host && host.Powered && host.OnOff;

	private static bool NeedsStandardBoardReturn(AirlockControlState state, AirlockLockMode mode) =>
		(mode == AirlockLockMode.InteriorOnly && state == AirlockControlState.Depressurized)
		|| (mode == AirlockLockMode.ExteriorOnly && state == AirlockControlState.Pressurized);

	private static bool NeedsAdvancedBoardReturn(AdvancedAirlockState state, AirlockLockMode mode) =>
		(mode == AirlockLockMode.InteriorOnly && state == AdvancedAirlockState.PressurizedExternal)
		|| (mode == AirlockLockMode.ExteriorOnly && state == AdvancedAirlockState.PressurizedInternal);

	private static bool NeedsLogicReturn(LogicAirlockState state, AirlockLockMode mode) =>
		(mode == AirlockLockMode.InteriorOnly && state == LogicAirlockState.PressurizedExterior)
		|| (mode == AirlockLockMode.ExteriorOnly && state == LogicAirlockState.PressurizedInterior);
}
