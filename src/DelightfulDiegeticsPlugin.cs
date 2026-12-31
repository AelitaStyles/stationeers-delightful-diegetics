// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using BepInEx;
using BepInEx.Logging;
using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Core;
using DelightfulDiegetics.Networking;
using HarmonyLib;
using LaunchPadBooster;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using Stationeers.ScreenKit;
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
	public static readonly string PluginBuildTime = ThingLifetime.FormatLocalBuildTime(ThisAssembly.ModInfo.BuiltTime);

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

			DiegeticsLifecycleRegistrar.RegisterAll(Lifecycle);

			DiegeticsConfig.Bind(Config);
			BoosterMod = new Mod(PluginGuid, PluginVersion);
			DiegeticsNetwork.Register(BoosterMod);
			SensoryHost.Initialise(Log, Config, Lifecycle, BoosterMod, MaydayMedicalCompat.IsInstalled);

			DiegeticsLifecycleRegistrar.EnsureControllersInitialised();

			HarmonyInstance = new Harmony(PluginGuid);
			HarmonyInstance.PatchAll();
			ModularConsoleLabellerCompat.TryPatch(HarmonyInstance);
			Lifecycle.OnPrefabsLoaded(() => ModularConsoleLabellerCompat.TryPatch(HarmonyInstance));
			Lifecycle.Patch(HarmonyInstance, ex => Log?.LogError($"Error during lifecycle reset: {ex}"));
			DeviceScreenInputHooks.Patch(HarmonyInstance);
		} catch (Exception ex) {
			Log.LogError($"Error during Awake: {ex}");
		}
	}

	/// <summary>Drains off-thread logic airlock initialisations on the Unity main thread.</summary>
	private void Update() {
		if (!enabled) {
			return;
		}
		LogicAirlockLinkHelper.FlushPendingInits();
	}

	/// <summary>
	/// Releases runtime controllers, modals, cached textures/sprites, and Harmony patches when the plugin unloads.
	/// </summary>
	private void OnDestroy() {
		Logger.LogInfo($"OnDestroy (Version: {PluginVersionGit})");
		Lifecycle.RunShutdown(ex => Logger.LogError($"Error during OnDestroy: {ex}"));
		Lifecycle.Clear();
		HarmonyInstance?.UnpatchSelf();
		HarmonyInstance = null;
		DeviceScreenInputHooks.Reset();
	}
}
