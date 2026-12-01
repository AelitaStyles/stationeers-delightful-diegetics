// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using BepInEx.Configuration;
using Stationeers.UiKit;

namespace DelightfulDiegetics;

/// <summary>
/// Built-in HUD visibility presets for <see cref="HUD.DiegeticHudController"/>.
/// </summary>
public enum HudPreset {
	/// <summary>Leave all vanilla HUD panels untouched.</summary>
	None,

	/// <summary>Hide character portrait plus non-tutorial F1/F2 prompts, Helper Hints, and control hints.</summary>
	Basic,

	/// <summary>Basic plus Vitals, World telemetry, Jetpack, and Compass/Speed.</summary>
	Normal,

	/// <summary>Normal plus visual Suit Alerts, 3D visor HUD, and suit-aware alert audio.</summary>
	Immersive,

	/// <summary>Use individual per-group toggles under the [HUD.Custom] config section.</summary>
	Custom
}

/// <summary>
/// Built-in presets for progressive sensory health and damage feedback.
/// </summary>
public enum SensoryPreset {
	/// <summary>Disable all progressive sensory audio and visual health cues.</summary>
	Off,

	/// <summary>Full progressive symptoms with tinnitus, camera motion, and radiation flashes disabled at gentler visual intensity.</summary>
	Accessible,

	/// <summary>Balanced progressive audio and realistic visual symptoms (tinnitus opt-in / off by default).</summary>
	Standard,

	/// <summary>All progressive audio and visual cues enabled at full fidelity, including tinnitus, tremor, flinch, and radiation flashes.</summary>
	FullImmersion,

	/// <summary>Progressive biological and Droid audio cues only; no visual overlays.</summary>
	AudioOnly,

	/// <summary>Realistic visual symptom overlays only; no added sensory audio.</summary>
	VisualOnly,

	/// <summary>Use individual toggles and sliders under the [Sensory.Custom] config section.</summary>
	Custom
}

/// <summary>
/// BepInEx configuration entries for Delightful Diegetics.
/// </summary>
internal static class DiegeticsConfig {
	private static ConfigFile _config;

	/// <summary>
	/// Whether the player has completed the first-start "Choose Your Defaults" setup screen.
	/// </summary>
	public static ConfigEntry<bool> HasCompletedFirstRunSetup { get; private set; }

	/// <summary>
	/// Active HUD hiding preset.
	/// </summary>
	public static ConfigEntry<HudPreset> ActiveHudPreset { get; private set; }

	/// <summary>
	/// When <c>true</c>, hides the Hands and Clothing strips until revealed by Alt hold,
	/// inventory windows, hand swaps, or slot hotkeys.
	/// </summary>
	public static ConfigEntry<bool> ContextualHud { get; private set; }

	/// <summary>
	/// Seconds of inactivity (after releasing Alt and closing inventory windows) before Contextual HUD fades out.
	/// </summary>
	public static ConfigEntry<float> ContextualHudFadeDelay { get; private set; }

	/// <summary>
	/// Overall opacity multiplier for the 3D helmet visor and biometrics optical HUD.
	/// </summary>
	public static ConfigEntry<float> VisorHudOpacity { get; private set; }

	/// <summary>Custom preset: hide the bottom-right character portrait card.</summary>
	public static ConfigEntry<bool> CustomHidePortrait { get; private set; }

	/// <summary>Custom preset: hide F1/F2 prompts, Helper Hints window, and control hints outside tutorials.</summary>
	public static ConfigEntry<bool> CustomHideMetaHints { get; private set; }

	/// <summary>Custom preset: hide Vitals, World telemetry, Jetpack, and Compass/Speed.</summary>
	public static ConfigEntry<bool> CustomHideVitalsAndWorld { get; private set; }

	/// <summary>Custom preset: hide visual Suit Alert icons (suit voice audio stays active).</summary>
	public static ConfigEntry<bool> CustomHideSuitAlerts { get; private set; }

	/// <summary>Custom preset: hide the 2D hover info tooltip box while keeping the 3D selection outline.</summary>
	public static ConfigEntry<bool> CustomHideHoverTooltip { get; private set; }

	/// <summary>Custom preset: enable the 3D helmet visor and biometrics sensor optical HUD.</summary>
	public static ConfigEntry<bool> CustomEnableVisorHud { get; private set; }

	/// <summary>Custom preset: require a powered suit for robotic StatusUpdates voice callouts and alert beeps.</summary>
	public static ConfigEntry<bool> CustomSuitAwareAlerts { get; private set; }

	/// <summary>
	/// When <c>true</c>, UIKit screen text fields capture keyboard input directly on the 3D screen
	/// instead of opening popup modals.
	/// </summary>
	public static ConfigEntry<bool> InlineScreenInputs { get; private set; }

	/// <summary>
	/// When <c>true</c>, routes vanilla <c>InputWindow</c>, <c>ConfirmationPanel</c>, and <c>PromptPanel</c>
	/// popups through Stationeers UIKit modals.
	/// </summary>
	public static ConfigEntry<bool> UseUiKitGameModals { get; private set; }

	/// <summary>
	/// When <c>true</c>, suppresses the 2D F1 Stationpedia modal outside tutorials for tablet-only play.
	/// </summary>
	public static ConfigEntry<bool> BlockVanillaStationpedia { get; private set; }

	/// <summary>
	/// Active progressive sensory health/damage feedback preset (independent of HUD preset).
	/// </summary>
	public static ConfigEntry<SensoryPreset> ActiveSensoryPreset { get; private set; }

	/// <summary>Master volume multiplier for sensory health/damage audio cues (0.0 to 1.0).</summary>
	public static ConfigEntry<float> SensoryAudioVolume { get; private set; }

	/// <summary>Master intensity multiplier for realistic visual health/damage overlays (0.0 to 1.0).</summary>
	public static ConfigEntry<float> SensoryVisualIntensity { get; private set; }

	/// <summary>Custom preset: enable progressive sensory audio cues.</summary>
	public static ConfigEntry<bool> CustomSensoryAudio { get; private set; }

	/// <summary>Custom preset: enable realistic visual health/damage overlays.</summary>
	public static ConfigEntry<bool> CustomSensoryVisuals { get; private set; }

	/// <summary>Custom preset / accessibility: enable high-frequency concussion tinnitus on severe stun spikes.</summary>
	public static ConfigEntry<bool> CustomSensoryTinnitus { get; private set; }

	/// <summary>Custom preset / motion comfort: enable subtle impact flinch and hypothermia micro-tremor.</summary>
	public static ConfigEntry<bool> CustomSensoryMotionEffects { get; private set; }

	/// <summary>Custom preset / photosensitivity: enable CMOS radiation sparkles and cosmic-ray phosphene flashes.</summary>
	public static ConfigEntry<bool> CustomSensoryRadiationFlashes { get; private set; }

	/// <summary>Whether progressive sensory audio cues are currently active.</summary>
	public static bool EffectiveSensoryAudio {
		get {
			SensoryPreset preset = ActiveSensoryPreset?.Value ?? SensoryPreset.Standard;
			if (preset == SensoryPreset.Custom) return CustomSensoryAudio?.Value ?? true;
			GetPresetSensoryFlags(preset, out bool audio, out _, out _, out _, out _);
			return audio;
		}
	}

	/// <summary>Whether realistic sensory visual overlays are currently active.</summary>
	public static bool EffectiveSensoryVisuals {
		get {
			SensoryPreset preset = ActiveSensoryPreset?.Value ?? SensoryPreset.Standard;
			if (preset == SensoryPreset.Custom) return CustomSensoryVisuals?.Value ?? true;
			GetPresetSensoryFlags(preset, out _, out bool visuals, out _, out _, out _);
			return visuals;
		}
	}

	/// <summary>Whether concussion tinnitus audio is active (opt-in: FullImmersion or Custom only).</summary>
	public static bool EffectiveSensoryTinnitus {
		get {
			if (!EffectiveSensoryAudio) return false;
			SensoryPreset preset = ActiveSensoryPreset?.Value ?? SensoryPreset.Standard;
			if (preset == SensoryPreset.Custom) return CustomSensoryTinnitus?.Value ?? false;
			GetPresetSensoryFlags(preset, out _, out _, out bool tinnitus, out _, out _);
			return tinnitus;
		}
	}

	/// <summary>Whether camera impact flinch and hypothermia micro-tremor are active.</summary>
	public static bool EffectiveSensoryMotionEffects {
		get {
			if (!EffectiveSensoryVisuals) return false;
			SensoryPreset preset = ActiveSensoryPreset?.Value ?? SensoryPreset.Standard;
			if (preset == SensoryPreset.Custom) return CustomSensoryMotionEffects?.Value ?? true;
			GetPresetSensoryFlags(preset, out _, out _, out _, out bool motion, out _);
			return motion;
		}
	}

	/// <summary>Whether radiation CMOS sparkles and retinal phosphene flashes are active.</summary>
	public static bool EffectiveSensoryRadiationFlashes {
		get {
			if (!EffectiveSensoryVisuals) return false;
			SensoryPreset preset = ActiveSensoryPreset?.Value ?? SensoryPreset.Standard;
			if (preset == SensoryPreset.Custom) return CustomSensoryRadiationFlashes?.Value ?? true;
			GetPresetSensoryFlags(preset, out _, out _, out _, out _, out bool flashes);
			return flashes;
		}
	}

	/// <summary>Effective sensory audio volume multiplier (0.0 to 1.0).</summary>
	public static float EffectiveSensoryAudioVolume {
		get {
			if (!EffectiveSensoryAudio) return 0f;
			float userVol = SensoryAudioVolume != null ? UnityEngine.Mathf.Clamp01(SensoryAudioVolume.Value) : 0.85f;
			return ActiveSensoryPreset?.Value == SensoryPreset.Accessible ? userVol * 0.85f : userVol;
		}
	}

	/// <summary>Effective sensory visual intensity multiplier (0.0 to 1.0).</summary>
	public static float EffectiveSensoryVisualIntensity {
		get {
			if (!EffectiveSensoryVisuals) return 0f;
			float userInt = SensoryVisualIntensity != null ? UnityEngine.Mathf.Clamp01(SensoryVisualIntensity.Value) : 0.85f;
			return ActiveSensoryPreset?.Value switch {
				SensoryPreset.Accessible => userInt * 0.65f,
				SensoryPreset.FullImmersion => UnityEngine.Mathf.Clamp01(userInt * 1.15f),
				_ => userInt
			};
		}
	}

	/// <summary>
	/// Resolves the canonical feature flags for a named <see cref="SensoryPreset"/>.
	/// </summary>
	public static void GetPresetSensoryFlags(
		SensoryPreset preset,
		out bool audio,
		out bool visuals,
		out bool tinnitus,
		out bool motion,
		out bool flashes
	) {
		audio = preset is not (SensoryPreset.Off or SensoryPreset.VisualOnly);
		visuals = preset is not (SensoryPreset.Off or SensoryPreset.AudioOnly);
		tinnitus = preset == SensoryPreset.FullImmersion;
		motion = preset is SensoryPreset.Standard or SensoryPreset.FullImmersion or SensoryPreset.VisualOnly;
		flashes = preset is SensoryPreset.Standard or SensoryPreset.FullImmersion or SensoryPreset.VisualOnly;
	}

	/// <summary>
	/// Synchronises the <c>[Sensory.Custom]</c> entries to match a named preset so switching
	/// to <see cref="SensoryPreset.Custom"/> later starts from that preset's values.
	/// </summary>
	public static void SyncCustomSensoryFromPreset(SensoryPreset preset) {
		if (preset == SensoryPreset.Custom) return;
		GetPresetSensoryFlags(preset, out bool audio, out bool visuals, out bool tinnitus, out bool motion, out bool flashes);
		if (CustomSensoryAudio != null) CustomSensoryAudio.Value = audio;
		if (CustomSensoryVisuals != null) CustomSensoryVisuals.Value = visuals;
		if (CustomSensoryTinnitus != null) CustomSensoryTinnitus.Value = tinnitus;
		if (CustomSensoryMotionEffects != null) CustomSensoryMotionEffects.Value = motion;
		if (CustomSensoryRadiationFlashes != null) CustomSensoryRadiationFlashes.Value = flashes;
	}

	/// <summary>Whether the character portrait should be hidden under the active preset.</summary>
	public static bool ShouldHidePortrait => ActiveHudPreset?.Value switch {
		HudPreset.None => false,
		HudPreset.Custom => CustomHidePortrait?.Value ?? true,
		_ => true
	};

	/// <summary>Whether meta hints (F1/F2, Helper Hints, control hints) should be hidden outside tutorials.</summary>
	public static bool ShouldHideMetaHints => ActiveHudPreset?.Value switch {
		HudPreset.None => false,
		HudPreset.Custom => CustomHideMetaHints?.Value ?? true,
		_ => true
	};

	/// <summary>Whether Vitals, World telemetry, Jetpack, and Compass/Speed should be hidden.</summary>
	public static bool ShouldHideVitalsAndWorld => ActiveHudPreset?.Value switch {
		HudPreset.Normal or HudPreset.Immersive => true,
		HudPreset.Custom => CustomHideVitalsAndWorld?.Value ?? false,
		_ => false
	};

	/// <summary>Whether visual Suit Alert icons should be hidden (voice audio remains active).</summary>
	public static bool ShouldHideSuitAlerts => ActiveHudPreset?.Value switch {
		HudPreset.Immersive => true,
		HudPreset.Custom => CustomHideSuitAlerts?.Value ?? false,
		_ => false
	};

	/// <summary>Whether the 2D hover info tooltip box should be hidden (opt-in via Custom preset only).</summary>
	public static bool ShouldHideHoverTooltip => ActiveHudPreset?.Value == HudPreset.Custom
		&& (CustomHideHoverTooltip?.Value ?? false);

	/// <summary>Whether the 3D helmet visor and biometrics optical HUD should be enabled.</summary>
	public static bool ShouldShowVisorHud => ActiveHudPreset?.Value switch {
		HudPreset.Immersive => true,
		HudPreset.Custom => CustomEnableVisorHud?.Value ?? false,
		_ => false
	};

	/// <summary>Whether robotic suit voice alerts and notification beeps should require a powered suit.</summary>
	public static bool ShouldGateSuitAlerts => ActiveHudPreset?.Value switch {
		HudPreset.Immersive => true,
		HudPreset.Custom => CustomSuitAwareAlerts?.Value ?? false,
		_ => false
	};

	/// <summary>
	/// Binds all mod configuration entries and applies initial runtime preferences.
	/// </summary>
	public static void Bind(ConfigFile config) {
		_config = config;

		HasCompletedFirstRunSetup = config.Bind(
			"General",
			"HasCompletedFirstRunSetup",
			false,
			"Set automatically after first-run setup. Set to false to show it again."
		);

		ActiveHudPreset = config.Bind(
			"HUD",
			"HudPreset",
			HudPreset.Basic,
			"HUD preset: None (vanilla), Basic (hide portrait and hints), Normal (+ vitals, world, compass), Immersive (visor HUD + suit-gated alerts), or Custom."
		);

		ContextualHud = config.Bind(
			"HUD",
			"ContextualHud",
			false,
			"Hide Hands and Clothing strips until Alt is held, hands are swapped, or a slot hotkey is pressed."
		);

		ContextualHudFadeDelay = config.Bind(
			"HUD",
			"ContextualHudFadeDelay",
			3.0f,
			new ConfigDescription(
				"Seconds before Contextual HUD fades out after releasing Alt.",
				new AcceptableValueRange<float>(0.5f, 15.0f)
			)
		);

		VisorHudOpacity = config.Bind(
			"HUD",
			"VisorHudOpacity",
			0.85f,
			new ConfigDescription(
				"Opacity for the helmet visor and biometrics HUD.",
				new AcceptableValueRange<float>(0.25f, 1.0f)
			)
		);

		CustomHidePortrait = config.Bind("HUD.Custom", "HideCharacterPortrait", true, "Hide character portrait (Custom preset).");
		CustomHideMetaHints = config.Bind("HUD.Custom", "HideMetaHints", true, "Hide F1/F2, Helper Hints, and control hints outside tutorials (Custom preset).");
		CustomHideVitalsAndWorld = config.Bind("HUD.Custom", "HideVitalsAndWorld", false, "Hide Vitals, World telemetry, Jetpack, and Compass/Speed (Custom preset).");
		CustomHideSuitAlerts = config.Bind("HUD.Custom", "HideSuitAlerts", false, "Hide visual Suit Alert icons; voice audio stays on (Custom preset).");
		CustomHideHoverTooltip = config.Bind("HUD.Custom", "HideHoverTooltip", false, "Hide 2D hover tooltip box; keeps 3D selection outline (Custom preset).");
		CustomEnableVisorHud = config.Bind("HUD.Custom", "EnableVisorHud", false, "Enable 3D helmet visor and biometrics HUD (Custom preset).");
		CustomSuitAwareAlerts = config.Bind("HUD.Custom", "SuitAwareAlerts", false, "Require a powered suit for suit voice alerts and beeps (Custom preset).");

		InlineScreenInputs = config.Bind(
			"Interface",
			"InlineScreenInputs",
			true,
			"Type directly into Tablet and Console screens instead of opening popup modals."
		);

		UseUiKitGameModals = config.Bind(
			"Interface",
			"UseUiKitGameModals",
			true,
			"Replace vanilla InputWindow, ConfirmationPanel, and PromptPanel with UIKit modals."
		);

		BlockVanillaStationpedia = config.Bind(
			"Interface",
			"BlockVanillaStationpedia",
			false,
			"Disable the F1 Stationpedia window outside tutorials (tablet-only)."
		);

		ActiveSensoryPreset = config.Bind(
			"Sensory",
			"SensoryPreset",
			SensoryPreset.Standard,
			"Health and damage feedback preset: Off, Accessible, Standard, FullImmersion, AudioOnly, VisualOnly, or Custom."
		);

		SensoryAudioVolume = config.Bind(
			"Sensory",
			"AudioVolume",
			0.85f,
			new ConfigDescription(
				"Volume for sensory health audio.",
				new AcceptableValueRange<float>(0.0f, 1.0f)
			)
		);

		SensoryVisualIntensity = config.Bind(
			"Sensory",
			"VisualIntensity",
			0.85f,
			new ConfigDescription(
				"Intensity for sensory visual overlays.",
				new AcceptableValueRange<float>(0.0f, 1.0f)
			)
		);

		CustomSensoryAudio = config.Bind("Sensory.Custom", "EnableAudio", true, "Enable sensory health audio (Custom preset).");
		CustomSensoryVisuals = config.Bind("Sensory.Custom", "EnableVisuals", true, "Enable sensory visual overlays (Custom preset).");
		CustomSensoryTinnitus = config.Bind("Sensory.Custom", "EnableTinnitus", false, "Enable ear ringing on heavy stun (Custom preset).");
		CustomSensoryMotionEffects = config.Bind("Sensory.Custom", "EnableMotionEffects", true, "Enable camera impact flinch, cold tremor, heat sway, and Droid gimbal recoil (Custom preset).");
		CustomSensoryRadiationFlashes = config.Bind("Sensory.Custom", "EnableRadiationFlashes", true, "Enable radiation pixel flashes, Droid H-sync glitch lines, and brownout flicker (Custom preset).");

		ApplyInlineScreenInputs();
		InlineScreenInputs.SettingChanged += OnInlineScreenInputsChanged;
	}

	/// <summary>
	/// Persists pending configuration changes to disk immediately.
	/// </summary>
	public static void Save() {
		_config?.Save();
	}

	/// <summary>
	/// Unsubscribes config listeners and restores default UIKit modal behaviour on plugin teardown.
	/// </summary>
	public static void Reset() {
		if (InlineScreenInputs != null) {
			InlineScreenInputs.SettingChanged -= OnInlineScreenInputsChanged;
			InlineScreenInputs = null;
		}
		HasCompletedFirstRunSetup = null;
		ActiveHudPreset = null;
		ContextualHud = null;
		ContextualHudFadeDelay = null;
		VisorHudOpacity = null;
		CustomHidePortrait = null;
		CustomHideMetaHints = null;
		CustomHideVitalsAndWorld = null;
		CustomHideSuitAlerts = null;
		CustomHideHoverTooltip = null;
		CustomEnableVisorHud = null;
		CustomSuitAwareAlerts = null;
		UseUiKitGameModals = null;
		BlockVanillaStationpedia = null;
		ActiveSensoryPreset = null;
		SensoryAudioVolume = null;
		SensoryVisualIntensity = null;
		CustomSensoryAudio = null;
		CustomSensoryVisuals = null;
		CustomSensoryTinnitus = null;
		CustomSensoryMotionEffects = null;
		CustomSensoryRadiationFlashes = null;
		_config = null;
		ScreenInputBuilder.PreferInlineInput = false;
	}

	/// <summary>
	/// Synchronises UIKit inline-input preference when the config entry changes at runtime.
	/// </summary>
	private static void OnInlineScreenInputsChanged(object sender, EventArgs args) {
		ApplyInlineScreenInputs();
	}

	/// <summary>
	/// Applies the current <see cref="InlineScreenInputs"/> value to <see cref="ScreenInputBuilder"/>.
	/// </summary>
	private static void ApplyInlineScreenInputs() {
		ScreenInputBuilder.PreferInlineInput = InlineScreenInputs == null || InlineScreenInputs.Value;
	}
}
