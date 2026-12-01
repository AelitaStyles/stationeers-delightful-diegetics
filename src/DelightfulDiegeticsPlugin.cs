// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using BepInEx;
using BepInEx.Logging;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.HUD;
using DelightfulDiegetics.Modals;
using DelightfulDiegetics.Networking;
using DelightfulDiegetics.Patches;
using DelightfulDiegetics.Prefabs;
using DelightfulDiegetics.Sensory;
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
			DiegeticHudController.EnsureInitialized();
			HelmetVisorHudController.EnsureInitialized();
			UnhelmetedCommsOverlay.EnsureInitialized();
			SensoryFeedbackController.EnsureInitialized();
			DiegeticWelcomeModal.EnsureInitialized();

			BoosterMod = new Mod(PluginGuid, PluginVersion);
			DiegeticsNetwork.Register(BoosterMod);

			HarmonyInstance = new Harmony(PluginGuid);
			HarmonyInstance.PatchAll();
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
	}

	/// <summary>
	/// Registers world-teardown, prefab-reload, and plugin-shutdown callbacks on <see cref="Lifecycle"/>.
	/// </summary>
	private static void RegisterLifecycleCallbacks() {
		Lifecycle.Clear();

		Lifecycle.OnClearWorld(StationpediaCartridgeBehaviour.ClearSessionState);
		Lifecycle.OnClearWorld(StationpediaDataAdapter.ClearCaches);
		Lifecycle.OnClearWorld(DiegeticHudController.ClearSessionState);
		Lifecycle.OnClearWorld(HelmetVisorHudController.ClearSessionState);
		Lifecycle.OnClearWorld(UnhelmetedCommsOverlay.ClearSessionState);
		Lifecycle.OnClearWorld(SensoryFeedbackController.ClearSessionState);
		Lifecycle.OnClearWorld(SuitAlertAudioPatches.ClearSessionState);
		Lifecycle.OnClearWorld(DiegeticWelcomeModal.ClearSessionState);
		Lifecycle.OnClearWorld(ConfirmModal.CloseAll);
		Lifecycle.OnClearWorld(TextPromptModal.Cancel);
		Lifecycle.OnClearWorld(ModalPatches.ResetState);

		Lifecycle.OnClearPrefabs(PrefabCloneHelper.Reset);
		Lifecycle.OnClearPrefabs(CartridgePrefabBuilder.Reset);
		Lifecycle.OnClearPrefabs(BiometricsSensorPrefabBuilder.Reset);
		Lifecycle.OnClearPrefabs(VisorIconSprites.Reset);
		Lifecycle.OnClearPrefabs(StationpediaAscendedCompat.Reset);
		Lifecycle.OnClearPrefabs(StationpediaDataAdapter.ClearCaches);

		// Registered in startup order; ModLifecycle.RunShutdown invokes these in reverse order.
		Lifecycle.OnShutdown(DiegeticsConfig.Reset);
		Lifecycle.OnShutdown(StationpediaAscendedCompat.Reset);
		Lifecycle.OnShutdown(StationpediaDataAdapter.ClearCaches);
		Lifecycle.OnShutdown(StationpediaCartridgeBehaviour.ClearSessionState);
		Lifecycle.OnShutdown(BiometricsSensorPrefabBuilder.Reset);
		Lifecycle.OnShutdown(CartridgePrefabBuilder.Reset);
		Lifecycle.OnShutdown(PrefabCloneHelper.Reset);
		Lifecycle.OnShutdown(VisorIconSprites.Reset);
		Lifecycle.OnShutdown(ModalPatches.ResetState);
		Lifecycle.OnShutdown(TextPromptModal.Shutdown);
		Lifecycle.OnShutdown(ConfirmModal.Shutdown);
		Lifecycle.OnShutdown(SuitAlertAudioPatches.Shutdown);
		Lifecycle.OnShutdown(DiegeticHudController.Shutdown);
		Lifecycle.OnShutdown(HelmetVisorHudController.Shutdown);
		Lifecycle.OnShutdown(UnhelmetedCommsOverlay.Shutdown);
		Lifecycle.OnShutdown(SensoryFeedbackController.Shutdown);
		Lifecycle.OnShutdown(DiegeticWelcomeModal.Shutdown);
	}
}
