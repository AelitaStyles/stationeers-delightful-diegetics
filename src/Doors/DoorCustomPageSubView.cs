// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Api;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Doors;

/// <summary>Built widget references for <see cref="DoorCustomPageSubView"/>.</summary>
internal readonly struct DoorCustomPageWidgets {
	public readonly GameObject Root;
	public readonly TextMeshProUGUI Header;
	public readonly GameObject StatusWell;
	public readonly TextMeshProUGUI StateLabel;
	public readonly ScreenGauge Gauge;
	public readonly Button PrimaryBtn;
	public readonly RawImage CustomIcon;
	public readonly Button PermsBtn;
	public readonly DoorIconGraphic PermsIcon;

	public DoorCustomPageWidgets(
		GameObject root,
		TextMeshProUGUI header,
		GameObject statusWell,
		TextMeshProUGUI stateLabel,
		ScreenGauge gauge,
		Button primaryBtn,
		RawImage customIcon,
		Button permsBtn,
		DoorIconGraphic permsIcon
	) {
		Root = root;
		Header = header;
		StatusWell = statusWell;
		StateLabel = stateLabel;
		Gauge = gauge;
		PrimaryBtn = primaryBtn;
		CustomIcon = customIcon;
		PermsBtn = permsBtn;
		PermsIcon = permsIcon;
	}
}

/// <summary>Builds the uGUI layout for <see cref="DoorCustomPageSubView"/>.</summary>
internal static class DoorCustomPageLayout {
	public static DoorCustomPageWidgets Build(RectTransform parent, Action onPrimaryClick, Action onOpenPerms) {
		GameObject root = DoorUiFactory.CreatePageRoot(parent, "DoorCustomPage", spacing: 8f);
		TextMeshProUGUI header = DoorUiFactory.CreateDoorHeader(root.transform, "SECURITY");

		GameObject statusWell = ScreenLayoutBuilder.CreateWell(root.transform, "CustomStatusWell", verticalLayout: true, padding: 8, spacing: 6f);
		statusWell.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
		UiPrimitives.SetFixedHeight(statusWell.GetComponent<LayoutElement>(), 52f, flexibleWidth: 1f);

		TextMeshProUGUI stateLabel = UiPrimitives.CreateLabel(statusWell.transform, "READY", 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		stateLabel.alignment = TextAlignmentOptions.Center;
		stateLabel.enableAutoSizing = true;
		stateLabel.fontSizeMin = 9f;
		stateLabel.fontSizeMax = 12f;
		stateLabel.enableWordWrapping = false;
		stateLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(stateLabel.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);

		ScreenGauge gauge = ScreenDisplayBuilder.CreateGauge(statusWell.transform, 0f, ScreenVariant.Warning, vertical: false, thickness: 10f);
		gauge.gameObject.SetActive(false);

		Button primaryBtn = DoorButtonFactory.CreatePrimaryActionPad(root.transform, "SCAN", onPrimaryClick, ScreenVariant.Light);
		RawImage customIcon = CreateCustomIconOverlay(primaryBtn.transform);

		GameObject iconRow = DoorIconRowFactory.CreateIconRow(root.transform, height: 64f);
		(Button permsBtn, DoorIconGraphic permsIcon) = DoorIconRowFactory.CreateIconButton(
			iconRow.transform, "Btn_CustomPerms", DoorIconKind.Permissions, onOpenPerms, ScreenVariant.Neutral);

		root.SetActive(false);
		return new DoorCustomPageWidgets(root, header, statusWell, stateLabel, gauge, primaryBtn, customIcon, permsBtn, permsIcon);
	}

	private static RawImage CreateCustomIconOverlay(Transform padTransform) {
		GameObject iconGo = UiPrimitives.CreateChild(padTransform, "PrimaryCustomIcon", typeof(RectTransform), typeof(RawImage));
		RectTransform rt = iconGo.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(1f, 0f);
		rt.anchorMax = new Vector2(1f, 0f);
		rt.pivot = new Vector2(1f, 0f);
		rt.anchoredPosition = new Vector2(-12f, 12f);
		rt.sizeDelta = new Vector2(46f, 46f);
		RawImage img = iconGo.GetComponent<RawImage>();
		img.raycastTarget = false;
		iconGo.SetActive(false);
		return img;
	}
}

/// <summary>Updates <see cref="DoorCustomPageWidgets"/> from live custom-controller state.</summary>
internal static class DoorCustomPageRenderer {
	public static void ApplyState(
		DoorCustomPageWidgets w,
		string headerTitle,
		DiegeticDoorApi.CustomDoorSideState state,
		bool hasPower,
		string feedback
	) {
		w.Header.text = headerTitle;
		w.Header.color = hasPower ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
		UpdateStatusWell(w, state);
		UpdatePrimaryPad(w, state, hasPower, feedback);
		DoorIconRowFactory.SetIconButtonState(w.PermsBtn, w.PermsIcon, DoorIconKind.Permissions, ScreenVariant.Neutral, hasPower);
	}

	private static void UpdateStatusWell(DoorCustomPageWidgets w, DiegeticDoorApi.CustomDoorSideState state) {
		bool showText = !string.IsNullOrEmpty(state.StateText);
		bool showGauge = state.GaugeFill >= 0f;
		bool showWell = showText || showGauge;
		w.StatusWell.SetActive(showWell);
		if (!showWell) {
			return;
		}

		LayoutElement wellLe = w.StatusWell.GetComponent<LayoutElement>();
		if (wellLe != null) {
			float height = showGauge ? 28f : 34f;
			wellLe.preferredHeight = showText && showGauge ? 52f : height;
		}

		w.StateLabel.gameObject.SetActive(showText);
		if (showText) {
			w.StateLabel.text = state.StateText;
			w.StateLabel.color = showGauge ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
		}

		w.Gauge.gameObject.SetActive(showGauge);
		if (showGauge) {
			w.Gauge.SetValue(Mathf.Clamp01(state.GaugeFill));
			w.Gauge.SetVariant(ResolveVariant(state.GaugeVariant, ScreenVariant.Warning));
		}
	}

	private static void UpdatePrimaryPad(
		DoorCustomPageWidgets w,
		DiegeticDoorApi.CustomDoorSideState state,
		bool hasPower,
		string feedback
	) {
		if (!string.IsNullOrEmpty(feedback)) {
			w.PrimaryBtn.interactable = true;
			DoorButtonFactory.SetPrimaryActionPadState(w.PrimaryBtn, ScreenVariant.Danger, feedback, DoorIconKind.Forbidden);
			SetCustomIcon(w, null, ScreenVariant.Danger, hasStandardIcon: true);
			return;
		}
		if (!hasPower) {
			w.PrimaryBtn.interactable = false;
			DoorButtonFactory.SetPrimaryActionPadState(w.PrimaryBtn, ScreenVariant.Neutral, "OFF");
			SetCustomIcon(w, null, ScreenVariant.Neutral, hasStandardIcon: false);
			return;
		}
		ScreenVariant variant = ResolveVariant(state.PadVariant, ScreenVariant.Neutral);
		DoorIconKind? icon = ResolveIconKind(state.PadIcon);
		w.PrimaryBtn.interactable = state.PadInteractable;
		DoorButtonFactory.SetPrimaryActionPadState(w.PrimaryBtn, variant, state.PadTitle, icon);
		SetCustomIcon(w, state.CustomIcon, variant, icon.HasValue);
	}

	private static void SetCustomIcon(DoorCustomPageWidgets w, Texture2D customIcon, ScreenVariant variant, bool hasStandardIcon) {
		bool show = customIcon != null;
		if (w.CustomIcon.gameObject.activeSelf != show) {
			w.CustomIcon.gameObject.SetActive(show);
		}
		if (!show) {
			return;
		}
		w.CustomIcon.texture = customIcon;
		w.CustomIcon.color = ScreenTheme.GetVariantColors(variant).text;
		w.CustomIcon.rectTransform.anchoredPosition = hasStandardIcon ? new Vector2(-66f, 12f) : new Vector2(-12f, 12f);
	}

	private static ScreenVariant ResolveVariant(int raw, ScreenVariant fallback) =>
		raw >= 0 && raw <= (int)ScreenVariant.Danger ? (ScreenVariant)raw : fallback;

	private static DoorIconKind? ResolveIconKind(int raw) =>
		raw >= 0 && raw <= (int)DoorIconKind.Airlock ? (DoorIconKind)raw : null;
}

/// <summary>
/// Portrait door control page rendered when an external mod registers a custom door controller
/// via <see cref="DiegeticDoorApi.RegisterCustomDoorController"/> (e.g. a Security Scanner checkpoint).
/// </summary>
internal sealed class DoorCustomPageSubView {
	private readonly Door _door;
	private readonly int _sideIndex;
	private readonly bool _isBackLabelSide;
	private readonly Action _onStateChanged;
	private readonly Action<string> _showFeedback;
	private readonly DoorCustomPageWidgets _w;

	private DiegeticDoorApi.CustomDoorControllerProvider _activeProvider;

	/// <summary>Constructs the portrait custom-controller sub-view inside <paramref name="parent"/>.</summary>
	public DoorCustomPageSubView(
		RectTransform parent,
		Door door,
		int sideIndex,
		bool isBackLabelSide,
		Action onOpenPerms,
		Action onStateChanged,
		Action<string> showFeedback
	) {
		_door = door;
		_sideIndex = sideIndex;
		_isBackLabelSide = isBackLabelSide;
		_onStateChanged = onStateChanged;
		_showFeedback = showFeedback;
		_w = DoorCustomPageLayout.Build(parent, OnPrimaryClicked, onOpenPerms);
	}

	/// <summary>Resolves whether a custom controller currently governs this door and caches it for <see cref="Refresh"/>.</summary>
	public bool TryBind(out bool isControllerPowered) {
		_activeProvider = DiegeticDoorApi.ResolveCustomController(_door);
		if (_activeProvider == null) {
			isControllerPowered = false;
			return false;
		}
		isControllerPowered = _activeProvider.IsControllerPowered != null && _activeProvider.IsControllerPowered(_door);
		return true;
	}

	/// <summary>Shows or hides the custom page root.</summary>
	public void SetActive(bool active) => _w.Root.SetActive(active);

	/// <summary>Refreshes header, status well, gauge, primary action pad, and settings button.</summary>
	public void Refresh(bool hasPower, string feedback) {
		if (_activeProvider == null) {
			return;
		}
		bool isInside = DoorPermissionsStore.GetDoor(_door.ReferenceId).IsInsideAirlockChamber(_sideIndex);
		DiegeticDoorApi.CustomDoorSideState state = _activeProvider.QuerySide(_door, isInside);
		string title = DoorUiFactory.ResolveSideTitle(_door, _isBackLabelSide, "SECURITY");
		DoorCustomPageRenderer.ApplyState(_w, title, state, hasPower, feedback);
	}

	private void OnPrimaryClicked() {
		if (_activeProvider?.OnPrimaryClick == null) {
			return;
		}
		bool isInside = DoorPermissionsStore.GetDoor(_door.ReferenceId).IsInsideAirlockChamber(_sideIndex);
		string feedback = _activeProvider.OnPrimaryClick(_door, isInside);
		if (!string.IsNullOrEmpty(feedback)) {
			_showFeedback(feedback);
		} else {
			_onStateChanged?.Invoke();
		}
	}
}
