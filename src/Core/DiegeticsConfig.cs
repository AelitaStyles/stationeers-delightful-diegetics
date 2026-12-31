// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using BepInEx.Configuration;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Tools;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace DelightfulDiegetics;

/// <summary>
/// Built-in HUD visibility presets for <see cref="Hud.DiegeticHudController"/>.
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
	/// When <c>true</c>, briefly hefts the occupied first-person hand into view with stereo-panned
	/// item foley when attempting to pick up an item while the active hand is already full.
	/// </summary>
	public static ConfigEntry<bool> ActiveHandReminder { get; private set; }

	/// <summary>
	/// When <c>true</c>, pressing the Chat key types directly inside the 3D Visor <c>COMMS</c> panel
	/// (or unhelmeted subtitle bar) instead of opening a centred modal window.
	/// </summary>
	public static ConfigEntry<bool> InlineChatInput { get; private set; }

	/// <summary>
	/// When <c>true</c>, suppresses the bottom-left ImGui console chat popup while keeping chat messages
	/// logged in the <c>F3</c> console scrollback.
	/// </summary>
	public static ConfigEntry<bool> HideVanillaConsoleChat { get; private set; }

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

	/// <summary>Custom preset: hide redundant telemetry tooltips on Cable and Pipe Analysers (device LCD stays active).</summary>
	public static ConfigEntry<bool> CustomHideAnalyserTooltips { get; private set; }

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
	/// Font size in virtual pixels for the diegetic IC10 code editor across all computers and laptops.
	/// </summary>
	public static ConfigEntry<int> Ic10EditorFontSize { get; private set; }

	/// <summary>Returns the configured IC10 editor font size, clamped to <c>11..20</c>.</summary>
	public static int GetIc10EditorFontSize() =>
		Ic10EditorFontSize != null ? Math.Max(11, Math.Min(20, Ic10EditorFontSize.Value)) : 14;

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
	/// When <c>true</c>, replaces the 2D printer recipe search popup with a diegetic WorldSpace screen
	/// mounted on each survival printer's built-in monitor (with idle standby and live printing views).
	/// </summary>
	public static ConfigEntry<bool> DiegeticFabricatorBrowser { get; private set; }

	/// <summary>
	/// When <c>true</c>, upgrades supported vanilla console circuitboards and motherboards to UIKit screens.
	/// </summary>
	public static ConfigEntry<bool> DiegeticConsoleScreens { get; private set; }

	/// <summary>Whether diegetic UIKit console screens are enabled.</summary>
	public static bool IsDiegeticConsoleScreensEnabled => ConfigHelper.Read(DiegeticConsoleScreens, fallback: true);

	/// <summary>
	/// When <c>true</c>, plays a brief industrial BIOS boot animation when a display powers on from cold.
	/// </summary>
	public static ConfigEntry<bool> ScreenBootAnimation { get; private set; }

	/// <summary>Whether the industrial power-on BIOS boot animation is enabled for displays.</summary>
	public static bool IsScreenBootAnimationEnabled => ConfigHelper.Read(ScreenBootAnimation, fallback: true);

	/// <summary>
	/// When <c>true</c>, airlock Cancel safely returns to the interior side and adds an Emergency Override
	/// button to immediately open the destination door. When <c>false</c>, uses vanilla cancel behaviour.
	/// </summary>
	public static ConfigEntry<bool> SafeAirlockCancel { get; private set; }

	private static bool? _serverSafeAirlockCancelOverride;

	/// <summary>Whether safe interior-default airlock cancel and emergency override are enabled
	/// (respects host authority when connected as a multiplayer client).</summary>
	public static bool IsSafeAirlockCancelEnabled => _serverSafeAirlockCancelOverride ?? ConfigHelper.Read(SafeAirlockCancel, fallback: true);

	/// <summary>
	/// When <c>true</c>, mounts a monochrome green LCD text box on the handheld Labeller and
	/// raises it into view with arm IK when renaming or setting values.
	/// </summary>
	public static ConfigEntry<bool> DiegeticLabellerScreen { get; private set; }

	/// <summary>Whether the diegetic handheld Labeller LCD and zoom are enabled.</summary>
	public static bool IsDiegeticLabellerScreenEnabled => ConfigHelper.Read(DiegeticLabellerScreen, fallback: true);

	/// <summary>Enables the Labeller LCD device screw picker (yields to ImprovedLabeller).</summary>
	public static ConfigEntry<bool> LabellerScrewPicker { get; private set; }

	/// <summary>Whether the Labeller screw picker is enabled.</summary>
	public static bool IsLabellerScrewPickerEnabled => ConfigHelper.Read(LabellerScrewPicker, fallback: true);

	/// <summary>
	/// When <c>true</c>, upgrades supported vanilla utility Tablet Cartridges to UIKit screens
	/// with Alt-to-inspect zoom.
	/// </summary>
	public static ConfigEntry<bool> DiegeticCartridgeScreens { get; private set; }

	/// <summary>Whether diegetic UIKit utility Tablet Cartridge screens are enabled.</summary>
	public static bool IsDiegeticCartridgeScreensEnabled => ConfigHelper.Read(DiegeticCartridgeScreens, fallback: true);

	/// <summary>
	/// When <c>true</c>, mounts read-only monochrome green LCD screens on Cable and Pipe Analysers.
	/// </summary>
	public static ConfigEntry<bool> DiegeticAnalyserScreens { get; private set; }

	/// <summary>Whether diegetic Cable and Pipe Analyser monochrome LCD screens are enabled.</summary>
	public static bool IsDiegeticAnalyserScreensEnabled => ConfigHelper.Read(DiegeticAnalyserScreens, fallback: true);

	/// <summary>Applies the host's <see cref="SafeAirlockCancel"/> setting on multiplayer clients.</summary>
	public static void SetServerSafeAirlockCancelOverride(bool value) {
		_serverSafeAirlockCancelOverride = value;
	}

	/// <summary>Clears any multiplayer host config overrides on world teardown.</summary>
	public static void ClearServerOverrides() {
		_serverSafeAirlockCancelOverride = null;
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

	/// <summary>
	/// Whether redundant Cable and Pipe Analyser telemetry tooltips should be suppressed.
	/// Always <c>false</c> if <see cref="DiegeticAnalyserScreens"/> is disabled.
	/// </summary>
	public static bool ShouldHideAnalyserTooltips => IsDiegeticAnalyserScreensEnabled
		&& ActiveHudPreset?.Value switch {
			HudPreset.Immersive => true,
			HudPreset.Custom => CustomHideAnalyserTooltips?.Value ?? false,
			_ => false
		};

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
			"None (vanilla), Basic (hide portrait and hints), Normal (+ vitals, world, compass), Immersive (visor HUD + suit-gated alerts), or Custom."
		);

		ContextualHud = config.Bind(
			"HUD",
			"ContextualHud",
			false,
			"Auto-hide Hands and Clothing strips until Alt, hand swap, or slot hotkey."
		);

		ContextualHudFadeDelay = config.Bind(
			"HUD",
			"ContextualHudFadeDelay",
			3.0f,
			new ConfigDescription(
				"Seconds before Contextual HUD fades after releasing Alt.",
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
		CustomHideAnalyserTooltips = config.Bind("HUD.Custom", "HideAnalyserTooltips", false, "Hide Cable and Pipe Analyser telemetry tooltips when device LCDs are active (Custom preset).");
		CustomEnableVisorHud = config.Bind("HUD.Custom", "EnableVisorHud", false, "Enable 3D helmet visor and biometrics HUD (Custom preset).");
		CustomSuitAwareAlerts = config.Bind("HUD.Custom", "SuitAwareAlerts", false, "Require a powered suit for suit voice alerts and beeps (Custom preset).");

		InlineScreenInputs = config.Bind(
			"Interface",
			"InlineScreenInputs",
			true,
			"Type directly into Tablet and Console screens instead of opening popup modals."
		);

		Ic10EditorFontSize = config.Bind(
			"Interface",
			"Ic10EditorFontSize",
			14,
			new ConfigDescription(
				"Text size for the in-world IC10 code editor.",
				new AcceptableValueRange<int>(11, 20)
			)
		);

		UseUiKitGameModals = config.Bind(
			"Interface",
			"UseUiKitGameModals",
			true,
			"Replace vanilla text input and confirmation popups with matching dialogues."
		);

		BlockVanillaStationpedia = config.Bind(
			"Interface",
			"BlockVanillaStationpedia",
			false,
			"Disable the F1 Stationpedia window outside tutorials (use tablet cartridge or console board)."
		);

		ActiveHandReminder = config.Bind(
			"Interface",
			"ActiveHandReminder",
			true,
			"Jostle the held tool, shake the hand slot, and play foley when trying to pick up with a full hand."
		);

		InlineChatInput = config.Bind(
			"Interface",
			"InlineChatInput",
			true,
			"Type chat directly in the visor COMMS panel or subtitle bar instead of a popup."
		);

		HideVanillaConsoleChat = config.Bind(
			"Interface",
			"HideVanillaConsoleChat",
			true,
			"Hide the bottom-left chat popup during gameplay (keeps F3 console log)."
		);

		DiegeticFabricatorBrowser = config.Bind(
			"Fabricators",
			"DiegeticFabricatorBrowser",
			true,
			"Replace the 2D printer recipe popup with in-world screens on survival printers."
		);

		DiegeticConsoleScreens = config.Bind(
			"Interface",
			"DiegeticConsoleScreens",
			true,
			"Use redesigned screens on supported console circuitboards and motherboards."
		);

		ScreenBootAnimation = config.Bind(
			"Interface",
			"ScreenBootAnimation",
			true,
			"Play a brief BIOS boot screen when console and fabricator displays power on."
		);

		SafeAirlockCancel = config.Bind(
			"Interface",
			"SafeAirlockCancel",
			true,
			"Airlock Cancel returns to the interior and adds Emergency Override to open the destination door immediately. Disable for vanilla cancel."
		);

		DiegeticLabellerScreen = config.Bind(
			"Interface",
			"DiegeticLabellerScreen",
			true,
			"Show a monochrome LCD on the Labeller and zoom in when renaming or setting values."
		);

		LabellerScrewPicker = config.Bind(
			"Interface",
			"LabellerScrewPicker",
			true,
			"Use the Labeller on logic screws to pick devices on its LCD, sorted by distance."
		);

		DiegeticCartridgeScreens = config.Bind(
			"Interface",
			"DiegeticCartridgeScreens",
			true,
			"Use redesigned screens with Alt-zoom on utility tablet cartridges."
		);

		DiegeticAnalyserScreens = config.Bind(
			"Interface",
			"DiegeticAnalyserScreens",
			true,
			"Show live monochrome LCD readouts on Cable and Pipe Analysers."
		);

		ApplyInlineScreenInputs();
		InlineScreenInputs.SettingChanged += OnInlineScreenInputsChanged;
		DiegeticConsoleScreens.SettingChanged += OnDiegeticConsoleScreensChanged;
		DiegeticCartridgeScreens.SettingChanged += OnDiegeticCartridgeScreensChanged;
		DiegeticLabellerScreen.SettingChanged += OnDiegeticLabellerScreenChanged;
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
		if (DiegeticConsoleScreens != null) {
			DiegeticConsoleScreens.SettingChanged -= OnDiegeticConsoleScreensChanged;
			DiegeticConsoleScreens = null;
		}
		if (DiegeticCartridgeScreens != null) {
			DiegeticCartridgeScreens.SettingChanged -= OnDiegeticCartridgeScreensChanged;
			DiegeticCartridgeScreens = null;
		}
		if (DiegeticLabellerScreen != null) {
			DiegeticLabellerScreen.SettingChanged -= OnDiegeticLabellerScreenChanged;
			DiegeticLabellerScreen = null;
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
		CustomHideAnalyserTooltips = null;
		CustomEnableVisorHud = null;
		CustomSuitAwareAlerts = null;
		Ic10EditorFontSize = null;
		UseUiKitGameModals = null;
		BlockVanillaStationpedia = null;
		ActiveHandReminder = null;
		InlineChatInput = null;
		HideVanillaConsoleChat = null;
		DiegeticFabricatorBrowser = null;
		DiegeticAnalyserScreens = null;
		LabellerScrewPicker = null;
		ScreenBootAnimation = null;
		SafeAirlockCancel = null;
		_serverSafeAirlockCancelOverride = null;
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
	/// Applies runtime changes to <see cref="DiegeticConsoleScreens"/> across mounted console boards
	/// and crew module screens.
	/// </summary>
	private static void OnDiegeticConsoleScreensChanged(object sender, EventArgs args) {
		ConsoleBoardHost.OnConfigToggled();
		CrewModuleScreenHost.OnConfigToggled();
	}

	/// <summary>
	/// Applies runtime changes to <see cref="DiegeticCartridgeScreens"/> across mounted utility cartridges.
	/// </summary>
	private static void OnDiegeticCartridgeScreensChanged(object sender, EventArgs args) {
		CartridgeScreenHost.OnConfigToggled();
	}

	/// <summary>
	/// Applies runtime changes to <see cref="DiegeticLabellerScreen"/> across mounted Labeller LCDs.
	/// </summary>
	private static void OnDiegeticLabellerScreenChanged(object sender, EventArgs args) {
		LabellerScreenController.OnConfigToggled();
	}

	/// <summary>
	/// Applies the current <see cref="InlineScreenInputs"/> value to <see cref="ScreenInputBuilder"/>.
	/// </summary>
	private static void ApplyInlineScreenInputs() {
		ScreenInputBuilder.PreferInlineInput = InlineScreenInputs == null || InlineScreenInputs.Value;
	}
}
