// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using DelightfulDiegetics.Boards;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Frozen gas species telemetry entry captured for HOLD-safe rendering.</summary>
internal readonly struct AtmosGasSnapshot {
	public readonly Sprite Icon;
	public readonly string Name;
	public readonly bool Flammable;
	public readonly string MolesText;
	public readonly float Ratio;
	public readonly string PercentText;
	public readonly float PartialPressureKpa;

	public AtmosGasSnapshot(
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

/// <summary>Frozen snapshot of Atmos Analyser telemetry so unit/tab toggles work while HOLD is active.</summary>
internal sealed class AtmosTelemetrySnapshot {
	public string Title = "ATMOS";
	public bool HasStress;
	public float StressPct;
	public AtmosSeverity StressSeverity;
	public string Pressure = "-";
	public float TempKelvin;
	public string TempFallback = "-";
	public string Volume = "-";
	public string Liquid = "-";
	public bool HasAtmosphere;
	public bool HasThermal;
	public string Conv = "-";
	public string Rad = "-";
	public string Latent = "-";
	public readonly List<AtmosGasSnapshot> Gases = new();
}

/// <summary>Samples live telemetry from an <see cref="AtmosAnalyser"/> into an <see cref="AtmosTelemetrySnapshot"/>.</summary>
internal static class AtmosTelemetrySampler {
	private static readonly Comparison<GasItem> CompareByMolesDescending =
		(a, b) => b.MolesValue.CompareTo(a.MolesValue);
	private static readonly Dictionary<int, string> GasTypeNames = new();

	/// <summary>Captures pressure, temperature, thermal transfer, and gas mix into <paramref name="snap"/>.</summary>
	public static void Capture(AtmosAnalyser atmosCart, List<GasItem> activeScratch, AtmosTelemetrySnapshot snap) {
		snap.Title = string.IsNullOrWhiteSpace(atmosCart._selectedText) ? "ATMOS" : atmosCart._selectedText;
		Atmosphere atmos = atmosCart.ScannedAtmosphere;
		snap.HasAtmosphere = atmos != null;
		CapturePipeStress(atmosCart, atmos, snap);

		snap.Pressure = CleanOrDash(atmosCart._pressureValueText);
		snap.TempKelvin = atmos != null ? atmos.Temperature.ToFloat() : 0f;
		snap.TempFallback = CleanOrDash(atmosCart._temperatureValueText);
		snap.Volume = CleanOrDash(atmosCart._capacityValueText);
		snap.Liquid = CleanOrDash(atmosCart._liquidVolumeValueText);

		snap.HasThermal = atmosCart._showThermalValues;
		snap.Conv = CleanOrDash(atmosCart._energyConvectedText);
		snap.Rad = CleanOrDash(atmosCart._energyRadiatedText);
		snap.Latent = CleanOrDash(atmosCart._latentText);

		CaptureGasMix(atmosCart, atmos, activeScratch, snap);
	}

	private static void CapturePipeStress(AtmosAnalyser atmosCart, Atmosphere atmos, AtmosTelemetrySnapshot snap) {
		snap.HasStress = false;
		if (!atmosCart._isGasPipe || atmos == null || atmos.Volume.ToDouble() <= 0.0001) {
			return;
		}
		float ratio = (atmos.TotalVolumeLiquids / atmos.Volume).ToFloat();
		snap.StressSeverity = CartridgeFormatting.ClassifyPipeLiquidStress(ratio, out snap.StressPct);
		snap.HasStress = snap.StressPct >= 0.5f;
	}

	private static void CaptureGasMix(
		AtmosAnalyser atmosCart,
		Atmosphere atmos,
		List<GasItem> activeItems,
		AtmosTelemetrySnapshot snap
	) {
		activeItems.Clear();
		if (atmosCart._gasItems != null) {
			foreach (GasItem item in atmosCart._gasItems.Where(g => g != null && g.IsActive)) {
				activeItems.Add(item);
			}
		}
		activeItems.Sort(CompareByMolesDescending);

		float totalMoles = SumActiveMoles(activeItems);
		float totalPressureKpa = atmos != null ? atmos.PressureGassesAndLiquids.ToFloat() : 0f;
		bool showVolume = atmos != null && atmos.Mode != AtmosphereHelper.AtmosphereMode.World;

		snap.Gases.Clear();
		for (int i = 0; i < activeItems.Count; i++) {
			snap.Gases.Add(BuildGasSnapshot(atmosCart, activeItems[i], totalMoles, totalPressureKpa, showVolume));
		}
	}

	private static float SumActiveMoles(List<GasItem> activeItems) {
		float total = 0f;
		for (int i = 0; i < activeItems.Count; i++) {
			total += Mathf.Max(0f, activeItems[i].MolesValue);
		}
		return total;
	}

	private static AtmosGasSnapshot BuildGasSnapshot(
		AtmosAnalyser atmosCart,
		GasItem item,
		float totalMoles,
		float totalPressureKpa,
		bool showVolume
	) {
		int gasKey = ResolveGasTypeKey(atmosCart, item);
		string label = ResolveGasLabel(gasKey);
		bool flammable = CartridgeFormatting.IsFlammableGasType((uint)gasKey);
		Sprite sprite = item.GasSymbol != null ? item.GasSymbol.sprite : null;
		float ratio = totalMoles > 0.0001f ? Mathf.Clamp01(item.MolesValue / totalMoles) : 0f;
		string moles = item.Moles ?? string.Empty;
		string molesText = showVolume && item.VolumeValue > 0f && !string.IsNullOrEmpty(item.Volume)
			? $"{moles} ({item.Volume})"
			: moles;

		return new AtmosGasSnapshot(
			sprite,
			label,
			flammable,
			molesText,
			ratio,
			item.Percent ?? string.Empty,
			totalPressureKpa * ratio
		);
	}

	private static int ResolveGasTypeKey(AtmosAnalyser atmosCart, GasItem item) {
		if (atmosCart._moleDisplay == null) {
			return 0;
		}
		return atmosCart._moleDisplay
			.Where(kvp => ReferenceEquals(kvp.Value, item))
			.Select(kvp => kvp.Key)
			.FirstOrDefault();
	}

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

	private static string CleanOrDash(string value) {
		return string.IsNullOrWhiteSpace(value) || string.Equals(value, "N/A", StringComparison.OrdinalIgnoreCase)
			? "-"
			: value;
	}
}

/// <summary>
/// UIKit screen adapter for vanilla <see cref="AtmosAnalyser"/> Tablet Cartridges.
/// Provides a landscape 4-card telemetry strip, Mix/Thermal tabs, C/K and %/kPa toggles,
/// target HOLD freeze, flammable gas highlighting, and visual composition bars.
/// </summary>
internal sealed class AtmosAnalyserAdapter : CartridgeScreenAdapter {
	private readonly AtmosAnalyser _atmos;
	private readonly List<GasItem> _activeItems = new();
	private readonly AtmosTelemetrySnapshot _snap = new();

	private AtmosAnalyserView _view;
	private bool _held;
	private bool _showThermalTab;
	private bool _useKelvin;
	private bool _showPartialPressure;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public AtmosAnalyserAdapter(AtmosAnalyser cartridge) : base(cartridge) {
		_atmos = cartridge;
	}

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		_view = new AtmosAnalyserView(
			content,
			onToggleHold: ToggleHold,
			onSetTab: SetTab,
			onToggleTempUnit: ToggleTempUnit,
			onToggleShareUnit: ToggleShareUnit
		);
		ScrollView = _view.ScrollRect;
		_view.UpdateToolbarVisuals(_showThermalTab, _useKelvin, _showPartialPressure);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_atmos == null || _view == null) {
			return;
		}

		if (!_held) {
			AtmosTelemetrySampler.Capture(_atmos, _activeItems, _snap);
		}
		RenderSnapshot();
	}

	private void RenderSnapshot() {
		_view.Render(_snap, _showThermalTab, _useKelvin, _showPartialPressure);
	}

	private void ToggleHold() {
		_held = !_held;
		_view.SetHoldState(_held);
		if (!_held) {
			AtmosTelemetrySampler.Capture(_atmos, _activeItems, _snap);
			RenderSnapshot();
		}
	}

	private void SetTab(bool thermal) {
		_showThermalTab = thermal;
		_view.SetTab(thermal);
		_view.UpdateToolbarVisuals(_showThermalTab, _useKelvin, _showPartialPressure);
		RenderSnapshot();
	}

	private void ToggleTempUnit() {
		_useKelvin = !_useKelvin;
		_view.UpdateToolbarVisuals(_showThermalTab, _useKelvin, _showPartialPressure);
		RenderSnapshot();
	}

	private void ToggleShareUnit() {
		_showPartialPressure = !_showPartialPressure;
		_view.UpdateToolbarVisuals(_showThermalTab, _useKelvin, _showPartialPressure);
		RenderSnapshot();
	}
}

/// <summary>Pooled UI row widgets for a single gas species composition bar.</summary>
internal sealed class AtmosGasRow {
	private static readonly Color StandardBarColor = new(1f, 1f, 1f, 0.14f);
	private static readonly Color FlammableBarColor = new(0.95f, 0.68f, 0.16f, 0.24f);

	public GameObject Root;
	public RectTransform FillBar;
	public Image FillImage;
	public Image Icon;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI MolesLabel;
	public TextMeshProUGUI ShareLabel;

	/// <summary>Creates a pooled gas-species row under <paramref name="parent"/>.</summary>
	public static AtmosGasRow Create(Transform parent) {
		GameObject rowGo = UiPrimitives.CreateChild(
			parent, "GasRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			rowGo.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(6, 8, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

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

		return new AtmosGasRow {
			Root = rowGo,
			FillBar = fillRt,
			FillImage = fillImg,
			Icon = icon,
			NameLabel = nameLbl,
			MolesLabel = molesLbl,
			ShareLabel = shareLbl
		};
	}

	/// <summary>Binds this row to <paramref name="gas"/>.</summary>
	public void Bind(AtmosGasSnapshot gas, bool showPartialPressure) {
		Root.SetActive(true);
		FillBar.anchorMax = new Vector2(Mathf.Clamp01(gas.Ratio), 1f);
		FillImage.color = gas.Flammable ? FlammableBarColor : StandardBarColor;

		Icon.sprite = gas.Icon;
		Icon.enabled = gas.Icon != null;

		Color textColor = gas.Flammable ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;
		NameLabel.text = gas.Name;
		NameLabel.color = textColor;
		MolesLabel.text = gas.MolesText;
		ShareLabel.text = showPartialPressure
			? CartridgeFormatting.FormatPartialPressureKpa(gas.PartialPressureKpa)
			: gas.PercentText;
		ShareLabel.color = textColor;
	}
}

/// <summary>Builds static layout panels for <see cref="AtmosAnalyserView"/>.</summary>
internal static class AtmosAnalyserLayout {
	/// <summary>Creates the mode and unit toggle toolbar row.</summary>
	public static (Button MixTab, Button ThermalTab, Button TempUnit, Button ShareUnit) BuildToolbar(
		RectTransform content,
		Action<bool> onSetTab,
		Action onToggleTempUnit,
		Action onToggleShareUnit
	) {
		GameObject toolbar = ScreenBuilder.CreateRow(content, "AtmosToolbar", height: 22f, spacing: 4f);
		Button mixTab = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "Mix", () => onSetTab(false), width: 64f);
		Button thermalTab = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "Thermal", () => onSetTab(true), width: 76f);
		GameObject flexSpacer = UiPrimitives.CreateChild(toolbar.transform, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		flexSpacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
		Button tempUnit = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "\u00B0C", onToggleTempUnit, width: 42f);
		Button shareUnit = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "%", onToggleShareUnit, width: 44f);
		return (mixTab, thermalTab, tempUnit, shareUnit);
	}

	/// <summary>Creates the dedicated Thermal energy-transfer panel.</summary>
	public static (GameObject Container, TextMeshProUGUI Conv, TextMeshProUGUI Rad, TextMeshProUGUI Latent, TextMeshProUGUI Empty) BuildThermalPanel(
		Transform parent
	) {
		GameObject container = ScreenLayoutBuilder.CreateWell(
			parent, "ThermalWell", verticalLayout: true, padding: 12, spacing: 8f);
		container.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

		GameObject thermRow = ScreenBuilder.CreateRow(container.transform, "ThermalCards", height: 56f, spacing: 6f);
		TextMeshProUGUI conv = CartridgeUiHelpers.CreateStatCard(thermRow.transform, "Convected", "-", height: 56f);
		TextMeshProUGUI rad = CartridgeUiHelpers.CreateStatCard(thermRow.transform, "Radiated", "-", height: 56f);
		TextMeshProUGUI latent = CartridgeUiHelpers.CreateStatCard(thermRow.transform, "Latent", "-", height: 56f);

		TextMeshProUGUI empty = ScreenLayoutBuilder.CreateFooterLabel(
			container.transform, "No thermal data", fontSize: 12f, height: 24f);
		container.SetActive(false);
		return (container, conv, rad, latent, empty);
	}
}

/// <summary>UIKit view hierarchy for <see cref="AtmosAnalyserAdapter"/>.</summary>
internal sealed class AtmosAnalyserView {
	private readonly List<AtmosGasRow> _rowPool = new();
	private readonly TextMeshProUGUI _headerTitle;
	private readonly TextMeshProUGUI _stressBadge;
	private readonly Button _holdButton;
	private readonly Button _mixTab;
	private readonly Button _thermalTab;
	private readonly Button _tempUnitButton;
	private readonly Button _shareUnitButton;
	private readonly TextMeshProUGUI _pressureValue;
	private readonly TextMeshProUGUI _tempValue;
	private readonly TextMeshProUGUI _volumeValue;
	private readonly TextMeshProUGUI _liquidValue;
	private readonly GameObject _mixContainer;
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _emptyLabel;
	private readonly GameObject _thermalContainer;
	private readonly TextMeshProUGUI _convValue;
	private readonly TextMeshProUGUI _radValue;
	private readonly TextMeshProUGUI _latentValue;
	private readonly TextMeshProUGUI _thermalEmptyLabel;

	/// <summary>Scroll view for the gas composition list.</summary>
	public ScrollRect ScrollRect { get; }

	/// <summary>Builds the Atmos Analyser screen inside <paramref name="content"/>.</summary>
	public AtmosAnalyserView(
		RectTransform content,
		Action onToggleHold,
		Action<bool> onSetTab,
		Action onToggleTempUnit,
		Action onToggleShareUnit
	) {
		(_headerTitle, _stressBadge, _holdButton) = CartridgeUiHelpers.CreateHeader(content, "ATMOS", onToggleHold);
		(_mixTab, _thermalTab, _tempUnitButton, _shareUnitButton) =
			AtmosAnalyserLayout.BuildToolbar(content, onSetTab, onToggleTempUnit, onToggleShareUnit);

		GameObject telemetryRow = ScreenBuilder.CreateRow(content, "TelemetryStrip", height: 42f, spacing: 5f);
		_pressureValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Pressure", "-");
		_tempValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Temp", "-");
		_volumeValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Volume", "-");
		_liquidValue = CartridgeUiHelpers.CreateStatCard(telemetryRow.transform, "Liquid", "-");

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			content, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollRect = scrollRect;
		_listContent = listContent;
		_mixContainer = scrollRect.transform.parent.gameObject;
		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "Vacuum", fontSize: 13f, height: 48f);
		_emptyLabel.gameObject.SetActive(false);

		(_thermalContainer, _convValue, _radValue, _latentValue, _thermalEmptyLabel) =
			AtmosAnalyserLayout.BuildThermalPanel(content);
	}

	/// <summary>Updates the HOLD/LIVE button visual state.</summary>
	public void SetHoldState(bool held) => CartridgeUiHelpers.SetHoldState(_holdButton, held);

	/// <summary>Switches between the Gas Mix and Thermal tab containers.</summary>
	public void SetTab(bool thermal) {
		_mixContainer.SetActive(!thermal);
		_thermalContainer.SetActive(thermal);
	}

	/// <summary>Synchronises toolbar button labels and active highlights with current display toggles.</summary>
	public void UpdateToolbarVisuals(bool showThermalTab, bool useKelvin, bool showPartialPressure) {
		CartridgeUiHelpers.SetSegmentedActive(_mixTab, !showThermalTab);
		CartridgeUiHelpers.SetSegmentedActive(_thermalTab, showThermalTab);
		ScreenButtonBuilder.SetLabel(_tempUnitButton, useKelvin ? "K" : "\u00B0C");
		ScreenButtonBuilder.SetLabel(_shareUnitButton, showPartialPressure ? "kPa" : "%");
		_shareUnitButton.gameObject.SetActive(!showThermalTab);
	}

	/// <summary>Applies <paramref name="snap"/> to the header, cards, and active tab.</summary>
	public void Render(AtmosTelemetrySnapshot snap, bool showThermalTab, bool useKelvin, bool showPartialPressure) {
		RenderHeaderAndCards(snap, useKelvin);
		if (showThermalTab) {
			RenderThermalTab(snap);
		} else {
			RenderMixTab(snap, showPartialPressure);
		}
	}

	private void RenderHeaderAndCards(AtmosTelemetrySnapshot snap, bool useKelvin) {
		_headerTitle.text = snap.Title;
		_stressBadge.gameObject.SetActive(snap.HasStress);
		if (snap.HasStress) {
			_stressBadge.text = $"STRESS {Mathf.RoundToInt(snap.StressPct)}%";
			_stressBadge.color = snap.StressSeverity switch {
				AtmosSeverity.Critical => ScreenTheme.VariantDanger,
				AtmosSeverity.Caution => ScreenTheme.VariantWarning,
				_ => ScreenTheme.TextMuted
			};
		}

		_pressureValue.text = snap.Pressure;
		_tempValue.text = snap.TempKelvin > 0.01f
			? CartridgeFormatting.FormatTemperature(snap.TempKelvin, useKelvin)
			: snap.TempFallback;
		_volumeValue.text = snap.Volume;
		_liquidValue.text = snap.Liquid;
	}

	private void RenderThermalTab(AtmosTelemetrySnapshot snap) {
		_convValue.text = snap.HasThermal ? snap.Conv : "-";
		_radValue.text = snap.HasThermal ? snap.Rad : "-";
		_latentValue.text = snap.HasThermal ? snap.Latent : "-";
		_thermalEmptyLabel.gameObject.SetActive(!snap.HasThermal);
	}

	private void RenderMixTab(AtmosTelemetrySnapshot snap, bool showPartialPressure) {
		bool isEmpty = snap.Gases.Count == 0;
		_emptyLabel.gameObject.SetActive(isEmpty);
		if (isEmpty) {
			_emptyLabel.text = snap.HasAtmosphere ? "Vacuum" : "No atmosphere";
		}

		while (_rowPool.Count < snap.Gases.Count) {
			_rowPool.Add(AtmosGasRow.Create(_listContent));
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			if (i >= snap.Gases.Count) {
				_rowPool[i].Root.SetActive(false);
			} else {
				_rowPool[i].Bind(snap.Gases[i], showPartialPressure);
			}
		}
	}
}
