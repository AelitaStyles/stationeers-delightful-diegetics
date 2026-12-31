// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using Stationeers.ScreenKit;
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
	private readonly DeepMinerCartridge _deepMiner;
	private readonly StringBuilder _minablesBuilder = new();
	private readonly List<(string Name, string Value)> _parsedLines = new();

	private DeepMinerView _view;
	private Vector3Int _lastCoords = new(int.MinValue, int.MinValue, int.MinValue);

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public DeepMinerCartridgeAdapter(DeepMinerCartridge cartridge) : base(cartridge) {
		_deepMiner = cartridge;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.25f;

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		_view = new DeepMinerView(content);
		ScrollView = _view.ScrollRect;
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_deepMiner == null || _view == null) {
			return;
		}

		Vector3Int pos = _deepMiner.GetLocation().RoundToInt();
		if (pos == _lastCoords) {
			return;
		}
		_lastCoords = pos;

		string regionName = CartridgeUiHelpers.ResolveRegionName(pos);
		EvaluateMinablesTooltip(_deepMiner, _minablesBuilder);
		CartridgeFormatting.ParseDeepMinerLines(_minablesBuilder.ToString(), _parsedLines);

		_view.Render(pos, regionName, _parsedLines);
	}

	private static void EvaluateMinablesTooltip(DeepMinerCartridge deepMiner, StringBuilder builder) {
		builder.Clear();
		List<DeepMinablesGenerationData> minables = WorldSetting.Current?.Data?.DeepMinablesData;
		if (minables == null) {
			return;
		}

		for (int i = 0; i < minables.Count; i++) {
			DeepMinablesGenerationData entry = minables[i];
			if (entry != null && entry.Evaluate(deepMiner)) {
				entry.ReagentAction?.ToolTip(builder, 0);
				return;
			}
		}
	}
}

/// <summary>Pooled UI row widgets for a single deep-minable ore deposit entry.</summary>
internal sealed class DeepMinerOreRow {
	public GameObject Root;
	public Image Icon;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI YieldLabel;

	/// <summary>Creates a new deep-miner ore row under <paramref name="parent"/>.</summary>
	public static DeepMinerOreRow Create(Transform parent) {
		GameObject rowGo = UiPrimitives.CreateChild(
			parent, "DeepOreRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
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

		return new DeepMinerOreRow {
			Root = rowGo,
			Icon = icon,
			NameLabel = nameLbl,
			YieldLabel = yieldLbl
		};
	}

	/// <summary>Populates this row with an ore name and formatted yield.</summary>
	public void Bind(string name, string yieldText) {
		Root.SetActive(true);
		Sprite iconSprite = OreElementIcons.GetSpriteByName(name);
		Icon.sprite = iconSprite;
		Icon.gameObject.SetActive(iconSprite != null);
		NameLabel.text = name;
		YieldLabel.text = yieldText;
		YieldLabel.gameObject.SetActive(!string.IsNullOrEmpty(yieldText));
	}
}

/// <summary>UIKit view hierarchy for <see cref="DeepMinerCartridgeAdapter"/>.</summary>
internal sealed class DeepMinerView {
	private readonly List<DeepMinerOreRow> _rowPool = new();
	private readonly TextMeshProUGUI _regionBadge;
	private readonly TextMeshProUGUI _xValue;
	private readonly TextMeshProUGUI _yValue;
	private readonly TextMeshProUGUI _zValue;
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _emptyLabel;

	/// <summary>Scroll view for the deep-minable deposit list.</summary>
	public ScrollRect ScrollRect { get; }

	/// <summary>Builds the Deep Miner screen inside <paramref name="content"/>.</summary>
	public DeepMinerView(RectTransform content) {
		(_, _regionBadge, _) = CartridgeUiHelpers.CreateHeader(content, "DEEP MINER");
		(_xValue, _yValue, _zValue) = CartridgeUiHelpers.CreateHeroCoordsWell(content);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollRect = scrollRect;
		_listContent = listContent;

		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "No deep minables", fontSize: 12.5f, height: 96f);
		_emptyLabel.gameObject.SetActive(false);
	}

	/// <summary>Updates coordinates, region badge, and pooled ore yield rows.</summary>
	public void Render(Vector3Int pos, string regionName, List<(string Name, string Value)> parsedLines) {
		_xValue.text = pos.x.ToString();
		_yValue.text = pos.y.ToString();
		_zValue.text = pos.z.ToString();

		bool showRegion = !string.IsNullOrEmpty(regionName) && !string.Equals(regionName, "None", StringComparison.OrdinalIgnoreCase);
		_regionBadge.gameObject.SetActive(showRegion);
		if (showRegion) {
			_regionBadge.text = regionName;
		}

		_emptyLabel.gameObject.SetActive(parsedLines.Count == 0);
		while (_rowPool.Count < parsedLines.Count) {
			_rowPool.Add(DeepMinerOreRow.Create(_listContent));
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			if (i >= parsedLines.Count) {
				_rowPool[i].Root.SetActive(false);
			} else {
				_rowPool[i].Bind(parsedLines[i].Name, parsedLines[i].Value);
			}
		}
	}
}
