// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Objects.Rockets;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Mounts the diegetic 2-tab Rocket UI directly onto a standalone <see cref="CrewModuleScreen"/>
/// using <see cref="DeviceScreenHost"/>, non-destructively suppressing the vanilla
/// <see cref="Assets.Scripts.Objects.Motherboards.RocketMotherboardPanel"/> underneath.
/// </summary>
internal sealed class CrewModuleScreenHost : MonoBehaviour {
	private const float RefreshInterval = 0.20f;
	private const float LivePinRangeSqr = 5.5f * 5.5f;
	private const float FallbackShowRangeSqr = 14f * 14f;
	private const float FallbackHideRangeSqr = 16f * 16f;

	private static readonly HashSet<CrewModuleScreenHost> ActiveHosts = new();
	private static readonly ConcurrentDictionary<CrewModuleScreen, CrewModuleScreenHost> HostsByScreen = new();

	private CrewModuleScreen _screen;
	private DeviceScreenHost _screenHost;
	private SuppressedScreenState _suppressed;
	private CrewModuleScreenView _view;

	private bool _overlayActive;
	private bool _operationalInitialised;
	private bool _wasOperational;
	private bool _fallbackVisible;
	private float _nextRefreshTime;
	private volatile bool _dirty = true;

	/// <summary>Returns <c>true</c> if <paramref name="screen"/> already has a live host attached.</summary>
	public static bool IsAttached(CrewModuleScreen screen) =>
		!ReferenceEquals(screen, null)
		&& HostsByScreen.TryGetValue(screen, out CrewModuleScreenHost existing)
		&& existing != null;

	/// <summary>Returns <c>true</c> if <paramref name="screen"/> has an active, mounted diegetic overlay.</summary>
	public static bool IsOverlayActive(CrewModuleScreen screen) =>
		!ReferenceEquals(screen, null)
		&& HostsByScreen.TryGetValue(screen, out CrewModuleScreenHost existing)
		&& existing != null
		&& existing._overlayActive
		&& existing._screenHost != null
		&& existing._screenHost.IsValid;

	/// <summary>
	/// Attaches or reactivates a <see cref="CrewModuleScreenHost"/> on <paramref name="screen"/>.
	/// Must be called on the Unity main thread.
	/// </summary>
	public static CrewModuleScreenHost EnsureAttached(CrewModuleScreen screen) {
		if (!CrewModuleScreenHostHelpers.IsEligibleForAttach(screen)) {
			return null;
		}

		if (HostsByScreen.TryGetValue(screen, out CrewModuleScreenHost existing) && existing != null) {
			existing.SetOverlayActive(true);
			existing.MarkDirty();
			return existing;
		}

		CrewModuleScreenHost host = screen.gameObject.AddComponent<CrewModuleScreenHost>();
		host.Initialise(screen);
		return host;
	}

	/// <summary>
	/// Marks any attached host on <paramref name="screen"/> dirty so it refreshes on the next frame.
	/// Safe to call from background threads.
	/// </summary>
	public static void NotifyDirty(CrewModuleScreen screen) {
		if (GameManager.IsBatchMode || ReferenceEquals(screen, null)) {
			return;
		}
		if (HostsByScreen.TryGetValue(screen, out CrewModuleScreenHost host) && !ReferenceEquals(host, null)) {
			host.MarkDirty();
		}
		if (GameManager.IsMainThread && screen != null) {
			ScreenLodBridge.NotifyDirty(screen);
		}
	}

	/// <summary>
	/// Applies runtime toggles of <see cref="DiegeticsConfig.DiegeticConsoleScreens"/> across all
	/// active crew module screens and attaches to existing screens when re-enabled.
	/// </summary>
	public static void OnConfigToggled() {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread) {
			return;
		}
		CrewModuleScreenHostHelpers.ApplyConfigToggle(ActiveHosts);
	}

	/// <summary>
	/// Restores vanilla panels and tears down all tracked crew module screen hosts on world clear or shutdown.
	/// </summary>
	public static void ClearSessionState() {
		if (ActiveHosts.Count > 0) {
			List<CrewModuleScreenHost> snapshot = new(ActiveHosts);
			ActiveHosts.Clear();
			HostsByScreen.Clear();
			for (int i = 0; i < snapshot.Count; i++) {
				CrewModuleScreenHost host = snapshot[i];
				if (host != null) {
					host.Teardown(restoreVanilla: true);
				}
			}
		} else {
			HostsByScreen.Clear();
		}
	}

	/// <summary>Shows or hides the diegetic overlay and suppresses or restores the underlying vanilla panel.</summary>
	public void SetOverlayActive(bool active) {
		if (_overlayActive == active) {
			return;
		}
		_overlayActive = active;

		if (active) {
			_suppressed?.Suppress();
			SuppressVanillaRaycaster();
			MarkDirty();
			SyncScreenVisibility(IsScreenOperational());
			return;
		}

		_view?.OnDeactivated();
		_screenHost?.SetActive(false);
		_suppressed?.Restore();
		RestoreVanillaRaycaster();
	}

	/// <summary>Marks the crew module screen dirty for immediate refresh on the next main-thread frame.</summary>
	public void MarkDirty() {
		_dirty = true;
	}

	/// <summary>Registers this host, mounts the diegetic overlay, and restores vanilla if initialisation fails.</summary>
	private void Initialise(CrewModuleScreen screen) {
		_screen = screen;
		ActiveHosts.Add(this);
		HostsByScreen[screen] = this;

		try {
			MountScreen(screen);
			_overlayActive = true;
			MarkDirty();
			SyncScreenVisibility(IsScreenOperational());
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogError($"Failed to initialise CrewModuleScreen host: {ex}");
			Teardown(restoreVanilla: true);
			Destroy(this);
		}
	}

	/// <summary>Mounts the WorldSpace <see cref="DeviceScreenHost"/>, builds the rocket view, and registers Screen LOD.</summary>
	private void MountScreen(CrewModuleScreen screen) {
		_screenHost = CrewModuleScreenPoseResolver.MountDeviceScreen(screen, out _suppressed);
		if (_screenHost == null || !_screenHost.IsValid) {
			throw new InvalidOperationException("Failed to create DeviceScreenHost for CrewModuleScreen.");
		}

		_view = new CrewModuleScreenView(screen, OnBackendDirty);
		_view.Build(_screenHost.Content);
		_screenHost.RegisterWithScreenLod(
			screen,
			profileKind: ScreenLodBridge.ProfileConsole,
			eventDriven: false,
			canRender: IsScreenOperational,
			isPinnedLive: IsPlayerNearScreen,
			aimGateRaycaster: true
		);
	}

	/// <summary>Tracks power/completion transitions, visibility, and throttled telemetry refreshes.</summary>
	private void Update() {
		if (!CanRunUpdate()) {
			return;
		}

		bool operational = IsScreenOperational();
		SuppressVanillaRaycaster();
		UpdateOperationalTransition(operational);
		SyncScreenVisibility(operational);

		if (operational && _screenHost.Root.activeInHierarchy) {
			RefreshIfDue(Time.unscaledTime);
		}
	}

	/// <summary>Returns whether the host is active, mounted, unpaused, and backed by a live screen.</summary>
	private bool CanRunUpdate() =>
		_overlayActive
		&& _screenHost != null
		&& _screenHost.IsValid
		&& !WorldManager.IsGamePaused
		&& ThingLifetime.IsAlive(_screen);

	/// <summary>Refreshes the rocket view immediately when dirty or once <see cref="RefreshInterval"/> elapses.</summary>
	private void RefreshIfDue(float now) {
		if (!_dirty && now < _nextRefreshTime) {
			return;
		}
		_dirty = false;
		_nextRefreshTime = now + RefreshInterval;
		_view?.Refresh();
	}

	/// <summary>Plays boot animation on power-on and clears transient UI state on power-off.</summary>
	private void UpdateOperationalTransition(bool operational) {
		if (!_operationalInitialised) {
			_operationalInitialised = true;
			_wasOperational = operational;
			return;
		}
		if (_wasOperational == operational) {
			return;
		}

		_wasOperational = operational;
		if (operational) {
			_view?.PlayBoot(_screen);
		} else {
			_view?.OnDeactivated();
		}
	}

	/// <summary>Applies screen visibility via Screen LOD or fallback camera distance hysteresis.</summary>
	private void SyncScreenVisibility(bool operational) {
		if (_screenHost == null || !_screenHost.IsValid) {
			return;
		}
		if (_screenHost.IsManagedByScreenLod) {
			_screenHost.SetActive(operational);
			return;
		}

		bool show = operational && IsWithinFallbackRange();
		_fallbackVisible = show;
		_screenHost.SetActive(show);
	}

	/// <summary>Keeps vanilla's suppressed canvas raycaster disabled against its 500 ms proximity loop.</summary>
	private void SuppressVanillaRaycaster() {
		if (_screen != null && _screen._inWorldCanvasRaycaster != null && _screen._inWorldCanvasRaycaster.enabled) {
			_screen._inWorldCanvasRaycaster.enabled = false;
		}
	}

	/// <summary>Restores vanilla's canvas raycaster enabled state when returning control to the vanilla UI.</summary>
	private void RestoreVanillaRaycaster() {
		if (_screen != null && _screen._inWorldCanvasRaycaster != null) {
			_screen._inWorldCanvasRaycaster.enabled = _screen.CurrentCameraDistanceSquared < 16f;
		}
	}

	/// <summary>Marks this host and its Screen LOD handle dirty after a user action.</summary>
	private void OnBackendDirty() {
		MarkDirty();
		_screenHost?.NotifyScreenLodDirty();
	}

	/// <summary>Returns whether the overlay is enabled and the underlying device is built and powered.</summary>
	private bool IsScreenOperational() =>
		_overlayActive && CrewModuleScreenHostHelpers.IsOperational(_screen);

	/// <summary>Returns whether the camera is close enough to pin live rendering.</summary>
	private bool IsPlayerNearScreen() =>
		CrewModuleScreenHostHelpers.IsCameraWithinDistanceSqr(_screen, LivePinRangeSqr);

	/// <summary>Returns whether the camera is within fallback visibility hysteresis range.</summary>
	private bool IsWithinFallbackRange() {
		float maxDistSqr = _fallbackVisible ? FallbackHideRangeSqr : FallbackShowRangeSqr;
		return CrewModuleScreenHostHelpers.IsCameraWithinDistanceSqr(_screen, maxDistSqr);
	}

	/// <summary>Tears down the overlay host when the crew module screen is destroyed.</summary>
	private void OnDestroy() {
		Teardown(restoreVanilla: false);
	}

	/// <summary>Unregisters tracking, destroys the WorldSpace overlay, and optionally restores vanilla UI.</summary>
	private void Teardown(bool restoreVanilla) {
		if (!ReferenceEquals(_screen, null)) {
			HostsByScreen.TryRemove(_screen, out _);
		}
		ActiveHosts.Remove(this);

		_overlayActive = false;
		_view?.OnDeactivated();

		if (restoreVanilla) {
			_suppressed?.Restore();
			RestoreVanillaRaycaster();
		}
		_suppressed = null;

		_screenHost?.Destroy();
		_screenHost = null;
		_view = null;
		_screen = null;
	}
}

/// <summary>
/// Builds and refreshes the 2-tab Rocket UI hosted inside a <see cref="CrewModuleScreenHost"/>.
/// </summary>
internal sealed class CrewModuleScreenView {
	private readonly CrewModuleScreen _screen;
	private readonly Action _onDirty;
	private readonly CrewModuleRocketBackend _backend;
	private readonly RocketFlightTabView _flightTab;
	private readonly RocketMapTabView _mapTab;

	private TextMeshProUGUI _titleLabel;
	private ScreenTabBar _tabBar;
	private GameObject _emptyStateRoot;
	private GameObject _tabsHostRoot;
	private ScreenBootOverlay _bootOverlay;

	/// <summary>Creates a view presenter bound to <paramref name="screen"/>.</summary>
	public CrewModuleScreenView(CrewModuleScreen screen, Action onDirty) {
		_screen = screen;
		_onDirty = onDirty;
		_backend = new CrewModuleRocketBackend(screen, onDirty);
		_flightTab = new RocketFlightTabView(_backend);
		_mapTab = new RocketMapTabView(_backend);
	}

	/// <summary>Builds the header, tabs, and boot overlay inside <paramref name="content"/>.</summary>
	public void Build(RectTransform content) {
		(_titleLabel, _, _tabBar, _emptyStateRoot, _tabsHostRoot) = RocketHeaderBuilder.BuildShell(
			content,
			onRocketSelected: null,
			onTabSelected: OnMainTabSelected,
			emptyStateText: "No rocket avionics connected"
		);

		_flightTab.Build(_tabsHostRoot.transform);
		_mapTab.Build(_tabsHostRoot.transform);
		_tabBar.BindPanels(_flightTab.Root, _mapTab.Root);
		_bootOverlay = ScreenBootOverlay.Attach(content);
	}

	/// <summary>Refreshes header title, empty-state visibility, and the active Rocket or Map tab.</summary>
	public void Refresh() {
		try {
			RocketAvionicsDevice avionics = _backend.GetSelectedAvionics();
			bool hasRocket = avionics != null && avionics.Rocket != null && !avionics.Rocket.BeingDestroyed;
			UpdateTitle(hasRocket ? avionics : null);
			UpdateContentVisibility(hasRocket);

			if (!hasRocket) {
				_flightTab.DisarmAbandon();
				return;
			}

			int activeTab = _tabBar != null ? _tabBar.SelectedIndex : 0;
			if (activeTab == 0) {
				_flightTab.Refresh(avionics);
			} else {
				_mapTab.Refresh(avionics);
			}
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogError($"Error refreshing CrewModuleScreen UI: {ex}");
		}
	}

	/// <summary>Plays the industrial power-on boot animation if enabled in configuration.</summary>
	public void PlayBoot(CrewModuleScreen screen) {
		if (!DiegeticsConfig.IsScreenBootAnimationEnabled || _bootOverlay == null || screen == null) {
			return;
		}
		string label = !string.IsNullOrWhiteSpace(screen.CustomName) ? screen.CustomName : screen.DisplayName;
		_bootOverlay.Play(label, "FLIGHT BUS");
	}

	/// <summary>Cancels any active boot sweep and clears transient focus or armed confirmations.</summary>
	public void OnDeactivated() {
		_bootOverlay?.Cancel();
		_flightTab.OnDeactivated();
	}

	/// <summary>Updates the header label from the screen's custom name or connected rocket name.</summary>
	private void UpdateTitle(RocketAvionicsDevice avionics) {
		if (_titleLabel == null) return;
		string title = CrewModuleScreenHostHelpers.ResolveTitle(_screen, avionics);
		if (_titleLabel.text != title) {
			_titleLabel.text = title;
		}
	}

	/// <summary>Toggles between the empty-state prompt and the Rocket/Map tab content host.</summary>
	private void UpdateContentVisibility(bool hasRocket) {
		if (_emptyStateRoot != null && _emptyStateRoot.activeSelf == hasRocket) {
			_emptyStateRoot.SetActive(!hasRocket);
		}
		if (_tabsHostRoot != null && _tabsHostRoot.activeSelf != hasRocket) {
			_tabsHostRoot.SetActive(hasRocket);
		}
	}

	/// <summary>Disarms abandon confirmation, invalidates the newly selected tab, and marks dirty.</summary>
	private void OnMainTabSelected(int index) {
		_flightTab.DisarmAbandon();
		if (index == 1) {
			_mapTab.Invalidate();
		} else {
			_flightTab.InvalidateSubTabs();
		}
		_onDirty?.Invoke();
	}
}

/// <summary>
/// Resolves the flush WorldSpace <see cref="ScreenSurfacePose"/> and creates the <see cref="DeviceScreenHost"/>
/// for a <see cref="CrewModuleScreen"/> while suppressing its vanilla <c>_inWorldCanvas</c> panel.
/// </summary>
internal static class CrewModuleScreenPoseResolver {
	private const float FallbackWidthMetres = 0.44616f;
	private const float FallbackHeightMetres = 0.30160f;

	/// <summary>Suppresses vanilla UI and mounts a flush <see cref="DeviceScreenHost"/> on <paramref name="screen"/>.</summary>
	public static DeviceScreenHost MountDeviceScreen(CrewModuleScreen screen, out SuppressedScreenState suppressed) {
		Canvas vanillaCanvas = screen._inWorldCanvas;
		if (vanillaCanvas == null) {
			throw new InvalidOperationException("CrewModuleScreen._inWorldCanvas is null.");
		}

		suppressed = SuppressedScreenState.CaptureAndSuppress(vanillaCanvas.gameObject);
		Transform mountParent = ResolveMountParent(screen, vanillaCanvas);
		ScreenSurfacePose pose = Resolve(vanillaCanvas, mountParent);

		DeviceScreenHost host = DeviceScreenHost.Create(
			mountParent,
			name: $"DD_CrewModuleScreen_{screen.ReferenceId}",
			style: ScreenStyle.Terminal,
			referenceHeight: 520f,
			dynamicPixelsPerUnit: 4f,
			scaleMode: ScreenScaleMode.FitReference,
			interactive: true
		);
		if (host != null && host.IsValid) {
			host.ApplyPose(pose, minAspect: 0.75f, maxAspect: 2.2f);
		}
		return host;
	}

	/// <summary>
	/// Selects a mount parent outside vanilla's <c>_canvasGameObject</c> proximity toggle hierarchy
	/// so <c>CheckPlayerWithinViewableRange</c> never deactivates our Screen LOD managed overlay.
	/// </summary>
	private static Transform ResolveMountParent(CrewModuleScreen screen, Canvas vanillaCanvas) {
		Transform parent = vanillaCanvas.transform.parent != null ? vanillaCanvas.transform.parent : screen.transform;
		GameObject toggleRoot = screen._canvasGameObject;
		if (toggleRoot == null || ReferenceEquals(toggleRoot, screen.gameObject)) {
			return parent;
		}

		Transform toggleTf = toggleRoot.transform;
		while (parent != null && !ReferenceEquals(parent, screen.transform) && (ReferenceEquals(parent, toggleTf) || parent.IsChildOf(toggleTf))) {
			parent = parent.parent;
		}
		return parent != null ? parent : screen.transform;
	}

	/// <summary>Computes the flush local pose and physical size for <paramref name="vanillaCanvas"/> under <paramref name="mountParent"/>.</summary>
	public static ScreenSurfacePose Resolve(Canvas vanillaCanvas, Transform mountParent) {
		Transform canvasTf = vanillaCanvas.transform;
		RectTransform rt = vanillaCanvas.GetComponent<RectTransform>();
		Transform originalParent = canvasTf.parent;

		Vector3 seatedLocalPos = canvasTf.localPosition;
		if (originalParent != null && originalParent.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) {
			seatedLocalPos.z = CrewModuleScreenMaths.ComputeSeatedLocalZ(seatedLocalPos.z, mf.sharedMesh.bounds.max.z);
		}

		if (mountParent == null || ReferenceEquals(mountParent, originalParent)) {
			ResolvePhysicalSize(rt, canvasTf.localScale, out float width, out float height);
			return new ScreenSurfacePose(seatedLocalPos, canvasTf.localRotation, width, height);
		}

		return ResolveHoistedPose(canvasTf, rt, originalParent, mountParent, seatedLocalPos);
	}

	private static void ResolvePhysicalSize(RectTransform rt, Vector3 localScale, out float width, out float height) {
		width = rt != null ? Mathf.Abs(rt.rect.width * localScale.x) : 0f;
		height = rt != null ? Mathf.Abs(rt.rect.height * localScale.y) : 0f;
		if (width <= 0.02f || height <= 0.02f) {
			width = FallbackWidthMetres;
			height = FallbackHeightMetres;
		}
	}

	private static ScreenSurfacePose ResolveHoistedPose(
		Transform canvasTf,
		RectTransform rt,
		Transform originalParent,
		Transform mountParent,
		Vector3 seatedLocalPos
	) {
		Vector3 worldPos = originalParent != null ? originalParent.TransformPoint(seatedLocalPos) : canvasTf.position;
		Vector3 localPos = mountParent.InverseTransformPoint(worldPos);
		Quaternion localRot = Quaternion.Inverse(mountParent.rotation) * canvasTf.rotation;

		// Measure unit lengths along the mounted canvas's local X/Y axes so rotations under non-uniform scales stay exact.
		float axisScaleX = mountParent.TransformVector(localRot * Vector3.right).magnitude;
		float axisScaleY = mountParent.TransformVector(localRot * Vector3.up).magnitude;

		float worldW = rt != null ? canvasTf.TransformVector(new Vector3(rt.rect.width, 0f, 0f)).magnitude : 0f;
		float worldH = rt != null ? canvasTf.TransformVector(new Vector3(0f, rt.rect.height, 0f)).magnitude : 0f;
		if (worldW <= 0.02f || worldH <= 0.02f) {
			worldW = FallbackWidthMetres;
			worldH = FallbackHeightMetres;
		}

		float width = CrewModuleScreenMaths.ComputeHoistedLocalDimension(worldW, axisScaleX);
		float height = CrewModuleScreenMaths.ComputeHoistedLocalDimension(worldH, axisScaleY);
		return new ScreenSurfacePose(localPos, localRot, width, height);
	}
}

/// <summary>
/// Eligibility, operational state, config toggle, camera distance, and title formatting helpers
/// for <see cref="CrewModuleScreenHost"/>.
/// </summary>
internal static class CrewModuleScreenHostHelpers {
	/// <summary>Returns whether <paramref name="screen"/> is eligible to attach a diegetic overlay.</summary>
	public static bool IsEligibleForAttach(CrewModuleScreen screen) =>
		!GameManager.IsBatchMode
		&& GameManager.IsMainThread
		&& DiegeticsConfig.IsDiegeticConsoleScreensEnabled
		&& screen != null
		&& !screen.IsCursor
		&& screen.ReferenceId != 0;

	/// <summary>
	/// Ensures <paramref name="screen"/> carries a join-synced <see cref="InteractableType.Powered"/> state
	/// so <c>PowerTick</c> and <c>OnServer.Interact</c> can track and replicate live power cleanly.
	/// Safe to call on dedicated servers as well as clients.
	/// </summary>
	public static void EnsurePoweredInteractable(CrewModuleScreen screen) {
		if (screen == null) {
			return;
		}
		screen.Interactables ??= new List<Interactable>();

		Interactable powered = null;
		for (int i = 0; i < screen.Interactables.Count; i++) {
			Interactable candidate = screen.Interactables[i];
			if (candidate != null && candidate.Action == InteractableType.Powered) {
				powered = candidate;
				break;
			}
		}

		bool added = false;
		if (powered == null) {
			powered = new Interactable {
				Parent = screen,
				Action = InteractableType.Powered,
				StringKey = "Powered",
				StringHash = Animator.StringToHash("Powered"),
				State = 0,
				JoinInProgressSync = true
			};
			screen.Interactables.Add(powered);
			added = true;
		} else {
			powered.Parent = screen;
			powered.JoinInProgressSync = true;
		}

		if (added || !screen.HasPowerState || screen.InteractPowered == null) {
			screen.CacheStates(cacheInteractables: true);
		}
	}

	/// <summary>Returns whether <paramref name="screen"/> is constructed, switched on (if applicable), and powered.</summary>
	public static bool IsOperational(CrewModuleScreen screen) =>
		ThingLifetime.IsAlive(screen)
		&& CrewModuleScreenMaths.IsOperational(
			screen.IsStructureCompleted,
			screen.HasOnOffState,
			screen.OnOff,
			screen.HasPowerState,
			screen.Powered
		);

	/// <summary>Applies a runtime toggle of diegetic console screens to all crew module screens in the scene.</summary>
	public static void ApplyConfigToggle(HashSet<CrewModuleScreenHost> activeHosts) {
		bool enabled = DiegeticsConfig.IsDiegeticConsoleScreensEnabled;
		foreach (CrewModuleScreenHost host in activeHosts.Where(h => h != null)) {
			host.SetOverlayActive(enabled);
		}

		if (enabled && GameManager.GameState == GameState.Running) {
			CrewModuleScreen[] screens = UnityEngine.Object.FindObjectsOfType<CrewModuleScreen>(includeInactive: true);
			for (int i = 0; i < screens.Length; i++) {
				CrewModuleScreenHost.EnsureAttached(screens[i]);
			}
		}
	}

	/// <summary>Resolves the uppercase header title for <paramref name="screen"/> and its connected avionics.</summary>
	public static string ResolveTitle(CrewModuleScreen screen, RocketAvionicsDevice avionics) {
		string custom = ScreenBuilder.GetCustomThingTitle(screen);
		if (!string.IsNullOrEmpty(custom)) {
			return custom;
		}
		string rocketName = avionics?.GetRocketName();
		return CrewModuleScreenMaths.FormatHeaderTitle(rocketName);
	}

	/// <summary>Returns <c>true</c> when the active camera is within <paramref name="maxDistanceSqr"/> of <paramref name="screen"/>.</summary>
	public static bool IsCameraWithinDistanceSqr(CrewModuleScreen screen, float maxDistanceSqr) {
		if (!ThingLifetime.IsAlive(screen)) {
			return false;
		}
		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		if (cam == null) {
			return false;
		}
		return (screen.transform.position - cam.transform.position).sqrMagnitude <= maxDistanceSqr;
	}
}
