// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Filter mode for the Config Cartridge logic register list.</summary>
internal enum ConfigRegisterFilter {
	All,
	Writable,
	ReadOnly
}

/// <summary>Immutable snapshot of one logic register reading.</summary>
internal readonly struct ConfigRegisterEntry {
	public readonly string Name;
	public readonly string ValueText;
	public readonly bool Writable;

	public ConfigRegisterEntry(string name, string valueText, bool writable) {
		Name = name;
		ValueText = valueText;
		Writable = writable;
	}
}

/// <summary>
/// UIKit screen adapter for vanilla <see cref="ConfigCartridge"/> Tablet Cartridges.
/// Pins device identity hashes (Ref ID, Prefab Hash, Name Hash) with Hex/Dec toggle,
/// adds All / Read-Write / Read-Only register filters, and supports target HOLD freeze.
/// </summary>
internal sealed class ConfigCartridgeAdapter : CartridgeScreenAdapter {
	private readonly ConfigCartridge _config;
	private readonly List<ConfigRegisterEntry> _allRegisters = new();
	private readonly List<ConfigRegisterEntry> _filteredRegisters = new();

	private ConfigCartridgeView _view;
	private Device _lastDevice;

	private bool _held;
	private bool _useHex = true;
	private ConfigRegisterFilter _filter = ConfigRegisterFilter.All;

	private bool _snapHasDevice;
	private string _snapName = "CONFIG";
	private long _snapRefId;
	private int _snapPrefabHash;
	private int _snapNameHash;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public ConfigCartridgeAdapter(ConfigCartridge cartridge) : base(cartridge) {
		_config = cartridge;
	}

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		_view = new ConfigCartridgeView(
			content,
			onToggleHold: ToggleHold,
			onSetFilter: SetFilter,
			onToggleHex: ToggleHex
		);
		ScrollView = _view.ScrollRect;
		_view.UpdateToolbarVisuals(_filter, _useHex);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_config == null || _view == null) {
			return;
		}

		if (!_held) {
			CaptureSnapshot();
		}
		RenderSnapshot();
	}

	/// <summary>Samples the targeted device's readable logic types, values, and prefab hash.</summary>
	private void CaptureSnapshot() {
		Device device = _config.ScannedDevice;
		if (device != _lastDevice) {
			_lastDevice = device;
			_view.ResetScroll();
		}

		_allRegisters.Clear();
		if (device == null) {
			_snapHasDevice = false;
			return;
		}

		_snapHasDevice = true;
		_snapName = (device.DisplayName ?? device.PrefabName ?? "DEVICE").ToUpperInvariant();
		_snapRefId = device.ReferenceId;
		_snapPrefabHash = device.PrefabHash;
		_snapNameHash = device.GetNameHash();
		CollectReadableRegisters(device, _allRegisters);
	}

	private static void CollectReadableRegisters(Device device, List<ConfigRegisterEntry> destination) {
		for (int i = 0; i < EnumCollections.LogicTypes.Length; i++) {
			LogicType logicType = EnumCollections.LogicTypes.Values[i];
			if (IsIdentityLogicType(logicType) || !device.CanLogicRead(logicType)) {
				continue;
			}
			destination.Add(new ConfigRegisterEntry(
				EnumCollections.LogicTypes.Names[i],
				CartridgeFormatting.FormatLogicValue(device.GetLogicValue(logicType)),
				device.CanLogicWrite(logicType)
			));
		}

		destination.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
	}

	private static bool IsIdentityLogicType(LogicType logicType) =>
		logicType is LogicType.ReferenceId or LogicType.PrefabHash or LogicType.NameHash;

	/// <summary>Renders filtered logic rows from the cached snapshot in decimal or hexadecimal format.</summary>
	private void RenderSnapshot() {
		if (!_snapHasDevice) {
			_view.ShowIdle();
			return;
		}

		string refId = _useHex ? $"${_snapRefId:X}" : _snapRefId.ToString();
		string prefabHash = _useHex ? $"${_snapPrefabHash:X}" : _snapPrefabHash.ToString();
		string nameHash = _useHex ? $"${_snapNameHash:X}" : _snapNameHash.ToString();

		PopulateFilteredRegisters();
		_view.ShowDevice(_snapName, refId, prefabHash, nameHash, _filteredRegisters, _filter == ConfigRegisterFilter.All);
	}

	private void PopulateFilteredRegisters() {
		_filteredRegisters.Clear();
		for (int i = 0; i < _allRegisters.Count; i++) {
			ConfigRegisterEntry entry = _allRegisters[i];
			if (MatchesFilter(entry)) {
				_filteredRegisters.Add(entry);
			}
		}
	}

	private bool MatchesFilter(ConfigRegisterEntry entry) => _filter switch {
		ConfigRegisterFilter.Writable => entry.Writable,
		ConfigRegisterFilter.ReadOnly => !entry.Writable,
		_ => true
	};

	/// <summary>Toggles reading freeze so the player can inspect a device's logic values after looking away.</summary>
	private void ToggleHold() {
		_held = !_held;
		_view.SetHoldState(_held);
		if (!_held) {
			CaptureSnapshot();
			RenderSnapshot();
		}
	}

	/// <summary>Switches the active logic row filter (All / Writable / Read-Only).</summary>
	private void SetFilter(ConfigRegisterFilter mode) {
		_filter = mode;
		_view.ResetScroll();
		_view.UpdateToolbarVisuals(_filter, _useHex);
		RenderSnapshot();
	}

	/// <summary>Toggles numeric logic display between decimal and hexadecimal formatting.</summary>
	private void ToggleHex() {
		_useHex = !_useHex;
		_view.UpdateToolbarVisuals(_filter, _useHex);
		RenderSnapshot();
	}
}

/// <summary>Pooled UI row widgets for a single device logic register.</summary>
internal sealed class ConfigLogicRow {
	public GameObject Root;
	public TextMeshProUGUI AccessTag;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI ValueLabel;

	/// <summary>Creates a new logic register row under <paramref name="parent"/>.</summary>
	public static ConfigLogicRow Create(Transform parent) {
		GameObject rowGo = UiPrimitives.CreateChild(
			parent, "LogicRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			rowGo.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(6, 8, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 22f, flexibleWidth: 1f);

		TextMeshProUGUI tagLbl = UiPrimitives.CreateLabel(rowGo.transform, "RO", 9.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		tagLbl.alignment = TextAlignmentOptions.Center;
		tagLbl.enableWordWrapping = false;
		tagLbl.raycastTarget = false;
		LayoutElement tagLe = tagLbl.gameObject.AddComponent<LayoutElement>();
		tagLe.minWidth = 22f;
		tagLe.preferredWidth = 22f;
		tagLe.preferredHeight = 18f;

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 12f, ScreenTheme.TextMuted);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 18f;

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 12f, ScreenTheme.TextPrimary, FontStyles.Bold);
		valLbl.alignment = TextAlignmentOptions.MidlineRight;
		valLbl.enableWordWrapping = false;
		valLbl.raycastTarget = false;
		valLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

		return new ConfigLogicRow {
			Root = rowGo,
			AccessTag = tagLbl,
			NameLabel = nameLbl,
			ValueLabel = valLbl
		};
	}

	/// <summary>Populates this row with <paramref name="entry"/>.</summary>
	public void Bind(ConfigRegisterEntry entry) {
		Root.SetActive(true);
		AccessTag.text = entry.Writable ? "RW" : "RO";
		AccessTag.color = entry.Writable ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
		NameLabel.text = entry.Name;
		ValueLabel.text = entry.ValueText;
		ValueLabel.color = ScreenTheme.TextPrimary;
	}
}

/// <summary>UIKit view hierarchy for <see cref="ConfigCartridgeAdapter"/>.</summary>
internal sealed class ConfigCartridgeView {
	private readonly List<ConfigLogicRow> _rowPool = new();
	private readonly TextMeshProUGUI _headerTitle;
	private readonly Button _holdButton;
	private readonly GameObject _identityRow;
	private readonly TextMeshProUGUI _refIdValue;
	private readonly TextMeshProUGUI _prefabHashValue;
	private readonly TextMeshProUGUI _nameHashValue;
	private readonly GameObject _filterBar;
	private readonly Button _allTab;
	private readonly Button _rwTab;
	private readonly Button _roTab;
	private readonly Button _hexButton;
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _emptyLabel;

	/// <summary>Scroll view for the register list.</summary>
	public ScrollRect ScrollRect { get; }

	/// <summary>Builds the Config Cartridge screen inside <paramref name="content"/>.</summary>
	public ConfigCartridgeView(
		RectTransform content,
		Action onToggleHold,
		Action<ConfigRegisterFilter> onSetFilter,
		Action onToggleHex
	) {
		(_headerTitle, _, _holdButton) = CartridgeUiHelpers.CreateHeader(content, "CONFIG", onToggleHold);

		_identityRow = ScreenBuilder.CreateRow(content, "IdentityStrip", height: 38f, spacing: 5f);
		_refIdValue = CartridgeUiHelpers.CreateStatCard(_identityRow.transform, "Ref ID", "-", height: 38f);
		_prefabHashValue = CartridgeUiHelpers.CreateStatCard(_identityRow.transform, "Prefab Hash", "-", height: 38f);
		_nameHashValue = CartridgeUiHelpers.CreateStatCard(_identityRow.transform, "Name Hash", "-", height: 38f);

		_filterBar = ScreenBuilder.CreateRow(content, "ConfigToolbar", height: 22f, spacing: 4f);
		_allTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "All", () => onSetFilter(ConfigRegisterFilter.All));
		_rwTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "Read/Write", () => onSetFilter(ConfigRegisterFilter.Writable));
		_roTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "Read-Only", () => onSetFilter(ConfigRegisterFilter.ReadOnly));
		_hexButton = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "HEX", onToggleHex, width: 44f);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollRect = scrollRect;
		_listContent = listContent;
		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "Aim at a device", fontSize: 13f, height: 48f);
	}

	/// <summary>Scrolls the register list back to the top.</summary>
	public void ResetScroll() {
		if (ScrollRect != null) {
			ScrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Updates the HOLD/LIVE button visual state.</summary>
	public void SetHoldState(bool held) => CartridgeUiHelpers.SetHoldState(_holdButton, held);

	/// <summary>Updates filter and hex toolbar button highlight states.</summary>
	public void UpdateToolbarVisuals(ConfigRegisterFilter filter, bool useHex) {
		CartridgeUiHelpers.SetSegmentedActive(_allTab, filter == ConfigRegisterFilter.All);
		CartridgeUiHelpers.SetSegmentedActive(_rwTab, filter == ConfigRegisterFilter.Writable);
		CartridgeUiHelpers.SetSegmentedActive(_roTab, filter == ConfigRegisterFilter.ReadOnly);
		ScreenButtonBuilder.SetLabel(_hexButton, useHex ? "HEX" : "DEC");
	}

	/// <summary>Shows the idle prompt when no device is targeted.</summary>
	public void ShowIdle() {
		_headerTitle.text = "CONFIG";
		_identityRow.SetActive(false);
		_filterBar.SetActive(false);
		_emptyLabel.gameObject.SetActive(true);
		_emptyLabel.text = "Aim at a device";
		HideAllRows();
	}

	/// <summary>Renders device identity hashes and the filtered register list.</summary>
	public void ShowDevice(
		string name,
		string refId,
		string prefabHash,
		string nameHash,
		List<ConfigRegisterEntry> rows,
		bool isAllFilter
	) {
		_headerTitle.text = name;
		_identityRow.SetActive(true);
		_filterBar.SetActive(true);

		_refIdValue.text = refId;
		_prefabHashValue.text = prefabHash;
		_nameHashValue.text = nameHash;

		if (rows.Count == 0) {
			_emptyLabel.gameObject.SetActive(true);
			_emptyLabel.text = isAllFilter ? "No readable registers" : "No matching registers";
			HideAllRows();
			return;
		}

		_emptyLabel.gameObject.SetActive(false);
		RenderRows(rows);
	}

	private void RenderRows(List<ConfigRegisterEntry> rows) {
		while (_rowPool.Count < rows.Count) {
			_rowPool.Add(ConfigLogicRow.Create(_listContent));
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			if (i >= rows.Count) {
				_rowPool[i].Root.SetActive(false);
			} else {
				_rowPool[i].Bind(rows[i]);
			}
		}
	}

	private void HideAllRows() {
		for (int i = 0; i < _rowPool.Count; i++) {
			_rowPool[i].Root.SetActive(false);
		}
	}
}
