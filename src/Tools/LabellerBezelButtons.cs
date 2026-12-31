// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Tools;

/// <summary>Tracks pointer hover and left-click press state for an invisible bezel button hitbox.</summary>
internal sealed class BezelButtonPointerState : MonoBehaviour,
	IPointerEnterHandler,
	IPointerExitHandler,
	IPointerDownHandler,
	IPointerUpHandler {
	/// <summary><c>true</c> while the pointer hovers over this bezel button.</summary>
	public bool IsHovered { get; private set; }

	/// <summary><c>true</c> while the left mouse button is held down on this bezel button.</summary>
	public bool IsPressed { get; private set; }

	/// <summary>Clears cached hover and press flags when closing or reopening an edit session.</summary>
	public void ResetState() {
		IsHovered = false;
		IsPressed = false;
	}

	/// <inheritdoc />
	public void OnPointerEnter(PointerEventData eventData) => IsHovered = true;

	/// <inheritdoc />
	public void OnPointerExit(PointerEventData eventData) {
		IsHovered = false;
		IsPressed = false;
	}

	/// <inheritdoc />
	public void OnPointerDown(PointerEventData eventData) {
		if (eventData.button == PointerEventData.InputButton.Left) {
			IsPressed = true;
		}
	}

	/// <inheritdoc />
	public void OnPointerUp(PointerEventData eventData) {
		if (eventData.button == PointerEventData.InputButton.Left) {
			IsPressed = false;
		}
	}
}

/// <summary>Built WorldSpace bezel button hitbox canvas and pointer trackers.</summary>
internal readonly struct BezelHitboxRig {
	public readonly Canvas ButtonCanvas;
	public readonly GraphicRaycaster ButtonRaycaster;
	public readonly BezelButtonPointerState LeftPointer;
	public readonly BezelButtonPointerState RightPointer;

	/// <summary>Initialises hitbox rig references.</summary>
	public BezelHitboxRig(
		Canvas buttonCanvas,
		GraphicRaycaster buttonRaycaster,
		BezelButtonPointerState leftPointer,
		BezelButtonPointerState rightPointer
	) {
		ButtonCanvas = buttonCanvas;
		ButtonRaycaster = buttonRaycaster;
		LeftPointer = leftPointer;
		RightPointer = rightPointer;
	}
}

/// <summary>Builds the invisible WorldSpace uGUI hitboxes over the Labeller's physical bezel keys.</summary>
internal static class LabellerBezelHitboxBuilder {
	// Exact local geometry of ItemLabeller's lower physical left (-Z) and right (+Z) button caps:
	// cap centres at (0.0427, 0.1206, +/-0.0465), width = 0.0278m, height = 0.0179m.
	private static readonly Vector3 ButtonPanelLocalPos = new(0.0435f, 0.1209f, 0f);
	private static readonly Vector2 ButtonPanelSizeMetres = new(0.120f, 0.018f);

	/// <summary>Mounts invisible WorldSpace uGUI hitboxes directly over the physical left and right buttons.</summary>
	public static BezelHitboxRig Build(
		Transform parentTf,
		Quaternion panelRotation,
		Action onCancel,
		Action onConfirm
	) {
		GameObject canvasGo = new("DD_LabellerButtons");
		canvasGo.transform.SetParent(parentTf, worldPositionStays: false);
		canvasGo.transform.localPosition = ButtonPanelLocalPos;
		canvasGo.transform.localRotation = panelRotation;

		const float refWidth = 320f;
		float refHeight = Mathf.Round(refWidth * (ButtonPanelSizeMetres.y / ButtonPanelSizeMetres.x));
		float worldScale = ButtonPanelSizeMetres.x / refWidth;
		canvasGo.transform.localScale = new Vector3(worldScale, worldScale, worldScale);

		Canvas buttonCanvas = canvasGo.AddComponent<Canvas>();
		buttonCanvas.renderMode = RenderMode.WorldSpace;
		buttonCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;

		GraphicRaycaster buttonRaycaster = canvasGo.AddComponent<GraphicRaycaster>();
		buttonRaycaster.enabled = false;

		RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();
		canvasRect.sizeDelta = new Vector2(refWidth, refHeight);

		BezelButtonPointerState leftPointer = CreateInvisibleBezelHitbox(canvasGo.transform, "CancelHitbox", anchoredX: -124f, onCancel);
		BezelButtonPointerState rightPointer = CreateInvisibleBezelHitbox(canvasGo.transform, "ConfirmHitbox", anchoredX: 124f, onConfirm);

		canvasGo.SetActive(false);
		return new BezelHitboxRig(buttonCanvas, buttonRaycaster, leftPointer, rightPointer);
	}

	/// <summary>Creates a transparent uGUI raycast button aligned over one physical bezel key.</summary>
	private static BezelButtonPointerState CreateInvisibleBezelHitbox(
		Transform parent,
		string name,
		float anchoredX,
		Action onClick
	) {
		GameObject btnGo = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(BezelButtonPointerState));
		RectTransform rt = btnGo.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.anchoredPosition = new Vector2(anchoredX, 0f);
		rt.sizeDelta = new Vector2(80f, 48f);

		Image hitImage = btnGo.GetComponent<Image>();
		hitImage.sprite = null;
		hitImage.color = Color.clear;
		hitImage.raycastTarget = true;

		Button btn = btnGo.GetComponent<Button>();
		btn.transition = Selectable.Transition.None;
		btn.navigation = UiPrimitives.NoNavigation;
		btn.targetGraphic = hitImage;
		btn.onClick.AddListener(() => onClick?.Invoke());
		ScreenAudio.Attach(btnGo);

		return btnGo.GetComponent<BezelButtonPointerState>();
	}
}

/// <summary>
/// Manages the Labeller's illuminated 3D left (red Cancel) and right (green Confirm) physical bezel buttons
/// alongside their invisible WorldSpace uGUI hitboxes.
/// </summary>
internal sealed class LabellerBezelButtons {
	// Sub-HDR emission multipliers so backlit 3D buttons never trigger Stationeers' post-process bloom flare.
	private static readonly Color LeftRedEmissionIdle = new(0.38f, 0.00f, 0.00f, 1f);
	private static readonly Color LeftRedEmissionHover = new(0.72f, 0.00f, 0.00f, 1f);
	private static readonly Color LeftRedEmissionPressed = new(0.25f, 0.00f, 0.00f, 1f);
	private static readonly Color RightGreenEmissionIdle = new(0.10f, 0.46f, 0.14f, 1f);
	private static readonly Color RightGreenEmissionHover = new(0.20f, 0.88f, 0.26f, 1f);
	private static readonly Color RightGreenEmissionPressed = new(0.06f, 0.30f, 0.09f, 1f);

	private const float ButtonPressedProudMetres = 0.00010f;

	private BezelHitboxRig _hitboxes;
	private GameObject _leftBtn3dObject;
	private GameObject _rightBtn3dObject;
	private Material _leftBtnMaterial;
	private Material _rightBtnMaterial;

	/// <summary>Attempts to read the world-space position of the bezel button canvas.</summary>
	public bool TryGetButtonCanvasPosition(out Vector3 position) {
		if (_hitboxes.ButtonCanvas != null) {
			position = _hitboxes.ButtonCanvas.transform.position;
			return true;
		}
		position = Vector3.zero;
		return false;
	}

	/// <summary>Releases shared static bezel button meshes and textures on world teardown.</summary>
	public static void ClearSharedCache() => LabellerBezelMeshCache.Clear();

	/// <summary>Builds both the emissive 3D button overlays and their invisible WorldSpace hitboxes.</summary>
	public void Build(
		Renderer bodyRenderer,
		Transform bodyTransform,
		Quaternion panelRotation,
		Action onCancel,
		Action onConfirm
	) {
		BuildIlluminated3dButtons(bodyRenderer);
		_hitboxes = LabellerBezelHitboxBuilder.Build(bodyTransform, panelRotation, onCancel, onConfirm);
	}

	/// <summary>Binds the button hitbox canvas to the active camera for accurate world-space raycasts.</summary>
	public void BindWorldCamera() {
		HandheldInspectIk.BindWorldCamera(_hitboxes.ButtonCanvas);
	}

	/// <summary>Resets cached hover and press flags on both bezel button hitboxes.</summary>
	public void ResetPointers() {
		if (_hitboxes.LeftPointer != null) {
			_hitboxes.LeftPointer.ResetState();
		}
		if (_hitboxes.RightPointer != null) {
			_hitboxes.RightPointer.ResetState();
		}
	}

	/// <summary>Toggles button canvas, raycaster, and 3D button overlays for editing vs idle state.</summary>
	public void SetEditingState(bool featureEnabled, bool isEditing) {
		if (_hitboxes.ButtonCanvas != null) {
			_hitboxes.ButtonCanvas.gameObject.SetActive(isEditing);
		}
		if (_hitboxes.ButtonRaycaster != null) {
			_hitboxes.ButtonRaycaster.enabled = isEditing;
		}
		UpdateLeftButtonVisibility(isEditing);
		UpdateRightButtonVisibility(featureEnabled, isEditing);
	}

	/// <summary>Updates glow intensity and press travel on both illuminated 3D bezel buttons.</summary>
	public void UpdateVisuals() {
		Apply3dButtonState(
			_leftBtn3dObject, _leftBtnMaterial, _hitboxes.LeftPointer,
			LeftRedEmissionIdle, LeftRedEmissionHover, LeftRedEmissionPressed
		);
		Apply3dButtonState(
			_rightBtn3dObject, _rightBtnMaterial, _hitboxes.RightPointer,
			RightGreenEmissionIdle, RightGreenEmissionHover, RightGreenEmissionPressed
		);
	}

	/// <summary>Destroys runtime cloned materials created for this Labeller instance.</summary>
	public void Cleanup() {
		if (_leftBtnMaterial != null) {
			Object.Destroy(_leftBtnMaterial);
			_leftBtnMaterial = null;
		}
		if (_rightBtnMaterial != null) {
			Object.Destroy(_rightBtnMaterial);
			_rightBtnMaterial = null;
		}
	}

	/// <summary>Mounts emissive 3D cap-and-bevel overlays cloned from SubMesh 0 onto <paramref name="bodyRenderer"/>.</summary>
	private void BuildIlluminated3dButtons(Renderer bodyRenderer) {
		if (bodyRenderer == null || !LabellerBezelMeshCache.EnsureBuilt(bodyRenderer)) {
			return;
		}

		Material[] sharedMats = bodyRenderer.sharedMaterials;
		if (sharedMats == null || sharedMats.Length == 0 || sharedMats[0] == null) {
			return;
		}

		Transform parentTf = bodyRenderer.transform;
		if (LabellerBezelMeshCache.LeftButtonMesh != null) {
			_leftBtnMaterial = CreateIlluminatedButtonMaterial(sharedMats[0], "DD_LabellerLeftBtnMat", overrideTexture: null);
			_leftBtn3dObject = LabellerBezelMeshCache.CreateButtonObject(
				parentTf, "DD_LeftPhysicalBtn3D", LabellerBezelMeshCache.LeftButtonMesh, _leftBtnMaterial);
		}
		if (LabellerBezelMeshCache.RightButtonMesh != null) {
			_rightBtnMaterial = CreateIlluminatedButtonMaterial(
				sharedMats[0], "DD_LabellerRightBtnMat", overrideTexture: LabellerBezelMeshCache.GreenButtonTexture);
			_rightBtn3dObject = LabellerBezelMeshCache.CreateButtonObject(
				parentTf, "DD_RightPhysicalBtn3D", LabellerBezelMeshCache.RightButtonMesh, _rightBtnMaterial);
		}
	}

	/// <summary>Clones the Labeller body material with emission enabled for backlit bezel buttons.</summary>
	private static Material CreateIlluminatedButtonMaterial(Material baseMat, string name, Texture2D overrideTexture) {
		Material mat = new(baseMat) {
			name = name
		};
		if (overrideTexture != null) {
			mat.mainTexture = overrideTexture;
			if (mat.HasProperty("_Color")) {
				mat.SetColor("_Color", Color.white);
			}
		}
		PrefabTextureHelper.SetEmission(mat, Color.black, mat.mainTexture);
		return mat;
	}

	/// <summary>Shows or hides the left (cancel) 3D button overlay and resets its resting depth when idle.</summary>
	private void UpdateLeftButtonVisibility(bool isEditing) {
		if (_leftBtn3dObject == null) {
			return;
		}
		_leftBtn3dObject.SetActive(isEditing);
		if (!isEditing) {
			_leftBtn3dObject.transform.localPosition = LabellerBezelMeshCache.ButtonOutwardNormal * LabellerBezelMeshCache.ButtonRestProudMetres;
		}
	}

	/// <summary>Keeps the right button green whenever enabled (unlit when idle, glowing when editing).</summary>
	private void UpdateRightButtonVisibility(bool featureEnabled, bool isEditing) {
		if (_rightBtn3dObject == null) {
			return;
		}
		_rightBtn3dObject.SetActive(featureEnabled);
		if (!isEditing) {
			_rightBtn3dObject.transform.localPosition = LabellerBezelMeshCache.ButtonOutwardNormal * LabellerBezelMeshCache.ButtonRestProudMetres;
			if (_rightBtnMaterial != null && _rightBtnMaterial.HasProperty(PrefabTextureHelper.EmissionColorId)) {
				_rightBtnMaterial.SetColor(PrefabTextureHelper.EmissionColorId, Color.black);
			}
		}
	}

	/// <summary>Applies hover/press emission colour and press travel depth to a single 3D bezel button.</summary>
	private static void Apply3dButtonState(
		GameObject buttonObj,
		Material material,
		BezelButtonPointerState pointer,
		Color idleEmission,
		Color hoverEmission,
		Color pressedEmission
	) {
		if (buttonObj == null || material == null) {
			return;
		}

		bool pressed = pointer != null && pointer.IsPressed;
		bool hovered = pointer != null && pointer.IsHovered;
		Color emission = ResolveButtonEmission(pressed, hovered, idleEmission, hoverEmission, pressedEmission);
		emission.a = 1f;

		if (material.HasProperty(PrefabTextureHelper.EmissionColorId)) {
			material.SetColor(PrefabTextureHelper.EmissionColorId, emission);
		}
		float proud = pressed ? ButtonPressedProudMetres : LabellerBezelMeshCache.ButtonRestProudMetres;
		buttonObj.transform.localPosition = LabellerBezelMeshCache.ButtonOutwardNormal * proud;
	}

	/// <summary>Selects the emission colour for a bezel button based on press and hover state.</summary>
	private static Color ResolveButtonEmission(
		bool pressed,
		bool hovered,
		Color idleEmission,
		Color hoverEmission,
		Color pressedEmission
	) {
		if (pressed) {
			return pressedEmission;
		}
		return hovered ? hoverEmission : idleEmission;
	}
}

/// <summary>
/// Gently lowers the holder's thumb phalanges below the Labeller's illuminated bezel buttons
/// while keeping the padded EVA glove tip clear of the casing face.
/// </summary>
internal static class LabellerThumbRelaxer {
	private const float ThumbProxMaxDegrees = 17f;
	private const float ThumbIntMaxDegrees = 14f;
	private const float ThumbDistMaxDegrees = 9f;
	private const float GloveTipExtensionMetres = 0.022f;
	private const float GloveFaceClearanceMetres = 0.011f;

	/// <summary>Applies smooth thumb relaxation for the hand holding <paramref name="labeller"/>.</summary>
	public static void RelaxThumbBelowButtons(
		Labeller labeller,
		Transform screenTransform,
		bool hasButtonCanvas,
		Vector3 buttonCanvasPosition,
		float smooth
	) {
		Human human = labeller.RootParentHuman;
		if (human == null || human.Animator == null || screenTransform == null) {
			return;
		}

		bool inLeft = human.LeftHandSlot?.Get() == labeller;
		Transform thumbProx = GetThumbBone(human.Animator, inLeft, 0);
		if (thumbProx == null) {
			return;
		}
		Transform thumbInt = GetThumbBone(human.Animator, inLeft, 1);
		Transform thumbDist = GetThumbBone(human.Animator, inLeft, 2);

		// The canvas looks along the negative surface normal, so screen forward points INTO the casing.
		Vector3 outward = -screenTransform.forward;
		Vector3 targetDir = (-screenTransform.up * 0.96f + outward * 0.18f).normalized;

		NudgeBoneTowards(thumbProx, thumbInt != null ? thumbInt : thumbDist, targetDir, ThumbProxMaxDegrees * smooth);
		NudgeBoneTowards(thumbInt, thumbDist, targetDir, ThumbIntMaxDegrees * smooth);
		RotateDistalPhalanx(thumbInt, thumbDist, targetDir, ThumbDistMaxDegrees * smooth);
		if (hasButtonCanvas) {
			LiftGloveTipClearOfFace(thumbProx, thumbInt, thumbDist, buttonCanvasPosition, outward, smooth);
		}
	}

	/// <summary>Resolves proximal (0), intermediate (1), or distal (2) thumb bone for the active hand.</summary>
	private static Transform GetThumbBone(Animator animator, bool inLeft, int phalanx) {
		HumanBodyBones bone = phalanx switch {
			0 => inLeft ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal,
			1 => inLeft ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate,
			_ => inLeft ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal
		};
		return animator.GetBoneTransform(bone);
	}

	/// <summary>Applies a gentle curl to the distal thumb phalanx along <paramref name="targetDir"/>.</summary>
	private static void RotateDistalPhalanx(Transform thumbInt, Transform thumbDist, Vector3 targetDir, float maxDegrees) {
		if (thumbDist == null || thumbInt == null) {
			return;
		}
		Vector3 tipDir = thumbDist.position - thumbInt.position;
		if (tipDir.sqrMagnitude <= 0.00001f) {
			return;
		}
		Quaternion full = Quaternion.FromToRotation(tipDir.normalized, targetDir);
		Quaternion clamped = Quaternion.RotateTowards(Quaternion.identity, full, maxDegrees);
		thumbDist.rotation = clamped * thumbDist.rotation;
	}

	/// <summary>Rotates the thumb base outward if the padded glove tip would sink below the casing face.</summary>
	private static void LiftGloveTipClearOfFace(
		Transform thumbProx,
		Transform thumbInt,
		Transform thumbDist,
		Vector3 buttonCanvasPosition,
		Vector3 outward,
		float smooth
	) {
		if (thumbProx == null || thumbDist == null) {
			return;
		}

		Transform tipBase = thumbInt != null && thumbInt != thumbDist ? thumbInt : thumbProx;
		Vector3 distalDir = thumbDist.position - tipBase.position;
		if (distalDir.sqrMagnitude < 0.00001f) {
			return;
		}
		Vector3 tip = thumbDist.position + distalDir.normalized * GloveTipExtensionMetres;

		float height = Vector3.Dot(tip - buttonCanvasPosition, outward);
		float shortfall = (GloveFaceClearanceMetres - height) * smooth;
		if (shortfall <= 0f) {
			return;
		}

		Vector3 fromBase = tip - thumbProx.position;
		if (fromBase.sqrMagnitude < 0.00001f) {
			return;
		}
		Vector3 lifted = fromBase + outward * shortfall;
		thumbProx.rotation = Quaternion.FromToRotation(fromBase, lifted) * thumbProx.rotation;
	}

	/// <summary>Rotates <paramref name="bone"/> up to <paramref name="maxDegrees"/> towards <paramref name="targetDir"/>.</summary>
	private static void NudgeBoneTowards(Transform bone, Transform childBone, Vector3 targetDir, float maxDegrees) {
		if (bone == null || childBone == null || maxDegrees <= 0.001f) {
			return;
		}
		Vector3 segDir = childBone.position - bone.position;
		if (segDir.sqrMagnitude < 0.00001f) {
			return;
		}
		Quaternion full = Quaternion.FromToRotation(segDir.normalized, targetDir);
		Quaternion clamped = Quaternion.RotateTowards(Quaternion.identity, full, maxDegrees);
		bone.rotation = clamped * bone.rotation;
	}
}
