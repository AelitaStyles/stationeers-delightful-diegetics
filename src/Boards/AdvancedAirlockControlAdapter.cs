// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live and config adapter for vanilla <see cref="AdvancedAirlockControl"/> circuitboards.
/// Supports dual internal/external pressure target editing in the Screwdriver config screen
/// and exterior/interior vent slot role badges.
/// </summary>
internal sealed class AdvancedAirlockControlAdapter : AirlockBoardAdapterBase {
	private const int CommandSetExternalPressure = 18;
	private const int CommandSetInternalPressure = 19;

	private readonly AdvancedAirlockControl _adv;

	private Button _internalPressureButton;
	private ScreenInlineInput _internalInlineInput;
	private Button _externalPressureButton;
	private ScreenInlineInput _externalInlineInput;

	/// <summary>Creates a UIKit adapter for the given <see cref="AdvancedAirlockControl"/> board.</summary>
	public AdvancedAirlockControlAdapter(AdvancedAirlockControl board) : base(board) {
		_adv = board;
	}

	/// <inheritdoc />
	protected override (string title, ScreenVariant variant, bool interactable, bool isTransit, string stateCaption) DescribeCycleAction(
		AirlockControlBase effective
	) {
		AdvancedAirlockControl source = effective as AdvancedAirlockControl ?? _adv;
		if (!source.IsOperable) {
			bool doorsUnlocked = source.ExteriorAirlock != null && source.InteriorAirlock != null
				&& (!source.ExteriorAirlock.IsLocked || !source.InteriorAirlock.IsLocked)
				&& source.GasSensors != null && source.GasSensors.Count > 0
				&& IsVentAlive(source.ExteriorPoweredVent) && IsVentAlive(source.InteriorPoweredVent);
			return (doorsUnlocked ? "DOORS UNLOCKED" : "NOT SET UP", ScreenVariant.Neutral, false, false, string.Empty);
		}

		AdvancedAirlockState state = source.AirlockControlState;
		return state switch {
			AdvancedAirlockState.PressurizedInternal => ("CYCLE TO EXTERIOR", ScreenVariant.Neutral, true, false, "INTERIOR"),
			AdvancedAirlockState.PressurizedExternal => ("CYCLE TO INTERIOR", ScreenVariant.Neutral, true, false, "EXTERIOR"),
			AdvancedAirlockState.PressurizingInternal => ("CANCEL", ScreenVariant.Warning, true, true, "PRESSURISING TO INTERIOR"),
			AdvancedAirlockState.PressurizingExternal => ("CANCEL", ScreenVariant.Warning, true, true, "PRESSURISING TO EXTERIOR"),
			AdvancedAirlockState.DepressurizingInternal => ("CANCEL", ScreenVariant.Warning, true, true, "DEPRESSURISING"),
			AdvancedAirlockState.DepressurizingExternal => ("CANCEL", ScreenVariant.Warning, true, true, "DEPRESSURISING"),
			_ => ("NOT SET UP", ScreenVariant.Neutral, false, false, string.Empty)
		};
	}

	/// <inheritdoc />
	protected override ConfigDeviceBadge DescribeVentConfigDevice(IPoweredVent vent, bool isLinked) {
		if (ReferenceEquals(vent, _adv.ExteriorPoweredVent)) {
			return new ConfigDeviceBadge("EXT VENT", ScreenTheme.VariantSuccess);
		}
		if (ReferenceEquals(vent, _adv.InteriorPoweredVent)) {
			return new ConfigDeviceBadge("INT VENT", ScreenTheme.VariantSuccess);
		}
		if (!IsVentAlive(_adv.ExteriorPoweredVent)) {
			return new ConfigDeviceBadge("+ EXT VENT", ScreenTheme.TextMuted);
		}
		if (!IsVentAlive(_adv.InteriorPoweredVent)) {
			return new ConfigDeviceBadge("+ INT VENT", ScreenTheme.TextMuted);
		}
		return new ConfigDeviceBadge("VENT", isLinked ? ScreenTheme.VariantSuccess : ScreenTheme.TextMuted);
	}

	/// <inheritdoc />
	protected override bool CompactPresetConfigButton => true;

	/// <inheritdoc />
	public override void BuildConfigExtras(RectTransform extrasContainer) {
		AddCompactTag(extrasContainer, "INT kPa");
		(_internalPressureButton, _) = ScreenInputBuilder.CreatePrompt(
			extrasContainer,
			promptTitle: "Internal Target Pressure (kPa)",
			placeholder: "101",
			initialValue: FormatRoundedKpa(_adv.PressureInternal.ToFloat()),
			onSubmitted: OnInternalPressureSubmitted,
			height: 32f
		);
		_internalInlineInput = _internalPressureButton != null
			? _internalPressureButton.GetComponent<ScreenInlineInput>()
			: null;

		AddCompactTag(extrasContainer, "EXT kPa");
		(_externalPressureButton, _) = ScreenInputBuilder.CreatePrompt(
			extrasContainer,
			promptTitle: "External Target Pressure (kPa)",
			placeholder: "101",
			initialValue: FormatRoundedKpa(_adv.PressureExternal.ToFloat()),
			onSubmitted: OnExternalPressureSubmitted,
			height: 32f
		);
		_externalInlineInput = _externalPressureButton != null
			? _externalPressureButton.GetComponent<ScreenInlineInput>()
			: null;

		base.BuildConfigExtras(extrasContainer);
	}

	/// <inheritdoc />
	public override void RefreshConfigExtras() {
		if (_adv == null) {
			return;
		}

		AdvancedAirlockControl source = _adv.MasterMotherboard as AdvancedAirlockControl ?? _adv;
		bool editable = _adv.MasterMotherboard == null;
		SyncPressurePrompt(_internalPressureButton, _internalInlineInput, source.PressureInternal.ToFloat(), editable);
		SyncPressurePrompt(_externalPressureButton, _externalInlineInput, source.PressureExternal.ToFloat(), editable);
		base.RefreshConfigExtras();
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		if (_internalInlineInput != null && _internalInlineInput.IsFocused) {
			_internalInlineInput.Blur(submit: false, silent: true);
		}
		if (_externalInlineInput != null && _externalInlineInput.IsFocused) {
			_externalInlineInput.Blur(submit: false, silent: true);
		}
	}

	/// <inheritdoc />
	public override void Dispose() {
		OnDeactivated();
	}

	/// <summary>Creates a compact fixed-width unit label beside an inline target pressure input.</summary>
	private static void AddCompactTag(Transform parent, string text) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, text, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.MidlineRight;
		label.enableWordWrapping = false;
		label.raycastTarget = false;
		LayoutElement le = label.gameObject.AddComponent<LayoutElement>();
		le.preferredWidth = 48f;
		le.minWidth = 48f;
		le.flexibleWidth = 0f;
		le.preferredHeight = 32f;
	}

	/// <summary>Synchronises a target-pressure prompt button with the board's current kPa setting.</summary>
	private static void SyncPressurePrompt(Button button, ScreenInlineInput inlineInput, float kPa, bool editable) {
		if (button == null) {
			return;
		}
		if (!editable && inlineInput != null && inlineInput.IsFocused) {
			inlineInput.Blur(submit: false, silent: true);
		}
		bool isEditing = inlineInput != null && inlineInput.IsFocused;
		string formatted = FormatRoundedKpa(kPa);
		if (!isEditing && !string.Equals(ScreenInputBuilder.GetPromptValue(button), formatted, StringComparison.Ordinal)) {
			ScreenInputBuilder.SetPromptValue(button, formatted);
		}
		button.interactable = editable;
	}

	/// <summary>Formats a non-negative kPa value as an invariant rounded integer string.</summary>
	private static string FormatRoundedKpa(float kPa) {
		return Mathf.RoundToInt(Mathf.Max(0f, kPa)).ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>Submits an edited internal target pressure to the board.</summary>
	private void OnInternalPressureSubmitted(string value) {
		SubmitTargetPressure(value, CommandSetInternalPressure);
	}

	/// <summary>Submits an edited external target pressure to the board.</summary>
	private void OnExternalPressureSubmitted(string value) {
		SubmitTargetPressure(value, CommandSetExternalPressure);
	}

	/// <summary>Parses and sends a target-pressure command to the authoritative airlock board.</summary>
	private void SubmitTargetPressure(string value, int command) {
		if (_adv == null || _adv.MasterMotherboard != null) {
			return;
		}
		if (!ControlBoardFormatting.TryParseTargetPressureKpa(value, out int kPa)) {
			ConsoleBoardHost.NotifyDirty(_adv);
			return;
		}
		Motherboard.UseComputer(command, _adv.ReferenceId, _adv.ReferenceId, kPa, sendToAll: false);
		ConsoleBoardHost.NotifyDirty(_adv);
	}

	/// <summary>Returns <c>true</c> when <paramref name="vent"/> wraps a non-destroyed Unity object.</summary>
	private static bool IsVentAlive(IPoweredVent vent) {
		return vent is UnityEngine.Object obj && obj != null;
	}
}
