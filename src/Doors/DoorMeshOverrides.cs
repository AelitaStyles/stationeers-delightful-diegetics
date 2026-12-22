// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using UnityEngine.Rendering;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Replaces vanilla door frame meshes with the custom embedded door models (featuring tall dual-side
/// diegetic display bezels) while preserving animated sliding panels, spray-painting via
/// <see cref="ThingRenderer"/>, status lights, and Signage <c>DoorLabels</c>.
/// </summary>
internal static class DoorMeshOverrides {
	internal const string DisplaysChildName = "DiegeticDisplays";

	private static readonly string[] HiddenVanillaKeypadColliders = {
		"BoxColliderTriggerOpen1",
		"BoxColliderTriggerOpen2"
	};

	/// <summary>Applies custom door frame and display bezel meshes to <paramref name="door"/> if supported.</summary>
	public static void ApplyIfNeeded(Door door) {
		if (!HasOverride(door) || !DoorMeshAssetCache.TryGetAssets(door.PrefabName, out DoorOverrideAssets assets)) {
			return;
		}

		Transform frameTf = ResolveFrameTransform(door, assets);
		if (frameTf == null) {
			return;
		}

		Transform existingDisplays = frameTf.Find(DisplaysChildName);
		if (existingDisplays != null) {
			SyncDisplaysVisibility(door, existingDisplays.gameObject);
			SuppressVanillaKeypad(door);
			return;
		}

		SwapFrameMeshes(door, frameTf, assets);
		GameObject displaysGo = CreateDisplaysObject(door, frameTf, assets);
		SyncDisplaysVisibility(door, displaysGo);
		SuppressVanillaKeypad(door);
	}

	/// <summary>
	/// Re-enforces hidden vanilla keypad meshes/colliders and bezel visibility after
	/// <see cref="Structure.UpdateStateVisualizer"/> runs.
	/// </summary>
	public static void EnforceOverrides(Door door) {
		if (!HasOverride(door) || !DoorMeshAssetCache.TryGetAssets(door.PrefabName, out DoorOverrideAssets assets)) {
			return;
		}

		Transform frameTf = ResolveFrameTransform(door, assets);
		if (frameTf == null) {
			return;
		}

		Transform displaysTf = frameTf.Find(DisplaysChildName);
		if (displaysTf == null) {
			ApplyIfNeeded(door);
			return;
		}

		SyncDisplaysVisibility(door, displaysTf.gameObject);
		SuppressVanillaKeypad(door);
	}

	/// <summary>Resolves the frame transform to which screen poses are relative.</summary>
	public static Transform ResolveFrameTransform(Door door, DoorOverrideAssets assets) {
		Transform result = null;
		if (door != null && assets != null) {
			result = string.IsNullOrEmpty(assets.FrameChildPath)
				? door.transform
				: door.transform.Find(assets.FrameChildPath);
		}
		return result;
	}

	/// <summary>Releases cached embedded assets, ISO icons, and runtime materials on prefab clear or shutdown.</summary>
	public static void Reset() {
		DoorMeshAssetCache.Reset();
		DoorIsoIconTextures.Reset();
	}

	/// <summary>Returns <c>true</c> when <paramref name="door"/> is a live non-cursor door with a registered model override.</summary>
	private static bool HasOverride(Door door) =>
		!GameManager.IsBatchMode
		&& ThingLifetime.IsAlive(door)
		&& !door.IsCursor
		&& DoorMeshAssetCache.HasOverrideForPrefab(door.PrefabName);

	/// <summary>Swaps the completed and optional broken frame meshes on both <see cref="MeshFilter"/> and <see cref="ThingRenderer"/>.</summary>
	private static void SwapFrameMeshes(Door door, Transform frameTf, DoorOverrideAssets assets) {
		PrefabMeshOverrideHelper.SwapRendererMesh(door, frameTf, assets.FrameMesh);

		if (assets.BrokenMesh != null && !string.IsNullOrEmpty(assets.BrokenChildPath)) {
			PrefabMeshOverrideHelper.SwapRendererMesh(door, door.transform.Find(assets.BrokenChildPath), assets.BrokenMesh);
		}
	}

	/// <summary>Creates the dual-side display bezel child object and registers its <see cref="ThingRenderer"/> for spray-painting.</summary>
	private static GameObject CreateDisplaysObject(Door door, Transform frameTf, DoorOverrideAssets assets) {
		GameObject displaysGo = new(DisplaysChildName, typeof(MeshFilter), typeof(MeshRenderer));
		displaysGo.transform.SetParent(frameTf, worldPositionStays: false);
		displaysGo.transform.localPosition = assets.DisplaysPos;
		displaysGo.transform.localRotation = assets.DisplaysRot;
		displaysGo.transform.localScale = assets.DisplaysScale;
		displaysGo.layer = frameTf.gameObject.layer;

		displaysGo.GetComponent<MeshFilter>().sharedMesh = assets.DisplaysMesh;
		MeshRenderer mr = displaysGo.GetComponent<MeshRenderer>();
		mr.sharedMaterials = BuildDisplaysMaterials(frameTf, assets);
		mr.shadowCastingMode = ShadowCastingMode.Off;

		int glassSubmesh = assets.DisplaySubmeshIndex;
		PrefabMeshOverrideHelper.RegisterPaintableRenderer(door, mr, i => i != glassSubmesh);
		return displaysGo;
	}

	/// <summary>Builds the submesh material array combining the door frame's paintable material with dark display glass.</summary>
	private static Material[] BuildDisplaysMaterials(Transform frameTf, DoorOverrideAssets assets) {
		int subCount = Mathf.Max(1, assets.DisplaysMesh.subMeshCount);
		Material[] frameMats = frameTf.GetComponent<MeshRenderer>()?.sharedMaterials;
		Material glassMat = DoorMeshAssetCache.GetOrCreateUnpoweredGlassMaterial();
		Material[] mats = new Material[subCount];

		for (int i = 0; i < subCount; i++) {
			if (i == assets.DisplaySubmeshIndex) {
				mats[i] = glassMat;
			} else if (frameMats != null && i < frameMats.Length && frameMats[i] != null) {
				mats[i] = frameMats[i];
			} else if (frameMats != null && frameMats.Length > 0) {
				mats[i] = frameMats[0];
			} else {
				mats[i] = glassMat;
			}
		}

		return mats;
	}

	/// <summary>Shows the custom display bezel only while <paramref name="door"/> is in its completed build state.</summary>
	private static void SyncDisplaysVisibility(Door door, GameObject displaysGo) {
		bool show = door.CurrentBuildStateIndex >= 0 && door.IsStructureCompleted;
		if (displaysGo.activeSelf != show) {
			displaysGo.SetActive(show);
		}
		MeshRenderer mr = displaysGo.GetComponent<MeshRenderer>();
		ThingRenderer tr = mr != null ? PrefabRegistryHelper.FindThingRenderer(door, mr) : null;
		if (tr != null && tr.Enabled != show) {
			tr.Enabled = show;
		}
	}

	/// <summary>Hides the vanilla keypad display mesh and disables its trigger colliders on completed doors.</summary>
	private static void SuppressVanillaKeypad(Door door) {
		Transform vanillaDisplay = door.transform.Find("Display");
		if (vanillaDisplay != null && vanillaDisplay.TryGetComponent(out Renderer rend)) {
			rend.forceRenderingOff = true;
		}

		bool completed = door.CurrentBuildStateIndex >= 0 && door.IsStructureCompleted;
		if (!completed) {
			return;
		}

		for (int i = 0; i < HiddenVanillaKeypadColliders.Length; i++) {
			Transform colTf = door.transform.Find(HiddenVanillaKeypadColliders[i]);
			if (colTf != null && colTf.TryGetComponent(out Collider col)) {
				col.enabled = false;
			}
		}

		if (door.InteractOpen?.Collider != null) {
			door.InteractOpen.Collider.enabled = false;
		}
	}
}
