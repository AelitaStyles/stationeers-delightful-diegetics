// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Extracts and caches the 3D left/right bezel button submeshes and two-tone green albedo texture
/// from <c>ItemLabeller</c>'s body mesh.
/// </summary>
internal static class LabellerBezelMeshCache {
	/// <summary>Outward surface normal of the Labeller's tilted control bezel.</summary>
	public static readonly Vector3 ButtonOutwardNormal = new(0.940f, 0.341f, 0f);

	/// <summary>Resting proud offset (metres) keeping 3D button overlays clear of SubMesh 0.</summary>
	public const float ButtonRestProudMetres = 0.00035f;

	private static Mesh _leftButtonMesh;
	private static Mesh _rightButtonMesh;
	private static Texture2D _greenButtonTexture;

	/// <summary>Cached extracted mesh for the left (cancel) physical bezel button.</summary>
	public static Mesh LeftButtonMesh => _leftButtonMesh;

	/// <summary>Cached extracted mesh for the right (confirm) physical bezel button.</summary>
	public static Mesh RightButtonMesh => _rightButtonMesh;

	/// <summary>Cached 2x1 two-tone green albedo texture for the recoloured right button.</summary>
	public static Texture2D GreenButtonTexture => _greenButtonTexture;

	/// <summary>
	/// Extracts and caches both bezel button meshes and the green albedo texture from <paramref name="bodyRenderer"/>
	/// if not already built. Returns <c>true</c> when at least one button mesh is available.
	/// </summary>
	public static bool EnsureBuilt(Renderer bodyRenderer) {
		if (_leftButtonMesh != null && _rightButtonMesh != null && _greenButtonTexture != null) {
			return true;
		}
		if (!TryGetReadableSourceMesh(bodyRenderer, out Mesh sourceMesh)) {
			return _leftButtonMesh != null || _rightButtonMesh != null;
		}

		if (_leftButtonMesh == null) {
			_leftButtonMesh = ExtractPhysicalButtonSubmesh(sourceMesh, isLeft: true, remapTwoToneBevelUvs: false);
		}
		if (_rightButtonMesh == null) {
			_rightButtonMesh = ExtractPhysicalButtonSubmesh(sourceMesh, isLeft: false, remapTwoToneBevelUvs: true);
		}
		if (_greenButtonTexture == null) {
			_greenButtonTexture = CreateGreenButtonTexture();
		}
		return _leftButtonMesh != null || _rightButtonMesh != null;
	}

	/// <summary>Creates a shadowless 3D button overlay mesh positioned slightly proud of the casing.</summary>
	public static GameObject CreateButtonObject(Transform parent, string name, Mesh mesh, Material material) {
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

	/// <summary>Destroys cached runtime button meshes and textures on world teardown.</summary>
	public static void Clear() {
		if (_leftButtonMesh != null) {
			Object.Destroy(_leftButtonMesh);
			_leftButtonMesh = null;
		}
		if (_rightButtonMesh != null) {
			Object.Destroy(_rightButtonMesh);
			_rightButtonMesh = null;
		}
		if (_greenButtonTexture != null) {
			Object.Destroy(_greenButtonTexture);
			_greenButtonTexture = null;
		}
	}

	/// <summary>Retrieves a readable shared mesh with at least one submesh from <paramref name="bodyRenderer"/>.</summary>
	private static bool TryGetReadableSourceMesh(Renderer bodyRenderer, out Mesh sourceMesh) {
		sourceMesh = null;
		if (bodyRenderer == null) {
			return false;
		}
		if (bodyRenderer.TryGetComponent(out MeshFilter mf)) {
			sourceMesh = mf.sharedMesh;
		} else if (bodyRenderer is SkinnedMeshRenderer smr) {
			sourceMesh = smr.sharedMesh;
		}
		return sourceMesh != null && sourceMesh.isReadable && sourceMesh.subMeshCount > 0;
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

	/// <summary>Extracts the cap and bevel triangles for either the left or right physical bezel button.</summary>
	private static Mesh ExtractPhysicalButtonSubmesh(Mesh sourceMesh, bool isLeft, bool remapTwoToneBevelUvs) {
		ButtonSubmeshBuilder builder = new(sourceMesh, remapTwoToneBevelUvs);
		int[] srcTris = sourceMesh.GetTriangles(0);

		for (int i = 0; i + 2 < srcTris.Length; i += 3) {
			builder.TryAddTriangle(srcTris[i], srcTris[i + 1], srcTris[i + 2], isLeft);
		}

		return builder.BuildMesh(isLeft ? "DD_LabellerLeftBtnMesh" : "DD_LabellerRightBtnMesh");
	}

	/// <summary>Accumulates remapped vertices, normals, UVs, and triangles for one extracted bezel button.</summary>
	private sealed class ButtonSubmeshBuilder {
		private readonly Vector3[] _srcVerts;
		private readonly Vector3[] _srcNormals;
		private readonly Vector2[] _srcUvs;
		private readonly bool _hasNormals;
		private readonly bool _hasUvs;
		private readonly bool _remapTwoToneBevelUvs;

		private readonly Dictionary<int, int> _remap = new();
		private readonly List<Vector3> _outVerts = new();
		private readonly List<Vector3> _outNormals = new();
		private readonly List<Vector2> _outUvs = new();
		private readonly List<int> _outTris = new();

		/// <summary>Initialises the builder against <paramref name="sourceMesh"/> vertex streams.</summary>
		public ButtonSubmeshBuilder(Mesh sourceMesh, bool remapTwoToneBevelUvs) {
			_srcVerts = sourceMesh.vertices;
			_srcNormals = sourceMesh.normals;
			_srcUvs = sourceMesh.uv;
			_hasNormals = _srcNormals != null && _srcNormals.Length == _srcVerts.Length;
			_hasUvs = _srcUvs != null && _srcUvs.Length == _srcVerts.Length;
			_remapTwoToneBevelUvs = remapTwoToneBevelUvs;
		}

		/// <summary>Appends the triangle when its centroid lies inside the target button cap or bevel region.</summary>
		public void TryAddTriangle(int i0, int i1, int i2, bool isLeft) {
			Vector3 c = (_srcVerts[i0] + _srcVerts[i1] + _srcVerts[i2]) / 3f;
			float planeDepth = 0.940f * c.x + 0.341f * c.y;
			bool sideMatch = isLeft ? c.z < -0.030f : c.z > 0.030f;
			if (planeDepth <= 0.0792f || c.y <= 0.105f || c.y >= 0.135f || !sideMatch) {
				return;
			}

			// Front cap sits at planeDepth ~0.0813; bevel sides sit at ~0.0796..0.0804.
			bool isFrontCap = planeDepth > 0.0810f;
			_outTris.Add(AddRemappedVertex(i0, isFrontCap));
			_outTris.Add(AddRemappedVertex(i1, isFrontCap));
			_outTris.Add(AddRemappedVertex(i2, isFrontCap));
		}

		/// <summary>Builds the extracted <see cref="Mesh"/>, or returns <c>null</c> if no triangles matched.</summary>
		public Mesh BuildMesh(string meshName) {
			if (_outTris.Count == 0) {
				return null;
			}

			Mesh mesh = new() {
				name = meshName,
				hideFlags = HideFlags.HideAndDontSave
			};
			mesh.SetVertices(_outVerts);
			mesh.SetNormals(_outNormals);
			if (_hasUvs || _remapTwoToneBevelUvs) {
				mesh.SetUVs(0, _outUvs);
			}
			mesh.SetTriangles(_outTris, 0);
			mesh.RecalculateBounds();
			return mesh;
		}

		/// <summary>Remaps a source vertex index with a 0.1 mm outward nudge to avoid z-fighting.</summary>
		private int AddRemappedVertex(int srcIndex, bool isFrontCap) {
			int key = ComputeRemapKey(srcIndex, isFrontCap);
			if (_remap.TryGetValue(key, out int existing)) {
				return existing;
			}

			int mapped = _outVerts.Count;
			_remap[key] = mapped;
			Vector3 normal = _hasNormals && _srcNormals[srcIndex].sqrMagnitude > 0.01f
				? _srcNormals[srcIndex].normalized
				: ButtonOutwardNormal;
			_outVerts.Add(_srcVerts[srcIndex] + normal * 0.00010f);
			_outNormals.Add(normal);
			AppendUv(srcIndex, isFrontCap);
			return mapped;
		}

		/// <summary>Computes the deduplication key, splitting front-cap and bevel vertices when remapping UVs.</summary>
		private int ComputeRemapKey(int srcIndex, bool isFrontCap) {
			if (!_remapTwoToneBevelUvs) {
				return srcIndex;
			}
			return srcIndex * 2 + (isFrontCap ? 1 : 0);
		}

		/// <summary>Appends either the two-tone synthetic UV or the original source UV.</summary>
		private void AppendUv(int srcIndex, bool isFrontCap) {
			if (_remapTwoToneBevelUvs) {
				_outUvs.Add(new Vector2(isFrontCap ? 0.75f : 0.25f, 0.5f));
			} else if (_hasUvs) {
				_outUvs.Add(_srcUvs[srcIndex]);
			}
		}
	}
}
