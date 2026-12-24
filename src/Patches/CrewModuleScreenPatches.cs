// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards;
using HarmonyLib;
using Objects.Rockets;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Harmony patches attaching <see cref="CrewModuleScreenHost"/> to standalone
/// <see cref="CrewModuleScreen"/> devices, fixing vanilla's missing power consumption/gating on
/// the switchless screen prefab, and suppressing vanilla's 2D <c>RocketCanvas</c> popup while
/// diegetic console screens are enabled or the monitor is unpowered.
/// </summary>
[HarmonyPatch]
internal static class CrewModuleScreenPatches {
	/// <summary>Ensures power-state tracking on every <see cref="CrewModuleScreen"/> (including headless servers) and mounts the diegetic UI on clients.</summary>
	[HarmonyPatch(typeof(CrewModuleScreen), nameof(CrewModuleScreen.Awake))]
	[HarmonyPostfix]
	private static void AwakePostfix(CrewModuleScreen __instance) {
		if (__instance == null) {
			return;
		}
		CrewModuleScreenHostHelpers.EnsurePoweredInteractable(__instance);
		if (!GameManager.IsBatchMode && GameManager.IsMainThread) {
			CrewModuleScreenHost.EnsureAttached(__instance);
		}
	}

	/// <summary>Attaches the diegetic Rocket UI when a crew module screen enters render range.</summary>
	[HarmonyPatch(typeof(CrewModuleScreen), nameof(CrewModuleScreen.OnStartRender))]
	[HarmonyPostfix]
	private static void OnStartRenderPostfix(CrewModuleScreen __instance) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || __instance == null) {
			return;
		}
		CrewModuleScreenHostHelpers.EnsurePoweredInteractable(__instance);
		CrewModuleScreenHost.EnsureAttached(__instance);
	}

	/// <summary>Ensures late-bound crew module screens attach and marks them dirty on each 1 s update.</summary>
	[HarmonyPatch(typeof(CrewModuleScreen), nameof(CrewModuleScreen.Update1000MS))]
	[HarmonyPostfix]
	private static void Update1000MsPostfix(CrewModuleScreen __instance) {
		if (GameManager.IsBatchMode || ReferenceEquals(__instance, null)) {
			return;
		}
		if (GameManager.IsMainThread && __instance != null && !CrewModuleScreenHost.IsAttached(__instance)) {
			CrewModuleScreenHost.EnsureAttached(__instance);
		}
		CrewModuleScreenHost.NotifyDirty(__instance);
	}

	/// <summary>
	/// Draws power on the connected <see cref="CableNetwork"/> for <see cref="CrewModuleScreen"/>
	/// even though the vanilla prefab has no <c>OnOff</c> switch (vanilla <see cref="Device.GetUsedPower"/>
	/// returns 0 whenever <c>!OnOff</c>, preventing <c>PowerTick</c> from ever powering the screen).
	/// </summary>
	[HarmonyPatch(typeof(Device), nameof(Device.GetUsedPower))]
	[HarmonyPrefix]
	private static bool GetUsedPowerPrefix(Device __instance, CableNetwork cableNetwork, ref float __result) {
		if (__instance is not CrewModuleScreen screen) {
			return true;
		}
		bool sameNetwork = !ReferenceEquals(screen.PowerCable, null)
			&& ReferenceEquals(screen.PowerCable.CableNetwork, cableNetwork);
		__result = CrewModuleScreenMaths.ComputeUsedPower(
			sameNetwork,
			screen.IsStructureCompleted,
			screen.HasOnOffState,
			screen.OnOff,
			screen.UsedPower
		);
		return false;
	}

	/// <summary>
	/// Reads <see cref="Thing.InteractPowered"/> directly for <see cref="CrewModuleScreen"/> so
	/// power state works both off-thread in <c>PowerTick</c> and when the prefab's animator lacks a
	/// <c>Powered</c> parameter.
	/// </summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.PoweredValue), MethodType.Getter)]
	[HarmonyPrefix]
	private static bool PoweredValueGetterPrefix(Thing __instance, ref int __result) {
		if (__instance is not CrewModuleScreen screen
			|| !screen.HasPowerState
			|| ReferenceEquals(screen.InteractPowered, null)) {
			return true;
		}
		__result = screen.InteractPowered.State;
		return false;
	}

	/// <summary>Keeps vanilla's proximity-toggled in-world canvas dark whenever the monitor lacks power.</summary>
	[HarmonyPatch(typeof(CrewModuleScreen), nameof(CrewModuleScreen.PlayerInBounds))]
	[HarmonyPostfix]
	private static void PlayerInBoundsPostfix(CrewModuleScreen __instance, ref bool __result) {
		if (__result && __instance != null && !CrewModuleScreenHostHelpers.IsOperational(__instance)) {
			__result = false;
		}
	}

	/// <summary>Blocks vanilla's 2D <c>RocketCanvas</c> popup when the monitor is unpowered or hosted diegetically.</summary>
	[HarmonyPatch(typeof(CrewModuleScreen), nameof(CrewModuleScreen.ToggleUI))]
	[HarmonyPrefix]
	private static bool ToggleUiPrefix(CrewModuleScreen __instance) {
		if (__instance == null) {
			return true;
		}
		if (!CrewModuleScreenHostHelpers.IsOperational(__instance)) {
			return false;
		}
		if (GameManager.IsBatchMode || !DiegeticsConfig.IsDiegeticConsoleScreensEnabled) {
			return true;
		}
		CrewModuleScreenHost.EnsureAttached(__instance);
		return !CrewModuleScreenHost.IsOverlayActive(__instance);
	}
}
