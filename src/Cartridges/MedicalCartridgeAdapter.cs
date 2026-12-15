// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Paramedic monitor UIKit adapter for the craftable <c>CartridgeMedical</c> Tablet Cartridge.
/// Scans an aimed entity within 4 m (falling back to Self automatically) and presents a live
/// sweeping ECG / Droid bus oscilloscope, clinical vital bar meters, and an Injuries triage tab.
/// </summary>
internal sealed partial class MedicalCartridgeAdapter : CartridgeScreenAdapter {
	/// <summary>UI row widgets for a single clinical vital or injury bar meter.</summary>
	private sealed class GaugeRow {
		public GameObject Root;
		public Image IconImage;
		public TextMeshProUGUI CaptionLabel;
		public RectTransform BarFill;
		public Image BarImage;
		public TextMeshProUGUI ValueLabel;
	}

	/// <summary>Frozen vital gauge reading captured for HOLD-safe rendering.</summary>
	private readonly struct VitalGaugeSnapshot {
		public readonly Sprite Icon;
		public readonly string Caption;
		public readonly float Ratio;
		public readonly string ValueText;
		public readonly Color AccentColor;

		public VitalGaugeSnapshot(Sprite icon, string caption, float ratio, string valueText, Color accentColor) {
			Icon = icon;
			Caption = caption;
			Ratio = ratio;
			ValueText = valueText;
			AccentColor = accentColor;
		}
	}

	private const float TargetScanRangeMeters = 4.0f;
	private const float TelemetrySampleIntervalSeconds = 0.25f;

	// Restrained palette matching the rest of Stationeers.UiKit (neutral slate + white; colour only for warnings/ECG).
	private static readonly Color MonitorGridLine = new(1f, 1f, 1f, 0.055f);
	private static readonly Color MonitorDivider = new(1f, 1f, 1f, 0.12f);
	private static readonly Color BarTrackColor = new(0.11f, 0.12f, 0.14f, 0.90f);
	private static readonly Color NominalBarColor = UiTheme.Rgb(186, 190, 196);

	private static readonly RaycastHit[] ScanHits = new RaycastHit[8];

	private readonly GaugeRow[] _vitalRows = new GaugeRow[5];
	private readonly GaugeRow[] _injuryRows = new GaugeRow[7];
	private readonly List<VitalGaugeSnapshot> _snapVitals = new(5);
	private readonly List<MedicalInjuryEntry> _snapInjuries = new(7);

	private EcgWaveformGraphic _ecgGraphic;
	private TextMeshProUGUI _ecgLeadLabel;

	private TextMeshProUGUI _targetBadge;
	private Button _holdButton;
	private Button _vitalsTabButton;
	private Button _injuriesTabButton;
	private TextMeshProUGUI _stateBadge;

	// Vitals tab
	private GameObject _vitalsContainer;
	private TextMeshProUGUI _hrCaptionLabel;
	private TextMeshProUGUI _hrUnitLabel;
	private TextMeshProUGUI _hrValueLabel;
	private TextMeshProUGUI _healthCaptionLabel;
	private TextMeshProUGUI _healthValueLabel;
	private RectTransform _healthBarFill;
	private Image _healthBarImage;

	// Injuries tab
	private GameObject _injuriesContainer;
	private TextMeshProUGUI _traumaValueLabel;
	private RectTransform _traumaBarFill;
	private Image _traumaBarImage;
	private TextMeshProUGUI _noInjuriesLabel;

	private bool _held;
	private bool _showInjuriesTab;
	private float _nextTelemetrySampleTime;
	private float _lastTickTime;

	// Live ECG parameters
	private float _liveBpm = 68f;
	private bool _liveFlatline;
	private EcgWaveformGraphic.WaveformMode _liveWaveMode = EcgWaveformGraphic.WaveformMode.Human;
	private Color _liveEcgColor = ScreenTheme.VariantSuccess;

	// Frozen snapshot fields so tab switching works while HOLD is active.
	private string _snapTargetLabel = "SELF";
	private string _snapStateText = string.Empty;
	private MedicalSeverity _snapStateSeverity = MedicalSeverity.Nominal;
	private bool _snapHasTarget;

	private string _snapLeadText = "ECG II";
	private string _snapHrCaption = "HR";
	private string _snapHrUnit = "BPM";
	private string _snapHrValue = "-";
	private Color _snapHrColor = ScreenTheme.TextPrimary;

	private string _snapHealthCaption = "HEALTH";
	private float _snapHealthRatio = 1f;
	private string _snapHealthValue = "-";
	private Color _snapHealthBarColor = NominalBarColor;
	private Color _snapHealthTextColor = ScreenTheme.TextPrimary;

	private bool _snapAnyInjuries;
	private float _snapTotalTraumaRatio;

	/// <summary>Creates a paramedic monitor adapter for <paramref name="cartridge"/>.</summary>
	public MedicalCartridgeAdapter(Cartridge cartridge) : base(cartridge) { }

	/// <inheritdoc />
	public override float RefreshInterval => 0.04f;

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(TextMeshProUGUI headerTitle, _targetBadge, _holdButton) = CartridgeUiHelpers.CreateHeader(
			content, "MEDICAL", onToggleHold: ToggleHold);
		_targetBadge.gameObject.SetActive(true);

		// Medical cross badge at the left edge of the header.
		Sprite crossSprite = MedicalMonitorIcons.GetMedicalCross();
		if (crossSprite != null && headerTitle != null) {
			GameObject crossGo = UiPrimitives.CreateChild(
				headerTitle.transform.parent, "MedicalCross", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
			crossGo.transform.SetAsFirstSibling();
			Image crossImg = crossGo.GetComponent<Image>();
			crossImg.sprite = crossSprite;
			crossImg.color = ScreenTheme.TextPrimary;
			crossImg.preserveAspect = true;
			crossImg.raycastTarget = false;
			LayoutElement crossLe = crossGo.GetComponent<LayoutElement>();
			crossLe.minWidth = 14f;
			crossLe.preferredWidth = 14f;
			crossLe.minHeight = 14f;
			crossLe.preferredHeight = 14f;
		}

		GameObject tabRow = ScreenBuilder.CreateRow(content, "MedicalTabBar", height: 24f, spacing: 6f);
		_vitalsTabButton = CartridgeUiHelpers.CreateCompactButton(
			tabRow.transform, "VITALS", () => SetTab(injuries: false), width: 78f, height: 22f, fontSize: 11f);
		_injuriesTabButton = CartridgeUiHelpers.CreateCompactButton(
			tabRow.transform, "INJURIES", () => SetTab(injuries: true), width: 82f, height: 22f, fontSize: 11f);

		_stateBadge = UiPrimitives.CreateLabel(tabRow.transform, string.Empty, 11f, ScreenTheme.VariantDanger, FontStyles.Bold);
		_stateBadge.alignment = TextAlignmentOptions.MidlineRight;
		_stateBadge.enableWordWrapping = false;
		_stateBadge.raycastTarget = false;
		_stateBadge.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		_stateBadge.gameObject.SetActive(false);

		_lastTickTime = Time.unscaledTime;

		BuildVitalsTab(content);
		BuildInjuriesTab(content);

		SetTab(injuries: false);
		CartridgeUiHelpers.SetHoldState(_holdButton, false);
	}

	/// <summary>Builds the Vitals tab containing the live ECG scope, hero readouts, and clinical vital bars.</summary>
	private void BuildVitalsTab(RectTransform parent) {
		_vitalsContainer = UiPrimitives.CreateChild(
			parent, "VitalsTab", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			_vitalsContainer.GetComponent<VerticalLayoutGroup>(), spacing: 6f, alignment: TextAnchor.UpperLeft);
		LayoutElement containerLe = _vitalsContainer.GetComponent<LayoutElement>();
		containerLe.flexibleWidth = 1f;
		containerLe.flexibleHeight = 1f;

		// Upper clinical monitor band: live ECG oscilloscope (left) + HR & Health readouts (right).
		GameObject monitorRow = ScreenBuilder.CreateRow(_vitalsContainer.transform, "MonitorBand", height: 108f, spacing: 6f);
		BuildEcgScopeWell(monitorRow.transform);
		BuildHeroReadoutColumn(monitorRow.transform);

		// Lower vitals gauge well filling remaining tablet height edge-to-edge.
		GameObject gaugeWell = UiPrimitives.CreateChild(
			_vitalsContainer.transform,
			"VitalsGaugeWell",
			typeof(RectTransform),
			typeof(Image),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		UiPrimitives.ConfigureSlicedImage(gaugeWell.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.WellFill, raycastTarget: false);
		VerticalLayoutGroup wellVlg = gaugeWell.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(
			wellVlg, spacing: 5f, padding: new RectOffset(9, 9, 7, 7), expandHeight: true, alignment: TextAnchor.UpperLeft);
		LayoutElement wellLe = gaugeWell.GetComponent<LayoutElement>();
		wellLe.flexibleWidth = 1f;
		wellLe.flexibleHeight = 1f;

		for (int i = 0; i < _vitalRows.Length; i++) {
			_vitalRows[i] = CreateClinicalGaugeRow(gaugeWell.transform, $"VitalRow{i}", captionWidth: 74f, barHeight: 11f);
		}
	}

	/// <summary>Builds the dark graticule well hosting the vector <see cref="EcgWaveformGraphic"/>.</summary>
	private void BuildEcgScopeWell(Transform parent) {
		GameObject scopeWell = UiPrimitives.CreateChild(
			parent, "EcgScopeWell", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(scopeWell.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		LayoutElement scopeLe = scopeWell.GetComponent<LayoutElement>();
		scopeLe.flexibleWidth = 1.95f;
		scopeLe.preferredHeight = 108f;

		// Faint clinical graph grid (3 horizontal + 6 vertical lines).
		for (int h = 1; h <= 3; h++) {
			float yNorm = h / 4f;
			CreateGridLine(scopeWell.transform, $"GridH{h}", new Vector2(0f, yNorm), new Vector2(1f, yNorm), new Vector2(0f, 1f));
		}
		for (int v = 1; v <= 6; v++) {
			float xNorm = v / 7f;
			CreateGridLine(scopeWell.transform, $"GridV{v}", new Vector2(xNorm, 0f), new Vector2(xNorm, 1f), new Vector2(1f, 0f));
		}

		// Live crisp vector oscilloscope graphic.
		GameObject traceGo = UiPrimitives.CreateChild(scopeWell.transform, "EcgTrace", typeof(RectTransform), typeof(EcgWaveformGraphic));
		RectTransform traceRt = traceGo.GetComponent<RectTransform>();
		traceRt.anchorMin = new Vector2(0f, 0.06f);
		traceRt.anchorMax = new Vector2(1f, 0.88f);
		traceRt.offsetMin = new Vector2(5f, 0f);
		traceRt.offsetMax = new Vector2(-5f, 0f);
		_ecgGraphic = traceGo.GetComponent<EcgWaveformGraphic>();
		_ecgGraphic.color = ScreenTheme.VariantSuccess;
		_ecgGraphic.raycastTarget = false;
		_ecgGraphic.ClearTrace();

		// Corner lead caption ("ECG II" / "BUS CLK").
		_ecgLeadLabel = UiPrimitives.CreateLabel(scopeWell.transform, "ECG II", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		_ecgLeadLabel.alignment = TextAlignmentOptions.TopLeft;
		_ecgLeadLabel.enableWordWrapping = false;
		_ecgLeadLabel.raycastTarget = false;
		RectTransform leadRt = _ecgLeadLabel.rectTransform;
		leadRt.anchorMin = new Vector2(0f, 1f);
		leadRt.anchorMax = new Vector2(1f, 1f);
		leadRt.pivot = new Vector2(0f, 1f);
		leadRt.anchoredPosition = new Vector2(7f, -4f);
		leadRt.sizeDelta = new Vector2(-14f, 14f);
	}

	/// <summary>Builds the right-hand HR/BUS and Health/Integrity hero readout column.</summary>
	private void BuildHeroReadoutColumn(Transform parent) {
		GameObject col = UiPrimitives.CreateChild(
			parent, "HeroReadouts", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(col.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.WellFill, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			col.GetComponent<VerticalLayoutGroup>(), spacing: 4f, padding: new RectOffset(8, 8, 6, 6), alignment: TextAnchor.UpperLeft);
		LayoutElement colLe = col.GetComponent<LayoutElement>();
		colLe.flexibleWidth = 1.05f;
		colLe.preferredHeight = 108f;

		// HR / BPM block
		GameObject hrTop = ScreenBuilder.CreateRow(col.transform, "HrHeader", height: 13f, spacing: 4f);
		_hrCaptionLabel = UiPrimitives.CreateLabel(hrTop.transform, "HR", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		_hrCaptionLabel.enableWordWrapping = false;
		_hrCaptionLabel.raycastTarget = false;
		_hrCaptionLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_hrUnitLabel = UiPrimitives.CreateLabel(hrTop.transform, "BPM", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		_hrUnitLabel.alignment = TextAlignmentOptions.MidlineRight;
		_hrUnitLabel.enableWordWrapping = false;
		_hrUnitLabel.raycastTarget = false;

		_hrValueLabel = UiPrimitives.CreateLabel(col.transform, "-", 30f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_hrValueLabel.alignment = TextAlignmentOptions.MidlineRight;
		_hrValueLabel.enableWordWrapping = false;
		_hrValueLabel.enableAutoSizing = true;
		_hrValueLabel.fontSizeMin = 18f;
		_hrValueLabel.fontSizeMax = 30f;
		_hrValueLabel.raycastTarget = false;
		LayoutElement hrValLe = _hrValueLabel.gameObject.AddComponent<LayoutElement>();
		hrValLe.flexibleWidth = 1f;
		hrValLe.preferredHeight = 32f;

		// Subtle divider
		GameObject div = UiPrimitives.CreateChild(col.transform, "Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image divImg = div.GetComponent<Image>();
		divImg.color = MonitorDivider;
		divImg.raycastTarget = false;
		UiPrimitives.SetFixedHeight(div.GetComponent<LayoutElement>(), 1f, flexibleWidth: 1f);

		// Health / Integrity block + micro bar
		GameObject healthRow = ScreenBuilder.CreateRow(col.transform, "HealthHeader", height: 22f, spacing: 4f);
		_healthCaptionLabel = UiPrimitives.CreateLabel(healthRow.transform, "HEALTH", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		_healthCaptionLabel.alignment = TextAlignmentOptions.MidlineLeft;
		_healthCaptionLabel.enableWordWrapping = false;
		_healthCaptionLabel.raycastTarget = false;
		_healthCaptionLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_healthValueLabel = UiPrimitives.CreateLabel(healthRow.transform, "-", 18f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_healthValueLabel.alignment = TextAlignmentOptions.MidlineRight;
		_healthValueLabel.enableWordWrapping = false;
		_healthValueLabel.enableAutoSizing = true;
		_healthValueLabel.fontSizeMin = 13f;
		_healthValueLabel.fontSizeMax = 18f;
		_healthValueLabel.raycastTarget = false;

		(_healthBarFill, _healthBarImage) = CreateGaugeBar(col.transform, "HealthBar", height: 7f, fillColor: NominalBarColor);
	}

	/// <summary>Builds the Injuries triage tab with overall trauma bar and per-damage-type rows.</summary>
	private void BuildInjuriesTab(RectTransform parent) {
		_injuriesContainer = UiPrimitives.CreateChild(
			parent, "InjuriesTab", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			_injuriesContainer.GetComponent<VerticalLayoutGroup>(), spacing: 6f, alignment: TextAnchor.UpperLeft);
		LayoutElement containerLe = _injuriesContainer.GetComponent<LayoutElement>();
		containerLe.flexibleWidth = 1f;
		containerLe.flexibleHeight = 1f;

		// Overall trauma summary bar
		GameObject summaryWell = UiPrimitives.CreateChild(
			_injuriesContainer.transform,
			"TraumaSummaryWell",
			typeof(RectTransform),
			typeof(Image),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		UiPrimitives.ConfigureSlicedImage(summaryWell.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.WellFill, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			summaryWell.GetComponent<VerticalLayoutGroup>(), spacing: 4f, padding: new RectOffset(9, 9, 6, 6), alignment: TextAnchor.UpperLeft);
		UiPrimitives.SetFixedHeight(summaryWell.GetComponent<LayoutElement>(), 42f, flexibleWidth: 1f);

		GameObject sumRow = ScreenBuilder.CreateRow(summaryWell.transform, "TraumaRow", height: 18f, spacing: 6f);
		TextMeshProUGUI sumCap = UiPrimitives.CreateLabel(sumRow.transform, "TOTAL TRAUMA", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		sumCap.enableWordWrapping = false;
		sumCap.raycastTarget = false;
		sumCap.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_traumaValueLabel = UiPrimitives.CreateLabel(sumRow.transform, "0%", 14f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_traumaValueLabel.alignment = TextAlignmentOptions.MidlineRight;
		_traumaValueLabel.enableWordWrapping = false;
		_traumaValueLabel.raycastTarget = false;

		(_traumaBarFill, _traumaBarImage) = CreateGaugeBar(summaryWell.transform, "TraumaBar", height: 8f, fillColor: NominalBarColor);

		// Active injuries list well
		GameObject listWell = UiPrimitives.CreateChild(
			_injuriesContainer.transform,
			"InjuryListWell",
			typeof(RectTransform),
			typeof(Image),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		UiPrimitives.ConfigureSlicedImage(listWell.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.WellFill, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			listWell.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(9, 9, 8, 8), alignment: TextAnchor.UpperLeft);
		LayoutElement listLe = listWell.GetComponent<LayoutElement>();
		listLe.flexibleWidth = 1f;
		listLe.flexibleHeight = 1f;

		_noInjuriesLabel = UiPrimitives.CreateLabel(listWell.transform, "No injuries", 14f, ScreenTheme.TextMuted, FontStyles.Bold);
		_noInjuriesLabel.alignment = TextAlignmentOptions.Center;
		_noInjuriesLabel.enableWordWrapping = false;
		_noInjuriesLabel.raycastTarget = false;
		LayoutElement emptyLe = _noInjuriesLabel.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.flexibleHeight = 1f;
		_noInjuriesLabel.gameObject.SetActive(false);

		for (int i = 0; i < _injuryRows.Length; i++) {
			_injuryRows[i] = CreateClinicalGaugeRow(listWell.transform, $"InjuryRow{i}", captionWidth: 78f, barHeight: 12f);
		}
	}

	/// <summary>Creates a single icon + caption + fill-bar + value clinical gauge row.</summary>
	private static GaugeRow CreateClinicalGaugeRow(Transform parent, string name, float captionWidth, float barHeight) {
		GameObject rowGo = ScreenBuilder.CreateRow(parent, name, height: 22f, spacing: 6f);
		rowGo.GetComponent<LayoutElement>().flexibleHeight = 1f;

		GameObject iconGo = UiPrimitives.CreateChild(rowGo.transform, "Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image iconImg = iconGo.GetComponent<Image>();
		iconImg.color = ScreenTheme.TextMuted;
		iconImg.preserveAspect = true;
		iconImg.raycastTarget = false;
		LayoutElement iconLe = iconGo.GetComponent<LayoutElement>();
		iconLe.minWidth = 16f;
		iconLe.preferredWidth = 16f;
		iconLe.minHeight = 16f;
		iconLe.preferredHeight = 16f;
		iconGo.SetActive(false);

		TextMeshProUGUI capLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		capLbl.alignment = TextAlignmentOptions.MidlineLeft;
		capLbl.enableWordWrapping = false;
		capLbl.raycastTarget = false;
		LayoutElement capLe = capLbl.gameObject.AddComponent<LayoutElement>();
		capLe.minWidth = captionWidth;
		capLe.preferredWidth = captionWidth;

		var (fillRt, fillImg) = CreateGaugeBar(rowGo.transform, "Bar", barHeight, NominalBarColor);

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(rowGo.transform, "-", 12f, ScreenTheme.TextPrimary, FontStyles.Bold);
		valLbl.alignment = TextAlignmentOptions.MidlineRight;
		valLbl.enableWordWrapping = false;
		valLbl.raycastTarget = false;
		LayoutElement valLe = valLbl.gameObject.AddComponent<LayoutElement>();
		valLe.minWidth = 48f;
		valLe.preferredWidth = 48f;

		return new GaugeRow {
			Root = rowGo,
			IconImage = iconImg,
			CaptionLabel = capLbl,
			BarFill = fillRt,
			BarImage = fillImg,
			ValueLabel = valLbl
		};
	}

	/// <summary>Creates a recessed track and fill bar for a clinical gauge.</summary>
	private static (RectTransform Fill, Image Image) CreateGaugeBar(Transform parent, string name, float height, Color fillColor) {
		GameObject track = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image trackImg = track.GetComponent<Image>();
		trackImg.color = BarTrackColor;
		trackImg.raycastTarget = false;
		LayoutElement trackLe = track.GetComponent<LayoutElement>();
		trackLe.flexibleWidth = 1f;
		trackLe.minHeight = height;
		trackLe.preferredHeight = height;

		GameObject fillGo = UiPrimitives.CreateChild(track.transform, "Fill", typeof(RectTransform), typeof(Image));
		RectTransform fillRt = fillGo.GetComponent<RectTransform>();
		fillRt.anchorMin = Vector2.zero;
		fillRt.anchorMax = new Vector2(0f, 1f);
		fillRt.offsetMin = Vector2.zero;
		fillRt.offsetMax = Vector2.zero;
		Image fillImg = fillGo.GetComponent<Image>();
		fillImg.color = fillColor;
		fillImg.raycastTarget = false;
		return (fillRt, fillImg);
	}

	/// <summary>Adds a subtle graticule line inside the oscilloscope well.</summary>
	private static void CreateGridLine(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 sizeDelta) {
		GameObject lineGo = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image));
		RectTransform rt = lineGo.GetComponent<RectTransform>();
		rt.anchorMin = anchorMin;
		rt.anchorMax = anchorMax;
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
		rt.sizeDelta = sizeDelta;
		Image img = lineGo.GetComponent<Image>();
		img.color = MonitorGridLine;
		img.raycastTarget = false;
	}
}
