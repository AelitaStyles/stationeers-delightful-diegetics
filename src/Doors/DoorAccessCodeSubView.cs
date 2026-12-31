// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using DelightfulDiegetics.Api;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Doors;

/// <summary>Built widget handles for <see cref="DoorAccessCodeSubView"/>.</summary>
internal readonly struct DoorAccessCodeWidgets {
	public readonly GameObject Root;
	public readonly TextMeshProUGUI Status;
	public readonly ScreenInlineInput AdminInput;
	public readonly ScreenInlineInput UserInput;

	public DoorAccessCodeWidgets(
		GameObject root,
		TextMeshProUGUI status,
		ScreenInlineInput adminInput,
		ScreenInlineInput userInput
	) {
		Root = root;
		Status = status;
		AdminInput = adminInput;
		UserInput = userInput;
	}
}

/// <summary>
/// In-world Admin/User access mask editor mounted inside WorldSpace door panels and console config screens.
/// </summary>
internal sealed class DoorAccessCodeSubView {
	private readonly Func<Thing> _getTarget;
	private readonly Action _onClose;
	private readonly Action _onStateChanged;
	private readonly DoorAccessCodeWidgets _w;

	/// <summary>Constructs the access mask editor inside <paramref name="parent"/>.</summary>
	public DoorAccessCodeSubView(
		RectTransform parent,
		Func<Thing> getTarget,
		Action onClose,
		Action onStateChanged,
		bool fullOverlay = false
	) {
		_getTarget = getTarget;
		_onClose = onClose;
		_onStateChanged = onStateChanged;

		_w = DoorAccessCodeLayoutBuilder.Build(
			parent,
			fullOverlay,
			onClear: OnClearClicked,
			onSave: OnSaveClicked,
			onBack: Close
		);
	}

	/// <summary><c>true</c> while this editor is active.</summary>
	public bool IsVisible => _w.Root != null && _w.Root.activeSelf;

	/// <summary>Opens the editor and populates both inline inputs from the target's current masks.</summary>
	public void Open() {
		Thing target = _getTarget?.Invoke();
		if (!ThingLifetime.IsAlive(target)) {
			return;
		}
		var (adminMask, userMask) = DiegeticAccessApi.GetAccessMasks(target);
		_w.AdminInput.SetValue(adminMask ?? string.Empty);
		_w.UserInput.SetValue(userMask ?? string.Empty);
		ClearError();
		_w.Root.transform.SetAsLastSibling();
		_w.Root.SetActive(true);
	}

	/// <summary>Shows or hides the editor root, blurring inline keyboard focus when hidden.</summary>
	public void SetActive(bool active) {
		if (!active) {
			BlurInputs();
		}
		_w.Root?.SetActive(active);
	}

	/// <summary>Releases keyboard focus from both inline inputs.</summary>
	public void BlurInputs() {
		_w.AdminInput?.Blur();
		_w.UserInput?.Blur();
	}

	private void Close() {
		SetActive(false);
		_onClose?.Invoke();
	}

	private void OnClearClicked() {
		Thing target = _getTarget?.Invoke();
		if (!ThingLifetime.IsAlive(target)) {
			return;
		}
		if (!DiegeticAccessApi.TrySetAccessMasks(target, InventoryManager.ParentHuman, string.Empty, string.Empty, out string error)) {
			ShowError(error ?? "DENIED", ScreenTheme.VariantDanger);
			return;
		}
		_w.AdminInput.SetValue(string.Empty);
		_w.UserInput.SetValue(string.Empty);
		ClearError();
		_onStateChanged?.Invoke();
		Close();
	}

	private void OnSaveClicked() {
		Thing target = _getTarget?.Invoke();
		if (!ThingLifetime.IsAlive(target)) {
			return;
		}
		string admin = _w.AdminInput.Value ?? string.Empty;
		string user = _w.UserInput.Value ?? string.Empty;
		if (!DiegeticAccessApi.TrySetAccessMasks(target, InventoryManager.ParentHuman, admin, user, out string error)) {
			ShowError(error ?? "INVALID CODE", ScreenTheme.VariantDanger);
			return;
		}
		ClearError();
		_onStateChanged?.Invoke();
		Close();
	}

	private void ShowError(string text, Color color) {
		if (_w.Status != null) {
			_w.Status.gameObject.SetActive(true);
			_w.Status.text = text;
			_w.Status.color = color;
		}
	}

	private void ClearError() => _w.Status?.gameObject.SetActive(false);
}

/// <summary>Builds the WorldSpace uGUI hierarchy for <see cref="DoorAccessCodeSubView"/>.</summary>
internal static class DoorAccessCodeLayoutBuilder {
	/// <summary>Builds the Admin/User wildcard access mask editor hierarchy under <paramref name="parent"/>.</summary>
	public static DoorAccessCodeWidgets Build(
		RectTransform parent,
		bool fullOverlay,
		Action onClear,
		Action onSave,
		Action onBack
	) {
		GameObject root = CreateRoot(parent, fullOverlay);
		DoorUiFactory.CreateDoorHeader(root.transform, "ACCESS");
		TextMeshProUGUI status = DoorUiFactory.CreateFooterStrip(root.transform, string.Empty);
		status.gameObject.SetActive(false);

		ScreenInlineInput adminInput = BuildMaskField(root.transform, "ADMIN", onSave);
		ScreenInlineInput userInput = BuildMaskField(root.transform, "USER", onSave);

		GameObject spacer = UiPrimitives.CreateChild(root.transform, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		ScreenLayoutBuilder.SetFlexibleLayout(spacer.GetComponent<LayoutElement>(), 1f, 1f);

		GameObject actionRow = ScreenBuilder.CreateRow(root.transform, "AccessActionRow", height: 38f, spacing: 6f);
		ScreenButtonBuilder.Create(actionRow.transform, "CLEAR", onClear, height: 38f, variant: ScreenVariant.Neutral);
		ScreenButtonBuilder.Create(actionRow.transform, "SAVE", onSave, height: 38f, variant: ScreenVariant.Light);
		ScreenButtonBuilder.Create(root.transform, "BACK", onBack, height: 40f, variant: ScreenVariant.Neutral);

		root.SetActive(false);
		return new DoorAccessCodeWidgets(root, status, adminInput, userInput);
	}

	private static GameObject CreateRoot(RectTransform parent, bool fullOverlay) =>
		fullOverlay
			? DoorUiFactory.CreateFullOverlay(parent, "AirlockAccessCodesOverlay", spacing: 6f)
			: DoorUiFactory.CreatePageRoot(parent, "DoorAccessCodesPage", spacing: 6f);

	private static ScreenInlineInput BuildMaskField(Transform parent, string labelText, Action onSubmit) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, labelText, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.enableWordWrapping = false;
		label.raycastTarget = false;
		UiPrimitives.SetFixedHeight(label.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);

		ScreenInlineInput input = ScreenInputBuilder.CreateInlineInput(
			parent,
			placeholder: "NONE",
			initialValue: string.Empty,
			onSubmitted: _ => onSubmit?.Invoke(),
			height: 34f,
			fontSize: 13.5f,
			unlockCursorWhenFocused: false
		);
		input.MaxLength = 10;
		return input;
	}
}
