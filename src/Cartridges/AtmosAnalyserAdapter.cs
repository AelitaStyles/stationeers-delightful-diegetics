// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using DelightfulDiegetics.Boards;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// UIKit screen adapter for vanilla <see cref="AtmosAnalyser"/> Tablet Cartridges.
/// Provides a landscape 4-card telemetry strip, Mix/Thermal tabs, C/K and %/kPa toggles,
/// target HOLD freeze, flammable gas highlighting, and visual composition bars.
/// </summary>
internal sealed class AtmosAnalyserAdapter : CartridgeScreenAdapter {
	/// <summary>UI row widgets for a single gas species composition bar.</summary>
	private sealed class GasRow {
		public GameObject Root;
		public RectTransform FillBar;
		public Image FillImage;
		public Image Icon;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI MolesLabel;
		public TextMeshProUGUI ShareLabel;
	}

	/// <summary>Frozen gas species telemetry entry captured for HOLD-safe rendering.</summary>
	private readonly struct GasSnapshot {
		public readonly Sprite Icon;
		public readonly string Name;
		public readonly bool Flammable;
		public readonly string MolesText;
		public readonly float Ratio;
		public readonly string PercentText;
		public readonly float PartialPressureKpa;

		public GasSnapshot(
			Sprite icon,
			string name,
			bool flammable,
			string molesText,
			float ratio,
			string percentText,
			float partialPressureKpa
		) {
			Icon = icon;
			Name = name;
			Flammable = flammable;
			MolesText = molesText;
			Ratio = ratio;
			PercentText = percentText;
			PartialPressureKpa = partialPressureKpa;
		}
	}

	private static readonly Color StandardBarColor = new(1f, 1f, 1f, 0.14f);
	private static readonly Color FlammableBarColor = new(0.95f, 0.68f, 0.16f, 0.24f);
	private static readonly Comparison<GasItem> CompareByMolesDescending =
		(a, b) => b.MolesValue.CompareTo(a.MolesValue);
	private static readonly Dictionary<int, string> GasTypeNames = new();

	private readonly AtmosAnalyser _atmos;
	private readonly List<GasItem> _activeItems = new();
	private readonly List<GasSnapshot> _snapshotGases = new();
	private readonly List<GasRow> _rowPool = new();

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _stressBadge;
	private Button _holdButton;

	private Button _mixTab;
	private Button _thermalTab;
	private Button _tempUnitButton;
	private Button _shareUnitButton;

	private TextMeshProUGUI _pressureValue;
	private TextMeshProUGUI _tempValue;
	private TextMeshProUGUI _volumeValue;
	private TextMeshProUGUI _liquidValue;

	private GameObject _mixContainer;
	private RectTransform _listContent;
	private TextMeshProUGUI _emptyLabel;

	private GameObject _thermalContainer;
	private TextMeshProUGUI _convValue;
	private TextMeshProUGUI _radValue;
	private TextMeshProUGUI _latentValue;
	private TextMeshProUGUI _thermalEmptyLabel;

	private bool _held;
	private bool _showThermalTab;
	private bool _useKelvin;
	private bool _showPartialPressure;

	// Frozen snapshot fields so unit/tab switches still work while HOLD is active.
	private string _snapTitle = "ATMOS";
	private bool _snapHasStress;
	private float _snapStressPct;
	private AtmosSeverity _snapStressSeverity;
	private string _snapPressure = "-";
	private float _snapTempKelvin;
	private string _snapTempFallback = "-";
	private string _snapVolume = "-";
	private string _snapLiquid = "-";
	private bool _snapHasAtmosphere;
	private bool _snapHasThermal;
	private string _snapConv = "-";
	private string _snapRad = "-";
	private string _snapLatent = "-";

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public AtmosAnalyserAdapter(AtmosAnalyser cartridge) : base(cartridge) {
		_atmos = cartridge;
	}

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(_headerTitle, _stressBadge, _holdButton) = CartridgeUiHelpers.CreateHeader(content, "ATMOS", ToggleHold);

		// Mode and unit control strip.
		GameObject toolbar = ScreenBuilder.CreateRow(content, "AtmosToolbar", height: 22f, spacing: 4f);
		_mixTab = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "Mix", () => SetTab(false), width: 64f);
		_thermalTab = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "Thermal", () => SetTab(true), width: 76f);

		GameObject flexSpacer = UiPrimitives.CreateChild(toolbar.transform, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		flexSpacer.GetComponent<LayoutElement>().flexibleWidth = 1f;

		_tempUnitButton = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "\u00B0C", ToggleTempUnit, width: 42f);
		_shareUnitButton = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "%", ToggleShareUnit, width: 44f);

		// Landscape 4-card telemetry strip.
		GameObject telemetryRow = ScreenBuilder.CreateRow(content, "TelemetryStrip", height: 42f, spacing: 5f);
		_pressureValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Pressure", "-");
		_tempValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Temp", "-");
		_volumeValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Volume", "-");
		_liquidValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Liquid", "-");

		// Mix view: scrollable composition list with step buttons.
		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollView = scrollRect;
		_listContent = listContent;
		_mixContainer = scrollRect.transform.parent.gameObject;

		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "Vacuum", fontSize: 13f, height: 48f);
		_emptyLabel.gameObject.SetActive(false);

		// Thermal view: dedicated framed well for energy transfer metrics.
		_thermalContainer = ScreenLayoutBuilder.CreateWell(
			content, "ThermalWell", verticalLayout: true, padding: 12, spacing: 8f);
		VerticalLayoutGroup thermLayout = _thermalContainer.GetComponent<VerticalLayoutGroup>();
		thermLayout.childAlignment = TextAnchor.MiddleCenter;

		GameObject thermRow = ScreenBuilder.CreateRow(_thermalContainer.transform, "ThermalCards", height: 56f, spacing: 6f);
		_convValue = CartridgeUiHelpers.CreateStatCard(thermRow.transform, "Convected", "-", height: 56f);
		_radValue = CartridgeUiHelpers.CreateStatCard(thermRow.transform, "Radiated", "-", height: 56f);
		_latentValue = CartridgeUiHelpers.CreateStatCard(thermRow.transform, "Latent", "-", height: 56f);

		_thermalEmptyLabel = ScreenLayoutBuilder.CreateFooterLabel(
			_thermalContainer.transform, "No thermal data", fontSize: 12f, height: 24f);
		_thermalContainer.SetActive(false);

		UpdateToolbarVisuals();
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_atmos == null) {
			return;
		}

		if (!_held) {
			CaptureSnapshot();
		}
		RenderSnapshot();
	}

	/// <summary>Samples the targeted or ambient atmosphere's pressure, temperature, thermal metrics, and gas mix.</summary>
	private void CaptureSnapshot() {
		_snapTitle = string.IsNullOrWhiteSpace(_atmos._selectedText) ? "ATMOS" : _atmos._selectedText;

		Atmosphere atmos = _atmos.ScannedAtmosphere;
		_snapHasAtmosphere = atmos != null;
		_snapHasStress = false;
		if (_atmos._isGasPipe && atmos != null && atmos.Volume.ToDouble() > 0.0001) {
			float ratio = (atmos.TotalVolumeLiquids / atmos.Volume).ToFloat();
			_snapStressSeverity = CartridgeFormatting.ClassifyPipeLiquidStress(ratio, out _snapStressPct);
			_snapHasStress = _snapStressPct >= 0.5f;
		}

		_snapPressure = CleanOrDash(_atmos._pressureValueText);
		_snapTempKelvin = atmos != null ? atmos.Temperature.ToFloat() : 0f;
		_snapTempFallback = CleanOrDash(_atmos._temperatureValueText);
		_snapVolume = CleanOrDash(_atmos._capacityValueText);
		_snapLiquid = CleanOrDash(_atmos._liquidVolumeValueText);

		_snapHasThermal = _atmos._showThermalValues;
		_snapConv = CleanOrDash(_atmos._energyConvectedText);
		_snapRad = CleanOrDash(_atmos._energyRadiatedText);
		_snapLatent = CleanOrDash(_atmos._latentText);

		_activeItems.Clear();
		if (_atmos._gasItems != null) {
			foreach (GasItem item in _atmos._gasItems) {
				if (item != null && item.IsActive) {
					_activeItems.Add(item);
				}
			}
		}
		_activeItems.Sort(CompareByMolesDescending);

		float totalMoles = 0f;
		for (int i = 0; i < _activeItems.Count; i++) {
			totalMoles += Mathf.Max(0f, _activeItems[i].MolesValue);
		}
		float totalPressureKpa = atmos != null ? atmos.PressureGassesAndLiquids.ToFloat() : 0f;
		bool showVolume = atmos != null && atmos.Mode != AtmosphereHelper.AtmosphereMode.World;

		_snapshotGases.Clear();
		for (int i = 0; i < _activeItems.Count; i++) {
			GasItem item = _activeItems[i];
			int gasKey = ResolveGasTypeKey(item);
			string label = ResolveGasLabel(gasKey);
			bool flammable = CartridgeFormatting.IsFlammableGasType((uint)gasKey);
			Sprite sprite = item.GasSymbol != null ? item.GasSymbol.sprite : null;
			float ratio = totalMoles > 0.0001f ? Mathf.Clamp01(item.MolesValue / totalMoles) : 0f;
			string moles = item.Moles ?? string.Empty;
			string molesText = (showVolume && item.VolumeValue > 0f && !string.IsNullOrEmpty(item.Volume))
				? $"{moles} ({item.Volume})"
				: moles;

			_snapshotGases.Add(new GasSnapshot(
				sprite,
				label,
				flammable,
				molesText,
				ratio,
				item.Percent ?? string.Empty,
				totalPressureKpa * ratio
			));
		}
	}

	/// <summary>Applies the cached atmosphere snapshot to the Gas Mix or Thermal tab.</summary>
	private void RenderSnapshot() {
		_headerTitle.text = _snapTitle;
		_stressBadge.gameObject.SetActive(_snapHasStress);
		if (_snapHasStress) {
			_stressBadge.text = $"STRESS {Mathf.RoundToInt(_snapStressPct)}%";
			_stressBadge.color = _snapStressSeverity switch {
				AtmosSeverity.Critical => ScreenTheme.VariantDanger,
				AtmosSeverity.Caution => ScreenTheme.VariantWarning,
				_ => ScreenTheme.TextMuted
			};
		}

		_pressureValue.text = _snapPressure;
		_tempValue.text = _snapTempKelvin > 0.01f
			? CartridgeFormatting.FormatTemperature(_snapTempKelvin, _useKelvin)
			: _snapTempFallback;
		_volumeValue.text = _snapVolume;
		_liquidValue.text = _snapLiquid;

		if (_showThermalTab) {
			_convValue.text = _snapHasThermal ? _snapConv : "-";
			_radValue.text = _snapHasThermal ? _snapRad : "-";
			_latentValue.text = _snapHasThermal ? _snapLatent : "-";
			_thermalEmptyLabel.gameObject.SetActive(!_snapHasThermal);
			return;
		}

		bool isEmpty = _snapshotGases.Count == 0;
		_emptyLabel.gameObject.SetActive(isEmpty);
		if (isEmpty) {
			_emptyLabel.text = _snapHasAtmosphere ? "Vacuum" : "No atmosphere";
		}

		while (_rowPool.Count < _snapshotGases.Count) {
			_rowPool.Add(CreateGasRow());
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			GasRow row = _rowPool[i];
			if (i >= _snapshotGases.Count) {
				row.Root.SetActive(false);
				continue;
			}

			GasSnapshot gas = _snapshotGases[i];
			row.Root.SetActive(true);
			row.FillBar.anchorMax = new Vector2(Mathf.Clamp01(gas.Ratio), 1f);
			row.FillImage.color = gas.Flammable ? FlammableBarColor : StandardBarColor;

			row.Icon.sprite = gas.Icon;
			row.Icon.enabled = gas.Icon != null;

			Color textColor = gas.Flammable ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;
			row.NameLabel.text = gas.Name;
			row.NameLabel.color = textColor;
			row.MolesLabel.text = gas.MolesText;
			row.ShareLabel.text = _showPartialPressure
				? CartridgeFormatting.FormatPartialPressureKpa(gas.PartialPressureKpa)
				: gas.PercentText;
			row.ShareLabel.color = textColor;
		}
	}

	/// <summary>Toggles reading freeze so the player can inspect an atmospheric sample after looking away.</summary>
	private void ToggleHold() {
		_held = !_held;
		CartridgeUiHelpers.SetHoldState(_holdButton, _held);
		if (!_held) {
			CaptureSnapshot();
			RenderSnapshot();
		}
	}

	/// <summary>Switches between the Gas Mix and Thermal tabs.</summary>
	private void SetTab(bool thermal) {
		_showThermalTab = thermal;
		_mixContainer.SetActive(!thermal);
		_thermalContainer.SetActive(thermal);
		UpdateToolbarVisuals();
		RenderSnapshot();
	}

	/// <summary>Toggles temperature readout between Celsius and Kelvin.</summary>
	private void ToggleTempUnit() {
		_useKelvin = !_useKelvin;
		UpdateToolbarVisuals();
		RenderSnapshot();
	}

	/// <summary>Toggles gas species share readout between percentage and raw moles.</summary>
	private void ToggleShareUnit() {
		_showPartialPressure = !_showPartialPressure;
		UpdateToolbarVisuals();
		RenderSnapshot();
	}

	/// <summary>Synchronises toolbar button labels and active highlights with current display toggles.</summary>
	private void UpdateToolbarVisuals() {
		CartridgeUiHelpers.SetSegmentedActive(_mixTab, !_showThermalTab);
		CartridgeUiHelpers.SetSegmentedActive(_thermalTab, _showThermalTab);
		ScreenButtonBuilder.SetLabel(_tempUnitButton, _useKelvin ? "K" : "\u00B0C");
		ScreenButtonBuilder.SetLabel(_shareUnitButton, _showPartialPressure ? "kPa" : "%");
		_shareUnitButton.gameObject.SetActive(!_showThermalTab);
	}

	/// <summary>Resolves a stable integer key for a vanilla <see cref="GasItem"/> entry.</summary>
	private int ResolveGasTypeKey(GasItem item) {
		if (_atmos._moleDisplay != null) {
			foreach (var kvp in _atmos._moleDisplay) {
				if (ReferenceEquals(kvp.Value, item)) {
					return kvp.Key;
				}
			}
		}
		return 0;
	}

	/// <summary>Returns the short chemical formula or name for <paramref name="gasKey"/>.</summary>
	private static string ResolveGasLabel(int gasKey) {
		if (gasKey == 0) {
			return "Gas";
		}
		if (!GasTypeNames.TryGetValue(gasKey, out string name)) {
			name = CartridgeFormatting.FormatGasLabel(((Chemistry.GasType)gasKey).ToString());
			GasTypeNames[gasKey] = name;
		}
		return name;
	}

	/// <summary>Creates a pooled gas-species row with icon, name, bar, and value label.</summary>
	private GasRow CreateGasRow() {
		GameObject rowGo = UiPrimitives.CreateChild(
			_listContent, "GasRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			rowGo.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(6, 8, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		// Proportional fill bar anchored behind row content.
		GameObject fillGo = UiPrimitives.CreateChild(rowGo.transform, "ShareBar", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		fillGo.GetComponent<LayoutElement>().ignoreLayout = true;
		RectTransform fillRt = fillGo.GetComponent<RectTransform>();
		fillRt.anchorMin = Vector2.zero;
		fillRt.anchorMax = new Vector2(0f, 1f);
		fillRt.offsetMin = Vector2.zero;
		fillRt.offsetMax = Vector2.zero;
		Image fillImg = UiPrimitives.ConfigureSlicedImage(fillGo.GetComponent<Image>(), ScreenAssets.FlatFill, StandardBarColor, raycastTarget: false);

		GameObject iconGo = UiPrimitives.CreateChild(rowGo.transform, "Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image icon = iconGo.GetComponent<Image>();
		icon.preserveAspect = true;
		icon.raycastTarget = false;
		UiPrimitives.SetFixedSize(iconGo.GetComponent<LayoutElement>(), 18f, 18f);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 12f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 22f;

		TextMeshProUGUI molesLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 10.5f, ScreenTheme.TextMuted);
		molesLbl.alignment = TextAlignmentOptions.MidlineRight;
		molesLbl.enableWordWrapping = false;
		molesLbl.raycastTarget = false;
		molesLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

		TextMeshProUGUI shareLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 11.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		shareLbl.alignment = TextAlignmentOptions.MidlineRight;
		shareLbl.enableWordWrapping = false;
		shareLbl.raycastTarget = false;
		LayoutElement shareLe = shareLbl.gameObject.AddComponent<LayoutElement>();
		shareLe.minWidth = 48f;
		shareLe.preferredWidth = 54f;
		shareLe.preferredHeight = 22f;

		return new GasRow {
			Root = rowGo,
			FillBar = fillRt,
			FillImage = fillImg,
			Icon = icon,
			NameLabel = nameLbl,
			MolesLabel = molesLbl,
			ShareLabel = shareLbl
		};
	}

	/// <summary>Returns <paramref name="value"/> trimmed, or a dash placeholder when empty.</summary>
	private static string CleanOrDash(string value) {
		return string.IsNullOrWhiteSpace(value) || string.Equals(value, "N/A", StringComparison.OrdinalIgnoreCase)
			? "-"
			: value;
	}
}
