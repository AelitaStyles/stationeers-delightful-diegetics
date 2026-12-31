// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using DelightfulDiegetics.Boards;
using Stationeers.ScreenKit;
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

/// <summary>Static metadata for one single-bit <see cref="Chemistry.GasType"/> entry.</summary>
internal readonly struct AtmosGasSpeciesInfo {
	public readonly Chemistry.GasType Type;
	public readonly int Key;
	public readonly string Label;
	public readonly bool Flammable;

	public AtmosGasSpeciesInfo(Chemistry.GasType type, string label, bool flammable) {
		Type = type;
		Key = (int)type;
		Label = label;
		Flammable = flammable;
	}
}

/// <summary>Scratch sample for one present gas or liquid species prior to sorting and formatting.</summary>
internal readonly struct AtmosPresentGas {
	public readonly AtmosGasSpeciesInfo Species;
	public readonly float Moles;
	public readonly float Volume;

	public AtmosPresentGas(AtmosGasSpeciesInfo species, float moles, float volume) {
		Species = species;
		Moles = moles;
		Volume = volume;
	}
}

/// <summary>
/// Directly extracts active gas and liquid species from an <see cref="Atmosphere"/>'s
/// <see cref="GasMixture"/> without invoking vanilla's per-gas <c>SetHash</c> / <c>UniTaskVoid</c>
/// pipeline or allocating LINQ enumerators.
/// </summary>
internal static class AtmosGasMixSampler {
	private static readonly AtmosGasSpeciesInfo[] SpeciesTable = BuildSpeciesTable();
	private static readonly Comparison<AtmosPresentGas> CompareMolesDesc =
		(a, b) => b.Moles.CompareTo(a.Moles);

	/// <summary>Populates <paramref name="output"/> with sorted present species from <paramref name="atmos"/>.</summary>
	public static void Capture(
		AtmosAnalyser atmosCart,
		Atmosphere atmos,
		List<AtmosPresentGas> scratch,
		List<AtmosGasSnapshot> output
	) {
		scratch.Clear();
		output.Clear();
		if (atmos == null) {
			return;
		}

		float totalMoles = CollectPresentSpecies(atmos.GasMixture, scratch);
		if (scratch.Count == 0) {
			return;
		}

		scratch.Sort(CompareMolesDesc);
		float totalPressureKpa = atmos.PressureGassesAndLiquids.ToFloat();
		bool showVolume = atmos.Mode != AtmosphereHelper.AtmosphereMode.World;
		Dictionary<int, GasItem> moleDisplay = atmosCart._moleDisplay;

		for (int i = 0; i < scratch.Count; i++) {
			output.Add(BuildSnapshot(scratch[i], moleDisplay, totalMoles, totalPressureKpa, showVolume));
		}
	}

	private static float CollectPresentSpecies(GasMixture mix, List<AtmosPresentGas> scratch) {
		float total = 0f;
		for (int i = 0; i < SpeciesTable.Length; i++) {
			AtmosGasSpeciesInfo info = SpeciesTable[i];
			Mole mole = mix.GetMoleValue(info.Type);
			if (mole.Quantity <= MoleQuantity.Zero) {
				continue;
			}
			float moles = mole.Quantity.ToFloat();
			if (moles <= 0f) {
				continue;
			}
			scratch.Add(new AtmosPresentGas(info, moles, mole.Volume.ToFloat()));
			total += moles;
		}
		return total;
	}

	private static AtmosGasSnapshot BuildSnapshot(
		AtmosPresentGas sample,
		Dictionary<int, GasItem> moleDisplay,
		float totalMoles,
		float totalPressureKpa,
		bool showVolume
	) {
		Sprite sprite = ResolveGasSprite(moleDisplay, sample.Species.Key);
		float ratio = totalMoles > 0.0001f ? Mathf.Clamp01(sample.Moles / totalMoles) : 0f;
		string molesText = FormatMolesAndVolume(sample.Moles, sample.Volume, showVolume);
		string percentText = $"{(ratio * 100f).ToString("F0", CultureInfo.InvariantCulture)}%";

		return new AtmosGasSnapshot(
			sprite,
			sample.Species.Label,
			sample.Species.Flammable,
			molesText,
			ratio,
			percentText,
			totalPressureKpa * ratio
		);
	}

	private static Sprite ResolveGasSprite(Dictionary<int, GasItem> moleDisplay, int gasKey) {
		if (moleDisplay != null && moleDisplay.TryGetValue(gasKey, out GasItem item) && item != null && item.GasSymbol != null) {
			return item.GasSymbol.sprite;
		}
		return null;
	}

	private static string FormatMolesAndVolume(float moles, float volume, bool showVolume) {
		string molesStr = moles.RoundToSignificantDigits(3).ToStringPrefix(Chemistry.MoleUnit);
		if (!showVolume || volume <= 0f) {
			return molesStr;
		}
		string volStr = volume.RoundToSignificantDigits(3).ToStringPrefix(Chemistry.LitreUnit);
		return $"{molesStr} ({volStr})";
	}

	private static AtmosGasSpeciesInfo[] BuildSpeciesTable() {
		Array values = Enum.GetValues(typeof(Chemistry.GasType));
		List<AtmosGasSpeciesInfo> list = new(values.Length);
		for (int i = 0; i < values.Length; i++) {
			Chemistry.GasType gasType = (Chemistry.GasType)values.GetValue(i);
			uint bits = (uint)gasType;
			if (bits > 0u && (bits & (bits - 1u)) == 0u) {
				list.Add(new AtmosGasSpeciesInfo(
					gasType,
					CartridgeFormatting.FormatGasLabel(gasType.ToString()),
					CartridgeFormatting.IsFlammableGasType(bits)
				));
			}
		}
		return list.ToArray();
	}
}

/// <summary>
/// Samples live atmospheric and thermal telemetry directly from an <see cref="AtmosAnalyser"/>
/// without running vanilla's per-frame UI preparation path.
/// </summary>
internal static class AtmosTelemetrySampler {
	/// <summary>Captures pressure, temperature, thermal transfer, and gas mix into <paramref name="snap"/>.</summary>
	public static void Capture(
		AtmosAnalyser atmosCart,
		List<AtmosPresentGas> gasScratch,
		AtmosTelemetrySnapshot snap
	) {
		Atmosphere atmos = ResolveTarget(atmosCart, out IThermal thermal);
		atmosCart.ScannedAtmosphere = atmos;

		ApplyThermalTelemetry(thermal, atmos, snap);
		if (atmos == null) {
			ApplyEmptyAtmosphere(atmosCart, thermal, snap);
			return;
		}
		if (atmos.Mode == AtmosphereHelper.AtmosphereMode.Thing && !atmos.Thing) {
			ApplyEmptyAtmosphere(atmosCart, thermal, snap);
			return;
		}

		snap.HasAtmosphere = true;
		snap.Title = ResolveAtmosphereTitle(atmosCart, atmos);
		ApplyAtmosphereMetrics(atmos, snap);
		AtmosGasMixSampler.Capture(atmosCart, atmos, gasScratch, snap.Gases);
	}

	private static Atmosphere ResolveTarget(AtmosAnalyser atmosCart, out IThermal thermal) {
		thermal = null;
		if (!atmosCart.InPlayerHand()) {
			return atmosCart.WorldAtmosphere;
		}

		thermal = CursorManager.CursorThing as IThermal;
		Atmosphere atmos = atmosCart.GetScannedAtmosphere();
		if ((atmos == null || atmos.Mode == AtmosphereHelper.AtmosphereMode.World) && thermal != null) {
			atmos = thermal.ThermalAtmosphere;
		}
		return thermal is PipeRadiator ? null : atmos;
	}

	private static void ApplyThermalTelemetry(IThermal thermal, Atmosphere atmos, AtmosTelemetrySnapshot snap) {
		if (thermal == null) {
			snap.HasThermal = false;
			snap.Conv = "-";
			snap.Rad = "-";
			snap.Latent = "-";
			return;
		}

		snap.HasThermal = true;
		snap.Conv = CleanOrDash(AtmosAnalyser.GetEnergyUnitString(thermal.EnergyConvected));
		snap.Rad = CleanOrDash(AtmosAnalyser.GetEnergyUnitString(thermal.EnergyRadiated));
		snap.Latent = atmos != null
			? CleanOrDash(AtmosAnalyser.GetEnergyUnitString(atmos.LastTickLatentEnergy.ToFloat()))
			: "-";
	}

	private static void ApplyEmptyAtmosphere(AtmosAnalyser atmosCart, IThermal thermal, AtmosTelemetrySnapshot snap) {
		snap.HasAtmosphere = false;
		snap.Title = thermal != null
			? (thermal.DisplayName ?? "ATMOS").ToUpperInvariant()
			: FormatRoomOrWorldTitle(atmosCart);
		snap.HasStress = false;
		snap.StressPct = 0f;
		snap.StressSeverity = AtmosSeverity.Nominal;
		snap.Pressure = "-";
		snap.TempKelvin = 0f;
		snap.TempFallback = "-";
		snap.Volume = "-";
		snap.Liquid = "-";
		snap.Gases.Clear();
	}

	private static void ApplyAtmosphereMetrics(Atmosphere atmos, AtmosTelemetrySnapshot snap) {
		snap.Volume = StringManager.Get((int)atmos.Volume.ToFloat()) + "L";
		snap.Pressure = atmos.PressureGassesAndLiquids > PressurekPa.Zero
			? (atmos.PressureGassesAndLiquids * 1000.0).ToFloat().RoundToSignificantDigits(3).ToStringPrefix(Chemistry.PascalUnit)
			: "-";
		snap.TempKelvin = atmos.TotalMoles > MoleQuantity.Zero ? atmos.Temperature.ToFloat() : 0f;
		snap.TempFallback = "-";
		snap.Liquid = atmos.TotalVolumeLiquids > VolumeLitres.Zero
			? StringManager.Get(atmos.TotalVolumeLiquids.ToFloat().RoundToSignificantDigits(3)) + "L"
			: "-";

		bool isGasPipe = atmos.Mode == AtmosphereHelper.AtmosphereMode.Network
			&& atmos.AllowedMatterState == AtmosphereHelper.MatterState.Gas;
		snap.HasStress = false;
		snap.StressPct = 0f;
		snap.StressSeverity = AtmosSeverity.Nominal;
		if (isGasPipe && atmos.Volume.ToDouble() > 0.0001) {
			float ratio = (atmos.TotalVolumeLiquids / atmos.Volume).ToFloat();
			snap.StressSeverity = CartridgeFormatting.ClassifyPipeLiquidStress(ratio, out snap.StressPct);
			snap.HasStress = snap.StressPct >= 0.5f;
		}
	}

	private static string ResolveAtmosphereTitle(AtmosAnalyser atmosCart, Atmosphere atmos) => atmos.Mode switch {
		AtmosphereHelper.AtmosphereMode.World or AtmosphereHelper.AtmosphereMode.Global => FormatRoomOrWorldTitle(atmosCart),
		AtmosphereHelper.AtmosphereMode.Network => FormatNetworkTitle(atmos),
		AtmosphereHelper.AtmosphereMode.Thing => (atmos.Thing.DisplayName ?? "ATMOS").ToUpperInvariant(),
		_ => "ATMOS"
	};

	private static string FormatNetworkTitle(Atmosphere atmos) {
		if (atmos.AtmosphericsNetwork == null) {
			return "NETWORK";
		}
		string prefix = atmos.AtmosphericsNetwork is PipeNetwork ? "PIPE NETWORK " : "LANDING PAD NETWORK ";
		return prefix + StringManager.Get(atmos.AtmosphericsNetwork.ReferenceId);
	}

	private static string FormatRoomOrWorldTitle(AtmosAnalyser atmosCart) {
		Room room = atmosCart.GridController?.RoomController?.GetRoom(atmosCart.GetTargetGridPosition());
		return room != null ? "ROOM " + StringManager.Get(room.RoomId) : "WORLD";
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
	private readonly List<AtmosPresentGas> _gasScratch = new(16);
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
	public override float RefreshInterval => 0.25f;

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
			AtmosTelemetrySampler.Capture(_atmos, _gasScratch, _snap);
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
			AtmosTelemetrySampler.Capture(_atmos, _gasScratch, _snap);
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

/// <summary>Pooled UI row widgets for a single gas species composition bar with dirty-checked updates.</summary>
internal sealed class AtmosGasRow {
	private static readonly Color StandardBarColor = new(1f, 1f, 1f, 0.14f);
	private static readonly Color FlammableBarColor = new(0.95f, 0.68f, 0.16f, 0.24f);

	private float _lastRatio = float.NaN;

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

	/// <summary>Binds this row to <paramref name="gas"/>, skipping unchanged Canvas and TMP writes.</summary>
	public void Bind(AtmosGasSnapshot gas, bool showPartialPressure) {
		CartridgeUiHelpers.SetActiveIfChanged(Root, true);

		float clampedRatio = Mathf.Clamp01(gas.Ratio);
		if (float.IsNaN(_lastRatio) || Mathf.Abs(clampedRatio - _lastRatio) > 0.002f) {
			_lastRatio = clampedRatio;
			FillBar.anchorMax = new Vector2(clampedRatio, 1f);
		}
		CartridgeUiHelpers.SetColorIfChanged(FillImage, gas.Flammable ? FlammableBarColor : StandardBarColor);

		if (Icon.sprite != gas.Icon) {
			Icon.sprite = gas.Icon;
		}
		bool hasIcon = gas.Icon != null;
		if (Icon.enabled != hasIcon) {
			Icon.enabled = hasIcon;
		}

		Color textColor = gas.Flammable ? ScreenTheme.VariantWarning : ScreenTheme.TextPrimary;
		CartridgeUiHelpers.SetTextIfChanged(NameLabel, gas.Name);
		CartridgeUiHelpers.SetColorIfChanged(NameLabel, textColor);
		CartridgeUiHelpers.SetTextIfChanged(MolesLabel, gas.MolesText);
		string shareText = showPartialPressure
			? CartridgeFormatting.FormatPartialPressureKpa(gas.PartialPressureKpa)
			: gas.PercentText;
		CartridgeUiHelpers.SetTextIfChanged(ShareLabel, shareText);
		CartridgeUiHelpers.SetColorIfChanged(ShareLabel, textColor);
	}

	/// <summary>Deactivates this pooled row when unused.</summary>
	public void Hide() => CartridgeUiHelpers.SetActiveIfChanged(Root, false);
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

	private int _lastStressRounded = int.MinValue;
	private string _lastStressText = string.Empty;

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
		CartridgeUiHelpers.SetActiveIfChanged(_mixContainer, !thermal);
		CartridgeUiHelpers.SetActiveIfChanged(_thermalContainer, thermal);
	}

	/// <summary>Synchronises toolbar button labels and active highlights with current display toggles.</summary>
	public void UpdateToolbarVisuals(bool showThermalTab, bool useKelvin, bool showPartialPressure) {
		CartridgeUiHelpers.SetSegmentedActive(_mixTab, !showThermalTab);
		CartridgeUiHelpers.SetSegmentedActive(_thermalTab, showThermalTab);
		ScreenButtonBuilder.SetLabel(_tempUnitButton, useKelvin ? "K" : "\u00B0C");
		ScreenButtonBuilder.SetLabel(_shareUnitButton, showPartialPressure ? "kPa" : "%");
		CartridgeUiHelpers.SetActiveIfChanged(_shareUnitButton.gameObject, !showThermalTab);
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
		CartridgeUiHelpers.SetTextIfChanged(_headerTitle, snap.Title);
		CartridgeUiHelpers.SetActiveIfChanged(_stressBadge.gameObject, snap.HasStress);
		Color stressColor = ResolveSeverityColor(snap.StressSeverity);
		if (snap.HasStress) {
			int rounded = Mathf.RoundToInt(snap.StressPct);
			if (rounded != _lastStressRounded) {
				_lastStressRounded = rounded;
				_lastStressText = $"STRESS {rounded}%";
			}
			CartridgeUiHelpers.SetTextIfChanged(_stressBadge, _lastStressText);
			CartridgeUiHelpers.SetColorIfChanged(_stressBadge, stressColor);
		}

		CartridgeUiHelpers.SetTextIfChanged(_pressureValue, snap.Pressure);
		string tempText = snap.TempKelvin > 0.01f
			? CartridgeFormatting.FormatTemperature(snap.TempKelvin, useKelvin)
			: snap.TempFallback;
		CartridgeUiHelpers.SetTextIfChanged(_tempValue, tempText);
		CartridgeUiHelpers.SetTextIfChanged(_volumeValue, snap.Volume);
		CartridgeUiHelpers.SetTextIfChanged(_liquidValue, snap.Liquid);
		CartridgeUiHelpers.SetColorIfChanged(_liquidValue, snap.HasStress ? stressColor : ScreenTheme.TextPrimary);
	}

	private void RenderThermalTab(AtmosTelemetrySnapshot snap) {
		CartridgeUiHelpers.SetTextIfChanged(_convValue, snap.HasThermal ? snap.Conv : "-");
		CartridgeUiHelpers.SetTextIfChanged(_radValue, snap.HasThermal ? snap.Rad : "-");
		CartridgeUiHelpers.SetTextIfChanged(_latentValue, snap.HasThermal ? snap.Latent : "-");
		CartridgeUiHelpers.SetActiveIfChanged(_thermalEmptyLabel.gameObject, !snap.HasThermal);
	}

	private void RenderMixTab(AtmosTelemetrySnapshot snap, bool showPartialPressure) {
		bool isEmpty = snap.Gases.Count == 0;
		CartridgeUiHelpers.SetActiveIfChanged(_emptyLabel.gameObject, isEmpty);
		if (isEmpty) {
			CartridgeUiHelpers.SetTextIfChanged(_emptyLabel, snap.HasAtmosphere ? "Vacuum" : "No atmosphere");
		}

		while (_rowPool.Count < snap.Gases.Count) {
			_rowPool.Add(AtmosGasRow.Create(_listContent));
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			if (i >= snap.Gases.Count) {
				_rowPool[i].Hide();
			} else {
				_rowPool[i].Bind(snap.Gases[i], showPartialPressure);
			}
		}
	}

	private static Color ResolveSeverityColor(AtmosSeverity severity) => severity switch {
		AtmosSeverity.Critical => ScreenTheme.VariantDanger,
		AtmosSeverity.Caution => ScreenTheme.VariantWarning,
		_ => ScreenTheme.TextMuted
	};
}
