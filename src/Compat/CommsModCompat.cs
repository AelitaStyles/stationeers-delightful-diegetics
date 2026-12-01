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
	private static readonly AssemblyProbe _assemblyProbe = new();
	private static bool _hasBetterChatUi;
	private static PropertyInfo _pcmInstanceProp;
	private static MethodInfo _getVoiceModeMethod;

	/// <summary>Whether <c>BetterChatUI</c> (JacksonTheMaster) is loaded.</summary>
	public static bool HasBetterChatUI {
		get {
			EnsureProbed();
			return _hasBetterChatUi;
		}
	}

	/// <summary>Whether <c>Player Communications</c> (<c>StationeersPlayerCommunications</c>) is loaded.</summary>
	public static bool HasPlayerCommunications {
		get {
			EnsureProbed();
			return _pcmInstanceProp != null && _getVoiceModeMethod != null;
		}
	}

	/// <summary>
	/// Queries the active voice mode label (e.g. <c>NORMAL</c>, <c>WHISPER</c>, <c>SHOUT</c>) from
	/// <c>Player Communications</c>, returning <c>false</c> when the mod is absent or uninitialised.
	/// </summary>
	public static bool TryGetVoiceModeLabel(out string label) {
		label = null;
		EnsureProbed();
		if (_pcmInstanceProp == null || _getVoiceModeMethod == null) return false;

		try {
			object mgr = _pcmInstanceProp.GetValue(null);
			if (mgr == null) return false;
			object mode = _getVoiceModeMethod.Invoke(mgr, null);
			if (mode == null) return false;
			label = mode.ToString().ToUpperInvariant();
			return !string.IsNullOrEmpty(label);
		} catch {
			return false;
		}
	}

	/// <summary>
	/// Resolves reflection handles lazily and re-probes if additional assemblies load later.
	/// </summary>
	private static void EnsureProbed() {
		if (!_assemblyProbe.ShouldProbe()) return;

		if (!_hasBetterChatUi) {
			_hasBetterChatUi = SoftModCompat.TryFindType("BetterChatUI", out _);
		}
		if ((_pcmInstanceProp == null || _getVoiceModeMethod == null)
			&& SoftModCompat.TryFindType("BrainClock.PlayerComms.PlayerCommunicationsManager", out Type pcmType)) {
			_pcmInstanceProp = AccessTools.Property(pcmType, "Instance");
			_getVoiceModeMethod = AccessTools.Method(pcmType, "GetCurrentVoiceMode");
		}
	}
}
