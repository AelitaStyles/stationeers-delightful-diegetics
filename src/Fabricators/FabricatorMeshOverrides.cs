// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Loads custom MkI printer fascia meshes from the embedded <c>delightfuldiegetics.assets</c> AssetBundle
/// and applies them to legacy button-box survival printers, replacing the chunky button bay with
/// a built-in CRT monitor recess and <c>DiegeticMonitor</c> backing quad.
/// </summary>
internal static class FabricatorMeshOverrides {
	/// <summary>Cached replacement body and CRT monitor meshes loaded for one printer prefab.</summary>
	private sealed class OverrideAssets {
		public Mesh BodyMesh;
		public Mesh MonitorMesh;
		public Vector3 MonitorPos;
		public Quaternion MonitorRot = Quaternion.identity;
		public Vector3 MonitorScale = Vector3.one;
	}

	private const string BundleName = "delightfuldiegetics.assets";
	private const string ResourceName = "DelightfulDiegetics.Assets.delightfuldiegetics.assets";
	internal const string MonitorChildName = "DiegeticMonitor";

	private static readonly Dictionary<string, string> PrefabToAssetName = new(StringComparer.Ordinal) {
		["StructureAutolathe"] = "Autolathe",
		["StructureElectronicsPrinter"] = "ElectronicsPrinter",
		["StructureHydraulicPipeBender"] = "HydraulicPipeBender",
		["StructureToolManufactory"] = "ToolManufactory",
		["StructureSecurityPrinter"] = "SecurityPrinter",
		["StructureAutomatedOven"] = "AutomatedOven",
		["StructureAdvancedPackagingMachine"] = "AdvancedPackagingMachine"
	};

	private static readonly string[] HiddenMkIButtons = {
		"BoxColliderActivateRendererTrigger",
		"BoxColliderButton1RendererTrigger",
		"BoxColliderButton2RendererTrigger",
		"BoxColliderButton3RendererTrigger",
		"ScreenNoShadow",
		"BoxColliderTriggerInfo",
		"BoxColliderTriggerInfo8"
	};

	private static AssetBundle _bundle;
	private static bool _loadAttempted;
	private static readonly Dictionary<string, OverrideAssets> _loadedAssets = new(StringComparer.Ordinal);
	private static Material _unpoweredGlassMat;

	/// <summary>
	/// Applies custom MkI monitor fascia meshes to <paramref name="fabricator"/> if an override
	/// exists for its prefab and has not yet been applied to this instance.
	/// </summary>
	public static void ApplyIfNeeded(SimpleFabricatorBase fabricator) {
		if (!HasOverride(fabricator)) return;
		if (DiegeticsConfig.DiegeticFabricatorBrowser != null && !DiegeticsConfig.DiegeticFabricatorBrowser.Value) {
			return;
		}

		ApplyMkIOverride(fabricator);
	}

	/// <summary>
	/// Re-disables replaced MkI button colliders and meshes on custom-meshed printers after
	/// <c>Structure.UpdateStateVisualizer</c> re-enables build-state colliders, and toggles
	/// <c>DiegeticMonitor</c> visibility to match Tier 1 vs Tier 2 build state.
	/// </summary>
	public static void EnforceHiddenButtons(SimpleFabricatorBase fabricator) {
		if (!HasOverride(fabricator)) return;

		Transform state4 = fabricator.transform.Find("Tier1/State4");
		if (state4 == null) return;

		Transform monitor = state4.Find(MonitorChildName);
		if (monitor == null) return;

		SyncMonitorVisibility(fabricator, monitor.gameObject);
		SuppressMkIButtons(state4);
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="fabricator"/> is a live non-cursor printer with a custom MkI fascia override.
	/// </summary>
	private static bool HasOverride(SimpleFabricatorBase fabricator) {
		return !GameManager.IsBatchMode
			&& ThingLifetime.IsAlive(fabricator)
			&& !fabricator.IsCursor
			&& !string.IsNullOrEmpty(fabricator.PrefabName)
			&& PrefabToAssetName.ContainsKey(fabricator.PrefabName);
	}

	/// <summary>
	/// Releases cached AssetBundle and runtime materials on prefab cache clear or plugin shutdown.
	/// </summary>
	public static void Reset() {
		if (_unpoweredGlassMat != null) {
			Object.Destroy(_unpoweredGlassMat);
			_unpoweredGlassMat = null;
		}
		_loadedAssets.Clear();
		if (_bundle != null) {
			_bundle.Unload(unloadAllLoadedObjects: true);
			_bundle = null;
		}
		_loadAttempted = false;
	}

	/// <summary>
	/// Swaps <paramref name="fabricator"/>'s <c>Tier1/State4</c> body mesh for its custom CRT bezel
	/// mesh, hides the replaced vanilla button meshes and colliders, and attaches the dark unpowered glass backing quad.
	/// </summary>
	private static void ApplyMkIOverride(SimpleFabricatorBase fabricator) {
		EnsureLoaded();
		if (!_loadedAssets.TryGetValue(fabricator.PrefabName, out OverrideAssets assets)
			|| assets.BodyMesh == null
			|| assets.MonitorMesh == null) {
			return;
		}

		Transform state4 = fabricator.transform.Find("Tier1/State4");
		if (state4 == null) {
			return;
		}

		// Skip mesh creation if already applied, while still keeping replaced button colliders
		// and DiegeticMonitor visibility synced to the active build tier.
		Transform existingMonitor = state4.Find(MonitorChildName);
		if (existingMonitor != null) {
			SyncMonitorVisibility(fabricator, existingMonitor.gameObject);
			SuppressMkIButtons(state4);
			return;
		}

		MeshFilter bodyFilter = state4.GetComponent<MeshFilter>();
		if (bodyFilter != null) {
			bodyFilter.sharedMesh = assets.BodyMesh;
		}

		SuppressMkIButtons(state4);

		// Mount the unpowered dark glass quad at the exact Blender DiegeticMonitor transform.
		GameObject monGo = new(MonitorChildName, typeof(MeshFilter), typeof(MeshRenderer));
		monGo.transform.SetParent(state4, worldPositionStays: false);
		monGo.transform.localPosition = assets.MonitorPos;
		monGo.transform.localRotation = assets.MonitorRot;
		monGo.transform.localScale = assets.MonitorScale;
		monGo.layer = state4.gameObject.layer;

		monGo.GetComponent<MeshFilter>().sharedMesh = assets.MonitorMesh;
		MeshRenderer monMr = monGo.GetComponent<MeshRenderer>();
		monMr.sharedMaterial = GetOrCreateUnpoweredGlassMaterial();
		monMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		SyncMonitorVisibility(fabricator, monGo);
	}

	/// <summary>
	/// Shows <paramref name="monitorGo"/> only while <paramref name="fabricator"/> is in its
	/// completed Tier 1 build state so it never lingers or hijacks geometry after upgrading to Tier 2.
	/// </summary>
	private static void SyncMonitorVisibility(SimpleFabricatorBase fabricator, GameObject monitorGo) {
		bool show = fabricator.CurrentBuildStateIndex >= 0
			&& fabricator.IsStructureCompleted
			&& fabricator.CurrentBuildState?.ManufactureDat != null
			&& fabricator.CurrentTier == MachineTier.TierOne;
		if (monitorGo.activeSelf != show) {
			monitorGo.SetActive(show);
		}
	}

	/// <summary>
	/// Hides the replaced MkI button meshes via <see cref="Renderer.forceRenderingOff"/> and disables
	/// their colliders so <c>Structure.UpdateStateVisualizer</c> and <c>ThingRenderer</c> cannot revive them.
	/// </summary>
	private static void SuppressMkIButtons(Transform state4) {
		for (int i = 0; i < HiddenMkIButtons.Length; i++) {
			Transform child = state4.Find(HiddenMkIButtons[i]);
			if (child == null) continue;
			if (child.TryGetComponent(out Renderer rend)) {
				rend.forceRenderingOff = true;
			}
			if (child.TryGetComponent(out Collider col)) {
				col.enabled = false;
			}
		}
	}

	/// <summary>
	/// Loads the embedded <c>delightfuldiegetics.assets</c> bundle once and caches all custom printer mesh overrides.
	/// </summary>
	private static void EnsureLoaded() {
		if (_loadAttempted) return;
		_loadAttempted = true;

		_bundle = EmbeddedBundleLoader.LoadEmbedded(
			Assembly.GetExecutingAssembly(),
			BundleName,
			ResourceName
		);
		if (_bundle == null) {
			DelightfulDiegeticsPlugin.Log?.LogWarning("[FabricatorMesh] Embedded delightfuldiegetics.assets bundle not found.");
			return;
		}

		foreach (KeyValuePair<string, string> kvp in PrefabToAssetName) {
			GameObject root = EmbeddedBundleLoader.FindAssetByNames(_bundle, kvp.Value);
			if (root == null) {
				DelightfulDiegeticsPlugin.Log?.LogWarning($"[FabricatorMesh] {kvp.Value} prefab missing from delightfuldiegetics.assets.");
				continue;
			}

			OverrideAssets entry = ExtractAssets(root);
			if (entry.BodyMesh != null && entry.MonitorMesh != null) {
				_loadedAssets[kvp.Key] = entry;
			}
		}

		DelightfulDiegeticsPlugin.Log?.LogInfo(
			$"[FabricatorMesh] Loaded {_loadedAssets.Count}/{PrefabToAssetName.Count} MkI fabricator overrides from delightfuldiegetics.assets."
		);
	}

	/// <summary>
	/// Extracts the largest hull mesh and the <c>DiegeticMonitor</c> quad (with root-relative transform)
	/// from an imported FBX prefab.
	/// </summary>
	private static OverrideAssets ExtractAssets(GameObject root) {
		OverrideAssets entry = new();
		MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(includeInactive: true);
		for (int i = 0; i < filters.Length; i++) {
			MeshFilter mf = filters[i];
			if (mf == null || mf.sharedMesh == null) continue;

			if (mf.gameObject.name == MonitorChildName) {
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

	/// <summary>
	/// Creates a shared dark low-glare glass material for unpowered printer monitors.
	/// </summary>
	private static Material GetOrCreateUnpoweredGlassMaterial() {
		if (_unpoweredGlassMat != null) return _unpoweredGlassMat;

		Shader shader = Shader.Find("Standard");
		if (shader == null) return null;
		_unpoweredGlassMat = new Material(shader) {
			name = "DelightfulDiegetics_UnpoweredMonitorGlass",
			color = new Color(0.04f, 0.045f, 0.055f, 1f)
		};
		_unpoweredGlassMat.SetFloat("_Metallic", 0.15f);
		_unpoweredGlassMat.SetFloat("_Glossiness", 0.72f);
		return _unpoweredGlassMat;
	}
}
