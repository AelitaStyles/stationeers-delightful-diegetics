// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Updates species-appropriate HUD icons and Biometrics/Diagnostics pip rows for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal static class VisorBiometricsPipsUpdater {
	/// <summary>
	/// Swaps species-appropriate icons and section headers when the player's species changes.
	/// Returns <c>true</c> if the species changed and icons were updated.
	/// </summary>
	public static bool ApplySpeciesIconsIfChanged(VisorHudBuilder.HudElements ui, Human human, ref SpeciesClass appliedSpecies) {
		if (!human.IsAlive() || ui == null) return false;
		SpeciesClass species = human.SpeciesClass;
		if (species == appliedSpecies) return false;
		appliedSpecies = species;

		bool isZrilian = species == SpeciesClass.Zrilian;
		bool isRobot = species == SpeciesClass.Robot;

		if (ui.BiometricsHeader != null) {
			ui.BiometricsHeader.text = isRobot ? "DIAGNOSTICS" : "BIOMETRICS";
		}
		ApplyGasTankIcons(ui, isZrilian);
		ApplyBiometricsRowIcons(ui, isRobot);
		return true;
	}

	/// <summary>
	/// Updates the single-line Biometrics/Diagnostics row (Food/Water pips or Droid Battery/Chassis pips).
	/// </summary>
	public static void UpdateBiometricsTelemetry(
		VisorHudBuilder.HudElements ui,
		Human human,
		bool isCalibrating,
		float lampTestRatio
	) {
		if (!human.IsAlive()) return;

		ui.FoodItem.Root.SetActive(true);
		ui.WaterItem.Root.SetActive(true);

		if (isCalibrating) {
			ui.FoodItem.SetPips(lampTestRatio, VisorHudBuilder.AmberPrimary);
			ui.WaterItem.SetPips(lampTestRatio, VisorHudBuilder.AmberPrimary);
			return;
		}

		if (human.SpeciesClass == SpeciesClass.Robot) {
			UpdateRobotPips(ui, human);
			return;
		}

		UpdateOrganicPips(ui, human);
	}

	private static void ApplyGasTankIcons(VisorHudBuilder.HudElements ui, bool isZrilian) {
		ui.AirItem?.SetIcon(isZrilian ? VisorIconSprites.AirH2 : VisorIconSprites.AirO2, opticalHeight: 15.5f);
		ui.WasteItem?.SetIcon(
			isZrilian ? VisorIconSprites.WasteN2O : VisorIconSprites.WasteCO2,
			opticalHeight: isZrilian ? 15.0f : 16.5f
		);
	}

	private static void ApplyBiometricsRowIcons(VisorHudBuilder.HudElements ui, bool isRobot) {
		if (isRobot) {
			ui.FoodItem?.SetIcon(VisorIconSprites.Battery, opticalHeight: 14.5f, minSlotWidth: 15.5f);
			ui.WaterItem?.SetIcon(VisorIconSprites.LogicChip, opticalHeight: 15.5f, minSlotWidth: 15.5f);
		} else {
			ui.FoodItem?.SetIcon(VisorIconSprites.Food, opticalHeight: 15.0f, minSlotWidth: 13.0f);
			ui.WaterItem?.SetIcon(VisorIconSprites.Water, opticalHeight: 13.0f, minSlotWidth: 13.0f);
		}
	}

	private static void UpdateRobotPips(VisorHudBuilder.HudElements ui, Human human) {
		float damageRatio = PlayerStateHelper.GetPeakOrganDamageRatio(human);
		float robotBat = human.RobotBattery.IsAlive() ? Mathf.Clamp01(human.RobotBattery.PowerRatio) : 0f;
		bool usingAux = PlayerStateHelper.IsUsingHandheldAuxBattery(human);
		Color batCol = ResolveRobotBatteryColor(robotBat, usingAux);
		Color chCol = VisorFormatting.HighThresholdColor(damageRatio, 0.50f, 0.05f, VisorHudBuilder.AmberPrimary);

		ui.FoodItem.SetPips(robotBat, batCol);
		ui.WaterItem.SetPips(1f - damageRatio, chCol);
	}

	private static Color ResolveRobotBatteryColor(float robotBat, bool usingAux) {
		if (robotBat < 0.10f) return VisorHudBuilder.CriticalRed;
		if (robotBat < 0.25f || usingAux) return VisorHudBuilder.WarningOrange;
		return VisorHudBuilder.AmberPrimary;
	}

	private static void UpdateOrganicPips(VisorHudBuilder.HudElements ui, Human human) {
		float foodRatio = Mathf.Clamp01(human.NutritionRatio);
		float waterRatio = Mathf.Clamp01(human.HydrationRatio);
		ui.FoodItem.SetPips(foodRatio, VisorFormatting.LowThresholdColor(foodRatio, 0.15f, 0.30f, VisorHudBuilder.AmberPrimary));
		ui.WaterItem.SetPips(waterRatio, VisorFormatting.LowThresholdColor(waterRatio, 0.15f, 0.30f, VisorHudBuilder.AmberPrimary));
	}
}
