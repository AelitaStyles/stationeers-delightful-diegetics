// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Headless Standard Airlock Controller logic unit (single vent, vacuum exterior / 101.3 kPa interior).
/// Configured via six labelled screw terminals: Interior Door, Exterior Door, Vent, Sensor, Light, and Speaker.
/// </summary>
public sealed class LogicAirlockController : LogicAirlockControllerBase {
	/// <inheritdoc />
	protected override bool IsAdvancedMode => false;

	/// <inheritdoc />
	public override DelayedActionInstance InteractWith(Interactable interactable, Interaction interaction, bool doAction = true) {
		return interactable.Action switch {
			InteractableType.Button1 => HandleDeviceScrew(interactable, interaction, doAction, InteriorDoor, SetInteriorDoor, allowClear: true),
			InteractableType.Button2 => HandleDeviceScrew(interactable, interaction, doAction, ExteriorDoor, SetExteriorDoor, allowClear: true),
			InteractableType.Button3 => HandleDeviceScrew<Device>(interactable, interaction, doAction, PrimaryVent as Device, SetPrimaryVent, allowClear: true, d => d is IPoweredVent),
			InteractableType.Button4 => HandleDeviceScrew(interactable, interaction, doAction, ChamberSensor, SetSensor, allowClear: true),
			InteractableType.Button5 => HandleDeviceScrew(interactable, interaction, doAction, WarningLight, SetWarningLight, allowClear: true),
			InteractableType.Button6 => HandleDeviceScrew(interactable, interaction, doAction, WarningSpeaker, SetWarningSpeaker, allowClear: true),
			_ => base.InteractWith(interactable, interaction, doAction)
		};
	}

	/// <inheritdoc />
	public override string GetContextualName(Interactable interactable) {
		return interactable.Action switch {
			InteractableType.Button1 => InteriorDoor != null ? $"Interior: {InteriorDoor.DisplayName}" : "Interior Door",
			InteractableType.Button2 => ExteriorDoor != null ? $"Exterior: {ExteriorDoor.DisplayName}" : "Exterior Door",
			InteractableType.Button3 => PrimaryVent is Device v ? $"Vent: {v.DisplayName}" : "Active Vent",
			InteractableType.Button4 => ChamberSensor != null ? $"Sensor: {ChamberSensor.DisplayName}" : "Gas Sensor",
			InteractableType.Button5 => WarningLight != null ? $"Light: {WarningLight.DisplayName}" : "Warning Light",
			InteractableType.Button6 => WarningSpeaker != null ? $"Speaker: {WarningSpeaker.DisplayName}" : "Warning Speaker",
			_ => base.GetContextualName(interactable)
		};
	}
}
