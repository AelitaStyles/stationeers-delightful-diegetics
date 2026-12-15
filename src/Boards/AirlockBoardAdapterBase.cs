// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Patches;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Shared UIKit live and config adapter base for vanilla <see cref="AirlockControl"/>
/// and <see cref="AdvancedAirlockControl"/> circuitboards.
/// Uses a compact horizontal bar on 1x1 consoles, a 220-degree semicircular cabin-pressure
/// arc dial on 2x1 Wide and 1x2 Tall consoles, and an optional animated diagonal hazard stripe
/// alert driven by per-board crew presets (Off, Human, Zillian, Droid).
/// </summary>
internal abstract class AirlockBoardAdapterBase : ConsoleBoardAdapter {
	private const float HazardScrollSpeed = 0.55f;

	private static Texture2D _hazardStripeTexture;

	/// <summary>Underlying <see cref="AirlockControlBase"/> instance.</summary>
	protected readonly AirlockControlBase AirlockBoard;

	private RectTransform _contentRoot;
	private GameObject _wideBody;
	private GameObject _wideActionsCol;
	private GameObject _pressureWell;

	private GameObject _headerRow;
	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _headerBadge;

	private TextMeshProUGUI _stateLabel;
	private GameObject _arcDialHost;
	private RectTransform _arcDialRect;
	private ScreenArcGauge _pressureArc;
	private RectTransform _readoutStack;
	private TextMeshProUGUI _pressureValue;
	private TextMeshProUGUI _pressureUnitLabel;
	private ScreenGauge _pressureGauge;
	private TextMeshProUGUI _temperatureValue;

	private GameObject _hazardBanner;
	private RawImage _hazardStripes;
	private TextMeshProUGUI _hazardLabel;
	private float _hazardOffset;
	private bool _hazardActive;

	private Button _cycleButton;
	private Button _overrideButton;

	private Button _presetConfigButton;

	/// <summary>Initialises the adapter for the given <see cref="AirlockControlBase"/>.</summary>
	protected AirlockBoardAdapterBase(AirlockControlBase board) : base(board) {
		AirlockBoard = board;
	}

	/// <inheritdoc />
	public override float RefreshInterval => _hazardActive ? 0.04f : 0.10f;

	/// <summary> Whether this subtype adds extra controls beside the crew preset button in config mode.</summary>
	protected virtual bool CompactPresetConfigButton => false;

	/// <summary>
	/// Returns the authoritative airlock board (the master board when enslaved, or <see cref="AirlockBoard"/> itself).
	/// </summary>
	protected AirlockControlBase EffectiveAirlock => AirlockBoard?.MasterMotherboard as AirlockControlBase ?? AirlockBoard;

	/// <summary>Releases the procedural hazard-stripe texture on plugin shutdown.</summary>
	public static void ResetStaticAssets() {
		if (_hazardStripeTexture != null) {
			Object.Destroy(_hazardStripeTexture);
			_hazardStripeTexture = null;
		}
	}

	/// <summary>
	/// Describes the current cycle action button state, whether the airlock is actively cycling,
	/// and a short chamber state caption (such as "DEPRESSURISING" or "INTERIOR").
	/// </summary>
	protected abstract (string title, ScreenVariant variant, bool interactable, bool isTransit, string stateCaption) DescribeCycleAction(
		AirlockControlBase effective);

	/// <summary>
	/// Optional subtype-specific config role badge for <see cref="IPoweredVent"/> devices.
	/// </summary>
	protected abstract ConfigDeviceBadge DescribeVentConfigDevice(IPoweredVent vent, bool isLinked);

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		_contentRoot = content;

		(_headerTitle, _headerBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, string.Empty, height: 26f, titleSize: 15f, badgeSize: 12f);
		_headerRow = _headerTitle.transform.parent.gameObject;
		_headerRow.SetActive(false);

		_pressureWell = UiPrimitives.CreateChild(
			content, "PressureWell", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(_pressureWell.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			_pressureWell.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(16, 16, 10, 10), alignment: TextAnchor.MiddleCenter);
		UiPrimitives.SetFixedHeight(_pressureWell.GetComponent<LayoutElement>(), 112f, flexibleWidth: 1f);

		_stateLabel = UiPrimitives.CreateLabel(_pressureWell.transform, string.Empty, 14f, ScreenTheme.TextMuted, FontStyles.Bold);
		_stateLabel.alignment = TextAlignmentOptions.Center;
		_stateLabel.characterSpacing = 1.5f;
		_stateLabel.enableWordWrapping = false;
		_stateLabel.enableAutoSizing = true;
		_stateLabel.fontSizeMin = 10f;
		_stateLabel.fontSizeMax = 14f;
		_stateLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_stateLabel.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);

		// Semicircular cabin-pressure dial host activated on 2x1 Wide and 1x2 Tall consoles.
		_arcDialHost = UiPrimitives.CreateChild(
			_pressureWell.transform, "ArcDialHost", typeof(RectTransform), typeof(ScreenArcGauge), typeof(LayoutElement));
		_arcDialRect = _arcDialHost.GetComponent<RectTransform>();
		_pressureArc = _arcDialHost.GetComponent<ScreenArcGauge>();
		_pressureArc.raycastTarget = false;
		LayoutElement arcLe = _arcDialHost.GetComponent<LayoutElement>();
		arcLe.flexibleWidth = 1f;
		arcLe.flexibleHeight = 1f;
		arcLe.minHeight = 140f;
		_arcDialHost.SetActive(false);

		// Readout stack (reparented inside _arcDialHost on expanded 2x1 / 1x2 consoles).
		GameObject stackGo = UiPrimitives.CreateChild(
			_pressureWell.transform, "ReadoutStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		_readoutStack = stackGo.GetComponent<RectTransform>();
		VerticalLayoutGroup stackVlg = stackGo.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(stackVlg, spacing: 0f, expandHeight: false, alignment: TextAnchor.MiddleCenter);
		LayoutElement stackLe = stackGo.GetComponent<LayoutElement>();
		stackLe.flexibleWidth = 1f;
		stackLe.preferredHeight = 46f;

		_pressureValue = UiPrimitives.CreateLabel(_readoutStack, "0.0 kPa", 42f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_pressureValue.alignment = TextAlignmentOptions.Center;
		_pressureValue.enableWordWrapping = false;
		_pressureValue.enableAutoSizing = true;
		_pressureValue.fontSizeMin = 22f;
		_pressureValue.fontSizeMax = 42f;
		_pressureValue.raycastTarget = false;
		LayoutElement valLe = _pressureValue.gameObject.AddComponent<LayoutElement>();
		valLe.flexibleWidth = 1f;
		valLe.preferredHeight = 46f;

		_pressureUnitLabel = UiPrimitives.CreateLabel(_readoutStack, "kPa", 16f, ScreenTheme.TextMuted, FontStyles.Bold);
		_pressureUnitLabel.alignment = TextAlignmentOptions.Center;
		_pressureUnitLabel.characterSpacing = 1f;
		_pressureUnitLabel.enableWordWrapping = false;
		_pressureUnitLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_pressureUnitLabel.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);
		_pressureUnitLabel.gameObject.SetActive(false);

		_temperatureValue = UiPrimitives.CreateLabel(_pressureWell.transform, "-", 18f, ScreenTheme.TextMuted, FontStyles.Bold);
		_temperatureValue.alignment = TextAlignmentOptions.Center;
		_temperatureValue.enableWordWrapping = false;
		_temperatureValue.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_temperatureValue.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 1f);
		_temperatureValue.gameObject.SetActive(false);

		// Flat horizontal pressure bar (shown on compact 1x1 Square consoles).
		_pressureGauge = ScreenDisplayBuilder.CreateGauge(
			_pressureWell.transform, initialValue: 0f, variant: ScreenVariant.Neutral, vertical: false, thickness: 20f);

		// Animated diagonal red hazard stripe banner (Signage-style), visible only on active crew hazard.
		BuildHazardBanner(content);

		_cycleButton = ScreenButtonBuilder.CreateActionPad(
			content,
			title: "NOT SET UP",
			onClick: OnCycleClicked,
			variant: ScreenVariant.Neutral,
			height: -1f
		);

		_overrideButton = ScreenButtonBuilder.CreateActionPad(
			content,
			title: "EMERGENCY OVERRIDE",
			onClick: OnEmergencyOverrideClicked,
			variant: ScreenVariant.Danger,
			height: 58f
		);
		_overrideButton.gameObject.SetActive(false);

		// Two-column container activated on wide (1x2 landscape) consoles: chamber dial left, full-height action column right.
		_wideBody = ScreenLayoutBuilder.CreateWideRow(content, "AirlockWideBody");
		_wideActionsCol = ScreenLayoutBuilder.CreateFlexColumn(_wideBody.transform, "AirlockWideActions", flexibleWidth: 0.88f, spacing: 10f);
	}

	/// <summary>Builds the top diagonal-stripe hazard banner shown during active airlock cycling.</summary>
	private void BuildHazardBanner(Transform parent) {
		_hazardBanner = UiPrimitives.CreateChild(
			parent, "HazardBanner", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Mask), typeof(LayoutElement));
		Image maskBg = UiPrimitives.ConfigureSlicedImage(_hazardBanner.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: false);
		maskBg.color = ScreenTheme.WellFill;
		UnityEngine.UI.Mask mask = _hazardBanner.GetComponent<UnityEngine.UI.Mask>();
		mask.showMaskGraphic = true;
		UiPrimitives.SetFixedHeight(_hazardBanner.GetComponent<LayoutElement>(), 38f, flexibleWidth: 1f);

		GameObject stripesGo = UiPrimitives.CreateChild(_hazardBanner.transform, "HazardStripes", typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(stripesGo.GetComponent<RectTransform>());
		_hazardStripes = stripesGo.GetComponent<RawImage>();
		_hazardStripes.texture = GetHazardStripeTexture();
		_hazardStripes.uvRect = new Rect(0f, 0f, 7f, 1.1f);
		_hazardStripes.color = ScreenTheme.VariantDanger;
		_hazardStripes.raycastTarget = false;

		Image innerCard = UiPrimitives.CreateStretchedImage(
			_hazardBanner.transform,
			"HazardInner",
			ScreenAssets.FlatFill,
			UiTheme.Rgb(24, 14, 16),
			raycastTarget: false,
			sliced: true,
			offsetMin: new Vector2(6f, 5f),
			offsetMax: new Vector2(-6f, -5f)
		);

		_hazardLabel = UiPrimitives.CreateCenteredLabel(
			innerCard.transform, "TOXIC AIR", fontSize: 15f, color: UiTheme.Rgb(255, 110, 110), style: FontStyles.Bold);
		_hazardLabel.characterSpacing = 1.5f;
		_hazardLabel.enableWordWrapping = false;
		_hazardBanner.SetActive(false);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_wideBody == null || _pressureWell == null || _cycleButton == null || _overrideButton == null) {
			return;
		}

		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		bool expanded = isWide || isTall;

		_wideBody.SetActive(isWide);
		_arcDialHost.SetActive(expanded);
		_pressureGauge.gameObject.SetActive(!expanded);
		_temperatureValue.gameObject.SetActive(expanded);

		VerticalLayoutGroup wellGroup = _pressureWell.GetComponent<VerticalLayoutGroup>();
		LayoutElement wellLe = _pressureWell.GetComponent<LayoutElement>();
		LayoutElement stackLe = _readoutStack.GetComponent<LayoutElement>();
		LayoutElement valLe = _pressureValue.GetComponent<LayoutElement>();
		LayoutElement cycleLe = _cycleButton.GetComponent<LayoutElement>();
		LayoutElement overrideLe = _overrideButton.GetComponent<LayoutElement>();
		LayoutElement hazardLe = _hazardBanner.GetComponent<LayoutElement>();

		UiPrimitives.SetFixedHeight(hazardLe, expanded ? 46f : 36f, flexibleWidth: 1f);

		if (expanded) {
			// Place the big number + subtle unit line inside the inner bowl of the semicircular arc,
			// with temperature docked cleanly beneath the arc open mouth.
			stackLe.ignoreLayout = true;
			_readoutStack.SetParent(_arcDialHost.transform, worldPositionStays: false);
			_readoutStack.anchorMin = new Vector2(0.5f, 0.5f);
			_readoutStack.anchorMax = new Vector2(0.5f, 0.5f);
			_readoutStack.pivot = new Vector2(0.5f, 0.5f);
			_pressureUnitLabel.gameObject.SetActive(true);
			_temperatureValue.transform.SetAsLastSibling();

			_pressureValue.fontSizeMax = isTall ? 58f : 52f;
			valLe.preferredHeight = isTall ? 60f : 54f;
			valLe.minHeight = isTall ? 60f : 54f;
			wellGroup.spacing = 6f;
			wellGroup.padding = new RectOffset(20, 20, 14, 14);
			wellGroup.childForceExpandHeight = false;
		} else {
			stackLe.ignoreLayout = false;
			_pressureUnitLabel.gameObject.SetActive(false);
			_readoutStack.SetParent(_pressureWell.transform, worldPositionStays: false);
			_readoutStack.SetSiblingIndex(2);
			stackLe.preferredHeight = 46f;

			_pressureValue.fontSizeMax = 42f;
			valLe.preferredHeight = 46f;
			valLe.minHeight = 46f;
			wellGroup.spacing = 6f;
			wellGroup.padding = new RectOffset(16, 16, 10, 10);
			wellGroup.childForceExpandHeight = false;
		}

		if (isWide) {
			ScreenLayoutBuilder.ReparentInOrder(_wideBody.transform, 0, _pressureWell.transform, _wideActionsCol.transform);
			ScreenLayoutBuilder.ReparentInOrder(_wideActionsCol.transform, 0, _hazardBanner.transform, _cycleButton.transform, _overrideButton.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(wellLe, flexibleWidth: 1.32f, flexibleHeight: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(cycleLe, flexibleWidth: 1f, flexibleHeight: 1f);
			UiPrimitives.SetFixedHeight(overrideLe, 86f, flexibleWidth: 1f);
			wellGroup.spacing = 4f;
			wellGroup.padding = new RectOffset(16, 16, 10, 10);
		} else if (isTall) {
			ScreenLayoutBuilder.ReparentInOrder(
				_contentRoot, 1, _pressureWell.transform, _hazardBanner.transform, _cycleButton.transform, _overrideButton.transform);
			ScreenLayoutBuilder.SetFlexibleLayout(wellLe, flexibleWidth: 1f, flexibleHeight: 1f);
			UiPrimitives.SetFixedHeight(cycleLe, 164f, flexibleWidth: 1f);
			UiPrimitives.SetFixedHeight(overrideLe, 76f, flexibleWidth: 1f);
		} else {
			ScreenLayoutBuilder.ReparentInOrder(
				_contentRoot, 1, _pressureWell.transform, _hazardBanner.transform, _cycleButton.transform, _overrideButton.transform);
			UiPrimitives.SetFixedHeight(wellLe, 118f, flexibleWidth: 1f);
			ScreenLayoutBuilder.SetFlexibleLayout(cycleLe, flexibleWidth: 1f, flexibleHeight: 1f);
			UiPrimitives.SetFixedHeight(overrideLe, 58f, flexibleWidth: 1f);
		}
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (AirlockBoard == null) {
			return;
		}

		AirlockControlBase effective = EffectiveAirlock;
		string customTitle = GetCustomConsoleTitle();
		bool showHeader = !string.IsNullOrEmpty(customTitle);
		_headerRow.SetActive(showHeader);
		if (showHeader) {
			_headerTitle.text = customTitle;
			_headerBadge.text = string.Empty;
		}

		var (title, variant, interactable, isTransit, stateCaption) = DescribeCycleAction(effective);

		bool hasSensors = effective.GasSensors != null && effective.GasSensors.Count > 0;
		string hazardText = null;

		bool expanded = CurrentLayout != ScreenAspectLayout.Square;

		if (!hasSensors) {
			_pressureValue.text = "-";
			_pressureValue.color = ScreenTheme.TextMuted;
			_pressureUnitLabel.gameObject.SetActive(false);
			_pressureGauge.SetValue(0f);
			_pressureGauge.SetVariant(ScreenVariant.Neutral);
			_pressureArc?.SetState(0f, ScreenVariant.Neutral);
			if (_temperatureValue != null) {
				_temperatureValue.text = "-";
			}
		} else {
			ReadChamberSensorData(
				effective,
				out double pressureKpa,
				out double tempKelvin,
				out bool ignited,
				out double o2Ratio,
				out double volRatio,
				out double co2Ratio,
				out double toxRatio,
				out double acidRatio
			);

			double targetRefKpa = ResolveReferenceTargetKpa(effective);
			double armstrong = Chemistry.ArmstrongLimit.ToDouble();

			AtmosSeverity severity = ControlBoardFormatting.ClassifyAirlockPressure(pressureKpa, armstrong, targetRefKpa);
			string formattedPressure = ControlBoardFormatting.FormatPressureKpa(pressureKpa);
			if (expanded) {
				int unitBreak = formattedPressure.LastIndexOf(' ');
				if (unitBreak > 0) {
					_pressureValue.text = formattedPressure.Substring(0, unitBreak);
					_pressureUnitLabel.text = formattedPressure.Substring(unitBreak + 1);
					_pressureUnitLabel.gameObject.SetActive(true);
				} else {
					_pressureValue.text = formattedPressure;
					_pressureUnitLabel.gameObject.SetActive(false);
				}
			} else {
				_pressureValue.text = formattedPressure;
				_pressureUnitLabel.gameObject.SetActive(false);
			}
			_pressureValue.color = ScreenTheme.TextPrimary;

			float gaugeFill = targetRefKpa > 0.5 ? Mathf.Clamp01((float)(pressureKpa / targetRefKpa)) : 0f;
			ScreenVariant gaugeVariant = isTransit
				? ScreenVariant.Warning
				: severity switch {
					AtmosSeverity.Critical => ScreenVariant.Danger,
					AtmosSeverity.Caution => ScreenVariant.Warning,
					_ => ScreenVariant.Success
				};
			_pressureGauge.SetValue(gaugeFill);
			_pressureGauge.SetVariant(gaugeVariant);
			_pressureArc?.SetState(gaugeFill, gaugeVariant);

			if (_temperatureValue != null && _temperatureValue.gameObject.activeSelf) {
				_temperatureValue.text = ControlBoardFormatting.FormatCelsiusFromKelvin(tempKelvin);
			}

			AirlockCrewPreset preset = AirlockCrewPresets.Get(effective.ReferenceId);
			bool checkBreathability = string.Equals(stateCaption, "INTERIOR", System.StringComparison.Ordinal);
			hazardText = ControlBoardFormatting.EvaluateAirlockHazard(
				preset,
				checkBreathability,
				ignited,
				pressureKpa,
				tempKelvin,
				o2Ratio,
				volRatio,
				co2Ratio,
				toxRatio,
				acidRatio
			);
		}

		_hazardActive = !string.IsNullOrEmpty(hazardText);
		bool hazardChanged = _hazardBanner.activeSelf != _hazardActive;
		_hazardBanner.SetActive(_hazardActive);
		if (_hazardActive) {
			_hazardLabel.text = hazardText;
			_hazardOffset = (Time.unscaledTime * HazardScrollSpeed) % 1f;
			if (_hazardStripes != null) {
				_hazardStripes.uvRect = new Rect(_hazardOffset, 0f, 7f, 1.1f);
			}
		}

		// Keep _stateLabel active at a fixed 18 px slot so the pressure readout and arc dial
		// never jump vertically when transitioning between settled and transit captions.
		_stateLabel.gameObject.SetActive(true);
		if (!string.IsNullOrEmpty(stateCaption)) {
			_stateLabel.text = stateCaption;
			_stateLabel.color = isTransit ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
		} else {
			_stateLabel.text = string.Empty;
		}

		bool showOverride = isTransit && DiegeticsConfig.IsSafeAirlockCancelEnabled;
		bool overrideChanged = _overrideButton.gameObject.activeSelf != showOverride;
		_cycleButton.interactable = interactable;
		ScreenButtonBuilder.SetActionPadState(_cycleButton, variant, title);
		_overrideButton.gameObject.SetActive(showOverride);
		_overrideButton.interactable = showOverride;

		// On tall (2x1) consoles, split the fixed 164 px action budget between Cancel and Emergency Override
		// (77 + 10 spacing + 77 = 164 px) so the upper pressure dial well never resizes or shifts mid-cycle.
		if (CurrentLayout == ScreenAspectLayout.Tall) {
			UiPrimitives.SetFixedHeight(
				_cycleButton.GetComponent<LayoutElement>(),
				showOverride ? 77f : 164f,
				flexibleWidth: 1f
			);
			UiPrimitives.SetFixedHeight(
				_overrideButton.GetComponent<LayoutElement>(),
				77f,
				flexibleWidth: 1f
			);
		}

		if (expanded && _arcDialRect != null) {
			if (hazardChanged || overrideChanged) {
				LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
			}
			SyncArcReadoutPlacement();
		}
	}

	/// <inheritdoc />
	public override void BuildConfigExtras(RectTransform extrasContainer) {
		_presetConfigButton = ScreenButtonBuilder.Create(
			extrasContainer,
			"Alerts: Off",
			OnCyclePresetClicked,
			height: 32f,
			width: CompactPresetConfigButton ? 138f : -1f,
			variant: ScreenVariant.Neutral
		);
	}

	/// <inheritdoc />
	public override void RefreshConfigExtras() {
		if (AirlockBoard == null || _presetConfigButton == null) {
			return;
		}
		AirlockControlBase effective = EffectiveAirlock;
		AirlockCrewPreset preset = AirlockCrewPresets.Get(effective.ReferenceId);
		ScreenButtonBuilder.SetLabel(_presetConfigButton, "Alerts: " + ControlBoardFormatting.FormatCrewPresetName(preset));
		ScreenButtonBuilder.SetVariant(_presetConfigButton, preset == AirlockCrewPreset.Off ? ScreenVariant.Neutral : ScreenVariant.Light);
		_presetConfigButton.interactable = AirlockBoard.MasterMotherboard == null;
	}

	/// <summary>Cycles the airlock's atmosphere preset (Standard / Mars / Venus / Vulcan / Lunar) and syncs it.</summary>
	private void OnCyclePresetClicked() {
		if (AirlockBoard == null || AirlockBoard.MasterMotherboard != null) {
			return;
		}
		AirlockCrewPresets.CycleNext(AirlockBoard);
		RefreshConfigExtras();
		ConsoleBoardHost.NotifyDirty(AirlockBoard);
	}

	/// <inheritdoc />
	public override ConfigDeviceBadge? DescribeConfigDevice(Device device) {
		if (AirlockBoard == null || device == null) {
			return null;
		}

		bool isLinked = AirlockBoard.LinkedDevices != null && AirlockBoard.LinkedDevices.Contains(device);

		if (device is Door door) {
			if (door == AirlockBoard.ExteriorAirlock) {
				return new ConfigDeviceBadge("EXTERIOR", ScreenTheme.VariantSuccess);
			}
			if (door == AirlockBoard.InteriorAirlock) {
				return new ConfigDeviceBadge("INTERIOR", ScreenTheme.VariantSuccess);
			}
			if (!AirlockBoard.ExteriorAirlock) {
				return new ConfigDeviceBadge("+ EXTERIOR", ScreenTheme.TextMuted);
			}
			if (!AirlockBoard.InteriorAirlock) {
				return new ConfigDeviceBadge("+ INTERIOR", ScreenTheme.TextMuted);
			}
			return new ConfigDeviceBadge("FULL", ScreenTheme.TextMuted, canInteract: false);
		}

		if (device is IPoweredVent vent) {
			return DescribeVentConfigDevice(vent, isLinked);
		}

		Color badgeColor = isLinked ? ScreenTheme.VariantSuccess : ScreenTheme.TextMuted;
		if (device is WallLight) {
			return new ConfigDeviceBadge("LIGHT", badgeColor);
		}
		if (device is Speaker) {
			return new ConfigDeviceBadge("SPEAKER", badgeColor);
		}
		if (device is GasSensor) {
			return new ConfigDeviceBadge("SENSOR", badgeColor);
		}

		return null;
	}

	/// <summary>Repositions the pressure value/unit readout vertically to stay centred within the arc gauge.</summary>
	private void SyncArcReadoutPlacement() {
		Rect hostRect = _arcDialRect.rect;
		if (hostRect.width <= 24f || hostRect.height <= 24f) {
			return;
		}
		ScreenArcGauge.ComputeGeometry(hostRect, out Vector2 arcCenter, out float radius, out float thickness);
		float innerBowlWidth = Mathf.Max(96f, (radius - thickness * 0.85f) * 1.68f);
		_readoutStack.sizeDelta = new Vector2(innerBowlWidth, 84f);
		// Position the stacked value + kPa inside the optical centre of the semicircular bowl.
		Vector2 localOffset = new(arcCenter.x - hostRect.center.x, (arcCenter.y - hostRect.center.y) + radius * 0.14f);
		_readoutStack.anchoredPosition = localOffset;
	}

	/// <summary>Resolves the reference target pressure in kPa used to scale the pressure arc gauge.</summary>
	private static double ResolveReferenceTargetKpa(AirlockControlBase effective) {
		if (effective is AdvancedAirlockControl adv) {
			double target = adv.AirlockControlState is AdvancedAirlockState.PressurizedExternal or AdvancedAirlockState.PressurizingExternal
				? adv.PressureExternal.ToDouble()
				: adv.PressureInternal.ToDouble();
			if (target > 1.0) {
				return target;
			}
		}
		return Chemistry.OneAtmosphere.ToDouble();
	}

	/// <summary>Reads averaged chamber pressure, temperature, and gas composition ratios under the sensor lock.</summary>
	private static void ReadChamberSensorData(
		AirlockControlBase effective,
		out double pressureKpa,
		out double tempKelvin,
		out bool ignited,
		out double oxygenRatio,
		out double volatilesRatio,
		out double carbonDioxideRatio,
		out double toxicOtherRatio,
		out double acidRatio
	) {
		pressureKpa = 0.0;
		tempKelvin = 0.0;
		ignited = false;
		oxygenRatio = 0.0;
		volatilesRatio = 0.0;
		carbonDioxideRatio = 0.0;
		toxicOtherRatio = 0.0;
		acidRatio = 0.0;

		lock (effective._lockGasSensors) {
			var sensors = effective.GasSensors;
			if (sensors == null || sensors.Count == 0) {
				return;
			}
			double pSum = 0.0;
			double tSum = 0.0;
			int pCount = 0;
			int tCount = 0;
			int atmosCount = 0;

			for (int i = 0; i < sensors.Count; i++) {
				GasSensor sensor = sensors[i];
				if (sensor == null) {
					continue;
				}
				if (sensor.AirIgnited) {
					ignited = true;
				}
				double p = sensor.AirPressure.ToDouble();
				if (!double.IsNaN(p) && !double.IsInfinity(p)) {
					pSum += p;
					pCount++;
				}
				double k = sensor.AirTemperature.ToDouble();
				if (!double.IsNaN(k) && !double.IsInfinity(k) && k > 0.01) {
					tSum += k;
					tCount++;
				}
				Atmosphere air = sensor.WorldAtmosphere;
				if (air != null && air.TotalMoles.ToDouble() > 0.0001) {
					atmosCount++;
					oxygenRatio += air.GetGasTypeRatio(Chemistry.GasType.Oxygen);
					volatilesRatio += air.GetGasTypeRatio(Chemistry.GasType.Methane)
						+ air.GetGasTypeRatio(Chemistry.GasType.Hydrogen);
					carbonDioxideRatio += air.GetGasTypeRatio(Chemistry.GasType.CarbonDioxide);
					toxicOtherRatio += air.GetGasTypeRatio(Chemistry.GasType.Pollutant)
						+ air.GetGasTypeRatio(Chemistry.GasType.NitrousOxide)
						+ air.GetGasTypeRatio(Chemistry.GasType.Hydrazine)
						+ air.GetGasTypeRatio(Chemistry.GasType.Ozone)
						+ air.GetGasTypeRatio(Chemistry.GasType.Silanol);
					acidRatio += air.GetGasTypeRatio(Chemistry.GasType.HydrochloricAcid)
						+ air.GetGasTypeRatio(Chemistry.GasType.LiquidHydrochloricAcid);
				}
			}

			if (pCount > 0) {
				pressureKpa = pSum / pCount;
			}
			if (tCount > 0) {
				tempKelvin = tSum / tCount;
			}
			if (atmosCount > 0) {
				double inv = 1.0 / atmosCount;
				oxygenRatio *= inv;
				volatilesRatio *= inv;
				carbonDioxideRatio *= inv;
				toxicOtherRatio *= inv;
				acidRatio *= inv;
			}
		}
	}

	/// <summary>Returns the cached procedural diagonal caution-stripe texture for the cycling banner.</summary>
	private static Texture2D GetHazardStripeTexture() {
		if (_hazardStripeTexture != null) {
			return _hazardStripeTexture;
		}

		const int size = 64;
		const int stripeCount = 2;
		Color[] pixels = new Color[size * size];
		float period = (float)size / stripeCount;
		float halfPeriod = period * 0.5f;

		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				float phase = (x + y + 1f) % period;
				float rise = Mathf.Clamp01(phase / 1.2f);
				float fall = Mathf.Clamp01((halfPeriod - phase) / 1.2f);
				pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Min(rise, fall));
			}
		}

		Texture2D tex = new(size, size, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Repeat,
			hideFlags = HideFlags.HideAndDontSave
		};
		tex.SetPixels(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		_hazardStripeTexture = tex;
		return tex;
	}

	/// <summary>Triggers a cycle or safe cancel depending on whether the airlock is currently in transit.</summary>
	private void OnCycleClicked() {
		if (AirlockBoard == null) {
			return;
		}
		var (_, _, interactable, isTransit, _) = DescribeCycleAction(EffectiveAirlock);
		if (!interactable) {
			return;
		}
		if (isTransit && DiegeticsConfig.IsSafeAirlockCancelEnabled) {
			AirlockControlPatches.SendSafeCancel(AirlockBoard);
		} else {
			AirlockBoard.ButtonCycleAirlock();
		}
		ConsoleBoardHost.NotifyDirty(AirlockBoard);
	}

	/// <summary>Sends an emergency override command to stop vents and open the opposite door immediately.</summary>
	private void OnEmergencyOverrideClicked() {
		if (AirlockBoard == null) {
			return;
		}
		AirlockControlPatches.SendEmergencyOverride(AirlockBoard);
		ConsoleBoardHost.NotifyDirty(AirlockBoard);
	}
}
