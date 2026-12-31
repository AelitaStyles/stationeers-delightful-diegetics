// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.UI;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Handles monochrome inverted selection ink and single-line/multi-line caret scrolling for the
/// Labeller's inline <see cref="TMP_InputField"/>.
/// </summary>
internal static class LabellerSelectionInk {
	private const float HorizontalEdgePad = 10f;
	private const float VerticalEdgePad = 6f;

	private static readonly Color32 LcdInkColor32 = ScreenTheme.LcdInk;
	private static readonly Color32 LcdScreenGreen32 = ScreenTheme.LcdBacklightGreen;

	/// <summary>
	/// Inverts vertex colours of selected glyphs to backlit LCD green over the dark highlight bar,
	/// leaving unselected glyphs in dark LCD ink. Returns <c>true</c> if any vertex colour changed.
	/// </summary>
	public static bool Apply(TMP_InputField inputField, TMP_TextInfo textInfo) {
		if (inputField == null || textInfo == null || textInfo.characterCount <= 0) {
			return false;
		}

		bool hasSelection = TryGetSelectionRange(inputField, out int selStart, out int selEnd);
		bool dirty = false;
		int count = Mathf.Min(textInfo.characterCount, textInfo.characterInfo.Length);

		for (int i = 0; i < count; i++) {
			TMP_CharacterInfo ci = textInfo.characterInfo[i];
			Color32 target = (hasSelection && ci.index >= selStart && ci.index < selEnd)
				? LcdScreenGreen32
				: LcdInkColor32;
			if (TryApplyCharColor(textInfo, ci, target)) {
				dirty = true;
			}
		}

		return dirty;
	}

	/// <summary>
	/// Keeps the active caret visible inside <see cref="TMP_InputField.textViewport"/>,
	/// scrolling horizontally in single-line mode and vertically in multi-line mode.
	/// </summary>
	public static void EnsureCaretVisibleInViewport(TMP_InputField inputField, bool allowMultiLine) {
		if (inputField == null || inputField.textViewport == null || inputField.textComponent == null) {
			return;
		}

		RectTransform viewport = inputField.textViewport;
		RectTransform textRt = inputField.textComponent.rectTransform;
		TMP_TextInfo textInfo = inputField.textComponent.textInfo;
		if (textInfo == null || viewport.rect.width <= 1f || viewport.rect.height <= 1f) {
			return;
		}

		Vector2 currentOffset = textRt.anchoredPosition;
		Vector2 targetOffset = allowMultiLine
			? ComputeVerticalScrollOffset(inputField, viewport, textRt, textInfo, currentOffset.y)
			: ComputeHorizontalScrollOffset(inputField, viewport, textRt, textInfo, currentOffset.x);

		ApplyViewportOffset(viewport, textRt, targetOffset);
	}

	/// <summary>Extracts the ordered selection range when <paramref name="inputField"/> is focused.</summary>
	private static bool TryGetSelectionRange(TMP_InputField inputField, out int selStart, out int selEnd) {
		if (!inputField.isFocused) {
			selStart = 0;
			selEnd = 0;
			return false;
		}
		int a = inputField.selectionStringAnchorPosition;
		int b = inputField.selectionStringFocusPosition;
		selStart = Mathf.Min(a, b);
		selEnd = Mathf.Max(a, b);
		return selEnd > selStart;
	}

	/// <summary>Applies <paramref name="target"/> colour to a single visible character quad if changed.</summary>
	private static bool TryApplyCharColor(TMP_TextInfo textInfo, TMP_CharacterInfo ci, Color32 target) {
		if (!ci.isVisible) {
			return false;
		}
		int matIdx = ci.materialReferenceIndex;
		if (matIdx < 0 || matIdx >= textInfo.meshInfo.Length) {
			return false;
		}
		Color32[] colors = textInfo.meshInfo[matIdx].colors32;
		int v = ci.vertexIndex;
		if (colors == null || v < 0 || v + 3 >= colors.Length || AreQuadColorsEqual(colors, v, target)) {
			return false;
		}

		colors[v] = target;
		colors[v + 1] = target;
		colors[v + 2] = target;
		colors[v + 3] = target;
		return true;
	}

	/// <summary>Returns <c>true</c> when all 4 quad vertices already match <paramref name="target"/>.</summary>
	private static bool AreQuadColorsEqual(Color32[] colors, int v, Color32 target) =>
		ColorsEqual(colors[v], target)
		&& ColorsEqual(colors[v + 1], target)
		&& ColorsEqual(colors[v + 2], target)
		&& ColorsEqual(colors[v + 3], target);

	/// <summary>Compares two <see cref="Color32"/> values component-wise without boxing.</summary>
	private static bool ColorsEqual(Color32 a, Color32 b) =>
		a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

	/// <summary>Computes the horizontal scroll offset keeping the single-line caret inside the padded viewport.</summary>
	private static Vector2 ComputeHorizontalScrollOffset(
		TMP_InputField inputField,
		RectTransform viewport,
		RectTransform textRt,
		TMP_TextInfo textInfo,
		float currentOffsetX
	) {
		float viewWidth = viewport.rect.width;
		float contentWidth = inputField.textComponent.preferredWidth + 8f;
		if (contentWidth <= viewWidth - HorizontalEdgePad) {
			return Vector2.zero;
		}

		float caretLocalX = ComputeCaretLocalX(textInfo, inputField.selectionFocusPosition);
		float caretInViewX = viewport.InverseTransformPoint(textRt.TransformPoint(new Vector3(caretLocalX, 0f, 0f))).x;
		float minVisibleX = viewport.rect.xMin + HorizontalEdgePad;
		float maxVisibleX = viewport.rect.xMax - HorizontalEdgePad;

		float targetOffsetX = currentOffsetX;
		if (caretInViewX > maxVisibleX) {
			targetOffsetX -= caretInViewX - maxVisibleX;
		} else if (caretInViewX < minVisibleX) {
			targetOffsetX += minVisibleX - caretInViewX;
		}

		float minOffsetX = -(contentWidth - viewWidth + HorizontalEdgePad);
		return new Vector2(Mathf.Clamp(targetOffsetX, minOffsetX, 0f), 0f);
	}

	/// <summary>Computes the vertical scroll offset keeping the multi-line caret line inside the padded viewport.</summary>
	private static Vector2 ComputeVerticalScrollOffset(
		TMP_InputField inputField,
		RectTransform viewport,
		RectTransform textRt,
		TMP_TextInfo textInfo,
		float currentOffsetY
	) {
		float viewHeight = viewport.rect.height;
		float contentHeight = inputField.textComponent.preferredHeight + 12f;
		if (contentHeight <= viewHeight || textInfo.characterCount <= 0 || textInfo.lineCount <= 0) {
			return Vector2.zero;
		}

		int charIdx = Mathf.Clamp(inputField.selectionFocusPosition, 0, textInfo.characterCount - 1);
		int lineIdx = Mathf.Clamp(textInfo.characterInfo[charIdx].lineNumber, 0, textInfo.lineCount - 1);
		TMP_LineInfo line = textInfo.lineInfo[lineIdx];

		float topInView = viewport.InverseTransformPoint(textRt.TransformPoint(new Vector3(0f, line.ascender, 0f))).y;
		float bottomInView = viewport.InverseTransformPoint(textRt.TransformPoint(new Vector3(0f, line.descender, 0f))).y;
		float maxVisibleY = viewport.rect.yMax - VerticalEdgePad;
		float minVisibleY = viewport.rect.yMin + VerticalEdgePad;

		float targetOffsetY = currentOffsetY;
		if (topInView > maxVisibleY) {
			targetOffsetY -= topInView - maxVisibleY;
		} else if (bottomInView < minVisibleY) {
			targetOffsetY += minVisibleY - bottomInView;
		}

		float maxOffsetY = Mathf.Max(0f, contentHeight - viewHeight);
		return new Vector2(0f, Mathf.Clamp(targetOffsetY, 0f, maxOffsetY));
	}

	/// <summary>Returns the local X coordinate of <paramref name="caretPosition"/> inside <paramref name="textInfo"/>.</summary>
	private static float ComputeCaretLocalX(TMP_TextInfo textInfo, int caretPosition) {
		int charCount = textInfo.characterCount;
		if (charCount <= 0) {
			return 0f;
		}
		int clamped = Mathf.Clamp(caretPosition, 0, charCount);
		if (clamped < charCount) {
			TMP_CharacterInfo ci = textInfo.characterInfo[clamped];
			if (ci.character != '\u200B' || clamped == 0) {
				return ci.origin;
			}
			return textInfo.characterInfo[clamped - 1].xAdvance;
		}
		return textInfo.characterInfo[charCount - 1].xAdvance;
	}

	/// <summary>Applies <paramref name="targetOffset"/> to the text component and keeps the selection caret synchronised.</summary>
	private static void ApplyViewportOffset(RectTransform viewport, RectTransform textRt, Vector2 targetOffset) {
		if ((textRt.anchoredPosition - targetOffset).sqrMagnitude > 0.0625f) {
			textRt.anchoredPosition = targetOffset;
		}

		TMP_SelectionCaret caret = viewport.GetComponentInChildren<TMP_SelectionCaret>(true);
		if (caret != null) {
			RectTransform caretRt = caret.rectTransform;
			if ((caretRt.anchoredPosition - textRt.anchoredPosition).sqrMagnitude > 0.0025f) {
				caretRt.anchoredPosition = textRt.anchoredPosition;
			}
		}
	}
}

/// <summary>Builds, styles, and configures monochrome LCD <see cref="TMP_InputField"/> instances.</summary>
internal static class LabellerInputFactory {
	/// <summary>Clones and styles a clean <see cref="TMP_InputField"/> for monochrome LCD ink.</summary>
	public static TMP_InputField Create(
		Transform surfaceRoot,
		TMP_InputField.OnValidateInput validator,
		Action<TMP_TextInfo> onPreRenderText
	) {
		if (surfaceRoot == null || InputWindow.Instance == null) {
			return null;
		}

		TMP_InputField input = InputFieldBuilder.Create(
			surfaceRoot, placeholder: string.Empty, characterLimit: 128, height: 96f, multiLine: false
		);
		StyleVisuals(input, validator, onPreRenderText);
		input.gameObject.SetActive(false);
		return input;
	}

	/// <summary>Configures line type, length cap, and typography for the active edit mode.</summary>
	public static void ConfigureForMode(TMP_InputField input, int maxLength, bool allowMultiLine) {
		input.characterLimit = maxLength;
		input.lineType = allowMultiLine
			? TMP_InputField.LineType.MultiLineNewline
			: TMP_InputField.LineType.SingleLine;

		float fontSize = allowMultiLine ? 20f : 32f;
		input.pointSize = fontSize;
		if (input.textComponent != null) {
			input.textComponent.fontSize = fontSize;
			input.textComponent.enableWordWrapping = allowMultiLine;
			input.textComponent.overflowMode = TextOverflowModes.Overflow;
			input.textComponent.alignment = allowMultiLine
				? TextAlignmentOptions.TopLeft
				: TextAlignmentOptions.MidlineLeft;
			ResetTextScrollOffset(input);
		}
	}

	/// <summary>Activates <paramref name="input"/> and places the caret at the end of the text buffer.</summary>
	public static void FocusAtEnd(TMP_InputField input, int length) {
		if (EventSystem.current != null) {
			EventSystem.current.SetSelectedGameObject(input.gameObject);
		}
		input.ActivateInputField();
		input.MoveTextEnd(shift: false);
		input.stringPosition = length;
		input.selectionStringAnchorPosition = length;
		input.selectionStringFocusPosition = length;
		input.ForceLabelUpdate();
	}

	/// <summary>Applies monochrome LCD ink, viewport mask, and transparent hit-target styling.</summary>
	private static void StyleVisuals(
		TMP_InputField input,
		TMP_InputField.OnValidateInput validator,
		Action<TMP_TextInfo> onPreRenderText
	) {
		if (input.targetGraphic is Image bg) {
			bg.sprite = null;
			bg.color = Color.clear;
			bg.raycastTarget = true;
		}
		if (input.TryGetComponent(out LayoutElement le)) {
			ScreenLayoutBuilder.SetFlexibleLayout(le);
		}
		if (input.textViewport != null) {
			UiPrimitives.StretchFull(input.textViewport, paddingX: 0f, paddingY: 0f);
			ComponentLookup.GetOrAdd<RectMask2D>(input.textViewport);
		}

		input.onFocusSelectAll = false;
		input.restoreOriginalTextOnEscape = false;
		input.resetOnDeActivation = false;
		input.richText = false;
		input.customCaretColor = true;
		input.caretColor = ScreenTheme.LcdInk;
		input.caretWidth = 4;
		input.caretBlinkRate = 0.85f;
		input.selectionColor = ScreenTheme.LcdInk;
		input.onValidateInput = validator;

		if (input.textComponent != null) {
			input.textComponent.OnPreRenderText += onPreRenderText;
			input.textComponent.color = ScreenTheme.LcdInk;
			input.textComponent.fontStyle = FontStyles.Bold;
			input.textComponent.enableAutoSizing = false;
			input.textComponent.parseCtrlCharacters = false;
			input.textComponent.richText = false;
			input.textComponent.margin = new Vector4(4f, 6f, 4f, 6f);
		}
		if (input.placeholder != null) {
			input.placeholder.gameObject.SetActive(false);
		}
	}

	/// <summary>Resets horizontal and vertical text and caret scroll offsets to zero when starting a new edit session.</summary>
	private static void ResetTextScrollOffset(TMP_InputField input) {
		if (input == null || input.textComponent == null) {
			return;
		}
		ResetRectPosition(input.textComponent.rectTransform);
		if (input.textViewport != null) {
			TMP_SelectionCaret caret = input.textViewport.GetComponentInChildren<TMP_SelectionCaret>(true);
			if (caret != null) {
				ResetRectPosition(caret.rectTransform);
			}
		}
	}

	/// <summary>Zeros the anchored position of <paramref name="rt"/> when non-zero.</summary>
	private static void ResetRectPosition(RectTransform rt) {
		if (rt.anchoredPosition.sqrMagnitude > 0.0001f) {
			rt.anchoredPosition = Vector2.zero;
		}
	}
}

/// <summary>
/// Manages the monochrome LCD <see cref="TMP_InputField"/> lifecycle, caret ordering,
/// and focus retention while editing on a handheld Labeller.
/// </summary>
internal sealed class LabellerLcdInput {
	private TMP_InputField _inputField;
	private bool _caretMovedBehindText;
	private string _lastScrollText;
	private int _lastScrollFocusPos = -1;

	/// <summary>Current text buffer in the LCD input field, or empty when uninitialised.</summary>
	public string Text => _inputField != null ? _inputField.text : string.Empty;

	/// <summary>Opens the input field with <paramref name="initialText"/> and focuses the caret at the end.</summary>
	public void Open(
		Transform surfaceRoot,
		Func<string, int, char, char> validator,
		string initialText,
		int maxLength,
		bool allowMultiLine
	) {
		if (_inputField == null) {
			TMP_InputField.OnValidateInput tmpValidator = validator != null
				? (text, charIndex, addedChar) => validator(text, charIndex, addedChar)
				: null;
			_inputField = LabellerInputFactory.Create(surfaceRoot, tmpValidator, OnTextPreRender);
			if (_inputField != null) {
				UiAssets.ApplyCleanFont(_inputField.textComponent);
			}
			_caretMovedBehindText = false;
		}
		if (_inputField == null) {
			return;
		}

		LabellerInputFactory.ConfigureForMode(_inputField, maxLength, allowMultiLine);
		_inputField.gameObject.SetActive(true);
		_inputField.text = initialText;
		LabellerInputFactory.FocusAtEnd(_inputField, initialText.Length);
		EnsureCaretBehindText();
		_lastScrollText = null;
		_lastScrollFocusPos = -1;
		SyncViewportScroll(allowMultiLine);
	}

	/// <summary>
	/// Forces a TMP mesh update when the text or cursor changed and scrolls the LCD viewport
	/// so the active caret stays visible (called from <c>LateUpdate</c> after <see cref="TMP_InputField"/>).
	/// </summary>
	public void SyncViewportScroll(bool allowMultiLine) {
		if (_inputField == null || !_inputField.gameObject.activeInHierarchy || _inputField.textComponent == null) {
			return;
		}

		string currentText = _inputField.text;
		int focusPos = _inputField.selectionFocusPosition;
		bool changed = !string.Equals(currentText, _lastScrollText, StringComparison.Ordinal)
			|| focusPos != _lastScrollFocusPos
			|| _inputField.textComponent.havePropertiesChanged;

		if (changed) {
			_lastScrollText = currentText;
			_lastScrollFocusPos = focusPos;
			_inputField.textComponent.ForceMeshUpdate(ignoreActiveState: false, forceTextReparsing: false);
		}

		LabellerSelectionInk.EnsureCaretVisibleInViewport(_inputField, allowMultiLine);
	}

	/// <summary>Deactivates, clears, and hides the input field when leaving edit mode.</summary>
	public void Deactivate() {
		if (_inputField == null) {
			return;
		}
		_inputField.DeactivateInputField();
		_inputField.SetTextWithoutNotify(string.Empty);
		_inputField.gameObject.SetActive(false);
	}

	/// <summary>Hides the input field when the LCD is displaying idle content.</summary>
	public void Hide() {
		if (_inputField != null) {
			_inputField.gameObject.SetActive(false);
		}
	}

	/// <summary>Places <see cref="TMP_SelectionCaret"/> behind text so dark selection sits behind green glyphs.</summary>
	public void EnsureCaretBehindText() {
		if (_caretMovedBehindText || _inputField == null || _inputField.textViewport == null) {
			return;
		}
		TMP_SelectionCaret caret = _inputField.textViewport.GetComponentInChildren<TMP_SelectionCaret>(true);
		if (caret != null) {
			caret.transform.SetAsFirstSibling();
			_caretMovedBehindText = true;
		}
	}

	/// <summary>Restores input field focus if the player clicks empty space while the edit modal is active.</summary>
	public void EnsureFocused(bool isTopModalActive) {
		if (!CanRestoreFocus(isTopModalActive)) {
			return;
		}
		if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null) {
			EventSystem.current.SetSelectedGameObject(_inputField.gameObject);
			_inputField.ActivateInputField();
		}
	}

	/// <summary>Refreshes caret ordering, viewport scroll, and inverted selection ink before canvas rendering.</summary>
	public void OnWillRenderCanvases(bool allowMultiLine) {
		if (_inputField == null || !_inputField.gameObject.activeInHierarchy || _inputField.textComponent == null) {
			return;
		}

		EnsureCaretBehindText();
		LabellerSelectionInk.EnsureCaretVisibleInViewport(_inputField, allowMultiLine);

		TMP_Text textComp = _inputField.textComponent;
		if (LabellerSelectionInk.Apply(_inputField, textComp.textInfo)) {
			textComp.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
		}
	}

	/// <summary>Unsubscribes TMP pre-render callbacks on controller destruction.</summary>
	public void Cleanup() {
		if (_inputField != null && _inputField.textComponent != null) {
			_inputField.textComponent.OnPreRenderText -= OnTextPreRender;
		}
	}

	/// <summary>Re-applies glyph colours after TMP regenerates the mesh.</summary>
	private void OnTextPreRender(TMP_TextInfo textInfo) {
		LabellerSelectionInk.Apply(_inputField, textInfo);
	}

	/// <summary>Returns <c>true</c> when the input field is active, unfocused, and eligible for focus recovery.</summary>
	private bool CanRestoreFocus(bool isTopModalActive) =>
		_inputField != null
		&& _inputField.gameObject.activeInHierarchy
		&& !_inputField.isFocused
		&& !Input.GetMouseButton(0)
		&& isTopModalActive
		&& !ConsoleWindow.IsOpen
		&& !Stationpedia.IsOpen;
}
