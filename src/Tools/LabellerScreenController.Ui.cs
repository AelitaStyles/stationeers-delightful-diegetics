// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Compat;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DelightfulDiegetics.Tools;

/// <summary>Monochrome LCD canvas layout and text rendering partial for <see cref="LabellerScreenController"/>.</summary>
internal sealed partial class LabellerScreenController {
	// Monochrome LCD ink rendered directly onto ItemLabeller's rounded ColorGreen screen submesh.
	private static readonly Color LcdInkColor = ScreenTheme.LcdInk;
	private static readonly Color32 LcdInkColor32 = new(16, 28, 13, 255);
	private static readonly Color32 LcdScreenGreen32 = new(49, 255, 4, 255);
	private static readonly Color LcdInkMuted = ScreenTheme.LcdInkMuted;

	// Exact local geometry of ItemLabeller Mesh SubMesh 2 (ColorGreen):
	// centre = (0.01583, 0.16075, 0), outward normal = (0.940, 0.341, 0) (~19.93 deg upward tilt),
	// full submesh = 0.130m wide (Z) x 0.058m tall; inset to clear the 1.6cm rounded corners.
	private static readonly Vector3 LcdLocalPos = new(0.0164f, 0.1610f, 0f);
	private static readonly Vector3 LcdForward = new(-0.940f, -0.341f, 0f);
	private static readonly Vector3 LcdUp = new(-0.341f, 0.940f, 0f);
	private static readonly Vector2 LcdSizeMetres = new(0.118f, 0.048f);

	/// <summary>Mounts the WorldSpace monochrome LCD canvas flush with the Labeller's green screen face.</summary>
	private void BuildLcdCanvas() {
		Transform parentTf = ResolveBodyTransform();

		GameObject canvasGo = new("DD_LabellerLcd");
		canvasGo.transform.SetParent(parentTf, worldPositionStays: false);
		canvasGo.transform.localPosition = LcdLocalPos;
		canvasGo.transform.localRotation = Quaternion.LookRotation(LcdForward, LcdUp);

		const float refWidth = 320f;
		float refHeight = Mathf.Round(refWidth * (LcdSizeMetres.y / LcdSizeMetres.x));
		float worldScale = LcdSizeMetres.x / refWidth;
		canvasGo.transform.localScale = new Vector3(worldScale, worldScale, worldScale);

		_canvas = canvasGo.AddComponent<Canvas>();
		_canvas.renderMode = RenderMode.WorldSpace;
		_canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;

		_raycaster = canvasGo.AddComponent<GraphicRaycaster>();
		_raycaster.enabled = false;

		CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
		scaler.dynamicPixelsPerUnit = 10f;

		RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();
		canvasRect.sizeDelta = new Vector2(refWidth, refHeight);
		_screenTransform = canvasGo.transform;

		_surfaceRoot = MonochromeLcdBuilder.CreateSurface(
			canvasGo.transform, "LcdSurface", spacing: 2f, padding: new RectOffset(10, 10, 8, 8)).transform;

		BuildStatusHeaderBar(_surfaceRoot);
		BuildIdleBody(_surfaceRoot);
	}

	/// <summary>Builds the top monochrome header bar with mode/prefab label and 4-segment battery glyph.</summary>
	private void BuildStatusHeaderBar(Transform parent) {
		GameObject barGo = UiPrimitives.CreateChild(
			parent, "StatusHeader", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureHorizontalLayout(
			barGo.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(barGo.GetComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		_headerLabel = MonochromeLcdBuilder.CreateLabel(barGo.transform, string.Empty, 17f, muted: true);
		LayoutElement headerLe = _headerLabel.gameObject.AddComponent<LayoutElement>();
		headerLe.flexibleWidth = 1f;
		headerLe.preferredHeight = 26f;

		_batteryLabel = MonochromeLcdBuilder.CreateLabel(
			barGo.transform, "100%", 18f, alignment: TextAlignmentOptions.MidlineRight);
		LayoutElement batTextLe = _batteryLabel.gameObject.AddComponent<LayoutElement>();
		batTextLe.preferredHeight = 26f;

		(_, _batterySegments) = MonochromeLcdBuilder.CreateSegmentedBattery(barGo.transform);
	}

	/// <summary>Builds the idle LCD body showing the currently aimed target or external Signage link.</summary>
	private void BuildIdleBody(Transform parent) {
		_idleBodyRoot = UiPrimitives.CreateChild(
			parent, "IdleBody", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		VerticalLayoutGroup vlg = _idleBodyRoot.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(
			vlg,
			spacing: 2f,
			padding: new RectOffset(0, 0, 0, 0),
			alignment: TextAnchor.MiddleLeft
		);
		LayoutElement bodyLe = _idleBodyRoot.GetComponent<LayoutElement>();
		bodyLe.flexibleWidth = 1f;
		bodyLe.flexibleHeight = 1f;

		_idlePrimaryLabel = MonochromeLcdBuilder.CreateLabel(
			_idleBodyRoot.transform, "NO TARGET", 32f, autoSize: true, minFontSize: 20f);
		LayoutElement priLe = _idlePrimaryLabel.gameObject.AddComponent<LayoutElement>();
		priLe.flexibleWidth = 1f;

		_idleSecondaryLabel = MonochromeLcdBuilder.CreateLabel(
			_idleBodyRoot.transform, string.Empty, 17f, muted: true);
		LayoutElement secLe = _idleSecondaryLabel.gameObject.AddComponent<LayoutElement>();
		secLe.flexibleWidth = 1f;
		_idleSecondaryLabel.gameObject.SetActive(false);
	}

	/// <summary>Lazily clones a clean <see cref="TMP_InputField"/> styled for monochrome LCD ink.</summary>
	private TMP_InputField EnsureInputField() {
		if (_inputField != null) {
			return _inputField;
		}
		if (_surfaceRoot == null || InputWindow.Instance == null) {
			return null;
		}

		_inputField = InputFieldBuilder.Create(
			_surfaceRoot,
			placeholder: string.Empty,
			characterLimit: 128,
			height: 96f,
			multiLine: false
		);
		_caretMovedBehindText = false;

		// Keep CleanInputBg transparent over the vanilla green LCD while preserving full-area raycast hit testing.
		if (_inputField.targetGraphic is Image bg) {
			bg.sprite = null;
			bg.color = Color.clear;
			bg.raycastTarget = true;
		}

		if (_inputField.TryGetComponent(out LayoutElement le)) {
			ScreenLayoutBuilder.SetFlexibleLayout(le);
		}

		if (_inputField.textViewport != null) {
			UiPrimitives.StretchFull(_inputField.textViewport, paddingX: 0f, paddingY: 0f);
			if (_inputField.textViewport.GetComponent<RectMask2D>() == null) {
				_inputField.textViewport.gameObject.AddComponent<RectMask2D>();
			}
		}

		_inputField.onFocusSelectAll = false;
		_inputField.restoreOriginalTextOnEscape = false;
		_inputField.resetOnDeActivation = false;
		_inputField.richText = false;
		_inputField.customCaretColor = true;
		_inputField.caretColor = LcdInkColor;
		_inputField.caretWidth = 4;
		_inputField.caretBlinkRate = 0.85f;
		_inputField.selectionColor = LcdInkColor;
		_inputField.onValidateInput = ValidateInputChar;

		if (_inputField.textComponent != null) {
			_inputField.textComponent.OnPreRenderText += OnTextPreRender;
			_inputField.textComponent.color = LcdInkColor;
			_inputField.textComponent.fontStyle = FontStyles.Bold;
			_inputField.textComponent.enableAutoSizing = false;
			_inputField.textComponent.parseCtrlCharacters = false;
			_inputField.textComponent.richText = false;
			_inputField.textComponent.margin = new Vector4(4f, 6f, 4f, 6f);
		}

		if (_inputField.placeholder != null) {
			_inputField.placeholder.gameObject.SetActive(false);
		}

		_inputField.gameObject.SetActive(false);
		return _inputField;
	}

	/// <summary>
	/// Places <see cref="TMP_SelectionCaret"/> behind <see cref="TMP_InputField.textComponent"/> so the
	/// solid dark-ink selection block sits behind the inverted LCD-green glyphs.
	/// </summary>
	private void EnsureCaretBehindText() {
		if (_caretMovedBehindText || _inputField == null || _inputField.textViewport == null) {
			return;
		}
		TMP_SelectionCaret caret = _inputField.textViewport.GetComponentInChildren<TMP_SelectionCaret>(true);
		if (caret != null) {
			caret.transform.SetAsFirstSibling();
			_caretMovedBehindText = true;
		}
	}

	/// <summary>
	/// Re-applies glyph colours after TextMeshPro regenerates the mesh, so selection ink cannot flicker
	/// back to the default colour for a frame.
	/// </summary>
	private void OnTextPreRender(TMP_TextInfo textInfo) {
		ApplySelectionInk(textInfo);
	}

	/// <summary>Catches selection changes that do not regenerate the text mesh.</summary>
	private void OnWillRenderCanvases() {
		if (_editMode == EditMode.None
			|| _inputField == null
			|| !_inputField.gameObject.activeInHierarchy
			|| _inputField.textComponent == null) {
			return;
		}

		EnsureCaretBehindText();
		EnsureCaretVisibleInViewport();

		TMP_Text textComp = _inputField.textComponent;
		if (ApplySelectionInk(textComp.textInfo)) {
			textComp.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
		}
	}

	/// <summary>
	/// Inverts the vertex colours of selected glyphs to the LCD's backlit green (<see cref="LcdScreenGreen32"/>)
	/// over the solid <see cref="LcdInkColor"/> highlight bar, leaving unselected glyphs in dark LCD ink.
	/// Returns <c>true</c> if any colour changed.
	/// </summary>
	private bool ApplySelectionInk(TMP_TextInfo textInfo) {
		if (_inputField == null || textInfo == null || textInfo.characterCount <= 0) {
			return false;
		}

		int selStart = 0;
		int selEnd = 0;
		if (_inputField.isFocused) {
			int a = _inputField.selectionStringAnchorPosition;
			int b = _inputField.selectionStringFocusPosition;
			selStart = Mathf.Min(a, b);
			selEnd = Mathf.Max(a, b);
		}
		bool hasSelection = selEnd > selStart;

		bool dirty = false;
		int count = Mathf.Min(textInfo.characterCount, textInfo.characterInfo.Length);
		for (int i = 0; i < count; i++) {
			TMP_CharacterInfo ci = textInfo.characterInfo[i];
			if (!ci.isVisible) {
				continue;
			}

			int matIdx = ci.materialReferenceIndex;
			if (matIdx < 0 || matIdx >= textInfo.meshInfo.Length) {
				continue;
			}
			Color32[] colors = textInfo.meshInfo[matIdx].colors32;
			int v = ci.vertexIndex;
			if (colors == null || v < 0 || v + 3 >= colors.Length) {
				continue;
			}

			Color32 target = (hasSelection && ci.index >= selStart && ci.index < selEnd)
				? LcdScreenGreen32
				: LcdInkColor32;

			if (!ColorsEqual(colors[v], target)
				|| !ColorsEqual(colors[v + 1], target)
				|| !ColorsEqual(colors[v + 2], target)
				|| !ColorsEqual(colors[v + 3], target)) {
				colors[v] = target;
				colors[v + 1] = target;
				colors[v + 2] = target;
				colors[v + 3] = target;
				dirty = true;
			}
		}

		return dirty;
	}

	/// <summary>Compares two <see cref="Color32"/> values component-wise without boxing.</summary>
	private static bool ColorsEqual(Color32 a, Color32 b) {
		return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
	}

	/// <summary>Configures line type, length cap, and typography on <paramref name="input"/> for the active edit mode.</summary>
	private void ConfigureInputFieldForMode(TMP_InputField input) {
		input.characterLimit = _maxLength;
		input.lineType = _allowMultiLine
			? TMP_InputField.LineType.MultiLineNewline
			: TMP_InputField.LineType.SingleLine;

		float fontSize = _allowMultiLine ? 20f : 32f;
		input.pointSize = fontSize;
		if (input.textComponent != null) {
			input.textComponent.fontSize = fontSize;
			input.textComponent.enableWordWrapping = _allowMultiLine;
			input.textComponent.overflowMode = TextOverflowModes.Overflow;
			input.textComponent.alignment = _allowMultiLine
				? TextAlignmentOptions.TopLeft
				: TextAlignmentOptions.MidlineLeft;
			ResetTextScrollOffset(input);
		}
	}

	/// <summary>Resets horizontal text and caret scroll offsets to zero when starting a new edit session.</summary>
	private static void ResetTextScrollOffset(TMP_InputField input) {
		if (input == null || input.textComponent == null) return;
		RectTransform textRt = input.textComponent.rectTransform;
		Vector2 pos = textRt.anchoredPosition;
		if (Mathf.Abs(pos.x) > 0.01f) {
			pos.x = 0f;
			textRt.anchoredPosition = pos;
		}
		if (input.textViewport != null) {
			TMP_SelectionCaret caret = input.textViewport.GetComponentInChildren<TMP_SelectionCaret>(true);
			if (caret != null) {
				RectTransform caretRt = caret.rectTransform;
				Vector2 cpos = caretRt.anchoredPosition;
				if (Mathf.Abs(cpos.x) > 0.01f) {
					cpos.x = 0f;
					caretRt.anchoredPosition = cpos;
				}
			}
		}
	}

	/// <summary>
	/// Keeps the active caret horizontally visible inside <see cref="TMP_InputField.textViewport"/>
	/// when editing single-line strings longer than the Labeller's narrow LCD.
	/// </summary>
	private void EnsureCaretVisibleInViewport() {
		if (_allowMultiLine || _inputField == null || _inputField.textViewport == null || _inputField.textComponent == null) {
			return;
		}

		RectTransform viewport = _inputField.textViewport;
		RectTransform textRt = _inputField.textComponent.rectTransform;
		TMP_TextInfo textInfo = _inputField.textComponent.textInfo;
		if (textInfo == null) return;

		float viewWidth = viewport.rect.width;
		if (viewWidth <= 1f) return;

		const float edgePad = 10f;
		float contentWidth = _inputField.textComponent.preferredWidth + 8f;
		float currentOffsetX = textRt.anchoredPosition.x;
		float targetOffsetX = currentOffsetX;

		if (contentWidth <= viewWidth - edgePad) {
			targetOffsetX = 0f;
		} else {
			int charCount = textInfo.characterCount;
			int caretPos = Mathf.Clamp(_inputField.caretPosition, 0, charCount);
			float caretLocalX = 0f;
			if (charCount > 0) {
				if (caretPos < charCount) {
					caretLocalX = textInfo.characterInfo[caretPos].origin;
				} else {
					TMP_CharacterInfo last = textInfo.characterInfo[charCount - 1];
					caretLocalX = last.xAdvance;
				}
			}

			// textRt shares viewport bounds; shift anchoredPosition.x so caretLocalX + offsetX stays within [xMin + pad, xMax - pad].
			float minVisibleX = viewport.rect.xMin + edgePad;
			float maxVisibleX = viewport.rect.xMax - edgePad;
			float caretInViewX = caretLocalX + currentOffsetX;

			if (caretInViewX > maxVisibleX) {
				targetOffsetX -= caretInViewX - maxVisibleX;
			} else if (caretInViewX < minVisibleX) {
				targetOffsetX += minVisibleX - caretInViewX;
			}

			float minOffsetX = -(contentWidth - viewWidth + edgePad);
			targetOffsetX = Mathf.Clamp(targetOffsetX, minOffsetX, 0f);
		}

		if (Mathf.Abs(targetOffsetX - currentOffsetX) > 0.25f) {
			Vector2 pos = textRt.anchoredPosition;
			pos.x = targetOffsetX;
			textRt.anchoredPosition = pos;

			TMP_SelectionCaret caret = viewport.GetComponentInChildren<TMP_SelectionCaret>(true);
			if (caret != null) {
				RectTransform caretRt = caret.rectTransform;
				Vector2 cpos = caretRt.anchoredPosition;
				cpos.x = targetOffsetX;
				caretRt.anchoredPosition = cpos;
			}
		}
	}

	/// <summary>Filters newlines and non-numeric characters according to the active edit mode.</summary>
	private char ValidateInputChar(string text, int charIndex, char addedChar) {
		if (addedChar == '\n' || addedChar == '\r') {
			bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
			return _allowMultiLine && shift ? '\n' : '\0';
		}
		if (_editMode == EditMode.SetValue) {
			return CartridgeFormatting.IsValidNumericChar(addedChar, text, charIndex) ? addedChar : '\0';
		}
		return addedChar;
	}

	/// <summary>Activates <paramref name="input"/> and places the caret at the end of the text buffer.</summary>
	private static void FocusInputAtEnd(TMP_InputField input, int length) {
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

	/// <summary>Restores input field focus if the player clicks empty space while the edit modal is active.</summary>
	private void EnsureInputFieldFocused() {
		if (_inputField == null || !_inputField.gameObject.activeInHierarchy) {
			return;
		}
		if (_inputField.isFocused || Input.GetMouseButton(0)) {
			return;
		}
		if (_inputModal == null || !_inputModal.IsTopModalActive || ConsoleWindow.IsOpen || Stationpedia.IsOpen) {
			return;
		}
		if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null) {
			EventSystem.current.SetSelectedGameObject(_inputField.gameObject);
			_inputField.ActivateInputField();
		}
	}

	/// <summary>Synchronises LCD canvas visibility, raycasters, 3D bezel buttons, and header text.</summary>
	private void RefreshDisplay() {
		if (_headerLabel == null || _labeller == null) {
			return;
		}

		bool poweredOn = _labeller.OnOff && _labeller.Powered;
		_lastPoweredOn = poweredOn;

		bool enabled = DiegeticsConfig.IsDiegeticLabellerScreenEnabled;
		bool showScreen = enabled && poweredOn;
		if (_canvas != null) {
			if (ScreenLodBridge.IsActive) {
				ScreenLodBridge.NotifyDirty(_labeller);
			} else {
				_canvas.gameObject.SetActive(showScreen);
			}
		}

		bool isEditing = showScreen && _editMode != EditMode.None;
		if (isEditing) {
			BindWorldCameras();
		}
		if (_raycaster != null) {
			_raycaster.enabled = isEditing;
		}
		if (_buttonCanvas != null) {
			_buttonCanvas.gameObject.SetActive(isEditing);
		}
		if (_buttonRaycaster != null) {
			_buttonRaycaster.enabled = isEditing;
		}
		if (_leftBtn3dObject != null) {
			_leftBtn3dObject.SetActive(isEditing);
			if (!isEditing) {
				_leftBtn3dObject.transform.localPosition = ButtonOutwardNormal * ButtonRestProudMetres;
			}
		}
		if (_rightBtn3dObject != null) {
			// Keep the right button green whenever the diegetic Labeller is enabled (unlit when idle, glowing when editing).
			_rightBtn3dObject.SetActive(enabled);
			if (!isEditing) {
				_rightBtn3dObject.transform.localPosition = ButtonOutwardNormal * ButtonRestProudMetres;
				if (_rightBtnMaterial != null && _rightBtnMaterial.HasProperty(PrefabTextureHelper.EmissionColorId)) {
					_rightBtnMaterial.SetColor(PrefabTextureHelper.EmissionColorId, Color.black);
				}
			}
		}

		if (!showScreen) {
			return;
		}

		RefreshBatteryReadout();

		if (!isEditing) {
			if (_inputField != null) {
				_inputField.gameObject.SetActive(false);
			}
			if (_idleBodyRoot != null) {
				_idleBodyRoot.SetActive(true);
			}
			RefreshIdleContent(HandheldInspectState.IsLocalActiveHeldItem(_labeller));
			return;
		}

		if (_idleBodyRoot != null) {
			_idleBodyRoot.SetActive(false);
		}
		_headerLabel.text = _editMode switch {
			EditMode.SignText => "SIGN TEXT",
			EditMode.SetValue => _targetLogicType == LogicType.Setting
				? "SET VALUE"
				: $"SET {_targetLogicType.ToString().ToUpperInvariant()}",
			_ => "RENAME"
		};
	}

	/// <summary>Updates the header battery percentage and 4-segment LCD battery glyph.</summary>
	private void RefreshBatteryReadout() {
		if (_batteryLabel == null || _labeller == null) {
			return;
		}

		BatteryCell bat = _labeller.Battery;
		if (bat == null) {
			_batteryLabel.text = "---";
			MonochromeLcdBuilder.UpdateSegmentedBattery(_batterySegments, 0f, hasBattery: false);
			return;
		}

		float ratio = Mathf.Clamp01(bat.PowerRatio);
		int pct = Mathf.RoundToInt(ratio * 100f);
		_batteryLabel.text = $"{pct}%";
		MonochromeLcdBuilder.UpdateSegmentedBattery(_batterySegments, ratio, hasBattery: true);
	}

	/// <summary>Updates the idle LCD body with the aimed object's name/setting or active Signage picker link.</summary>
	private void RefreshIdleContent(bool isHeldLocally) {
		if (_idlePrimaryLabel == null || _idleSecondaryLabel == null || _headerLabel == null) {
			return;
		}

		if (isHeldLocally) {
			string activeLink = SignageCompat.GetActivePickerLink();
			if (!string.IsNullOrEmpty(activeLink)) {
				Thing linked = _linkedTarget.IsAlive()
					? _linkedTarget
					: (CursorManager.Instance != null ? CursorManager.CursorThing : null);
				string linkTargetName = ResolveThingDisplayName(linked);
				_headerLabel.text = activeLink;
				_idlePrimaryLabel.color = LcdInkColor;
				_idlePrimaryLabel.text = !string.IsNullOrEmpty(linkTargetName) ? linkTargetName : "CONNECTED";
				_idleSecondaryLabel.gameObject.SetActive(false);
				return;
			}
		}
		_linkedTarget = null;

		Thing hovered = isHeldLocally && CursorManager.Instance != null ? CursorManager.CursorThing : null;
		if (hovered.IsAlive() && hovered != _labeller) {
			string prefabName = hovered.SourcePrefab != null && !string.IsNullOrEmpty(hovered.SourcePrefab.DisplayName)
				? hovered.SourcePrefab.DisplayName
				: hovered.PrefabName;
			string displayName = !string.IsNullOrEmpty(hovered.DisplayName) ? hovered.DisplayName : prefabName;

			// Only show the underlying prefab type in the header when the item has a distinct custom name.
			bool hasCustomName = !string.IsNullOrEmpty(prefabName)
				&& !string.Equals(displayName, prefabName, StringComparison.OrdinalIgnoreCase);
			_headerLabel.text = hasCustomName ? prefabName.ToUpperInvariant() : string.Empty;

			_idlePrimaryLabel.color = LcdInkColor;
			_idlePrimaryLabel.text = displayName ?? string.Empty;

			if (hovered is ISetable setable && setable.CanLogicRead(LogicType.Setting)) {
				double val = setable.GetLogicValue(LogicType.Setting);
				_idleSecondaryLabel.text = $"SET  {CartridgeFormatting.FormatLogicValue(val)}";
				_idleSecondaryLabel.gameObject.SetActive(true);
			} else {
				_idleSecondaryLabel.gameObject.SetActive(false);
			}
			return;
		}

		_headerLabel.text = string.Empty;
		_idleSecondaryLabel.gameObject.SetActive(false);
		_idlePrimaryLabel.color = LcdInkMuted;
		_idlePrimaryLabel.text = isHeldLocally ? "NO TARGET" : string.Empty;
	}

	/// <summary>Returns the best non-empty display name for <paramref name="thing"/>, or empty if destroyed.</summary>
	private static string ResolveThingDisplayName(Thing thing) {
		if (!thing.IsAlive()) {
			return string.Empty;
		}
		if (!string.IsNullOrEmpty(thing.DisplayName)) {
			return thing.DisplayName;
		}
		if (thing.SourcePrefab != null && !string.IsNullOrEmpty(thing.SourcePrefab.DisplayName)) {
			return thing.SourcePrefab.DisplayName;
		}
		return thing.PrefabName ?? string.Empty;
	}
}
