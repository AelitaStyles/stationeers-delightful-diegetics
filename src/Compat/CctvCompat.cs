// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Boards;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Optional soft-reflection compatibility for Wikus's CCTV mod (<c>cctv.CircuitboardCameraDisplayMod</c>).
/// Renders the camera feed full-bleed inside the rounded screen bezel with a high-contrast UIKit
/// top label overlay and adapts the configuration screen (<c>Screens[1]</c>) to UIKit.
/// </summary>
internal static class CctvCompat {
	private static readonly AssemblyProbe _assemblyProbe = new();
	private static bool _loggedMissingViewingScreen;
	private static Type _cameraBoardType;
	private static FieldInfo _viewingScreenField;
	private static FieldInfo _currentCameraField;
	private static FieldInfo _transmitterField;
	private static FieldInfo _shaderLdField;
	private static FieldInfo _shaderSdField;
	private static FieldInfo _shaderHdField;
	private static FieldInfo _shaderScanField;

	/// <summary>
	/// Returns a UIKit adapter if <paramref name="board"/> is a CCTV camera display circuitboard
	/// with a readable <c>ViewingScreen</c> field, or <c>null</c> otherwise.
	/// </summary>
	public static ConsoleBoardAdapter TryCreateAdapter(Motherboard board) {
		if (board is not Circuitboard circuitboard) {
			return null;
		}

		EnsureProbed();
		if (_cameraBoardType == null || !_cameraBoardType.IsInstanceOfType(circuitboard)) {
			return null;
		}

		if (_viewingScreenField == null) {
			if (!_loggedMissingViewingScreen) {
				_loggedMissingViewingScreen = true;
				DelightfulDiegeticsPlugin.Log?.LogWarning(
					"CctvCompat: cctv.CircuitboardCameraDisplayMod.ViewingScreen was not found; leaving CCTV screens untouched."
				);
			}
			return null;
		}

		return new CctvCameraDisplayAdapter(circuitboard);
	}

	/// <summary>Clears cached reflection state on prefab reload or shutdown.</summary>
	public static void Reset() {
		_assemblyProbe.Reset();
		_loggedMissingViewingScreen = false;
		_cameraBoardType = null;
		_viewingScreenField = null;
		_currentCameraField = null;
		_transmitterField = null;
		_shaderLdField = null;
		_shaderSdField = null;
		_shaderHdField = null;
		_shaderScanField = null;
	}

	/// <summary>Lazily resolves CCTV mod reflection handles once the assembly is loaded.</summary>
	private static void EnsureProbed() {
		if (_cameraBoardType != null || !_assemblyProbe.ShouldProbe()) {
			return;
		}

		if (!SoftModCompat.TryFindType("cctv.CircuitboardCameraDisplayMod", out _cameraBoardType)) {
			return;
		}

		_viewingScreenField = AccessTools.Field(_cameraBoardType, "ViewingScreen");
		_currentCameraField = AccessTools.Field(_cameraBoardType, "CurrentCamera");
		_transmitterField = AccessTools.Field(_cameraBoardType, "Transmitter");
		_shaderLdField = AccessTools.Field(_cameraBoardType, "shader_LD");
		_shaderSdField = AccessTools.Field(_cameraBoardType, "shader_SD");
		_shaderHdField = AccessTools.Field(_cameraBoardType, "shader_HD");
		_shaderScanField = AccessTools.Field(_cameraBoardType, "shader_SCAN");
	}

	/// <summary>UIKit live screen adapter for CCTV camera display circuitboards.</summary>
	private sealed class CctvCameraDisplayAdapter : ConsoleBoardAdapter {
		private static readonly Color HeaderScrimColor = new(0.05f, 0.06f, 0.08f, 0.68f);

		private readonly Circuitboard _circuitboard;
		private readonly string _modeTag;

		private RawImage _feedImage;
		private TextMeshProUGUI _noFeedLabel;
		private TextMeshProUGUI _headerTitle;
		private TextMeshProUGUI _statusBadge;

		/// <inheritdoc />
		public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

		/// <inheritdoc />
		public override float RefreshInterval => 0.2f;

		/// <summary>Creates a UIKit live adapter for a CCTV camera display <paramref name="board"/>.</summary>
		public CctvCameraDisplayAdapter(Circuitboard board) : base(board) {
			_circuitboard = board;
			_modeTag = ResolveModeTag(board);
		}

		/// <inheritdoc />
		public override void BuildLiveScreen(RectTransform content) {
			// Full-bleed rounded mask matching the console bezel so the camera image fills edge-to-edge.
			var (surface, _) = ScreenBuilder.CreateRoundedSurface(content, ScreenTheme.LcdBlack, "FeedSurface");
			UnityEngine.UI.Mask mask = surface.gameObject.AddComponent<UnityEngine.UI.Mask>();
			mask.showMaskGraphic = true;

			GameObject feedGo = UiPrimitives.CreateChild(surface, "CameraFeed", typeof(RectTransform), typeof(RawImage));
			UiPrimitives.StretchFull(feedGo.GetComponent<RectTransform>());
			_feedImage = feedGo.GetComponent<RawImage>();
			_feedImage.color = Color.white;
			_feedImage.raycastTarget = false;
			_feedImage.enabled = false;

			_noFeedLabel = UiPrimitives.CreateCenteredLabel(
				surface, "NO FEED", 22f, ScreenTheme.TextMuted, paddingX: 12f, paddingY: 8f, style: FontStyles.Bold);

			// Translucent top overlay strip so camera name and status stay legible over any scene brightness.
			GameObject headerScrim = UiPrimitives.CreateChild(surface, "HeaderScrim", typeof(RectTransform), typeof(Image));
			RectTransform scrimRt = headerScrim.GetComponent<RectTransform>();
			scrimRt.anchorMin = new Vector2(0f, 1f);
			scrimRt.anchorMax = new Vector2(1f, 1f);
			scrimRt.pivot = new Vector2(0.5f, 1f);
			scrimRt.anchoredPosition = Vector2.zero;
			scrimRt.sizeDelta = new Vector2(0f, 38f);

			Image scrimImg = headerScrim.GetComponent<Image>();
			scrimImg.color = HeaderScrimColor;
			scrimImg.raycastTarget = false;

			(_headerTitle, _statusBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
				headerScrim.transform,
				defaultTitle: string.Empty,
				defaultBadge: _modeTag,
				height: 32f,
				titleSize: 14f,
				badgeSize: 12f,
				badgeColor: ScreenTheme.TextMuted,
				rowName: "HeaderRow"
			);
			UiPrimitives.StretchFull(
				_headerTitle.transform.parent.GetComponent<RectTransform>(),
				new Vector2(24f, 2f),
				new Vector2(-24f, -4f)
			);
		}

		/// <inheritdoc />
		public override void RefreshLive() {
			if (_circuitboard == null) {
				return;
			}

			RawImage vanillaFeed = _viewingScreenField?.GetValue(_circuitboard) as RawImage;
			bool hasFeed = vanillaFeed != null && vanillaFeed.enabled && vanillaFeed.texture != null;
			_feedImage.texture = hasFeed ? vanillaFeed.texture : null;
			_feedImage.enabled = hasFeed;
			_noFeedLabel.gameObject.SetActive(!hasFeed);

			_headerTitle.text = ResolveHeaderTitle();
			UpdateStatusBadge(hasFeed, HasActiveTransmitter());
		}

		/// <summary>Returns whether the reflected CCTV transmitter reference is alive.</summary>
		private bool HasActiveTransmitter() => ThingLifetime.IsAlive(_transmitterField?.GetValue(_circuitboard));

		/// <summary>Resolves the camera display title, falling back to the custom console title.</summary>
		private string ResolveHeaderTitle() {
			Thing currentCamera = _currentCameraField?.GetValue(_circuitboard) as Thing;
			string cameraName = currentCamera != null ? currentCamera.DisplayName : null;
			if (!string.IsNullOrEmpty(cameraName)) {
				return cameraName.ToUpperInvariant();
			}
			return GetCustomConsoleTitle() ?? string.Empty;
		}

		/// <summary>Updates the mode/feed status badge text and colour.</summary>
		private void UpdateStatusBadge(bool hasFeed, bool hasTransmitter) {
			if (!hasFeed) {
				_statusBadge.text = _modeTag;
				_statusBadge.color = ScreenTheme.TextMuted;
				return;
			}
			_statusBadge.text = hasTransmitter ? $"{_modeTag} / RF" : $"{_modeTag} / LIVE";
			_statusBadge.color = ScreenTheme.VariantSuccess;
		}

		/// <summary>Returns the camera resolution/shader badge label for <paramref name="board"/>.</summary>
		private static string ResolveModeTag(object board) {
			if (_shaderHdField?.GetValue(board) is true) return "HD";
			if (_shaderSdField?.GetValue(board) is true) return "SD";
			if (_shaderLdField?.GetValue(board) is true) return "LD";
			if (_shaderScanField?.GetValue(board) is true) return "SCAN";
			return "CAM";
		}
	}
}
