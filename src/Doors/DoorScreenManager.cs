// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Manages dual-sided WorldSpace displays across nearby supported <see cref="Door"/>
/// structures via <see cref="DoorScreenSlot"/> and <see cref="SingletonHost{T}"/>.
/// </summary>
internal sealed class DoorScreenManager : MonoBehaviour {
	private static readonly SingletonHost<DoorScreenManager> Host = new("DelightfulDiegetics_DoorScreenManager");

	private readonly Dictionary<long, DoorScreenSlot> _slots = new();
	private readonly List<long> _pruneKeys = new();

	/// <summary>Ensures the persistent door screen manager exists on non-headless builds.</summary>
	public static void EnsureInitialized() {
		if (!GameManager.IsBatchMode) {
			Host.GetOrCreate();
		}
	}

	/// <summary>Registers a <see cref="Door"/> for custom mesh override and dual-side display management.</summary>
	public static void Register(Door door) {
		if (GameManager.IsBatchMode || !ThingLifetime.IsAlive(door) || door.IsCursor) {
			return;
		}
		if (!DoorMeshAssetCache.HasOverrideForPrefab(door.PrefabName)) {
			return;
		}
		DoorMeshOverrides.ApplyIfNeeded(door);
		Host.GetOrCreate().RegisterInternal(door);
	}

	/// <summary>Unregisters a destroyed <see cref="Door"/> and destroys its screens.</summary>
	public static void Unregister(Door door) {
		if (!GameManager.IsBatchMode && door != null) {
			Host.Instance?.UnregisterInternal(door.ReferenceId);
		}
	}

	/// <summary>Marks a tracked door dirty so both sides refresh on the next frame.</summary>
	public static void NotifyDirty(long doorId) {
		if (GameManager.IsBatchMode || doorId <= 0) {
			return;
		}
		DoorScreenManager inst = Host.Instance;
		if (inst != null && inst._slots.TryGetValue(doorId, out DoorScreenSlot slot)) {
			slot.Dirty = true;
		}
	}

	/// <summary>Clears all tracked door screens on world teardown.</summary>
	public static void ClearSessionState() => Host.Instance?.ResetAll();

	/// <summary>Destroys the manager GameObject on plugin unload.</summary>
	public static void Shutdown() {
		Host.Instance?.ResetAll();
		Host.Destroy();
	}

	private void OnDestroy() => Host.NotifyDestroyed(this);

	/// <summary>Registers <paramref name="door"/> for dual-side display updates, replacing any stale slot on ID reuse.</summary>
	private void RegisterInternal(Door door) {
		long id = door.ReferenceId;
		if (id <= 0) {
			return;
		}
		if (_slots.TryGetValue(id, out DoorScreenSlot existing)) {
			if (ReferenceEquals(existing.Door, door)) {
				return;
			}
			existing.DestroyHosts();
		}
		_slots[id] = new DoorScreenSlot(door);
	}

	private void UnregisterInternal(long doorId) {
		if (_slots.TryGetValue(doorId, out DoorScreenSlot slot)) {
			slot.DestroyHosts();
			_slots.Remove(doorId);
		}
	}

	private void ResetAll() {
		foreach (DoorScreenSlot slot in _slots.Values) {
			slot.DestroyHosts();
		}
		_slots.Clear();
		_pruneKeys.Clear();
	}

	private void Update() {
		if (GameManager.IsBatchMode || WorldManager.IsGamePaused || _slots.Count == 0) {
			return;
		}

		Vector3 playerPos = InventoryManager.ParentPosition;
		float now = Time.unscaledTime;
		_pruneKeys.Clear();

		foreach (KeyValuePair<long, DoorScreenSlot> kvp in _slots) {
			DoorScreenSlot slot = kvp.Value;
			if (!ThingLifetime.IsAlive(slot.Door)) {
				slot.DestroyHosts();
				_pruneKeys.Add(kvp.Key);
				continue;
			}
			slot.Update(playerPos, now);
		}

		for (int i = 0; i < _pruneKeys.Count; i++) {
			_slots.Remove(_pruneKeys[i]);
		}
	}
}
