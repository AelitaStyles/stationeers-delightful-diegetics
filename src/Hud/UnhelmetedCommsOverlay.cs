// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using DelightfulDiegetics.Compat;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Renders borderless, cinema-style subtitle lines for multiplayer chat when the player is
/// unhelmeted (outside the 3D visor <c>COMMS</c> terminal). Automatically yields to the 3D
/// visor <c>COMMS</c> panel when wearing a powered helmet or Droid, and yields to
/// <c>BetterChatUI</c> if installed so chat overlays never duplicate.
/// </summary>
internal sealed class UnhelmetedCommsOverlay : MonoBehaviour {
	private const int MaxSubtitleLines = 3;
	private const float HoldDuration = 8.5f;
	private const float FadeDuration = 1.2f;
	private const float TotalDuration = HoldDuration + FadeDuration;

	/// <summary>
	/// Tracks a single formatted chat subtitle line and its elapsed display age.
	/// </summary>
	private sealed class SubtitleEntry {
		public string FormattedText;
		public float Age;
	}

	private static readonly SingletonHost<UnhelmetedCommsOverlay> Host = new("DelightfulDiegetics_UnhelmetedComms");

	private readonly List<SubtitleEntry> _entries = new(MaxSubtitleLines);
	private UnhelmetedCommsUiState _ui;
	private string _lastComposeText;
	private int _lastComposeCaret = -1;
	private bool _lastComposeCaretVisible;

	/// <summary>
	/// Ensures the persistent unhelmeted subtitle overlay exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (!GameManager.IsBatchMode) {
			Host.GetOrCreate();
		}
	}

	/// <summary>
	/// Records a multiplayer chat line into the rolling subtitle buffer.
	/// </summary>
	internal static void NotifyChatMessage(string displayName, string chatText, bool isLocal) {
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(chatText)) return;
		Host.Instance?.AddLine(displayName, chatText, isLocal);
	}

	/// <summary>
	/// Clears active subtitle messages on world unload.
	/// </summary>
	public static void ClearSessionState() {
		// Dispose UI and cloned font material so prefab/asset reloads never retain a stale font atlas.
		Host.Instance?.DisposeUi();
	}

	/// <summary>
	/// Destroys generated UI and font material resources on plugin shutdown.
	/// </summary>
	public static void Shutdown() {
		Host.Instance?.DisposeUi();
		Host.Destroy();
	}

	/// <summary>
	/// Formats and appends a chat line into the rolling subtitle buffer.
	/// </summary>
	private void AddLine(string displayName, string chatText, bool isLocal) {
		string formatted = CommsTextFormatter.FormatSubtitleLine(displayName, chatText, isLocal);

		while (_entries.Count >= MaxSubtitleLines) {
			_entries.RemoveAt(0);
		}
		_entries.Add(new SubtitleEntry {
			FormattedText = formatted,
			Age = 0f
		});
	}

	/// <summary>
	/// Ages active subtitle entries and toggles visibility cleanly against the 3D visor HUD and <c>BetterChatUI</c>.
	/// </summary>
	private void Update() {
		if (GameManager.IsBatchMode) return;

		AgeEntries(WorldManager.IsGamePaused ? 0f : Time.unscaledDeltaTime);

		bool isTyping = InlineCommsInputController.IsTyping && !HelmetVisorHudController.IsCommsHudActive;
		if (!CanDisplaySubtitles(isTyping)) {
			HideImmediate();
			return;
		}

		EnsureUiBuilt();
		if (_ui == null || _ui.CanvasRoot == null) return;

		if (!_ui.CanvasRoot.activeSelf) {
			_ui.CanvasRoot.SetActive(true);
		}

		float peakAlpha = UpdateSubtitleSlots(isTyping);
		UpdateComposeRow(isTyping);
		_ui.RootGroup.alpha = peakAlpha;
	}

	private void EnsureUiBuilt() {
		if (_ui != null && _ui.CanvasRoot != null) return;
		if (GameManager.IsBatchMode) return;
		_ui = UnhelmetedCommsUiBuilder.Build(transform, MaxSubtitleLines);
	}

	private void AgeEntries(float dt) {
		for (int i = _entries.Count - 1; i >= 0; i--) {
			_entries[i].Age += dt;
			if (_entries[i].Age >= TotalDuration) {
				_entries.RemoveAt(i);
			}
		}
	}

	private bool CanDisplaySubtitles(bool isTyping) {
		if (_entries.Count == 0 && !isTyping) return false;
		if (!InventoryManager.ShowUi || GameManager.GameState != GameState.Running || WorldManager.IsGamePaused) {
			return false;
		}
		return !CommsModCompat.HasBetterChatUI && !HelmetVisorHudController.IsCommsHudActive;
	}

	private float UpdateSubtitleSlots(bool isTyping) {
		float peakAlpha = isTyping ? 1f : 0f;
		List<UnhelmetedSubtitleSlot> slots = _ui.Slots;
		for (int i = 0; i < slots.Count; i++) {
			UnhelmetedSubtitleSlot slot = slots[i];
			if (i < _entries.Count) {
				SubtitleEntry entry = _entries[i];
				float alpha = ComputeEntryAlpha(entry.Age);
				peakAlpha = Mathf.Max(peakAlpha, alpha);

				if (!slot.Root.activeSelf) slot.Root.SetActive(true);
				slot.Group.alpha = alpha;
				UiPrimitives.SetTextIfChanged(slot.Text, entry.FormattedText);
			} else if (slot.Root.activeSelf) {
				slot.Root.SetActive(false);
			}
		}
		return peakAlpha;
	}

	private static float ComputeEntryAlpha(float age) {
		if (age <= HoldDuration) return 1f;
		return Mathf.Clamp01(1f - (age - HoldDuration) / FadeDuration);
	}

	private void UpdateComposeRow(bool isTyping) {
		if (_ui.ComposeRoot == null) return;
		if (!isTyping) {
			if (_ui.ComposeRoot.activeSelf) {
				_ui.ComposeRoot.SetActive(false);
				_lastComposeText = null;
			}
			return;
		}

		if (!_ui.ComposeRoot.activeSelf) {
			_ui.ComposeRoot.SetActive(true);
			_lastComposeText = null;
		}
		RefreshComposeText();
	}

	private void RefreshComposeText() {
		if (_ui.ComposeText == null) return;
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
		_ui.ComposeText.text = CommsTextFormatter.FormatComposeLine(rawText, caretPos, caretVis, visorStyle: false);
	}

	/// <summary>
	/// Immediately hides the subtitle canvas without discarding unexpired messages (for helmet open/close handoff).
	/// </summary>
	private void HideImmediate() {
		_lastComposeText = null;
		if (_ui == null) return;
		if (_ui.RootGroup != null) _ui.RootGroup.alpha = 0f;
		if (_ui.CanvasRoot != null && _ui.CanvasRoot.activeSelf) {
			_ui.CanvasRoot.SetActive(false);
		}
	}

	/// <summary>
	/// Destroys the overlay canvas and instanced subtitle font material.
	/// </summary>
	private void DisposeUi() {
		_entries.Clear();
		_lastComposeText = null;
		_lastComposeCaret = -1;
		_lastComposeCaretVisible = false;
		_ui?.DestroyResources();
		_ui = null;
	}

	/// <summary>
	/// Releases resources if the host GameObject is destroyed externally.
	/// </summary>
	private void OnDestroy() {
		DisposeUi();
		Host.NotifyDestroyed(this);
	}
}
