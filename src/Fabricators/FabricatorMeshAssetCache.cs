// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Cached replacement body and CRT monitor meshes loaded for one MkI printer prefab.
/// </summary>
internal sealed class FabricatorOverrideAssets {
	/// <summary>Replacement <c>Tier1/State4</c> body mesh with CRT bezel recess.</summary>
	public Mesh BodyMesh;

	/// <summary>Unpowered dark glass monitor backing quad mesh.</summary>
	public Mesh MonitorMesh;

	/// <summary>Monitor local position relative to <c>Tier1/State4</c>.</summary>
	public Vector3 MonitorPos;

	/// <summary>Monitor local rotation relative to <c>Tier1/State4</c>.</summary>
	public Quaternion MonitorRot = Quaternion.identity;

	/// <summary>Monitor local scale relative to <c>Tier1/State4</c>.</summary>
	public Vector3 MonitorScale = Vector3.one;
}

/// <summary>
/// Loads and caches embedded MkI printer fascia meshes and the shared unpowered glass material.
/// </summary>
internal static class FabricatorMeshAssetCache {
	private static readonly Dictionary<string, string> PrefabToAssetName = new(StringComparer.Ordinal) {
		["StructureAutolathe"] = "Autolathe",
		["StructureElectronicsPrinter"] = "ElectronicsPrinter",
		["StructureHydraulicPipeBender"] = "HydraulicPipeBender",
		["StructureToolManufactory"] = "ToolManufactory",
		["StructureSecurityPrinter"] = "SecurityPrinter",
		["StructureAutomatedOven"] = "AutomatedOven",
		["StructureAdvancedPackagingMachine"] = "AdvancedPackagingMachine"
	};

	private static readonly EmbeddedAssetPack AssetPack = new(
		Assembly.GetExecutingAssembly(),
		"DelightfulDiegetics.Assets."
	);

	private static readonly Dictionary<string, FabricatorOverrideAssets> LoadedAssets = new(StringComparer.Ordinal);
	private static bool _loadAttempted;
	private static Material _unpoweredGlassMat;

	/// <summary>Returns <c>true</c> when <paramref name="prefabName"/> has a registered MkI fascia override.</summary>
	public static bool HasOverrideForPrefab(string prefabName) =>
		!string.IsNullOrEmpty(prefabName) && PrefabToAssetName.ContainsKey(prefabName);

	/// <summary>
	/// Ensures embedded models are loaded and retrieves cached mesh assets for <paramref name="prefabName"/>.
	/// </summary>
	public static bool TryGetAssets(string prefabName, out FabricatorOverrideAssets assets) {
		EnsureLoaded();
		return LoadedAssets.TryGetValue(prefabName, out assets)
			&& assets.BodyMesh != null
			&& assets.MonitorMesh != null;
	}

	/// <summary>
	/// Creates or returns the shared dark low-glare glass material for unpowered printer monitors.
	/// </summary>
	public static Material GetOrCreateUnpoweredGlassMaterial() {
		if (_unpoweredGlassMat != null) {
			return _unpoweredGlassMat;
		}

		Shader shader = Shader.Find("Standard");
		if (shader == null) {
			return null;
		}
		_unpoweredGlassMat = new Material(shader) {
			name = "DelightfulDiegetics_UnpoweredMonitorGlass",
			color = new Color(0.04f, 0.045f, 0.055f, 1f)
		};
		_unpoweredGlassMat.SetFloat("_Metallic", 0.15f);
		_unpoweredGlassMat.SetFloat("_Glossiness", 0.72f);
		return _unpoweredGlassMat;
	}

	/// <summary>
	/// Releases cached embedded assets and runtime materials on prefab cache clear or plugin shutdown.
	/// </summary>
	public static void Reset() {
		if (_unpoweredGlassMat != null) {
			Object.Destroy(_unpoweredGlassMat);
			_unpoweredGlassMat = null;
		}
		LoadedAssets.Clear();
		AssetPack.Unload();
		_loadAttempted = false;
	}

	/// <summary>Loads embedded <c>.glb</c> fabricator models once and caches all custom printer mesh overrides.</summary>
	private static void EnsureLoaded() {
		if (_loadAttempted) {
			return;
		}
		_loadAttempted = true;

		foreach (KeyValuePair<string, string> kvp in PrefabToAssetName) {
			GameObject root = AssetPack.LoadModel(kvp.Value);
			if (root == null) {
				DelightfulDiegeticsPlugin.Log?.LogWarning($"[FabricatorMesh] {kvp.Value}.glb missing from embedded assets.");
				continue;
			}

			FabricatorOverrideAssets entry = ExtractAssets(root);
			if (entry.BodyMesh != null && entry.MonitorMesh != null) {
				LoadedAssets[kvp.Key] = entry;
			}
		}

		DelightfulDiegeticsPlugin.Log?.LogInfo(
			$"[FabricatorMesh] Loaded {LoadedAssets.Count}/{PrefabToAssetName.Count} MkI fabricator overrides from embedded .glb models."
		);
	}

	/// <summary>
	/// Extracts the largest hull mesh and the <c>DiegeticMonitor</c> quad (with root-relative transform)
	/// from an imported model root.
	/// </summary>
	private static FabricatorOverrideAssets ExtractAssets(GameObject root) {
		FabricatorOverrideAssets entry = new();
		MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(includeInactive: true);
		for (int i = 0; i < filters.Length; i++) {
			MeshFilter mf = filters[i];
			if (mf == null || mf.sharedMesh == null) {
				continue;
			}

			if (mf.gameObject.name == FabricatorMeshOverrides.MonitorChildName) {
				entry.MonitorMesh = mf.sharedMesh;
				Matrix4x4 rel = root.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
				entry.MonitorPos = rel.GetColumn(3);
				entry.MonitorRot = rel.rotation;
				entry.MonitorScale = rel.lossyScale;
			} else if (entry.BodyMesh == null || mf.sharedMesh.vertexCount > entry.BodyMesh.vertexCount) {
				entry.BodyMesh = mf.sharedMesh;
			}
		}
		return entry;
	}
}
