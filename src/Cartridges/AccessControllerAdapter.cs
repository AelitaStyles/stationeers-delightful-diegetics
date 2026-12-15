// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// UIKit screen adapter for vanilla <see cref="AccessController"/> Tablet Cartridges.
/// Renders the full interactive keycard colour matrix so players can select colours by click
/// or scroll wheel, see granted keys directly on the grid, and grant/revoke access in-UI.
/// </summary>
internal sealed class AccessControllerAdapter : CartridgeScreenAdapter {
	/// <summary>Interactive access-key colour swatch tile on the 3x4 grid.</summary>
	private sealed class SwatchTile {
		public int Index;
		public int Bit;
		public Image Border;
		public GameObject GrantedMark;
	}

	private static readonly Color UnselectedBorder = new(0.22f, 0.25f, 0.30f, 0.90f);
	private static readonly Color SelectedBorder = UiTheme.Rgb(246, 93, 24);
	private static readonly Color GrantedBorder = UiTheme.Rgb(228, 232, 238);

	private readonly AccessController _access;
	private readonly List<SwatchTile> _tiles = new();

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _statusBadge;

	private Image _selectedSwatch;
	private TextMeshProUGUI _selectedColorName;
	private Button _applyButton;
	private TextMeshProUGUI _idleHint;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public AccessControllerAdapter(AccessController cartridge) : base(cartridge) {
		_access = cartridge;
	}

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(_headerTitle, _statusBadge, _) = CartridgeUiHelpers.CreateHeader(content, "ACCESS");

		// Main well: full interactive keycard swatch matrix (always populated).
		GameObject gridWell = ScreenLayoutBuilder.CreateWell(
			content, "PaletteWell", verticalLayout: true, padding: 10, spacing: 6f);

		GameObject gridGo = UiPrimitives.CreateChild(
			gridWell.transform, "SwatchGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
		GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(46f, 42f);
		grid.spacing = new Vector2(6f, 6f);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 6;
		grid.childAlignment = TextAnchor.MiddleCenter;
		LayoutElement gridLe = gridGo.GetComponent<LayoutElement>();
		gridLe.flexibleWidth = 1f;
		gridLe.flexibleHeight = 1f;

		List<ColorSwatch> customColors = GameManager.Instance != null ? GameManager.Instance.CustomColors : null;
		if (customColors != null) {
			for (int i = 0; i < customColors.Count; i++) {
				ColorSwatch swatch = customColors[i];
				int idx = swatch.Index;
				GameObject tileGo = UiPrimitives.CreateChild(
					gridGo.transform, $"Swatch_{idx}", typeof(RectTransform), typeof(Image), typeof(Button));
				Image border = UiPrimitives.ConfigureSlicedImage(tileGo.GetComponent<Image>(), ScreenAssets.FlatFill, UnselectedBorder, raycastTarget: true);
				Button btn = tileGo.GetComponent<Button>();
				btn.targetGraphic = border;
				btn.transition = Selectable.Transition.None;
				btn.onClick.AddListener(() => SelectColor(idx));
				ScreenAudio.Attach(tileGo);

				UiPrimitives.CreateStretchedImage(
					tileGo.transform, "Fill", ScreenAssets.FlatFill, swatch.Color,
					raycastTarget: false, sliced: true, offsetMin: new Vector2(3f, 3f), offsetMax: new Vector2(-3f, -3f));

				// Subtle corner pip indicating granted access (remains visible even when selected).
				GameObject markGo = UiPrimitives.CreateChild(
					tileGo.transform, "GrantedMark", typeof(RectTransform), typeof(Image));
				RectTransform markRt = markGo.GetComponent<RectTransform>();
				markRt.anchorMin = new Vector2(1f, 1f);
				markRt.anchorMax = new Vector2(1f, 1f);
				markRt.pivot = new Vector2(1f, 1f);
				markRt.anchoredPosition = new Vector2(-5f, -5f);
				markRt.sizeDelta = new Vector2(7f, 7f);
				UiPrimitives.ConfigureSlicedImage(markGo.GetComponent<Image>(), ScreenAssets.FlatFill, GrantedBorder, raycastTarget: false);
				markGo.SetActive(false);

				_tiles.Add(new SwatchTile {
					Index = idx,
					Bit = swatch.Bit,
					Border = border,
					GrantedMark = markGo
				});
			}
		}

		// Bottom action bar: prev/next, active colour readout, and Grant/Revoke action button.
		GameObject actionWell = UiPrimitives.CreateChild(
			content, "ActionWell", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(actionWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			actionWell.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(8, 8, 6, 6), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(actionWell.GetComponent<LayoutElement>(), 44f, flexibleWidth: 1f);

		CartridgeUiHelpers.CreateCompactButton(actionWell.transform, "<", () => _access?.OnTabletScrollDown(), width: 28f, height: 30f, fontSize: 13f);
		CartridgeUiHelpers.CreateCompactButton(actionWell.transform, ">", () => _access?.OnTabletScrollUp(), width: 28f, height: 30f, fontSize: 13f);

		GameObject swatchFrame = UiPrimitives.CreateChild(
			actionWell.transform, "SelectedSwatch", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(swatchFrame.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.PanelBorder, raycastTarget: false);
		UiPrimitives.SetFixedSize(swatchFrame.GetComponent<LayoutElement>(), 24f, 24f);
		_selectedSwatch = UiPrimitives.CreateStretchedImage(
			swatchFrame.transform, "Fill", ScreenAssets.FlatFill, Color.white,
			raycastTarget: false, sliced: true, offsetMin: new Vector2(2f, 2f), offsetMax: new Vector2(-2f, -2f));

		_selectedColorName = UiPrimitives.CreateLabel(actionWell.transform, "White", 13f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_selectedColorName.enableWordWrapping = false;
		_selectedColorName.overflowMode = TextOverflowModes.Ellipsis;
		_selectedColorName.raycastTarget = false;
		LayoutElement nameLe = _selectedColorName.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 24f;

		_applyButton = CartridgeUiHelpers.CreateCompactButton(
			actionWell.transform, "Grant", OnApplyAccess, width: 96f, height: 30f, fontSize: 11f, variant: ScreenVariant.Neutral);
		_applyButton.gameObject.SetActive(false);

		_idleHint = UiPrimitives.CreateLabel(actionWell.transform, "Aim at device", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		_idleHint.alignment = TextAlignmentOptions.MidlineRight;
		_idleHint.enableWordWrapping = false;
		_idleHint.raycastTarget = false;
		LayoutElement hintLe = _idleHint.gameObject.AddComponent<LayoutElement>();
		hintLe.preferredHeight = 24f;
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_access == null) {
			return;
		}

		int selectedIdx = _access._selectedColor;
		ColorSwatch selected = GameManager.GetColorSwatch(selectedIdx);
		if (selected != null) {
			_selectedSwatch.color = selected.Color;
			_selectedColorName.text = selected.DisplayName ?? "Key";
		}

		Thing target = _access.ScannedThing;
		int grantedCount = 0;

		for (int i = 0; i < _tiles.Count; i++) {
			SwatchTile tile = _tiles[i];
			bool isSelected = tile.Index == selectedIdx;
			bool isGranted = target != null && target.HasAccess(tile.Bit);
			if (isGranted) {
				grantedCount++;
			}
			tile.GrantedMark.SetActive(isGranted);
			tile.Border.color = isSelected ? SelectedBorder : (isGranted ? GrantedBorder : UnselectedBorder);
		}

		if (target == null) {
			_headerTitle.text = "ACCESS";
			_statusBadge.gameObject.SetActive(false);
			_applyButton.gameObject.SetActive(false);
			_idleHint.gameObject.SetActive(true);
			return;
		}

		_headerTitle.text = (target.DisplayName ?? target.PrefabName ?? "DEVICE").ToUpperInvariant();
		_statusBadge.gameObject.SetActive(true);
		_statusBadge.text = grantedCount == 0
			? "OPEN ACCESS"
			: (grantedCount == 1 ? "1 KEY" : $"{grantedCount} KEYS");
		_statusBadge.color = ScreenTheme.TextMuted;

		bool hasSelected = target.HasAccess(_access._selectedColorBit);
		_idleHint.gameObject.SetActive(false);
		_applyButton.gameObject.SetActive(true);
		ScreenButtonBuilder.SetLabel(_applyButton, hasSelected ? "Revoke" : "Grant");
		ScreenButtonBuilder.SetVariant(_applyButton, hasSelected ? ScreenVariant.Light : ScreenVariant.Neutral);
	}

	/// <summary>Updates the selected access key colour index and refreshes the swatch highlight.</summary>
	private void SelectColor(int index) {
		if (_access == null) {
			return;
		}
		_access._selectedColor = index;
		_access.RefreshColor();
		if (_access.Tablet != null && _access.Tablet.OnOff && _access.Tablet.Powered) {
			_access.Tablet.PlaySound(Tablet.ScrollUpHash);
		}
		Refresh();
	}

	/// <summary>Applies the chosen access key colour to the targeted lockable structure.</summary>
	private void OnApplyAccess() {
		Thing target = _access?.ScannedThing;
		if (target == null) {
			return;
		}
		_access.OnTabletScanned(target);
		Refresh();
	}
}
