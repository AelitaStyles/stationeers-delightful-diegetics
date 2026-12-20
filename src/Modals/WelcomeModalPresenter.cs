// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Manages the built widget hierarchy, page visibility, sensory control sync, and live preset
/// schematic previews for <see cref="DiegeticWelcomeModal"/>.
/// </summary>
internal sealed class WelcomeModalPresenter {
	private readonly Color32[] _previewBuffer = new Color32[WelcomePresetCardBuilder.PreviewW * WelcomePresetCardBuilder.PreviewH];
	private WelcomeModalUiRefs _ui;

	/// <summary>Builds the modal UI if needed, syncs all controls, displays Page 1, and reveals the modal.</summary>
	public void Open(in WelcomeWizardSettings working, WelcomeModalCallbacks callbacks) {
		if (_ui == null || _ui.ModalRoot == null) {
			_ui?.DestroyResources();
			_ui = WelcomeModalUiBuilder.Build(working, callbacks);
			SyncSensoryControls(in working);
		} else {
			SyncPage1Toggles(in working);
			SyncSensoryControls(in working);
		}

		RefreshSelectionAndPreviews(in working);
		ShowPage(0);
		_ui.ModalRoot.SetActive(true);
		_ui.ModalRoot.transform.SetAsLastSibling();
	}

	/// <summary>Hides the modal root if built.</summary>
	public void Hide() {
		if (_ui?.ModalRoot != null) {
			_ui.ModalRoot.SetActive(false);
		}
	}

	/// <summary>Destroys the modal hierarchy and preview textures.</summary>
	public void DestroyResources() {
		_ui?.DestroyResources();
		_ui = null;
	}

	/// <summary>Switches between Page 1 (HUD &amp; Interface) and Page 2 (Sensory Health &amp; Accessibility).</summary>
	public int ShowPage(int pageIndex) {
		int clamped = Mathf.Clamp(pageIndex, 0, 1);
		if (_ui == null) return clamped;

		bool isPage1 = clamped == 0;
		SetActiveIfNotNull(_ui.Page1Root, isPage1);
		SetActiveIfNotNull(_ui.Page2Root, !isPage1);
		SetActiveIfNotNull(_ui.BackButtonGo, !isPage1);
		SetActiveIfNotNull(_ui.NextButtonGo, isPage1);
		SetActiveIfNotNull(_ui.ApplyButtonGo, !isPage1);

		UpdatePageHeader(isPage1);
		return clamped;
	}

	/// <summary>Updates Page 2 dropdown, description, toggles, and sliders without firing callbacks.</summary>
	public void SyncSensoryControls(in WelcomeWizardSettings working) {
		if (_ui == null) return;
		if (_ui.SensoryPresetDropdown != null) {
			_ui.SensoryPresetDropdown.SetValueWithoutNotify((int)working.SensoryPreset);
		}
		if (_ui.SensoryPresetDesc != null) {
			_ui.SensoryPresetDesc.text = WelcomeWizardSettings.GetSensoryPresetDescription(working.SensoryPreset);
		}
		SyncSensoryToggles(in working);
		SyncSensorySliders(in working);
	}

	/// <summary>Updates the active card highlight and redraws all preset schematic previews.</summary>
	public void RefreshSelectionAndPreviews(in WelcomeWizardSettings working) {
		if (_ui == null) return;
		for (int i = 0; i < _ui.Cards.Count; i++) {
			WelcomePresetCard card = _ui.Cards[i];
			if (card.SelectionBorder != null) {
				card.SelectionBorder.enabled = card.Preset == working.HudPreset;
			}
			if (card.PreviewTex != null) {
				WelcomePresetSchematicRenderer.Render(_previewBuffer, card.PreviewTex, card.Preset, working.ContextualHud);
			}
		}
	}

	private void SyncPage1Toggles(in WelcomeWizardSettings working) {
		SetToggle(_ui.ContextualToggle, working.ContextualHud);
		SetToggle(_ui.InlineInputsToggle, working.InlineInputs);
		SetToggle(_ui.BlockStationpediaToggle, working.BlockStationpedia);
	}

	private static void SetToggle(UnityEngine.UI.Toggle toggle, bool isOn) {
		if (toggle != null) toggle.SetIsOnWithoutNotify(isOn);
	}

	private static void SetActiveIfNotNull(GameObject obj, bool active) {
		if (obj != null) obj.SetActive(active);
	}

	private void UpdatePageHeader(bool isPage1) {
		if (_ui.StepLabel != null) {
			_ui.StepLabel.text = isPage1
				? "STEP 1 OF 2: HUD & INTERFACE"
				: "STEP 2 OF 2: HEALTH & SENSORY";
		}
		if (_ui.SubtitleLabel == null) return;

		if (isPage1) {
			_ui.SubtitleLabel.text = "Choose a HUD preset (changeable in config).";
			return;
		}

		SensoryHost.RefreshYieldIfNeeded();
		bool yielded = SensoryHost.IsYielded;
		_ui.SubtitleLabel.text = yielded
			? "Managed by another installed sensory mod."
			: "Health audio and visual cues. Independent of HUD preset.";
		if (_ui.Page2Group != null) {
			_ui.Page2Group.interactable = !yielded;
			_ui.Page2Group.blocksRaycasts = !yielded;
			_ui.Page2Group.alpha = yielded ? 0.48f : 1f;
		}
	}

	private void SyncSensoryToggles(in WelcomeWizardSettings working) {
		SetToggle(_ui.SensoryAudioToggle, working.SensoryAudio);
		SetToggle(_ui.SensoryVisualsToggle, working.SensoryVisuals);
		SetToggle(_ui.SensoryTinnitusToggle, working.SensoryTinnitus);
		SetToggle(_ui.SensoryMotionToggle, working.SensoryMotion);
		SetToggle(_ui.SensoryFlashesToggle, working.SensoryFlashes);
	}

	private void SyncSensorySliders(in WelcomeWizardSettings working) {
		if (_ui.SensoryAudioVolSlider != null) {
			_ui.SensoryAudioVolSlider.SetValueWithoutNotify(working.SensoryAudioVol);
		}
		if (_ui.SensoryAudioVolLabel != null) {
			_ui.SensoryAudioVolLabel.text = $"{Mathf.RoundToInt(working.SensoryAudioVol * 100f)}%";
		}
		if (_ui.SensoryVisualIntSlider != null) {
			_ui.SensoryVisualIntSlider.SetValueWithoutNotify(working.SensoryVisualInt);
		}
		if (_ui.SensoryVisualIntLabel != null) {
			_ui.SensoryVisualIntLabel.text = $"{Mathf.RoundToInt(working.SensoryVisualInt * 100f)}%";
		}
	}
}
