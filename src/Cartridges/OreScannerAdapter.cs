// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Voxel;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Pure UIKit screen adapter for vanilla <see cref="OreScanner"/> Tablet Cartridges
/// (both basic <c>CartridgeOreScanner</c> and <c>CartridgeOreScannerColor</c>).
/// Replaces vanilla's CRT-striped deferred surface shader with a clean, smooth volumetric
/// radar scope inside the standard Terminal chrome, plus clickable ore isolation on Colour scanners.
/// </summary>
internal sealed class OreScannerAdapter : CartridgeScreenAdapter {
	private const int ScopeWidth = 112;
	private const int ScopeHeight = 64;
	private const float TanHalfFovX = 0.62f;
	private const float TanHalfFovY = TanHalfFovX * (ScopeHeight / (float)ScopeWidth);

	/// <summary>Interactive detected-ore legend chip below the volumetric scope.</summary>
	private sealed class LegendChip {
		public GameObject Root;
		public Button Button;
		public DiamondFillGraphic DiamondFill;
		public Image Icon;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI RangeLabel;
		public int OreIndex;
		public bool IsBound;
		public bool BoundSelected;
	}

	/// <summary>
	/// Flat 4-vertex diamond polygon aligned to the interior of Signage's chemical element icons.
	/// </summary>
	private sealed class DiamondFillGraphic : MaskableGraphic {
		private const float InnerRadiusRatio = 0.80f;

		/// <inheritdoc />
		protected override void OnPopulateMesh(VertexHelper vh) {
			vh.Clear();
			Rect rect = rectTransform.rect;
			float r = Mathf.Min(rect.width, rect.height) * 0.5f * InnerRadiusRatio;
			if (r <= 1f) {
				return;
			}
			Vector2 c = rect.center;
			UIVertex v = UIVertex.simpleVert;
			v.color = color;
			v.position = new Vector2(c.x, c.y + r); vh.AddVert(v);
			v.position = new Vector2(c.x + r, c.y); vh.AddVert(v);
			v.position = new Vector2(c.x, c.y - r); vh.AddVert(v);
			v.position = new Vector2(c.x - r, c.y); vh.AddVert(v);
			vh.AddTriangle(0, 1, 2);
			vh.AddTriangle(0, 2, 3);
		}
	}

	/// <summary>Single scanned ore voxel position and ore type index.</summary>
	private readonly struct OreVoxel {
		public readonly Vector3 WorldPos;
		public readonly int OreIndex;

		public OreVoxel(Vector3 worldPos, int oreIndex) {
			WorldPos = worldPos;
			OreIndex = oreIndex;
		}
	}

	/// <summary>Aggregated voxel count and nearest distance for one detected ore species.</summary>
	private readonly struct DetectedOreInfo {
		public readonly int OreIndex;
		public readonly int VoxelCount;
		public readonly float NearestMetres;

		public DetectedOreInfo(int oreIndex, int voxelCount, float nearestMetres) {
			OreIndex = oreIndex;
			VoxelCount = voxelCount;
			NearestMetres = nearestMetres;
		}
	}

	/// <summary>Mutable per-ore accumulator used during a voxel scan pass.</summary>
	private sealed class OreScanStats {
		public int VoxelCount;
		public float MinDistSq = float.MaxValue;
	}

	/// <summary>
	/// Minimal 2D vector crosshair and range reticle overlaid on the volumetric ore scope.
	/// </summary>
	private sealed class ScopeReticleGraphic : MaskableGraphic {
		private static readonly Color ReticleColor = new(0.62f, 0.66f, 0.72f, 0.22f);
		private static readonly Color CenterTickColor = new(0.80f, 0.84f, 0.90f, 0.42f);

		/// <inheritdoc />
		protected override void OnPopulateMesh(VertexHelper vh) {
			vh.Clear();
			Rect rect = rectTransform.rect;
			float minDim = Mathf.Min(rect.width, rect.height);
			if (minDim <= 16f) {
				return;
			}

			Vector2 c = rect.center;
			float r = minDim * 0.34f;
			VectorMeshHelpers.AddRing(vh, c, r, 1.2f, ReticleColor, segments: 36);

			// Centre crosshair gap ticks
			float gap = minDim * 0.06f;
			float arm = minDim * 0.14f;
			VectorMeshHelpers.AddLine(vh, new Vector2(c.x - arm, c.y), new Vector2(c.x - gap, c.y), 1.4f, CenterTickColor);
			VectorMeshHelpers.AddLine(vh, new Vector2(c.x + gap, c.y), new Vector2(c.x + arm, c.y), 1.4f, CenterTickColor);
			VectorMeshHelpers.AddLine(vh, new Vector2(c.x, c.y - arm), new Vector2(c.x, c.y - gap), 1.4f, CenterTickColor);
			VectorMeshHelpers.AddLine(vh, new Vector2(c.x, c.y + gap), new Vector2(c.x, c.y + arm), 1.4f, CenterTickColor);
		}
	}

	private static readonly Color BasicMonochromeColor = new(0.24f, 0.82f, 1.00f, 1f);
	private static readonly Color SelectedRangeColor = UiTheme.Rgb(58, 62, 70);
	private static readonly Dictionary<int, string> MinableNames = new();

	private readonly OreScanner _scanner;
	private readonly List<OreVoxel> _cachedVoxels = new();
	private readonly Dictionary<int, OreScanStats> _statsByOre = new();
	private readonly List<DetectedOreInfo> _detectedOres = new();
	private readonly List<LegendChip> _legendPool = new();

	private readonly Vector4[] _accumBuffer = new Vector4[ScopeWidth * ScopeHeight];
	private readonly Color32[] _pixelBuffer = new Color32[ScopeWidth * ScopeHeight];
	private Texture2D _scopeTexture;

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _coordsBadge;
	private RawImage _scopeImage;

	// Footer widgets
	private LayoutElement _footerLayout;
	private GameObject _emptyStateRow;
	private GameObject _basicSignalRow;
	private ScreenGauge _signalGauge;
	private TextMeshProUGUI _basicRangeLabel;
	private GameObject _colorGridGo;
	private GridLayoutGroup _colorGrid;
	private RectTransform _colorGridRect;
	private Transform _colorGridTransform;

	// Cached vein query & filter state
	private Vector3Int _lastScanGrid = new(int.MinValue, int.MinValue, int.MinValue);
	private float _nextVeinQueryTime;
	private float _cachedNearestAnyMetres;
	private int _isolatedOreIndex = -1;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public OreScannerAdapter(OreScanner cartridge) : base(cartridge) {
		_scanner = cartridge;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.05f;

	/// <inheritdoc />
	public override void CollectSuppressedVanillaChildren(
		RectTransform cartridgeRect,
		string overlayRootName,
		List<Transform> targets
	) {
		base.CollectSuppressedVanillaChildren(cartridgeRect, overlayRootName, targets);
		if (_scanner?.ScreenObject != null && !targets.Contains(_scanner.ScreenObject.transform)) {
			targets.Add(_scanner.ScreenObject.transform);
		}
		if (_scanner?.ErrorTextObject != null && !targets.Contains(_scanner.ErrorTextObject.transform)) {
			targets.Add(_scanner.ErrorTextObject.transform);
		}
	}

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(_headerTitle, _coordsBadge, _) = CartridgeUiHelpers.CreateHeader(content, "ORE SCANNER");
		_coordsBadge.gameObject.SetActive(true);

		// Main framed radar scope well matching the rest of the console and tablet UI suite.
		GameObject scopeWell = UiPrimitives.CreateChild(
			content, "ScopeWell", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(scopeWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		LayoutElement scopeLe = scopeWell.GetComponent<LayoutElement>();
		scopeLe.flexibleWidth = 1f;
		scopeLe.flexibleHeight = 1f;

		_scopeTexture = new Texture2D(ScopeWidth, ScopeHeight, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		ClearScopeTexture();

		GameObject rawGo = UiPrimitives.CreateChild(scopeWell.transform, "VolumetricCloud", typeof(RectTransform), typeof(RawImage));
		RectTransform rawRt = UiPrimitives.StretchFull(rawGo.GetComponent<RectTransform>());
		rawRt.offsetMin = new Vector2(3f, 3f);
		rawRt.offsetMax = new Vector2(-3f, -3f);
		_scopeImage = rawGo.GetComponent<RawImage>();
		_scopeImage.texture = _scopeTexture;
		_scopeImage.raycastTarget = false;

		GameObject reticleGo = UiPrimitives.CreateChild(scopeWell.transform, "Reticle", typeof(RectTransform), typeof(ScopeReticleGraphic));
		UiPrimitives.StretchFull(reticleGo.GetComponent<RectTransform>());
		reticleGo.GetComponent<ScopeReticleGraphic>().raycastTarget = false;

		// Bottom telemetry / interactive ore filter well.
		GameObject footerWell = UiPrimitives.CreateChild(
			content, "ScannerFooter", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(footerWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			footerWell.GetComponent<VerticalLayoutGroup>(), spacing: 4f, padding: new RectOffset(8, 8, 6, 6), alignment: TextAnchor.MiddleCenter);
		_footerLayout = footerWell.GetComponent<LayoutElement>();
		UiPrimitives.SetFixedHeight(_footerLayout, 38f, flexibleWidth: 1f);

		// 1. Empty state
		_emptyStateRow = UiPrimitives.CreateChild(footerWell.transform, "EmptyRow", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(_emptyStateRow.GetComponent<LayoutElement>(), 22f, flexibleWidth: 1f);
		UiPrimitives.CreateCenteredLabel(_emptyStateRow.transform, "No veins in range", 12f, ScreenTheme.TextMuted, style: FontStyles.Bold);

		// 2. Basic scanner proximity bar
		_basicSignalRow = ScreenBuilder.CreateRow(footerWell.transform, "BasicSignalRow", height: 22f, spacing: 10f);
		TextMeshProUGUI sigCaption = UiPrimitives.CreateLabel(_basicSignalRow.transform, "Nearest Vein", 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		sigCaption.enableWordWrapping = false;
		sigCaption.raycastTarget = false;
		sigCaption.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

		_signalGauge = ScreenDisplayBuilder.CreateGauge(
			_basicSignalRow.transform, initialValue: 0f, variant: ScreenVariant.Light, vertical: false, thickness: 10f);

		_basicRangeLabel = UiPrimitives.CreateLabel(_basicSignalRow.transform, "-", 13f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_basicRangeLabel.alignment = TextAlignmentOptions.MidlineRight;
		_basicRangeLabel.enableWordWrapping = false;
		_basicRangeLabel.raycastTarget = false;
		LayoutElement rangeLe = _basicRangeLabel.gameObject.AddComponent<LayoutElement>();
		rangeLe.minWidth = 38f;
		rangeLe.preferredHeight = 22f;
		_basicSignalRow.SetActive(false);

		// 3. Colour scanner clickable 3-column ore filter grid
		_colorGridGo = UiPrimitives.CreateChild(
			footerWell.transform, "ColorGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
		_colorGrid = _colorGridGo.GetComponent<GridLayoutGroup>();
		_colorGridRect = _colorGridGo.GetComponent<RectTransform>();
		_colorGrid.cellSize = new Vector2(134f, 24f);
		_colorGrid.spacing = new Vector2(6f, 4f);
		_colorGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		_colorGrid.constraintCount = 3;
		_colorGrid.childAlignment = TextAnchor.MiddleLeft;
		_colorGridGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
		_colorGridTransform = _colorGridGo.transform;
		_colorGridGo.SetActive(false);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_scanner == null) {
			return;
		}

		bool isColor = IsColorScanner(_scanner);
		_headerTitle.text = isColor ? "ORE SCANNER COLOUR" : "ORE SCANNER";

		Vector3 scanPos = _scanner.ScanPosition;
		Vector3Int gridKey = new(Mathf.RoundToInt(scanPos.x), Mathf.RoundToInt(scanPos.y), Mathf.RoundToInt(scanPos.z));
		_coordsBadge.text = $"{gridKey.x}, {gridKey.y}, {gridKey.z}";

		float now = Time.unscaledTime;
		if (gridKey != _lastScanGrid || now >= _nextVeinQueryTime) {
			_lastScanGrid = gridKey;
			_nextVeinQueryTime = now + 1.0f;
			QueryVeinsInCube(scanPos);
		}

		RenderVolumetricScope(isColor);

		if (_cachedVoxels.Count == 0) {
			_isolatedOreIndex = -1;
			SetFooterHeight(38f);
			_emptyStateRow.SetActive(true);
			_basicSignalRow.SetActive(false);
			_colorGridGo.SetActive(false);
			return;
		}

		if (!isColor) {
			_isolatedOreIndex = -1;
			SetFooterHeight(38f);
			_emptyStateRow.SetActive(false);
			_colorGridGo.SetActive(false);
			_basicSignalRow.SetActive(true);

			float proximity = Mathf.Clamp01(1f - (_cachedNearestAnyMetres / 15f));
			_signalGauge.SetValue(Mathf.Max(0.08f, proximity));
			_basicRangeLabel.text = CartridgeFormatting.FormatDistanceMetres(_cachedNearestAnyMetres);
			return;
		}

		// Clear stale isolation filter if that ore is no longer within the 20m scan cube.
		if (_isolatedOreIndex > 0 && !ContainsDetectedOre(_isolatedOreIndex)) {
			_isolatedOreIndex = -1;
		}

		float desiredFooter = _detectedOres.Count > 3 ? 66f : 38f;
		SetFooterHeight(desiredFooter);
		_emptyStateRow.SetActive(false);
		_basicSignalRow.SetActive(false);
		_colorGridGo.SetActive(true);

		if (_colorGridRect != null && _colorGridRect.rect.width > 120f) {
			float colWidth = Mathf.Floor((_colorGridRect.rect.width - 12f) / 3f);
			_colorGrid.cellSize = new Vector2(Mathf.Max(90f, colWidth), 24f);
		}

		Color32[] palette = OreScanner.OreColors;
		while (_legendPool.Count < _detectedOres.Count) {
			_legendPool.Add(CreateLegendChip());
		}

		for (int i = 0; i < _legendPool.Count; i++) {
			LegendChip chip = _legendPool[i];
			if (i >= _detectedOres.Count) {
				chip.Root.SetActive(false);
				continue;
			}
			DetectedOreInfo info = _detectedOres[i];
			bool selected = _isolatedOreIndex == info.OreIndex;

			chip.Root.SetActive(true);
			chip.OreIndex = info.OreIndex;
			Color rawOreColor = palette != null && info.OreIndex < palette.Length
				? (Color)palette[info.OreIndex]
				: ScreenTheme.RowFill;
			// Keep the diamond fill matte and sub-HDR so post-process bloom never makes it glow.
			Color fillColor = new(rawOreColor.r * 0.55f, rawOreColor.g * 0.55f, rawOreColor.b * 0.55f, 1f);
			chip.DiamondFill.color = fillColor;
			float luma = 0.2126f * fillColor.r + 0.7152f * fillColor.g + 0.0722f * fillColor.b;
			Sprite chemSprite = OreElementIcons.GetSprite((MinableType)info.OreIndex);
			chip.Icon.sprite = chemSprite;
			chip.Icon.color = luma > 0.40f ? ScreenTheme.TextDark : UiTheme.Rgb(230, 232, 236);
			chip.Icon.enabled = chemSprite != null;
			chip.NameLabel.text = ResolveOreName(info.OreIndex);
			chip.RangeLabel.text = $"{Mathf.Max(1, Mathf.RoundToInt(info.NearestMetres))}m";

			if (!chip.IsBound || chip.BoundSelected != selected) {
				chip.Button.colors = selected
					? ScreenTheme.InteractiveColors(ScreenVariant.Light)
					: ScreenTheme.RowColors;
				chip.IsBound = true;
				chip.BoundSelected = selected;
			}
			chip.NameLabel.color = selected ? ScreenTheme.TextDark : ScreenTheme.TextPrimary;
			chip.RangeLabel.color = selected ? SelectedRangeColor : ScreenTheme.TextMuted;
		}
	}

	/// <inheritdoc />
	public override void Dispose() {
		if (_scopeTexture != null) {
			UnityEngine.Object.Destroy(_scopeTexture);
			_scopeTexture = null;
		}
	}

	/// <summary>Rasters detected subsurface ore blobs onto the volumetric 2D radar scope texture.</summary>
	private void RenderVolumetricScope(bool isColor) {
		if (_scopeTexture == null) {
			return;
		}
		if (_cachedVoxels.Count == 0) {
			ClearScopeTexture();
			return;
		}

		Transform screenTf = _scanner.Tablet != null && _scanner.Tablet.Screen != null
			? _scanner.Tablet.Screen.transform
			: _scanner.Transform;
		if (screenTf == null) {
			return;
		}

		Vector3 origin = screenTf.position;
		Vector3 right = screenTf.right;
		Vector3 up = screenTf.up;
		// In Unity's left-handed uGUI space, Cross(right, up) points straight through the screen into the world ahead.
		Vector3 forward = Vector3.Cross(right, up).normalized;

		Array.Clear(_accumBuffer, 0, _accumBuffer.Length);
		Color32[] palette = OreScanner.OreColors;

		float halfW = ScopeWidth * 0.5f;
		float halfH = ScopeHeight * 0.5f;
		float focalX = halfW / TanHalfFovX;
		float focalY = halfH / TanHalfFovY;

		for (int i = 0; i < _cachedVoxels.Count; i++) {
			OreVoxel v = _cachedVoxels[i];
			Vector3 delta = v.WorldPos - origin;
			float vz = Vector3.Dot(delta, forward);
			if (vz < 0.35f || vz > 18.5f) {
				continue;
			}

			float vx = Vector3.Dot(delta, right);
			float vy = Vector3.Dot(delta, up);

			float px = halfW + (vx / vz) * focalX;
			float py = halfH + (vy / vz) * focalY;
			float rad = Mathf.Clamp((1.20f / vz) * focalX, 2.5f, 24f);

			if (px + rad < 0f || px - rad >= ScopeWidth || py + rad < 0f || py - rad >= ScopeHeight) {
				continue;
			}

			Color tint;
			if (!isColor) {
				tint = BasicMonochromeColor;
			} else if (palette != null && v.OreIndex < palette.Length) {
				tint = palette[v.OreIndex];
			} else {
				tint = Color.white;
			}

			float weight = Mathf.Clamp01(1.12f - (vz / 18f)) * 0.36f;
			if (isColor && _isolatedOreIndex > 0 && v.OreIndex != _isolatedOreIndex) {
				weight *= 0.08f;
			}

			SplatGaussianBlob(px, py, rad, tint, weight);
		}

		for (int i = 0; i < _accumBuffer.Length; i++) {
			Vector4 acc = _accumBuffer[i];
			if (acc.w <= 0.002f) {
				_pixelBuffer[i] = new Color32(0, 0, 0, 0);
				continue;
			}
			// Soft saturating tone-map so overlapping dense veins glow smoothly without harsh clipping.
			float r = 1f - Mathf.Exp(-acc.x);
			float g = 1f - Mathf.Exp(-acc.y);
			float b = 1f - Mathf.Exp(-acc.z);
			float a = Mathf.Clamp01(1f - Mathf.Exp(-acc.w * 1.35f));
			float invMax = 1f / Mathf.Max(0.001f, Mathf.Max(r, Mathf.Max(g, Mathf.Max(b, a))));
			if (invMax < 1f) {
				r *= invMax;
				g *= invMax;
				b *= invMax;
			}
			_pixelBuffer[i] = new Color32(
				(byte)Mathf.Clamp(Mathf.RoundToInt(r * 255f), 0, 255),
				(byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255),
				(byte)Mathf.Clamp(Mathf.RoundToInt(b * 255f), 0, 255),
				(byte)Mathf.Clamp(Mathf.RoundToInt(a * 242f), 0, 255)
			);
		}

		_scopeTexture.SetPixels32(_pixelBuffer);
		_scopeTexture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>Additively splats a soft Gaussian ore signature onto the radar scope buffer.</summary>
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

	/// <summary>Clears the volumetric radar scope texture to its dark phosphor background.</summary>
	private void ClearScopeTexture() {
		if (_scopeTexture == null) {
			return;
		}
		Array.Clear(_pixelBuffer, 0, _pixelBuffer.Length);
		_scopeTexture.SetPixels32(_pixelBuffer);
		_scopeTexture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>Returns <c>true</c> if <paramref name="oreIdx"/> is already in the detected ore list.</summary>
	private bool ContainsDetectedOre(int oreIdx) {
		for (int i = 0; i < _detectedOres.Count; i++) {
			if (_detectedOres[i].OreIndex == oreIdx) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="scanner"/> is the colour-capable Ore Scanner variant.</summary>
	private static bool IsColorScanner(OreScanner scanner) {
		if (scanner.Type == OreScanner.ScannerType.Advanced) {
			return true;
		}
		string prefab = scanner.PrefabName;
		return !string.IsNullOrEmpty(prefab) && prefab.IndexOf("Color", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	/// <summary>Queries voxel terrain veins inside the scan cube around <paramref name="scanPos"/>.</summary>
	private void QueryVeinsInCube(Vector3 scanPos) {
		_cachedVoxels.Clear();
		_statsByOre.Clear();
		_detectedOres.Clear();
		float nearestAnySq = float.MaxValue;

		Vector3 playerOrigin = _scanner.Transform != null ? _scanner.Transform.position : scanPos;
		Vector3 baseCorner = scanPos - _scanner.Offset;
		Vector3 p = Vector3.zero;

		for (int z = 1; z < 19; z++) {
			p.z = baseCorner.z + z;
			for (int y = 1; y < 19; y++) {
				p.y = baseCorner.y + y;
				for (int x = 1; x < 19; x++) {
					p.x = baseCorner.x + x;
					Vein vein = Vein.GetVeinAtPosition(p);
					if (vein == null) {
						continue;
					}
					int oreIdx = (int)vein.Type;
					if (oreIdx <= (int)MinableType.Stone || oreIdx >= (int)MinableType.LastMinable) {
						continue;
					}

					_cachedVoxels.Add(new OreVoxel(p, oreIdx));
					float distSq = (p - playerOrigin).sqrMagnitude;
					if (distSq < nearestAnySq) {
						nearestAnySq = distSq;
					}

					if (!_statsByOre.TryGetValue(oreIdx, out OreScanStats stats)) {
						stats = new OreScanStats();
						_statsByOre[oreIdx] = stats;
					}
					stats.VoxelCount++;
					if (distSq < stats.MinDistSq) {
						stats.MinDistSq = distSq;
					}
				}
			}
		}

		_cachedNearestAnyMetres = _cachedVoxels.Count > 0 ? Mathf.Sqrt(nearestAnySq) : 0f;

		foreach (var kvp in _statsByOre) {
			_detectedOres.Add(new DetectedOreInfo(
				kvp.Key,
				kvp.Value.VoxelCount,
				Mathf.Sqrt(kvp.Value.MinDistSq)
			));
		}

		_detectedOres.Sort((a, b) => {
			int cmp = a.NearestMetres.CompareTo(b.NearestMetres);
			return cmp != 0 ? cmp : b.VoxelCount.CompareTo(a.VoxelCount);
		});

		if (_detectedOres.Count > 6) {
			_detectedOres.RemoveRange(6, _detectedOres.Count - 6);
		}
	}

	/// <summary>Resolves a display name for terrain voxel ore index <paramref name="oreIdx"/>.</summary>
	private static string ResolveOreName(int oreIdx) {
		if (!MinableNames.TryGetValue(oreIdx, out string name)) {
			string raw = ((MinableType)oreIdx).ToString();
			name = string.Equals(raw, "GeyserHydrogen", StringComparison.Ordinal)
				? "H2 Geyser"
				: CartridgeFormatting.FormatGasLabel(raw);
			MinableNames[oreIdx] = name;
		}
		return name;
	}

	/// <summary>Updates the preferred height of the detected-ore legend footer strip.</summary>
	private void SetFooterHeight(float height) {
		if (Mathf.Abs(_footerLayout.preferredHeight - height) > 0.5f) {
			UiPrimitives.SetFixedHeight(_footerLayout, height, flexibleWidth: 1f);
		}
	}

	/// <summary>Creates a pooled ore legend chip with element icon and short label.</summary>
	private LegendChip CreateLegendChip() {
		LegendChip chip = new();
		GameObject chipGo = UiPrimitives.CreateChild(
			_colorGridTransform, "OreChip", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
		Image bg = UiPrimitives.ConfigureSlicedImage(chipGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: true);
		Button btn = UiPrimitives.ConfigureButton(chipGo.GetComponent<Button>(), bg, ScreenTheme.RowColors, () => {
			_isolatedOreIndex = _isolatedOreIndex == chip.OreIndex ? -1 : chip.OreIndex;
			Refresh();
		});
		ScreenAudio.Attach(chipGo);
		UiPrimitives.ConfigureHorizontalLayout(
			chipGo.GetComponent<HorizontalLayoutGroup>(), spacing: 5f, padding: new RectOffset(6, 6, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);

		GameObject iconHolder = UiPrimitives.CreateChild(chipGo.transform, "ElementBadge", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(iconHolder.GetComponent<LayoutElement>(), 20f, 20f);

		GameObject fillGo = UiPrimitives.CreateChild(iconHolder.transform, "DiamondFill", typeof(RectTransform), typeof(DiamondFillGraphic));
		UiPrimitives.StretchFull(fillGo.GetComponent<RectTransform>());
		DiamondFillGraphic diamondFill = fillGo.GetComponent<DiamondFillGraphic>();
		diamondFill.raycastTarget = false;

		GameObject iconGo = UiPrimitives.CreateChild(iconHolder.transform, "ElementIcon", typeof(RectTransform), typeof(Image));
		UiPrimitives.StretchFull(iconGo.GetComponent<RectTransform>());
		Image icon = iconGo.GetComponent<Image>();
		icon.preserveAspect = true;
		icon.color = UiTheme.Rgb(230, 232, 236);
		icon.raycastTarget = false;

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(chipGo.transform, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 18f;

		TextMeshProUGUI rangeLbl = UiPrimitives.CreateLabel(chipGo.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		rangeLbl.alignment = TextAlignmentOptions.MidlineRight;
		rangeLbl.enableWordWrapping = false;
		rangeLbl.raycastTarget = false;
		rangeLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

		chip.Root = chipGo;
		chip.Button = btn;
		chip.DiamondFill = diamondFill;
		chip.Icon = icon;
		chip.NameLabel = nameLbl;
		chip.RangeLabel = rangeLbl;
		return chip;
	}
}
