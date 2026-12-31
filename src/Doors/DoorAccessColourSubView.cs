// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Doors;

/// <summary>One colour swatch tile inside <see cref="DoorAccessColourSubView"/>.</summary>
internal sealed class DoorAccessSwatchTile {
	public int Bit;
	public Image Border;
	public GameObject GrantedMark;
}

/// <summary>
/// Compact 4-column vanilla keycard colour swatch selector shown inside a portrait door display
/// so players can grant or revoke vanilla colour-card access directly on the door.
/// </summary>
internal sealed class DoorAccessColourSubView {
	internal static readonly Color UnselectedBorder = new(0.22f, 0.25f, 0.30f, 0.90f);
	internal static readonly Color GrantedBorder = UiTheme.Rgb(246, 248, 252);

	private readonly Door _door;
	private readonly Action _onStateChanged;
	private readonly GameObject _root;
	private readonly Button _clearBtn;
	private readonly List<DoorAccessSwatchTile> _tiles;

	/// <summary>Constructs the keycard colour picker inside <paramref name="parent"/>.</summary>
	public DoorAccessColourSubView(
		RectTransform parent,
		Door door,
		Action onClose,
		Action onStateChanged
	) {
		_door = door;
		_onStateChanged = onStateChanged;

		_root = DoorUiFactory.CreatePageRoot(parent, "DoorAccessColorsPage", spacing: 6f);
		DoorUiFactory.CreateDoorHeader(_root.transform, "KEYS");
		_tiles = DoorAccessColourGridBuilder.BuildGrid(_root.transform, OnSwatchClicked);

		GameObject spacer = UiPrimitives.CreateChild(_root.transform, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		ScreenLayoutBuilder.SetFlexibleLayout(spacer.GetComponent<LayoutElement>(), 1f, 1f);

		_clearBtn = ScreenButtonBuilder.Create(_root.transform, "CLEAR", OnClearAllClicked, height: 38f, variant: ScreenVariant.Neutral);
		ScreenButtonBuilder.Create(_root.transform, "BACK", onClose, height: 44f, variant: ScreenVariant.Neutral);
		_root.SetActive(false);
	}

	/// <summary>Counts how many vanilla keycard colour bits are currently granted on <paramref name="door"/>.</summary>
	public static int CountGrantedKeys(Door door) {
		List<ColorSwatch> swatches = GameManager.Instance != null ? GameManager.Instance.CustomColors : null;
		if (swatches == null || !ThingLifetime.IsAlive(door)) {
			return 0;
		}
		int count = 0;
		for (int i = 0; i < swatches.Count; i++) {
			if (swatches[i] != null && door.HasAccess(swatches[i].Bit)) {
				count++;
			}
		}
		return count;
	}

	/// <summary>Shows or hides the colour picker sub-view root.</summary>
	public void SetActive(bool active) => _root.SetActive(active);

	/// <summary>Updates swatch granted highlights and summary text from live door access state.</summary>
	public void Refresh() {
		if (!ThingLifetime.IsAlive(_door)) {
			return;
		}
		int granted = 0;
		for (int i = 0; i < _tiles.Count; i++) {
			DoorAccessSwatchTile tile = _tiles[i];
			bool has = _door.HasAccess(tile.Bit);
			if (has) {
				granted++;
			}
			tile.Border.color = has ? GrantedBorder : UnselectedBorder;
			tile.GrantedMark.SetActive(has);
		}
		_clearBtn.interactable = granted > 0;
	}

	private void OnSwatchClicked(int bit) {
		if (!ThingLifetime.IsAlive(_door) || !_door.HasAccessState) {
			return;
		}
		if (_door.HasAccess(bit)) {
			_door.RemoveAccess(bit);
		} else {
			_door.GiveAccess(bit);
		}
		Refresh();
		_onStateChanged?.Invoke();
	}

	private void OnClearAllClicked() {
		if (!ThingLifetime.IsAlive(_door) || !_door.HasAccessState) {
			return;
		}
		for (int i = 0; i < _tiles.Count; i++) {
			int bit = _tiles[i].Bit;
			if (_door.HasAccess(bit)) {
				_door.RemoveAccess(bit);
			}
		}
		Refresh();
		_onStateChanged?.Invoke();
	}
}

/// <summary>Builds the 4-column swatch tile grid for <see cref="DoorAccessColourSubView"/>.</summary>
internal static class DoorAccessColourGridBuilder {
	/// <summary>Builds the 4-column keycard colour swatch grid under <paramref name="parent"/>.</summary>
	public static List<DoorAccessSwatchTile> BuildGrid(Transform parent, Action<int> onSwatchClicked) {
		List<DoorAccessSwatchTile> tiles = new();
		GameObject gridGo = UiPrimitives.CreateChild(
			parent, "DoorSwatchGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
		GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(36f, 36f);
		grid.spacing = new Vector2(6f, 6f);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 4;
		grid.childAlignment = TextAnchor.UpperCenter;
		UiPrimitives.SetFixedHeight(gridGo.GetComponent<LayoutElement>(), 168f, flexibleWidth: 1f);

		List<ColorSwatch> swatches = GameManager.Instance != null ? GameManager.Instance.CustomColors : null;
		if (swatches == null) {
			return tiles;
		}
		for (int i = 0; i < swatches.Count; i++) {
			ColorSwatch swatch = swatches[i];
			if (swatch != null) {
				tiles.Add(CreateTile(gridGo.transform, swatch, onSwatchClicked));
			}
		}
		return tiles;
	}

	private static DoorAccessSwatchTile CreateTile(Transform parent, ColorSwatch swatch, Action<int> onSwatchClicked) {
		int bit = swatch.Bit;
		GameObject tileGo = UiPrimitives.CreateChild(
			parent, $"KeySwatch_{swatch.DisplayName}", typeof(RectTransform), typeof(Image), typeof(Button));
		Image border = UiPrimitives.ConfigureSlicedImage(tileGo.GetComponent<Image>(), ScreenAssets.FlatFill, DoorAccessColourSubView.UnselectedBorder);
		UiPrimitives.ConfigureButton(tileGo.GetComponent<Button>(), border, ColorBlock.defaultColorBlock, () => onSwatchClicked(bit));
		ScreenAudio.Attach(tileGo);

		Image fill = UiPrimitives.CreateStretchedImage(
			tileGo.transform, "Fill", ScreenAssets.FlatFill, swatch.Color, raycastTarget: false,
			offsetMin: new Vector2(3f, 3f), offsetMax: new Vector2(-3f, -3f));
		fill.type = Image.Type.Simple;

		GameObject mark = UiPrimitives.CreateChild(tileGo.transform, "GrantedDot", typeof(RectTransform), typeof(Image));
		RectTransform markRt = mark.GetComponent<RectTransform>();
		markRt.anchorMin = new Vector2(0.5f, 0.5f);
		markRt.anchorMax = new Vector2(0.5f, 0.5f);
		markRt.pivot = new Vector2(0.5f, 0.5f);
		markRt.sizeDelta = new Vector2(10f, 10f);
		Color dotCol = ScreenTheme.GetContrastTextColor(swatch.Color);
		UiPrimitives.ConfigureSlicedImage(mark.GetComponent<Image>(), ScreenAssets.FlatFill, dotCol, raycastTarget: false);
		mark.SetActive(false);

		return new DoorAccessSwatchTile { Bit = bit, Border = border, GrantedMark = mark };
	}
}
