// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Callback contract wired by <see cref="DiegeticWelcomeModal"/> into <see cref="WelcomeModalUiBuilder"/>.
/// </summary>
internal sealed class WelcomeModalCallbacks {
	public Action<HudPreset> OnPresetSelected;
	public Action<bool> OnContextualChanged;
	public Action<bool> OnInlineInputsChanged;
	public Action<bool> OnBlockStationpediaChanged;
	public Action<int> OnSensoryPresetChanged;
	public Action<bool> OnSensoryAudioChanged;
	public Action<bool> OnSensoryVisualsChanged;
	public Action<bool> OnSensoryTinnitusChanged;
	public Action<bool> OnSensoryMotionChanged;
	public Action<bool> OnSensoryFlashesChanged;
	public Action<float> OnSensoryAudioVolChanged;
	public Action<float> OnSensoryVisualIntChanged;
	public Action OnBackClicked;
	public Action OnNextClicked;
	public Action OnApplyClicked;
}

/// <summary>
/// References to all UI widgets built for <see cref="DiegeticWelcomeModal"/>.
/// </summary>
internal sealed class WelcomeModalUiRefs {
	public readonly OwnedUnityResourceBag Resources = new();
	public readonly List<WelcomePresetCard> Cards = new();
	public GameObject ModalRoot;
	public TextMeshProUGUI StepLabel;
	public TextMeshProUGUI SubtitleLabel;
	public GameObject Page1Root;
	public GameObject Page2Root;
	public CanvasGroup Page2Group;
	public GameObject BackButtonGo;
	public GameObject NextButtonGo;
	public GameObject ApplyButtonGo;

	public Toggle ContextualToggle;
	public Toggle InlineInputsToggle;
	public Toggle BlockStationpediaToggle;

	public TMP_Dropdown SensoryPresetDropdown;
	public TextMeshProUGUI SensoryPresetDesc;
	public Toggle SensoryAudioToggle;
	public Toggle SensoryVisualsToggle;
	public Toggle SensoryTinnitusToggle;
	public Toggle SensoryMotionToggle;
	public Toggle SensoryFlashesToggle;
	public Slider SensoryAudioVolSlider;
	public TextMeshProUGUI SensoryAudioVolLabel;
	public Slider SensoryVisualIntSlider;
	public TextMeshProUGUI SensoryVisualIntLabel;

	/// <summary>
	/// Destroys preview textures and the modal GameObject hierarchy.
	/// </summary>
	public void DestroyResources() {
		Resources.DestroyAll();
		Cards.Clear();
		ModalRoot = null;
	}
}

/// <summary>
/// Constructs the two-page UIKit hierarchy for <see cref="DiegeticWelcomeModal"/>.
/// </summary>
internal static class WelcomeModalUiBuilder {
	/// <summary>
	/// Builds the complete 2-page setup wizard modal and returns its widget references.
	/// </summary>
	public static WelcomeModalUiRefs Build(WelcomeWizardSettings initial, WelcomeModalCallbacks cb) {
		WelcomeModalUiRefs ui = new();
		var (root, content) = ModalBuilder.Create("DelightfulDiegetics_WelcomeModal", 820f, 540f, autoFitHeight: true);
		ui.ModalRoot = ui.Resources.Track(root);

		ModalBuilder.CreateHeader(content, "DELIGHTFUL DIEGETICS");
		BuildHeaderLabels(content, ui);
		WelcomeModalHudPageBuilder.Build(content, ui, initial, cb);
		WelcomeModalSensoryPageBuilder.Build(content, ui, initial, cb);
		BuildFooter(content, ui, cb);

		ui.ModalRoot.SetActive(false);
		return ui;
	}

	private static void BuildHeaderLabels(Transform content, WelcomeModalUiRefs ui) {
		ui.StepLabel = UiPrimitives.CreateLabel(content, "STEP 1 OF 2: HUD & INTERFACE", 11f, UiTheme.AccentOrange, FontStyles.Bold);
		ui.StepLabel.alignment = TextAlignmentOptions.MidlineLeft;
		ui.StepLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(ui.StepLabel.gameObject.AddComponent<LayoutElement>(), 16f, flexibleWidth: 1f);

		ui.SubtitleLabel = UiPrimitives.CreateLabel(
			content,
			"Choose a HUD preset (changeable in config).",
			14f,
			UiTheme.TextMuted
		);
		ui.SubtitleLabel.alignment = TextAlignmentOptions.TopLeft;
		ui.SubtitleLabel.enableWordWrapping = true;
		ui.SubtitleLabel.lineSpacing = 14f;
		ui.SubtitleLabel.raycastTarget = false;
		ui.SubtitleLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
	}

	private static void BuildFooter(Transform content, WelcomeModalUiRefs ui, WelcomeModalCallbacks cb) {
		GameObject footerRow = ModalBuilder.CreateRow(content, "Footer", 38f, 10f);
		ui.BackButtonGo = ButtonBuilder.Create(footerRow.transform, "<  Back", cb.OnBackClicked, height: 36f, width: 130f).gameObject;
		UiPrimitives.AddFlexSpacer(footerRow.transform);
		ui.NextButtonGo = ButtonBuilder.Create(footerRow.transform, "Next  >", cb.OnNextClicked, height: 36f, width: 150f).gameObject;
		ui.ApplyButtonGo = ButtonBuilder.Create(footerRow.transform, "Apply", cb.OnApplyClicked, height: 36f, width: 150f).gameObject;
	}
}
