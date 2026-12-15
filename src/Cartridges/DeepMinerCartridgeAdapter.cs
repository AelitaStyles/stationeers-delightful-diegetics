// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// UIKit screen adapter for vanilla <see cref="DeepMinerCartridge"/> Tablet Cartridges.
/// Displays a prominent X/Y/Z world coordinate strip across the top, region in the header,
/// and structured deep-minable deposit rows underneath.
/// </summary>
internal sealed class DeepMinerCartridgeAdapter : CartridgeScreenAdapter {
	/// <summary>UI row widgets for a single deep-minable ore deposit entry.</summary>
	private sealed class OreRow {
		public GameObject Root;
		public Image Icon;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI YieldLabel;
	}

	private readonly DeepMinerCartridge _deepMiner;
	private readonly StringBuilder _minablesBuilder = new();
	private readonly List<(string Name, string Value)> _parsedLines = new();
	private readonly List<OreRow> _rowPool = new();

	private TextMeshProUGUI _regionBadge;
	private TextMeshProUGUI _xValue;
	private TextMeshProUGUI _yValue;
	private TextMeshProUGUI _zValue;

	private RectTransform _listContent;
	private TextMeshProUGUI _emptyLabel;
	private Vector3Int _lastCoords = new(int.MinValue, int.MinValue, int.MinValue);

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public DeepMinerCartridgeAdapter(DeepMinerCartridge cartridge) : base(cartridge) {
		_deepMiner = cartridge;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.25f;

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(_, _regionBadge, _) = CartridgeUiHelpers.CreateHeader(content, "DEEP MINER");
		(_xValue, _yValue, _zValue) = CartridgeUiHelpers.CreateHeroCoordsWell(content);

		// Full-width structured deep-minable deposit list below.
		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollView = scrollRect;
		_listContent = listContent;

		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "No deep minables", fontSize: 12.5f, height: 96f);
		_emptyLabel.gameObject.SetActive(false);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_deepMiner == null) {
			return;
		}

		Vector3Int pos = _deepMiner.GetLocation().RoundToInt();
		if (pos == _lastCoords) {
			return;
		}
		_lastCoords = pos;

		_xValue.text = pos.x.ToString();
		_yValue.text = pos.y.ToString();
		_zValue.text = pos.z.ToString();

		string regionName = CartridgeUiHelpers.ResolveRegionName(pos);
		_minablesBuilder.Clear();
		WorldSetting currentWorld = WorldSetting.Current;
		if (currentWorld?.Data != null) {
			List<DeepMinablesGenerationData> minables = currentWorld.Data.DeepMinablesData;
			if (minables != null) {
				for (int i = 0; i < minables.Count; i++) {
					DeepMinablesGenerationData entry = minables[i];
					if (entry != null && entry.Evaluate(_deepMiner)) {
						entry.ReagentAction?.ToolTip(_minablesBuilder, 0);
						break;
					}
				}
			}
		}

		bool showRegion = !string.IsNullOrEmpty(regionName) && !string.Equals(regionName, "None", StringComparison.OrdinalIgnoreCase);
		_regionBadge.gameObject.SetActive(showRegion);
		if (showRegion) {
			_regionBadge.text = regionName;
		}

		CartridgeFormatting.ParseDeepMinerLines(_minablesBuilder.ToString(), _parsedLines);
		bool isEmpty = _parsedLines.Count == 0;
		_emptyLabel.gameObject.SetActive(isEmpty);

		while (_rowPool.Count < _parsedLines.Count) {
			_rowPool.Add(CreateOreRow());
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			OreRow row = _rowPool[i];
			if (i >= _parsedLines.Count) {
				row.Root.SetActive(false);
				continue;
			}
			var (name, val) = _parsedLines[i];
			row.Root.SetActive(true);
			Sprite iconSprite = OreElementIcons.GetSpriteByName(name);
			row.Icon.sprite = iconSprite;
			row.Icon.gameObject.SetActive(iconSprite != null);
			row.NameLabel.text = name;
			row.YieldLabel.text = val;
			row.YieldLabel.gameObject.SetActive(!string.IsNullOrEmpty(val));
		}
	}

	/// <summary>Creates a pooled deep-miner ore yield row widget.</summary>
	private OreRow CreateOreRow() {
		GameObject rowGo = UiPrimitives.CreateChild(
			_listContent, "DeepOreRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			rowGo.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(10, 10, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		GameObject iconGo = UiPrimitives.CreateChild(rowGo.transform, "ElementIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image icon = iconGo.GetComponent<Image>();
		icon.preserveAspect = true;
		icon.color = ScreenTheme.TextPrimary;
		icon.raycastTarget = false;
		UiPrimitives.SetFixedSize(iconGo.GetComponent<LayoutElement>(), 18f, 18f);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 12.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 20f;

		TextMeshProUGUI yieldLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		yieldLbl.alignment = TextAlignmentOptions.MidlineRight;
		yieldLbl.enableWordWrapping = false;
		yieldLbl.raycastTarget = false;
		yieldLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

		return new OreRow {
			Root = rowGo,
			Icon = icon,
			NameLabel = nameLbl,
			YieldLabel = yieldLbl
		};
	}
}
