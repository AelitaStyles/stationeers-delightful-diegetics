// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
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

		/// <summary>Lazily mounts the monochrome WorldSpace LCD onto this analyser mesh.</summary>
		public void EnsureMounted() {
			if (PoseFailed || (View != null && View.IsValid)) return;

			ScreenSurfacePose pose = AnalyserScreenGeometry.Resolve(Device);
			if (!pose.IsValid) {
				PoseFailed = true;
				return;
			}

			AnalyserScreenView view = new(Device, IsCable, pose);
			if (!view.IsValid) return;

			Device captured = Device;
			view.RegisterWithScreenLod(
				captured,
				canRender: () => IsFeatureEnabled && ThingLifetime.IsAlive(captured)
			);
			View = view;
			NextRefreshTime = 0f;
		}

		/// <summary>Pushes fresh cable or pipe telemetry into this slot's mounted view.</summary>
		public void RefreshTelemetry() {
			if (IsCable) {
				View.UpdateCable((CableAnalyser)Device);
			} else {
				View.UpdatePipe((PipeAnalysizer)Device);
			}
		}
	}

	// Match ScreenLodBridge.ProfileSmallDevice (54 m) when Interactive Screen LOD is active.
	private const float LodMountShowRangeSqr = 54f * 54f;
	private const float LodMountHideRangeSqr = 58f * 58f;
	private const float FallbackShowRangeSqr = 14f * 14f;
	private const float FallbackHideRangeSqr = 16f * 16f;
	private const float RefreshIntervalSeconds = 0.50f;

	private static readonly SingletonHost<AnalyserScreenManager> Host = new("DelightfulDiegetics_AnalyserScreenManager");

	private readonly Dictionary<long, AnalyserSlot> _slots = new();
	private readonly List<long> _pruneKeys = new();
	private bool _wasEnabled = true;

	/// <summary><c>true</c> while diegetic Cable/Pipe Analyser LCDs are enabled on non-headless builds.</summary>
	public static bool IsFeatureEnabled => !GameManager.IsBatchMode && DiegeticsConfig.IsDiegeticAnalyserScreensEnabled;

	/// <summary>Ensures the persistent analyser screen manager exists on non-headless builds.</summary>
	public static void EnsureInitialized() {
		if (!GameManager.IsBatchMode) {
			Host.GetOrCreate();
		}
	}

	/// <summary>Clears all tracked analyser screens on world unload.</summary>
	public static void ClearSessionState() => Host.Instance?.ResetAll();

	/// <summary>Tears down all screens and destroys the manager GameObject on plugin unload.</summary>
	public static void Shutdown() {
		Host.Instance?.ResetAll();
		Host.Destroy();
	}

	/// <summary>Registers a <see cref="CableAnalyser"/> or <see cref="PipeAnalysizer"/> for LCD management.</summary>
	public static void Register(Device device) {
		if (GameManager.IsBatchMode || device == null || device.IsCursor) return;
		bool isCable = device is CableAnalyser;
		if (!isCable && device is not PipeAnalysizer) return;

		Host.GetOrCreate().RegisterInternal(device, isCable);
	}

	/// <summary>Unregisters a destroyed analyser and tears down its LCD view if mounted.</summary>
	public static void Unregister(Device device) {
		if (!GameManager.IsBatchMode && device != null) {
			Host.Instance?.UnregisterInternal(device.ReferenceId);
		}
	}

	/// <summary>Tears down all mounted analyser screens and clears the singleton reference.</summary>
	private void OnDestroy() {
		ResetAll();
		Host.NotifyDestroyed(this);
	}

	/// <summary>Polls tracked cable and pipe analysers, lazily mounting and refreshing visible screens.</summary>
	private void Update() {
		if (!ShouldTickScreens()) return;

		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		if (cam == null) return;

		Vector3 camPos = cam.transform.position;
		float now = Time.unscaledTime;
		bool useScreenLod = ScreenLodBridge.IsActive;

		_pruneKeys.Clear();
		foreach (KeyValuePair<long, AnalyserSlot> kvp in _slots) {
			UpdateSlot(kvp.Key, kvp.Value, camPos, now, useScreenLod);
		}

		for (int i = 0; i < _pruneKeys.Count; i++) {
			UnregisterInternal(_pruneKeys[i]);
		}
	}

	/// <summary>Checks game state, pause state, and feature toggle, hiding or clearing screens when inactive.</summary>
	private bool ShouldTickScreens() {
		if (GameManager.IsBatchMode) return false;

		if (GameManager.GameState != GameState.Running) {
			if (GameManager.GameState == GameState.None && _slots.Count > 0) {
				ResetAll();
			}
			return false;
		}
		if (WorldManager.IsGamePaused) return false;

		if (!IsFeatureEnabled) {
			if (_wasEnabled) {
				_wasEnabled = false;
				HideAllScreens();
			}
			return false;
		}

		_wasEnabled = true;
		return true;
	}

	/// <summary>Updates visibility, lazy mounting, and periodic telemetry refresh for one tracked analyser.</summary>
	private void UpdateSlot(long key, AnalyserSlot slot, Vector3 camPos, float now, bool useScreenLod) {
		Device dev = slot.Device;
		if (!ThingLifetime.IsAlive(dev)) {
			_pruneKeys.Add(key);
			return;
		}

		bool currentlyVisible = slot.View != null && slot.View.IsValid && slot.View.IsDesiredActive;
		float distSqr = (dev.transform.position - camPos).sqrMagnitude;
		float maxRangeSqr = ComputeMaxRangeSqr(useScreenLod, currentlyVisible);

		if (distSqr > maxRangeSqr || dev.IsOccluded) {
			if (currentlyVisible) {
				slot.View.SetActive(false);
			}
			return;
		}

		slot.EnsureMounted();
		RefreshMountedView(slot, now);
	}

	/// <summary>Activates a mounted view if hidden and pushes telemetry when its refresh interval elapses.</summary>
	private static void RefreshMountedView(AnalyserSlot slot, float now) {
		if (slot.View == null || !slot.View.IsValid) return;

		if (!slot.View.IsDesiredActive) {
			slot.View.SetActive(true);
			slot.NextRefreshTime = 0f;
		}

		if (now >= slot.NextRefreshTime) {
			slot.NextRefreshTime = now + RefreshIntervalSeconds;
			slot.RefreshTelemetry();
		}
	}

	/// <summary>Returns the squared show/hide hysteresis distance for the current LOD mode.</summary>
	private static float ComputeMaxRangeSqr(bool useScreenLod, bool currentlyVisible) {
		if (useScreenLod) {
			return currentlyVisible ? LodMountHideRangeSqr : LodMountShowRangeSqr;
		}
		return currentlyVisible ? FallbackHideRangeSqr : FallbackShowRangeSqr;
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

	/// <summary>Hides all mounted analyser screens without destroying them when disabled in config.</summary>
	private void HideAllScreens() {
		foreach (AnalyserScreenView view in _slots.Values.Select(slot => slot.View).Where(view => view != null && view.IsValid)) {
			view.SetActive(false);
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
