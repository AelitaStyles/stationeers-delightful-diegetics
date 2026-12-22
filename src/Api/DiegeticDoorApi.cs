// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using DelightfulDiegetics.Doors;
using UnityEngine;

namespace DelightfulDiegetics.Api;

/// <summary>
/// Public cross-mod API allowing external mods (such as <c>CozyLiving</c>) to register custom
/// door prefabs for Delightful Diegetics' dual-sided WorldSpace door displays and custom
/// frame/bezel mesh overrides without a hard assembly dependency.
/// </summary>
public static class DiegeticDoorApi {
	/// <summary>
	/// Registers <paramref name="prefabName"/> to receive Delightful Diegetics' frame/bezel mesh
	/// override and dual-sided WorldSpace door screens from a GLB model hierarchy supplied by
	/// <paramref name="modelLoader"/>. Safe to call in any load order and persists across
	/// <c>Prefab.Clear</c>.
	/// </summary>
	public static bool RegisterDoorOverride(
		string prefabName,
		Func<GameObject> modelLoader,
		string frameNodeName = "StructureCompositeDoor",
		string frameChildPath = null,
		string brokenNodeName = null,
		string brokenChildPath = null
	) => DoorMeshAssetCache.RegisterExternalOverride(
		prefabName,
		modelLoader,
		frameNodeName,
		frameChildPath,
		brokenNodeName,
		brokenChildPath
	);

	/// <summary>Removes a previously registered external door override.</summary>
	public static bool UnregisterDoorOverride(string prefabName) =>
		DoorMeshAssetCache.UnregisterExternalOverride(prefabName);
}
