// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Analysers;
using HarmonyLib;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Registers <see cref="CableAnalyser"/> and <see cref="PipeAnalysizer"/> devices with
/// <see cref="AnalyserScreenManager"/> and suppresses redundant 2D telemetry tooltips
/// when <see cref="DiegeticsConfig.ShouldHideAnalyserTooltips"/> is active.
/// </summary>
[HarmonyPatch]
internal static class AnalyserPatches {
	/// <summary>Registers newly placed analysers once their world registration completes.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnRegistered))]
	[HarmonyPostfix]
	private static void ThingOnRegisteredPostfix(Thing __instance) => TryRegisterAnalyser(__instance);

	/// <summary>Registers loaded analysers once world deserialisation completes.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void ThingOnFinishedLoadPostfix(Thing __instance) => TryRegisterAnalyser(__instance);

	/// <summary>Unregisters destroyed or deconstructed analysers so their LCD screens tear down cleanly.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.OnDestroy))]
	[HarmonyPrefix]
	private static void StructureOnDestroyPrefix(Structure __instance) {
		if (GameManager.IsBatchMode) return;
		if (__instance is CableAnalyser or PipeAnalysizer) {
			AnalyserScreenManager.Unregister((Device)__instance);
		}
	}

	/// <summary>Hides redundant extended power telemetry on <see cref="CableAnalyser"/> hover tooltips when configured.</summary>
	[HarmonyPatch(typeof(CableAnalyser), nameof(CableAnalyser.GetPassiveTooltip))]
	[HarmonyPostfix]
	private static void CableAnalyserTooltipPostfix(CableAnalyser __instance, Collider hitCollider, ref PassiveTooltip __result) {
		if (GameManager.IsBatchMode || __instance == null || !DiegeticsConfig.ShouldHideAnalyserTooltips) {
			return;
		}
		if (hitCollider == __instance.InfoCollider) {
			__result.Extended = string.Empty;
		}
	}

	/// <summary>Hides redundant extended pipe telemetry on <see cref="PipeAnalysizer"/> hover tooltips when configured.</summary>
	[HarmonyPatch(typeof(PipeAnalysizer), nameof(PipeAnalysizer.GetPassiveTooltip))]
	[HarmonyPostfix]
	private static void PipeAnalysizerTooltipPostfix(PipeAnalysizer __instance, Collider hitCollider, ref PassiveTooltip __result) {
		if (GameManager.IsBatchMode || __instance == null || !DiegeticsConfig.ShouldHideAnalyserTooltips) {
			return;
		}
		if (hitCollider != null && hitCollider.transform == __instance.ThingTransform) {
			__result.Extended = string.Empty;
		}
	}

	/// <summary>Registers <paramref name="thing"/> with <see cref="AnalyserScreenManager"/> if it is a cable or pipe analyser.</summary>
	private static void TryRegisterAnalyser(Thing thing) {
		if (GameManager.IsBatchMode || thing == null || thing.IsCursor) return;
		if (thing is CableAnalyser or PipeAnalysizer) {
			AnalyserScreenManager.Register((Device)thing);
		}
	}
}
