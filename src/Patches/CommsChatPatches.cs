// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
using DelightfulDiegetics.Hud;
using HarmonyLib;
using Objects.Rockets.UI;
using Stationeers.SensoryKit;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Integrates multiplayer chat with the 3D Helmet Visor <c>COMMS</c> panel and unhelmeted subtitles:
/// routes chat input inline (no popup modal), suppresses the bottom-left ImGui console chat overlay
/// while keeping <c>F3</c> console scrollback intact, and triggers VHF radio transmission beeps.
/// </summary>
[HarmonyPatch]
internal static class CommsChatPatches {
	/// <summary>
	/// Logs chat lines to <see cref="ConsoleWindow"/> with <c>aged: true</c> when
	/// <see cref="DiegeticsConfig.HideVanillaConsoleChat"/> is enabled so the bottom-left ImGui
	/// popup stays hidden during gameplay while preserving full <c>F3</c> console history.
	/// </summary>
	[HarmonyPatch(typeof(ChatMessage), "PrintToConsole")]
	[HarmonyPrefix]
	private static bool PrintToConsolePrefix(ChatMessage __instance) {
		if (GameManager.IsBatchMode || __instance == null) return true;
		if (CommsModCompat.HasBetterChatUI) return true;
		if (DiegeticsConfig.HideVanillaConsoleChat != null && !DiegeticsConfig.HideVanillaConsoleChat.Value) {
			return true;
		}

		ConsoleWindow.Print(
			__instance.DisplayName + ": " + __instance.ChatText,
			ConsoleColor.Cyan,
			clearLine: false,
			aged: true,
			unformatted: true
		);
		return false;
	}

	/// <summary>
	/// Forwards each printed multiplayer chat message to the 3D visor comms panel / unhelmeted subtitles
	/// and plays the incoming VHF radio beep (or subtle outgoing PTT release pip).
	/// </summary>
	[HarmonyPatch(typeof(ChatMessage), "PrintToConsole")]
	[HarmonyPostfix]
	private static void PrintToConsolePostfix(ChatMessage __instance) {
		if (GameManager.IsBatchMode || __instance == null) return;
		if (string.IsNullOrWhiteSpace(__instance.ChatText)) return;

		bool isLocal = InventoryManager.ParentHuman != null
			&& InventoryManager.ParentHuman.ReferenceId == __instance.HumanId;

		HelmetVisorHudController.NotifyChatMessage(__instance.DisplayName, __instance.ChatText, isLocal);
		UnhelmetedCommsOverlay.NotifyChatMessage(__instance.DisplayName, __instance.ChatText, isLocal);
		if (!CommsModCompat.HasBetterChatUI) {
			SensoryFeedbackController.NotifyCommsTransmission(isLocal);
		}
	}

	/// <summary>
	/// Routes the Chat hotkey (<c>Return</c> / <see cref="KeyMap.Chatting"/>) to <see cref="InlineCommsInputController"/>
	/// instead of opening vanilla <see cref="InputWindow"/> when <see cref="DiegeticsConfig.InlineChatInput"/> is enabled.
	/// </summary>
	[HarmonyPatch(typeof(InventoryManager), "HandleReturnInput")]
	[HarmonyPrefix]
	private static bool HandleReturnInputPrefix() {
		if (GameManager.IsBatchMode || CommsModCompat.HasBetterChatUI || !IsInlineChatEnabled()) {
			return true;
		}
		if (!InventoryManager.ShowUi) {
			return true;
		}
		if (InlineCommsInputController.IsTyping) {
			return false;
		}
		if (IsBlockingUiOpen()) {
			return true;
		}

		InlineCommsInputController.BeginTyping();
		return false;
	}

	/// <summary>Returns whether inline chat input is enabled in configuration.</summary>
	private static bool IsInlineChatEnabled() {
		return DiegeticsConfig.InlineChatInput == null || DiegeticsConfig.InlineChatInput.Value;
	}

	/// <summary>Returns whether a vanilla modal, console, Stationpedia, or rocket canvas is currently capturing Return.</summary>
	private static bool IsBlockingUiOpen() {
		return InventoryManager.DropdownState == InputPanelState.Waiting
			|| InputWindow.InputState == InputPanelState.Waiting
			|| Stationpedia.IsOpen
			|| InputWindowBase.IsInputWindow
			|| ConsoleWindow.IsOpen
			|| (RocketCanvas.Instance != null && RocketCanvas.Instance.IsVisible);
	}

	/// <summary>
	/// Prevents primary/secondary mouse clicks from firing tools while typing inline chat with a locked cursor.
	/// </summary>
	[HarmonyPatch(typeof(InventoryManager), "NormalMode")]
	[HarmonyPrefix]
	private static bool NormalModeWhileTypingPrefix() => !InlineCommsInputController.IsTyping;

	/// <summary>
	/// Prevents placement actions while typing inline chat.
	/// </summary>
	[HarmonyPatch(typeof(InventoryManager), "PlacementMode")]
	[HarmonyPrefix]
	private static bool PlacementModeWhileTypingPrefix() => !InlineCommsInputController.IsTyping;

	/// <summary>
	/// Prevents precision-placement actions while typing inline chat.
	/// </summary>
	[HarmonyPatch(typeof(InventoryManager), "PrecisionPlacementMode")]
	[HarmonyPrefix]
	private static bool PrecisionPlacementWhileTypingPrefix() => !InlineCommsInputController.IsTyping;
}
