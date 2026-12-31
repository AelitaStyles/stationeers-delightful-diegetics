// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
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
	private readonly AdvancedAirlockControl _adv;
	private readonly AdvancedAirlockPressureConfig _pressureConfig;

	/// <summary>Creates a UIKit adapter for the given <see cref="AdvancedAirlockControl"/> board.</summary>
	public AdvancedAirlockControlAdapter(AdvancedAirlockControl board) : base(board) {
		_adv = board;
		_pressureConfig = new AdvancedAirlockPressureConfig(board);
	}

	/// <inheritdoc />
	protected override (string title, ScreenVariant variant, bool interactable, bool isTransit, string stateCaption) DescribeCycleAction(
		AirlockControlBase effective
	) {
		AdvancedAirlockControl source = effective as AdvancedAirlockControl ?? _adv;
		if (!source.IsOperable) {
			string title = AreDoorsUnlocked(source) ? "DOORS UNLOCKED" : "NOT SET UP";
			return (title, ScreenVariant.Neutral, false, false, string.Empty);
		}

		return source.AirlockControlState switch {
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
		_pressureConfig.Build(extrasContainer);
		base.BuildConfigExtras(extrasContainer);
	}

	/// <inheritdoc />
	public override void RefreshConfigExtras() {
		_pressureConfig.Refresh();
		base.RefreshConfigExtras();
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_pressureConfig.BlurInputs();
		base.OnDeactivated();
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing) {
		if (disposing) {
			OnDeactivated();
		}
	}

	private static bool AreDoorsUnlocked(AdvancedAirlockControl source) =>
		source.ExteriorAirlock != null
		&& source.InteriorAirlock != null
		&& (!source.ExteriorAirlock.IsLocked || !source.InteriorAirlock.IsLocked)
		&& source.GasSensors != null
		&& source.GasSensors.Count > 0
		&& IsVentAlive(source.ExteriorPoweredVent)
		&& IsVentAlive(source.InteriorPoweredVent);

	private static bool IsVentAlive(IPoweredVent vent) => vent is UnityEngine.Object obj && obj != null;
}

/// <summary>
/// Inline target-pressure config controls (internal and external kPa) for <see cref="AdvancedAirlockControlAdapter"/>.
/// </summary>
internal sealed class AdvancedAirlockPressureConfig {
	private const int CommandSetExternalPressure = 18;
	private const int CommandSetInternalPressure = 19;

	private readonly AdvancedAirlockControl _adv;
	private Button _internalPressureButton;
	private ScreenInlineInput _internalInlineInput;
	private Button _externalPressureButton;
	private ScreenInlineInput _externalInlineInput;

	/// <summary>Creates a pressure configuration helper for <paramref name="board"/>.</summary>
	public AdvancedAirlockPressureConfig(AdvancedAirlockControl board) {
		_adv = board;
	}

	/// <summary>Builds the internal and external target pressure inputs inside <paramref name="extrasContainer"/>.</summary>
	public void Build(RectTransform extrasContainer) {
		AddCompactTag(extrasContainer, "INT kPa");
		(_internalPressureButton, _) = ScreenInputBuilder.CreatePrompt(
			extrasContainer,
			promptTitle: "Internal Target Pressure (kPa)",
			placeholder: "101",
			initialValue: FormatRoundedKpa(_adv.PressureInternal.ToFloat()),
			onSubmitted: value => SubmitTargetPressure(value, CommandSetInternalPressure),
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
			onSubmitted: value => SubmitTargetPressure(value, CommandSetExternalPressure),
			height: 32f
		);
		_externalInlineInput = _externalPressureButton != null
			? _externalPressureButton.GetComponent<ScreenInlineInput>()
			: null;
	}

	/// <summary>Synchronises target pressure prompts from the authoritative master airlock board.</summary>
	public void Refresh() {
		if (_adv == null) {
			return;
		}
		AdvancedAirlockControl source = _adv.MasterMotherboard as AdvancedAirlockControl ?? _adv;
		bool editable = _adv.MasterMotherboard == null;
		SyncPressurePrompt(_internalPressureButton, _internalInlineInput, source.PressureInternal.ToFloat(), editable);
		SyncPressurePrompt(_externalPressureButton, _externalInlineInput, source.PressureExternal.ToFloat(), editable);
	}

	/// <summary>Blurs any focused pressure inputs without submitting edits.</summary>
	public void BlurInputs() {
		if (_internalInlineInput != null && _internalInlineInput.IsFocused) {
			_internalInlineInput.Blur(submit: false, silent: true);
		}
		if (_externalInlineInput != null && _externalInlineInput.IsFocused) {
			_externalInlineInput.Blur(submit: false, silent: true);
		}
	}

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

	private static string FormatRoundedKpa(float kPa) =>
		Mathf.RoundToInt(Mathf.Max(0f, kPa)).ToString(CultureInfo.InvariantCulture);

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
}
