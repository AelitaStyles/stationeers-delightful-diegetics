// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Entities;
using Stationeers.PrefabKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DelightfulDiegetics.Tools;

/// <summary>3D bezel button emission, press animation, and raycast hardware partial for <see cref="LabellerScreenController"/>.</summary>
internal sealed partial class LabellerScreenController {
	// Sub-HDR emission multipliers so backlit 3D buttons never trigger Stationeers' post-process bloom flare.
	private static readonly Color LeftRedEmissionIdle = new(0.38f, 0.00f, 0.00f, 1f);
	private static readonly Color LeftRedEmissionHover = new(0.72f, 0.00f, 0.00f, 1f);
	private static readonly Color LeftRedEmissionPressed = new(0.25f, 0.00f, 0.00f, 1f);
	private static readonly Color RightGreenEmissionIdle = new(0.10f, 0.46f, 0.14f, 1f);
	private static readonly Color RightGreenEmissionHover = new(0.20f, 0.88f, 0.26f, 1f);
	private static readonly Color RightGreenEmissionPressed = new(0.06f, 0.30f, 0.09f, 1f);

	private const float ButtonRestProudMetres = 0.00035f;
	private const float ButtonPressedProudMetres = 0.00010f;
	private const float ThumbProxMaxDegrees = 17f;
	private const float ThumbIntMaxDegrees = 14f;
	private const float ThumbDistMaxDegrees = 9f;
	// Approximate EVA glove padding beyond the distal bone, and the clearance kept above the casing face.
	private const float GloveTipExtensionMetres = 0.022f;
	private const float GloveFaceClearanceMetres = 0.011f;

	private static readonly Vector3 ButtonOutwardNormal = new(0.940f, 0.341f, 0f);

	// Exact local geometry of ItemLabeller's lower physical left (-Z) and right (+Z) button caps:
	// cap centres at (0.0427, 0.1206, +/-0.0465), width = 0.0278m, height = 0.0179m.
	private static readonly Vector3 ButtonPanelLocalPos = new(0.0435f, 0.1209f, 0f);
	private static readonly Vector2 ButtonPanelSizeMetres = new(0.120f, 0.018f);

	/// <summary>
	/// Extracts the exact 3D cap-and-bevel triangles of ItemLabeller's left (red) and right (vanilla blue,
	/// recoloured green) buttons from SubMesh 0 and mounts emissive PBR clones that light up while editing.
	/// </summary>
	private void BuildIlluminated3dButtons() {
		Renderer bodyRenderer = _labeller.MaterialChanger != null ? _labeller.MaterialChanger.renderer : null;
		if (bodyRenderer == null) {
			return;
		}

		Mesh sourceMesh = null;
		if (bodyRenderer.TryGetComponent(out MeshFilter mf)) {
			sourceMesh = mf.sharedMesh;
		} else if (bodyRenderer is SkinnedMeshRenderer smr) {
			sourceMesh = smr.sharedMesh;
		}
		if (sourceMesh == null || !sourceMesh.isReadable || sourceMesh.subMeshCount == 0) {
			return;
		}

		Material[] sharedMats = bodyRenderer.sharedMaterials;
		if (sharedMats == null || sharedMats.Length == 0 || sharedMats[0] == null) {
			return;
		}

		if (_cachedLeftButtonMesh == null) {
			_cachedLeftButtonMesh = ExtractPhysicalButtonSubmesh(sourceMesh, isLeft: true, remapTwoToneBevelUvs: false);
		}
		if (_cachedRightButtonMesh == null) {
			_cachedRightButtonMesh = ExtractPhysicalButtonSubmesh(sourceMesh, isLeft: false, remapTwoToneBevelUvs: true);
		}
		if (_cachedGreenButtonTexture == null) {
			_cachedGreenButtonTexture = CreateGreenButtonTexture();
		}

		Transform parentTf = bodyRenderer.transform;
		if (_cachedLeftButtonMesh != null) {
			_leftBtnMaterial = CreateIlluminatedButtonMaterial(sharedMats[0], "DD_LabellerLeftBtnMat", overrideTexture: null);
			_leftBtn3dObject = CreateIlluminatedButtonObject(
				parentTf, "DD_LeftPhysicalBtn3D", _cachedLeftButtonMesh, _leftBtnMaterial);
		}
		if (_cachedRightButtonMesh != null) {
			_rightBtnMaterial = CreateIlluminatedButtonMaterial(
				sharedMats[0], "DD_LabellerRightBtnMat", overrideTexture: _cachedGreenButtonTexture);
			_rightBtn3dObject = CreateIlluminatedButtonObject(
				parentTf, "DD_RightPhysicalBtn3D", _cachedRightButtonMesh, _rightBtnMaterial);
		}
	}

	/// <summary>Creates a 2x1 two-tone green albedo texture matching vanilla's bevel/front-cap shading ratio.</summary>
	private static Texture2D CreateGreenButtonTexture() {
		Texture2D tex = new(2, 1, TextureFormat.RGBA32, mipChain: false) {
			name = "DD_LabellerGreenBtnTex",
			filterMode = FilterMode.Point,
			wrapMode = TextureWrapMode.Clamp,
			hideFlags = HideFlags.HideAndDontSave
		};
		tex.SetPixels32(new[] {
			new Color32(22, 132, 42, 255),
			new Color32(40, 204, 68, 255)
		});
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
		return tex;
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

	/// <summary>Creates a shadowless 3D button overlay mesh positioned slightly proud of the casing.</summary>
	private static GameObject CreateIlluminatedButtonObject(
		Transform parent,
		string name,
		Mesh mesh,
		Material material
	) {
		GameObject go = new(name);
		go.transform.SetParent(parent, worldPositionStays: false);
		go.transform.localPosition = ButtonOutwardNormal * ButtonRestProudMetres;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;

		MeshFilter mf = go.AddComponent<MeshFilter>();
		mf.sharedMesh = mesh;

		MeshRenderer mr = go.AddComponent<MeshRenderer>();
		mr.sharedMaterial = material;
		mr.shadowCastingMode = ShadowCastingMode.Off;
		mr.receiveShadows = true;

		go.SetActive(false);
		return go;
	}

	/// <summary>Extracts the cap and bevel triangles for either the left or right physical bezel button.</summary>
	private static Mesh ExtractPhysicalButtonSubmesh(Mesh sourceMesh, bool isLeft, bool remapTwoToneBevelUvs) {
		Vector3[] srcVerts = sourceMesh.vertices;
		Vector3[] srcNormals = sourceMesh.normals;
		Vector2[] srcUvs = sourceMesh.uv;
		int[] srcTris = sourceMesh.GetTriangles(0);
		bool hasNormals = srcNormals != null && srcNormals.Length == srcVerts.Length;
		bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;

		Dictionary<int, int> remap = new();
		List<Vector3> outVerts = new();
		List<Vector3> outNormals = new();
		List<Vector2> outUvs = new();
		List<int> outTris = new();

		for (int i = 0; i + 2 < srcTris.Length; i += 3) {
			int i0 = srcTris[i];
			int i1 = srcTris[i + 1];
			int i2 = srcTris[i + 2];

			Vector3 c = (srcVerts[i0] + srcVerts[i1] + srcVerts[i2]) / 3f;
			float planeDepth = 0.940f * c.x + 0.341f * c.y;
			bool sideMatch = isLeft ? c.z < -0.030f : c.z > 0.030f;
			if (planeDepth <= 0.0792f || c.y <= 0.105f || c.y >= 0.135f || !sideMatch) {
				continue;
			}

			// Front cap sits at planeDepth ~0.0813; bevel sides sit at ~0.0796..0.0804.
			bool isFrontCap = planeDepth > 0.0810f;
			outTris.Add(AddRemappedVertex(i0, isFrontCap));
			outTris.Add(AddRemappedVertex(i1, isFrontCap));
			outTris.Add(AddRemappedVertex(i2, isFrontCap));
		}

		if (outTris.Count == 0) {
			return null;
		}

		Mesh mesh = new() {
			name = isLeft ? "DD_LabellerLeftBtnMesh" : "DD_LabellerRightBtnMesh",
			hideFlags = HideFlags.HideAndDontSave
		};
		mesh.SetVertices(outVerts);
		mesh.SetNormals(outNormals);
		if (hasUvs || remapTwoToneBevelUvs) {
			mesh.SetUVs(0, outUvs);
		}
		mesh.SetTriangles(outTris, 0);
		mesh.RecalculateBounds();
		return mesh;

		int AddRemappedVertex(int srcIndex, bool isFrontCap) {
			int key = remapTwoToneBevelUvs ? (srcIndex * 2 + (isFrontCap ? 1 : 0)) : srcIndex;
			if (remap.TryGetValue(key, out int existing)) {
				return existing;
			}
			int mapped = outVerts.Count;
			remap[key] = mapped;
			Vector3 normal = hasNormals && srcNormals[srcIndex].sqrMagnitude > 0.01f
				? srcNormals[srcIndex].normalized
				: ButtonOutwardNormal;
			// Nudge 0.1 mm along each vertex normal so bevels and caps clear SubMesh 0 cleanly.
			outVerts.Add(srcVerts[srcIndex] + normal * 0.00010f);
			outNormals.Add(normal);
			if (remapTwoToneBevelUvs) {
				outUvs.Add(new Vector2(isFrontCap ? 0.75f : 0.25f, 0.5f));
			} else if (hasUvs) {
				outUvs.Add(srcUvs[srcIndex]);
			}
			return mapped;
		}
	}

	/// <summary>
	/// Mounts invisible WorldSpace uGUI hitboxes directly over the physical left (red) and right (green)
	/// buttons so cursor clicks, hover highlights, and press travel work without any 2D UI overlay graphics.
	/// </summary>
	private void BuildPhysicalButtonHitboxes() {
		Transform parentTf = ResolveBodyTransform();

		GameObject canvasGo = new("DD_LabellerButtons");
		canvasGo.transform.SetParent(parentTf, worldPositionStays: false);
		canvasGo.transform.localPosition = ButtonPanelLocalPos;
		canvasGo.transform.localRotation = Quaternion.LookRotation(LcdForward, LcdUp);

		const float refWidth = 320f;
		float refHeight = Mathf.Round(refWidth * (ButtonPanelSizeMetres.y / ButtonPanelSizeMetres.x));
		float worldScale = ButtonPanelSizeMetres.x / refWidth;
		canvasGo.transform.localScale = new Vector3(worldScale, worldScale, worldScale);

		_buttonCanvas = canvasGo.AddComponent<Canvas>();
		_buttonCanvas.renderMode = RenderMode.WorldSpace;
		_buttonCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;

		_buttonRaycaster = canvasGo.AddComponent<GraphicRaycaster>();
		_buttonRaycaster.enabled = false;

		RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();
		canvasRect.sizeDelta = new Vector2(refWidth, refHeight);

		_leftBtnPointer = CreateInvisibleBezelHitbox(
			canvasGo.transform, "CancelHitbox", anchoredX: -124f, () => CancelEdit(playSound: true));
		_rightBtnPointer = CreateInvisibleBezelHitbox(
			canvasGo.transform, "ConfirmHitbox", anchoredX: 124f, SubmitEdit);

		canvasGo.SetActive(false);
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

	/// <summary>Updates glow intensity and press travel on both illuminated 3D bezel buttons.</summary>
	private void UpdatePhysicalButtonVisuals() {
		Apply3dButtonState(
			_leftBtn3dObject,
			_leftBtnMaterial,
			_leftBtnPointer,
			LeftRedEmissionIdle,
			LeftRedEmissionHover,
			LeftRedEmissionPressed
		);
		Apply3dButtonState(
			_rightBtn3dObject,
			_rightBtnMaterial,
			_rightBtnPointer,
			RightGreenEmissionIdle,
			RightGreenEmissionHover,
			RightGreenEmissionPressed
		);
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
		Color emission = pressed ? pressedEmission : (hovered ? hoverEmission : idleEmission);
		emission.a = 1f;

		if (material.HasProperty(PrefabTextureHelper.EmissionColorId)) {
			material.SetColor(PrefabTextureHelper.EmissionColorId, emission);
		}
		buttonObj.transform.localPosition = ButtonOutwardNormal * (pressed ? ButtonPressedProudMetres : ButtonRestProudMetres);
	}

	/// <summary>
	/// Distributes a gentle downward-and-inward curl across all three thumb phalanges so the gloved
	/// fingertip clears the red cancel button and rests along the handle without kinking the palm web.
	/// </summary>
	private void RelaxThumbBelowButtons(float smooth) {
		Human human = _labeller.RootParentHuman;
		if (human == null || human.Animator == null) {
			return;
		}

		bool inLeft = human.LeftHandSlot?.Get() == _labeller;
		Transform thumbProx = human.Animator.GetBoneTransform(
			inLeft ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
		Transform thumbInt = human.Animator.GetBoneTransform(
			inLeft ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate);
		Transform thumbDist = human.Animator.GetBoneTransform(
			inLeft ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal);

		if (thumbProx == null) {
			return;
		}

		// The canvas looks along the negative surface normal, so screen forward points INTO the casing.
		// Pull the phalanges down the face and very slightly outward so the glove lies on the surface.
		Vector3 outward = -_screenTransform.forward;
		Vector3 targetDir = (-_screenTransform.up * 0.96f + outward * 0.18f).normalized;

		NudgeBoneTowards(thumbProx, thumbInt ?? thumbDist, targetDir, ThumbProxMaxDegrees * smooth);
		NudgeBoneTowards(thumbInt, thumbDist, targetDir, ThumbIntMaxDegrees * smooth);
		if (thumbDist != null && thumbInt != null) {
			Vector3 tipDir = thumbDist.position - thumbInt.position;
			if (tipDir.sqrMagnitude > 0.00001f) {
				Quaternion full = Quaternion.FromToRotation(tipDir.normalized, targetDir);
				Quaternion clamped = Quaternion.RotateTowards(Quaternion.identity, full, ThumbDistMaxDegrees * smooth);
				thumbDist.rotation = clamped * thumbDist.rotation;
			}
		}

		LiftGloveTipClearOfFace(thumbProx, thumbInt, thumbDist, outward, smooth);
	}

	/// <summary>Rotates the thumb base outward if the padded glove tip would sink below the casing face.</summary>
	private void LiftGloveTipClearOfFace(Transform thumbProx, Transform thumbInt, Transform thumbDist, Vector3 outward, float smooth) {
		if (thumbProx == null || thumbDist == null || _buttonCanvas == null) {
			return;
		}

		Transform tipBase = thumbInt != null && thumbInt != thumbDist ? thumbInt : thumbProx;
		Vector3 distalDir = thumbDist.position - tipBase.position;
		if (distalDir.sqrMagnitude < 0.00001f) {
			return;
		}
		Vector3 tip = thumbDist.position + distalDir.normalized * GloveTipExtensionMetres;

		// The button canvas sits on the bezel face, so its plane is a good stand-in for the casing surface.
		Vector3 facePoint = _buttonCanvas.transform.position;
		float height = Vector3.Dot(tip - facePoint, outward);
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

	/// <summary>Tracks pointer hover and left-click press state for an invisible bezel button hitbox.</summary>
	private sealed class BezelButtonPointerState : MonoBehaviour,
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
}
