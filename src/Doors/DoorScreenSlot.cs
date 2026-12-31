// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Api;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;
using DelightfulDiegetics.Airlocks;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Tracks one registered <see cref="Door"/> and its dual-sided WorldSpace <see cref="DeviceScreenHost"/>s.
/// </summary>
internal sealed class DoorScreenSlot {
	private const float MountRangeSqr = 22f * 22f;
	private const float UnmountRangeSqr = 26f * 26f;
	private const float InteractRangeSqr = 6.5f * 6.5f;
	private const float PermsAutoCloseRangeSqr = 4.5f * 4.5f;
	private const float RefreshInterval = 0.15f;
	private const float ReferenceShortAxis = 180f;

	/// <summary>The tracked door structure.</summary>
	public readonly Door Door;

	private DeviceScreenHost _hostA;
	private DeviceScreenHost _hostB;
	private DoorScreenView _viewA;
	private DoorScreenView _viewB;
	private float _nextRefreshTime;

	/// <summary>When <c>true</c>, refreshes both sides on the next update.</summary>
	public bool Dirty = true;

	/// <summary>Creates a slot for <paramref name="door"/>.</summary>
	public DoorScreenSlot(Door door) {
		Door = door;
	}

	private bool IsMounted => _hostA != null || _hostB != null;

	/// <summary>Updates range-based mounting, permissions auto-close, power visibility, and UI refresh.</summary>
	public void Update(Vector3 playerPos, float now) {
		if (!IsDoorCompleted()) {
			DestroyHosts();
			return;
		}

		float distSqr = (Door.transform.position - playerPos).sqrMagnitude;
		if (!IsMounted) {
			if (distSqr <= MountRangeSqr) {
				Mount();
				if (IsMounted) {
					RefreshMountedScreens(distSqr, now);
				}
			}
			return;
		}

		if (distSqr > UnmountRangeSqr) {
			DestroyHosts();
			return;
		}

		AutoClosePermissionsIfFar(distSqr);
		RefreshMountedScreens(distSqr, now);
	}

	/// <summary>Destroys both mounted screen hosts.</summary>
	public void DestroyHosts() {
		_hostA?.Destroy();
		_hostB?.Destroy();
		_hostA = null;
		_hostB = null;
		_viewA = null;
		_viewB = null;
	}

	/// <summary>Returns <c>true</c> when the tracked door is in its completed build state.</summary>
	private bool IsDoorCompleted() => Door.CurrentBuildStateIndex >= 0 && Door.IsStructureCompleted;

	/// <summary>Closes any open permissions sub-view once the local player walks out of range.</summary>
	private void AutoClosePermissionsIfFar(float distSqr) {
		if (distSqr <= PermsAutoCloseRangeSqr) {
			return;
		}
		CloseViewPerms(_viewA);
		CloseViewPerms(_viewB);
	}

	/// <summary>Closes the permissions sub-view on <paramref name="view"/> if currently open.</summary>
	private void CloseViewPerms(DoorScreenView view) {
		if (view != null && view.IsShowingPermissions) {
			view.ClosePermissions();
			Dirty = true;
		}
	}

	/// <summary>Updates power visibility, range-gated interactivity, and throttled UI refresh on both mounted sides.</summary>
	private void RefreshMountedScreens(float distSqr, float now) {
		bool powered = IsScreenPowered();
		bool interactive = powered && distSqr <= InteractRangeSqr;
		SyncHostVisibilityAndInput(_hostA, powered, interactive);
		SyncHostVisibilityAndInput(_hostB, powered, interactive);
		if (!powered) {
			return;
		}
		if (!Dirty && now < _nextRefreshTime) {
			return;
		}
		Dirty = false;
		_nextRefreshTime = now + RefreshInterval;
		_viewA?.Refresh();
		_viewB?.Refresh();
	}

	/// <summary>Returns whether this door's displays should be powered on (via the door itself or its controller).</summary>
	private bool IsScreenPowered() {
		if (Door.UnPowered || Door.Powered) {
			return true;
		}
		IDiegeticAirlockController airlock = DiegeticAirlockLookup.Resolve(Door, out _);
		if (airlock != null && airlock.IsControllerPowered) {
			return true;
		}
		DiegeticDoorApi.CustomDoorControllerProvider custom = DiegeticDoorApi.ResolveCustomController(Door);
		return custom?.IsControllerPowered != null && custom.IsControllerPowered(Door);
	}

	/// <summary>Applies canvas active state and range-gated raycaster/collider interactivity to one side host.</summary>
	private static void SyncHostVisibilityAndInput(DeviceScreenHost host, bool powered, bool interactive) {
		if (host == null || !host.IsValid) {
			return;
		}
		if (host.Root.activeSelf != powered) {
			host.Root.SetActive(powered);
		}
		bool currentlyInteractive = host.ScreenCollider != null && host.ScreenCollider.enabled;
		if (currentlyInteractive != interactive) {
			host.SetInteractive(interactive);
		}
	}

	/// <summary>Creates both side screen hosts from the door's cached display poses.</summary>
	private void Mount() {
		if (!DoorMeshAssetCache.TryGetAssets(Door.PrefabName, out DoorOverrideAssets assets)) {
			return;
		}
		Transform frameTf = DoorMeshOverrides.ResolveFrameTransform(Door, assets);
		if (frameTf == null) {
			return;
		}

		(_hostA, _viewA) = CreateSideHost(frameTf, assets.SideAPose, sideIndex: 0);
		(_hostB, _viewB) = CreateSideHost(frameTf, assets.SideBPose, sideIndex: 1);
		Dirty = true;
	}

	/// <summary>Creates a single WorldSpace <see cref="DeviceScreenHost"/> and <see cref="DoorScreenView"/> for one side.</summary>
	private (DeviceScreenHost Host, DoorScreenView View) CreateSideHost(
		Transform frameTf,
		ScreenSurfacePose pose,
		int sideIndex
	) {
		if (!pose.IsValid) {
			return (null, null);
		}

		string hostName = sideIndex == 0 ? "DiegeticDoorScreen_A" : "DiegeticDoorScreen_B";
		DeviceScreenHost host = DeviceScreenHost.Create(
			frameTf,
			name: hostName,
			style: ScreenStyle.Terminal,
			referenceHeight: ReferenceShortAxis,
			scaleMode: ScreenScaleMode.FitReference,
			interactive: true
		);
		if (host == null || !host.IsValid) {
			return (null, null);
		}

		ConfigurePortraitContentPadding(host.Content);
		host.ApplyPose(pose, minAspect: 0.22f, maxAspect: 2.2f);
		bool isBackLabelSide = ResolveIsBackLabelSide(frameTf, pose, sideIndex);
		DoorScreenView view = new(host.Content, Door, sideIndex, isBackLabelSide, () => Dirty = true);
		return (host, view);
	}

	/// <summary>Tightens <see cref="ScreenBuilder"/>'s default 1x1 Console padding for narrow portrait door bezels.</summary>
	private static void ConfigurePortraitContentPadding(RectTransform content) {
		if (content != null && content.TryGetComponent(out VerticalLayoutGroup layout)) {
			layout.padding = new RectOffset(8, 8, 10, 10);
			layout.spacing = 0f;
		}
	}

	/// <summary>
	/// Matches this screen side geometrically to <c>Door.DoorLabels[0]</c> (front) or <c>[1]</c> (back)
	/// so Signage's per-side door names align with the side the player is looking at.
	/// </summary>
	private bool ResolveIsBackLabelSide(Transform frameTf, ScreenSurfacePose pose, int sideIndex) {
		if (Door.DoorLabels == null || Door.DoorLabels.Count < 2
			|| Door.DoorLabels[0] == null || Door.DoorLabels[1] == null) {
			return sideIndex != 0;
		}

		Vector3 screenWorld = frameTf.TransformPoint(pose.LocalPosition);
		float distFrontSqr = (Door.DoorLabels[0].transform.position - screenWorld).sqrMagnitude;
		float distBackSqr = (Door.DoorLabels[1].transform.position - screenWorld).sqrMagnitude;
		return distBackSqr < distFrontSqr;
	}
}
