// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using DelightfulDiegetics.Compat;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Manages the top-left 3D visor <c>COMMS</c> chat feed, rolling message expiration,
/// <c>Player Communications</c> VOX mode indicator, and live inline chat compose row.
/// </summary>
internal sealed class VisorCommsUpdater {
	private const float CommsHoldDuration = 12.0f;
	private const float CommsFadeDuration = 1.4f;
	private const float CommsTotalDuration = CommsHoldDuration + CommsFadeDuration;

	/// <summary>Tracks a single formatted visor chat entry and its elapsed age.</summary>
	private sealed class CommsEntry {
		public string FormattedText;
		public bool IsLocal;
		public float Age;
	}

	private readonly List<CommsEntry> _commsEntries = new(VisorHudBuilder.MaxCommsMessages);
	private string _lastComposeText;
	private int _lastComposeCaret = -1;
	private bool _lastComposeCaretVisible;
	private string _lastCommsVoiceLabel;

	/// <summary>Resets cached voice label after a rig rebuild.</summary>
	public void ResetForRigRebuild() {
		_lastCommsVoiceLabel = null;
	}

	/// <summary>Clears rolling chat messages and cached compose state on world teardown.</summary>
	public void Reset() {
		_commsEntries.Clear();
		_lastComposeText = null;
		_lastComposeCaret = -1;
		_lastComposeCaretVisible = false;
		_lastCommsVoiceLabel = null;
	}

	/// <summary>Records a formatted chat transmission into the rolling visor <c>COMMS</c> buffer.</summary>
	public void AddMessage(string displayName, string chatText, bool isLocal) {
		string formatted = CommsTextFormatter.FormatVisorCommsLine(displayName, chatText, isLocal);

		while (_commsEntries.Count >= VisorHudBuilder.MaxCommsMessages) {
			_commsEntries.RemoveAt(0);
		}
		_commsEntries.Add(new CommsEntry {
			FormattedText = formatted,
			IsLocal = isLocal,
			Age = 0f
		});
	}

	/// <summary>Ages and expires rolling visor chat entries each unpaused frame.</summary>
	public void AgeEntries() {
		float dt = WorldManager.IsGamePaused ? 0f : Time.unscaledDeltaTime;
		if (dt <= 0f) return;
		for (int i = _commsEntries.Count - 1; i >= 0; i--) {
			_commsEntries[i].Age += dt;
			if (_commsEntries[i].Age >= CommsTotalDuration) {
				_commsEntries.RemoveAt(i);
			}
		}
	}

	/// <summary>
	/// Updates the top-left 3D visor <c>COMMS</c> panel and hides it cleanly when idle.
	/// </summary>
	public void UpdatePanel(VisorHudBuilder.HudElements ui, bool systemsActive) {
		if (ui?.CommsContainer == null || ui.CommsGroup == null) return;

		string voiceLabel = null;
		bool hasVoiceMode = systemsActive && CommsModCompat.TryGetVoiceModeLabel(out voiceLabel);
		bool isTyping = systemsActive && InlineCommsInputController.IsTyping;
		if (!ShouldShowPanel(systemsActive, hasVoiceMode, isTyping)) {
			HidePanel(ui);
			return;
		}

		if (!ui.CommsContainer.activeSelf) {
			ui.CommsContainer.SetActive(true);
		}

		UpdateVoiceLabel(ui, hasVoiceMode, voiceLabel);
		float peakAlpha = UpdateMessageSlots(ui, isTyping, hasVoiceMode);
		UpdateComposeRow(ui, isTyping);
		ui.CommsGroup.alpha = peakAlpha;
	}

	private bool ShouldShowPanel(bool systemsActive, bool hasVoiceMode, bool isTyping) =>
		systemsActive && (_commsEntries.Count > 0 || hasVoiceMode || isTyping);

	private static void HidePanel(VisorHudBuilder.HudElements ui) {
		if (ui.CommsComposeRoot != null && ui.CommsComposeRoot.activeSelf) {
			ui.CommsComposeRoot.SetActive(false);
		}
		if (ui.CommsContainer.activeSelf) {
			ui.CommsContainer.SetActive(false);
		}
		ui.CommsGroup.alpha = 0f;
	}

	private void UpdateVoiceLabel(VisorHudBuilder.HudElements ui, bool hasVoiceMode, string voiceLabel) {
		if (ui.CommsVoiceLabel == null) return;
		string nextVoice = hasVoiceMode ? voiceLabel : string.Empty;
		if (string.Equals(nextVoice, _lastCommsVoiceLabel, StringComparison.Ordinal)) return;

		_lastCommsVoiceLabel = nextVoice;
		ui.CommsVoiceLabel.text = hasVoiceMode ? $"VOX {voiceLabel}" : string.Empty;
	}

	private float UpdateMessageSlots(VisorHudBuilder.HudElements ui, bool isTyping, bool hasVoiceMode) {
		float peakAlpha = ResolveBaseAlpha(isTyping, hasVoiceMode);
		for (int i = 0; i < ui.CommsSlots.Count; i++) {
			VisorHudBuilder.CommsMessageSlot slot = ui.CommsSlots[i];
			if (i < _commsEntries.Count) {
				CommsEntry entry = _commsEntries[i];
				float msgAlpha = ComputeEntryAlpha(entry.Age);
				peakAlpha = Mathf.Max(peakAlpha, msgAlpha);
				ApplySlotEntry(slot, entry, msgAlpha);
			} else if (slot.Root.activeSelf) {
				slot.Root.SetActive(false);
			}
		}
		return peakAlpha;
	}

	private static float ResolveBaseAlpha(bool isTyping, bool hasVoiceMode) {
		if (isTyping) return 1f;
		return hasVoiceMode ? 0.85f : 0f;
	}

	private static float ComputeEntryAlpha(float age) {
		if (age <= CommsHoldDuration) return 1f;
		return Mathf.Clamp01(1f - (age - CommsHoldDuration) / CommsFadeDuration);
	}

	private static void ApplySlotEntry(VisorHudBuilder.CommsMessageSlot slot, CommsEntry entry, float alpha) {
		if (!slot.Root.activeSelf) slot.Root.SetActive(true);
		slot.Group.alpha = alpha;
		slot.Pip.color = entry.IsLocal ? VisorHudBuilder.AmberDim : VisorHudBuilder.AmberPrimary;
		if (slot.Text.text != entry.FormattedText) {
			slot.Text.text = entry.FormattedText;
		}
	}

	private void UpdateComposeRow(VisorHudBuilder.HudElements ui, bool isTyping) {
		if (ui.CommsComposeRoot == null) return;
		if (!isTyping) {
			if (ui.CommsComposeRoot.activeSelf) {
				ui.CommsComposeRoot.SetActive(false);
				_lastComposeText = null;
			}
			return;
		}

		if (!ui.CommsComposeRoot.activeSelf) {
			ui.CommsComposeRoot.SetActive(true);
			_lastComposeText = null;
		}
		RefreshComposeText(ui);
	}

	private void RefreshComposeText(VisorHudBuilder.HudElements ui) {
		if (ui.CommsComposeText == null) return;
		string rawText = InlineCommsInputController.CurrentText;
		int caretPos = InlineCommsInputController.CaretPosition;
		bool caretVis = InlineCommsInputController.IsCaretVisible;
		if (string.Equals(rawText, _lastComposeText, StringComparison.Ordinal)
			&& caretPos == _lastComposeCaret
			&& caretVis == _lastComposeCaretVisible) {
			return;
		}

		_lastComposeText = rawText;
		_lastComposeCaret = caretPos;
		_lastComposeCaretVisible = caretVis;
		ui.CommsComposeText.text = CommsTextFormatter.FormatComposeLine(rawText, caretPos, caretVis, visorStyle: true);
	}
}
