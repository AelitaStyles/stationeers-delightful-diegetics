// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using DelightfulDiegetics.HUD;
using DelightfulDiegetics.Sensory;
using HarmonyLib;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Captures incoming and outgoing multiplayer <see cref="ChatMessage"/> traffic for the 3D Helmet Visor
/// <c>COMMS</c> feed without altering vanilla <c>ConsoleWindow</c> or third-party chat overlays.
/// </summary>
[HarmonyPatch(typeof(ChatMessage), "PrintToConsole")]
internal static class CommsChatPatch {
	/// <summary>
	/// Forwards each printed multiplayer chat message to the 3D visor comms panel and triggers a
	/// subtle radio squelch pip for incoming remote transmissions when sensory audio is active.
	/// </summary>
	[HarmonyPostfix]
	private static void Postfix(ChatMessage __instance) {
		if (GameManager.IsBatchMode || __instance == null) return;
		if (string.IsNullOrWhiteSpace(__instance.ChatText)) return;

		bool isLocal = InventoryManager.ParentHuman != null
			&& InventoryManager.ParentHuman.ReferenceId == __instance.HumanId;

		HelmetVisorHudController.NotifyChatMessage(__instance.DisplayName, __instance.ChatText, isLocal);
		UnhelmetedCommsOverlay.NotifyChatMessage(__instance.DisplayName, __instance.ChatText, isLocal);

		if (!isLocal) {
			SensoryFeedbackController.NotifyIncomingCommsPip();
		}
	}
}
