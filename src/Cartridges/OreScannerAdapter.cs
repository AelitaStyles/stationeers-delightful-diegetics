// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Voxel;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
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
	private readonly OreScanner _scanner;
	private readonly OreVeinScanner _veinScanner = new();

	private OreVolumetricScope _scope;
	private OreScannerView _view;

	private Vector3Int _lastScanGrid = new(int.MinValue, int.MinValue, int.MinValue);
	private float _nextVeinQueryTime;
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
		_scope = new OreVolumetricScope();
		_view = new OreScannerView(content, _scope.Texture, OnToggleIsolateOre);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_scanner == null || _view == null) {
			return;
		}

		bool isColor = IsColorScanner(_scanner);
		Vector3 scanPos = _scanner.ScanPosition;
		Vector3Int gridKey = new(Mathf.RoundToInt(scanPos.x), Mathf.RoundToInt(scanPos.y), Mathf.RoundToInt(scanPos.z));
		_view.SetHeader(isColor ? "ORE SCANNER COLOUR" : "ORE SCANNER", $"{gridKey.x}, {gridKey.y}, {gridKey.z}");

		RefreshVeinCacheIfDue(scanPos, gridKey);

		Transform screenTf = _scanner.Tablet != null && _scanner.Tablet.Screen != null
			? _scanner.Tablet.Screen.transform
			: _scanner.Transform;
		_scope.Render(screenTf, _veinScanner.Voxels, OreScanner.OreColors, isColor, _isolatedOreIndex);

		UpdateFooter(isColor);
	}

	/// <inheritdoc />
	public override void Cleanup() {
		_scope?.Cleanup();
		_scope = null;
	}

	private void RefreshVeinCacheIfDue(Vector3 scanPos, Vector3Int gridKey) {
		float now = Time.unscaledTime;
		if (gridKey == _lastScanGrid && now < _nextVeinQueryTime) {
			return;
		}
		_lastScanGrid = gridKey;
		_nextVeinQueryTime = now + 1.0f;
		_veinScanner.QueryCube(_scanner, scanPos);
	}

	private void UpdateFooter(bool isColor) {
		if (_veinScanner.Voxels.Count == 0) {
			_isolatedOreIndex = -1;
			_view.ShowEmpty();
			return;
		}

		if (!isColor) {
			_isolatedOreIndex = -1;
			float proximity = Mathf.Clamp01(1f - (_veinScanner.NearestAnyMetres / 15f));
			_view.ShowBasicSignal(Mathf.Max(0.08f, proximity), CartridgeFormatting.FormatDistanceMetres(_veinScanner.NearestAnyMetres));
			return;
		}

		if (_isolatedOreIndex > 0 && !_veinScanner.ContainsDetectedOre(_isolatedOreIndex)) {
			_isolatedOreIndex = -1;
		}
		_view.ShowColorLegend(_veinScanner.DetectedOres, OreScanner.OreColors, _isolatedOreIndex);
	}

	private void OnToggleIsolateOre(int oreIndex) {
		_isolatedOreIndex = _isolatedOreIndex == oreIndex ? -1 : oreIndex;
		Refresh();
	}

	private static bool IsColorScanner(OreScanner scanner) {
		if (scanner.Type == OreScanner.ScannerType.Advanced) {
			return true;
		}
		string prefab = scanner.PrefabName;
		return !string.IsNullOrEmpty(prefab) && prefab.IndexOf("Color", StringComparison.OrdinalIgnoreCase) >= 0;
	}
}

/// <summary>Flat 4-vertex diamond polygon aligned to the interior of Signage's chemical element icons.</summary>
internal sealed class OreDiamondFillGraphic : MaskableGraphic {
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

/// <summary>Minimal 2D vector crosshair and range reticle overlaid on the volumetric ore scope.</summary>
internal sealed class OreScopeReticleGraphic : MaskableGraphic {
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

		float gap = minDim * 0.06f;
		float arm = minDim * 0.14f;
		VectorMeshHelpers.AddLine(vh, new Vector2(c.x - arm, c.y), new Vector2(c.x - gap, c.y), 1.4f, CenterTickColor);
		VectorMeshHelpers.AddLine(vh, new Vector2(c.x + gap, c.y), new Vector2(c.x + arm, c.y), 1.4f, CenterTickColor);
		VectorMeshHelpers.AddLine(vh, new Vector2(c.x, c.y - arm), new Vector2(c.x, c.y - gap), 1.4f, CenterTickColor);
		VectorMeshHelpers.AddLine(vh, new Vector2(c.x, c.y + gap), new Vector2(c.x, c.y + arm), 1.4f, CenterTickColor);
	}
}

/// <summary>Builds pooled <see cref="OreLegendChip"/> UI hierarchies.</summary>
internal static class OreLegendChipBuilder {
	/// <summary>Creates a pooled ore legend chip under <paramref name="parent"/>.</summary>
	public static OreLegendChip Create(Transform parent, Action<int> onToggleIsolate) {
		OreLegendChip chip = new();
		GameObject chipGo = UiPrimitives.CreateChild(
			parent, "OreChip", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
		Image bg = UiPrimitives.ConfigureSlicedImage(chipGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: true);
		Button btn = UiPrimitives.ConfigureButton(chipGo.GetComponent<Button>(), bg, ScreenTheme.RowColors, () => onToggleIsolate(chip.OreIndex));
		ScreenAudio.Attach(chipGo);
		UiPrimitives.ConfigureHorizontalLayout(
			chipGo.GetComponent<HorizontalLayoutGroup>(), spacing: 5f, padding: new RectOffset(6, 6, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);

		GameObject iconHolder = UiPrimitives.CreateChild(chipGo.transform, "ElementBadge", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(iconHolder.GetComponent<LayoutElement>(), 20f, 20f);

		GameObject fillGo = UiPrimitives.CreateChild(iconHolder.transform, "DiamondFill", typeof(RectTransform), typeof(OreDiamondFillGraphic));
		UiPrimitives.StretchFull(fillGo.GetComponent<RectTransform>());
		OreDiamondFillGraphic diamondFill = fillGo.GetComponent<OreDiamondFillGraphic>();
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

/// <summary>Interactive detected-ore legend chip below the volumetric scope.</summary>
internal sealed class OreLegendChip {
	private static readonly Color SelectedRangeColor = UiTheme.Rgb(58, 62, 70);
	private static readonly Dictionary<int, string> MinableNames = new();

	public GameObject Root;
	public Button Button;
	public OreDiamondFillGraphic DiamondFill;
	public Image Icon;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI RangeLabel;
	public int OreIndex;
	public bool IsBound;
	public bool BoundSelected;

	/// <summary>Binds this chip to <paramref name="info"/>.</summary>
	public void Bind(DetectedOreInfo info, Color32[] palette, bool selected) {
		Root.SetActive(true);
		OreIndex = info.OreIndex;
		Color rawOreColor = palette != null && info.OreIndex < palette.Length
			? (Color)palette[info.OreIndex]
			: ScreenTheme.RowFill;
		Color fillColor = new(rawOreColor.r * 0.55f, rawOreColor.g * 0.55f, rawOreColor.b * 0.55f, 1f);
		DiamondFill.color = fillColor;

		float luma = 0.2126f * fillColor.r + 0.7152f * fillColor.g + 0.0722f * fillColor.b;
		Sprite chemSprite = OreElementIcons.GetSprite((MinableType)info.OreIndex);
		Icon.sprite = chemSprite;
		Icon.color = luma > 0.40f ? ScreenTheme.TextDark : UiTheme.Rgb(230, 232, 236);
		Icon.enabled = chemSprite != null;
		NameLabel.text = ResolveOreName(info.OreIndex);
		RangeLabel.text = $"{Mathf.Max(1, Mathf.RoundToInt(info.NearestMetres))}m";

		if (!IsBound || BoundSelected != selected) {
			Button.colors = selected
				? ScreenTheme.InteractiveColors(ScreenVariant.Light)
				: ScreenTheme.RowColors;
			IsBound = true;
			BoundSelected = selected;
		}
		NameLabel.color = selected ? ScreenTheme.TextDark : ScreenTheme.TextPrimary;
		RangeLabel.color = selected ? SelectedRangeColor : ScreenTheme.TextMuted;
	}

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
}

/// <summary>Builds the static UIKit layout widgets for <see cref="OreScannerView"/>.</summary>
internal static class OreScannerLayout {
	/// <summary>Creates the framed volumetric scope well and reticle overlay.</summary>
	public static void BuildScopeWell(RectTransform content, Texture2D scopeTexture) {
		GameObject scopeWell = UiPrimitives.CreateChild(
			content, "ScopeWell", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(scopeWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		LayoutElement scopeLe = scopeWell.GetComponent<LayoutElement>();
		scopeLe.flexibleWidth = 1f;
		scopeLe.flexibleHeight = 1f;

		GameObject rawGo = UiPrimitives.CreateChild(scopeWell.transform, "VolumetricCloud", typeof(RectTransform), typeof(RawImage));
		RectTransform rawRt = UiPrimitives.StretchFull(rawGo.GetComponent<RectTransform>());
		rawRt.offsetMin = new Vector2(3f, 3f);
		rawRt.offsetMax = new Vector2(-3f, -3f);
		RawImage scopeImage = rawGo.GetComponent<RawImage>();
		scopeImage.texture = scopeTexture;
		scopeImage.raycastTarget = false;

		GameObject reticleGo = UiPrimitives.CreateChild(scopeWell.transform, "Reticle", typeof(RectTransform), typeof(OreScopeReticleGraphic));
		UiPrimitives.StretchFull(reticleGo.GetComponent<RectTransform>());
		reticleGo.GetComponent<OreScopeReticleGraphic>().raycastTarget = false;
	}

	/// <summary>Creates the bottom telemetry/legend footer container.</summary>
	public static GameObject BuildFooterWell(RectTransform content, out LayoutElement footerLayout) {
		GameObject footerWell = UiPrimitives.CreateChild(
			content, "ScannerFooter", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(footerWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			footerWell.GetComponent<VerticalLayoutGroup>(), spacing: 4f, padding: new RectOffset(8, 8, 6, 6), alignment: TextAnchor.MiddleCenter);
		footerLayout = footerWell.GetComponent<LayoutElement>();
		UiPrimitives.SetFixedHeight(footerLayout, 38f, flexibleWidth: 1f);
		return footerWell;
	}

	/// <summary>Creates the empty-state footer row.</summary>
	public static GameObject BuildEmptyRow(Transform parent) {
		GameObject row = UiPrimitives.CreateChild(parent, "EmptyRow", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(row.GetComponent<LayoutElement>(), 22f, flexibleWidth: 1f);
		UiPrimitives.CreateCenteredLabel(row.transform, "No veins in range", 12f, ScreenTheme.TextMuted, style: FontStyles.Bold);
		return row;
	}

	/// <summary>Creates the basic monochrome scanner proximity bar row.</summary>
	public static (GameObject Row, ScreenGauge Gauge, TextMeshProUGUI RangeLabel) BuildBasicSignalRow(Transform parent) {
		GameObject row = ScreenBuilder.CreateRow(parent, "BasicSignalRow", height: 22f, spacing: 10f);
		TextMeshProUGUI sigCaption = UiPrimitives.CreateLabel(row.transform, "Nearest Vein", 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		sigCaption.enableWordWrapping = false;
		sigCaption.raycastTarget = false;
		sigCaption.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

		ScreenGauge gauge = ScreenDisplayBuilder.CreateGauge(
			row.transform, initialValue: 0f, variant: ScreenVariant.Light, vertical: false, thickness: 10f);

		TextMeshProUGUI rangeLbl = UiPrimitives.CreateLabel(row.transform, "-", 13f, ScreenTheme.TextPrimary, FontStyles.Bold);
		rangeLbl.alignment = TextAlignmentOptions.MidlineRight;
		rangeLbl.enableWordWrapping = false;
		rangeLbl.raycastTarget = false;
		LayoutElement rangeLe = rangeLbl.gameObject.AddComponent<LayoutElement>();
		rangeLe.minWidth = 38f;
		rangeLe.preferredHeight = 22f;
		row.SetActive(false);
		return (row, gauge, rangeLbl);
	}

	/// <summary>Creates the 3-column colour ore filter grid container.</summary>
	public static (GameObject Go, GridLayoutGroup Grid, RectTransform Rect) BuildColorGrid(Transform parent) {
		GameObject gridGo = UiPrimitives.CreateChild(
			parent, "ColorGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
		GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
		RectTransform rect = gridGo.GetComponent<RectTransform>();
		grid.cellSize = new Vector2(134f, 24f);
		grid.spacing = new Vector2(6f, 4f);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 3;
		grid.childAlignment = TextAnchor.MiddleLeft;
		gridGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
		gridGo.SetActive(false);
		return (gridGo, grid, rect);
	}
}

/// <summary>UIKit view hierarchy for <see cref="OreScannerAdapter"/>.</summary>
internal sealed class OreScannerView {
	private readonly List<OreLegendChip> _legendPool = new();
	private readonly Action<int> _onToggleIsolate;
	private readonly TextMeshProUGUI _headerTitle;
	private readonly TextMeshProUGUI _coordsBadge;
	private readonly LayoutElement _footerLayout;
	private readonly GameObject _emptyStateRow;
	private readonly GameObject _basicSignalRow;
	private readonly ScreenGauge _signalGauge;
	private readonly TextMeshProUGUI _basicRangeLabel;
	private readonly GameObject _colorGridGo;
	private readonly GridLayoutGroup _colorGrid;
	private readonly RectTransform _colorGridRect;

	/// <summary>Builds the Ore Scanner screen inside <paramref name="content"/>.</summary>
	public OreScannerView(RectTransform content, Texture2D scopeTexture, Action<int> onToggleIsolate) {
		_onToggleIsolate = onToggleIsolate;
		(_headerTitle, _coordsBadge, _) = CartridgeUiHelpers.CreateHeader(content, "ORE SCANNER");
		_coordsBadge.gameObject.SetActive(true);

		OreScannerLayout.BuildScopeWell(content, scopeTexture);

		GameObject footerWell = OreScannerLayout.BuildFooterWell(content, out _footerLayout);
		_emptyStateRow = OreScannerLayout.BuildEmptyRow(footerWell.transform);
		(_basicSignalRow, _signalGauge, _basicRangeLabel) = OreScannerLayout.BuildBasicSignalRow(footerWell.transform);
		(_colorGridGo, _colorGrid, _colorGridRect) = OreScannerLayout.BuildColorGrid(footerWell.transform);
	}

	/// <summary>Updates header title and coordinate badge.</summary>
	public void SetHeader(string title, string coordsText) {
		_headerTitle.text = title;
		_coordsBadge.text = coordsText;
	}

	/// <summary>Displays the empty footer when no ore veins are in range.</summary>
	public void ShowEmpty() {
		SetFooterHeight(38f);
		_emptyStateRow.SetActive(true);
		_basicSignalRow.SetActive(false);
		_colorGridGo.SetActive(false);
	}

	/// <summary>Displays the basic monochrome scanner proximity bar.</summary>
	public void ShowBasicSignal(float gaugeValue, string rangeText) {
		SetFooterHeight(38f);
		_emptyStateRow.SetActive(false);
		_colorGridGo.SetActive(false);
		_basicSignalRow.SetActive(true);
		_signalGauge.SetValue(gaugeValue);
		_basicRangeLabel.text = rangeText;
	}

	/// <summary>Displays the interactive 3-column ore filter grid for Colour Ore Scanners.</summary>
	public void ShowColorLegend(IReadOnlyList<DetectedOreInfo> detectedOres, Color32[] palette, int isolatedOreIndex) {
		SetFooterHeight(detectedOres.Count > 3 ? 66f : 38f);
		_emptyStateRow.SetActive(false);
		_basicSignalRow.SetActive(false);
		_colorGridGo.SetActive(true);

		if (_colorGridRect != null && _colorGridRect.rect.width > 120f) {
			float colWidth = Mathf.Floor((_colorGridRect.rect.width - 12f) / 3f);
			_colorGrid.cellSize = new Vector2(Mathf.Max(90f, colWidth), 24f);
		}

		while (_legendPool.Count < detectedOres.Count) {
			_legendPool.Add(OreLegendChipBuilder.Create(_colorGridGo.transform, _onToggleIsolate));
		}

		for (int i = 0; i < _legendPool.Count; i++) {
			if (i >= detectedOres.Count) {
				_legendPool[i].Root.SetActive(false);
			} else {
				DetectedOreInfo info = detectedOres[i];
				_legendPool[i].Bind(info, palette, isolatedOreIndex == info.OreIndex);
			}
		}
	}

	private void SetFooterHeight(float height) {
		if (Mathf.Abs(_footerLayout.preferredHeight - height) > 0.5f) {
			UiPrimitives.SetFixedHeight(_footerLayout, height, flexibleWidth: 1f);
		}
	}
}
