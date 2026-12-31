// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Builds Page 2 (Sensory Health &amp; Accessibility) of <see cref="DiegeticWelcomeModal"/>.
/// </summary>
internal static class WelcomeModalSensoryPageBuilder {
	private static readonly (string label, Sprite icon)[] SensoryPresetOptions = {
		("Off", null),
		("Accessible", null),
		("Standard (Recommended)", null),
		("Full Immersion", null),
		("Audio Only", null),
		("Visual Only", null),
		("Custom", null)
	};

	/// <summary>
	/// Constructs Page 2 and populates the Page 2 widget references on <paramref name="ui"/>.
	/// </summary>
	public static void Build(
		Transform content,
		WelcomeModalUiRefs ui,
		WelcomeWizardSettings initial,
		WelcomeModalCallbacks cb
	) {
		ui.Page2Root = ModalBuilder.CreateSection(content, "Page2_Sensory", spacing: 10f);
		BuildPresetRow(ui.Page2Root.transform, ui, cb);

		Transform sensoryBox = WelcomeModalPrimitives.CreateRecessedBox(ui.Page2Root.transform, "SensoryOverridesBox", spacing: 7f, paddingY: 12);
		BuildOverrides(sensoryBox, ui, initial, cb);

		ui.Page2Group = ComponentLookup.GetOrAdd<CanvasGroup>(ui.Page2Root);
	}

	private static void BuildPresetRow(Transform parent, WelcomeModalUiRefs ui, WelcomeModalCallbacks cb) {
		GameObject presetRow = ModalBuilder.CreateRow(parent, "SensoryPresetRow", 36f, 12f);
		TextMeshProUGUI presetLbl = UiPrimitives.CreateLabel(presetRow.transform, "SENSORY PRESET", 12f, UiTheme.TextPrimary, FontStyles.Bold);
		presetLbl.alignment = TextAlignmentOptions.MidlineLeft;
		presetLbl.raycastTarget = false;
		UiPrimitives.SetFixedSize(presetLbl.gameObject.AddComponent<LayoutElement>(), 148f, 34f);

		ui.SensoryPresetDropdown = DropdownBuilder.Create(presetRow.transform, SensoryPresetOptions, cb.OnSensoryPresetChanged, height: 34f);

		ui.SensoryPresetDesc = UiPrimitives.CreateLabel(parent, string.Empty, 12f, UiTheme.TextMuted);
		ui.SensoryPresetDesc.alignment = TextAlignmentOptions.TopLeft;
		ui.SensoryPresetDesc.enableWordWrapping = true;
		ui.SensoryPresetDesc.raycastTarget = false;
		ui.SensoryPresetDesc.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
	}

	private static void BuildOverrides(
		Transform sensoryBox,
		WelcomeModalUiRefs ui,
		WelcomeWizardSettings initial,
		WelcomeModalCallbacks cb
	) {
		TextMeshProUGUI overridesHdr = UiPrimitives.CreateLabel(sensoryBox, "OPTIONS & ACCESSIBILITY", 11f, UiTheme.AccentOrange, FontStyles.Bold);
		overridesHdr.alignment = TextAlignmentOptions.MidlineLeft;
		overridesHdr.raycastTarget = false;
		UiPrimitives.SetFixedHeight(overridesHdr.gameObject.AddComponent<LayoutElement>(), 16f, flexibleWidth: 1f);

		ui.SensoryAudioToggle = WelcomeModalPrimitives.AddOptionToggle(sensoryBox, "Sensory Audio", initial.SensoryAudio, cb.OnSensoryAudioChanged);
		ui.SensoryVisualsToggle = WelcomeModalPrimitives.AddOptionToggle(sensoryBox, "Visual Overlays", initial.SensoryVisuals, cb.OnSensoryVisualsChanged);
		ui.SensoryTinnitusToggle = WelcomeModalPrimitives.AddOptionToggle(sensoryBox, "Concussion Tinnitus", initial.SensoryTinnitus, cb.OnSensoryTinnitusChanged);
		ui.SensoryMotionToggle = WelcomeModalPrimitives.AddOptionToggle(sensoryBox, "Camera Motion", initial.SensoryMotion, cb.OnSensoryMotionChanged);
		ui.SensoryFlashesToggle = WelcomeModalPrimitives.AddOptionToggle(sensoryBox, "Flashes & Glitch Lines", initial.SensoryFlashes, cb.OnSensoryFlashesChanged);

		(ui.SensoryAudioVolSlider, ui.SensoryAudioVolLabel) = AddPercentSliderRow(
			sensoryBox, "SensoryAudioVolRow", "Audio Volume", initial.SensoryAudioVol, cb.OnSensoryAudioVolChanged);
		(ui.SensoryVisualIntSlider, ui.SensoryVisualIntLabel) = AddPercentSliderRow(
			sensoryBox, "SensoryVisualIntRow", "Visual Intensity", initial.SensoryVisualInt, cb.OnSensoryVisualIntChanged);
	}

	private static (Slider Slider, TextMeshProUGUI Label) AddPercentSliderRow(
		Transform parent,
		string name,
		string labelText,
		float initialValue,
		Action<float> onChanged
	) {
		GameObject row = ModalBuilder.CreateRow(parent, name, 28f, 12f);
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(row.transform, labelText, 13f, UiTheme.TextPrimary);
		lbl.alignment = TextAlignmentOptions.MidlineLeft;
		lbl.raycastTarget = false;
		UiPrimitives.SetFixedSize(lbl.gameObject.AddComponent<LayoutElement>(), 190f, 28f);
		return SliderBuilder.Create(row.transform, 0f, 1f, initialValue, onChanged, v => $"{Mathf.RoundToInt(v * 100f)}%");
	}
}
