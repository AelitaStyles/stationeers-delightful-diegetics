// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Analysers;

/// <summary>
/// Manages read-only monochrome WorldSpace LCD screens across all nearby
/// <see cref="CableAnalyser"/> and <see cref="PipeAnalysizer"/> devices, coordinating
/// lazy mounting, Interactive Screen LOD integration, and periodic telemetry refreshes.
/// </summary>
internal sealed class AnalyserScreenManager : MonoBehaviour {
	/// <summary>Tracks a registered analyser device, its mounted LCD view, and its next refresh timestamp.</summary>
	private sealed class AnalyserSlot {
		public readonly Device Device;
		public readonly bool IsCable;
		public AnalyserScreenView View;
		public float NextRefreshTime;
		public bool PoseFailed;

		public AnalyserSlot(Device device, bool isCable) {
			Device = device;
			IsCable = isCable;
		}
	}

	// Match ScreenLodBridge.ProfileSmallDevice (54 m) when Interactive Screen LOD is active.
	private const float LodMountShowRangeSqr = 54f * 54f;
	private const float LodMountHideRangeSqr = 58f * 58f;
	private const float FallbackShowRangeSqr = 14f * 14f;
	private const float FallbackHideRangeSqr = 16f * 16f;
	private const float RefreshIntervalSeconds = 0.50f;

	private static AnalyserScreenManager _instance;

	private readonly Dictionary<long, AnalyserSlot> _slots = new();
	private readonly List<long> _pruneKeys = new();
	private bool _wasEnabled = true;

	/// <summary><c>true</c> while diegetic Cable/Pipe Analyser LCDs are enabled on non-headless builds.</summary>
	public static bool IsFeatureEnabled => !GameManager.IsBatchMode && DiegeticsConfig.IsDiegeticAnalyserScreensEnabled;

	/// <summary>Ensures the persistent analyser screen manager exists on non-headless builds.</summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_AnalyserScreenManager");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<AnalyserScreenManager>();
	}

	/// <summary>Clears all tracked analyser screens on world unload.</summary>
	public static void ClearSessionState() {
		_instance?.ResetAll();
	}

	/// <summary>Tears down all screens and destroys the manager GameObject on plugin unload.</summary>
	public static void Shutdown() {
		if (_instance == null) return;
		_instance.ResetAll();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>Registers a <see cref="CableAnalyser"/> or <see cref="PipeAnalysizer"/> for LCD management.</summary>
	public static void Register(Device device) {
		if (GameManager.IsBatchMode || device == null || device.IsCursor) return;
		bool isCable = device is CableAnalyser;
		if (!isCable && device is not PipeAnalysizer) return;

		EnsureInitialized();
		_instance?.RegisterInternal(device, isCable);
	}

	/// <summary>Unregisters a destroyed analyser and tears down its LCD view if mounted.</summary>
	public static void Unregister(Device device) {
		if (GameManager.IsBatchMode || _instance == null || device == null) return;
		_instance.UnregisterInternal(device.ReferenceId);
	}

	/// <summary>Tears down all mounted analyser screens and clears the singleton reference.</summary>
	private void OnDestroy() {
		ResetAll();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}

	/// <summary>Polls tracked cable and pipe analysers, lazily mounting and refreshing visible screens.</summary>
	private void Update() {
		if (GameManager.IsBatchMode) return;

		if (GameManager.GameState != GameState.Running) {
			if (GameManager.GameState == GameState.None && _slots.Count > 0) {
				ResetAll();
			}
			return;
		}

		bool enabled = IsFeatureEnabled;
		if (!enabled) {
			if (_wasEnabled) {
				_wasEnabled = false;
				HideAllScreens();
			}
			return;
		}
		_wasEnabled = true;

		Camera cam = Camera.main;
		if (cam == null) return;

		Vector3 camPos = cam.transform.position;
		float now = Time.unscaledTime;
		bool useScreenLod = ScreenLodBridge.IsActive;

		_pruneKeys.Clear();
		foreach (KeyValuePair<long, AnalyserSlot> kvp in _slots) {
			AnalyserSlot slot = kvp.Value;
			Device dev = slot.Device;
			if (!ThingLifetime.IsAlive(dev)) {
				_pruneKeys.Add(kvp.Key);
				continue;
			}

			bool currentlyVisible = slot.View != null && slot.View.IsValid && slot.View.IsDesiredActive;
			float distSqr = (dev.transform.position - camPos).sqrMagnitude;
			float maxRangeSqr = useScreenLod
				? (currentlyVisible ? LodMountHideRangeSqr : LodMountShowRangeSqr)
				: (currentlyVisible ? FallbackHideRangeSqr : FallbackShowRangeSqr);

			bool shouldDisplay = distSqr <= maxRangeSqr && !dev.IsOccluded;
			if (!shouldDisplay) {
				if (currentlyVisible) {
					slot.View.SetActive(false);
				}
				continue;
			}

			EnsureViewMounted(slot);
			if (slot.View == null || !slot.View.IsValid) continue;

			if (!slot.View.IsDesiredActive) {
				slot.View.SetActive(true);
				slot.NextRefreshTime = 0f;
			}

			if (now >= slot.NextRefreshTime) {
				slot.NextRefreshTime = now + RefreshIntervalSeconds;
				RefreshSlot(slot);
			}
		}

		for (int i = 0; i < _pruneKeys.Count; i++) {
			UnregisterInternal(_pruneKeys[i]);
		}
	}

	/// <summary>Tracks <paramref name="device"/> by reference ID for proximity-based screen mounting.</summary>
	private void RegisterInternal(Device device, bool isCable) {
		long id = device.ReferenceId;
		if (id == 0) return;

		if (_slots.TryGetValue(id, out AnalyserSlot existing)) {
			if (ReferenceEquals(existing.Device, device)) {
				return;
			}
			existing.View?.Destroy();
		}

		_slots[id] = new AnalyserSlot(device, isCable);
	}

	/// <summary>Destroys the mounted screen (if any) and removes <paramref name="referenceId"/> from tracking.</summary>
	private void UnregisterInternal(long referenceId) {
		if (!_slots.TryGetValue(referenceId, out AnalyserSlot slot)) return;
		slot.View?.Destroy();
		_slots.Remove(referenceId);
	}

	/// <summary>Lazily mounts the monochrome WorldSpace LCD onto <paramref name="slot"/>'s analyser mesh.</summary>
	private void EnsureViewMounted(AnalyserSlot slot) {
		if (slot.PoseFailed || (slot.View != null && slot.View.IsValid)) return;

		ScreenSurfacePose pose = AnalyserScreenGeometry.Resolve(slot.Device);
		if (!pose.IsValid) {
			slot.PoseFailed = true;
			return;
		}

		AnalyserScreenView view = new(slot.Device, slot.IsCable, pose);
		if (!view.IsValid) return;

		Device captured = slot.Device;
		view.RegisterWithScreenLod(
			captured,
			canRender: () => IsFeatureEnabled && ThingLifetime.IsAlive(captured)
		);
		slot.View = view;
		slot.NextRefreshTime = 0f;
	}

	/// <summary>Pushes fresh cable or pipe telemetry into <paramref name="slot"/>'s mounted view.</summary>
	private static void RefreshSlot(AnalyserSlot slot) {
		if (slot.IsCable) {
			slot.View.UpdateCable((CableAnalyser)slot.Device);
		} else {
			slot.View.UpdatePipe((PipeAnalysizer)slot.Device);
		}
	}

	/// <summary>Hides all mounted analyser screens without destroying them when disabled in config.</summary>
	private void HideAllScreens() {
		foreach (AnalyserSlot slot in _slots.Values) {
			if (slot.View != null && slot.View.IsValid) {
				slot.View.SetActive(false);
			}
		}
	}

	/// <summary>Destroys all mounted analyser screens and clears tracked slots.</summary>
	private void ResetAll() {
		foreach (AnalyserSlot slot in _slots.Values) {
			slot.View?.Destroy();
		}
		_slots.Clear();
		_pruneKeys.Clear();
	}
}
