// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Analysers;

/// <summary>
/// Resolves and caches the flush WorldSpace mount pose for vanilla <see cref="CableAnalyser"/>
/// and <see cref="PipeAnalysizer"/> green LCD faces via <see cref="DeviceScreenHost.TryResolveFromMaterialSubmesh"/>,
/// with a safe collider fallback when a mesh is unreadable.
/// </summary>
internal static class AnalyserScreenGeometry {
	private const float BezelInsetRatio = 0.05f;
	private const float SurfaceClearanceMeters = 0.0018f;
	private const float MinDimensionMeters = 0.035f;
	private const float MaxDimensionMeters = 0.55f;

	private static readonly Dictionary<int, ScreenSurfacePose> PoseCache = new();

	/// <summary>
	/// Clears cached analyser poses on <c>Prefab.Clear</c> or plugin shutdown.
	/// </summary>
	public static void Reset() {
		PoseCache.Clear();
	}

	/// <summary>
	/// Resolves (or retrieves from cache) the local-space <see cref="ScreenSurfacePose"/>
	/// on <paramref name="device"/>'s green LCD face.
	/// </summary>
	public static ScreenSurfacePose Resolve(Device device) {
		if (!ThingLifetime.IsAlive(device)) {
			return default;
		}

		int key = device.PrefabHash;
		if (!PoseCache.TryGetValue(key, out ScreenSurfacePose basePose)) {
			basePose = ResolveUncached(device);
			PoseCache[key] = basePose;
		}
		Vector3? cablePortDown = ResolveCablePortDirectionLocal(device, basePose);
		return DeviceScreenHost.OrientUprightToWorld(device.transform, basePose, cablePortDown);
	}

	/// <summary>
	/// Resolves the local-space direction from the screen centre towards the device's data/power cable port,
	/// used as the default bottom edge when the analyser is mounted horizontally.
	/// </summary>
	private static Vector3? ResolveCablePortDirectionLocal(Device device, ScreenSurfacePose basePose) {
		if (!basePose.IsValid || device.OpenEnds == null || device.OpenEnds.Count == 0) {
			return null;
		}

		Transform root = device.transform;
		Connection best = null;
		for (int i = 0; i < device.OpenEnds.Count; i++) {
			Connection conn = device.OpenEnds[i];
			if (conn == null || conn.Transform == null) continue;
			if (conn.ConnectionType is not (NetworkType.Data or NetworkType.Power or NetworkType.PowerAndData)) {
				continue;
			}
			// Prefer the dedicated Data port (e.g. CableAnalyser's bottom connector cone) over pass-through power ends.
			if (conn.ConnectionType == NetworkType.Data) {
				best = conn;
				break;
			}
			best ??= conn;
		}

		if (best == null) {
			return null;
		}

		Vector3 portLocal = root.InverseTransformPoint(best.Transform.position);
		Vector3 delta = portLocal - basePose.LocalPosition;
		Vector3 localNormal = -(basePose.LocalRotation * Vector3.forward);
		Vector3 inPlane = Vector3.ProjectOnPlane(delta, localNormal);
		return inPlane.sqrMagnitude > 1e-5f ? inPlane.normalized : null;
	}

	/// <summary>Resolves the local LCD screen pose from the green material submesh, info collider, or primary box collider.</summary>
	private static ScreenSurfacePose ResolveUncached(Device device) {
		Transform root = device.transform;

		if (DeviceScreenHost.TryResolveFromMaterialSubmesh(
			root,
			IsLikelyGreenScreenMaterial,
			out ScreenSurfacePose submeshPose,
			minDimensionMeters: MinDimensionMeters,
			maxDimensionMeters: MaxDimensionMeters,
			insetRatio: BezelInsetRatio,
			surfaceOffsetMeters: SurfaceClearanceMeters
		)) {
			return submeshPose;
		}

		if (device is CableAnalyser cable && cable.InfoCollider != null
			&& DeviceScreenHost.TryResolveFromCollider(
				root,
				cable.InfoCollider,
				out ScreenSurfacePose cableColliderPose,
				minWidthMeters: MinDimensionMeters,
				maxWidthMeters: MaxDimensionMeters,
				minHeightMeters: MinDimensionMeters,
				maxHeightMeters: MaxDimensionMeters
			)) {
			return InsetPose(cableColliderPose, BezelInsetRatio);
		}

		Collider primaryCollider = device.GetComponentInChildren<BoxCollider>();
		if (primaryCollider != null
			&& DeviceScreenHost.TryResolveFromCollider(
				root,
				primaryCollider,
				out ScreenSurfacePose fallbackPose,
				minWidthMeters: MinDimensionMeters,
				maxWidthMeters: MaxDimensionMeters,
				minHeightMeters: MinDimensionMeters,
				maxHeightMeters: MaxDimensionMeters
			)) {
			return InsetPose(fallbackPose, BezelInsetRatio);
		}

		return default;
	}

	/// <summary>Returns <c>true</c> if <paramref name="mat"/> looks like a green LCD face material on an analyser.</summary>
	internal static bool IsLikelyGreenScreenMaterial(Material mat) {
		if (mat == null) return false;
		string name = mat.name;
		if (string.IsNullOrEmpty(name)) return false;

		return name.IndexOf("ColorGreen", StringComparison.OrdinalIgnoreCase) >= 0
			|| name.IndexOf("GreenScreen", StringComparison.OrdinalIgnoreCase) >= 0
			|| name.IndexOf("Lcd", StringComparison.OrdinalIgnoreCase) >= 0
			|| (name.IndexOf("Screen", StringComparison.OrdinalIgnoreCase) >= 0
				&& name.IndexOf("Black", StringComparison.OrdinalIgnoreCase) < 0);
	}

	/// <summary>Shrinks <paramref name="pose"/> width and height symmetrically by <paramref name="insetRatio"/>.</summary>
	private static ScreenSurfacePose InsetPose(ScreenSurfacePose pose, float insetRatio) {
		float scale = 1f - insetRatio * 2f;
		return new ScreenSurfacePose(
			pose.LocalPosition,
			pose.LocalRotation,
			pose.WidthMeters * scale,
			pose.HeightMeters * scale
		);
	}
}
