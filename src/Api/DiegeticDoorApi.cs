// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Doors;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Api;

/// <summary>
/// Public cross-mod API allowing external mods to register custom door prefabs for Delightful
/// Diegetics' dual-sided WorldSpace door displays and custom portrait door controller pages
/// without a hard assembly dependency.
/// </summary>
public static class DiegeticDoorApi {
	internal readonly struct CustomDoorSideState {
		public readonly string StateText;
		public readonly float GaugeFill;
		public readonly int GaugeVariant;
		public readonly string PadTitle;
		public readonly int PadVariant;
		public readonly bool PadInteractable;
		public readonly int PadIcon;
		public readonly Texture2D CustomIcon;

		public CustomDoorSideState(
			string stateText,
			float gaugeFill,
			int gaugeVariant,
			string padTitle,
			int padVariant,
			bool padInteractable,
			int padIcon,
			Texture2D customIcon
		) {
			StateText = stateText ?? string.Empty;
			GaugeFill = gaugeFill;
			GaugeVariant = gaugeVariant;
			PadTitle = padTitle ?? string.Empty;
			PadVariant = padVariant;
			PadInteractable = padInteractable;
			PadIcon = padIcon;
			CustomIcon = customIcon;
		}
	}

	internal sealed class CustomDoorControllerProvider {
		public readonly string ProviderId;
		public readonly Func<Door, bool> IsControlled;
		public readonly Func<Door, bool> IsControllerPowered;
		public readonly Func<Door, bool, (string, float, int, string, int, bool, int, Texture2D)> DescribeSide;
		public readonly Func<Door, bool, string> OnPrimaryClick;

		public CustomDoorControllerProvider(
			string providerId,
			Func<Door, bool> isControlled,
			Func<Door, bool> isControllerPowered,
			Func<Door, bool, (string, float, int, string, int, bool, int, Texture2D)> describeSide,
			Func<Door, bool, string> onPrimaryClick
		) {
			ProviderId = providerId;
			IsControlled = isControlled;
			IsControllerPowered = isControllerPowered;
			DescribeSide = describeSide;
			OnPrimaryClick = onPrimaryClick;
		}

		public CustomDoorSideState QuerySide(Door door, bool isInside) {
			var r = DescribeSide(door, isInside);
			return new CustomDoorSideState(r.Item1, r.Item2, r.Item3, r.Item4, r.Item5, r.Item6, r.Item7, r.Item8);
		}
	}

	private static readonly List<CustomDoorControllerProvider> CustomControllers = new();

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

	/// <summary>
	/// Registers a custom portrait door controller provider (for example a Security Scanner checkpoint)
	/// using only BCL/Unity/Stationeers types for reflection-friendly soft compatibility.
	/// </summary>
	public static void RegisterCustomDoorController(
		string providerId,
		Func<Door, bool> isControlled,
		Func<Door, bool> isControllerPowered,
		Func<Door, bool, (string, float, int, string, int, bool, int, Texture2D)> describeSide,
		Func<Door, bool, string> onPrimaryClick
	) {
		if (string.IsNullOrEmpty(providerId) || isControlled == null || describeSide == null) {
			return;
		}
		UnregisterCustomDoorController(providerId);
		CustomControllers.Add(new CustomDoorControllerProvider(
			providerId, isControlled, isControllerPowered, describeSide, onPrimaryClick));
	}

	/// <summary>Unregisters a previously registered custom door controller provider.</summary>
	public static void UnregisterCustomDoorController(string providerId) {
		if (string.IsNullOrEmpty(providerId)) {
			return;
		}
		for (int i = CustomControllers.Count - 1; i >= 0; i--) {
			if (string.Equals(CustomControllers[i].ProviderId, providerId, StringComparison.Ordinal)) {
				CustomControllers.RemoveAt(i);
			}
		}
	}

	/// <summary>Resolves the first registered custom controller currently governing <paramref name="door"/>, or <c>null</c>.</summary>
	internal static CustomDoorControllerProvider ResolveCustomController(Door door) {
		if (!ThingLifetime.IsAlive(door) || CustomControllers.Count == 0) {
			return null;
		}
		for (int i = 0; i < CustomControllers.Count; i++) {
			CustomDoorControllerProvider provider = CustomControllers[i];
			if (provider.IsControlled(door)) {
				return provider;
			}
		}
		return null;
	}
}
