// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.ScreenKit;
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
	private readonly AccessController _access;
	private AccessControllerView _view;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public AccessControllerAdapter(AccessController cartridge) : base(cartridge) {
		_access = cartridge;
	}

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		List<ColorSwatch> customColors = GameManager.Instance != null ? GameManager.Instance.CustomColors : null;
		_view = new AccessControllerView(
			content,
			customColors,
			onSelectColor: SelectColor,
			onScrollDown: () => _access?.OnTabletScrollDown(),
			onScrollUp: () => _access?.OnTabletScrollUp(),
			onApplyAccess: OnApplyAccess
		);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_access == null || _view == null) {
			return;
		}

		int selectedIdx = _access._selectedColor;
		ColorSwatch selected = GameManager.GetColorSwatch(selectedIdx);
		if (selected != null) {
			_view.SetSelectedSwatch(selected.Color, selected.DisplayName ?? "Key");
		}

		Thing target = _access.ScannedThing;
		int grantedCount = _view.UpdateTiles(selectedIdx, target != null ? target.HasAccess : null);
		if (target == null) {
			_view.ShowIdle();
			return;
		}

		string title = (target.DisplayName ?? target.PrefabName ?? "DEVICE").ToUpperInvariant();
		bool hasSelected = target.HasAccess(_access._selectedColorBit);
		_view.ShowTarget(title, grantedCount, hasSelected);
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

/// <summary>Interactive 6-column keycard colour swatch grid for <see cref="AccessControllerView"/>.</summary>
internal sealed class AccessSwatchGrid {
	/// <summary>UI widget references for a single keycard colour swatch tile.</summary>
	private sealed class SwatchTile {
		public int Index;
		public int Bit;
		public Image Border;
		public GameObject GrantedMark;
	}

	private static readonly Color UnselectedBorder = new(0.22f, 0.25f, 0.30f, 0.90f);
	private static readonly Color SelectedBorder = UiTheme.Rgb(246, 93, 24);
	private static readonly Color GrantedBorder = UiTheme.Rgb(228, 232, 238);

	private readonly List<SwatchTile> _tiles = new();

	/// <summary>Creates the interactive colour swatch grid under <paramref name="parent"/>.</summary>
	public AccessSwatchGrid(Transform parent, List<ColorSwatch> customColors, Action<int> onSelectColor) {
		GameObject gridGo = UiPrimitives.CreateChild(
			parent, "SwatchGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
		GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(46f, 42f);
		grid.spacing = new Vector2(6f, 6f);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 6;
		grid.childAlignment = TextAnchor.MiddleCenter;
		LayoutElement gridLe = gridGo.GetComponent<LayoutElement>();
		gridLe.flexibleWidth = 1f;
		gridLe.flexibleHeight = 1f;

		if (customColors == null) {
			return;
		}

		for (int i = 0; i < customColors.Count; i++) {
			_tiles.Add(CreateTile(gridGo.transform, customColors[i], onSelectColor));
		}
	}

	/// <summary>Updates border highlights and granted pips across all swatches and returns the granted count.</summary>
	public int UpdateTiles(int selectedIdx, Func<int, bool> isBitGranted) {
		int grantedCount = 0;
		for (int i = 0; i < _tiles.Count; i++) {
			SwatchTile tile = _tiles[i];
			bool isSelected = tile.Index == selectedIdx;
			bool isGranted = isBitGranted != null && isBitGranted(tile.Bit);
			if (isGranted) {
				grantedCount++;
			}
			tile.GrantedMark.SetActive(isGranted);
			tile.Border.color = GetBorderColor(isSelected, isGranted);
		}
		return grantedCount;
	}

	private static SwatchTile CreateTile(Transform parent, ColorSwatch swatch, Action<int> onSelectColor) {
		int idx = swatch.Index;
		GameObject tileGo = UiPrimitives.CreateChild(
			parent, $"Swatch_{idx}", typeof(RectTransform), typeof(Image), typeof(Button));
		Image border = UiPrimitives.ConfigureSlicedImage(
			tileGo.GetComponent<Image>(), ScreenAssets.FlatFill, UnselectedBorder, raycastTarget: true);
		Button btn = tileGo.GetComponent<Button>();
		btn.targetGraphic = border;
		btn.transition = Selectable.Transition.None;
		btn.onClick.AddListener(() => onSelectColor(idx));
		ScreenAudio.Attach(tileGo);

		UiPrimitives.CreateStretchedImage(
			tileGo.transform, "Fill", ScreenAssets.FlatFill, swatch.Color,
			raycastTarget: false, sliced: true, offsetMin: new Vector2(3f, 3f), offsetMax: new Vector2(-3f, -3f));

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

		return new SwatchTile {
			Index = idx,
			Bit = swatch.Bit,
			Border = border,
			GrantedMark = markGo
		};
	}

	private static Color GetBorderColor(bool isSelected, bool isGranted) {
		if (isSelected) return SelectedBorder;
		return isGranted ? GrantedBorder : UnselectedBorder;
	}
}

/// <summary>Builds the bottom action bar widgets for <see cref="AccessControllerView"/>.</summary>
internal static class AccessActionBarBuilder {
	/// <summary>Creates the prev/next, selected swatch, and Grant/Revoke action bar.</summary>
	public static (Image Swatch, TextMeshProUGUI ColorName, Button ApplyBtn, TextMeshProUGUI IdleHint) Build(
		RectTransform content,
		Action onScrollDown,
		Action onScrollUp,
		Action onApplyAccess
	) {
		GameObject actionWell = UiPrimitives.CreateChild(
			content, "ActionWell", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(actionWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			actionWell.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(8, 8, 6, 6), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(actionWell.GetComponent<LayoutElement>(), 44f, flexibleWidth: 1f);

		CartridgeUiHelpers.CreateCompactButton(actionWell.transform, "<", onScrollDown, width: 28f, height: 30f, fontSize: 13f);
		CartridgeUiHelpers.CreateCompactButton(actionWell.transform, ">", onScrollUp, width: 28f, height: 30f, fontSize: 13f);

		GameObject swatchFrame = UiPrimitives.CreateChild(
			actionWell.transform, "SelectedSwatch", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(swatchFrame.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.PanelBorder, raycastTarget: false);
		UiPrimitives.SetFixedSize(swatchFrame.GetComponent<LayoutElement>(), 24f, 24f);
		Image selectedSwatch = UiPrimitives.CreateStretchedImage(
			swatchFrame.transform, "Fill", ScreenAssets.FlatFill, Color.white,
			raycastTarget: false, sliced: true, offsetMin: new Vector2(2f, 2f), offsetMax: new Vector2(-2f, -2f));

		TextMeshProUGUI selectedColorName = UiPrimitives.CreateLabel(actionWell.transform, "White", 13f, ScreenTheme.TextPrimary, FontStyles.Bold);
		selectedColorName.enableWordWrapping = false;
		selectedColorName.overflowMode = TextOverflowModes.Ellipsis;
		selectedColorName.raycastTarget = false;
		LayoutElement nameLe = selectedColorName.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 24f;

		Button applyButton = CartridgeUiHelpers.CreateCompactButton(
			actionWell.transform, "Grant", onApplyAccess, width: 96f, height: 30f, fontSize: 11f, variant: ScreenVariant.Neutral);
		applyButton.gameObject.SetActive(false);

		TextMeshProUGUI idleHint = UiPrimitives.CreateLabel(actionWell.transform, "Aim at device", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		idleHint.alignment = TextAlignmentOptions.MidlineRight;
		idleHint.enableWordWrapping = false;
		idleHint.raycastTarget = false;
		idleHint.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;

		return (selectedSwatch, selectedColorName, applyButton, idleHint);
	}
}

/// <summary>UIKit view hierarchy for <see cref="AccessControllerAdapter"/>.</summary>
internal sealed class AccessControllerView {
	private readonly TextMeshProUGUI _headerTitle;
	private readonly TextMeshProUGUI _statusBadge;
	private readonly AccessSwatchGrid _grid;
	private readonly Image _selectedSwatch;
	private readonly TextMeshProUGUI _selectedColorName;
	private readonly Button _applyButton;
	private readonly TextMeshProUGUI _idleHint;

	/// <summary>Builds the Access Controller tablet screen inside <paramref name="content"/>.</summary>
	public AccessControllerView(
		RectTransform content,
		List<ColorSwatch> customColors,
		Action<int> onSelectColor,
		Action onScrollDown,
		Action onScrollUp,
		Action onApplyAccess
	) {
		(_headerTitle, _statusBadge, _) = CartridgeUiHelpers.CreateHeader(content, "ACCESS");

		GameObject gridWell = ScreenLayoutBuilder.CreateWell(
			content, "PaletteWell", verticalLayout: true, padding: 10, spacing: 6f);
		_grid = new AccessSwatchGrid(gridWell.transform, customColors, onSelectColor);

		(_selectedSwatch, _selectedColorName, _applyButton, _idleHint) =
			AccessActionBarBuilder.Build(content, onScrollDown, onScrollUp, onApplyAccess);
	}

	/// <summary>Updates the bottom-bar selected key colour swatch and name.</summary>
	public void SetSelectedSwatch(Color color, string displayName) {
		_selectedSwatch.color = color;
		_selectedColorName.text = displayName;
	}

	/// <summary>Refreshes all grid tiles and returns the number of granted keys.</summary>
	public int UpdateTiles(int selectedIdx, Func<int, bool> isBitGranted) =>
		_grid.UpdateTiles(selectedIdx, isBitGranted);

	/// <summary>Switches the header and action bar to idle (no scanned target) mode.</summary>
	public void ShowIdle() {
		_headerTitle.text = "ACCESS";
		_statusBadge.gameObject.SetActive(false);
		_applyButton.gameObject.SetActive(false);
		_idleHint.gameObject.SetActive(true);
	}

	/// <summary>Displays the scanned device title, key count badge, and Grant/Revoke action button.</summary>
	public void ShowTarget(string title, int grantedCount, bool hasSelected) {
		_headerTitle.text = title;
		_statusBadge.gameObject.SetActive(true);
		_statusBadge.text = FormatKeyCount(grantedCount);
		_statusBadge.color = ScreenTheme.TextMuted;

		_idleHint.gameObject.SetActive(false);
		_applyButton.gameObject.SetActive(true);
		ScreenButtonBuilder.SetLabel(_applyButton, hasSelected ? "Revoke" : "Grant");
		ScreenButtonBuilder.SetVariant(_applyButton, hasSelected ? ScreenVariant.Light : ScreenVariant.Neutral);
	}

	private static string FormatKeyCount(int grantedCount) {
		if (grantedCount == 0) return "OPEN ACCESS";
		return grantedCount == 1 ? "1 KEY" : $"{grantedCount} KEYS";
	}
}
