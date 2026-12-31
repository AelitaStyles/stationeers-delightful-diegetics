// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Airlocks;
using DelightfulDiegetics.Analysers;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Doors;
using DelightfulDiegetics.Fabricators;
using DelightfulDiegetics.Hud;
using DelightfulDiegetics.Modals;
using DelightfulDiegetics.Patches;
using DelightfulDiegetics.Prefabs;
using DelightfulDiegetics.Tools;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using Stationeers.SensoryKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using DelightfulDiegetics.StationpediaUI;

namespace DelightfulDiegetics.Core;

/// <summary>
/// Coordinates subsystem initialisation and lifecycle callback registration across domain registrars.
/// </summary>
internal static class DiegeticsLifecycleRegistrar {
	/// <summary>
	/// Registers world-teardown, prefab-reload, and plugin-shutdown callbacks in startup order.
	/// </summary>
	public static void RegisterAll(ModLifecycle lifecycle) {
		lifecycle.Clear();

		lifecycle.OnBeforePopulateInputPrefabs(PrefabPatches.EnsureAllPrefabsRegistered);
		lifecycle.OnInputPrefabsPopulated(PrefabPatches.SyncAllThumbnails);
		lifecycle.OnBeforeStationpediaInitialize(PrefabPatches.EnsureAllPrefabsRegistered);
		lifecycle.OnGenerateRecipeList(PrefabPatches.HandleGenerateRecipeList);

		DeviceLifecycleRegistrar.RegisterClearWorld(lifecycle);
		HudLifecycleRegistrar.RegisterClearWorld(lifecycle);

		PrefabAndCompatLifecycleRegistrar.RegisterClearPrefabs(lifecycle);
		UiKitLifecycleRegistrar.RegisterClearPrefabs(lifecycle);

		// Registered in startup order; ModLifecycle.RunShutdown invokes these in reverse order.
		UiKitLifecycleRegistrar.RegisterShutdown(lifecycle);
		PrefabAndCompatLifecycleRegistrar.RegisterShutdown(lifecycle);
		DeviceLifecycleRegistrar.RegisterShutdown(lifecycle);
		HudLifecycleRegistrar.RegisterShutdown(lifecycle);
	}

	/// <summary>
	/// Bootstraps all singleton runtime controllers after configuration and networking are ready.
	/// </summary>
	public static void EnsureControllersInitialised() {
		HudLifecycleRegistrar.EnsureInitialised();
		DeviceLifecycleRegistrar.EnsureInitialised();
	}
}

/// <summary>
/// Registers HUD, comms, audio, and modal lifecycle callbacks.
/// </summary>
internal static class HudLifecycleRegistrar {
	/// <summary>Initialises HUD, comms, and welcome modal controllers.</summary>
	public static void EnsureInitialised() {
		DiegeticHudController.EnsureInitialized();
		ActiveHandReminderController.EnsureInitialized();
		HelmetVisorHudController.EnsureInitialized();
		UnhelmetedCommsOverlay.EnsureInitialized();
		InlineCommsInputController.EnsureInitialized();
		DiegeticWelcomeModal.EnsureInitialized();
	}

	/// <summary>Registers world-clear hooks for HUD, comms, audio, and modals.</summary>
	public static void RegisterClearWorld(ModLifecycle lifecycle) {
		lifecycle.OnClearWorld(DiegeticHudController.ClearSessionState);
		lifecycle.OnClearWorld(ActiveHandReminderController.ClearSessionState);
		lifecycle.OnClearWorld(HelmetVisorHudController.ClearSessionState);
		lifecycle.OnClearWorld(UnhelmetedCommsOverlay.ClearSessionState);
		lifecycle.OnClearWorld(InlineCommsInputController.ClearSessionState);
		lifecycle.OnClearWorld(SuitAlertAudioPatches.ClearSessionState);
		lifecycle.OnClearWorld(DiegeticWelcomeModal.ClearSessionState);
		lifecycle.OnClearWorld(ConfirmModal.CloseAll);
		lifecycle.OnClearWorld(TextPromptModal.Cancel);
		lifecycle.OnClearWorld(ModalPatches.ResetState);
	}

	/// <summary>Registers shutdown hooks for HUD, comms, audio, and modals.</summary>
	public static void RegisterShutdown(ModLifecycle lifecycle) {
		lifecycle.OnShutdown(ModalPatches.ResetState);
		lifecycle.OnShutdown(TextPromptModal.Shutdown);
		lifecycle.OnShutdown(ConfirmModal.Shutdown);
		lifecycle.OnShutdown(SuitAlertAudioPatches.Shutdown);
		lifecycle.OnShutdown(DiegeticHudController.Shutdown);
		lifecycle.OnShutdown(ActiveHandReminderController.Shutdown);
		lifecycle.OnShutdown(HelmetVisorHudController.Shutdown);
		lifecycle.OnShutdown(UnhelmetedCommsOverlay.Shutdown);
		lifecycle.OnShutdown(InlineCommsInputController.Shutdown);
		lifecycle.OnShutdown(DiegeticWelcomeModal.Shutdown);
	}
}

/// <summary>
/// Registers device screen, console board, cartridge, and tool lifecycle callbacks.
/// </summary>
internal static class DeviceLifecycleRegistrar {
	/// <summary>Initialises world-space device screen managers.</summary>
	public static void EnsureInitialised() {
		FabricatorScreenManager.EnsureInitialized();
		DoorScreenManager.EnsureInitialized();
		DoorAutoCloseManager.EnsureInitialized();
		AirlockAutoReturnManager.EnsureInitialized();
		AnalyserScreenManager.EnsureInitialized();
	}

	/// <summary>Registers world-clear hooks for cartridges, tools, fabricators, analysers, and boards.</summary>
	public static void RegisterClearWorld(ModLifecycle lifecycle) {
		lifecycle.OnClearWorld(StationpediaCartridgeBehaviour.ClearSessionState);
		lifecycle.OnClearWorld(CartridgeScreenHost.ClearSessionState);
		lifecycle.OnClearWorld(LabellerScreenController.ClearSessionState);
		lifecycle.OnClearWorld(LaptopInspectController.ClearSessionState);
		lifecycle.OnClearWorld(StationpediaDataAdapter.ClearCaches);
		lifecycle.OnClearWorld(FabricatorScreenManager.ClearSessionState);
		lifecycle.OnClearWorld(DoorScreenManager.ClearSessionState);
		lifecycle.OnClearWorld(DoorAutoCloseManager.ClearSessionState);
		lifecycle.OnClearWorld(AirlockAutoReturnManager.ClearSessionState);
		lifecycle.OnClearWorld(DoorPermissionsStore.Clear);
		lifecycle.OnClearWorld(DiegeticAirlockLookup.Clear);
		lifecycle.OnClearWorld(LogicAirlockCoordinator.ClearSessionState);
		lifecycle.OnClearWorld(AnalyserScreenManager.ClearSessionState);
		lifecycle.OnClearWorld(ConsoleBoardHost.ClearSessionState);
		lifecycle.OnClearWorld(CrewModuleScreenHost.ClearSessionState);
		lifecycle.OnClearWorld(ConsoleBoardPatches.ClearSessionState);
		lifecycle.OnClearWorld(ProgrammableChipMotherboardAdapter.ClearSessionState);
		lifecycle.OnClearWorld(AirlockControlPatches.ClearSessionState);
		lifecycle.OnClearWorld(AirlockCrewPresets.Clear);
		lifecycle.OnClearWorld(DiegeticsConfig.ClearServerOverrides);
	}

	/// <summary>Registers shutdown hooks for cartridges, tools, and console boards.</summary>
	public static void RegisterShutdown(ModLifecycle lifecycle) {
		lifecycle.OnShutdown(AirlockBoardAdapterBase.ResetStaticAssets);
		lifecycle.OnShutdown(ProgrammableChipMotherboardAdapter.ClearSessionState);
		lifecycle.OnShutdown(CartridgeScreenHost.ClearSessionState);
		lifecycle.OnShutdown(LabellerScreenController.ClearSessionState);
		lifecycle.OnShutdown(LaptopInspectController.ClearSessionState);
		lifecycle.OnShutdown(ConsoleBoardHost.ClearSessionState);
		lifecycle.OnShutdown(CrewModuleScreenHost.ClearSessionState);
		lifecycle.OnShutdown(ConsoleBoardPatches.ClearSessionState);
		lifecycle.OnShutdown(AirlockControlPatches.ClearSessionState);
		lifecycle.OnShutdown(AirlockCrewPresets.Clear);
		lifecycle.OnShutdown(DoorPermissionsStore.Clear);
		lifecycle.OnShutdown(DiegeticAirlockLookup.Clear);
		lifecycle.OnShutdown(LogicAirlockCoordinator.ClearSessionState);
		lifecycle.OnShutdown(DiegeticAccessApi.ClearCallbacks);
		lifecycle.OnShutdown(StationpediaDataAdapter.ClearCaches);
		lifecycle.OnShutdown(StationpediaCartridgeBehaviour.ClearSessionState);
		lifecycle.OnShutdown(FabricatorScreenManager.Shutdown);
		lifecycle.OnShutdown(DoorScreenManager.Shutdown);
		lifecycle.OnShutdown(DoorAutoCloseManager.Shutdown);
		lifecycle.OnShutdown(AirlockAutoReturnManager.Shutdown);
		lifecycle.OnShutdown(AnalyserScreenManager.Shutdown);
	}
}

/// <summary>
/// Registers prefab builders, cached icons/meshes, and mod compatibility bridge lifecycle callbacks.
/// </summary>
internal static class PrefabAndCompatLifecycleRegistrar {
	/// <summary>Registers prefab-clear hooks for prefab builders, icons, meshes, and compat bridges.</summary>
	public static void RegisterClearPrefabs(ModLifecycle lifecycle) {
		lifecycle.OnClearPrefabs(PrefabCloneHelper.Reset);
		lifecycle.OnClearPrefabs(LogicUnitPrefabBuilder.Reset);
		lifecycle.OnClearPrefabs(StationpediaCartridgePrefabBuilder.Reset);
		lifecycle.OnClearPrefabs(MedicalCartridgePrefabBuilder.Reset);
		lifecycle.OnClearPrefabs(LinkCartridgePrefabBuilder.Reset);
		lifecycle.OnClearPrefabs(AnalyserScreenGeometry.Reset);
		lifecycle.OnClearPrefabs(StationpediaCircuitboardPrefabBuilder.Reset);
		lifecycle.OnClearPrefabs(BiometricsSensorPrefabBuilder.Reset);
		lifecycle.OnClearPrefabs(AirlockControllerKitPrefabBuilder.Reset);
		lifecycle.OnClearPrefabs(VisorIconSprites.Reset);
		lifecycle.OnClearPrefabs(FabricatorMeshOverrides.Reset);
		lifecycle.OnClearPrefabs(DoorMeshOverrides.Reset);
		lifecycle.OnClearPrefabs(StationpediaAscendedCompat.Reset);
		lifecycle.OnClearPrefabs(CctvCompat.Reset);
		lifecycle.OnClearPrefabs(SignageCompat.Reset);
		lifecycle.OnClearPrefabs(Ic10EditorCompat.Reset);
		lifecycle.OnClearPrefabs(Vt10Compat.Reset);
		lifecycle.OnClearPrefabs(DynamicStormsCompat.Reset);
		lifecycle.OnClearPrefabs(CommsModCompat.Reset);
		lifecycle.OnClearPrefabs(StationpediaDataAdapter.ClearCaches);
	}

	/// <summary>Registers shutdown hooks for config, compat bridges, prefab builders, and icon caches.</summary>
	public static void RegisterShutdown(ModLifecycle lifecycle) {
		lifecycle.OnShutdown(DiegeticsConfig.ClearServerOverrides);
		lifecycle.OnShutdown(DiegeticsConfig.Reset);
		lifecycle.OnShutdown(StationpediaAscendedCompat.Reset);
		lifecycle.OnShutdown(CctvCompat.Reset);
		lifecycle.OnShutdown(SignageCompat.Reset);
		lifecycle.OnShutdown(Ic10EditorCompat.Reset);
		lifecycle.OnShutdown(Vt10Compat.Reset);
		lifecycle.OnShutdown(DynamicStormsCompat.Reset);
		lifecycle.OnShutdown(Ic10ChipLimitsApi.Clear);
		lifecycle.OnShutdown(CommsModCompat.Reset);
		lifecycle.OnShutdown(MaydayMedicalCompat.Reset);
		lifecycle.OnShutdown(ModularConsoleLabellerCompat.Reset);
		lifecycle.OnShutdown(BiometricsSensorPrefabBuilder.Reset);
		lifecycle.OnShutdown(AirlockControllerKitPrefabBuilder.Reset);
		lifecycle.OnShutdown(StationpediaCartridgePrefabBuilder.Reset);
		lifecycle.OnShutdown(MedicalCartridgePrefabBuilder.Reset);
		lifecycle.OnShutdown(LinkCartridgePrefabBuilder.Reset);
		lifecycle.OnShutdown(AnalyserScreenGeometry.Reset);
		lifecycle.OnShutdown(StationpediaCircuitboardPrefabBuilder.Reset);
		lifecycle.OnShutdown(PrefabCloneHelper.Reset);
		lifecycle.OnShutdown(StandaloneCircuitboardHelper.Shutdown);
		lifecycle.OnShutdown(LogicUnitPrefabBuilder.Reset);
		lifecycle.OnShutdown(PrefabLocalization.Reset);
		lifecycle.OnShutdown(VisorIconSprites.Reset);
		lifecycle.OnShutdown(OreElementIcons.Clear);
		lifecycle.OnShutdown(MedicalMonitorIcons.Clear);
		lifecycle.OnShutdown(FabricatorMeshOverrides.Reset);
		lifecycle.OnShutdown(DoorMeshOverrides.Reset);
	}
}

/// <summary>
/// Registers shared Stationeers.UiKit asset and hook lifecycle callbacks.
/// </summary>
internal static class UiKitLifecycleRegistrar {
	/// <summary>Registers prefab-clear hooks for UIKit and ScreenKit assets and device screen hosts.</summary>
	public static void RegisterClearPrefabs(ModLifecycle lifecycle) {
		lifecycle.OnClearPrefabs(UiKit.ResetSession);
		lifecycle.OnClearPrefabs(ScreenKit.ResetSession);
	}

	/// <summary>Registers shutdown hooks for UIKit and ScreenKit assets, LOD bridge, and modal hooks.</summary>
	public static void RegisterShutdown(ModLifecycle lifecycle) {
		lifecycle.OnShutdown(ScreenKit.Shutdown);
		lifecycle.OnShutdown(UiKit.Shutdown);
	}
}
