// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using DelightfulDiegetics.Compat;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.HUD;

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

	private sealed class SubtitleEntry {
		public string FormattedText;
		public float Age;
	}

	private sealed class SubtitleSlot {
		public GameObject Root;
		public CanvasGroup Group;
		public TextMeshProUGUI Text;
	}

	private static UnhelmetedCommsOverlay _instance;

	private readonly List<SubtitleEntry> _entries = new(MaxSubtitleLines);
	private readonly List<SubtitleSlot> _slots = new(MaxSubtitleLines);
	private GameObject _canvasRoot;
	private CanvasGroup _rootGroup;
	private Material _subtitleFontMat;

	/// <summary>
	/// Ensures the persistent unhelmeted subtitle overlay exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_UnhelmetedComms");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<UnhelmetedCommsOverlay>();
	}

	/// <summary>
	/// Records a multiplayer chat line into the rolling subtitle buffer.
	/// </summary>
	internal static void NotifyChatMessage(string displayName, string chatText, bool isLocal) {
		if (GameManager.IsBatchMode || _instance == null || string.IsNullOrWhiteSpace(chatText)) return;
		_instance.AddLine(displayName, chatText, isLocal);
	}

	/// <summary>
	/// Clears active subtitle messages on world unload.
	/// </summary>
	public static void ClearSessionState() {
		if (_instance == null) return;
		_instance._entries.Clear();
		_instance.HideImmediate();
	}

	/// <summary>
	/// Destroys generated UI and font material resources on plugin shutdown.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) return;
		_instance.DisposeUi();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>
	/// Builds the borderless bottom-centre subtitle stack once UIKit fonts are available.
	/// </summary>
	private void EnsureUiBuilt() {
		if (_canvasRoot != null || GameManager.IsBatchMode) return;

		_canvasRoot = new GameObject("DD_UnhelmetedSubtitlesCanvas");
		_canvasRoot.transform.SetParent(transform, worldPositionStays: false);

		Canvas canvas = _canvasRoot.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = -40;

		CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		_rootGroup = _canvasRoot.AddComponent<CanvasGroup>();
		_rootGroup.interactable = false;
		_rootGroup.blocksRaycasts = false;
		_rootGroup.alpha = 0f;

		GameObject stack = UiPrimitives.CreateChild(
			_canvasRoot.transform,
			"SubtitleStack",
			typeof(RectTransform),
			typeof(VerticalLayoutGroup)
		);
		RectTransform stackRect = stack.GetComponent<RectTransform>();
		stackRect.anchorMin = new Vector2(0.5f, 0f);
		stackRect.anchorMax = new Vector2(0.5f, 0f);
		stackRect.pivot = new Vector2(0.5f, 0f);
		stackRect.anchoredPosition = new Vector2(0f, 148f);
		stackRect.sizeDelta = new Vector2(760f, 120f);

		VerticalLayoutGroup vlg = stack.GetComponent<VerticalLayoutGroup>();
		vlg.spacing = 4f;
		vlg.childControlWidth = true;
		vlg.childControlHeight = true;
		vlg.childForceExpandWidth = true;
		vlg.childForceExpandHeight = false;
		vlg.childAlignment = TextAnchor.LowerCenter;

		TMP_FontAsset font = UiAssets.Font;
		if (font != null && font.material != null) {
			_subtitleFontMat = new Material(font.material) { name = "DD_SubtitleUnderlayMat" };
			_subtitleFontMat.EnableKeyword("UNDERLAY_ON");
			_subtitleFontMat.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.88f));
			_subtitleFontMat.SetFloat("_UnderlayOffsetX", 0.65f);
			_subtitleFontMat.SetFloat("_UnderlayOffsetY", -0.65f);
			_subtitleFontMat.SetFloat("_UnderlayDilate", 0.35f);
			_subtitleFontMat.SetFloat("_UnderlaySoftness", 0.25f);
		}

		for (int i = 0; i < MaxSubtitleLines; i++) {
			GameObject row = UiPrimitives.CreateChild(
				stack.transform,
				$"Sub_{i}",
				typeof(RectTransform),
				typeof(CanvasGroup),
				typeof(LayoutElement)
			);
			TextMeshProUGUI lbl = row.AddComponent<TextMeshProUGUI>();
			if (font != null) lbl.font = font;
			if (_subtitleFontMat != null) lbl.fontSharedMaterial = _subtitleFontMat;
			lbl.fontSize = 18f;
			lbl.color = new Color(0.95f, 0.96f, 0.98f, 0.96f);
			lbl.alignment = TextAlignmentOptions.Center;
			lbl.enableWordWrapping = true;
			lbl.overflowMode = TextOverflowModes.Truncate;
			lbl.raycastTarget = false;

			row.SetActive(false);
			_slots.Add(new SubtitleSlot {
				Root = row,
				Group = row.GetComponent<CanvasGroup>(),
				Text = lbl
			});
		}

		_canvasRoot.SetActive(false);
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

		if (_entries.Count == 0) {
			HideImmediate();
			return;
		}

		float dt = WorldManager.IsGamePaused ? 0f : Time.unscaledDeltaTime;
		for (int i = _entries.Count - 1; i >= 0; i--) {
			_entries[i].Age += dt;
			if (_entries[i].Age >= TotalDuration) {
				_entries.RemoveAt(i);
			}
		}

		bool allowSubtitles = _entries.Count > 0
			&& GameManager.GameState == GameState.Running
			&& !WorldManager.IsGamePaused
			&& !CommsModCompat.HasBetterChatUI
			&& !HelmetVisorHudController.IsCommsHudActive;

		if (!allowSubtitles) {
			HideImmediate();
			return;
		}

		EnsureUiBuilt();
		if (_canvasRoot == null) return;

		if (!_canvasRoot.activeSelf) {
			_canvasRoot.SetActive(true);
		}

		float peakAlpha = 0f;
		for (int i = 0; i < _slots.Count; i++) {
			SubtitleSlot slot = _slots[i];
			if (i < _entries.Count) {
				SubtitleEntry entry = _entries[i];
				float alpha = entry.Age <= HoldDuration
					? 1f
					: Mathf.Clamp01(1f - (entry.Age - HoldDuration) / FadeDuration);
				peakAlpha = Mathf.Max(peakAlpha, alpha);

				if (!slot.Root.activeSelf) slot.Root.SetActive(true);
				slot.Group.alpha = alpha;
				if (slot.Text.text != entry.FormattedText) {
					slot.Text.text = entry.FormattedText;
				}
			} else if (slot.Root.activeSelf) {
				slot.Root.SetActive(false);
			}
		}

		_rootGroup.alpha = peakAlpha;
	}

	/// <summary>
	/// Immediately hides the subtitle canvas without discarding unexpired messages (for helmet open/close handoff).
	/// </summary>
	private void HideImmediate() {
		if (_rootGroup != null) _rootGroup.alpha = 0f;
		if (_canvasRoot != null && _canvasRoot.activeSelf) {
			_canvasRoot.SetActive(false);
		}
	}

	/// <summary>
	/// Destroys the overlay canvas and instanced subtitle font material.
	/// </summary>
	private void DisposeUi() {
		_entries.Clear();
		_slots.Clear();
		if (_canvasRoot != null) {
			Destroy(_canvasRoot);
			_canvasRoot = null;
		}
		_rootGroup = null;
		if (_subtitleFontMat != null) {
			Destroy(_subtitleFontMat);
			_subtitleFontMat = null;
		}
	}

	/// <summary>
	/// Releases resources if the host GameObject is destroyed externally.
	/// </summary>
	private void OnDestroy() {
		DisposeUi();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}
}
