// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Voxel;
using TerrainSystem;
using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Single scanned ore voxel position and ore type index.</summary>
internal readonly struct OreVoxel {
	/// <summary>World-space position of the voxel.</summary>
	public readonly Vector3 WorldPos;
	/// <summary>Index of the ore type, matching the minable type enum.</summary>
	public readonly int OreIndex;

	/// <summary>Creates an ore voxel record.</summary>
	public OreVoxel(Vector3 worldPos, int oreIndex) {
		WorldPos = worldPos;
		OreIndex = oreIndex;
	}
}

/// <summary>Aggregated voxel count and nearest distance for one detected ore species.</summary>
internal readonly struct DetectedOreInfo {
	/// <summary>Index of the ore type.</summary>
	public readonly int OreIndex;
	/// <summary>Number of voxels of this ore found in the scan.</summary>
	public readonly int VoxelCount;
	/// <summary>Distance in metres to the nearest voxel of this ore.</summary>
	public readonly float NearestMetres;

	/// <summary>Creates a detected ore summary.</summary>
	public DetectedOreInfo(int oreIndex, int voxelCount, float nearestMetres) {
		OreIndex = oreIndex;
		VoxelCount = voxelCount;
		NearestMetres = nearestMetres;
	}
}

/// <summary>Queries voxel terrain veins inside the Ore Scanner's 20m cube and aggregates nearest species.</summary>
internal sealed class OreVeinScanner {
	/// <summary>Running totals for one ore type while a scan is in progress.</summary>
	private sealed class OreScanStats {
		/// <summary>Number of voxels seen so far.</summary>
		public int VoxelCount;
		/// <summary>Smallest squared distance seen so far.</summary>
		public float MinDistSq = float.MaxValue;
	}

	/// <summary>Voxels found by the latest scan.</summary>
	private readonly List<OreVoxel> _cachedVoxels = new();
	/// <summary>Per-ore running totals for the latest scan.</summary>
	private readonly Dictionary<int, OreScanStats> _statsByOre = new();
	/// <summary>Nearest ore species from the latest scan.</summary>
	private readonly List<DetectedOreInfo> _detectedOres = new();

	/// <summary>All ore voxels discovered in the latest cube scan.</summary>
	public IReadOnlyList<OreVoxel> Voxels => _cachedVoxels;

	/// <summary>Top 6 nearest detected ore species in the latest cube scan.</summary>
	public IReadOnlyList<DetectedOreInfo> DetectedOres => _detectedOres;

	/// <summary>Distance in metres to the closest ore voxel of any type.</summary>
	public float NearestAnyMetres { get; private set; }

	/// <summary>Queries voxel terrain veins inside the scan cube around <paramref name="scanPos"/>.</summary>
	public void QueryCube(OreScanner scanner, Vector3 scanPos) {
		_cachedVoxels.Clear();
		_statsByOre.Clear();
		_detectedOres.Clear();

		Vector3 playerOrigin = scanner.Transform != null ? scanner.Transform.position : scanPos;
		Vector3 baseCorner = scanPos - scanner.Offset;
		float nearestAnySq = ScanVoxelCube(baseCorner, playerOrigin);

		NearestAnyMetres = _cachedVoxels.Count > 0 ? Mathf.Sqrt(nearestAnySq) : 0f;
		BuildTopDetectedOres();
	}

	/// <summary>Returns <c>true</c> if <paramref name="oreIdx"/> is present in the latest detected ore list.</summary>
	public bool ContainsDetectedOre(int oreIdx) {
		for (int i = 0; i < _detectedOres.Count; i++) {
			if (_detectedOres[i].OreIndex == oreIdx) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Scans the interior of the cube and returns the smallest squared distance to any ore voxel.</summary>
	private float ScanVoxelCube(Vector3 baseCorner, Vector3 playerOrigin) {
		float nearestAnySq = float.MaxValue;
		for (int z = 1; z < 19; z++) {
			for (int y = 1; y < 19; y++) {
				nearestAnySq = ScanVoxelRow(baseCorner, playerOrigin, y, z, nearestAnySq);
			}
		}
		return nearestAnySq;
	}

	/// <summary>Scans one row of voxels along X and returns the updated smallest squared distance.</summary>
	private float ScanVoxelRow(Vector3 baseCorner, Vector3 playerOrigin, int y, int z, float nearestAnySq) {
		Vector3 p = new(0f, baseCorner.y + y, baseCorner.z + z);
		for (int x = 1; x < 19; x++) {
			p.x = baseCorner.x + x;
			if (!TrySampleOreVoxel(p, out int oreIdx)) {
				continue;
			}
			float distSq = (p - playerOrigin).sqrMagnitude;
			if (distSq < nearestAnySq) {
				nearestAnySq = distSq;
			}
			RecordOreHit(p, oreIdx, distSq);
		}
		return nearestAnySq;
	}

	/// <summary>Samples the vein at a position, accepting only real ore types (not stone).</summary>
	private static bool TrySampleOreVoxel(Vector3 pos, out int oreIdx) {
		Vein vein = Vein.GetVeinAtPosition(pos);
		if (vein == null) {
			oreIdx = 0;
			return false;
		}
		oreIdx = (int)vein.Type;
		return oreIdx > (int)MinableType.Stone && oreIdx < (int)MinableType.LastMinable;
	}

	/// <summary>Stores an ore voxel and updates the totals for its ore type.</summary>
	private void RecordOreHit(Vector3 pos, int oreIdx, float distSq) {
		_cachedVoxels.Add(new OreVoxel(pos, oreIdx));
		if (!_statsByOre.TryGetValue(oreIdx, out OreScanStats stats)) {
			stats = new OreScanStats();
			_statsByOre[oreIdx] = stats;
		}
		stats.VoxelCount++;
		if (distSq < stats.MinDistSq) {
			stats.MinDistSq = distSq;
		}
	}

	/// <summary>Turns the totals into a list sorted by distance and capped at six species.</summary>
	private void BuildTopDetectedOres() {
		foreach (KeyValuePair<int, OreScanStats> kvp in _statsByOre) {
			_detectedOres.Add(new DetectedOreInfo(kvp.Key, kvp.Value.VoxelCount, Mathf.Sqrt(kvp.Value.MinDistSq)));
		}

		_detectedOres.Sort((a, b) => {
			int cmp = a.NearestMetres.CompareTo(b.NearestMetres);
			return cmp != 0 ? cmp : b.VoxelCount.CompareTo(a.VoxelCount);
		});

		if (_detectedOres.Count > 6) {
			_detectedOres.RemoveRange(6, _detectedOres.Count - 6);
		}
	}
}

/// <summary>Rasters subsurface ore voxels onto a soft volumetric 2D radar scope texture.</summary>
internal sealed class OreVolumetricScope {
	/// <summary>Width of the scope texture in pixels.</summary>
	private const int ScopeWidth = 112;
	/// <summary>Height of the scope texture in pixels.</summary>
	private const int ScopeHeight = 64;
	/// <summary>Tangent of half the horizontal field of view.</summary>
	private const float TanHalfFovX = 0.62f;
	/// <summary>Tangent of half the vertical field of view, keeping the texture's aspect ratio.</summary>
	private const float TanHalfFovY = TanHalfFovX * (ScopeHeight / (float)ScopeWidth);

	/// <summary>Single tint used when the scanner shows a monochrome display.</summary>
	private static readonly Color BasicMonochromeColor = new(0.24f, 0.82f, 1.00f, 1f);

	/// <summary>Floating-point accumulation buffer where blobs are summed before tone mapping.</summary>
	private readonly Vector4[] _accumBuffer = new Vector4[ScopeWidth * ScopeHeight];
	/// <summary>Final pixels uploaded to the texture.</summary>
	private readonly Color32[] _pixelBuffer = new Color32[ScopeWidth * ScopeHeight];

	/// <summary>Backing texture bound to the scope's <c>RawImage</c>.</summary>
	public Texture2D Texture { get; private set; }

	/// <summary>Creates the volumetric scope texture and clears it.</summary>
	public OreVolumetricScope() {
		Texture = new Texture2D(ScopeWidth, ScopeHeight, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		Clear();
	}

	/// <summary>Rasters detected subsurface ore blobs onto the volumetric 2D radar scope texture.</summary>
	public void Render(
		Transform screenTf,
		IReadOnlyList<OreVoxel> voxels,
		Color32[] palette,
		bool isColor,
		int isolatedOreIndex
	) {
		if (Texture == null) {
			return;
		}
		if (voxels.Count == 0) {
			Clear();
			return;
		}
		if (screenTf == null) {
			return;
		}

		Vector3 origin = screenTf.position;
		Vector3 right = screenTf.right;
		Vector3 up = screenTf.up;
		Vector3 forward = Vector3.Cross(right, up).normalized;

		Array.Clear(_accumBuffer, 0, _accumBuffer.Length);
		for (int i = 0; i < voxels.Count; i++) {
			ProjectAndSplatVoxel(voxels[i], origin, right, up, forward, palette, isColor, isolatedOreIndex);
		}

		ToneMapToPixels();
		Texture.SetPixels32(_pixelBuffer);
		Texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>Clears the volumetric radar scope texture to transparent black.</summary>
	public void Clear() {
		if (Texture == null) {
			return;
		}
		Array.Clear(_pixelBuffer, 0, _pixelBuffer.Length);
		Texture.SetPixels32(_pixelBuffer);
		Texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>Destroys the owned scope texture.</summary>
	public void Cleanup() {
		if (Texture != null) {
			UnityEngine.Object.Destroy(Texture);
			Texture = null;
		}
	}

	/// <summary>Projects a voxel onto the scope and draws it as a soft blob, dimming ores that are not isolated.</summary>
	private void ProjectAndSplatVoxel(
		OreVoxel v,
		Vector3 origin,
		Vector3 right,
		Vector3 up,
		Vector3 forward,
		Color32[] palette,
		bool isColor,
		int isolatedOreIndex
	) {
		Vector3 delta = v.WorldPos - origin;
		float vz = Vector3.Dot(delta, forward);
		if (vz < 0.35f || vz > 18.5f) {
			return;
		}

		const float halfW = ScopeWidth * 0.5f;
		const float halfH = ScopeHeight * 0.5f;
		const float focalX = halfW / TanHalfFovX;
		const float focalY = halfH / TanHalfFovY;

		float px = halfW + (Vector3.Dot(delta, right) / vz) * focalX;
		float py = halfH + (Vector3.Dot(delta, up) / vz) * focalY;
		float rad = Mathf.Clamp((1.20f / vz) * focalX, 2.5f, 24f);
		if (IsOutsideScope(px, py, rad)) {
			return;
		}

		Color tint = ResolveVoxelTint(v.OreIndex, palette, isColor);
		float weight = Mathf.Clamp01(1.12f - (vz / 18f)) * 0.36f;
		if (isColor && isolatedOreIndex > 0 && v.OreIndex != isolatedOreIndex) {
			weight *= 0.08f;
		}

		SplatGaussianBlob(px, py, rad, tint, weight);
	}

	/// <summary>Returns true if a blob is entirely outside the scope.</summary>
	private static bool IsOutsideScope(float px, float py, float rad) =>
		px + rad < 0f || px - rad >= ScopeWidth || py + rad < 0f || py - rad >= ScopeHeight;

	/// <summary>Chooses the tint for an ore: the monochrome colour, or the palette entry in colour mode.</summary>
	private static Color ResolveVoxelTint(int oreIndex, Color32[] palette, bool isColor) {
		if (!isColor) return BasicMonochromeColor;
		if (palette != null && oreIndex < palette.Length) return palette[oreIndex];
		return Color.white;
	}

	/// <summary>Converts the accumulated light into displayable pixels.</summary>
	private void ToneMapToPixels() {
		for (int i = 0; i < _accumBuffer.Length; i++) {
			Vector4 acc = _accumBuffer[i];
			if (acc.w <= 0.002f) {
				_pixelBuffer[i] = new Color32(0, 0, 0, 0);
				continue;
			}
			_pixelBuffer[i] = ToneMapPixel(acc);
		}
	}

	/// <summary>Compresses accumulated light into a colour with a soft highlight roll-off.</summary>
	private static Color32 ToneMapPixel(Vector4 acc) {
		float r = 1f - Mathf.Exp(-acc.x);
		float g = 1f - Mathf.Exp(-acc.y);
		float blue = 1f - Mathf.Exp(-acc.z);
		float alpha = Mathf.Clamp01(1f - Mathf.Exp(-acc.w * 1.35f));

		float peak = Mathf.Max(Mathf.Max(r, g), Mathf.Max(blue, alpha));
		float invMax = 1f / Mathf.Max(0.001f, peak);
		if (invMax < 1f) {
			r *= invMax;
			g *= invMax;
			blue *= invMax;
		}
		return new Color32(
			(byte)Mathf.Clamp(Mathf.RoundToInt(r * 255f), 0, 255),
			(byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255),
			(byte)Mathf.Clamp(Mathf.RoundToInt(blue * 255f), 0, 255),
			(byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 242f), 0, 255)
		);
	}

	/// <summary>Adds a soft round blob of light to the accumulation buffer.</summary>
	private void SplatGaussianBlob(float cx, float cy, float radius, Color tint, float weight) {
		int xMin = Mathf.Max(0, Mathf.FloorToInt(cx - radius));
		int xMax = Mathf.Min(ScopeWidth - 1, Mathf.CeilToInt(cx + radius));
		int yMin = Mathf.Max(0, Mathf.FloorToInt(cy - radius));
		int yMax = Mathf.Min(ScopeHeight - 1, Mathf.CeilToInt(cy + radius));
		float invRadSq = 1f / (radius * radius);

		for (int y = yMin; y <= yMax; y++) {
			float dy = (y + 0.5f) - cy;
			float dySq = dy * dy;
			int rowOffset = y * ScopeWidth;
			for (int x = xMin; x <= xMax; x++) {
				float dx = (x + 0.5f) - cx;
				float normSq = (dx * dx + dySq) * invRadSq;
				if (normSq >= 1f) {
					continue;
				}
				float falloff = 1f - normSq;
				float k = falloff * falloff * weight;
				int idx = rowOffset + x;
				Vector4 cur = _accumBuffer[idx];
				cur.x += tint.r * k;
				cur.y += tint.g * k;
				cur.z += tint.b * k;
				cur.w += k;
				_accumBuffer[idx] = cur;
			}
		}
	}
}
