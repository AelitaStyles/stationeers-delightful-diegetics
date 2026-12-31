// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using HarmonyLib;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Zero-dependency reflection bridge for optional multiplayer communication mods:
/// reads the live proximity voice mode from <c>Player Communications</c> so it remains visible
/// on the 3D Visor HUD when vanilla's external status panel is hidden.
/// </summary>
internal static class CommsModCompat {
	private sealed class VoiceHandles {
		public PropertyInfo InstanceProp;
		public MethodInfo GetVoiceModeMethod;
	}

	private static readonly SoftTypeProbe BetterChatProbe = new("BetterChatUI");
	private static readonly SoftApiBridge<VoiceHandles> VoiceBridge = new(
		"BrainClock.PlayerComms.PlayerCommunicationsManager",
		BindVoiceHandles
	);

	/// <summary>Whether <c>BetterChatUI</c> (JacksonTheMaster) is loaded.</summary>
	public static bool HasBetterChatUI => BetterChatProbe.IsPresent;

	/// <summary>
	/// Queries the active voice mode label (e.g. <c>NORMAL</c>, <c>WHISPER</c>, <c>SHOUT</c>) from
	/// <c>Player Communications</c>, returning <c>false</c> when the mod is absent or uninitialised.
	/// </summary>
	public static bool TryGetVoiceModeLabel(out string label) {
		label = null;
		if (!VoiceBridge.TryGet(out VoiceHandles handles)) return false;

		try {
			object mgr = handles.InstanceProp.GetValue(null);
			if (mgr == null) return false;
			object mode = handles.GetVoiceModeMethod.Invoke(mgr, null);
			if (mode == null) return false;
			label = mode.ToString().ToUpperInvariant();
			return !string.IsNullOrEmpty(label);
		} catch {
			return false;
		}
	}

	/// <summary>Resets cached reflection handles on prefab teardown or plugin shutdown.</summary>
	public static void Reset() {
		BetterChatProbe.Reset();
		VoiceBridge.Reset();
	}

	private static VoiceHandles BindVoiceHandles(Type pcmType) {
		PropertyInfo instanceProp = AccessTools.Property(pcmType, "Instance");
		MethodInfo getVoiceMode = AccessTools.Method(pcmType, "GetCurrentVoiceMode");
		if (instanceProp == null || getVoiceMode == null) {
			return null;
		}
		return new VoiceHandles {
			InstanceProp = instanceProp,
			GetVoiceModeMethod = getVoiceMode
		};
	}
}
