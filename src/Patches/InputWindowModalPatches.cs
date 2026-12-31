// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using Assets.Scripts.UI;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine.Events;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Routes vanilla <see cref="InputWindow"/> text-entry overloads through UIKit's
/// <see cref="TextPromptModal"/> when <see cref="DiegeticsConfig.UseUiKitGameModals"/> is enabled,
/// preserving static <see cref="InputWindow"/> state and callback contracts.
/// </summary>
internal static class InputWindowModalPatches {
	// Access event backing fields via reflection to avoid Krafs.Publicizer CS0229 ambiguity on InputWindow events.
	private static readonly FieldInfo InputOnSubmitField = AccessTools.Field(typeof(InputWindow), "OnSubmit");
	private static readonly FieldInfo InputOnCancelField = AccessTools.Field(typeof(InputWindow), "OnCancel");

	/// <summary>Resets static <see cref="InputWindow"/> state and clears pending submit/cancel callbacks.</summary>
	public static void ResetState() {
		InputWindow.InputState = InputPanelState.None;
		ClearVanillaInputCallbacks();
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
	private static class InputWindowShowDelegatePatch {
		/// <summary>Opens the UIKit single-line input modal and wires <paramref name="onConfirm"/>.</summary>
		[HarmonyPrefix]
		private static bool Prefix(string title, string defaultText, Action<string, string> onConfirm) {
			if (!ModalPatches.ShouldIntercept() || InputWindow.Instance == null) return true;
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
	private static class InputWindowShowBasicPatch {
		/// <summary>Opens the UIKit single-line input modal with the requested limit and content type.</summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string defaultText,
			int characterLimit,
			TMP_InputField.ContentType contentType,
			ref bool __result
		) {
			if (!ModalPatches.ShouldIntercept() || InputWindow.Instance == null) return true;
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
	private static class InputWindowShowMultiLinePatch {
		/// <summary>Opens the UIKit multi-line input modal.</summary>
		[HarmonyPrefix]
		private static bool Prefix(string title, ref bool __result) {
			if (!ModalPatches.ShouldIntercept() || InputWindow.Instance == null) return true;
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
	private static class InputWindowShowThingPatch {
		/// <summary>Opens the UIKit input modal while running the vanilla target lifetime waiter.</summary>
		[HarmonyPrefix]
		private static bool Prefix(
			string title,
			string defaultText,
			Thing target,
			int characterLimit,
			TMP_InputField.ContentType contentType,
			ref bool __result
		) {
			if (!ModalPatches.ShouldIntercept() || InputWindow.Instance == null) return true;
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
	private static class InputWindowShowThingSourcePatch {
		/// <summary>Opens the UIKit input modal (multi-line for signs) while running the vanilla target/source waiter.</summary>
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
			if (!ModalPatches.ShouldIntercept() || InputWindow.Instance == null) return true;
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
	private static class InputWindowShowSetablePatch {
		/// <summary>Opens the UIKit input modal while running the vanilla setable/source waiter.</summary>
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
			if (!ModalPatches.ShouldIntercept() || InputWindow.Instance == null) return true;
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
		/// <summary>Opens the UIKit input modal using <see cref="Assets.Scripts.Localization2.GameString.DisplayString"/> as the title.</summary>
		[HarmonyPrefix]
		private static bool Prefix(
			Assets.Scripts.Localization2.GameString title,
			Action<string, string> onSubmit,
			UnityAction<string> onValueChanged,
			string defaultText,
			int characterLimit,
			TMP_InputField.ContentType contentType
		) {
			if (!ModalPatches.ShouldIntercept() || InputWindow.Instance == null) return true;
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
		/// <summary>Cancels and closes <see cref="TextPromptModal"/> when it is currently open.</summary>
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
		/// <summary>Skips vanilla scroll-history updates while the UIKit input modal is active.</summary>
		[HarmonyPrefix]
		private static bool Prefix() => !TextPromptModal.IsOpen;
	}
}
