// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Resets per-session state on world teardown and static prefab/asset caches on prefab reload
/// via <see cref="DelightfulDiegeticsPlugin.Lifecycle"/>.
/// </summary>
internal static class LifecyclePatches {
	/// <summary>
	/// Hooks <see cref="WorldManager.ClearWorld"/> to tear down per-session state.
	/// </summary>
	[HarmonyPatch(typeof(WorldManager), nameof(WorldManager.ClearWorld))]
	private static class ClearWorldPatch {
		/// <summary>
		/// Invokes all registered world-clear callbacks.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix() {
			DelightfulDiegeticsPlugin.Lifecycle.RunClearWorld(
				ex => DelightfulDiegeticsPlugin.Log?.LogError($"Error during ClearWorld: {ex}")
			);
		}
	}

	/// <summary>
	/// Hooks <see cref="Prefab.Clear"/> to release generated prefab and image assets.
	/// </summary>
	[HarmonyPatch(typeof(Prefab), nameof(Prefab.Clear))]
	private static class PrefabClearPatch {
		/// <summary>
		/// Invokes all registered prefab-clear callbacks.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix() {
			DelightfulDiegeticsPlugin.Lifecycle.RunClearPrefabs(
				ex => DelightfulDiegeticsPlugin.Log?.LogError($"Error during Prefab.Clear: {ex}")
			);
		}
	}
}
