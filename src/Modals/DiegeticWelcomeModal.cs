// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Stationeers.SensoryKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Two-page "Choose Your Defaults" UIKit setup wizard shown after 1.5 consecutive seconds of
/// modal-free, non-tutorial gameplay when <see cref="DiegeticsConfig.HasCompletedFirstRunSetup"/>
/// is <c>false</c>. Page 1 configures HUD presets and interface options; Page 2 independently
/// configures progressive sensory health/damage feedback presets and accessibility controls.
/// </summary>
internal sealed class DiegeticWelcomeModal : ModalWindowBase {
	private const float StartupClearDelaySeconds = 1.5f;

	private static readonly SingletonModalHost<DiegeticWelcomeModal> Host = new("DelightfulDiegetics_WelcomeModalHost");

	private readonly WelcomeModalPresenter _presenter = new();

	private int _currentPage;
	private bool _suppressSensoryCallbacks;
	private WelcomeWizardSettings _working;
	private WelcomeWizardSettings _initial;

	private float _clearGameplayTimer;
	private bool _shownThisSession;

	/// <inheritdoc />
	protected override string InputStateKey => "DelightfulDiegetics_WelcomeModal";

	/// <summary>
	/// Ensures the persistent startup watcher exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (!GameManager.IsBatchMode) {
			Host.GetOrCreate();
		}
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
			_currentPage = _presenter.ShowPage(1);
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
		if (!ShouldWatchFirstRun()) return;
		TickStartupDelay();
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		base.OnDestroy();
		_presenter.DestroyResources();
		Host.NotifyDestroyed(this);
	}

	private bool ShouldWatchFirstRun() {
		if (_shownThisSession) return false;
		return DiegeticsConfig.HasCompletedFirstRunSetup != null && !DiegeticsConfig.HasCompletedFirstRunSetup.Value;
	}

	private void TickStartupDelay() {
		if (!IsGameplayClearForStartupModal()) {
			_clearGameplayTimer = 0f;
			return;
		}

		_clearGameplayTimer += Time.unscaledDeltaTime;
		if (_clearGameplayTimer >= StartupClearDelaySeconds) {
			_shownThisSession = true;
			OpenWizard();
		}
	}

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

	private void OpenWizard() {
		_initial = WelcomeWizardSettings.CaptureFromConfig();
		_working = _initial;
		if (_working.HudPreset == HudPreset.Custom) {
			_working.HudPreset = HudPreset.Basic;
		}

		_currentPage = 0;
		_suppressSensoryCallbacks = true;
		try {
			_presenter.Open(in _working, CreateCallbacks());
		} finally {
			_suppressSensoryCallbacks = false;
		}
		AcquireModalInput();
	}

	private WelcomeModalCallbacks CreateCallbacks() => new() {
		OnPresetSelected = OnPresetSelected,
		OnContextualChanged = OnContextualChanged,
		OnInlineInputsChanged = OnInlineInputsChanged,
		OnBlockStationpediaChanged = OnBlockStationpediaChanged,
		OnSensoryPresetChanged = OnSensoryPresetDropdownChanged,
		OnSensoryAudioChanged = val => OnSensoryToggleChanged(ref _working.SensoryAudio, val),
		OnSensoryVisualsChanged = val => OnSensoryToggleChanged(ref _working.SensoryVisuals, val),
		OnSensoryTinnitusChanged = val => OnSensoryToggleChanged(ref _working.SensoryTinnitus, val),
		OnSensoryMotionChanged = val => OnSensoryToggleChanged(ref _working.SensoryMotion, val),
		OnSensoryFlashesChanged = val => OnSensoryToggleChanged(ref _working.SensoryFlashes, val),
		OnSensoryAudioVolChanged = OnSensoryAudioVolChanged,
		OnSensoryVisualIntChanged = OnSensoryVisualIntChanged,
		OnBackClicked = () => _currentPage = _presenter.ShowPage(0),
		OnNextClicked = () => _currentPage = _presenter.ShowPage(1),
		OnApplyClicked = ApplyAndClose
	};

	private void OnPresetSelected(HudPreset preset) {
		_working.HudPreset = preset;
		if (DiegeticsConfig.ActiveHudPreset != null) {
			DiegeticsConfig.ActiveHudPreset.Value = preset;
		}
		_presenter.RefreshSelectionAndPreviews(in _working);
	}

	private void OnContextualChanged(bool val) {
		_working.ContextualHud = val;
		if (DiegeticsConfig.ContextualHud != null) DiegeticsConfig.ContextualHud.Value = val;
		_presenter.RefreshSelectionAndPreviews(in _working);
	}

	private void OnInlineInputsChanged(bool val) {
		_working.InlineInputs = val;
		if (DiegeticsConfig.InlineScreenInputs != null) DiegeticsConfig.InlineScreenInputs.Value = val;
	}

	private void OnBlockStationpediaChanged(bool val) {
		_working.BlockStationpedia = val;
		if (DiegeticsConfig.BlockVanillaStationpedia != null) DiegeticsConfig.BlockVanillaStationpedia.Value = val;
	}

	private void OnSensoryToggleChanged(ref bool field, bool val) {
		if (_suppressSensoryCallbacks) return;
		field = val;
		PromoteSensoryToCustom();
	}

	private void OnSensoryAudioVolChanged(float val) {
		if (_suppressSensoryCallbacks) return;
		_working.SensoryAudioVol = val;
		if (SensoryConfig.SensoryAudioVolume != null) SensoryConfig.SensoryAudioVolume.Value = val;
	}

	private void OnSensoryVisualIntChanged(float val) {
		if (_suppressSensoryCallbacks) return;
		_working.SensoryVisualInt = val;
		if (SensoryConfig.SensoryVisualIntensity != null) SensoryConfig.SensoryVisualIntensity.Value = val;
	}

	private void OnSensoryPresetDropdownChanged(int index) {
		if (_suppressSensoryCallbacks) return;
		SensoryPreset preset = (SensoryPreset)Mathf.Clamp(index, 0, (int)SensoryPreset.Custom);
		_working.SensoryPreset = preset;

		if (preset != SensoryPreset.Custom) {
			SensoryPresetFlags flags = SensoryConfig.GetPresetFlags(preset);
			_working.SensoryAudio = flags.Audio;
			_working.SensoryVisuals = flags.Visuals;
			_working.SensoryTinnitus = flags.Tinnitus;
			_working.SensoryMotion = flags.Motion;
			_working.SensoryFlashes = flags.Flashes;
		}

		if (SensoryConfig.ActiveSensoryPreset != null) {
			SensoryConfig.ActiveSensoryPreset.Value = preset;
		}
		SyncSensoryControlsToUi();
	}

	private void PromoteSensoryToCustom() {
		_working.SensoryPreset = SensoryPreset.Custom;
		_working.WriteSensoryToConfig();
		SyncSensoryControlsToUi();
	}

	private void SyncSensoryControlsToUi() {
		_suppressSensoryCallbacks = true;
		try {
			_presenter.SyncSensoryControls(in _working);
		} finally {
			_suppressSensoryCallbacks = false;
		}
	}

	private void ApplyAndClose() {
		if (_working.SensoryPreset != SensoryPreset.Custom) {
			SensoryConfig.SyncCustomFromPreset(_working.SensoryPreset);
		}
		_working.WriteAllToConfig();
		if (DiegeticsConfig.HasCompletedFirstRunSetup != null) DiegeticsConfig.HasCompletedFirstRunSetup.Value = true;
		DiegeticsConfig.Save();

		CloseWithoutSaving();
	}

	private void RevertAndClose() {
		_initial.WriteAllToConfig();
		CloseWithoutSaving();
	}

	private void CloseWithoutSaving() {
		_presenter.Hide();
		ReleaseModalInput();
	}
}
