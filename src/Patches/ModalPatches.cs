// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using Assets.Scripts.UI;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Stationeers.UiKit;
using TMPro;
using UI;
using UnityEngine.Events;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Routes vanilla <see cref="ConfirmationPanel"/>, <see cref="PromptPanel"/>, and
/// <see cref="InputWindow"/> popups through UIKit modals when <see cref="DiegeticsConfig.UseUiKitGameModals"/>
/// is enabled. Keeps vanilla <see cref="InputWindow"/> input prefabs untouched for UIKit cloning.
/// </summary>
internal static class ModalPatches {
	private const string ConfirmationTag = "ConfirmationPanel";
	private const string PromptTag = "PromptPanel";

	// Access event backing fields via reflection to avoid Krafs.Publicizer CS0229 ambiguity on InputWindow events.
	private static readonly FieldInfo InputOnSubmitField = AccessTools.Field(typeof(InputWindow), "OnSubmit");
	private static readonly FieldInfo InputOnCancelField = AccessTools.Field(typeof(InputWindow), "OnCancel");

	/// <summary>
	/// Resets static <see cref="InputWindow"/> and <see cref="PromptPanel"/> state on world teardown or plugin unload.
	/// </summary>
	public static void ResetState() {
		InputWindow.InputState = InputPanelState.None;
		InputOnSubmitField?.SetValue(null, null);
		InputOnCancelField?.SetValue(null, null);
		if (PromptPanel.Instance != null) {
			PromptPanel.Instance.IsActive = false;
		}
	}

	/// <summary>
	/// Returns <c>true</c> when vanilla modal popups should be routed through UIKit replacements.
	/// </summary>
	private static bool ShouldIntercept() {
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
	private static bool IsDeleteDialog(string title, string btn1, string btn2, string btn3) {
		string deleteLabel = Localization.GetInterface("ButtonDelete");
		return MatchesDelete(btn1, deleteLabel)
			|| MatchesDelete(btn2, deleteLabel)
			|| MatchesDelete(btn3, deleteLabel)
			|| (!string.IsNullOrEmpty(title) && title.IndexOf("Delete", StringComparison.OrdinalIgnoreCase) >= 0);
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="label"/> matches the localised or English Delete button text.
	/// </summary>
	private static bool MatchesDelete(string label, string localizedDelete) {
		if (string.IsNullOrWhiteSpace(label)) return false;
		return (!string.IsNullOrEmpty(localizedDelete) && string.Equals(label, localizedDelete, StringComparison.OrdinalIgnoreCase))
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
		bool isDelete = IsDeleteDialog(title, confirmText, cancelText, null);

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
	/// Bridges a vanilla <see cref="InputWindow"/> call into <see cref="TextPromptModal"/> while
	/// preserving <see cref="InputWindow"/> state, history registration, and <c>OnSubmit</c>/<c>OnCancel</c> contracts.
	/// </summary>
	private static void OpenInputAdapter(
		string title,
		string defaultText,
		bool multiLine,
		int characterLimit,
		TMP_InputField.ContentType contentType,
		Action startVanillaWaiter,
		Action<string, string> directSubmitCallback = null,
		UnityAction<string> onValueChanged = null
	) {
		InitialiseVanillaInputWindowState(defaultText, multiLine, contentType);
		startVanillaWaiter?.Invoke();

		TextPromptModal.Show(
			title: string.IsNullOrWhiteSpace(title) ? "Enter Value" : title,
			initialValue: defaultText,
			onConfirm: submitted => HandleInputConfirm(submitted, contentType, directSubmitCallback),
			placeholder: multiLine ? "Enter text..." : "Enter value...",
			multiLine: multiLine,
			markdown: false,
			characterLimit: characterLimit,
			owner: null,
			contentType: contentType,
			onCancel: HandleInputCancel,
			onValueChanged: onValueChanged != null ? onValueChanged.Invoke : null,
			selectAll: !multiLine
		);
	}

	/// <summary>Populates static <see cref="InputWindow"/> fields before opening the UIKit text prompt.</summary>
	private static void InitialiseVanillaInputWindowState(
		string defaultText,
		bool multiLine,
		TMP_InputField.ContentType contentType
	) {
		string safeDefault = defaultText ?? string.Empty;
		InputWindow.InputState = InputPanelState.Waiting;
		InputWindow.PreviousString = defaultText;
		InputWindow.Register(contentType);
		InputWindow.OutputRequired = !multiLine;
		InputWindow.Output2Required = multiLine;
		InputWindow.InputPanelOutput = safeDefault;
		InputWindow.InputPanelOutput2 = safeDefault;
	}

	/// <summary>Commits submitted text back to <see cref="InputWindow"/> and fires registered submit callbacks.</summary>
	private static void HandleInputConfirm(
		string submitted,
		TMP_InputField.ContentType contentType,
		Action<string, string> directSubmitCallback
	) {
		string safe = submitted ?? string.Empty;
		InputWindow.InputPanelOutput = safe;
		InputWindow.InputPanelOutput2 = safe;
		InputWindow.Register(contentType, safe);
		InputWindow.InputState = InputPanelState.Submitted;

		Action<string, string> onSubmit = InputOnSubmitField?.GetValue(null) as Action<string, string>;
		ClearVanillaInputCallbacks();

		onSubmit?.Invoke(safe, safe);
		directSubmitCallback?.Invoke(safe, safe);
	}

	/// <summary>Clears <see cref="InputWindow"/> outputs and fires any registered cancel callback.</summary>
	private static void HandleInputCancel() {
		InputWindow.InputPanelOutput = string.Empty;
		InputWindow.InputPanelOutput2 = string.Empty;
		InputWindow.InputState = InputPanelState.Cancelled;

		Action onCancel = InputOnCancelField?.GetValue(null) as Action;
		ClearVanillaInputCallbacks();

		onCancel?.Invoke();
		if (InputWindow.InputState == InputPanelState.Cancelled) {
			InputWindow.InputState = InputPanelState.None;
		}
	}

	/// <summary>Clears the static submit and cancel event delegates on <see cref="InputWindow"/>.</summary>
	private static void ClearVanillaInputCallbacks() {
		InputOnSubmitField?.SetValue(null, null);
		InputOnCancelField?.SetValue(null, null);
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

			ButtonStyle button3Style = NormalizeButtonOrder(
				ref button1Text, ref button1OnClick,
				ref button2Text, ref button2OnClick,
				ref button3Text, ref button3OnClick
			);

			bool isDelete = IsDeleteDialog(title, button1Text, button2Text, button3Text);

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
		private static ButtonStyle NormalizeButtonOrder(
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
	/// <summary>Redirects single-button <c>PromptPanel.Show</c> calls to the UIKit confirmation modal.</summary>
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
	/// <summary>Redirects two-button <c>PromptPanel.Show</c> calls to the UIKit confirmation modal.</summary>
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

	/// <summary>
	/// Redirects the delegate-based <see cref="InputWindow.ShowInputPanel"/> overload to <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(InputWindow),
		nameof(InputWindow.ShowInputPanel),
		typeof(string),
		typeof(string),
		typeof(Action<string, string>),
		typeof(int)
	)]
	/// <summary>Redirects delegate-backed <c>InputWindow.ShowInputPanel</c> calls to the UIKit text prompt.</summary>
	private static class InputWindowShowDelegatePatch {
		/// <summary>
		/// Opens the UIKit single-line input modal and wires <paramref name="onConfirm"/>.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(string title, string defaultText, Action<string, string> onConfirm) {
			if (!ShouldIntercept() || InputWindow.Instance == null) return true;
			if (InputWindow.InputState != InputPanelState.None) return false;

			OpenInputAdapter(
				title,
				defaultText,
				multiLine: false,
				characterLimit: 256,
				TMP_InputField.ContentType.Standard,
				() => InputWindow.WaitForInput().Forget(),
				directSubmitCallback: onConfirm
			);
			return false;
		}
	}

	/// <summary>
	/// Redirects the basic single-line <see cref="InputWindow.ShowInputPanel"/> overload to <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(InputWindow),
		nameof(InputWindow.ShowInputPanel),
		typeof(string),
		typeof(string),
		typeof(int),
		typeof(TMP_InputField.ContentType),
		typeof(int)
	)]
	/// <summary>Redirects basic <c>InputWindow.ShowInputPanel</c> calls to the UIKit text prompt.</summary>
	private static class InputWindowShowBasicPatch {
		/// <summary>
		/// Opens the UIKit single-line input modal with the requested limit and content type.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string defaultText,
			int characterLimit,
			TMP_InputField.ContentType contentType,
			ref bool __result
		) {
			if (!ShouldIntercept() || InputWindow.Instance == null) return true;
			if (InputWindow.InputState != InputPanelState.None) {
				__result = false;
				return false;
			}

			OpenInputAdapter(
				title,
				defaultText,
				multiLine: false,
				characterLimit,
				contentType,
				() => InputWindow.WaitForInput().Forget()
			);
			__result = true;
			return false;
		}
	}

	/// <summary>
	/// Redirects the multi-line <see cref="InputWindow.ShowInputPanel(string, int)"/> overload to <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(InputWindow),
		nameof(InputWindow.ShowInputPanel),
		typeof(string),
		typeof(int)
	)]
	/// <summary>Redirects multiline <c>InputWindow.ShowInputPanel</c> calls to the UIKit text prompt.</summary>
	private static class InputWindowShowMultiLinePatch {
		/// <summary>
		/// Opens the UIKit multi-line input modal.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(string title, ref bool __result) {
			if (!ShouldIntercept() || InputWindow.Instance == null) return true;
			if (InputWindow.InputState != InputPanelState.None) {
				__result = false;
				return false;
			}

			OpenInputAdapter(
				title,
				string.Empty,
				multiLine: true,
				characterLimit: 2048,
				TMP_InputField.ContentType.Standard,
				() => InputWindow.WaitForInput().Forget()
			);
			__result = true;
			return false;
		}
	}

	/// <summary>
	/// Redirects the <see cref="Thing"/>-targeted <see cref="InputWindow.ShowInputPanel"/> overload to <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(InputWindow),
		nameof(InputWindow.ShowInputPanel),
		typeof(string),
		typeof(string),
		typeof(Thing),
		typeof(int),
		typeof(TMP_InputField.ContentType),
		typeof(int)
	)]
	/// <summary>Redirects <c>Thing</c>-renaming <c>InputWindow.ShowInputPanel</c> calls to the UIKit text prompt.</summary>
	private static class InputWindowShowThingPatch {
		/// <summary>
		/// Opens the UIKit input modal while running the vanilla target lifetime waiter.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string defaultText,
			Thing target,
			int characterLimit,
			TMP_InputField.ContentType contentType,
			ref bool __result
		) {
			if (!ShouldIntercept() || InputWindow.Instance == null) return true;
			if (InputWindow.InputState != InputPanelState.None) {
				__result = false;
				return false;
			}

			OpenInputAdapter(
				title,
				defaultText,
				multiLine: target is Sign,
				characterLimit,
				contentType,
				() => InputWindow.WaitForInput(target).Forget()
			);
			__result = true;
			return false;
		}
	}

	/// <summary>
	/// Redirects the <see cref="Thing"/> + <see cref="DynamicThing"/> <see cref="InputWindow.ShowInputPanel"/> overload to <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(InputWindow),
		nameof(InputWindow.ShowInputPanel),
		typeof(string),
		typeof(string),
		typeof(Thing),
		typeof(DynamicThing),
		typeof(int),
		typeof(TMP_InputField.ContentType),
		typeof(int)
	)]
	/// <summary>Redirects source-backed <c>Thing</c> <c>InputWindow.ShowInputPanel</c> calls to the UIKit text prompt.</summary>
	private static class InputWindowShowThingSourcePatch {
		/// <summary>
		/// Opens the UIKit input modal (multi-line for signs) while running the vanilla target/source waiter.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string defaultText,
			Thing target,
			DynamicThing source,
			int characterLimit,
			TMP_InputField.ContentType contentType,
			ref bool __result
		) {
			if (!ShouldIntercept() || InputWindow.Instance == null) return true;
			if (InputWindow.InputState != InputPanelState.None) {
				__result = false;
				return false;
			}

			OpenInputAdapter(
				title,
				defaultText,
				multiLine: target is Sign,
				characterLimit,
				contentType,
				() => InputWindow.WaitForInput(target, source).Forget()
			);
			__result = true;
			return false;
		}
	}

	/// <summary>
	/// Redirects the <see cref="ISetable"/> <see cref="InputWindow.ShowInputPanel"/> overload to <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(
		typeof(InputWindow),
		nameof(InputWindow.ShowInputPanel),
		typeof(string),
		typeof(string),
		typeof(ISetable),
		typeof(DynamicThing),
		typeof(int),
		typeof(TMP_InputField.ContentType),
		typeof(int)
	)]
	/// <summary>Redirects <c>ISetable</c> numeric <c>InputWindow.ShowInputPanel</c> calls to the UIKit text prompt.</summary>
	private static class InputWindowShowSetablePatch {
		/// <summary>
		/// Opens the UIKit input modal while running the vanilla setable/source waiter.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string defaultText,
			ISetable target,
			DynamicThing source,
			int characterLimit,
			TMP_InputField.ContentType contentType,
			ref bool __result
		) {
			if (!ShouldIntercept() || InputWindow.Instance == null) return true;
			if (InputWindow.InputState != InputPanelState.None) {
				__result = false;
				return false;
			}

			OpenInputAdapter(
				title,
				defaultText,
				multiLine: false,
				characterLimit,
				contentType,
				() => InputWindow.WaitForInput(target, source).Forget()
			);
			__result = true;
			return false;
		}
	}

	/// <summary>
	/// Redirects <see cref="InputWindow.GetText"/> to <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(typeof(InputWindow), nameof(InputWindow.GetText))]
	private static class InputWindowGetTextPatch {
		/// <summary>
		/// Opens the UIKit input modal using <see cref="Assets.Scripts.Localization2.GameString.DisplayString"/> as the title.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(
			Assets.Scripts.Localization2.GameString title,
			Action<string, string> onSubmit,
			UnityAction<string> onValueChanged,
			string defaultText,
			int characterLimit,
			TMP_InputField.ContentType contentType
		) {
			if (!ShouldIntercept() || InputWindow.Instance == null) return true;
			if (InputWindow.InputState != InputPanelState.None) return false;

			OpenInputAdapter(
				title != null ? title.DisplayString : "Enter Value",
				defaultText,
				multiLine: false,
				characterLimit,
				contentType,
				() => InputWindow.WaitForInput().Forget(),
				directSubmitCallback: onSubmit,
				onValueChanged: onValueChanged
			);
			return false;
		}
	}

	/// <summary>
	/// Redirects <see cref="InputWindow.CancelInput"/> to cancel the active <see cref="TextPromptModal"/>.
	/// </summary>
	[HarmonyPatch(typeof(InputWindow), nameof(InputWindow.CancelInput))]
	private static class InputWindowCancelPatch {
		/// <summary>
		/// Cancels and closes <see cref="TextPromptModal"/> when it is currently open.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix() {
			if (!TextPromptModal.IsOpen) return true;
			TextPromptModal.Cancel();
			return false;
		}
	}

	/// <summary>
	/// Suppresses <see cref="InputWindow.CheckScroll"/> while <see cref="TextPromptModal"/> is open so
	/// mouse-wheel scrolling does not mutate hidden vanilla input fields or history state.
	/// </summary>
	[HarmonyPatch(typeof(InputWindow), nameof(InputWindow.CheckScroll))]
	private static class InputWindowCheckScrollPatch {
		/// <summary>
		/// Skips vanilla scroll-history updates while the UIKit input modal is active.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix() => !TextPromptModal.IsOpen;
	}
}
