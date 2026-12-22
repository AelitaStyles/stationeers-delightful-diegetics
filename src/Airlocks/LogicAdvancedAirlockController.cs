// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Headless Advanced Airlock Controller logic unit (dual interior/exterior vents with configurable
/// target pressures on both sides).
/// </summary>
public sealed class LogicAdvancedAirlockController : LogicAirlockControllerBase {
	private static readonly double[] PressurePresetsKpa = { 0.0, 20.0, 50.0, 80.0, 101.325 };

	/// <inheritdoc />
	protected override bool IsAdvancedMode => true;

	/// <inheritdoc />
	public override DelayedActionInstance InteractWith(Interactable interactable, Interaction interaction, bool doAction = true) {
		return interactable.Action switch {
			InteractableType.Button1 => HandleDeviceScrew(interactable, interaction, doAction, InteriorDoor, SetInteriorDoor, allowClear: true),
			InteractableType.Button2 => HandleDeviceScrew(interactable, interaction, doAction, ExteriorDoor, SetExteriorDoor, allowClear: true),
			InteractableType.Button3 => HandleDeviceScrew<Device>(interactable, interaction, doAction, PrimaryVent as Device, SetPrimaryVent, allowClear: true, d => d is IPoweredVent),
			InteractableType.Button4 => HandleDeviceScrew<Device>(interactable, interaction, doAction, SecondaryVent as Device, SetSecondaryVent, allowClear: true, d => d is IPoweredVent),
			InteractableType.Button5 => HandleDeviceScrew(interactable, interaction, doAction, ChamberSensor, SetSensor, allowClear: true),
			InteractableType.Button6 => HandleDeviceScrew(interactable, interaction, doAction, WarningLight, SetWarningLight, allowClear: true),
			InteractableType.Button7 => HandlePressureScrew(interactable, interaction, doAction, isInterior: true),
			InteractableType.Button8 => HandlePressureScrew(interactable, interaction, doAction, isInterior: false),
			_ => base.InteractWith(interactable, interaction, doAction)
		};
	}

	/// <inheritdoc />
	public override string GetContextualName(Interactable interactable) {
		return interactable.Action switch {
			InteractableType.Button1 => InteriorDoor != null ? $"Interior: {InteriorDoor.DisplayName}" : "Interior Door",
			InteractableType.Button2 => ExteriorDoor != null ? $"Exterior: {ExteriorDoor.DisplayName}" : "Exterior Door",
			InteractableType.Button3 => PrimaryVent is Device v1 ? $"Int Vent: {v1.DisplayName}" : "Interior Vent",
			InteractableType.Button4 => SecondaryVent is Device v2 ? $"Ext Vent: {v2.DisplayName}" : "Exterior Vent",
			InteractableType.Button5 => ChamberSensor != null ? $"Sensor: {ChamberSensor.DisplayName}" : "Gas Sensor",
			InteractableType.Button6 => WarningLight != null ? $"Light: {WarningLight.DisplayName}" : "Warning Light",
			InteractableType.Button7 => string.Format(CultureInfo.InvariantCulture, "Interior: {0:0.#} kPa", TargetInteriorKpa),
			InteractableType.Button8 => string.Format(CultureInfo.InvariantCulture, "Exterior: {0:0.#} kPa", TargetExteriorKpa),
			_ => base.GetContextualName(interactable)
		};
	}

	/// <summary>Cycles the interior or exterior target pressure preset when turned with a screwdriver.</summary>
	private DelayedActionInstance HandlePressureScrew(
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		bool isInterior
	) {
		DelayedActionInstance result = new() {
			Duration = 0f,
			ActionMessage = interactable.ContextualName
		};
		if (interaction.SourceSlot?.Get() is not Screwdriver) {
			return result.Fail(GameStrings.RequiresScrewdriver);
		}

		double current = isInterior ? TargetInteriorKpa : TargetExteriorKpa;
		double next = NextPressurePreset(current, interaction.AltKey);
		result.AppendStateMessage(
			GameStrings.GlobalChangeSettingTo,
			string.Format(CultureInfo.InvariantCulture, "{0:0.#} kPa", next)
		);
		LogicScrewHelper.ApplyPreviousObjectHint(result);
		if (!doAction) {
			return result.Succeed();
		}

		ScrewSound();
		if (GameManager.RunSimulation) {
			if (isInterior) {
				TargetInteriorKpa = next;
			} else {
				TargetExteriorKpa = next;
			}
			MarkLinksDirty();
		}
		return result.Succeed();
	}

	/// <summary>Returns the next (or previous when <paramref name="reverse"/> is set) target pressure preset.</summary>
	private static double NextPressurePreset(double current, bool reverse) {
		int closest = 0;
		double bestDiff = double.MaxValue;
		for (int i = 0; i < PressurePresetsKpa.Length; i++) {
			double diff = Math.Abs(PressurePresetsKpa[i] - current);
			if (diff < bestDiff) {
				bestDiff = diff;
				closest = i;
			}
		}
		int nextIdx = reverse
			? (closest - 1 + PressurePresetsKpa.Length) % PressurePresetsKpa.Length
			: (closest + 1) % PressurePresetsKpa.Length;
		return PressurePresetsKpa[nextIdx];
	}
}
