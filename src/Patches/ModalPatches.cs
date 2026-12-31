// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.UI;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UI;
using UnityEngine.Events;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Routes vanilla <see cref="ConfirmationPanel"/> and <see cref="PromptPanel"/> popups through
/// UIKit <see cref="ConfirmModal"/> when <see cref="DiegeticsConfig.UseUiKitGameModals"/> is enabled.
/// Vanilla <see cref="InputWindow"/> overrides live in <see cref="InputWindowModalPatches"/>.
/// </summary>
internal static class ModalPatches {
	private const string ConfirmationTag = "ConfirmationPanel";
	private const string PromptTag = "PromptPanel";

	/// <summary>
	/// Resets static <see cref="InputWindow"/> and <see cref="PromptPanel"/> state on world teardown or plugin unload.
	/// </summary>
	public static void ResetState() {
		InputWindowModalPatches.ResetState();
		if (PromptPanel.Instance != null) {
			PromptPanel.Instance.IsActive = false;
		}
	}

	/// <summary>
	/// Returns <c>true</c> when vanilla modal popups should be routed through UIKit replacements.
	/// </summary>
	internal static bool ShouldIntercept() {
		return !GameManager.IsBatchMode
			&& DiegeticsConfig.UseUiKitGameModals != null
			&& DiegeticsConfig.UseUiKitGameModals.Value;
	}

	/// <summary>
	/// Wraps an optional <see cref="UnityAction"/> as a plain <see cref="Action"/> for <see cref="ConfirmModal"/>.
	/// </summary>
	private static Action ToAction(UnityAction action) => action != null ? action.Invoke : null;

	/// <summary>
	/// Returns <c>true</c> if the dialogue represents a destructive delete confirmation.
	/// </summary>
	private static bool IsDeleteDialogue(string title, string btn1, string btn2, string btn3) {
		string deleteLabel = Localization.GetInterface("ButtonDelete");
		return MatchesDelete(btn1, deleteLabel)
			|| MatchesDelete(btn2, deleteLabel)
			|| MatchesDelete(btn3, deleteLabel)
			|| (!string.IsNullOrEmpty(title) && title.IndexOf("Delete", StringComparison.OrdinalIgnoreCase) >= 0);
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="label"/> matches the localised or English Delete button text.
	/// </summary>
	private static bool MatchesDelete(string label, string localisedDelete) {
		if (string.IsNullOrWhiteSpace(label)) return false;
		return (!string.IsNullOrEmpty(localisedDelete) && string.Equals(label, localisedDelete, StringComparison.OrdinalIgnoreCase))
			|| string.Equals(label, "Delete", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Returns the vanilla alert/warning icon texture from <see cref="AlertPanel"/> or <see cref="PromptPanel"/>.
	/// </summary>
	private static UnityEngine.Texture GetVanillaWarningIcon() {
		if (AlertPanel.Instance != null && AlertPanel.Instance.AlertTexture != null) {
			return AlertPanel.Instance.AlertTexture;
		}
		return PromptPanel.Instance != null ? PromptPanel.Instance.PromptTexture : null;
	}

	/// <summary>
	/// Pushes a <see cref="PromptPanel"/> request onto <see cref="ConfirmModal"/> while mirroring
	/// <see cref="PromptPanel.IsActive"/> across its lifecycle, placing Cancel on the left and Confirm on the right.
	/// </summary>
	private static void PushPrompt(
		string title,
		string message,
		string confirmText,
		UnityAction confirmAction,
		string cancelText,
		UnityAction cancelAction,
		bool isEscapable,
		Action onClosed = null
	) {
		bool hasCancel = !string.IsNullOrEmpty(cancelText);
		bool isDelete = IsDeleteDialogue(title, confirmText, cancelText, null);

		ConfirmModal.Push(new ConfirmModal.Request {
			Title = title,
			Message = message,
			HeaderIcon = isDelete ? GetVanillaWarningIcon() : null,
			Button1Text = hasCancel ? cancelText : confirmText,
			Button1Action = ToAction(hasCancel ? cancelAction : confirmAction),
			Button2Text = hasCancel ? confirmText : null,
			Button2Action = hasCancel ? ToAction(confirmAction) : null,
			CloseOnEscape = isEscapable,
			OnEscape = hasCancel ? ToAction(cancelAction) : null,
			Tag = PromptTag,
			OnShown = () => {
				if (PromptPanel.Instance != null) PromptPanel.Instance.IsActive = true;
			},
			OnClosed = () => {
				if (PromptPanel.Instance != null) PromptPanel.Instance.IsActive = false;
				onClosed?.Invoke();
			}
		});
	}

	/// <summary>
	/// Redirects <see cref="ConfirmationPanel.ShowRaw"/> to <see cref="ConfirmModal"/>.
	/// </summary>
	[HarmonyPatch(typeof(ConfirmationPanel), nameof(ConfirmationPanel.ShowRaw))]
	private static class ConfirmationShowRawPatch {
		/// <summary>
		/// Pushes the confirmation request onto <see cref="ConfirmModal"/> and skips the vanilla panel.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string message,
			string button1Text,
			UnityAction button1OnClick,
			string button2Text,
			UnityAction button2OnClick,
			string button3Text,
			UnityAction button3OnClick,
			bool closeOnEscape
		) {
			if (!ShouldIntercept()) return true;

			ButtonStyle button3Style = NormaliseButtonOrder(
				ref button1Text, ref button1OnClick,
				ref button2Text, ref button2OnClick,
				ref button3Text, ref button3OnClick
			);

			bool isDelete = IsDeleteDialogue(title, button1Text, button2Text, button3Text);

			ConfirmModal.Push(new ConfirmModal.Request {
				Title = title,
				Message = message,
				HeaderIcon = isDelete ? GetVanillaWarningIcon() : null,
				Button1Text = button1Text,
				Button1Action = ToAction(button1OnClick),
				Button2Text = button2Text,
				Button2Action = ToAction(button2OnClick),
				Button3Text = button3Text,
				Button3Action = ToAction(button3OnClick),
				Button3Style = button3Style,
				CloseOnEscape = closeOnEscape,
				Tag = ConfirmationTag
			});
			return false;
		}

		/// <summary>Orders Cancel on the left and Save/Confirm on the right for consistent modal button layout.</summary>
		private static ButtonStyle NormaliseButtonOrder(
			ref string button1Text,
			ref UnityAction button1OnClick,
			ref string button2Text,
			ref UnityAction button2OnClick,
			ref string button3Text,
			ref UnityAction button3OnClick
		) {
			bool hasBtn1 = !string.IsNullOrEmpty(button1Text);
			bool hasBtn2 = !string.IsNullOrEmpty(button2Text);
			bool hasBtn3 = !string.IsNullOrEmpty(button3Text);

			if (hasBtn1 && hasBtn2 && !hasBtn3 && IsCancelLabel(button2Text) && !IsCancelLabel(button1Text)) {
				// Keep Cancel/No/Close on the left and the confirming action on the right.
				(button1Text, button2Text) = (button2Text, button1Text);
				(button1OnClick, button2OnClick) = (button2OnClick, button1OnClick);
				return ButtonStyle.Default;
			}
			if (hasBtn2 && hasBtn3
				&& string.Equals(button2Text, Localization.GetInterface("ButtonSave"), StringComparison.OrdinalIgnoreCase)) {
				// Place "Save And Exit" in the rightmost primary slot instead of the middle.
				(button2Text, button3Text) = (button3Text, button2Text);
				(button2OnClick, button3OnClick) = (button3OnClick, button2OnClick);
				return ButtonStyle.Primary;
			}
			return ButtonStyle.Default;
		}

		/// <summary>Returns <c>true</c> if <paramref name="label"/> matches a localised Cancel, No, or Close button.</summary>
		private static bool IsCancelLabel(string label) {
			if (string.IsNullOrWhiteSpace(label)) return false;
			return string.Equals(label, Localization.GetInterface("ButtonCancel"), StringComparison.OrdinalIgnoreCase)
				|| string.Equals(label, Localization.GetInterface("ButtonNo"), StringComparison.OrdinalIgnoreCase)
				|| string.Equals(label, Localization.GetInterface("ButtonClose"), StringComparison.OrdinalIgnoreCase)
				|| string.Equals(label, "Cancel", StringComparison.OrdinalIgnoreCase);
		}
	}

	/// <summary>
	/// Redirects <see cref="ConfirmationPanel.CloseCurrentPanel"/> to pop the active UIKit confirmation modal.
	/// </summary>
	[HarmonyPatch(typeof(ConfirmationPanel), nameof(ConfirmationPanel.CloseCurrentPanel))]
	private static class ConfirmationClosePatch {
		/// <summary>
		/// Pops the top confirmation modal when it originated from <see cref="ConfirmationPanel"/>.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix() {
			if (ConfirmModal.TopTag != ConfirmationTag) return true;
			ConfirmModal.PopCurrent();
			return false;
		}
	}

	/// <summary>
	/// Redirects the 6-argument <see cref="PromptPanel.ShowPrompt"/> overload to <see cref="ConfirmModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(PromptPanel),
		nameof(PromptPanel.ShowPrompt),
		typeof(string),
		typeof(string),
		typeof(string),
		typeof(UnityAction),
		typeof(bool),
		typeof(bool)
	)]
	private static class PromptPanelShow1Patch {
		/// <summary>
		/// Pushes the prompt request onto <see cref="ConfirmModal"/> and skips the vanilla panel.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string message,
			string confirmButtonText,
			UnityAction confirmButtonAction,
			bool isEscapable,
			bool hideCancelButton
		) {
			if (!ShouldIntercept()) return true;

			PushPrompt(
				title,
				message,
				confirmButtonText,
				confirmButtonAction,
				hideCancelButton ? null : "Cancel",
				null,
				isEscapable
			);
			return false;
		}
	}

	/// <summary>
	/// Redirects the 7-argument <see cref="PromptPanel.ShowPrompt"/> overload to <see cref="ConfirmModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(PromptPanel),
		nameof(PromptPanel.ShowPrompt),
		typeof(string),
		typeof(string),
		typeof(string),
		typeof(UnityAction),
		typeof(string),
		typeof(UnityAction),
		typeof(bool)
	)]
	private static class PromptPanelShow2Patch {
		/// <summary>
		/// Pushes the prompt request onto <see cref="ConfirmModal"/> and skips the vanilla panel.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string message,
			string confirmButtonText,
			UnityAction confirmButtonAction,
			string cancelButtonText,
			UnityAction cancelButtonAction,
			bool isEscapable
		) {
			if (!ShouldIntercept()) return true;

			PushPrompt(
				title,
				message,
				confirmButtonText,
				confirmButtonAction,
				cancelButtonText,
				cancelButtonAction,
				isEscapable
			);
			return false;
		}
	}

	/// <summary>
	/// Redirects <see cref="PromptPanel.AwaitShowPrompt"/> to <see cref="ConfirmModal"/> while
	/// returning a <see cref="UniTask"/> that completes when <see cref="PromptPanel.IsActive"/> clears.
	/// </summary>
	[HarmonyPatch(typeof(PromptPanel), nameof(PromptPanel.AwaitShowPrompt))]
	private static class PromptPanelAwaitPatch {
		/// <summary>
		/// Displays the prompt in UIKit and awaits <see cref="PromptPanel.IsActive"/> becoming <c>false</c>.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			PromptPanel __instance,
			string title,
			string message,
			string confirmButtonText,
			UnityAction confirmButtonAction,
			string cancelButtonText,
			UnityAction cancelButtonAction,
			bool isEscapable,
			ref UniTask __result
		) {
			if (!ShouldIntercept()) return true;

			bool closed = false;
			__instance.IsActive = true;
			PushPrompt(
				title,
				message,
				confirmButtonText,
				confirmButtonAction,
				cancelButtonText,
				cancelButtonAction,
				isEscapable,
				onClosed: () => closed = true
			);
			__result = UniTask.WaitUntil(() => closed || __instance == null);
			return false;
		}
	}

	/// <summary>
	/// Redirects <see cref="PromptPanel.DisablePromptPanel"/> to close the active UIKit prompt modal.
	/// </summary>
	[HarmonyPatch(typeof(PromptPanel), nameof(PromptPanel.DisablePromptPanel))]
	private static class PromptPanelDisablePatch {
		/// <summary>
		/// Dismisses an active UIKit prompt, suppressing re-entrant calls from inside a prompt button's own callback.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(PromptPanel __instance) {
			if (ConfirmModal.IsDispatchingCallback && ConfirmModal.DispatchingTag == PromptTag) {
				if (__instance != null) __instance.IsActive = false;
				return false;
			}
			if (ConfirmModal.TopTag != PromptTag) return true;
			if (__instance != null) __instance.IsActive = false;
			ConfirmModal.PopCurrent();
			return false;
		}
	}
}
