// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Layout, banner, and list container helpers for <see cref="CircuitboardConfigView"/>.
/// </summary>
internal static class CircuitboardConfigLayoutHelper {
	/// <summary>Creates the scrollable device list container and its empty-state label.</summary>
	public static (GameObject ListFrame, RectTransform ListContent, TextMeshProUGUI EmptyLabel) CreateDeviceList(RectTransform content) {
		var (listScroll, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		GameObject listFrame = listScroll.transform.parent.gameObject;
		TextMeshProUGUI emptyLabel = CreateEmptyLabel(listContent);
		return (listFrame, listContent, emptyLabel);
	}

	/// <summary>Returns whether <paramref name="virtualSize"/> classifies as a wide (2x1) screen.</summary>
	public static bool IsWideViewport(Vector2 virtualSize) =>
		ScreenViewportScaler.ClassifyAspect(virtualSize) == ScreenAspectLayout.Wide;

	/// <summary>Reparents toolbar rows for wide or stacked config layouts.</summary>
	public static void ApplyToolbarLayout(
		RectTransform contentRoot,
		GameObject wideToolbar,
		GameObject slaveBanner,
		GameObject extrasRow,
		GameObject filterRow,
		GameObject listFrame,
		bool useCombinedToolbar
	) {
		if (useCombinedToolbar) {
			ScreenLayoutBuilder.ReparentInOrder(wideToolbar.transform, 0, extrasRow.transform, filterRow.transform);
			ScreenLayoutBuilder.ReparentInOrder(contentRoot, 1, slaveBanner.transform, wideToolbar.transform, listFrame.transform);
			SetFlexibleWidth(extrasRow, 1.15f);
			SetFlexibleWidth(filterRow, 0.85f);
			return;
		}

		ScreenLayoutBuilder.ReparentInOrder(
			contentRoot, 1, slaveBanner.transform, extrasRow.transform, filterRow.transform, listFrame.transform);
		SetFlexibleWidth(extrasRow, 1f);
		SetFlexibleWidth(filterRow, 1f);
	}

	/// <summary>Destroys all tracked device row objects and clears the list.</summary>
	public static void DestroyRowObjects(List<GameObject> rowObjects) {
		for (int i = 0; i < rowObjects.Count; i++) {
			if (rowObjects[i] != null) {
				UnityEngine.Object.Destroy(rowObjects[i]);
			}
		}
		rowObjects.Clear();
	}

	/// <summary>Creates the enslaved-console notice banner (hidden by default).</summary>
	public static (GameObject Banner, TextMeshProUGUI Label) CreateSlaveBanner(RectTransform content) {
		GameObject banner = UiPrimitives.CreateChild(
			content, "SlaveBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(
			banner.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.VariantWarning, raycastTarget: false);
		UiPrimitives.SetFixedHeight(banner.GetComponent<LayoutElement>(), 30f, flexibleWidth: 1f);
		TextMeshProUGUI label = UiPrimitives.CreateCenteredLabel(
			banner.transform, string.Empty, 13f, ScreenTheme.TextDark, paddingX: 8f, paddingY: 2f, style: FontStyles.Bold);
		banner.SetActive(false);
		return (banner, label);
	}

	private static void SetFlexibleWidth(GameObject row, float width) {
		LayoutElement le = row.GetComponent<LayoutElement>();
		if (le != null) {
			le.flexibleWidth = width;
		}
	}

	private static TextMeshProUGUI CreateEmptyLabel(Transform listContent) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(listContent, "No devices", 13f, ScreenTheme.TextMuted);
		label.alignment = TextAlignmentOptions.Center;
		label.enableWordWrapping = true;
		label.raycastTarget = false;
		LayoutElement emptyLe = label.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 48f;
		label.gameObject.SetActive(false);
		return label;
	}
}

/// <summary>
/// Interactive device row factory for <see cref="CircuitboardConfigView"/>.
/// </summary>
internal static class CircuitboardConfigRowFactory {
	/// <summary>Instantiates a single interactive device row in the scrollable list.</summary>
	public static GameObject CreateDeviceRow(
		Transform parent,
		Device device,
		string tag,
		ConfigDeviceBadge? badge,
		bool isEnslaved,
		Action onClicked
	) {
		bool interactable = !isEnslaved
			&& tag is not ("MASTER" or "BUSY_MASTER" or "BUSY_SLAVE")
			&& (!badge.HasValue || badge.Value.CanInteract);

		(string statusText, Color statusColor, Color rowTint) = ResolveRowVisuals(tag, badge);

		GameObject rowGo = UiPrimitives.CreateChild(
			parent, $"Device_{device.ReferenceId}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 32f, flexibleWidth: 1f);

		ColorBlock colors = ScreenTheme.InteractiveColors(ScreenVariant.Neutral);
		colors.normalColor = rowTint;
		colors.highlightedColor = Color.Lerp(rowTint, ScreenTheme.RowHoverFill, 0.55f);
		colors.pressedColor = Color.Lerp(rowTint, Color.black, 0.2f);
		colors.selectedColor = rowTint;

		Button button = UiPrimitives.ConfigureButton(rowGo.GetComponent<Button>(), bg, colors, () => onClicked());
		button.interactable = interactable;
		ScreenAudio.Attach(rowGo);

		GameObject inner = ScreenBuilder.CreateRow(rowGo.transform, "Inner", height: 32f, spacing: 6f);
		UiPrimitives.StretchFull(inner.GetComponent<RectTransform>(), new Vector2(10f, 0f), new Vector2(-10f, 0f));

		TextMeshProUGUI nameLabel = UiPrimitives.CreateLabel(
			inner.transform, device.DisplayName ?? device.PrefabName, 14f, ScreenTheme.TextPrimary);
		nameLabel.enableWordWrapping = false;
		nameLabel.overflowMode = TextOverflowModes.Ellipsis;
		nameLabel.raycastTarget = false;
		LayoutElement nameLe = nameLabel.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 32f;

		TextMeshProUGUI statusLabel = UiPrimitives.CreateLabel(
			inner.transform, statusText, 12f, statusColor, FontStyles.Bold);
		statusLabel.alignment = TextAlignmentOptions.MidlineRight;
		statusLabel.enableWordWrapping = false;
		statusLabel.raycastTarget = false;
		LayoutElement statusLe = statusLabel.gameObject.AddComponent<LayoutElement>();
		statusLe.preferredHeight = 32f;

		return rowGo;
	}

	private static (string StatusText, Color StatusColor, Color RowTint) ResolveRowVisuals(string tag, ConfigDeviceBadge? badge) {
		(string statusText, Color statusColor, Color rowTint) = tag switch {
			"LINKED" => ("LINKED", ScreenTheme.VariantSuccess, UiTheme.Rgb(42, 68, 46)),
			"OFFLINE" => ("OFFLINE", ScreenTheme.VariantWarning, UiTheme.Rgb(68, 56, 36)),
			"MASTER" => ("MASTER", ScreenTheme.VariantWarning, ScreenTheme.RowFill),
			"SLAVE" => ("SLAVE", ScreenTheme.TextPrimary, UiTheme.Rgb(58, 58, 62)),
			"BUSY_MASTER" => ("MASTER", ScreenTheme.TextMuted, ScreenTheme.RowFill),
			"BUSY_SLAVE" => ("SLAVE", ScreenTheme.TextMuted, ScreenTheme.RowFill),
			"MAKE_SLAVE" => ("LINK SLAVE", ScreenTheme.TextPrimary, ScreenTheme.RowFill),
			_ => ("ADD", ScreenTheme.TextMuted, ScreenTheme.RowFill)
		};

		if (badge.HasValue && !string.IsNullOrEmpty(badge.Value.RoleText)) {
			if (tag == "OFFLINE") {
				statusText = $"{badge.Value.RoleText} | OFFLINE";
				statusColor = ScreenTheme.VariantWarning;
			} else {
				statusText = badge.Value.RoleText;
				statusColor = badge.Value.RoleColor;
			}
		}

		return (statusText, statusColor, rowTint);
	}
}

/// <summary>
/// Inline filter prompt and clear button bar for <see cref="CircuitboardConfigView"/>.
/// </summary>
internal sealed class CircuitboardConfigFilterBar {
	private readonly Button _filterButton;
	private readonly ScreenInlineInput _inlineInput;
	private readonly Button _clearButton;

	/// <summary>Root GameObject for the filter bar row.</summary>
	public GameObject Row { get; }

	/// <summary>Creates the filter bar inside <paramref name="content"/>.</summary>
	public CircuitboardConfigFilterBar(
		RectTransform content,
		string initialFilter,
		Action<string> onSubmitted,
		Action onClear
	) {
		Row = ScreenBuilder.CreateRow(content, "FilterRow", height: 32f, spacing: 6f);
		(_filterButton, _) = ScreenInputBuilder.CreatePrompt(
			Row.transform,
			promptTitle: "Filter Devices",
			placeholder: "Filter devices...",
			initialValue: initialFilter,
			onSubmitted: onSubmitted,
			height: 32f
		);
		_inlineInput = _filterButton != null ? _filterButton.GetComponent<ScreenInlineInput>() : null;
		_clearButton = ScreenButtonBuilder.Create(
			Row.transform, "Clear", onClear, height: 32f, width: 64f, variant: ScreenVariant.Neutral);
	}

	/// <summary>Releases keyboard focus if the inline filter input is active.</summary>
	public void BlurInputs() {
		if (_inlineInput != null && _inlineInput.IsFocused) {
			_inlineInput.Blur(submit: false, silent: true);
		}
	}

	/// <summary>Synchronises the filter text and enabled states with the board.</summary>
	public void Refresh(string filter, bool isEnslaved) {
		if (isEnslaved) {
			BlurInputs();
		}

		if (_filterButton != null) {
			bool isEditingInline = _inlineInput != null && _inlineInput.IsFocused;
			if (!isEditingInline && !string.Equals(ScreenInputBuilder.GetPromptValue(_filterButton), filter, StringComparison.Ordinal)) {
				ScreenInputBuilder.SetPromptValue(_filterButton, filter);
			}
			_filterButton.interactable = !isEnslaved;
		}

		if (_clearButton != null) {
			_clearButton.gameObject.SetActive(!string.IsNullOrEmpty(filter));
			_clearButton.interactable = !isEnslaved;
		}
	}
}
