// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.Rendering;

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
	private static readonly Vector3 VanillaPipeLcdCenter = new(-0.0009f, 0.1763f, 0.0337f);
	private const float VanillaPipeLcdWidthMeters = 0.2382f;
	private const float VanillaPipeLcdHeightMeters = 0.1901f;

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
		if (!basePose.IsValid) {
			return null;
		}

		Connection best = FindPreferredCablePort(device);
		if (best == null) {
			return null;
		}

		Vector3 portLocal = device.transform.InverseTransformPoint(best.Transform.position);
		Vector3 delta = portLocal - basePose.LocalPosition;
		Vector3 localNormal = -(basePose.LocalRotation * Vector3.forward);
		Vector3 inPlane = Vector3.ProjectOnPlane(delta, localNormal);
		return inPlane.sqrMagnitude > 1e-5f ? inPlane.normalized : null;
	}

	/// <summary>Finds the preferred data or power port on <paramref name="device"/>, favouring dedicated Data ports.</summary>
	private static Connection FindPreferredCablePort(Device device) {
		if (device.OpenEnds == null || device.OpenEnds.Count == 0) {
			return null;
		}

		Connection best = null;
		for (int i = 0; i < device.OpenEnds.Count; i++) {
			Connection conn = device.OpenEnds[i];
			if (conn == null || conn.Transform == null) continue;
			if (!IsDataOrPowerConnection(conn.ConnectionType)) continue;
			if (conn.ConnectionType == NetworkType.Data) {
				return conn;
			}
			best ??= conn;
		}
		return best;
	}

	/// <summary>Returns <c>true</c> if <paramref name="type"/> is a data, power, or combined network port.</summary>
	private static bool IsDataOrPowerConnection(NetworkType type) =>
		type is NetworkType.Data or NetworkType.Power or NetworkType.PowerAndData;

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

		// Some vanilla analyser meshes (notably StructureLiquidPipeAnalyzer) have isReadable == false,
		// so vertex-based submesh resolution skips them; fall back to SubMeshDescriptor.bounds instead.
		if (TryResolveFromSubmeshBounds(root, IsLikelyGreenScreenMaterial, out ScreenSurfacePose boundsPose)) {
			return boundsPose;
		}

		// When Unity restricts GetSubMesh on non-readable meshes (StructureLiquidPipeAnalyzer),
		// use the verified vanilla PipeAnalysizer LCD face pose rather than an inverted box-collider guess.
		if (TryBuildVanillaPipeAnalyserPose(device, out ScreenSurfacePose vanillaPipePose)) {
			return vanillaPipePose;
		}

		if (device is CableAnalyser cable && cable.InfoCollider != null
			&& DeviceScreenHost.TryResolveFromCollider(
				root,
				cable.InfoCollider,
				out ScreenSurfacePose cableColliderPose,
				bodyCenterHeight: 0f,
				minWidthMeters: MinDimensionMeters,
				maxWidthMeters: MaxDimensionMeters,
				minHeightMeters: MinDimensionMeters,
				maxHeightMeters: MaxDimensionMeters
			)) {
			return InsetPose(cableColliderPose, BezelInsetRatio);
		}

		Collider primaryCollider = ComponentLookup.FindInSelfOrChildren<BoxCollider>(device, includeInactive: false);
		if (primaryCollider != null
			&& DeviceScreenHost.TryResolveFromCollider(
				root,
				primaryCollider,
				out ScreenSurfacePose fallbackPose,
				bodyCenterHeight: 0f,
				minWidthMeters: MinDimensionMeters,
				maxWidthMeters: MaxDimensionMeters,
				minHeightMeters: MinDimensionMeters,
				maxHeightMeters: MaxDimensionMeters
			)) {
			return InsetPose(fallbackPose, BezelInsetRatio);
		}

		return default;
	}

	/// <summary>
	/// Returns the verified vanilla top-face green LCD pose shared by <c>StructurePipeAnalysizer</c>
	/// and <c>StructureLiquidPipeAnalyzer</c> when the mesh is non-readable.
	/// </summary>
	private static bool TryBuildVanillaPipeAnalyserPose(Device device, out ScreenSurfacePose pose) {
		if (device is not PipeAnalysizer) {
			pose = default;
			return false;
		}

		float scale = 1f - BezelInsetRatio * 2f;
		Vector3 center = VanillaPipeLcdCenter + Vector3.up * SurfaceClearanceMeters;
		Quaternion rot = Quaternion.LookRotation(Vector3.down, Vector3.forward);
		pose = new ScreenSurfacePose(center, rot, VanillaPipeLcdWidthMeters * scale, VanillaPipeLcdHeightMeters * scale);
		return pose.IsValid;
	}

	/// <summary>
	/// Resolves an axis-aligned flat LCD face from <see cref="Mesh.GetSubMesh(int)"/> bounds,
	/// which remain readable even when <see cref="Mesh.isReadable"/> is <c>false</c>
	/// (e.g. vanilla <c>StructureLiquidPipeAnalyzer</c>).
	/// </summary>
	private static bool TryResolveFromSubmeshBounds(
		Transform root,
		Func<Material, bool> materialPredicate,
		out ScreenSurfacePose pose
	) {
		pose = default;
		if (root == null || materialPredicate == null) {
			return false;
		}

		MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(includeInactive: true);
		float bestArea = 0f;

		for (int f = 0; f < filters.Length; f++) {
			EvaluateFilterSubmeshes(root, filters[f], materialPredicate, ref bestArea, ref pose);
		}

		return bestArea > 0f && pose.IsValid;
	}

	/// <summary>Inspects matching submeshes on <paramref name="mf"/> and updates the best flat-face pose.</summary>
	private static void EvaluateFilterSubmeshes(
		Transform root,
		MeshFilter mf,
		Func<Material, bool> materialPredicate,
		ref float bestArea,
		ref ScreenSurfacePose bestPose
	) {
		if (mf == null || mf.sharedMesh == null) return;
		MeshRenderer mr = mf.GetComponent<MeshRenderer>();
		if (mr == null) return;

		Mesh mesh = mf.sharedMesh;
		Material[] mats = mr.sharedMaterials;
		int subCount = Math.Min(mesh.subMeshCount, mats != null ? mats.Length : 0);
		Bounds meshBounds = mesh.bounds;
		Transform mfTf = mf.transform;

		for (int s = 0; s < subCount; s++) {
			if (!materialPredicate(mats[s])) continue;
			if (!TryGetSubmeshBounds(mesh, s, out Bounds submeshBounds)) continue;
			if (!TryBuildSubmeshPose(root, mfTf, submeshBounds, meshBounds, out ScreenSurfacePose candidate, out float area)) {
				continue;
			}
			if (area > bestArea) {
				bestArea = area;
				bestPose = candidate;
			}
		}
	}

	/// <summary>Safely reads <see cref="Mesh.GetSubMesh(int)"/> bounds without throwing on non-readable meshes.</summary>
	private static bool TryGetSubmeshBounds(Mesh mesh, int submeshIndex, out Bounds bounds) {
		try {
			bounds = mesh.GetSubMesh(submeshIndex).bounds;
			return bounds.size.sqrMagnitude > 1e-8f;
		} catch (Exception) {
			bounds = default;
			return false;
		}
	}

	/// <summary>Builds a candidate <see cref="ScreenSurfacePose"/> from a flat axis-aligned submesh bounding box.</summary>
	private static bool TryBuildSubmeshPose(
		Transform root,
		Transform mfTf,
		Bounds submeshBounds,
		Bounds meshBounds,
		out ScreenSurfacePose pose,
		out float area
	) {
		pose = default;
		area = 0f;

		if (!TryExtractFlatFaceAxes(submeshBounds, meshBounds, out Vector3 localNormal, out Vector3 localRight, out Vector3 localUp, out float width, out float height)) {
			return false;
		}

		Vector3 rootRight = root.InverseTransformVector(mfTf.TransformVector(localRight * width));
		Vector3 rootUp = root.InverseTransformVector(mfTf.TransformVector(localUp * height));
		float rootWidth = rootRight.magnitude;
		float rootHeight = rootUp.magnitude;
		if (!IsValidDimension(rootWidth) || !IsValidDimension(rootHeight)) {
			return false;
		}

		Vector3 worldNormal = mfTf.TransformDirection(localNormal).normalized;
		Vector3 rootNormal = root.InverseTransformDirection(worldNormal).normalized;
		Vector3 rootUpNorm = Vector3.ProjectOnPlane(rootUp, rootNormal).normalized;
		if (rootUpNorm.sqrMagnitude < 1e-5f) {
			return false;
		}

		Vector3 worldCenter = mfTf.TransformPoint(submeshBounds.center);
		Vector3 rootCenter = root.InverseTransformPoint(worldCenter) + rootNormal * SurfaceClearanceMeters;
		Quaternion rootRot = Quaternion.LookRotation(-rootNormal, rootUpNorm);
		float scale = 1f - BezelInsetRatio * 2f;

		area = rootWidth * rootHeight;
		pose = new ScreenSurfacePose(rootCenter, rootRot, rootWidth * scale, rootHeight * scale);
		return true;
	}

	/// <summary>Returns <c>true</c> if <paramref name="metres"/> lies within the allowed analyser LCD size range.</summary>
	private static bool IsValidDimension(float metres) =>
		metres >= MinDimensionMeters && metres <= MaxDimensionMeters;

	/// <summary>Identifies the thin flat face axis and in-plane tangent axes for an axis-aligned submesh box.</summary>
	private static bool TryExtractFlatFaceAxes(
		Bounds b,
		Bounds meshBounds,
		out Vector3 localNormal,
		out Vector3 localRight,
		out Vector3 localUp,
		out float width,
		out float height
	) {
		Vector3 size = b.size;
		if (size.sqrMagnitude <= 1e-8f) {
			localNormal = localRight = localUp = Vector3.zero;
			width = height = 0f;
			return false;
		}

		if (IsThinAxis(size.y, size.x, size.z)) {
			float sign = b.center.y >= meshBounds.center.y ? 1f : -1f;
			localNormal = new Vector3(0f, sign, 0f);
			localRight = new Vector3(sign, 0f, 0f);
			localUp = Vector3.forward;
			width = size.x;
			height = size.z;
			return true;
		}
		if (IsThinAxis(size.z, size.x, size.y)) {
			float sign = b.center.z >= meshBounds.center.z ? 1f : -1f;
			localNormal = new Vector3(0f, 0f, sign);
			localRight = new Vector3(-sign, 0f, 0f);
			localUp = Vector3.up;
			width = size.x;
			height = size.y;
			return true;
		}
		if (IsThinAxis(size.x, size.y, size.z)) {
			float sign = b.center.x >= meshBounds.center.x ? 1f : -1f;
			localNormal = new Vector3(sign, 0f, 0f);
			localRight = new Vector3(0f, 0f, sign);
			localUp = Vector3.up;
			width = size.z;
			height = size.y;
			return true;
		}

		localNormal = localRight = localUp = Vector3.zero;
		width = height = 0f;
		return false;
	}

	/// <summary>Returns <c>true</c> when <paramref name="axis"/> is the smallest extent and flat enough to be an LCD face.</summary>
	private static bool IsThinAxis(float axis, float otherA, float otherB) =>
		axis <= otherA && axis <= otherB && axis <= 0.008f;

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
