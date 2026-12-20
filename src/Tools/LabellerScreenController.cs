// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Coordinates the monochrome green LCD text editor, illuminated 3D physical bezel buttons,
/// thumb relaxation, and arm zoom on handheld <see cref="Labeller"/> instances.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class LabellerScreenController : MonoBehaviour {
	private static readonly ConcurrentDictionary<Labeller, LabellerScreenController> ByLabeller = new();
	private static LabellerScreenController _activeEditor;

	private const float IdlePollIntervalSeconds = 0.10f;

	private readonly LabellerHardwareHost _hardware = new();

	private Labeller _labeller;
	private LabellerEditMode _editMode;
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
	private float _nextIdlePollTime;

	/// <summary><c>true</c> while any local handheld Labeller is actively open for inline typing.</summary>
	public static bool IsAnyEditing => _activeEditor != null && _activeEditor._editMode != LabellerEditMode.None;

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
		return ComponentLookup.GetOrAdd<LabellerScreenController>(labeller);
	}

	/// <summary>Applies runtime toggles of <see cref="DiegeticsConfig.DiegeticLabellerScreen"/>.</summary>
	public static void OnConfigToggled() {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread) {
			return;
		}
		bool enabled = DiegeticsConfig.IsDiegeticLabellerScreenEnabled;
		foreach (LabellerScreenController controller in ByLabeller.Values) {
			ApplyConfigToggle(controller, enabled);
		}
	}

	/// <summary>Cancels active labeller edits and clears static tracking on world teardown.</summary>
	public static void ClearSessionState() {
		foreach (LabellerScreenController controller in ByLabeller.Values) {
			ResetControllerSession(controller);
		}
		_activeEditor = null;
		ByLabeller.Clear();
		LabellerHardwareHost.ClearSharedCache();
	}

	/// <summary>Updates remote peer inspect state for third-person arm IK.</summary>
	public void SetRemoteInspecting(bool inspecting) => _hardware.SetRemoteInspecting(inspecting);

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

		_editMode = isPlainSignageSign ? LabellerEditMode.SignText : LabellerEditMode.Rename;
		_targetThing = thing;
		_targetSetable = null;
		_allowMultiLine = isPlainSignageSign;
		_allowRichText = LabellerEditActions.AllowsRichText(thing, isPlainSignageSign);
		_maxLength = isPlainSignageSign ? 128 : 32;
		_fallbackName = LabellerEditActions.ResolveFallbackName(thing);

		OpenEditSession(LabellerEditActions.Truncate(thing.DisplayName, _maxLength));
	}

	/// <summary>Starts a diegetic numeric value edit session on the monochrome LCD.</summary>
	public void BeginSetValue(ISetable setable, LogicType logicType) {
		if (GameManager.IsBatchMode || _labeller == null || !LabellerEditActions.IsObjectAlive(setable)) {
			return;
		}

		CancelEdit(playSound: false);

		_editMode = LabellerEditMode.SetValue;
		_targetThing = null;
		_targetSetable = setable;
		_targetLogicType = logicType;
		_allowMultiLine = false;
		_allowRichText = false;
		_maxLength = 32;
		_fallbackName = string.Empty;

		OpenEditSession(LabellerEditActions.FormatInitialLogicValue(setable, logicType));
	}

	/// <summary>Commits the current edit text and lowers the Labeller.</summary>
	internal void SubmitEdit() {
		if (_editMode == LabellerEditMode.None) {
			return;
		}

		LabellerEditMode mode = _editMode;
		Thing targetThing = _targetThing;
		ISetable targetSetable = _targetSetable;
		LogicType logicType = _targetLogicType;
		string raw = _hardware.InputText;
		string fallback = _fallbackName;
		int maxLen = _maxLength;
		bool allowRich = _allowRichText;

		CloseEditState();

		bool committed = mode == LabellerEditMode.SetValue
			? LabellerEditActions.CommitSetValue(_labeller, targetSetable, logicType, raw)
			: LabellerEditActions.CommitRename(_labeller, targetThing, raw, fallback, maxLen, allowRich);
		if (committed) {
			RefreshDisplay();
		}
	}

	/// <summary>Cancels the active edit session and lowers the Labeller.</summary>
	internal void CancelEdit(bool playSound = true) {
		if (_editMode == LabellerEditMode.None) {
			return;
		}
		CloseEditState();
		if (playSound && _labeller != null) {
			_labeller.PlaySound(Animator.StringToHash("LabelCancel"));
		}
	}

	/// <summary>Applies a runtime config toggle to one controller if still alive.</summary>
	private static void ApplyConfigToggle(LabellerScreenController controller, bool enabled) {
		if (controller == null) {
			return;
		}
		if (!enabled) {
			controller.CancelEdit(playSound: false);
			controller._hardware.ResetInspect(controller._labeller);
		}
		controller.RefreshDisplay();
	}

	/// <summary>Resets per-session edit and inspect state for one controller if still alive.</summary>
	private static void ResetControllerSession(LabellerScreenController controller) {
		if (controller == null) {
			return;
		}
		controller._linkedTarget = null;
		controller.CancelEdit(playSound: false);
		controller._hardware.ResetInspect(controller._labeller);
	}

	/// <summary>Sets the active editor singleton reference from a static context.</summary>
	private static void SetActiveEditor(LabellerScreenController editor) {
		_activeEditor = editor;
	}

	/// <summary>Clears the active editor singleton reference if it points to <paramref name="editor"/>.</summary>
	private static void ClearActiveEditorIfMatches(LabellerScreenController editor) {
		if (ReferenceEquals(_activeEditor, editor)) {
			_activeEditor = null;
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

		_hardware.Build(
			_labeller,
			onCancel: () => CancelEdit(playSound: true),
			onConfirm: SubmitEdit,
			isEditing: () => _editMode != LabellerEditMode.None
		);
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
		_hardware.ResetInspect(_labeller);
	}

	/// <summary>Releases runtime materials, modal state, and event subscriptions on destruction.</summary>
	private void OnDestroy() {
		Canvas.willRenderCanvases -= OnWillRenderCanvases;
		CancelEdit(playSound: false);
		_hardware.Cleanup(_labeller);
		if (!ReferenceEquals(_labeller, null)) {
			ByLabeller.TryRemove(_labeller, out _);
		}
	}

	/// <summary>Polls edit focus, idle target display, battery readout, and multiplayer inspect state.</summary>
	private void Update() {
		if (GameManager.IsBatchMode || _labeller == null) {
			return;
		}

		bool isHeldLocally = LabellerHardwareHost.IsHeldLocally(_labeller);
		bool isPoweredOn = _labeller.OnOff && _labeller.Powered;

		if (_editMode != LabellerEditMode.None) {
			UpdateActiveEdit(isHeldLocally, isPoweredOn);
		} else {
			UpdateIdlePolling(isHeldLocally, isPoweredOn);
		}

		bool localInspect = _editMode != LabellerEditMode.None && isHeldLocally;
		_hardware.SyncLocalInspect(_labeller, localInspect);
	}

	/// <summary>Applies viewport caret scroll, first/third-person inspect IK, and thumb relaxation after animation updates.</summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode
			|| WorldManager.IsGamePaused
			|| !DiegeticsConfig.IsDiegeticLabellerScreenEnabled
			|| _labeller == null) {
			return;
		}

		bool isEditing = _editMode != LabellerEditMode.None;
		if (isEditing) {
			_hardware.SyncActiveEditScroll(_allowMultiLine);
		}
		_hardware.ApplyInspectAndThumbIk(_labeller, wantLocalInspect: isEditing);
	}

	/// <summary>Maintains camera binding, focus, bezel button glow, and battery polling during editing.</summary>
	private void UpdateActiveEdit(bool isHeldLocally, bool isPoweredOn) {
		if (!isHeldLocally || !isPoweredOn || WorldManager.IsGamePaused) {
			CancelEdit(playSound: false);
			return;
		}

		_hardware.TickActiveEdit();
		if (Time.unscaledTime >= _nextIdlePollTime) {
			_nextIdlePollTime = Time.unscaledTime + IdlePollIntervalSeconds;
			_hardware.RefreshBatteryReadout(_labeller);
		}
	}

	/// <summary>Polls power-state transitions, battery level, and aimed target readout while idle.</summary>
	private void UpdateIdlePolling(bool isHeldLocally, bool isPoweredOn) {
		if (isPoweredOn != _lastPoweredOn) {
			RefreshDisplay();
			return;
		}
		if (!isPoweredOn
			|| !DiegeticsConfig.IsDiegeticLabellerScreenEnabled
			|| Time.unscaledTime < _nextIdlePollTime
			|| !_hardware.ShouldPollIdle) {
			return;
		}

		_nextIdlePollTime = Time.unscaledTime + IdlePollIntervalSeconds;
		_hardware.RefreshBatteryReadout(_labeller);
		_hardware.RefreshIdleContent(_labeller, isHeldLocally, ref _linkedTarget);
	}

	/// <summary>Refreshes inverted selection ink and single-line viewport scroll before canvas render.</summary>
	private void OnWillRenderCanvases() {
		if (_editMode != LabellerEditMode.None) {
			_hardware.OnWillRenderCanvases(_allowMultiLine);
		}
	}

	/// <summary>Acquires modal typing focus, populates the LCD input field, and illuminates the bezel keys.</summary>
	private void OpenEditSession(string initialText) {
		_openFrame = Time.frameCount;
		SetActiveEditor(this);
		_labeller.PlaySound(Animator.StringToHash("Label"));
		RefreshDisplay();

		_hardware.OpenEditSession(
			transform,
			getOpenFrame: () => _openFrame,
			getAllowMultiLine: () => _allowMultiLine,
			onSubmit: SubmitEdit,
			onCancel: () => CancelEdit(playSound: true),
			validator: (text, charIndex, addedChar) => LabellerEditActions.ValidateInputChar(_editMode, _allowMultiLine, text, charIndex, addedChar),
			initialText: initialText,
			maxLength: _maxLength,
			allowMultiLine: _allowMultiLine
		);
	}

	/// <summary>Clears edit targets, deactivates the LCD input field, and releases modal input.</summary>
	private void CloseEditState() {
		ClearActiveEditorIfMatches(this);
		_editMode = LabellerEditMode.None;
		_targetThing = null;
		_targetSetable = null;
		_hardware.CloseEditSession();
		RefreshDisplay();
	}

	/// <summary>Synchronises LCD canvas visibility, raycasters, 3D bezel buttons, and header text.</summary>
	private void RefreshDisplay() {
		if (!_hardware.IsLcdReady || _labeller == null) {
			return;
		}

		bool poweredOn = _labeller.OnOff && _labeller.Powered;
		_lastPoweredOn = poweredOn;

		bool enabled = DiegeticsConfig.IsDiegeticLabellerScreenEnabled;
		bool showScreen = enabled && poweredOn;
		bool isEditing = showScreen && _editMode != LabellerEditMode.None;
		string editHeader = isEditing ? LabellerEditActions.FormatEditHeader(_editMode, _targetLogicType) : string.Empty;

		_hardware.RefreshDisplay(_labeller, enabled, showScreen, isEditing, editHeader, ref _linkedTarget);
	}
}
