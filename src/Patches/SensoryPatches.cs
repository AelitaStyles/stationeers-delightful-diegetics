// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using DelightfulDiegetics.Sensory;
using HarmonyLib;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Harmony patches coordinating vanilla respiratory state with the 4-channel sensory audio system:
/// prevents empty hunger/thirst bars and mild cold from triggering endless frantic panting,
/// engages evaporative panting in high heat, and arbitrates single-airway vocal reflexes.
/// </summary>
internal static class SensoryPatches {
	private static float _savedPreTickStress;
	private static bool _hadRealStressTrigger;
	private static bool _insideBreathingTick;

	/// <summary>
	/// Prevents vanilla <c>Human.UpdateBreathingAudio</c> from pegging <c>Stress = 1</c> every frame
	/// solely because <c>Nutrition &lt;= 0</c> or <c>Hydration &lt;= 0</c> while sensory audio is active,
	/// preserving genuine trauma, lung damage, lava, stun, and critical near-death stress.
	/// </summary>
	[HarmonyPatch(typeof(Human), "UpdateBreathingAudio")]
	private static class CalmMetabolicStressPatch {
		/// <summary>
		/// Captures pre-tick stress and checks whether an acute non-metabolic stressor is present.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix(Human __instance) {
			_insideBreathingTick = false;
			_hadRealStressTrigger = true;
			if (GameManager.IsBatchMode || SensoryApi.IsYieldedToExternalHost || !DiegeticsConfig.EffectiveSensoryAudio) return;
			if (__instance == null || !ReferenceEquals(__instance, InventoryManager.ParentHuman)) return;
			if (__instance.SpeciesClass == SpeciesClass.Robot || __instance.State != EntityState.Alive) return;

			_insideBreathingTick = true;
			_savedPreTickStress = __instance.Stress;
			bool lungDamaged = __instance.OrganLungs != null
				&& __instance.OrganLungs.DamageEfficiency < __instance._lungsLastDamageEfficiency;
			bool stunned = __instance.DamageState != null && __instance.DamageState.Stun > 0f;
			bool criticalHealth = __instance.DamageState != null && __instance.DamageState.TotalRatio > 0.70f;

			_hadRealStressTrigger = CameraController.AlreadyLavaCam || lungDamaged || stunned || criticalHealth;
		}

		/// <summary>
		/// Restores natural stress decay on frames where <c>PlayBreathAudio</c> did not run if empty
		/// nutrition/hydration was the only reason vanilla pegged <c>Stress = 1</c>.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Human __instance) {
			RestoreFalseMetabolicStress(__instance);
		}

		/// <summary>
		/// Clears the breathing-tick flag even if the patched method throws.
		/// </summary>
		[HarmonyFinalizer]
		private static Exception Finalizer(Exception __exception) {
			_insideBreathingTick = false;
			return __exception;
		}
	}

	/// <summary>
	/// Refines <see cref="Human.UpdateBreathingState"/> for realistic species thermal physiology:
	/// demotes vanilla's <c>&lt; -10 °C</c> cold-panting when cold is the sole trigger (so Humans
	/// breathe tensely between shivers and Zrilians stay calm in torpor), while engaging
	/// <see cref="BreathingState.Stressed"/> earlier in genuine heatstroke.
	/// </summary>
	[HarmonyPatch(typeof(Human), "UpdateBreathingState")]
	private static class RealisticThermalBreathingPatch {
		/// <summary>
		/// Clears false starvation/thirst stress right before <c>UpdateBreathingState</c> evaluates <c>Stress</c>.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix(Human __instance) {
			RestoreFalseMetabolicStress(__instance);
		}

		/// <summary>
		/// Adjusts <see cref="Human.BreathingState"/> for cold shivering/torpor vs heatstroke panting
		/// without touching emergency airway states (<c>NoAir</c>, <c>FirstBreath</c>, <c>Toxin</c>, <c>LowPressure</c>).
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Human __instance) {
			if (GameManager.IsBatchMode || SensoryApi.IsYieldedToExternalHost || !DiegeticsConfig.EffectiveSensoryAudio) return;
			if (__instance == null || !ReferenceEquals(__instance, InventoryManager.ParentHuman)) return;
			if (__instance.SpeciesClass == SpeciesClass.Robot || __instance.State != EntityState.Alive) return;

			BreathingState state = __instance.BreathingState;
			if (state is BreathingState.NoAir or BreathingState.FirstBreath or BreathingState.Toxin or BreathingState.LowPressure) {
				return;
			}

			bool sealedHelmet = PlayerStateHelper.GetClosedEvaHelmet(__instance) != null;
			if (!PlayerStateHelper.TryGetEffectiveTemperatureC(__instance, sealedHelmet, out float tempC)) {
				return;
			}

			bool isZrilian = __instance.SpeciesClass == SpeciesClass.Zrilian;
			float hotThresh = isZrilian ? 62f : 46f;

			// If vanilla forced Stressed solely due to < -10 °C cold (no heat, no acute stress, no overpressure),
			// step back to Exertion/Relaxed so Humans shiver cleanly and Zrilians enter calm cold brumation.
			if (state == BreathingState.Stressed) {
				bool overpressure = __instance.BreathingAtmosphere != null
					&& __instance.BreathingAtmosphere.PressureGassesAndLiquids > Chemistry.Limits.PressureMaximumSafe;
				bool genuineHyperventilation = tempC > hotThresh || __instance.Stress > 0.1f || overpressure;
				if (!genuineHyperventilation) {
					__instance.BreathingState = __instance.Exertion >= 0.7f
						? BreathingState.Exertion
						: BreathingState.Relaxed;
				}
				return;
			}

			if (tempC > hotThresh
				&& state is BreathingState.Relaxed or BreathingState.Exertion or BreathingState.ToExertion or BreathingState.ToRelaxed) {
				__instance.BreathingState = BreathingState.Stressed;
			}
		}
	}

	/// <summary>
	/// Single-airway gate on <see cref="Human.PlayBreathAudio"/>: holds off vanilla breath clips while
	/// a Channel 1 vocal cue or post-cue recovery pause is active, and hands the airway to queued
	/// cough/shiver reflexes cleanly at the end of an exhale cycle.
	/// </summary>
	[HarmonyPatch(typeof(Human), "PlayBreathAudio")]
	private static class VocalTractArbiterPatch {
		/// <summary>
		/// Arbitrates between vanilla breathing and active/queued Channel 1 vocal cues.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(Human __instance) {
			if (GameManager.IsBatchMode || SensoryApi.IsYieldedToExternalHost || __instance == null || !ReferenceEquals(__instance, InventoryManager.ParentHuman)) {
				return true;
			}
			if (SensoryAudioController.ShouldHoldBreathAudio) {
				return false;
			}
			if (SensoryAudioController.TryConsumePendingVocalCue(__instance)) {
				return false;
			}
			return true;
		}
	}

	/// <summary>
	/// Restores decayed pre-tick stress when empty hunger/hydration was the sole cause of vanilla's <c>Stress = 1</c>.
	/// </summary>
	private static void RestoreFalseMetabolicStress(Human human) {
		if (!_insideBreathingTick || _hadRealStressTrigger || GameManager.IsBatchMode || !DiegeticsConfig.EffectiveSensoryAudio) return;
		if (human == null || !ReferenceEquals(human, InventoryManager.ParentHuman)) return;
		if (human.SpeciesClass == SpeciesClass.Robot || human.State != EntityState.Alive) return;
		if (human.Nutrition <= 0f || human.Hydration <= 0f) {
			human.Stress = Mathf.Clamp01(_savedPreTickStress - 0.1f * Time.deltaTime);
		}
	}
}
