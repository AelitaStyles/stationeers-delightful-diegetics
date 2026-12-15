// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// UIKit screen adapter for vanilla <see cref="ConfigCartridge"/> Tablet Cartridges.
/// Pins device identity hashes (Ref ID, Prefab Hash, Name Hash) with Hex/Dec toggle,
/// adds All / Read-Write / Read-Only register filters, and supports target HOLD freeze.
/// </summary>
internal sealed class ConfigCartridgeAdapter : CartridgeScreenAdapter {
	/// <summary>Filter mode for the logic register list.</summary>
	private enum FilterMode {
		All,
		Writable,
		ReadOnly
	}

	/// <summary>UI row widgets for a single device logic register.</summary>
	private sealed class LogicRow {
		public GameObject Root;
		public TextMeshProUGUI AccessTag;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI ValueLabel;
	}

	/// <summary>Immutable snapshot of one logic register reading.</summary>
	private readonly struct RegisterEntry {
		public readonly string Name;
		public readonly string ValueText;
		public readonly bool Writable;

		public RegisterEntry(string name, string valueText, bool writable) {
			Name = name;
			ValueText = valueText;
			Writable = writable;
		}
	}

	private readonly ConfigCartridge _config;
	private readonly List<RegisterEntry> _allRegisters = new();
	private readonly List<RegisterEntry> _filteredRegisters = new();
	private readonly List<LogicRow> _rowPool = new();

	private TextMeshProUGUI _headerTitle;
	private Button _holdButton;

	private GameObject _identityRow;
	private TextMeshProUGUI _refIdValue;
	private TextMeshProUGUI _prefabHashValue;
	private TextMeshProUGUI _nameHashValue;

	private GameObject _filterBar;
	private Button _allTab;
	private Button _rwTab;
	private Button _roTab;
	private Button _hexButton;

	private RectTransform _listContent;
	private TextMeshProUGUI _emptyLabel;
	private Device _lastDevice;

	private bool _held;
	private bool _useHex = true;
	private FilterMode _filter = FilterMode.All;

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
		(_headerTitle, _, _holdButton) = CartridgeUiHelpers.CreateHeader(content, "CONFIG", ToggleHold);

		// Pinned identity hash strip.
		_identityRow = ScreenBuilder.CreateRow(content, "IdentityStrip", height: 38f, spacing: 5f);
		_refIdValue = CartridgeUiHelpers.CreateStatCard(_identityRow.transform, "Ref ID", "-", height: 38f);
		_prefabHashValue = CartridgeUiHelpers.CreateStatCard(_identityRow.transform, "Prefab Hash", "-", height: 38f);
		_nameHashValue = CartridgeUiHelpers.CreateStatCard(_identityRow.transform, "Name Hash", "-", height: 38f);

		// Filter + Hex/Dec toggle bar.
		_filterBar = ScreenBuilder.CreateRow(content, "ConfigToolbar", height: 22f, spacing: 4f);
		_allTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "All", () => SetFilter(FilterMode.All));
		_rwTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "Read/Write", () => SetFilter(FilterMode.Writable));
		_roTab = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "Read-Only", () => SetFilter(FilterMode.ReadOnly));
		_hexButton = CartridgeUiHelpers.CreateCompactButton(_filterBar.transform, "HEX", ToggleHex, width: 44f);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollView = scrollRect;
		_listContent = listContent;

		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "Aim at a device", fontSize: 13f, height: 48f);
		UpdateToolbarVisuals();
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_config == null) {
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
			if (ScrollView != null) {
				ScrollView.verticalNormalizedPosition = 1f;
			}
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

		for (int i = 0; i < EnumCollections.LogicTypes.Length; i++) {
			LogicType logicType = EnumCollections.LogicTypes.Values[i];
			if (logicType == LogicType.ReferenceId || logicType == LogicType.PrefabHash || logicType == LogicType.NameHash) {
				continue;
			}
			if (!device.CanLogicRead(logicType)) {
				continue;
			}
			_allRegisters.Add(new RegisterEntry(
				EnumCollections.LogicTypes.Names[i],
				CartridgeFormatting.FormatLogicValue(device.GetLogicValue(logicType)),
				device.CanLogicWrite(logicType)
			));
		}

		_allRegisters.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>Renders filtered logic rows from the cached snapshot in decimal or hexadecimal format.</summary>
	private void RenderSnapshot() {
		if (!_snapHasDevice) {
			_headerTitle.text = "CONFIG";
			_identityRow.SetActive(false);
			_filterBar.SetActive(false);
			_emptyLabel.gameObject.SetActive(true);
			_emptyLabel.text = "Aim at a device";
			HideAllRows();
			return;
		}

		_headerTitle.text = _snapName;
		_identityRow.SetActive(true);
		_filterBar.SetActive(true);

		_refIdValue.text = _useHex ? $"${_snapRefId:X}" : _snapRefId.ToString();
		_prefabHashValue.text = _useHex ? $"${_snapPrefabHash:X}" : _snapPrefabHash.ToString();
		_nameHashValue.text = _useHex ? $"${_snapNameHash:X}" : _snapNameHash.ToString();

		_filteredRegisters.Clear();
		for (int i = 0; i < _allRegisters.Count; i++) {
			RegisterEntry entry = _allRegisters[i];
			bool include = _filter switch {
				FilterMode.Writable => entry.Writable,
				FilterMode.ReadOnly => !entry.Writable,
				_ => true
			};
			if (include) {
				_filteredRegisters.Add(entry);
			}
		}

		bool isEmpty = _filteredRegisters.Count == 0;
		_emptyLabel.gameObject.SetActive(isEmpty);
		if (isEmpty) {
			_emptyLabel.text = _filter == FilterMode.All ? "No readable registers" : "No matching registers";
			HideAllRows();
			return;
		}

		while (_rowPool.Count < _filteredRegisters.Count) {
			_rowPool.Add(CreateLogicRow());
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			LogicRow row = _rowPool[i];
			if (i >= _filteredRegisters.Count) {
				row.Root.SetActive(false);
				continue;
			}
			RegisterEntry entry = _filteredRegisters[i];
			row.Root.SetActive(true);
			row.AccessTag.text = entry.Writable ? "RW" : "RO";
			row.AccessTag.color = entry.Writable ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
			row.NameLabel.text = entry.Name;
			row.ValueLabel.text = entry.ValueText;
			row.ValueLabel.color = ScreenTheme.TextPrimary;
		}
	}

	/// <summary>Toggles reading freeze so the player can inspect a device's logic values after looking away.</summary>
	private void ToggleHold() {
		_held = !_held;
		CartridgeUiHelpers.SetHoldState(_holdButton, _held);
		if (!_held) {
			CaptureSnapshot();
			RenderSnapshot();
		}
	}

	/// <summary>Switches the active logic row filter (All / Writable / Non-Zero).</summary>
	private void SetFilter(FilterMode mode) {
		_filter = mode;
		if (ScrollView != null) {
			ScrollView.verticalNormalizedPosition = 1f;
		}
		UpdateToolbarVisuals();
		RenderSnapshot();
	}

	/// <summary>Toggles numeric logic display between decimal and hexadecimal formatting.</summary>
	private void ToggleHex() {
		_useHex = !_useHex;
		UpdateToolbarVisuals();
		RenderSnapshot();
	}

	/// <summary>Updates filter and hex toolbar button highlight states.</summary>
	private void UpdateToolbarVisuals() {
		CartridgeUiHelpers.SetSegmentedActive(_allTab, _filter == FilterMode.All);
		CartridgeUiHelpers.SetSegmentedActive(_rwTab, _filter == FilterMode.Writable);
		CartridgeUiHelpers.SetSegmentedActive(_roTab, _filter == FilterMode.ReadOnly);
		ScreenButtonBuilder.SetLabel(_hexButton, _useHex ? "HEX" : "DEC");
	}

	/// <summary>Deactivates all pooled logic rows before repopulating.</summary>
	private void HideAllRows() {
		for (int i = 0; i < _rowPool.Count; i++) {
			_rowPool[i].Root.SetActive(false);
		}
	}

	/// <summary>Creates a pooled logic key/value row widget.</summary>
	private LogicRow CreateLogicRow() {
		GameObject rowGo = UiPrimitives.CreateChild(
			_listContent, "LogicRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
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

		return new LogicRow {
			Root = rowGo,
			AccessTag = tagLbl,
			NameLabel = nameLbl,
			ValueLabel = valLbl
		};
	}
}
