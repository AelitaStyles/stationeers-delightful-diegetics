// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Analysers;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Fabricators;
using DelightfulDiegetics.HUD;
using DelightfulDiegetics.Modals;
using DelightfulDiegetics.Networking;
using DelightfulDiegetics.Patches;
using DelightfulDiegetics.Prefabs;
using DelightfulDiegetics.Tools;
using Stationeers.SensoryKit;
using System;
using System.Globalization;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using LaunchPadBooster;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using Stationeers.UiKit;
using StationeersMods.Interface;

namespace DelightfulDiegetics;

/// <summary>
/// BepInEx and StationeersLaunchPad entry point for Delightful Diegetics.
/// </summary>
[StationeersMod(PluginGuid, PluginName, PluginVersion)]
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency("interactive-screen-lod", BepInDependency.DependencyFlags.HardDependency)]
public sealed class DelightfulDiegeticsPlugin : BaseUnityPlugin {
	public const string PluginGuid = ThisAssembly.ModInfo.AssemblyGuid;
	public const string PluginName = ThisAssembly.ModInfo.AssemblyName;
	public const string PluginVersion = ThisAssembly.ModInfo.Version;
	public const string PluginVersionGit = ThisAssembly.ModInfo.VersionGit;
	public static readonly string PluginBuildTime =
		ThingLifetime.ParseBuildTime(ThisAssembly.ModInfo.BuiltTime)
			.ToLocalTime()
			.ToString("o", CultureInfo.InvariantCulture);

	internal static ManualLogSource Log { get; private set; }
	internal static Mod BoosterMod { get; private set; }
	internal static Harmony HarmonyInstance { get; private set; }
	internal static ModLifecycle Lifecycle { get; } = new();

	/// <summary>
	/// Initialises logging, LaunchPadBooster networking, and Harmony patches when the plugin loads.
	/// </summary>
	private void Awake() {
		Log = Logger;

		try {
			Log.LogInfo(
				$"Awake (Guid: {PluginGuid}, Version: {PluginVersionGit}, BuildTime: {PluginBuildTime})"
			);

			RegisterLifecycleCallbacks();

			DiegeticsConfig.Bind(Config);
			BoosterMod = new Mod(PluginGuid, PluginVersion);
			DiegeticsNetwork.Register(BoosterMod);
			SensoryHost.Initialise(Log, Config, Lifecycle, BoosterMod, MaydayMedicalCompat.IsInstalled);

			DiegeticHudController.EnsureInitialized();
			ActiveHandReminderController.EnsureInitialized();
			HelmetVisorHudController.EnsureInitialized();
			UnhelmetedCommsOverlay.EnsureInitialized();
			InlineCommsInputController.EnsureInitialized();
			FabricatorScreenManager.EnsureInitialized();
			AnalyserScreenManager.EnsureInitialized();
			DiegeticWelcomeModal.EnsureInitialized();

			HarmonyInstance = new Harmony(PluginGuid);
			HarmonyInstance.PatchAll();
			Lifecycle.Patch(HarmonyInstance, ex => Log?.LogError($"Error during lifecycle reset: {ex}"));
			DeviceScreenInputHooks.Patch(HarmonyInstance);
		} catch (Exception ex) {
			Log.LogError($"Error during Awake: {ex}");
		}
	}

	/// <summary>
	/// Releases runtime controllers, modals, cached textures/sprites, and Harmony patches when the plugin unloads.
	/// </summary>
	private void OnDestroy() {
		Log.LogInfo($"OnDestroy (Version: {PluginVersionGit})");
		Lifecycle.RunShutdown(ex => Log?.LogError($"Error during OnDestroy: {ex}"));
		Lifecycle.Clear();
		HarmonyInstance?.UnpatchSelf();
		HarmonyInstance = null;
		DeviceScreenInputHooks.Reset();
	}

	/// <summary>
	/// Registers world-teardown, prefab-reload, and plugin-shutdown callbacks on <see cref="Lifecycle"/>.
	/// </summary>
	private static void RegisterLifecycleCallbacks() {
		Lifecycle.Clear();

		Lifecycle.OnClearWorld(StationpediaCartridgeBehaviour.ClearSessionState);
		Lifecycle.OnClearWorld(CartridgeScreenHost.ClearSessionState);
		Lifecycle.OnClearWorld(LabellerScreenController.ClearSessionState);
		Lifecycle.OnClearWorld(LaptopInspectController.ClearSessionState);
		Lifecycle.OnClearWorld(StationpediaDataAdapter.ClearCaches);
		Lifecycle.OnClearWorld(DiegeticHudController.ClearSessionState);
		Lifecycle.OnClearWorld(ActiveHandReminderController.ClearSessionState);
		Lifecycle.OnClearWorld(SensoryAudioMixers.Reset);
		Lifecycle.OnClearWorld(HelmetVisorHudController.ClearSessionState);
		Lifecycle.OnClearWorld(UnhelmetedCommsOverlay.ClearSessionState);
		Lifecycle.OnClearWorld(InlineCommsInputController.ClearSessionState);
		Lifecycle.OnClearWorld(FabricatorScreenManager.ClearSessionState);
		Lifecycle.OnClearWorld(AnalyserScreenManager.ClearSessionState);
		Lifecycle.OnClearWorld(ConsoleBoardHost.ClearSessionState);
		Lifecycle.OnClearWorld(ConsoleBoardPatches.ClearSessionState);
		Lifecycle.OnClearWorld(ProgrammableChipMotherboardAdapter.ClearSessionState);
		Lifecycle.OnClearWorld(AirlockControlPatches.ClearSessionState);
		Lifecycle.OnClearWorld(AirlockCrewPresets.Clear);
		Lifecycle.OnClearWorld(DiegeticsConfig.ClearServerOverrides);
		Lifecycle.OnClearWorld(SuitAlertAudioPatches.ClearSessionState);
		Lifecycle.OnClearWorld(DiegeticWelcomeModal.ClearSessionState);
		Lifecycle.OnClearWorld(ConfirmModal.CloseAll);
		Lifecycle.OnClearWorld(TextPromptModal.Cancel);
		Lifecycle.OnClearWorld(ModalPatches.ResetState);

		Lifecycle.OnClearPrefabs(PrefabCloneHelper.Reset);
		Lifecycle.OnClearPrefabs(CartridgePrefabBuilder.Reset);
		Lifecycle.OnClearPrefabs(MedicalCartridgePrefabBuilder.Reset);
		Lifecycle.OnClearPrefabs(AnalyserScreenGeometry.Reset);
		Lifecycle.OnClearPrefabs(StationpediaCircuitboardPrefabBuilder.Reset);
		Lifecycle.OnClearPrefabs(BiometricsSensorPrefabBuilder.Reset);
		Lifecycle.OnClearPrefabs(VisorIconSprites.Reset);
		Lifecycle.OnClearPrefabs(FabricatorMeshOverrides.Reset);
		Lifecycle.OnClearPrefabs(StationpediaAscendedCompat.Reset);
		Lifecycle.OnClearPrefabs(CctvCompat.Reset);
		Lifecycle.OnClearPrefabs(SignageCompat.Reset);
		Lifecycle.OnClearPrefabs(Ic10EditorCompat.Reset);
		Lifecycle.OnClearPrefabs(CommsModCompat.Reset);
		Lifecycle.OnClearPrefabs(StationpediaDataAdapter.ClearCaches);
		Lifecycle.OnClearPrefabs(UiAssets.Reset);
		Lifecycle.OnClearPrefabs(ScreenAssets.Reset);
		Lifecycle.OnClearPrefabs(DeviceScreenHost.Reset);

		// Registered in startup order; ModLifecycle.RunShutdown invokes these in reverse order.
		Lifecycle.OnShutdown(UiAssets.Reset);
		Lifecycle.OnShutdown(ScreenAssets.Reset);
		Lifecycle.OnShutdown(DeviceScreenHost.Reset);
		Lifecycle.OnShutdown(ScreenLodBridge.Reset);
		Lifecycle.OnShutdown(ModalWindowBase.ShutdownStaticHooks);
		Lifecycle.OnShutdown(DiegeticsConfig.ClearServerOverrides);
		Lifecycle.OnShutdown(DiegeticsConfig.Reset);
		Lifecycle.OnShutdown(StationpediaAscendedCompat.Reset);
		Lifecycle.OnShutdown(CctvCompat.Reset);
		Lifecycle.OnShutdown(SignageCompat.Reset);
		Lifecycle.OnShutdown(Ic10EditorCompat.Reset);
		Lifecycle.OnShutdown(Ic10ChipLimitsApi.Clear);
		Lifecycle.OnShutdown(CommsModCompat.Reset);
		Lifecycle.OnShutdown(ProgrammableChipMotherboardAdapter.ClearSessionState);
		Lifecycle.OnShutdown(CartridgeScreenHost.ClearSessionState);
		Lifecycle.OnShutdown(LabellerScreenController.ClearSessionState);
		Lifecycle.OnShutdown(LaptopInspectController.ClearSessionState);
		Lifecycle.OnShutdown(ConsoleBoardHost.ClearSessionState);
		Lifecycle.OnShutdown(ConsoleBoardPatches.ClearSessionState);
		Lifecycle.OnShutdown(AirlockControlPatches.ClearSessionState);
		Lifecycle.OnShutdown(AirlockCrewPresets.Clear);
		Lifecycle.OnShutdown(AirlockBoardAdapterBase.ResetStaticAssets);
		Lifecycle.OnShutdown(StationpediaDataAdapter.ClearCaches);
		Lifecycle.OnShutdown(StationpediaCartridgeBehaviour.ClearSessionState);
		Lifecycle.OnShutdown(BiometricsSensorPrefabBuilder.Reset);
		Lifecycle.OnShutdown(CartridgePrefabBuilder.Reset);
		Lifecycle.OnShutdown(MedicalCartridgePrefabBuilder.Reset);
		Lifecycle.OnShutdown(AnalyserScreenGeometry.Reset);
		Lifecycle.OnShutdown(StationpediaCircuitboardPrefabBuilder.Reset);
		Lifecycle.OnShutdown(PrefabCloneHelper.Reset);
		Lifecycle.OnShutdown(PrefabLocalization.Reset);
		Lifecycle.OnShutdown(VisorIconSprites.Reset);
		Lifecycle.OnShutdown(OreElementIcons.Clear);
		Lifecycle.OnShutdown(MedicalMonitorIcons.Clear);
		Lifecycle.OnShutdown(FabricatorMeshOverrides.Reset);
		Lifecycle.OnShutdown(ModalPatches.ResetState);
		Lifecycle.OnShutdown(TextPromptModal.Shutdown);
		Lifecycle.OnShutdown(ConfirmModal.Shutdown);
		Lifecycle.OnShutdown(SuitAlertAudioPatches.Shutdown);
		Lifecycle.OnShutdown(DiegeticHudController.Shutdown);
		Lifecycle.OnShutdown(ActiveHandReminderController.Shutdown);
		Lifecycle.OnShutdown(HelmetVisorHudController.Shutdown);
		Lifecycle.OnShutdown(UnhelmetedCommsOverlay.Shutdown);
		Lifecycle.OnShutdown(InlineCommsInputController.Shutdown);
		Lifecycle.OnShutdown(FabricatorScreenManager.Shutdown);
		Lifecycle.OnShutdown(AnalyserScreenManager.Shutdown);
		Lifecycle.OnShutdown(DiegeticWelcomeModal.Shutdown);
	}
}
