// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Stationeers.PrefabKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Cached replacement frame, broken-state, and dual-side display bezel meshes loaded for a door prefab,
/// plus the two resolved <see cref="ScreenSurfacePose"/>s extracted from the <c>Display</c> submesh.
/// </summary>
internal sealed class DoorOverrideAssets {
	/// <summary>Optional child transform path on the vanilla door whose <see cref="MeshFilter"/> receives <see cref="FrameMesh"/> (<c>null</c> = root).</summary>
	public string FrameChildPath;

	/// <summary>Optional child transform path on the vanilla door whose <see cref="MeshFilter"/> receives <see cref="BrokenMesh"/>.</summary>
	public string BrokenChildPath;

	/// <summary>Replacement completed door frame mesh.</summary>
	public Mesh FrameMesh;

	/// <summary>Optional replacement damaged/destroyed frame mesh.</summary>
	public Mesh BrokenMesh;

	/// <summary>Custom dual-side display housing and backing glass mesh.</summary>
	public Mesh DisplaysMesh;

	/// <summary>Local position of the <c>Displays</c> mesh relative to the frame transform.</summary>
	public Vector3 DisplaysPos;

	/// <summary>Local rotation of the <c>Displays</c> mesh relative to the frame transform.</summary>
	public Quaternion DisplaysRot = Quaternion.identity;

	/// <summary>Local scale of the <c>Displays</c> mesh relative to the frame transform.</summary>
	public Vector3 DisplaysScale = Vector3.one;

	/// <summary>Submesh index on <see cref="DisplaysMesh"/> assigned to the dark glass display surface.</summary>
	public int DisplaySubmeshIndex = -1;

	/// <summary>Resolved WorldSpace screen surface pose for Side A (<c>+Z</c> side in frame local space).</summary>
	public ScreenSurfacePose SideAPose;

	/// <summary>Resolved WorldSpace screen surface pose for Side B (<c>-Z</c> side in frame local space).</summary>
	public ScreenSurfacePose SideBPose;
}

/// <summary>
/// Loads and caches embedded replacement door <c>.glb.gz</c> models and extracts both WorldSpace display poses.
/// </summary>
internal static class DoorMeshAssetCache {
	private const float ScreenSurfaceOffsetMetres = 0.0025f;
	private const float ScreenMarginMetres = 0.004f;

	/// <summary>Embedded GLB asset and child mesh paths for a supported door prefab.</summary>
	private readonly struct DoorModelSpec {
		public readonly string AssetName;
		public readonly string FrameNodeName;
		public readonly string FrameChildPath;
		public readonly string BrokenNodeName;
		public readonly string BrokenChildPath;

		/// <summary>Creates a model specification for a door prefab.</summary>
		public DoorModelSpec(
			string assetName,
			string frameNodeName,
			string frameChildPath,
			string brokenNodeName,
			string brokenChildPath
		) {
			AssetName = assetName;
			FrameNodeName = frameNodeName;
			FrameChildPath = frameChildPath;
			BrokenNodeName = brokenNodeName;
			BrokenChildPath = brokenChildPath;
		}
	}

	/// <summary>External companion-mod door model loader paired with its <see cref="DoorModelSpec"/>.</summary>
	private readonly struct ExternalDoorSpec {
		public readonly Func<GameObject> ModelLoader;
		public readonly DoorModelSpec Spec;

		/// <summary>Creates an external door override specification.</summary>
		public ExternalDoorSpec(Func<GameObject> modelLoader, DoorModelSpec spec) {
			ModelLoader = modelLoader;
			Spec = spec;
		}
	}

	private static readonly Dictionary<string, DoorModelSpec> Specs = new(StringComparer.Ordinal) {
		["StructureAirlock"] = new("StructureAirlock", "StructureAirlock", null, "AirlockBrokenState2", "AirlockBrokenState2"),
		["StructureAirlockWide"] = new("StructureAirlockWide", "AirlockWideBuildState03", "AirlockWideBuildState03", null, null),
		["StructureCompositeDoor"] = new("StructureCompositeDoor", "StructureCompositeDoor", null, null, null),
		["StructureGlassDoor"] = new("StructureGlassDoor", "StructureGlassDoor", null, "CompositeDoorGlassDestroyed", "CompositeDoorGlassDestroyed")
	};

	private static readonly Dictionary<string, ExternalDoorSpec> ExternalSpecs = new(StringComparer.Ordinal);

	private static readonly EmbeddedAssetPack AssetPack = new(
		Assembly.GetExecutingAssembly(),
		"DelightfulDiegetics.Assets."
	);

	private static readonly Dictionary<string, DoorOverrideAssets> LoadedAssets = new(StringComparer.Ordinal);
	private static bool _loadAttempted;

	/// <summary>Registers an external mod's door override spec so it receives custom frame/bezel meshes and dual-side screens.</summary>
	public static bool RegisterExternalOverride(
		string prefabName,
		Func<GameObject> modelLoader,
		string frameNodeName,
		string frameChildPath,
		string brokenNodeName,
		string brokenChildPath
	) {
		if (string.IsNullOrEmpty(prefabName) || modelLoader == null || string.IsNullOrEmpty(frameNodeName)) {
			return false;
		}

		DoorModelSpec spec = new(prefabName, frameNodeName, frameChildPath, brokenNodeName, brokenChildPath);
		ExternalSpecs[prefabName] = new ExternalDoorSpec(modelLoader, spec);
		LoadedAssets.Remove(prefabName);
		DelightfulDiegeticsPlugin.Log?.LogInfo($"[DoorMesh] Registered external diegetic door override for '{prefabName}'.");
		return true;
	}

	/// <summary>Unregisters an external mod's door override spec.</summary>
	public static bool UnregisterExternalOverride(string prefabName) {
		if (string.IsNullOrEmpty(prefabName)) {
			return false;
		}
		LoadedAssets.Remove(prefabName);
		return ExternalSpecs.Remove(prefabName);
	}

	/// <summary>Returns <c>true</c> when <paramref name="prefabName"/> has a registered door model override.</summary>
	public static bool HasOverrideForPrefab(string prefabName) =>
		!string.IsNullOrEmpty(prefabName)
		&& (Specs.ContainsKey(prefabName) || ExternalSpecs.ContainsKey(prefabName));

	/// <summary>Ensures embedded door models are loaded and retrieves cached assets for <paramref name="prefabName"/>.</summary>
	public static bool TryGetAssets(string prefabName, out DoorOverrideAssets assets) {
		EnsureLoaded();
		if (LoadedAssets.TryGetValue(prefabName, out assets)) {
			return IsValidAssets(assets);
		}
		if (ExternalSpecs.TryGetValue(prefabName, out ExternalDoorSpec ext)) {
			return TryLoadExternal(prefabName, ext, out assets);
		}
		return false;
	}

	private static bool IsValidAssets(DoorOverrideAssets assets) =>
		assets != null && assets.FrameMesh != null && assets.DisplaysMesh != null;

	private static bool TryLoadExternal(string prefabName, ExternalDoorSpec ext, out DoorOverrideAssets assets) {
		assets = null;
		GameObject root = ext.ModelLoader?.Invoke();
		if (root == null) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"[DoorMesh] External door model loader returned null for '{prefabName}'.");
			return false;
		}

		DoorOverrideAssets entry = ExtractAssets(root, ext.Spec);
		if (!IsValidAssets(entry)) {
			return false;
		}
		LoadedAssets[prefabName] = entry;
		assets = entry;
		return true;
	}

	/// <summary>Returns the shared dark low-glare glass material used for the <c>Display</c> submesh.</summary>
	public static Material GetOrCreateUnpoweredGlassMaterial() =>
		PrefabMaterialHelper.GetOrCreateDarkGlassMaterial();

	/// <summary>Releases cached embedded assets on prefab clear or plugin shutdown.</summary>
	public static void Reset() {
		LoadedAssets.Clear();
		AssetPack.Unload();
		_loadAttempted = false;
	}

	/// <summary>Loads all registered embedded door models on first access.</summary>
	private static void EnsureLoaded() {
		if (_loadAttempted) {
			return;
		}
		_loadAttempted = true;

		foreach (KeyValuePair<string, DoorModelSpec> kvp in Specs) {
			GameObject root = AssetPack.LoadModel(kvp.Value.AssetName);
			if (root == null) {
				DelightfulDiegeticsPlugin.Log?.LogWarning($"[DoorMesh] {kvp.Value.AssetName}.glb missing from embedded assets.");
				continue;
			}

			DoorOverrideAssets entry = ExtractAssets(root, kvp.Value);
			if (entry.FrameMesh != null && entry.DisplaysMesh != null) {
				LoadedAssets[kvp.Key] = entry;
			}
		}

		DelightfulDiegeticsPlugin.Log?.LogInfo(
			$"[DoorMesh] Loaded {LoadedAssets.Count}/{Specs.Count} custom door overrides from embedded .glb models."
		);
	}

	/// <summary>Extracts frame, broken-state, and display meshes plus both screen poses from a loaded GLB hierarchy.</summary>
	private static DoorOverrideAssets ExtractAssets(GameObject root, DoorModelSpec spec) {
		DoorOverrideAssets entry = new() {
			FrameChildPath = spec.FrameChildPath,
			BrokenChildPath = spec.BrokenChildPath
		};

		Transform frameTf = null;
		Transform displaysTf = null;
		MeshRenderer displaysMr = null;

		MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(includeInactive: true);
		for (int i = 0; i < filters.Length; i++) {
			ClassifyFilter(filters[i], spec, entry, ref frameTf, ref displaysTf, ref displaysMr);
		}

		if (entry.DisplaysMesh == null || displaysTf == null) {
			return entry;
		}

		Transform refTf = frameTf ?? root.transform;
		Matrix4x4 rawRel = refTf.worldToLocalMatrix * displaysTf.localToWorldMatrix;
		Matrix4x4 flipY = Matrix4x4.Scale(new Vector3(-1f, 1f, -1f));
		Matrix4x4 rel = flipY * rawRel * flipY;

		RotateMesh180Y(entry.FrameMesh);
		RotateMesh180Y(entry.BrokenMesh);
		RotateMesh180Y(entry.DisplaysMesh);

		entry.DisplaysPos = rel.GetColumn(3);
		entry.DisplaysRot = rel.rotation;
		entry.DisplaysScale = rel.lossyScale;
		entry.DisplaySubmeshIndex = FindDisplaySubmeshIndex(entry.DisplaysMesh, displaysMr);
		ScreenSurfaceMeshResolver.TryResolveSubmeshQuads(
			entry.DisplaysMesh,
			entry.DisplaySubmeshIndex,
			rel,
			ScreenSurfaceOffsetMetres,
			ScreenMarginMetres,
			out entry.SideAPose,
			out entry.SideBPose
		);
		return entry;
	}

	/// <summary>
	/// Rotates a glTF-loaded mesh 180 degrees around the Y axis (<c>(-x, y, -z)</c>) to cancel the
	/// Unity-to-Blender-to-glTF round-trip flip while preserving triangle winding.
	/// </summary>
	private static void RotateMesh180Y(Mesh mesh) {
		if (mesh == null) {
			return;
		}
		Vector3[] verts = mesh.vertices;
		for (int i = 0; i < verts.Length; i++) {
			verts[i] = new Vector3(-verts[i].x, verts[i].y, -verts[i].z);
		}
		mesh.vertices = verts;

		Vector3[] normals = mesh.normals;
		if (normals != null && normals.Length == verts.Length) {
			for (int i = 0; i < normals.Length; i++) {
				normals[i] = new Vector3(-normals[i].x, normals[i].y, -normals[i].z);
			}
			mesh.normals = normals;
		}

		Vector4[] tangents = mesh.tangents;
		if (tangents != null && tangents.Length == verts.Length) {
			for (int i = 0; i < tangents.Length; i++) {
				tangents[i] = new Vector4(-tangents[i].x, tangents[i].y, -tangents[i].z, tangents[i].w);
			}
			mesh.tangents = tangents;
		}

		mesh.RecalculateBounds();
	}

	/// <summary>Matches a child <see cref="MeshFilter"/> to the frame, broken-state, or displays slot.</summary>
	private static void ClassifyFilter(
		MeshFilter mf,
		DoorModelSpec spec,
		DoorOverrideAssets entry,
		ref Transform frameTf,
		ref Transform displaysTf,
		ref MeshRenderer displaysMr
	) {
		if (mf == null || mf.sharedMesh == null) {
			return;
		}
		string goName = mf.gameObject.name;
		if (string.Equals(goName, spec.FrameNodeName, StringComparison.Ordinal)) {
			entry.FrameMesh = mf.sharedMesh;
			frameTf = mf.transform;
		} else if (!string.IsNullOrEmpty(spec.BrokenNodeName)
			&& string.Equals(goName, spec.BrokenNodeName, StringComparison.Ordinal)) {
			entry.BrokenMesh = mf.sharedMesh;
		} else if (string.Equals(goName, "Displays", StringComparison.Ordinal)) {
			entry.DisplaysMesh = mf.sharedMesh;
			displaysTf = mf.transform;
			displaysMr = mf.GetComponent<MeshRenderer>();
		}
	}

	/// <summary>Finds the submesh index whose material name contains <c>Display</c>, falling back to the last submesh.</summary>
	private static int FindDisplaySubmeshIndex(Mesh mesh, MeshRenderer mr) {
		if (mr != null && mr.sharedMaterials != null) {
			for (int i = 0; i < mr.sharedMaterials.Length && i < mesh.subMeshCount; i++) {
				Material mat = mr.sharedMaterials[i];
				if (mat != null && mat.name.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0) {
					return i;
				}
			}
		}
		return mesh.subMeshCount > 0 ? mesh.subMeshCount - 1 : -1;
	}
}
