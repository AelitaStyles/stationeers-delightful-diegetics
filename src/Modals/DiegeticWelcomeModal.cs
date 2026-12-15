// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.SensoryKit;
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
		/// Captures the current configuration values from <see cref="DiegeticsConfig"/> and <see cref="SensoryConfig"/>.
		/// </summary>
		public static WizardSettings CaptureFromConfig() => new() {
			HudPreset = DiegeticsConfig.ActiveHudPreset?.Value ?? HudPreset.Basic,
			ContextualHud = DiegeticsConfig.ContextualHud?.Value ?? false,
			InlineInputs = DiegeticsConfig.InlineScreenInputs?.Value ?? true,
			BlockStationpedia = DiegeticsConfig.BlockVanillaStationpedia?.Value ?? false,
			SensoryPreset = SensoryConfig.ActiveSensoryPreset?.Value ?? SensoryPreset.Standard,
			SensoryAudio = SensoryConfig.EffectiveSensoryAudio,
			SensoryVisuals = SensoryConfig.EffectiveSensoryVisuals,
			SensoryTinnitus = SensoryConfig.EffectiveSensoryTinnitus,
			SensoryMotion = SensoryConfig.EffectiveSensoryMotionEffects,
			SensoryFlashes = SensoryConfig.EffectiveSensoryRadiationFlashes,
			SensoryAudioVol = SensoryConfig.SensoryAudioVolume?.Value ?? 0.85f,
			SensoryVisualInt = SensoryConfig.SensoryVisualIntensity?.Value ?? 0.85f
		};

		/// <summary>
		/// Writes all HUD and sensory fields into <see cref="DiegeticsConfig"/> and <see cref="SensoryConfig"/>.
		/// </summary>
		public readonly void WriteAllToConfig() {
			if (DiegeticsConfig.ActiveHudPreset != null) DiegeticsConfig.ActiveHudPreset.Value = HudPreset;
			if (DiegeticsConfig.ContextualHud != null) DiegeticsConfig.ContextualHud.Value = ContextualHud;
			if (DiegeticsConfig.InlineScreenInputs != null) DiegeticsConfig.InlineScreenInputs.Value = InlineInputs;
			if (DiegeticsConfig.BlockVanillaStationpedia != null) DiegeticsConfig.BlockVanillaStationpedia.Value = BlockStationpedia;
			WriteSensoryToConfig();
		}

		/// <summary>
		/// Writes Page 2 sensory preset, overrides, and sliders into <see cref="SensoryConfig"/>.
		/// Only overwrites <c>[Sensory.Custom]</c> entries when the active preset is <see cref="SensoryPreset.Custom"/>.
		/// </summary>
		public readonly void WriteSensoryToConfig() {
			if (SensoryConfig.ActiveSensoryPreset != null) SensoryConfig.ActiveSensoryPreset.Value = SensoryPreset;
			if (SensoryPreset == SensoryPreset.Custom) {
				if (SensoryConfig.CustomSensoryAudio != null) SensoryConfig.CustomSensoryAudio.Value = SensoryAudio;
				if (SensoryConfig.CustomSensoryVisuals != null) SensoryConfig.CustomSensoryVisuals.Value = SensoryVisuals;
				if (SensoryConfig.CustomSensoryTinnitus != null) SensoryConfig.CustomSensoryTinnitus.Value = SensoryTinnitus;
				if (SensoryConfig.CustomSensoryMotionEffects != null) SensoryConfig.CustomSensoryMotionEffects.Value = SensoryMotion;
				if (SensoryConfig.CustomSensoryRadiationFlashes != null) SensoryConfig.CustomSensoryRadiationFlashes.Value = SensoryFlashes;
			}
			if (SensoryConfig.SensoryAudioVolume != null) SensoryConfig.SensoryAudioVolume.Value = SensoryAudioVol;
			if (SensoryConfig.SensoryVisualIntensity != null) SensoryConfig.SensoryVisualIntensity.Value = SensoryVisualInt;
		}
	}

	private static readonly SingletonModalHost<DiegeticWelcomeModal> Host = new("DelightfulDiegetics_WelcomeModalHost");

	private readonly List<PresetCard> _cards = new();
	private readonly Color32[] _previewBuffer = new Color32[PreviewW * PreviewH];
	private GameObject _modalRoot;
	private TextMeshProUGUI _stepLabel;
	private TextMeshProUGUI _subtitleLabel;
	private GameObject _page1Root;
	private GameObject _page2Root;
	private CanvasGroup _page2Group;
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
		Host.GetOrCreate();
	}

	/// <summary>
	/// Closes the wizard (reverting any unapplied live preview edits) and resets session gating on world teardown.
	/// </summary>
	public static void ClearSessionState() {
		DiegeticWelcomeModal inst = Host.Current;
		if (inst == null) return;
		inst._clearGameplayTimer = 0f;
		inst._shownThisSession = false;
		if (inst.IsModalInputAcquired) {
			inst.RevertAndClose();
		} else {
			inst.CloseWithoutSaving();
		}
	}

	/// <summary>
	/// Reverts any unsaved preview edits and destroys the wizard host and preview textures on plugin unload.
	/// </summary>
	public static void Shutdown() {
		DiegeticWelcomeModal inst = Host.Current;
		if (inst != null && inst.IsModalInputAcquired) {
			inst.RevertAndClose();
		}
		Host.Reset();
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
		if (GameManager.IsBatchMode) return;
		if (IsModalInputAcquired) {
			if (GameManager.GameState != GameState.Running) {
				RevertAndClose();
			}
			return;
		}
		if (_shownThisSession) return;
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
		Host.NotifyDestroyed(this);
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
			"Choose a HUD preset (changeable in config).",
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
		_page1Root = ModalBuilder.CreateSection(content, "Page1_Hud", spacing: 10f);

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
		_blockStationpediaToggle = AddOptionToggle(togglesBox.transform, "In-world Stationpedia only (Disable F1)", _working.BlockStationpedia, val => {
			_working.BlockStationpedia = val;
			if (DiegeticsConfig.BlockVanillaStationpedia != null) DiegeticsConfig.BlockVanillaStationpedia.Value = val;
		});
	}

	/// <summary>
	/// Builds Page 2 (Independent Sensory Health &amp; Damage Preset dropdown, Accessibility toggles, and intensity sliders).
	/// </summary>
	private void BuildPage2(Transform content) {
		_page2Root = ModalBuilder.CreateSection(content, "Page2_Sensory", spacing: 10f);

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
		(_sensoryAudioVolSlider, _sensoryAudioVolLabel) = AddPercentSliderRow(
			sensoryBox.transform, "SensoryAudioVolRow", "Audio Volume", _working.SensoryAudioVol,
			val => {
				if (_suppressSensoryCallbacks) return;
				_working.SensoryAudioVol = val;
				if (SensoryConfig.SensoryAudioVolume != null) SensoryConfig.SensoryAudioVolume.Value = val;
			});
		(_sensoryVisualIntSlider, _sensoryVisualIntLabel) = AddPercentSliderRow(
			sensoryBox.transform, "SensoryVisualIntRow", "Visual Intensity", _working.SensoryVisualInt,
			val => {
				if (_suppressSensoryCallbacks) return;
				_working.SensoryVisualInt = val;
				if (SensoryConfig.SensoryVisualIntensity != null) SensoryConfig.SensoryVisualIntensity.Value = val;
			});

		_page2Group = _page2Root.GetComponent<CanvasGroup>() ?? _page2Root.AddComponent<CanvasGroup>();
		SyncSensoryControlsToUi();
	}

	/// <summary>Creates a labelled 0..100% slider row inside the Page 2 sensory overrides panel.</summary>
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
			if (_currentPage == 0) {
				_subtitleLabel.text = "Choose a HUD preset (changeable in config).";
			} else {
				SensoryHost.RefreshYieldIfNeeded();
				bool yielded = SensoryHost.IsYielded;
				_subtitleLabel.text = yielded
					? "Managed by another installed sensory mod."
					: "Health audio and visual cues. Independent of HUD preset.";
				if (_page2Group != null) {
					_page2Group.interactable = !yielded;
					_page2Group.blocksRaycasts = !yielded;
					_page2Group.alpha = yielded ? 0.48f : 1f;
				}
			}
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
			SensoryConfig.GetPresetFlags(
				preset,
				out _working.SensoryAudio,
				out _working.SensoryVisuals,
				out _working.SensoryTinnitus,
				out _working.SensoryMotion,
				out _working.SensoryFlashes
			);
		}

		if (SensoryConfig.ActiveSensoryPreset != null) {
			SensoryConfig.ActiveSensoryPreset.Value = preset;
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
	/// Draws a miniature Stationeers HUD wireframe showing which groups stay visible for <paramref name="preset"/>.
	/// </summary>
	private void RenderPresetSchematic(Texture2D tex, HudPreset preset, bool contextualHud) {
		Color32[] px = _previewBuffer;
		Color bgColor = UiTheme.Rgb(16, 18, 22);
		Color32 bg = bgColor;
		Color32 border = UiTheme.Rgb(58, 62, 70);
		Color32 active = UiTheme.Rgb(196, 204, 216);
		Color32 accent = UiTheme.AccentOrange;
		Color32 contextual = Color.Lerp(bgColor, UiTheme.AccentOrange, 0.45f);
		Color32 hidden = UiTheme.Rgb(30, 33, 38);

		PixelDrawing.Fill(px, bg);

		PixelDrawing.DrawRectOutline(px, PreviewW, PreviewH, 0, 0, PreviewW, PreviewH, border, thickness: 1);
		PixelDrawing.FillRect(px, PreviewW, PreviewH, PreviewW / 2 - 1, PreviewH / 2 - 1, 2, 2, active);

		bool showHints = preset == HudPreset.None;
		bool showPortrait = preset == HudPreset.None;
		bool showVitals = preset == HudPreset.None || preset == HudPreset.Basic;
		bool showAlerts = preset != HudPreset.Immersive;

		PixelDrawing.FillRect(px, PreviewW, PreviewH, 6, PreviewH - 12, 42, 6, showHints ? active : hidden);
		PixelDrawing.FillRect(px, PreviewW, PreviewH, PreviewW - 22, PreviewH - 12, 16, 6, showAlerts ? accent : hidden);

		Color32 handsClothCol = contextualHud ? contextual : active;
		for (int s = 0; s < 5; s++) {
			PixelDrawing.FillRect(px, PreviewW, PreviewH, 6, 14 + s * 10, 7, 7, handsClothCol);
		}
		PixelDrawing.FillRect(px, PreviewW, PreviewH, PreviewW / 2 - 13, 6, 11, 11, handsClothCol);
		PixelDrawing.FillRect(px, PreviewW, PreviewH, PreviewW / 2 + 2, 6, 11, 11, handsClothCol);

		if (showPortrait) {
			PixelDrawing.FillRect(px, PreviewW, PreviewH, PreviewW - 44, 6, 20, 14, showVitals ? active : hidden);
			PixelDrawing.FillRect(px, PreviewW, PreviewH, PreviewW - 21, 6, 15, 18, active);
		} else {
			PixelDrawing.FillRect(px, PreviewW, PreviewH, PreviewW - 26, 6, 20, 14, showVitals ? active : hidden);
		}

		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>
	/// Persists both pages' selected defaults, marks first-run setup complete, and closes the wizard.
	/// </summary>
	private void ApplyAndClose() {
		if (_working.SensoryPreset != SensoryPreset.Custom) {
			SensoryConfig.SyncCustomFromPreset(_working.SensoryPreset);
		}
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
