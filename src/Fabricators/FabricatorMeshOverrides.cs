// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ModKit;
using UnityEngine;
using UnityEngine.Rendering;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Applies custom MkI printer fascia meshes from <see cref="FabricatorMeshAssetCache"/> to legacy
/// button-box survival printers, replacing the chunky button bay with a built-in CRT monitor recess
/// and <c>DiegeticMonitor</c> backing quad.
/// </summary>
internal static class FabricatorMeshOverrides {
	internal const string MonitorChildName = "DiegeticMonitor";

	private static readonly string[] HiddenMkIButtons = {
		"BoxColliderActivateRendererTrigger",
		"BoxColliderButton1RendererTrigger",
		"BoxColliderButton2RendererTrigger",
		"BoxColliderButton3RendererTrigger",
		"ScreenNoShadow",
		"BoxColliderTriggerInfo",
		"BoxColliderTriggerInfo8"
	};

	/// <summary>
	/// Applies custom MkI monitor fascia meshes to <paramref name="fabricator"/> if an override
	/// exists for its prefab and has not yet been applied to this instance.
	/// </summary>
	public static void ApplyIfNeeded(SimpleFabricatorBase fabricator) {
		if (!HasOverride(fabricator)) {
			return;
		}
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
		if (!HasOverride(fabricator)) {
			return;
		}

		Transform state4 = fabricator.transform.Find("Tier1/State4");
		if (state4 == null) {
			return;
		}

		Transform monitor = state4.Find(MonitorChildName);
		if (monitor == null) {
			return;
		}

		SyncMonitorVisibility(fabricator, monitor.gameObject);
		SuppressMkIButtons(state4);
	}

	/// <summary>
	/// Releases cached embedded assets and runtime materials on prefab cache clear or plugin shutdown.
	/// </summary>
	public static void Reset() {
		FabricatorMeshAssetCache.Reset();
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="fabricator"/> is a live non-cursor printer with a custom MkI fascia override.
	/// </summary>
	private static bool HasOverride(SimpleFabricatorBase fabricator) {
		return !GameManager.IsBatchMode
			&& ThingLifetime.IsAlive(fabricator)
			&& !fabricator.IsCursor
			&& FabricatorMeshAssetCache.HasOverrideForPrefab(fabricator.PrefabName);
	}

	/// <summary>
	/// Swaps <paramref name="fabricator"/>'s <c>Tier1/State4</c> body mesh for its custom CRT bezel
	/// mesh, hides the replaced vanilla button meshes and colliders, and attaches the dark unpowered glass backing quad.
	/// </summary>
	private static void ApplyMkIOverride(SimpleFabricatorBase fabricator) {
		if (!FabricatorMeshAssetCache.TryGetAssets(fabricator.PrefabName, out FabricatorOverrideAssets assets)) {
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

		GameObject monGo = CreateMonitorBackingQuad(state4, assets);
		SyncMonitorVisibility(fabricator, monGo);
	}

	/// <summary>Mounts the unpowered dark glass quad at the exact Blender <c>DiegeticMonitor</c> transform.</summary>
	private static GameObject CreateMonitorBackingQuad(Transform state4, FabricatorOverrideAssets assets) {
		GameObject monGo = new(MonitorChildName, typeof(MeshFilter), typeof(MeshRenderer));
		monGo.transform.SetParent(state4, worldPositionStays: false);
		monGo.transform.localPosition = assets.MonitorPos;
		monGo.transform.localRotation = assets.MonitorRot;
		monGo.transform.localScale = assets.MonitorScale;
		monGo.layer = state4.gameObject.layer;

		monGo.GetComponent<MeshFilter>().sharedMesh = assets.MonitorMesh;
		MeshRenderer monMr = monGo.GetComponent<MeshRenderer>();
		monMr.sharedMaterial = FabricatorMeshAssetCache.GetOrCreateUnpoweredGlassMaterial();
		monMr.shadowCastingMode = ShadowCastingMode.Off;
		return monGo;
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
			if (child == null) {
				continue;
			}
			if (child.TryGetComponent(out Renderer rend)) {
				rend.forceRenderingOff = true;
			}
			if (child.TryGetComponent(out Collider col)) {
				col.enabled = false;
			}
		}
	}
}
