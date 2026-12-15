// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Compat;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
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

	/// <summary>
	/// Tracks a single formatted chat subtitle line and its elapsed display age.
	/// </summary>
	private sealed class SubtitleEntry {
		public string FormattedText;
		public float Age;
	}

	/// <summary>
	/// Pre-allocated UI row for rendering one subtitle line.
	/// </summary>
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
	private GameObject _composeRoot;
	private TextMeshProUGUI _composeText;
	private Material _subtitleFontMat;
	private string _lastComposeText;
	private int _lastComposeCaret = -1;
	private bool _lastComposeCaretVisible;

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
		// Dispose UI and cloned font material so prefab/asset reloads never retain a stale font atlas.
		_instance.DisposeUi();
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

		UiPrimitives.ConfigureVerticalLayout(
			stack.GetComponent<VerticalLayoutGroup>(),
			spacing: 4f,
			alignment: TextAnchor.LowerCenter
		);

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

		GameObject composeRow = UiPrimitives.CreateChild(
			stack.transform,
			"Sub_Compose",
			typeof(RectTransform),
			typeof(LayoutElement)
		);
		TextMeshProUGUI compLbl = composeRow.AddComponent<TextMeshProUGUI>();
		if (font != null) compLbl.font = font;
		if (_subtitleFontMat != null) compLbl.fontSharedMaterial = _subtitleFontMat;
		compLbl.fontSize = 18f;
		compLbl.color = new Color(0.95f, 0.96f, 0.98f, 0.98f);
		compLbl.alignment = TextAlignmentOptions.Center;
		compLbl.enableWordWrapping = true;
		compLbl.overflowMode = TextOverflowModes.Truncate;
		compLbl.raycastTarget = false;
		composeRow.SetActive(false);
		_composeRoot = composeRow;
		_composeText = compLbl;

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

		float dt = WorldManager.IsGamePaused ? 0f : Time.unscaledDeltaTime;
		for (int i = _entries.Count - 1; i >= 0; i--) {
			_entries[i].Age += dt;
			if (_entries[i].Age >= TotalDuration) {
				_entries.RemoveAt(i);
			}
		}

		bool isTyping = InlineCommsInputController.IsTyping && !HelmetVisorHudController.IsCommsHudActive;
		if (_entries.Count == 0 && !isTyping) {
			HideImmediate();
			return;
		}

		bool allowSubtitles = (_entries.Count > 0 || isTyping)
			&& InventoryManager.ShowUi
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

		float peakAlpha = isTyping ? 1f : 0f;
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
				UiPrimitives.SetTextIfChanged(slot.Text, entry.FormattedText);
			} else if (slot.Root.activeSelf) {
				slot.Root.SetActive(false);
			}
		}

		if (_composeRoot != null) {
			if (isTyping) {
				if (!_composeRoot.activeSelf) {
					_composeRoot.SetActive(true);
					_lastComposeText = null;
				}
				if (_composeText != null) {
					string rawText = InlineCommsInputController.CurrentText;
					int caretPos = InlineCommsInputController.CaretPosition;
					bool caretVis = InlineCommsInputController.IsCaretVisible;
					if (!string.Equals(rawText, _lastComposeText, System.StringComparison.Ordinal)
						|| caretPos != _lastComposeCaret
						|| caretVis != _lastComposeCaretVisible) {
						_lastComposeText = rawText;
						_lastComposeCaret = caretPos;
						_lastComposeCaretVisible = caretVis;
						_composeText.text = CommsTextFormatter.FormatComposeLine(rawText, caretPos, caretVis, visorStyle: false);
					}
				}
			} else if (_composeRoot.activeSelf) {
				_composeRoot.SetActive(false);
				_lastComposeText = null;
			}
		}

		_rootGroup.alpha = peakAlpha;
	}

	/// <summary>
	/// Immediately hides the subtitle canvas without discarding unexpired messages (for helmet open/close handoff).
	/// </summary>
	private void HideImmediate() {
		_lastComposeText = null;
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
		_composeRoot = null;
		_composeText = null;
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
