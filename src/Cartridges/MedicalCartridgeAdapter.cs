// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using Stationeers.SensoryKit;
using Stationeers.ScreenKit;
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
internal sealed class MedicalCartridgeAdapter : CartridgeScreenAdapter {
	private const float TelemetrySampleIntervalSeconds = 0.25f;

	private readonly MedicalTelemetrySnapshot _snap = new();
	private MedicalCartridgeView _view;

	private bool _held;
	private bool _showInjuriesTab;
	private float _nextTelemetrySampleTime;
	private float _lastTickTime;

	/// <summary>Creates a paramedic monitor adapter for <paramref name="cartridge"/>.</summary>
	public MedicalCartridgeAdapter(Cartridge cartridge) : base(cartridge) { }

	/// <inheritdoc />
	public override float RefreshInterval => 0.04f;

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		_lastTickTime = Time.unscaledTime;
		_view = new MedicalCartridgeView(
			content,
			onToggleHold: ToggleHold,
			onSetTab: SetTab
		);
		SetTab(injuries: false);
		_view.SetHoldState(false);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_view == null) {
			return;
		}

		float now = Time.unscaledTime;
		float dt = Mathf.Clamp(now - _lastTickTime, 0f, 0.1f);
		_lastTickTime = now;

		if (_held) {
			return;
		}

		if (now >= _nextTelemetrySampleTime) {
			_nextTelemetrySampleTime = now + TelemetrySampleIntervalSeconds;
			MedicalTelemetrySampler.Capture(Cartridge, _snap);
			_view.Render(_snap, _showInjuriesTab);
		}

		if (!_showInjuriesTab && !WorldManager.IsGamePaused) {
			_view.TickEcg(dt, _snap);
		}
	}

	/// <inheritdoc />
	public override bool HandleScroll(Vector2 scrollDelta) {
		if (Mathf.Abs(scrollDelta.y) < 0.01f) {
			return false;
		}
		SetTab(injuries: !_showInjuriesTab);
		return true;
	}

	private void ToggleHold() {
		_held = !_held;
		_view.SetHoldState(_held);
		if (!_held) {
			_nextTelemetrySampleTime = 0f;
			MedicalTelemetrySampler.Capture(Cartridge, _snap);
			_view.Render(_snap, _showInjuriesTab);
		}
	}

	private void SetTab(bool injuries) {
		_showInjuriesTab = injuries;
		_view.SetTab(injuries);
		_view.Render(_snap, _showInjuriesTab);
	}
}

/// <summary>UI row widgets and bar builder for clinical vital and injury gauges.</summary>
internal sealed class MedicalGaugeRow {
	private static readonly Color BarTrackColor = new(0.11f, 0.12f, 0.14f, 0.90f);

	public GameObject Root;
	public Image IconImage;
	public TextMeshProUGUI CaptionLabel;
	public RectTransform BarFill;
	public Image BarImage;
	public TextMeshProUGUI ValueLabel;

	/// <summary>Creates a single icon + caption + fill-bar + value clinical gauge row.</summary>
	public static MedicalGaugeRow Create(Transform parent, string name, float captionWidth, float barHeight) {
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

		var (fillRt, fillImg) = CreateGaugeBar(rowGo.transform, "Bar", barHeight, MedicalTelemetrySnapshot.NominalBarColor);

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(rowGo.transform, "-", 12f, ScreenTheme.TextPrimary, FontStyles.Bold);
		valLbl.alignment = TextAlignmentOptions.MidlineRight;
		valLbl.enableWordWrapping = false;
		valLbl.raycastTarget = false;
		LayoutElement valLe = valLbl.gameObject.AddComponent<LayoutElement>();
		valLe.minWidth = 48f;
		valLe.preferredWidth = 48f;

		return new MedicalGaugeRow {
			Root = rowGo,
			IconImage = iconImg,
			CaptionLabel = capLbl,
			BarFill = fillRt,
			BarImage = fillImg,
			ValueLabel = valLbl
		};
	}

	/// <summary>Creates a recessed track and fill bar for a clinical gauge.</summary>
	public static (RectTransform Fill, Image Image) CreateGaugeBar(Transform parent, string name, float height, Color fillColor) {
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

	/// <summary>Binds this row to a vital gauge snapshot.</summary>
	public void BindVital(MedicalVitalSnapshot v) {
		Root.SetActive(true);
		bool isNominal = v.AccentColor == MedicalTelemetrySnapshot.NominalBarColor;
		Color textCol = isNominal ? ScreenTheme.TextPrimary : v.AccentColor;
		Color iconCol = isNominal ? ScreenTheme.TextMuted : v.AccentColor;

		bool hasIcon = v.Icon != null;
		IconImage.gameObject.SetActive(hasIcon);
		if (hasIcon) {
			IconImage.sprite = v.Icon;
			IconImage.color = iconCol;
		}
		CaptionLabel.text = v.Caption;
		BarFill.anchorMax = new Vector2(Mathf.Clamp01(v.Ratio), 1f);
		BarImage.color = v.AccentColor;
		ValueLabel.text = v.ValueText;
		ValueLabel.color = textCol;
	}

	/// <summary>Binds this row to an injury entry, or hides it when nominal.</summary>
	public void BindInjuryOrHide(MedicalTelemetrySnapshot snap, int index) {
		if (!snap.AnyInjuries || index >= snap.Injuries.Count || snap.Injuries[index].Severity == MedicalSeverity.Nominal) {
			Root.SetActive(false);
			return;
		}
		MedicalInjuryEntry entry = snap.Injuries[index];
		Root.SetActive(true);
		Color barCol = MedicalTelemetrySampler.GetSeverityColor(entry.Severity);
		Sprite injIcon = ResolveInjuryIcon(entry.Label);
		IconImage.gameObject.SetActive(injIcon != null);
		if (injIcon != null) {
			IconImage.sprite = injIcon;
			IconImage.color = barCol;
		}
		CaptionLabel.text = entry.Label.ToUpperInvariant();
		ValueLabel.text = entry.PercentText;
		BarFill.anchorMax = new Vector2(Mathf.Clamp01(entry.Ratio), 1f);
		BarImage.color = barCol;
		ValueLabel.color = barCol;
	}

	/// <summary>Attaches the clinical medical cross icon at the left edge of the header.</summary>
	public static void AttachMedicalCrossIcon(TextMeshProUGUI headerTitle) {
		Sprite crossSprite = MedicalMonitorIcons.GetMedicalCross();
		if (crossSprite == null || headerTitle == null) {
			return;
		}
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

	private static Sprite ResolveInjuryIcon(string label) {
		if (label == "Toxic") return OreElementIcons.GetNamedSprite("Icon_BareToxic.png");
		if (label == "Oxygen") return OreElementIcons.GetNamedSprite("Icon_ChemO2.png");
		return null;
	}
}

/// <summary>Builds the dark graticule ECG oscilloscope well for <see cref="MedicalCartridgeView"/>.</summary>
internal static class MedicalEcgScopeBuilder {
	private static readonly Color MonitorGridLine = new(1f, 1f, 1f, 0.055f);

	/// <summary>Builds the dark graticule oscilloscope well and vector ECG trace.</summary>
	public static (EcgWaveformGraphic Graphic, TextMeshProUGUI LeadLabel) Build(Transform parent) {
		GameObject scopeWell = UiPrimitives.CreateChild(
			parent, "EcgScopeWell", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(scopeWell.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		LayoutElement scopeLe = scopeWell.GetComponent<LayoutElement>();
		scopeLe.flexibleWidth = 1.95f;
		scopeLe.preferredHeight = 108f;

		for (int h = 1; h <= 3; h++) {
			float yNorm = h / 4f;
			CreateGridLine(scopeWell.transform, $"GridH{h}", new Vector2(0f, yNorm), new Vector2(1f, yNorm), new Vector2(0f, 1f));
		}
		for (int v = 1; v <= 6; v++) {
			float xNorm = v / 7f;
			CreateGridLine(scopeWell.transform, $"GridV{v}", new Vector2(xNorm, 0f), new Vector2(xNorm, 1f), new Vector2(1f, 0f));
		}

		GameObject traceGo = UiPrimitives.CreateChild(scopeWell.transform, "EcgTrace", typeof(RectTransform), typeof(EcgWaveformGraphic));
		RectTransform traceRt = traceGo.GetComponent<RectTransform>();
		traceRt.anchorMin = new Vector2(0f, 0.06f);
		traceRt.anchorMax = new Vector2(1f, 0.88f);
		traceRt.offsetMin = new Vector2(5f, 0f);
		traceRt.offsetMax = new Vector2(-5f, 0f);
		EcgWaveformGraphic ecgGraphic = traceGo.GetComponent<EcgWaveformGraphic>();
		ecgGraphic.color = ScreenTheme.VariantSuccess;
		ecgGraphic.raycastTarget = false;
		ecgGraphic.ClearTrace();

		TextMeshProUGUI leadLabel = UiPrimitives.CreateLabel(scopeWell.transform, "ECG II", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		leadLabel.alignment = TextAlignmentOptions.TopLeft;
		leadLabel.enableWordWrapping = false;
		leadLabel.raycastTarget = false;
		RectTransform leadRt = leadLabel.rectTransform;
		leadRt.anchorMin = new Vector2(0f, 1f);
		leadRt.anchorMax = new Vector2(1f, 1f);
		leadRt.pivot = new Vector2(0f, 1f);
		leadRt.anchoredPosition = new Vector2(7f, -4f);
		leadRt.sizeDelta = new Vector2(-14f, 14f);

		return (ecgGraphic, leadLabel);
	}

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

/// <summary>Builds static hero readout and tab layout widgets for <see cref="MedicalCartridgeView"/>.</summary>
internal static class MedicalMonitorLayout {
	private static readonly Color MonitorDivider = new(1f, 1f, 1f, 0.12f);

	/// <summary>Builds the top tab bar and right-aligned entity state badge.</summary>
	public static (Button VitalsBtn, Button InjuriesBtn, TextMeshProUGUI StateBadge) BuildTabBar(
		RectTransform content,
		Action<bool> onSetTab
	) {
		GameObject tabRow = ScreenBuilder.CreateRow(content, "MedicalTabBar", height: 24f, spacing: 6f);
		Button vitalsBtn = CartridgeUiHelpers.CreateCompactButton(
			tabRow.transform, "VITALS", () => onSetTab(false), width: 78f, height: 22f, fontSize: 11f);
		Button injuriesBtn = CartridgeUiHelpers.CreateCompactButton(
			tabRow.transform, "INJURIES", () => onSetTab(true), width: 82f, height: 22f, fontSize: 11f);

		TextMeshProUGUI stateBadge = UiPrimitives.CreateLabel(tabRow.transform, string.Empty, 11f, ScreenTheme.VariantDanger, FontStyles.Bold);
		stateBadge.alignment = TextAlignmentOptions.MidlineRight;
		stateBadge.enableWordWrapping = false;
		stateBadge.raycastTarget = false;
		stateBadge.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		stateBadge.gameObject.SetActive(false);
		return (vitalsBtn, injuriesBtn, stateBadge);
	}

	/// <summary>Builds the right-hand HR/BUS and Health/Integrity hero readout column.</summary>
	public static (
		TextMeshProUGUI HrCaption,
		TextMeshProUGUI HrUnit,
		TextMeshProUGUI HrValue,
		TextMeshProUGUI HealthCaption,
		TextMeshProUGUI HealthValue,
		RectTransform HealthBarFill,
		Image HealthBarImage
	) BuildHeroReadoutColumn(Transform parent) {
		GameObject col = UiPrimitives.CreateChild(
			parent, "HeroReadouts", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(col.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.WellFill, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			col.GetComponent<VerticalLayoutGroup>(), spacing: 4f, padding: new RectOffset(8, 8, 6, 6), alignment: TextAnchor.UpperLeft);
		LayoutElement colLe = col.GetComponent<LayoutElement>();
		colLe.flexibleWidth = 1.05f;
		colLe.preferredHeight = 108f;

		GameObject hrTop = ScreenBuilder.CreateRow(col.transform, "HrHeader", height: 13f, spacing: 4f);
		TextMeshProUGUI hrCap = UiPrimitives.CreateLabel(hrTop.transform, "HR", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		hrCap.enableWordWrapping = false;
		hrCap.raycastTarget = false;
		hrCap.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI hrUnit = UiPrimitives.CreateLabel(hrTop.transform, "BPM", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		hrUnit.alignment = TextAlignmentOptions.MidlineRight;
		hrUnit.enableWordWrapping = false;
		hrUnit.raycastTarget = false;

		TextMeshProUGUI hrVal = UiPrimitives.CreateLabel(col.transform, "-", 30f, ScreenTheme.TextPrimary, FontStyles.Bold);
		hrVal.alignment = TextAlignmentOptions.MidlineRight;
		hrVal.enableWordWrapping = false;
		hrVal.enableAutoSizing = true;
		hrVal.fontSizeMin = 18f;
		hrVal.fontSizeMax = 30f;
		hrVal.raycastTarget = false;
		LayoutElement hrValLe = hrVal.gameObject.AddComponent<LayoutElement>();
		hrValLe.flexibleWidth = 1f;
		hrValLe.preferredHeight = 32f;

		GameObject div = UiPrimitives.CreateChild(col.transform, "Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image divImg = div.GetComponent<Image>();
		divImg.color = MonitorDivider;
		divImg.raycastTarget = false;
		UiPrimitives.SetFixedHeight(div.GetComponent<LayoutElement>(), 1f, flexibleWidth: 1f);

		GameObject healthRow = ScreenBuilder.CreateRow(col.transform, "HealthHeader", height: 22f, spacing: 4f);
		TextMeshProUGUI healthCap = UiPrimitives.CreateLabel(healthRow.transform, "HEALTH", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		healthCap.alignment = TextAlignmentOptions.MidlineLeft;
		healthCap.enableWordWrapping = false;
		healthCap.raycastTarget = false;
		healthCap.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI healthVal = UiPrimitives.CreateLabel(healthRow.transform, "-", 18f, ScreenTheme.TextPrimary, FontStyles.Bold);
		healthVal.alignment = TextAlignmentOptions.MidlineRight;
		healthVal.enableWordWrapping = false;
		healthVal.enableAutoSizing = true;
		healthVal.fontSizeMin = 13f;
		healthVal.fontSizeMax = 18f;
		healthVal.raycastTarget = false;

		var (barFill, barImg) = MedicalGaugeRow.CreateGaugeBar(
			col.transform, "HealthBar", height: 7f, fillColor: MedicalTelemetrySnapshot.NominalBarColor);
		return (hrCap, hrUnit, hrVal, healthCap, healthVal, barFill, barImg);
	}

	/// <summary>Builds a vertical tab root container filling the available screen height.</summary>
	public static GameObject CreateTabRoot(RectTransform parent, string name) {
		GameObject go = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			go.GetComponent<VerticalLayoutGroup>(), spacing: 6f, alignment: TextAnchor.UpperLeft);
		LayoutElement le = go.GetComponent<LayoutElement>();
		le.flexibleWidth = 1f;
		le.flexibleHeight = 1f;
		return go;
	}

	/// <summary>Builds a framed dark well container for gauge rows.</summary>
	public static GameObject CreateWell(Transform parent, string name, float spacing, RectOffset padding, bool expandHeight = false, float fixedHeight = -1f) {
		GameObject well = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(well.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.WellFill, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			well.GetComponent<VerticalLayoutGroup>(), spacing: spacing, padding: padding, expandHeight: expandHeight, alignment: TextAnchor.UpperLeft);
		LayoutElement le = well.GetComponent<LayoutElement>();
		if (fixedHeight > 0f) {
			UiPrimitives.SetFixedHeight(le, fixedHeight, flexibleWidth: 1f);
		} else {
			le.flexibleWidth = 1f;
			le.flexibleHeight = 1f;
		}
		return well;
	}

	/// <summary>Builds the Injuries tab header summary and empty-state placeholder.</summary>
	public static (TextMeshProUGUI TraumaVal, RectTransform TraumaFill, Image TraumaImg, TextMeshProUGUI NoInjuries, Transform ListWell) BuildInjuriesChrome(
		Transform injuriesRoot
	) {
		GameObject summaryWell = CreateWell(injuriesRoot, "TraumaSummaryWell", spacing: 4f, padding: new RectOffset(9, 9, 6, 6), fixedHeight: 42f);
		GameObject sumRow = ScreenBuilder.CreateRow(summaryWell.transform, "TraumaRow", height: 18f, spacing: 6f);
		TextMeshProUGUI sumCap = UiPrimitives.CreateLabel(sumRow.transform, "TOTAL TRAUMA", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		sumCap.enableWordWrapping = false;
		sumCap.raycastTarget = false;
		sumCap.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI traumaVal = UiPrimitives.CreateLabel(sumRow.transform, "0%", 14f, ScreenTheme.TextPrimary, FontStyles.Bold);
		traumaVal.alignment = TextAlignmentOptions.MidlineRight;
		traumaVal.enableWordWrapping = false;
		traumaVal.raycastTarget = false;

		var (traumaFill, traumaImg) = MedicalGaugeRow.CreateGaugeBar(
			summaryWell.transform, "TraumaBar", height: 8f, fillColor: MedicalTelemetrySnapshot.NominalBarColor);

		GameObject listWell = CreateWell(injuriesRoot, "InjuryListWell", spacing: 6f, padding: new RectOffset(9, 9, 8, 8));
		TextMeshProUGUI noInjuries = UiPrimitives.CreateLabel(listWell.transform, "No injuries", 14f, ScreenTheme.TextMuted, FontStyles.Bold);
		noInjuries.alignment = TextAlignmentOptions.Center;
		noInjuries.enableWordWrapping = false;
		noInjuries.raycastTarget = false;
		LayoutElement emptyLe = noInjuries.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.flexibleHeight = 1f;
		noInjuries.gameObject.SetActive(false);

		return (traumaVal, traumaFill, traumaImg, noInjuries, listWell.transform);
	}
}

/// <summary>UIKit view hierarchy for <see cref="MedicalCartridgeAdapter"/>.</summary>
internal sealed class MedicalCartridgeView {
	private readonly MedicalGaugeRow[] _vitalRows = new MedicalGaugeRow[5];
	private readonly MedicalGaugeRow[] _injuryRows = new MedicalGaugeRow[8];

	private readonly TextMeshProUGUI _targetBadge;
	private readonly Button _holdButton;
	private readonly Button _vitalsTabButton;
	private readonly Button _injuriesTabButton;
	private readonly TextMeshProUGUI _stateBadge;

	private readonly GameObject _vitalsContainer;
	private readonly EcgWaveformGraphic _ecgGraphic;
	private readonly TextMeshProUGUI _ecgLeadLabel;
	private readonly TextMeshProUGUI _hrCaptionLabel;
	private readonly TextMeshProUGUI _hrUnitLabel;
	private readonly TextMeshProUGUI _hrValueLabel;
	private readonly TextMeshProUGUI _healthCaptionLabel;
	private readonly TextMeshProUGUI _healthValueLabel;
	private readonly RectTransform _healthBarFill;
	private readonly Image _healthBarImage;

	private readonly GameObject _injuriesContainer;
	private readonly TextMeshProUGUI _traumaValueLabel;
	private readonly RectTransform _traumaBarFill;
	private readonly Image _traumaBarImage;
	private readonly TextMeshProUGUI _noInjuriesLabel;

	/// <summary>Builds the Medical Cartridge screen inside <paramref name="content"/>.</summary>
	public MedicalCartridgeView(RectTransform content, Action onToggleHold, Action<bool> onSetTab) {
		(TextMeshProUGUI headerTitle, _targetBadge, _holdButton) = CartridgeUiHelpers.CreateHeader(
			content, "MEDICAL", onToggleHold: onToggleHold);
		_targetBadge.gameObject.SetActive(true);
		MedicalGaugeRow.AttachMedicalCrossIcon(headerTitle);

		(_vitalsTabButton, _injuriesTabButton, _stateBadge) = MedicalMonitorLayout.BuildTabBar(content, onSetTab);

		_vitalsContainer = MedicalMonitorLayout.CreateTabRoot(content, "VitalsTab");
		GameObject monitorRow = ScreenBuilder.CreateRow(_vitalsContainer.transform, "MonitorBand", height: 108f, spacing: 6f);
		(_ecgGraphic, _ecgLeadLabel) = MedicalEcgScopeBuilder.Build(monitorRow.transform);
		(_hrCaptionLabel, _hrUnitLabel, _hrValueLabel, _healthCaptionLabel, _healthValueLabel, _healthBarFill, _healthBarImage) =
			MedicalMonitorLayout.BuildHeroReadoutColumn(monitorRow.transform);

		GameObject gaugeWell = MedicalMonitorLayout.CreateWell(
			_vitalsContainer.transform, "VitalsGaugeWell", spacing: 5f, padding: new RectOffset(9, 9, 7, 7), expandHeight: true);
		for (int i = 0; i < _vitalRows.Length; i++) {
			_vitalRows[i] = MedicalGaugeRow.Create(gaugeWell.transform, $"VitalRow{i}", captionWidth: 74f, barHeight: 11f);
		}

		_injuriesContainer = MedicalMonitorLayout.CreateTabRoot(content, "InjuriesTab");
		(_traumaValueLabel, _traumaBarFill, _traumaBarImage, _noInjuriesLabel, Transform listWell) =
			MedicalMonitorLayout.BuildInjuriesChrome(_injuriesContainer.transform);
		for (int i = 0; i < _injuryRows.Length; i++) {
			_injuryRows[i] = MedicalGaugeRow.Create(listWell, $"InjuryRow{i}", captionWidth: 78f, barHeight: 12f);
		}
	}

	/// <summary>Updates the HOLD/LIVE button visual state.</summary>
	public void SetHoldState(bool held) => CartridgeUiHelpers.SetHoldState(_holdButton, held);

	/// <summary>Switches between the Vitals and Injuries tab containers.</summary>
	public void SetTab(bool injuries) {
		_vitalsContainer.SetActive(!injuries);
		_injuriesContainer.SetActive(injuries);
		CartridgeUiHelpers.SetSegmentedActive(_vitalsTabButton, !injuries);
		CartridgeUiHelpers.SetSegmentedActive(_injuriesTabButton, injuries);
	}

	/// <summary>Advances the live vector ECG waveform sweep.</summary>
	public void TickEcg(float dt, MedicalTelemetrySnapshot snap) {
		if (_ecgGraphic != null) {
			_ecgGraphic.Tick(dt, snap.LiveBpm, snap.LiveFlatline, snap.LiveWaveMode);
		}
	}

	/// <summary>Renders the current telemetry snapshot onto whichever tab is active.</summary>
	public void Render(MedicalTelemetrySnapshot snap, bool showInjuriesTab) {
		_targetBadge.text = snap.TargetLabel;
		bool showState = !string.IsNullOrEmpty(snap.StateText);
		_stateBadge.gameObject.SetActive(showState);
		if (showState) {
			_stateBadge.text = snap.StateText;
			_stateBadge.color = snap.StateColor;
		}

		if (showInjuriesTab) {
			RenderInjuriesTab(snap);
		} else {
			RenderVitalsTab(snap);
		}
	}

	private void RenderVitalsTab(MedicalTelemetrySnapshot snap) {
		_ecgLeadLabel.text = snap.LeadText;
		_ecgLeadLabel.color = ScreenTheme.TextMuted;
		_ecgGraphic.color = snap.HasTarget ? snap.LiveEcgColor : ScreenTheme.VariantDanger;

		_hrCaptionLabel.text = snap.HrCaption;
		_hrUnitLabel.text = snap.HrUnit;
		_hrValueLabel.text = snap.HasTarget ? snap.HrValue : "-";
		_hrValueLabel.color = snap.HasTarget ? snap.HrColor : ScreenTheme.TextMuted;

		_healthCaptionLabel.text = snap.HealthCaption;
		_healthValueLabel.text = snap.HasTarget ? snap.HealthValue : "-";
		_healthValueLabel.color = snap.HasTarget ? snap.HealthTextColor : ScreenTheme.TextMuted;
		_healthBarFill.anchorMax = new Vector2(snap.HasTarget ? snap.HealthRatio : 0f, 1f);
		_healthBarImage.color = snap.HasTarget ? snap.HealthBarColor : ScreenTheme.TextMuted;

		RenderVitalRows(snap);
	}

	private void RenderVitalRows(MedicalTelemetrySnapshot snap) {
		for (int i = 0; i < _vitalRows.Length; i++) {
			if (!snap.HasTarget || i >= snap.Vitals.Count) {
				_vitalRows[i].Root.SetActive(false);
			} else {
				_vitalRows[i].BindVital(snap.Vitals[i]);
			}
		}
	}

	private void RenderInjuriesTab(MedicalTelemetrySnapshot snap) {
		_traumaValueLabel.text = snap.TraumaValueText;
		_traumaValueLabel.color = snap.TraumaTextColor;
		_traumaBarFill.anchorMax = new Vector2(snap.HasTarget ? snap.TotalTraumaRatio : 0f, 1f);
		_traumaBarImage.color = snap.TraumaBarColor;

		bool showEmpty = !snap.HasTarget || !snap.AnyInjuries;
		_noInjuriesLabel.gameObject.SetActive(showEmpty);
		if (showEmpty) {
			_noInjuriesLabel.text = snap.HasTarget ? "No injuries" : "No signal";
			_noInjuriesLabel.color = ScreenTheme.TextMuted;
		}

		for (int i = 0; i < _injuryRows.Length; i++) {
			_injuryRows[i].BindInjuryOrHide(snap, i);
		}
	}
}
