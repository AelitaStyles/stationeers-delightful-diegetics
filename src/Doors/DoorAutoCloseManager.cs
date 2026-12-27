// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Airlocks;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Simulation-host controller that automatically closes standalone doors configured with a
/// non-zero <see cref="DoorAutoCloseDelay"/> after they remain open for the selected interval.
/// </summary>
internal sealed class DoorAutoCloseManager : MonoBehaviour {
	private const float PollIntervalSeconds = 0.25f;

	private static readonly SingletonHost<DoorAutoCloseManager> Host = new("DelightfulDiegetics_DoorAutoClose");

	private readonly Dictionary<long, float> _closeDeadlines = new();
	private readonly List<(long DoorId, DoorAutoCloseDelay Delay)> _autoCloseBuffer = new();
	private readonly HashSet<long> _activeIds = new();
	private readonly List<long> _staleIds = new();
	private float _nextPollTime;

	/// <summary>Ensures the persistent door auto-close manager exists.</summary>
	public static void EnsureInitialized() => Host.GetOrCreate();

	/// <summary>Clears pending auto-close timers on world teardown.</summary>
	public static void ClearSessionState() => Host.Instance?.ResetAll();

	/// <summary>Destroys the manager GameObject on plugin unload.</summary>
	public static void Shutdown() {
		Host.Instance?.ResetAll();
		Host.Destroy();
	}

	private void OnDestroy() => Host.NotifyDestroyed(this);

	private void ResetAll() {
		_closeDeadlines.Clear();
		_autoCloseBuffer.Clear();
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

		DoorPermissionsStore.CopyAutoCloseDoors(_autoCloseBuffer);
		if (_autoCloseBuffer.Count == 0) {
			_closeDeadlines.Clear();
			return;
		}

		_activeIds.Clear();
		for (int i = 0; i < _autoCloseBuffer.Count; i++) {
			(long id, DoorAutoCloseDelay delay) = _autoCloseBuffer[i];
			_activeIds.Add(id);
			EvaluateDoor(id, delay, now);
		}
		PruneInactiveDeadlines();
	}

	private void EvaluateDoor(long doorId, DoorAutoCloseDelay delay, float now) {
		float delaySeconds = DoorPermissionsFormatting.GetAutoCloseSeconds(delay);
		if (delaySeconds <= 0f || !ThingLifetime.TryFindAlive(doorId, out Door door) || !ShouldAutoClose(door)) {
			_closeDeadlines.Remove(doorId);
			return;
		}

		if (!_closeDeadlines.TryGetValue(doorId, out float deadline)) {
			_closeDeadlines[doorId] = now + delaySeconds;
			return;
		}

		if (now >= deadline) {
			_closeDeadlines.Remove(doorId);
			if (door.InteractOpen != null) {
				InteractionHelper.DispatchInteract(door.InteractOpen, 0);
			}
		}
	}

	private static bool ShouldAutoClose(Door door) =>
		door.IsOpen
		&& !door.IsLocked
		&& door.Mode == 0
		&& (door.UnPowered || (door.Powered && door.OnOff))
		&& DiegeticAirlockLookup.Resolve(door, out _) == null;

	private void PruneInactiveDeadlines() {
		if (_closeDeadlines.Count == 0) {
			return;
		}
		_staleIds.Clear();
		foreach (long id in _closeDeadlines.Keys.Where(k => !_activeIds.Contains(k))) {
			_staleIds.Add(id);
		}
		for (int i = 0; i < _staleIds.Count; i++) {
			_closeDeadlines.Remove(_staleIds[i]);
		}
	}
}
