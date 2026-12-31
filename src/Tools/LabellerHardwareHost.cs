// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Networking;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Owns the Labeller's mounted WorldSpace LCD, inline TMP input, illuminated 3D bezel buttons,
/// typing modal, and handheld inspect/thumb IK state on behalf of <see cref="LabellerScreenController"/>.
/// </summary>
internal sealed class LabellerHardwareHost {
	private const float InspectTransitionSpeed = 7.5f;
	private const float FirstPersonZoomDistance = 0.200f;
	private const float FirstPersonZoomVerticalOffset = 0.015f;

	private readonly HandheldInspectState _inspect = new(DiegeticsNetwork.SendCartridgeInspect);
	private readonly LabellerLcdView _lcdView = new();
	private readonly LabellerLcdInput _lcdInput = new();
	private readonly LabellerBezelButtons _bezelButtons = new();

	private LabellerInputModal _inputModal;

	/// <summary>Current text buffer in the LCD input field.</summary>
	public string InputText => _lcdInput.Text;

	/// <summary>Mounted monochrome LCD view owned by this hardware host.</summary>
	public LabellerLcdView LcdView => _lcdView;

	/// <summary><c>true</c> when the LCD canvas has been constructed and is ready to display.</summary>
	public bool IsLcdReady => _lcdView.IsReady;

	/// <summary><c>true</c> when the live LCD canvas is active or ScreenLOD is inactive.</summary>
	public bool ShouldPollIdle => _lcdView.IsLiveCanvasActive || !ScreenLodBridge.IsActive;

	/// <summary>Releases shared static bezel button meshes and textures on world teardown.</summary>
	public static void ClearSharedCache() => LabellerBezelButtons.ClearSharedCache();

	/// <summary>Returns <c>true</c> while <paramref name="labeller"/> is the local player's active held item.</summary>
	public static bool IsHeldLocally(Labeller labeller) => HandheldInspectState.IsLocalActiveHeldItem(labeller);

	/// <summary>Builds the LCD canvas, 3D bezel buttons, and registers with ScreenLOD.</summary>
	public void Build(
		Labeller labeller,
		Action onCancel,
		Action onConfirm,
		Func<bool> isEditing
	) {
		Renderer bodyRenderer = labeller.MaterialChanger != null ? labeller.MaterialChanger.renderer : null;
		Transform bodyTransform = bodyRenderer != null ? bodyRenderer.transform : labeller.transform;

		_lcdView.Build(bodyTransform);
		_bezelButtons.Build(bodyRenderer, bodyTransform, LabellerLcdView.PanelRotation, onCancel, onConfirm);

		GameObject canvasGo = _lcdView.CanvasGameObject;
		if (canvasGo != null) {
			ScreenLodBridge.RegisterCustomScreen(
				labeller,
				canvasGo,
				raycaster: null,
				profileKind: ScreenLodBridge.ProfileHandheld,
				eventDriven: false,
				canRender: () => DiegeticsConfig.IsDiegeticLabellerScreenEnabled
					&& labeller != null
					&& labeller.OnOff
					&& labeller.Powered,
				isPinnedLive: isEditing
			);
		}
	}

	/// <summary>Updates remote peer inspect state for third-person arm IK.</summary>
	public void SetRemoteInspecting(bool inspecting) => _inspect.SetRemoteInspecting(inspecting);

	/// <summary>Resets inspect arm IK and broadcasts exit if active.</summary>
	public void ResetInspect(Labeller labeller) => _inspect.Reset(labeller);

	/// <summary>Syncs local inspect network state and crosshair visibility.</summary>
	public void SyncLocalInspect(Labeller labeller, bool localInspect) {
		_inspect.SyncLocalInspect(labeller, localInspect);
		_inspect.SetCrosshairHidden(localInspect);
	}

	/// <summary>Opens the typing modal, activates the LCD input field, and illuminates the bezel buttons.</summary>
	public void OpenEditSession(
		Transform ownerTransform,
		Func<int> getOpenFrame,
		Func<bool> getAllowMultiLine,
		Action onSubmit,
		Action onCancel,
		Func<string, int, char, char> validator,
		string initialText,
		int maxLength,
		bool allowMultiLine
	) {
		_bezelButtons.ResetPointers();
		_lcdView.HideScrewPicker();
		AcquireInputModal(ownerTransform, getOpenFrame, getAllowMultiLine, onSubmit, onCancel);
		_lcdInput.Open(_lcdView.SurfaceRoot, validator, initialText, maxLength, allowMultiLine);
		_bezelButtons.UpdateVisuals();
	}

	/// <summary>Acquires modal keyboard/scroll focus and prepares the LCD for the screw picker.</summary>
	public void BeginScrewPickerModal(
		Transform ownerTransform,
		Func<int> getOpenFrame,
		Action onSubmit,
		Action onCancel
	) {
		_bezelButtons.ResetPointers();
		_lcdInput.Hide();
		AcquireInputModal(ownerTransform, getOpenFrame, getAllowMultiLine: () => false, onSubmit, onCancel);
		_bezelButtons.UpdateVisuals();
	}

	/// <summary>Deactivates the LCD input field, hides the screw picker, resets bezel pointers, and closes the typing modal.</summary>
	public void CloseEditSession() {
		_bezelButtons.ResetPointers();
		_lcdInput.Deactivate();
		_lcdView.HideScrewPicker();
		if (_inputModal != null) {
			_inputModal.Close();
		}
	}

	/// <summary>Binds cameras, maintains input focus/caret order, and updates bezel glow during editing.</summary>
	public void TickActiveEdit() {
		BindWorldCameras();
		_lcdInput.EnsureCaretBehindText();
		_lcdInput.EnsureFocused(_inputModal != null && _inputModal.IsTopModalActive);
		_bezelButtons.UpdateVisuals();
	}

	/// <summary>Polls scroll wheel, arrow keys, and live filter typing while the screw picker is open.</summary>
	public void TickScrewPicker() {
		BindWorldCameras();
		_lcdView.TickScrewPicker();
		_bezelButtons.UpdateVisuals();
	}

	/// <summary>Updates TMP mesh metrics and scrolls the LCD viewport to keep the caret visible.</summary>
	public void SyncActiveEditScroll(bool allowMultiLine) {
		_lcdInput.SyncViewportScroll(allowMultiLine);
	}

	/// <summary>Refreshes inverted selection ink and single-line/multi-line viewport scroll before canvas render.</summary>
	public void OnWillRenderCanvases(bool allowMultiLine) {
		_lcdInput.OnWillRenderCanvases(allowMultiLine);
	}

	/// <summary>Applies first/third-person inspect IK and thumb relaxation below the bezel buttons.</summary>
	public void ApplyInspectAndThumbIk(Labeller labeller, bool wantLocalInspect) {
		if (_lcdView.ScreenTransform == null) {
			return;
		}

		_inspect.ApplyHeldItemIk(
			labeller,
			_lcdView.ScreenTransform,
			wantLocalInspect: wantLocalInspect,
			transitionSpeed: InspectTransitionSpeed,
			firstPersonDistance: FirstPersonZoomDistance,
			firstPersonVerticalOffset: FirstPersonZoomVerticalOffset
		);

		float smooth = Mathf.SmoothStep(0f, 1f, _inspect.Blend);
		if (smooth > 0.001f) {
			bool hasBtnCanvas = _bezelButtons.TryGetButtonCanvasPosition(out Vector3 btnPos);
			LabellerThumbRelaxer.RelaxThumbBelowButtons(labeller, _lcdView.ScreenTransform, hasBtnCanvas, btnPos, smooth);
		}
	}

	/// <summary>Synchronises LCD canvas visibility, raycasters, 3D bezel buttons, and header/idle state.</summary>
	public void RefreshDisplay(
		Labeller labeller,
		bool enabled,
		bool showScreen,
		bool isEditing,
		string editHeader,
		ref Thing linkedTarget
	) {
		_lcdView.SetCanvasVisible(labeller, showScreen);
		if (isEditing) {
			BindWorldCameras();
		}
		_lcdView.SetRaycasterEnabled(isEditing);
		_bezelButtons.SetEditingState(enabled, isEditing);

		if (!showScreen) {
			return;
		}

		RefreshBatteryReadout(labeller);
		if (isEditing) {
			_lcdView.SetIdleBodyActive(false);
			_lcdView.SetHeaderText(editHeader);
		} else {
			_lcdInput.Hide();
			_lcdView.HideScrewPicker();
			_lcdView.SetIdleBodyActive(true);
			RefreshIdleContent(labeller, IsHeldLocally(labeller), ref linkedTarget);
		}
	}

	/// <summary>Updates the header battery percentage and 4-segment LCD battery glyph.</summary>
	public void RefreshBatteryReadout(Labeller labeller) {
		float? powerRatio = labeller.Battery.IsAlive() ? PlayerStateHelper.GetBatteryChargeRatio(labeller.Battery) : null;
		_lcdView.RefreshBatteryReadout(powerRatio);
	}

	/// <summary>Updates the idle LCD body with the aimed object's name/setting or active Signage picker link.</summary>
	public void RefreshIdleContent(Labeller labeller, bool isHeldLocally, ref Thing linkedTarget) {
		_lcdView.RefreshIdleContent(labeller, isHeldLocally, ref linkedTarget);
	}

	/// <summary>Releases runtime materials, input modal, TMP callbacks, and ScreenLOD registration.</summary>
	public void Cleanup(Labeller labeller) {
		_lcdInput.Cleanup();
		_inspect.Reset(labeller);
		if (_inputModal != null) {
			Object.Destroy(_inputModal.gameObject);
			_inputModal = null;
		}
		_bezelButtons.Cleanup();
		if (!ReferenceEquals(labeller, null)) {
			ScreenLodBridge.Unregister(labeller);
		}
	}

	/// <summary>Binds both world canvases to the active rendering camera for accurate raycasting.</summary>
	private void BindWorldCameras() {
		_lcdView.BindWorldCamera();
		_bezelButtons.BindWorldCamera();
	}

	/// <summary>Ensures the lightweight typing modal exists and acquires modal keyboard focus.</summary>
	private void AcquireInputModal(
		Transform ownerTransform,
		Func<int> getOpenFrame,
		Func<bool> getAllowMultiLine,
		Action onSubmit,
		Action onCancel
	) {
		if (_inputModal == null) {
			GameObject modalGo = new("DD_LabellerInputModal");
			modalGo.transform.SetParent(ownerTransform, worldPositionStays: false);
			_inputModal = modalGo.AddComponent<LabellerInputModal>();
			_inputModal.Configure(getOpenFrame, getAllowMultiLine, onSubmit, onCancel);
		}
		_inputModal.Open();
	}
}
