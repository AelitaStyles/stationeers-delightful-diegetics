// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Cartridges;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Mounts a monochrome green LCD text editor flush on the handheld <see cref="Labeller"/>,
/// illuminates its physical 3D left (red) and right (recoloured green) bezel keys as clickable
/// Cancel/Confirm buttons while editing, gently lowers the holder's thumb below the button row,
/// and raises the tool with <see cref="HandheldInspectIk"/>.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed partial class LabellerScreenController : MonoBehaviour {
	/// <summary>Active inline editing mode on the handheld Labeller LCD.</summary>
	private enum EditMode {
		None,
		Rename,
		SignText,
		SetValue
	}

	private static readonly ConcurrentDictionary<Labeller, LabellerScreenController> ByLabeller = new();

	private static LabellerScreenController _activeEditor;
	private static Mesh _cachedLeftButtonMesh;
	private static Mesh _cachedRightButtonMesh;
	private static Texture2D _cachedGreenButtonTexture;

	/// <summary><c>true</c> while any local handheld Labeller is actively open for inline typing.</summary>
	public static bool IsAnyEditing => _activeEditor != null && _activeEditor._editMode != EditMode.None;

	private const float InspectTransitionSpeed = 7.5f;
	private const float FirstPersonZoomDistance = 0.235f;
	private const float FirstPersonZoomVerticalOffset = 0.015f;
	private const float IdlePollIntervalSeconds = 0.10f;

	private Labeller _labeller;
	private Transform _screenTransform;
	private Transform _surfaceRoot;
	private Canvas _canvas;
	private GraphicRaycaster _raycaster;
	private Canvas _buttonCanvas;
	private GraphicRaycaster _buttonRaycaster;
	private TextMeshProUGUI _headerLabel;
	private TextMeshProUGUI _batteryLabel;
	private Image[] _batterySegments;
	private GameObject _idleBodyRoot;
	private TextMeshProUGUI _idlePrimaryLabel;
	private TextMeshProUGUI _idleSecondaryLabel;
	private TMP_InputField _inputField;
	private bool _caretMovedBehindText;
	private float _nextIdlePollTime;

	private GameObject _leftBtn3dObject;
	private GameObject _rightBtn3dObject;
	private Material _leftBtnMaterial;
	private Material _rightBtnMaterial;
	private BezelButtonPointerState _leftBtnPointer;
	private BezelButtonPointerState _rightBtnPointer;

	private EditMode _editMode;
	private Thing _targetThing;
	private Thing _linkedTarget;
	private ISetable _targetSetable;
	private LogicType _targetLogicType;
	private int _maxLength = 32;
	private bool _allowMultiLine;
	private bool _allowRichText;
	private string _fallbackName = string.Empty;

	private int _openFrame = -1;
	private bool _lastPoweredOn;

	private readonly HandheldInspectState _inspect = new(Networking.DiegeticsNetwork.SendCartridgeInspect);
	private LabellerInputModal _inputModal;

	/// <summary>Looks up the controller attached to <paramref name="labeller"/>.</summary>
	public static bool TryGet(Labeller labeller, out LabellerScreenController controller) {
		if (labeller == null) {
			controller = null;
			return false;
		}
		return ByLabeller.TryGetValue(labeller, out controller);
	}

	/// <summary>Attaches or retrieves a <see cref="LabellerScreenController"/> on <paramref name="labeller"/>.</summary>
	public static LabellerScreenController EnsureAttached(Labeller labeller) {
		if (GameManager.IsBatchMode || labeller == null) {
			return null;
		}
		if (ByLabeller.TryGetValue(labeller, out LabellerScreenController existing) && existing != null) {
			return existing;
		}
		return labeller.gameObject.AddComponent<LabellerScreenController>();
	}

	/// <summary>Applies runtime toggles of <see cref="DiegeticsConfig.DiegeticLabellerScreen"/>.</summary>
	public static void OnConfigToggled() {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread) {
			return;
		}
		bool enabled = DiegeticsConfig.IsDiegeticLabellerScreenEnabled;
		foreach (var kvp in ByLabeller) {
			LabellerScreenController controller = kvp.Value;
			if (controller == null) {
				continue;
			}
			if (!enabled) {
				controller.CancelEdit(playSound: false);
				controller._inspect.Reset(controller._labeller);
			}
			controller.RefreshDisplay();
		}
	}

	/// <summary>Cancels active labeller edits and clears static tracking on world teardown.</summary>
	public static void ClearSessionState() {
		foreach (var kvp in ByLabeller) {
			LabellerScreenController controller = kvp.Value;
			if (controller != null) {
				controller._linkedTarget = null;
				controller.CancelEdit(playSound: false);
				controller._inspect.Reset(controller._labeller);
			}
		}
		_activeEditor = null;
		ByLabeller.Clear();

		if (_cachedLeftButtonMesh != null) {
			Destroy(_cachedLeftButtonMesh);
			_cachedLeftButtonMesh = null;
		}
		if (_cachedRightButtonMesh != null) {
			Destroy(_cachedRightButtonMesh);
			_cachedRightButtonMesh = null;
		}
		if (_cachedGreenButtonTexture != null) {
			Destroy(_cachedGreenButtonTexture);
			_cachedGreenButtonTexture = null;
		}
	}

	/// <summary>Updates remote peer inspect state for third-person arm IK.</summary>
	public void SetRemoteInspecting(bool inspecting) {
		_inspect.SetRemoteInspecting(inspecting);
	}

	/// <summary>
	/// Records the target opened in an external Signage picker modal so the monochrome LCD can
	/// display <c>SIGN LINK</c> or <c>IMG LINK</c> while the modal is open.
	/// </summary>
	public void NotifyExternalLink(Thing thing) {
		if (GameManager.IsBatchMode || _labeller == null) {
			return;
		}
		_linkedTarget = thing;
		_nextIdlePollTime = 0f;
	}

	/// <summary>Starts a diegetic rename session on the monochrome LCD.</summary>
	public void BeginRename(Thing thing, bool isPlainSignageSign) {
		if (GameManager.IsBatchMode || _labeller == null || thing == null) {
			return;
		}

		CancelEdit(playSound: false);

		_editMode = isPlainSignageSign ? EditMode.SignText : EditMode.Rename;
		_targetThing = thing;
		_targetSetable = null;
		_allowMultiLine = isPlainSignageSign;
		_allowRichText = isPlainSignageSign || thing is Sign || thing is Label;
		_maxLength = isPlainSignageSign ? 128 : 32;
		_fallbackName = thing.SourcePrefab != null ? thing.SourcePrefab.DisplayName : thing.PrefabName;

		string initial = thing.DisplayName ?? string.Empty;
		if (initial.Length > _maxLength) {
			initial = initial.Substring(0, _maxLength);
		}

		OpenEditSession(initial);
	}

	/// <summary>Starts a diegetic numeric value edit session on the monochrome LCD.</summary>
	public void BeginSetValue(ISetable setable, LogicType logicType) {
		if (GameManager.IsBatchMode || _labeller == null || !IsObjectAlive(setable)) {
			return;
		}

		CancelEdit(playSound: false);

		_editMode = EditMode.SetValue;
		_targetThing = null;
		_targetSetable = setable;
		_targetLogicType = logicType;
		_allowMultiLine = false;
		_allowRichText = false;
		_maxLength = 32;
		_fallbackName = string.Empty;

		string initial = CartridgeFormatting.FormatLogicValue(setable.GetLogicValue(logicType));
		OpenEditSession(initial);
	}

	/// <summary>Commits the current edit text and lowers the Labeller.</summary>
	internal void SubmitEdit() {
		if (_editMode == EditMode.None) {
			return;
		}

		EditMode mode = _editMode;
		Thing targetThing = _targetThing;
		ISetable targetSetable = _targetSetable;
		LogicType logicType = _targetLogicType;
		string raw = _inputField != null ? _inputField.text : string.Empty;
		string fallback = _fallbackName;
		int maxLen = _maxLength;
		bool allowRich = _allowRichText;

		CloseEditState();

		if (mode == EditMode.SetValue) {
			if (IsObjectAlive(targetSetable) && _labeller != null) {
				// Labeller.InputSetting parses using CultureInfo.CurrentCulture, whereas the LCD buffer uses invariant '.'.
				string localeValue = double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
					? parsed.ToString("G17", CultureInfo.CurrentCulture)
					: "0";
				_labeller.InputSetting(localeValue, targetSetable, logicType);
				RefreshDisplay();
			}
			return;
		}

		if (targetThing.IsAlive()) {
			string finalName = CartridgeFormatting.SanitiseLabellerName(raw, fallback, maxLen, allowRich);
			if (!string.IsNullOrEmpty(finalName)) {
				if (GameManager.RunSimulation) {
					Thing.RenameThing(targetThing.ReferenceId, finalName);
				} else {
					NetworkClient.RenameThing(targetThing.ReferenceId, finalName);
				}
				_labeller?.PlaySound(Labeller.LabelConfirmHash);
				RefreshDisplay();
			}
		}
	}

	/// <summary>Cancels the active edit session and lowers the Labeller.</summary>
	internal void CancelEdit(bool playSound = true) {
		if (_editMode == EditMode.None) {
			return;
		}
		CloseEditState();
		if (playSound && _labeller != null) {
			_labeller.PlaySound(Animator.StringToHash("LabelCancel"));
		}
	}

	/// <summary>Registers this controller and builds the LCD canvas and physical button overlays.</summary>
	private void Awake() {
		_labeller = GetComponent<Labeller>();
		if (_labeller != null) {
			ByLabeller[_labeller] = this;
		}
		if (GameManager.IsBatchMode || _labeller == null) {
			return;
		}

		BuildLcdCanvas();
		BuildIlluminated3dButtons();
		BuildPhysicalButtonHitboxes();
		if (_canvas != null) {
			ScreenLodBridge.RegisterCustomScreen(
				_labeller,
				_canvas.gameObject,
				raycaster: null,
				profileKind: ScreenLodBridge.ProfileHandheld,
				eventDriven: false,
				canRender: () => DiegeticsConfig.IsDiegeticLabellerScreenEnabled
					&& _labeller != null
					&& _labeller.OnOff
					&& _labeller.Powered,
				isPinnedLive: () => _editMode != EditMode.None
			);
		}
		RefreshDisplay();
	}

	/// <summary>Subscribes to pre-render canvas notifications for inverted selection ink updates.</summary>
	private void OnEnable() {
		Canvas.willRenderCanvases += OnWillRenderCanvases;
	}

	/// <summary>Unsubscribes from pre-render notifications and releases active edit/inspect state.</summary>
	private void OnDisable() {
		Canvas.willRenderCanvases -= OnWillRenderCanvases;
		CancelEdit(playSound: false);
		_inspect.Reset(_labeller);
	}

	/// <summary>Releases runtime materials, modal state, and event subscriptions on destruction.</summary>
	private void OnDestroy() {
		Canvas.willRenderCanvases -= OnWillRenderCanvases;
		if (_inputField != null && _inputField.textComponent != null) {
			_inputField.textComponent.OnPreRenderText -= OnTextPreRender;
		}
		CancelEdit(playSound: false);
		_inspect.Reset(_labeller);
		if (_inputModal != null) {
			Destroy(_inputModal.gameObject);
			_inputModal = null;
		}
		if (_leftBtnMaterial != null) {
			Destroy(_leftBtnMaterial);
			_leftBtnMaterial = null;
		}
		if (_rightBtnMaterial != null) {
			Destroy(_rightBtnMaterial);
			_rightBtnMaterial = null;
		}
		if (!ReferenceEquals(_labeller, null)) {
			ScreenLodBridge.Unregister(_labeller);
			ByLabeller.TryRemove(_labeller, out _);
		}
	}

	/// <summary>Polls edit focus, idle target display, battery readout, and multiplayer inspect state.</summary>
	private void Update() {
		if (GameManager.IsBatchMode || _labeller == null) {
			return;
		}

		bool isHeldLocally = HandheldInspectState.IsLocalActiveHeldItem(_labeller);
		bool isPoweredOn = _labeller.OnOff && _labeller.Powered;

		if (_editMode != EditMode.None) {
			if (!isHeldLocally || !isPoweredOn || WorldManager.IsGamePaused) {
				CancelEdit(playSound: false);
			} else {
				BindWorldCameras();
				EnsureCaretBehindText();
				EnsureInputFieldFocused();
				UpdatePhysicalButtonVisuals();
				if (Time.unscaledTime >= _nextIdlePollTime) {
					_nextIdlePollTime = Time.unscaledTime + IdlePollIntervalSeconds;
					RefreshBatteryReadout();
				}
			}
		} else if (isPoweredOn != _lastPoweredOn) {
			RefreshDisplay();
		} else if (isPoweredOn && DiegeticsConfig.IsDiegeticLabellerScreenEnabled && Time.unscaledTime >= _nextIdlePollTime) {
			bool liveCanvasActive = _canvas == null || _canvas.gameObject.activeInHierarchy;
			if (liveCanvasActive || !ScreenLodBridge.IsActive) {
				_nextIdlePollTime = Time.unscaledTime + IdlePollIntervalSeconds;
				RefreshBatteryReadout();
				RefreshIdleContent(isHeldLocally);
			}
		}

		bool localInspect = _editMode != EditMode.None && isHeldLocally;
		_inspect.SyncLocalInspect(_labeller, localInspect);
		_inspect.SetCrosshairHidden(localInspect);
	}

	/// <summary>Applies first/third-person inspect IK and thumb relaxation after animation updates.</summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode
			|| WorldManager.IsGamePaused
			|| !DiegeticsConfig.IsDiegeticLabellerScreenEnabled
			|| _labeller == null
			|| _screenTransform == null) {
			return;
		}

		_inspect.ApplyHeldItemIk(
			_labeller,
			_screenTransform,
			wantLocalInspect: _editMode != EditMode.None,
			transitionSpeed: InspectTransitionSpeed,
			firstPersonDistance: FirstPersonZoomDistance,
			firstPersonVerticalOffset: FirstPersonZoomVerticalOffset
		);

		float smooth = Mathf.SmoothStep(0f, 1f, _inspect.Blend);
		if (smooth > 0.001f) {
			RelaxThumbBelowButtons(smooth);
		}
	}

	/// <summary>
	/// Binds both world canvases to the camera that actually draws them so pointer rays use the same
	/// projection the player sees.
	/// </summary>
	private void BindWorldCameras() {
		HandheldInspectIk.BindWorldCamera(_canvas);
		HandheldInspectIk.BindWorldCamera(_buttonCanvas);
	}

	/// <summary>Acquires modal typing focus, populates the LCD input field, and illuminates the bezel keys.</summary>
	private void OpenEditSession(string initialText) {
		_openFrame = Time.frameCount;
		_activeEditor = this;
		_leftBtnPointer?.ResetState();
		_rightBtnPointer?.ResetState();

		_labeller.PlaySound(Animator.StringToHash("Label"));
		AcquireInputModal();
		RefreshDisplay();

		TMP_InputField input = EnsureInputField();
		if (input != null) {
			ConfigureInputFieldForMode(input);
			input.gameObject.SetActive(true);
			input.text = initialText;
			FocusInputAtEnd(input, initialText.Length);
			EnsureCaretBehindText();
		}
		UpdatePhysicalButtonVisuals();
	}

	/// <summary>Returns the Labeller body mesh transform used as parent for mounted LCD and button overlays.</summary>
	private Transform ResolveBodyTransform() {
		return _labeller.MaterialChanger != null && _labeller.MaterialChanger.renderer != null
			? _labeller.MaterialChanger.renderer.transform
			: _labeller.transform;
	}

	/// <summary>Returns <c>true</c> if <paramref name="obj"/> is non-null and not a destroyed Unity object.</summary>
	private static bool IsObjectAlive(object obj) {
		return obj is UnityEngine.Object unityObj ? unityObj != null : obj != null;
	}

	/// <summary>Ensures the lightweight typing modal exists and acquires modal keyboard focus.</summary>
	private void AcquireInputModal() {
		if (_inputModal == null) {
			GameObject modalGo = new("DD_LabellerInputModal");
			modalGo.transform.SetParent(transform, worldPositionStays: false);
			_inputModal = modalGo.AddComponent<LabellerInputModal>();
			_inputModal.Owner = this;
		}
		_inputModal.Open();
	}

	/// <summary>Clears edit targets, deactivates the LCD input field, and releases modal input.</summary>
	private void CloseEditState() {
		if (ReferenceEquals(_activeEditor, this)) {
			_activeEditor = null;
		}
		_editMode = EditMode.None;
		_targetThing = null;
		_targetSetable = null;
		_leftBtnPointer?.ResetState();
		_rightBtnPointer?.ResetState();
		if (_inputField != null) {
			_inputField.DeactivateInputField();
			_inputField.SetTextWithoutNotify(string.Empty);
			_inputField.gameObject.SetActive(false);
		}
		_inputModal?.Close();
		RefreshDisplay();
	}

	/// <summary>
	/// Lightweight <see cref="ModalWindowBase"/> acquiring <c>KeyInputState.Typing</c> and
	/// suppressing player hotkeys while typing on the handheld Labeller LCD.
	/// </summary>
	private sealed class LabellerInputModal : ModalWindowBase {
		public LabellerScreenController Owner;
		private bool _sawSubmitDownSinceOpen;
		private bool _suppressNextSubmitUp;

		/// <summary><c>true</c> while this modal owns input and sits at the top of the modal stack.</summary>
		public bool IsTopModalActive => IsModalInputAcquired && IsTopModal;

		/// <inheritdoc />
		public override bool UnlockCursor => true;

		/// <inheritdoc />
		protected override string InputStateKey => "DelightfulDiegetics.LabellerInput";

		/// <summary>Resets submit latches and acquires modal typing input.</summary>
		public void Open() {
			_sawSubmitDownSinceOpen = false;
			_suppressNextSubmitUp = false;
			AcquireModalInput();
		}

		/// <summary>Resets submit latches and releases modal typing input.</summary>
		public void Close() {
			_sawSubmitDownSinceOpen = false;
			_suppressNextSubmitUp = false;
			ReleaseModalInput();
		}

		/// <summary>Tracks fresh Enter presses after open so Shift+Enter inserts newlines in multi-line mode.</summary>
		protected override void Update() {
			if (IsModalInputAcquired && IsTopModal && Owner != null && Time.frameCount > Owner._openFrame
				&& (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) {
				bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
				if (Owner._allowMultiLine && shift) {
					_suppressNextSubmitUp = true;
				} else {
					_suppressNextSubmitUp = false;
					_sawSubmitDownSinceOpen = true;
				}
			}
			base.Update();
		}

		/// <inheritdoc />
		protected override void OnSubmitPressed() {
			if (_suppressNextSubmitUp) {
				_suppressNextSubmitUp = false;
				return;
			}
			if (!_sawSubmitDownSinceOpen) {
				return;
			}
			Owner?.SubmitEdit();
		}

		/// <inheritdoc />
		protected override void OnEscapePressed() {
			Owner?.CancelEdit(playSound: true);
		}
	}
}
