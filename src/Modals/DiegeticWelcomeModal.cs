// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Two-page "Choose Your Defaults" UIKit setup wizard shown after 1.5 consecutive seconds of
/// modal-free, non-tutorial gameplay when <see cref="DiegeticsConfig.HasCompletedFirstRunSetup"/>
/// is <c>false</c>. Page 1 configures HUD presets and interface options; Page 2 independently
/// configures progressive sensory health/damage feedback presets and accessibility controls.
/// </summary>
internal sealed class DiegeticWelcomeModal : ModalWindowBase {
	private const float StartupClearDelaySeconds = 1.5f;
	private const int PreviewW = 160;
	private const int PreviewH = 90;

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
	/// Visual state for a single HUD preset card in Page 1 of the setup wizard.
	/// </summary>
	private sealed class PresetCard {
		public HudPreset Preset;
		public Image SelectionBorder;
		public Texture2D PreviewTex;
	}

	/// <summary>
	/// Snapshot of Page 1 and Page 2 wizard settings for live preview, Apply, and Escape-revert.
	/// </summary>
	private struct WizardSettings {
		public HudPreset HudPreset;
		public bool ContextualHud;
		public bool InlineInputs;
		public bool BlockStationpedia;
		public SensoryPreset SensoryPreset;
		public bool SensoryAudio;
		public bool SensoryVisuals;
		public bool SensoryTinnitus;
		public bool SensoryMotion;
		public bool SensoryFlashes;
		public float SensoryAudioVol;
		public float SensoryVisualInt;

		/// <summary>
		/// Captures the current configuration values from <see cref="DiegeticsConfig"/>.
		/// </summary>
		public static WizardSettings CaptureFromConfig() => new() {
			HudPreset = DiegeticsConfig.ActiveHudPreset?.Value ?? HudPreset.Basic,
			ContextualHud = DiegeticsConfig.ContextualHud?.Value ?? false,
			InlineInputs = DiegeticsConfig.InlineScreenInputs?.Value ?? true,
			BlockStationpedia = DiegeticsConfig.BlockVanillaStationpedia?.Value ?? false,
			SensoryPreset = DiegeticsConfig.ActiveSensoryPreset?.Value ?? SensoryPreset.Standard,
			SensoryAudio = DiegeticsConfig.EffectiveSensoryAudio,
			SensoryVisuals = DiegeticsConfig.EffectiveSensoryVisuals,
			SensoryTinnitus = DiegeticsConfig.EffectiveSensoryTinnitus,
			SensoryMotion = DiegeticsConfig.EffectiveSensoryMotionEffects,
			SensoryFlashes = DiegeticsConfig.EffectiveSensoryRadiationFlashes,
			SensoryAudioVol = DiegeticsConfig.SensoryAudioVolume?.Value ?? 0.85f,
			SensoryVisualInt = DiegeticsConfig.SensoryVisualIntensity?.Value ?? 0.85f
		};

		/// <summary>
		/// Writes all HUD and sensory fields into <see cref="DiegeticsConfig"/>.
		/// </summary>
		public readonly void WriteAllToConfig() {
			if (DiegeticsConfig.ActiveHudPreset != null) DiegeticsConfig.ActiveHudPreset.Value = HudPreset;
			if (DiegeticsConfig.ContextualHud != null) DiegeticsConfig.ContextualHud.Value = ContextualHud;
			if (DiegeticsConfig.InlineScreenInputs != null) DiegeticsConfig.InlineScreenInputs.Value = InlineInputs;
			if (DiegeticsConfig.BlockVanillaStationpedia != null) DiegeticsConfig.BlockVanillaStationpedia.Value = BlockStationpedia;
			WriteSensoryToConfig();
		}

		/// <summary>
		/// Writes Page 2 sensory preset, overrides, and sliders into <see cref="DiegeticsConfig"/>.
		/// </summary>
		public readonly void WriteSensoryToConfig() {
			if (DiegeticsConfig.ActiveSensoryPreset != null) DiegeticsConfig.ActiveSensoryPreset.Value = SensoryPreset;
			if (DiegeticsConfig.CustomSensoryAudio != null) DiegeticsConfig.CustomSensoryAudio.Value = SensoryAudio;
			if (DiegeticsConfig.CustomSensoryVisuals != null) DiegeticsConfig.CustomSensoryVisuals.Value = SensoryVisuals;
			if (DiegeticsConfig.CustomSensoryTinnitus != null) DiegeticsConfig.CustomSensoryTinnitus.Value = SensoryTinnitus;
			if (DiegeticsConfig.CustomSensoryMotionEffects != null) DiegeticsConfig.CustomSensoryMotionEffects.Value = SensoryMotion;
			if (DiegeticsConfig.CustomSensoryRadiationFlashes != null) DiegeticsConfig.CustomSensoryRadiationFlashes.Value = SensoryFlashes;
			if (DiegeticsConfig.SensoryAudioVolume != null) DiegeticsConfig.SensoryAudioVolume.Value = SensoryAudioVol;
			if (DiegeticsConfig.SensoryVisualIntensity != null) DiegeticsConfig.SensoryVisualIntensity.Value = SensoryVisualInt;
		}
	}

	private static DiegeticWelcomeModal _instance;

	private readonly List<PresetCard> _cards = new();
	private readonly Color32[] _previewBuffer = new Color32[PreviewW * PreviewH];
	private GameObject _modalRoot;
	private TextMeshProUGUI _stepLabel;
	private TextMeshProUGUI _subtitleLabel;
	private GameObject _page1Root;
	private GameObject _page2Root;
	private GameObject _backButtonGo;
	private GameObject _nextButtonGo;
	private GameObject _applyButtonGo;

	// Page 1 controls
	private Toggle _contextualToggle;
	private Toggle _inlineInputsToggle;
	private Toggle _blockStationpediaToggle;

	// Page 2 controls
	private TMP_Dropdown _sensoryPresetDropdown;
	private TextMeshProUGUI _sensoryPresetDesc;
	private Toggle _sensoryAudioToggle;
	private Toggle _sensoryVisualsToggle;
	private Toggle _sensoryTinnitusToggle;
	private Toggle _sensoryMotionToggle;
	private Toggle _sensoryFlashesToggle;
	private Slider _sensoryAudioVolSlider;
	private TextMeshProUGUI _sensoryAudioVolLabel;
	private Slider _sensoryVisualIntSlider;
	private TextMeshProUGUI _sensoryVisualIntLabel;

	private int _currentPage;
	private bool _suppressSensoryCallbacks;
	private WizardSettings _working;
	private WizardSettings _initial;

	private float _clearGameplayTimer;
	private bool _shownThisSession;

	/// <inheritdoc />
	protected override string InputStateKey => "DelightfulDiegetics_WelcomeModal";

	/// <summary>
	/// Ensures the persistent startup watcher exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_WelcomeModalHost");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<DiegeticWelcomeModal>();
	}

	/// <summary>
	/// Closes the wizard (reverting any unapplied live preview edits) and resets session gating on world teardown.
	/// </summary>
	public static void ClearSessionState() {
		if (_instance == null) return;
		_instance._clearGameplayTimer = 0f;
		_instance._shownThisSession = false;
		if (_instance.IsModalInputAcquired) {
			_instance.RevertAndClose();
		} else {
			_instance.CloseWithoutSaving();
		}
	}

	/// <summary>
	/// Reverts any unsaved preview edits and destroys the wizard host and preview textures on plugin unload.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) return;
		if (_instance.IsModalInputAcquired) {
			_instance.RevertAndClose();
		}
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <inheritdoc />
	protected override void OnEscapePressed() => RevertAndClose();

	/// <inheritdoc />
	protected override void OnSubmitPressed() {
		if (_currentPage == 0) {
			ShowPage(1);
		} else {
			ApplyAndClose();
		}
	}

	/// <inheritdoc />
	protected override void Update() {
		base.Update();
		if (GameManager.IsBatchMode || IsModalInputAcquired || _shownThisSession) {
			return;
		}
		if (DiegeticsConfig.HasCompletedFirstRunSetup == null || DiegeticsConfig.HasCompletedFirstRunSetup.Value) {
			return;
		}

		if (IsGameplayClearForStartupModal()) {
			_clearGameplayTimer += Time.unscaledDeltaTime;
			if (_clearGameplayTimer >= StartupClearDelaySeconds) {
				_shownThisSession = true;
				OpenWizard();
			}
		} else {
			_clearGameplayTimer = 0f;
		}
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		base.OnDestroy();
		for (int i = 0; i < _cards.Count; i++) {
			if (_cards[i].PreviewTex != null) {
				Destroy(_cards[i].PreviewTex);
				_cards[i].PreviewTex = null;
			}
		}
		_cards.Clear();
		if (_modalRoot != null) {
			Destroy(_modalRoot);
			_modalRoot = null;
		}
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Returns <c>true</c> only when the player is actively in a non-tutorial world with no other
	/// mod or vanilla modal currently holding cursor focus.
	/// </summary>
	private static bool IsGameplayClearForStartupModal() {
		if (GameManager.GameState != GameState.Running
			|| WorldManager.IsGamePaused
			|| GameManager.IsTutorial
			|| GameManager.IsNewTutorial
			|| InventoryManager.ParentHuman == null) {
			return false;
		}

		return !IsAnyModalOrCursorActive();
	}

	/// <summary>
	/// Loads current config values, snapshots them for Escape revert, builds the 2-page wizard UI if needed, and displays Page 1.
	/// </summary>
	private void OpenWizard() {
		_initial = WizardSettings.CaptureFromConfig();
		_working = _initial;
		if (_working.HudPreset == HudPreset.Custom) {
			_working.HudPreset = HudPreset.Basic;
		}

		if (_modalRoot == null) {
			BuildUi();
		} else {
			_contextualToggle?.SetIsOnWithoutNotify(_working.ContextualHud);
			_inlineInputsToggle?.SetIsOnWithoutNotify(_working.InlineInputs);
			_blockStationpediaToggle?.SetIsOnWithoutNotify(_working.BlockStationpedia);
			SyncSensoryControlsToUi();
		}

		RefreshSelectionAndPreviews();
		ShowPage(0);
		_modalRoot.SetActive(true);
		_modalRoot.transform.SetAsLastSibling();
		AcquireModalInput();
	}

	/// <summary>
	/// Constructs the 2-page setup wizard modal with HUD presets on Page 1 and Sensory Health &amp; Accessibility on Page 2.
	/// </summary>
	private void BuildUi() {
		var (root, content) = ModalBuilder.Create("DelightfulDiegetics_WelcomeModal", 820f, 540f, autoFitHeight: true);
		_modalRoot = root;

		ModalBuilder.CreateHeader(content, "DELIGHTFUL DIEGETICS");

		_stepLabel = UiPrimitives.CreateLabel(content, "STEP 1 OF 2: HUD & INTERFACE", 11f, UiTheme.AccentOrange, FontStyles.Bold);
		_stepLabel.alignment = TextAlignmentOptions.MidlineLeft;
		_stepLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_stepLabel.gameObject.AddComponent<LayoutElement>(), 16f, flexibleWidth: 1f);

		_subtitleLabel = UiPrimitives.CreateLabel(
			content,
			"Pick a HUD preset. You can change this any time in the config.",
			14f,
			UiTheme.TextMuted
		);
		_subtitleLabel.alignment = TextAlignmentOptions.TopLeft;
		_subtitleLabel.enableWordWrapping = true;
		_subtitleLabel.lineSpacing = 14f;
		_subtitleLabel.raycastTarget = false;
		_subtitleLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		BuildPage1(content);
		BuildPage2(content);

		GameObject footerRow = ModalBuilder.CreateRow(content, "Footer", 38f, 10f);
		Button backBtn = ButtonBuilder.Create(footerRow.transform, "<  Back", () => ShowPage(0), height: 36f, width: 130f);
		_backButtonGo = backBtn.gameObject;
		UiPrimitives.AddFlexSpacer(footerRow.transform);
		Button nextBtn = ButtonBuilder.Create(footerRow.transform, "Next  >", () => ShowPage(1), height: 36f, width: 150f);
		_nextButtonGo = nextBtn.gameObject;
		Button applyBtn = ButtonBuilder.Create(footerRow.transform, "Apply", ApplyAndClose, height: 36f, width: 150f);
		_applyButtonGo = applyBtn.gameObject;

		_modalRoot.SetActive(false);
	}

	/// <summary>
	/// Builds Page 1 (HUD presets &amp; interface toggles).
	/// </summary>
	private void BuildPage1(Transform content) {
		_page1Root = UiPrimitives.CreateChild(content, "Page1_Hud", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(_page1Root.GetComponent<VerticalLayoutGroup>(), spacing: 10f);
		_page1Root.GetComponent<LayoutElement>().flexibleWidth = 1f;

		GameObject cardsRow = ModalBuilder.CreateRow(_page1Root.transform, "PresetCardsRow", 206f, 10f);
		AddPresetCard(cardsRow.transform, HudPreset.None, "None", "Vanilla HUD. Nothing hidden.");
		AddPresetCard(cardsRow.transform, HudPreset.Basic, "Basic", "Hides portrait and helper hints. Keeps vitals and world info.");
		AddPresetCard(cardsRow.transform, HudPreset.Normal, "Normal", "Hides portrait, hints, vitals, world info, and compass.");
		AddPresetCard(cardsRow.transform, HudPreset.Immersive, "Immersive", "Hides 2D HUD panels. Uses helmet visor HUD and suit alerts.");

		GameObject togglesBox = UiPrimitives.CreateChild(
			_page1Root.transform, "TogglesBox", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(togglesBox.GetComponent<Image>(), UiAssets.RecessedSurface, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			togglesBox.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(14, 14, 10, 10));
		togglesBox.GetComponent<LayoutElement>().flexibleWidth = 1f;

		_contextualToggle = AddOptionToggle(togglesBox.transform, "Auto-hide HUD (Alt to Unhide)", _working.ContextualHud, val => {
			_working.ContextualHud = val;
			if (DiegeticsConfig.ContextualHud != null) DiegeticsConfig.ContextualHud.Value = val;
			RefreshSelectionAndPreviews();
		});
		_inlineInputsToggle = AddOptionToggle(togglesBox.transform, "Type directly on Consoles", _working.InlineInputs, val => {
			_working.InlineInputs = val;
			if (DiegeticsConfig.InlineScreenInputs != null) DiegeticsConfig.InlineScreenInputs.Value = val;
		});
		_blockStationpediaToggle = AddOptionToggle(togglesBox.transform, "Tablet-only Stationpedia (Disable F1)", _working.BlockStationpedia, val => {
			_working.BlockStationpedia = val;
			if (DiegeticsConfig.BlockVanillaStationpedia != null) DiegeticsConfig.BlockVanillaStationpedia.Value = val;
		});
	}

	/// <summary>
	/// Builds Page 2 (Independent Sensory Health &amp; Damage Preset dropdown, Accessibility toggles, and intensity sliders).
	/// </summary>
	private void BuildPage2(Transform content) {
		_page2Root = UiPrimitives.CreateChild(content, "Page2_Sensory", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(_page2Root.GetComponent<VerticalLayoutGroup>(), spacing: 10f);
		_page2Root.GetComponent<LayoutElement>().flexibleWidth = 1f;

		// Preset dropdown row
		GameObject presetRow = ModalBuilder.CreateRow(_page2Root.transform, "SensoryPresetRow", 36f, 12f);
		TextMeshProUGUI presetLbl = UiPrimitives.CreateLabel(presetRow.transform, "SENSORY PRESET", 12f, UiTheme.TextPrimary, FontStyles.Bold);
		presetLbl.alignment = TextAlignmentOptions.MidlineLeft;
		presetLbl.raycastTarget = false;
		UiPrimitives.SetFixedSize(presetLbl.gameObject.AddComponent<LayoutElement>(), 148f, 34f);

		_sensoryPresetDropdown = DropdownBuilder.Create(presetRow.transform, SensoryPresetOptions, OnSensoryPresetDropdownChanged, height: 34f);

		_sensoryPresetDesc = UiPrimitives.CreateLabel(_page2Root.transform, string.Empty, 12f, UiTheme.TextMuted);
		_sensoryPresetDesc.alignment = TextAlignmentOptions.TopLeft;
		_sensoryPresetDesc.enableWordWrapping = true;
		_sensoryPresetDesc.raycastTarget = false;
		_sensoryPresetDesc.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		// Accessibility & granular overrides box
		GameObject sensoryBox = UiPrimitives.CreateChild(
			_page2Root.transform, "SensoryOverridesBox", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(sensoryBox.GetComponent<Image>(), UiAssets.RecessedSurface, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			sensoryBox.GetComponent<VerticalLayoutGroup>(), spacing: 7f, padding: new RectOffset(14, 14, 12, 12));
		sensoryBox.GetComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI overridesHdr = UiPrimitives.CreateLabel(sensoryBox.transform, "OPTIONS & ACCESSIBILITY", 11f, UiTheme.AccentOrange, FontStyles.Bold);
		overridesHdr.alignment = TextAlignmentOptions.MidlineLeft;
		overridesHdr.raycastTarget = false;
		UiPrimitives.SetFixedHeight(overridesHdr.gameObject.AddComponent<LayoutElement>(), 16f, flexibleWidth: 1f);

		_sensoryAudioToggle = AddOptionToggle(sensoryBox.transform, "Sensory Audio", _working.SensoryAudio, val => {
			if (_suppressSensoryCallbacks) return;
			_working.SensoryAudio = val;
			PromoteSensoryToCustom();
		});
		_sensoryVisualsToggle = AddOptionToggle(sensoryBox.transform, "Visual Overlays", _working.SensoryVisuals, val => {
			if (_suppressSensoryCallbacks) return;
			_working.SensoryVisuals = val;
			PromoteSensoryToCustom();
		});
		_sensoryTinnitusToggle = AddOptionToggle(sensoryBox.transform, "Concussion Tinnitus", _working.SensoryTinnitus, val => {
			if (_suppressSensoryCallbacks) return;
			_working.SensoryTinnitus = val;
			PromoteSensoryToCustom();
		});
		_sensoryMotionToggle = AddOptionToggle(sensoryBox.transform, "Camera Motion", _working.SensoryMotion, val => {
			if (_suppressSensoryCallbacks) return;
			_working.SensoryMotion = val;
			PromoteSensoryToCustom();
		});
		_sensoryFlashesToggle = AddOptionToggle(sensoryBox.transform, "Flashes & Glitch Lines", _working.SensoryFlashes, val => {
			if (_suppressSensoryCallbacks) return;
			_working.SensoryFlashes = val;
			PromoteSensoryToCustom();
		});

		// Volume & intensity sliders
		GameObject volRow = ModalBuilder.CreateRow(sensoryBox.transform, "SensoryAudioVolRow", 28f, 12f);
		TextMeshProUGUI volLbl = UiPrimitives.CreateLabel(volRow.transform, "Audio Volume", 13f, UiTheme.TextPrimary);
		volLbl.alignment = TextAlignmentOptions.MidlineLeft;
		volLbl.raycastTarget = false;
		UiPrimitives.SetFixedSize(volLbl.gameObject.AddComponent<LayoutElement>(), 190f, 28f);
		(_sensoryAudioVolSlider, _sensoryAudioVolLabel) = SliderBuilder.Create(
			volRow.transform, 0f, 1f, _working.SensoryAudioVol,
			val => {
				if (_suppressSensoryCallbacks) return;
				_working.SensoryAudioVol = val;
				if (DiegeticsConfig.SensoryAudioVolume != null) DiegeticsConfig.SensoryAudioVolume.Value = val;
			},
			v => $"{Mathf.RoundToInt(v * 100f)}%"
		);

		GameObject intRow = ModalBuilder.CreateRow(sensoryBox.transform, "SensoryVisualIntRow", 28f, 12f);
		TextMeshProUGUI intLbl = UiPrimitives.CreateLabel(intRow.transform, "Visual Intensity", 13f, UiTheme.TextPrimary);
		intLbl.alignment = TextAlignmentOptions.MidlineLeft;
		intLbl.raycastTarget = false;
		UiPrimitives.SetFixedSize(intLbl.gameObject.AddComponent<LayoutElement>(), 190f, 28f);
		(_sensoryVisualIntSlider, _sensoryVisualIntLabel) = SliderBuilder.Create(
			intRow.transform, 0f, 1f, _working.SensoryVisualInt,
			val => {
				if (_suppressSensoryCallbacks) return;
				_working.SensoryVisualInt = val;
				if (DiegeticsConfig.SensoryVisualIntensity != null) DiegeticsConfig.SensoryVisualIntensity.Value = val;
			},
			v => $"{Mathf.RoundToInt(v * 100f)}%"
		);

		SyncSensoryControlsToUi();
	}

	/// <summary>
	/// Switches between Page 1 (HUD &amp; Interface) and Page 2 (Sensory Health &amp; Accessibility).
	/// </summary>
	private void ShowPage(int pageIndex) {
		_currentPage = Mathf.Clamp(pageIndex, 0, 1);
		if (_page1Root != null) _page1Root.SetActive(_currentPage == 0);
		if (_page2Root != null) _page2Root.SetActive(_currentPage == 1);
		if (_backButtonGo != null) _backButtonGo.SetActive(_currentPage == 1);
		if (_nextButtonGo != null) _nextButtonGo.SetActive(_currentPage == 0);
		if (_applyButtonGo != null) _applyButtonGo.SetActive(_currentPage == 1);

		if (_stepLabel != null) {
			_stepLabel.text = _currentPage == 0
				? "STEP 1 OF 2: HUD & INTERFACE"
				: "STEP 2 OF 2: HEALTH & SENSORY";
		}
		if (_subtitleLabel != null) {
			_subtitleLabel.text = _currentPage == 0
				? "Pick a HUD preset. You can change this any time in the config."
				: "Audio and visual health feedback. Independent of your HUD preset.";
		}
	}

	/// <summary>
	/// Handles preset selection from the Sensory Preset dropdown on Page 2.
	/// </summary>
	private void OnSensoryPresetDropdownChanged(int index) {
		if (_suppressSensoryCallbacks) return;
		SensoryPreset preset = (SensoryPreset)Mathf.Clamp(index, 0, (int)SensoryPreset.Custom);
		_working.SensoryPreset = preset;

		if (preset != SensoryPreset.Custom) {
			DiegeticsConfig.GetPresetSensoryFlags(
				preset,
				out _working.SensoryAudio,
				out _working.SensoryVisuals,
				out _working.SensoryTinnitus,
				out _working.SensoryMotion,
				out _working.SensoryFlashes
			);
			DiegeticsConfig.SyncCustomSensoryFromPreset(preset);
		}

		if (DiegeticsConfig.ActiveSensoryPreset != null) {
			DiegeticsConfig.ActiveSensoryPreset.Value = preset;
		}
		SyncSensoryControlsToUi();
	}

	/// <summary>
	/// Switches the sensory preset to <see cref="SensoryPreset.Custom"/> when the player tweaks an individual override.
	/// </summary>
	private void PromoteSensoryToCustom() {
		_working.SensoryPreset = SensoryPreset.Custom;
		_working.WriteSensoryToConfig();
		SyncSensoryControlsToUi();
	}

	/// <summary>
	/// Updates Page 2 dropdown, description, toggles, and sliders from the current working state without firing callbacks.
	/// </summary>
	private void SyncSensoryControlsToUi() {
		_suppressSensoryCallbacks = true;
		try {
			_sensoryPresetDropdown?.SetValueWithoutNotify((int)_working.SensoryPreset);
			if (_sensoryPresetDesc != null) {
				_sensoryPresetDesc.text = _working.SensoryPreset switch {
					SensoryPreset.Off => "Disabled.",
					SensoryPreset.Accessible => "Softer visuals. No tinnitus, camera motion, or flashes.",
					SensoryPreset.Standard => "Balanced audio and visuals. Tinnitus off.",
					SensoryPreset.FullImmersion => "Everything on at full strength.",
					SensoryPreset.AudioOnly => "Sound cues only.",
					SensoryPreset.VisualOnly => "Visual cues only.",
					_ => "Custom settings."
				};
			}
			_sensoryAudioToggle?.SetIsOnWithoutNotify(_working.SensoryAudio);
			_sensoryVisualsToggle?.SetIsOnWithoutNotify(_working.SensoryVisuals);
			_sensoryTinnitusToggle?.SetIsOnWithoutNotify(_working.SensoryTinnitus);
			_sensoryMotionToggle?.SetIsOnWithoutNotify(_working.SensoryMotion);
			_sensoryFlashesToggle?.SetIsOnWithoutNotify(_working.SensoryFlashes);
			_sensoryAudioVolSlider?.SetValueWithoutNotify(_working.SensoryAudioVol);
			if (_sensoryAudioVolLabel != null) _sensoryAudioVolLabel.text = $"{Mathf.RoundToInt(_working.SensoryAudioVol * 100f)}%";
			_sensoryVisualIntSlider?.SetValueWithoutNotify(_working.SensoryVisualInt);
			if (_sensoryVisualIntLabel != null) _sensoryVisualIntLabel.text = $"{Mathf.RoundToInt(_working.SensoryVisualInt * 100f)}%";
		} finally {
			_suppressSensoryCallbacks = false;
		}
	}

	/// <summary>
	/// Adds a clickable HUD preset card with a live procedural schematic preview.
	/// </summary>
	private void AddPresetCard(Transform parent, HudPreset preset, string title, string description) {
		GameObject cardObj = UiPrimitives.CreateChild(
			parent,
			$"Preset_{preset}",
			typeof(RectTransform),
			typeof(Image),
			typeof(Button),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		Image bg = UiPrimitives.ConfigureSlicedImage(cardObj.GetComponent<Image>(), UiAssets.ButtonSurface, Color.white);
		UiPrimitives.ConfigureVerticalLayout(
			cardObj.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(10, 10, 10, 10));
		LayoutElement cardLe = cardObj.GetComponent<LayoutElement>();
		cardLe.minWidth = 0f;
		cardLe.preferredWidth = 0f;
		cardLe.flexibleWidth = 1f;
		cardLe.preferredHeight = 206f;

		Image selBorder = UiPrimitives.CreateStretchedImage(
			cardObj.transform,
			"SelectedBorder",
			UiAssets.AccentOutline,
			UiTheme.AccentOrange,
			raycastTarget: false,
			sliced: true,
			ignoreLayout: true
		);
		selBorder.enabled = false;

		GameObject previewGo = UiPrimitives.CreateChild(cardObj.transform, "Preview", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(previewGo.GetComponent<LayoutElement>(), 96f, flexibleWidth: 1f);
		RawImage raw = previewGo.GetComponent<RawImage>();
		raw.raycastTarget = false;
		Texture2D tex = new(PreviewW, PreviewH, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Point,
			wrapMode = TextureWrapMode.Clamp
		};
		raw.texture = tex;

		TextMeshProUGUI titleLbl = UiPrimitives.CreateLabel(cardObj.transform, title.ToUpperInvariant(), 14f, UiTheme.TextPrimary, FontStyles.Bold);
		titleLbl.alignment = TextAlignmentOptions.MidlineLeft;
		titleLbl.enableWordWrapping = false;
		titleLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(titleLbl.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		TextMeshProUGUI descLbl = UiPrimitives.CreateLabel(cardObj.transform, description, 12f, UiTheme.TextMuted);
		descLbl.alignment = TextAlignmentOptions.TopLeft;
		descLbl.enableWordWrapping = true;
		descLbl.lineSpacing = 12f;
		descLbl.raycastTarget = false;
		LayoutElement descLe = descLbl.gameObject.AddComponent<LayoutElement>();
		descLe.flexibleWidth = 1f;
		descLe.flexibleHeight = 1f;

		UiPrimitives.ConfigureButton(cardObj.GetComponent<Button>(), bg, UiTheme.RaisedControlColors, () => {
			_working.HudPreset = preset;
			if (DiegeticsConfig.ActiveHudPreset != null) {
				DiegeticsConfig.ActiveHudPreset.Value = preset;
			}
			RefreshSelectionAndPreviews();
		});
		UiAudio.Attach(cardObj);

		_cards.Add(new PresetCard {
			Preset = preset,
			SelectionBorder = selBorder,
			PreviewTex = tex
		});
	}

	/// <summary>
	/// Creates a wide labelled checkbox toggle inside <paramref name="parent"/>.
	/// </summary>
	private static Toggle AddOptionToggle(Transform parent, string label, bool initialValue, Action<bool> onChanged) {
		Toggle toggle = ButtonBuilder.CreateCheckbox(parent, label, onChanged);
		TextMeshProUGUI lbl = toggle.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) {
			lbl.rectTransform.sizeDelta = new Vector2(680f, 22f);
		}
		toggle.SetIsOnWithoutNotify(initialValue);
		return toggle;
	}

	/// <summary>
	/// Updates the active card highlight and redraws all preset schematic previews.
	/// </summary>
	private void RefreshSelectionAndPreviews() {
		for (int i = 0; i < _cards.Count; i++) {
			PresetCard card = _cards[i];
			if (card.SelectionBorder != null) {
				card.SelectionBorder.enabled = card.Preset == _working.HudPreset;
			}
			if (card.PreviewTex != null) {
				RenderPresetSchematic(card.PreviewTex, card.Preset, _working.ContextualHud);
			}
		}
	}

	/// <summary>
	/// Draws a crisp miniature Stationeers HUD wireframe showing which groups stay visible for <paramref name="preset"/>.
	/// </summary>
	private void RenderPresetSchematic(Texture2D tex, HudPreset preset, bool contextualHud) {
		Color32[] px = _previewBuffer;
		Color32 bg = UiTheme.Rgb(16, 18, 22);
		Color32 border = UiTheme.Rgb(58, 62, 70);
		Color32 active = UiTheme.Rgb(196, 204, 216);
		Color32 accent = UiTheme.AccentOrange;
		Color32 contextual = UiTheme.WithAlpha(UiTheme.AccentOrange, 0.45f);
		Color32 hidden = UiTheme.Rgb(30, 33, 38);

		for (int i = 0; i < px.Length; i++) px[i] = bg;

		DrawRectOutline(px, 0, 0, PreviewW, PreviewH, border);
		FillRect(px, PreviewW / 2 - 1, PreviewH / 2 - 1, 2, 2, active);

		bool showHints = preset == HudPreset.None;
		bool showPortrait = preset == HudPreset.None;
		bool showVitals = preset == HudPreset.None || preset == HudPreset.Basic;
		bool showAlerts = preset != HudPreset.Immersive;

		FillRect(px, 6, PreviewH - 12, 42, 6, showHints ? active : hidden);
		FillRect(px, PreviewW - 22, PreviewH - 12, 16, 6, showAlerts ? accent : hidden);

		Color32 handsClothCol = contextualHud ? contextual : active;
		for (int s = 0; s < 5; s++) {
			FillRect(px, 6, 14 + s * 10, 7, 7, handsClothCol);
		}
		FillRect(px, PreviewW / 2 - 13, 6, 11, 11, handsClothCol);
		FillRect(px, PreviewW / 2 + 2, 6, 11, 11, handsClothCol);

		if (showPortrait) {
			FillRect(px, PreviewW - 44, 6, 20, 14, showVitals ? active : hidden);
			FillRect(px, PreviewW - 21, 6, 15, 18, active);
		} else {
			FillRect(px, PreviewW - 26, 6, 20, 14, showVitals ? active : hidden);
		}

		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>
	/// Fills a clamped axis-aligned rectangle in the schematic pixel buffer.
	/// </summary>
	private static void FillRect(Color32[] px, int x, int y, int w, int h, Color32 col) {
		int x0 = Mathf.Max(0, x);
		int y0 = Mathf.Max(0, y);
		int x1 = Mathf.Min(PreviewW, x + w);
		int y1 = Mathf.Min(PreviewH, y + h);
		for (int py = y0; py < y1; py++) {
			int row = py * PreviewW;
			for (int pxIdx = x0; pxIdx < x1; pxIdx++) {
				px[row + pxIdx] = col;
			}
		}
	}

	/// <summary>
	/// Draws a 1-pixel outline around a rectangle in the schematic pixel buffer.
	/// </summary>
	private static void DrawRectOutline(Color32[] px, int x, int y, int w, int h, Color32 col) {
		FillRect(px, x, y, w, 1, col);
		FillRect(px, x, y + h - 1, w, 1, col);
		FillRect(px, x, y, 1, h, col);
		FillRect(px, x + w - 1, y, 1, h, col);
	}

	/// <summary>
	/// Persists both pages' selected defaults, marks first-run setup complete, and closes the wizard.
	/// </summary>
	private void ApplyAndClose() {
		_working.WriteAllToConfig();
		if (DiegeticsConfig.HasCompletedFirstRunSetup != null) DiegeticsConfig.HasCompletedFirstRunSetup.Value = true;
		DiegeticsConfig.Save();

		CloseWithoutSaving();
	}

	/// <summary>
	/// Reverts any live preview edits across both pages back to the values captured on open and closes without saving.
	/// </summary>
	private void RevertAndClose() {
		_initial.WriteAllToConfig();
		CloseWithoutSaving();
	}

	/// <summary>
	/// Hides the wizard panel and releases modal input focus without marking setup complete.
	/// </summary>
	private void CloseWithoutSaving() {
		if (_modalRoot != null) {
			_modalRoot.SetActive(false);
		}
		ReleaseModalInput();
	}
}
