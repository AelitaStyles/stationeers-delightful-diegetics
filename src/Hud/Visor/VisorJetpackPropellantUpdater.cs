// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Updates jetpack thrust/propellant readouts and empty-jetpack activation detection
/// for <see cref="VisorFlightHudUpdater"/>.
/// </summary>
internal static class VisorJetpackPropellantUpdater {
	/// <summary>Returns <c>true</c> if the player is wearing an attached jetpack with no usable propellant or power.</summary>
	public static bool TryGetEmptyJetpack(Human human, bool systemsActive, out Jetpack jetpack) {
		jetpack = null;
		if (!systemsActive || !human.IsAlive() || !human.TryGetJetpack(out jetpack) || !jetpack.IsAlive()) {
			return false;
		}
		return IsJetpackEmpty(jetpack);
	}

	/// <summary>Updates the right-hand jetpack thrust and propellant bar/readout.</summary>
	public static void UpdateThrustAndPropellant(VisorHudBuilder.HudElements ui, Human human, Jetpack jetpack) {
		float heightEff = human.MovementController != null ? Mathf.Clamp01(human.MovementController.HeightEfficiency) : 1f;
		float thrustRatio = Mathf.Clamp01(jetpack.OutputSetting * heightEff);
		UpdateThrustLabel(ui, thrustRatio, heightEff);

		(string propLabel, Color propCol) = ResolvePropellantStatus(jetpack);
		ApplyPropellantUi(ui, thrustRatio, propLabel, propCol);
	}

	private static bool IsJetpackEmpty(Jetpack jetpack) {
		if (!jetpack.IsAlive()) return false;
		if (jetpack.IsGasPowered) {
			return !TryGetGasCanisterPressure(jetpack, out float kPa) || kPa < 50f;
		}
		if (jetpack is JetpackElectric elecJet) {
			return !PlayerStateHelper.HasBatteryCharge(elecJet.Battery);
		}
		return !jetpack.HasPropellent;
	}

	private static bool TryGetGasCanisterPressure(Jetpack jetpack, out float kPa) {
		kPa = 0f;
		if (jetpack.PropellentSlot == null
			|| !jetpack.PropellentSlot.Contains(out GasCanister propCan)
			|| !propCan.IsAlive()
			|| propCan.InternalAtmosphere == null) {
			return false;
		}
		kPa = propCan.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
		return true;
	}

	private static void UpdateThrustLabel(VisorHudBuilder.HudElements ui, float thrustRatio, float heightEff) {
		if (ui.FlightThrustText == null) return;
		string nextThrust = $"{Mathf.RoundToInt(thrustRatio * 100f)}%";
		if (ui.FlightThrustText.text != nextThrust) ui.FlightThrustText.text = nextThrust;
		ui.FlightThrustText.color = heightEff < 0.55f ? VisorHudBuilder.WarningOrange : VisorHudBuilder.AmberPrimary;
	}

	private static (string Label, Color Color) ResolvePropellantStatus(Jetpack jetpack) {
		if (jetpack.IsGasPowered) return ResolveGasPropellant(jetpack);
		if (jetpack is JetpackElectric elecJet && elecJet.Battery.IsAlive()) return ResolveElectricPropellant(elecJet);
		return ("--", VisorHudBuilder.AmberPrimary);
	}

	private static (string Label, Color Color) ResolveGasPropellant(Jetpack jetpack) {
		if (!TryGetGasCanisterPressure(jetpack, out float kPa)) {
			return ("EMPTY", VisorHudBuilder.CriticalRed);
		}
		Color propCol = VisorFormatting.LowThresholdColor(kPa, 500f, 1500f, VisorHudBuilder.AmberPrimary);
		Color propTextCol = propCol != VisorHudBuilder.AmberPrimary ? propCol : VisorHudBuilder.AmberSecondary;
		string label = VisorFormatting.FormatValueWithUnit($"{kPa * 0.001f:0.0}", "MPa", propTextCol, unitSizePct: 82);
		return (label, propCol);
	}

	private static (string Label, Color Color) ResolveElectricPropellant(JetpackElectric elecJet) {
		float batRatio = PlayerStateHelper.GetBatteryChargeRatio(elecJet.Battery);
		Color propCol = VisorFormatting.LowThresholdColor(batRatio, 0.10f, 0.25f, VisorHudBuilder.AmberPrimary);
		return ($"{Mathf.RoundToInt(batRatio * 100f)}%", propCol);
	}

	private static void ApplyPropellantUi(VisorHudBuilder.HudElements ui, float thrustRatio, string propLabel, Color propCol) {
		if (ui.FlightPropFill != null) {
			ui.FlightPropFill.sizeDelta = new Vector2(3.5f, Mathf.Max(1f, VisorHudBuilder.FlightRailHeight * thrustRatio));
		}
		if (ui.FlightPropFillImage != null) ui.FlightPropFillImage.color = propCol;
		if (ui.FlightThrusterIcon != null) ui.FlightThrusterIcon.color = propCol;
		if (ui.FlightPropText != null) {
			if (ui.FlightPropText.text != propLabel) ui.FlightPropText.text = propLabel;
			ui.FlightPropText.color = propCol != VisorHudBuilder.AmberPrimary ? propCol : VisorHudBuilder.AmberSecondary;
		}
	}
}
