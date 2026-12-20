// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.SensoryKit;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Snapshot of Page 1 and Page 2 setup wizard settings for live preview, Apply, and Escape-revert.
/// </summary>
internal struct WelcomeWizardSettings {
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
	public static WelcomeWizardSettings CaptureFromConfig() {
		WelcomeWizardSettings settings = new();
		CaptureHudSettings(ref settings);
		CaptureSensorySettings(ref settings);
		return settings;
	}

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
			WriteCustomSensoryFlags();
		}
		if (SensoryConfig.SensoryAudioVolume != null) SensoryConfig.SensoryAudioVolume.Value = SensoryAudioVol;
		if (SensoryConfig.SensoryVisualIntensity != null) SensoryConfig.SensoryVisualIntensity.Value = SensoryVisualInt;
	}

	/// <summary>
	/// Returns a concise user-facing summary of <paramref name="preset"/>.
	/// </summary>
	public static string GetSensoryPresetDescription(SensoryPreset preset) => preset switch {
		SensoryPreset.Off => "Disabled.",
		SensoryPreset.Accessible => "Softer visuals. No tinnitus, camera motion, or flashes.",
		SensoryPreset.Standard => "Balanced audio and visuals. Tinnitus off.",
		SensoryPreset.FullImmersion => "Everything on at full strength.",
		SensoryPreset.AudioOnly => "Sound cues only.",
		SensoryPreset.VisualOnly => "Visual cues only.",
		_ => "Custom settings."
	};

	private static void CaptureHudSettings(ref WelcomeWizardSettings settings) {
		settings.HudPreset = DiegeticsConfig.ActiveHudPreset?.Value ?? HudPreset.Basic;
		settings.ContextualHud = DiegeticsConfig.ContextualHud?.Value ?? false;
		settings.InlineInputs = DiegeticsConfig.InlineScreenInputs?.Value ?? true;
		settings.BlockStationpedia = DiegeticsConfig.BlockVanillaStationpedia?.Value ?? false;
	}

	private static void CaptureSensorySettings(ref WelcomeWizardSettings settings) {
		settings.SensoryPreset = SensoryConfig.ActiveSensoryPreset?.Value ?? SensoryPreset.Standard;
		settings.SensoryAudio = SensoryConfig.EffectiveSensoryAudio;
		settings.SensoryVisuals = SensoryConfig.EffectiveSensoryVisuals;
		settings.SensoryTinnitus = SensoryConfig.EffectiveSensoryTinnitus;
		settings.SensoryMotion = SensoryConfig.EffectiveSensoryMotionEffects;
		settings.SensoryFlashes = SensoryConfig.EffectiveSensoryRadiationFlashes;
		settings.SensoryAudioVol = SensoryConfig.SensoryAudioVolume?.Value ?? 0.85f;
		settings.SensoryVisualInt = SensoryConfig.SensoryVisualIntensity?.Value ?? 0.85f;
	}

	private readonly void WriteCustomSensoryFlags() {
		if (SensoryConfig.CustomSensoryAudio != null) SensoryConfig.CustomSensoryAudio.Value = SensoryAudio;
		if (SensoryConfig.CustomSensoryVisuals != null) SensoryConfig.CustomSensoryVisuals.Value = SensoryVisuals;
		if (SensoryConfig.CustomSensoryTinnitus != null) SensoryConfig.CustomSensoryTinnitus.Value = SensoryTinnitus;
		if (SensoryConfig.CustomSensoryMotionEffects != null) SensoryConfig.CustomSensoryMotionEffects.Value = SensoryMotion;
		if (SensoryConfig.CustomSensoryRadiationFlashes != null) SensoryConfig.CustomSensoryRadiationFlashes.Value = SensoryFlashes;
	}
}
