// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Builds the monochrome industrial-amber holographic UI hierarchy hosted inside a
/// <see cref="VisorOverlayHost"/> for the Helmet Visor HUD and Biometrics Sensor Lenses.
/// </summary>
internal static partial class VisorHudBuilder {
	public const float ReferenceHeight = 720f;
	public const int MaxWarningBadges = 6;
	public const int MaxCommsMessages = 4;
	public const int CompassMarkerCount = 24;
	public const int InlinePipCount = 5;
	public const float CompassTapeHalfWidth = 112f;
	public const float CompassPixelsPerDegree = 2.2f;
	public const float WarningRowWidth = 220f;
	public const float CommsPanelWidth = 244f;
	public const float WarningRowHeight = 22f;
	public const float WarningPipWidth = 3.5f;
	public const float WarningPipHeight = 15f;
	public const float FlightRailHeight = 92f;
	public const float LeftPanelWidth = 248f;
	public const float RightPanelWidth = 214f;

	// Strict 4-level HUD typographic hierarchy
	public const float FontPrimary = 16.5f;
	public const float FontSecondary = 13f;
	public const float FontHeader = 10.5f;
	public const float FontSubUnit = 10f;

	/// <summary>Primary monochrome amber projection colour (multiplied by VisorOverlayHost root opacity).</summary>
	public static readonly Color AmberPrimary = UiTheme.Rgb(255, 182, 62, 1.00f);

	/// <summary>Secondary amber for supporting telemetry, clock time, and subordinate units.</summary>
	public static readonly Color AmberSecondary = UiTheme.Rgb(255, 174, 54, 0.84f);

	/// <summary>Quiet uppercase section-header amber (recedes cleanly behind active telemetry).</summary>
	public static readonly Color AmberHeader = UiTheme.Rgb(255, 170, 50, 0.72f);

	/// <summary>Dim amber reserved strictly for structural hairlines, ticks, and framing brackets.</summary>
	public static readonly Color AmberDim = UiTheme.Rgb(255, 166, 46, 0.56f);

	/// <summary>Faint unlit phosphor segment colour.</summary>
	public static readonly Color AmberUnlit = UiTheme.Rgb(255, 162, 42, 0.24f);

	/// <summary>Surplus P1 green CRT primary colour for disposable Emergency Suit telemetry.</summary>
	public static readonly Color P1GreenPrimary = UiTheme.Rgb(98, 255, 118, 1.00f);

	/// <summary>Surplus P1 green CRT secondary colour for legal notices and subordinate units.</summary>
	public static readonly Color P1GreenSecondary = UiTheme.Rgb(92, 242, 112, 0.90f);

	/// <summary>Surplus P1 green CRT section-header colour.</summary>
	public static readonly Color P1GreenHeader = UiTheme.Rgb(98, 248, 116, 0.86f);

	/// <summary>Surplus P1 green CRT hairline divider colour.</summary>
	public static readonly Color P1GreenDim = UiTheme.Rgb(86, 232, 106, 0.62f);

	/// <summary>Bright orange-amber for active warnings.</summary>
	public static readonly Color WarningOrange = UiTheme.Rgb(255, 120, 24, 1.00f);

	/// <summary>Critical red for critical alarms and escalations.</summary>
	public static readonly Color CriticalRed = UiTheme.Rgb(255, 62, 48, 1.00f);

	/// <summary>High-contrast dark ink used strictly over solid-opacity alert bars and badges.</summary>
	public static readonly Color DarkInk = UiTheme.Rgb(14, 9, 4, 1.00f);

	/// <summary>
	/// Optical framing profile adapted to the worn helmet's physical visor viewport (or Sensor Lenses).
	/// </summary>
	internal enum VisorProfile : byte {
		None = 0,
		SpaceHelmet,
		EmergencyHelmet,
		HardsuitHelmet,
		HarmHelmet,
		SensorLenses
	}

	/// <summary>
	/// Holds references to all live HUD elements constructed by <see cref="Build"/>.
	/// </summary>
	internal sealed class HudElements {
		public VisorOverlayHost Host;

		// Layout root transforms adjusted per helmet / lenses profile
		public RectTransform CornerTL;
		public RectTransform CornerTR;
		public RectTransform CornerBL;
		public RectTransform CornerBR;
		public RectTransform CompassRect;
		public RectTransform CommsRect;
		public RectTransform WarningsRect;
		public RectTransform BottomLeftRect;
		public RectTransform BottomRightRect;
		public RectTransform FlightLeftRect;
		public RectTransform FlightRightRect;

		// Cached list of all HUD graphics modulated by the element-only rolling CRT phosphor refresh wave
		public Graphic[] CrtSweepGraphics;

		// Staggered boot-sweep canvas groups
		public CanvasGroup CornersGroup;
		public CanvasGroup CompassGroup;
		public CanvasGroup ExternalGroup;
		public CanvasGroup SuitCanvasGroup;
		public CanvasGroup BiometricsCanvasGroup;

		// Top centre sliding compass + drop-down alert banner
		public readonly List<CompassMarkerSlot> CompassMarkers = new(CompassMarkerCount);
		public TextMeshProUGUI CompassHeading;
		public GameObject CompassBannerRoot;
		public RectTransform CompassBannerContent;
		public CanvasGroup CompassBannerGroup;
		public RectTransform CompassStripeLeftRect;
		public RectTransform CompassStripeRightRect;
		public RawImage CompassStripeLeft;
		public RawImage CompassStripeRight;
		public TextMeshProUGUI CompassBannerLabel;

		// Top left contextual comms feed (multiplayer text chat + Player Communications VOX mode)
		public GameObject CommsContainer;
		public CanvasGroup CommsGroup;
		public TextMeshProUGUI CommsVoiceLabel;
		public readonly List<CommsMessageSlot> CommsSlots = new(MaxCommsMessages);
		public GameObject CommsComposeRoot;
		public TextMeshProUGUI CommsComposeText;

		// Top right contextual warning badges
		public GameObject WarningsContainer;
		public readonly List<WarningBadgeSlot> WarningBadges = new(MaxWarningBadges);

		// Bottom left: Biometrics (single-line ECG + BPM/status badge + Food/Water pips) + Suit Hardware
		public GameObject BiometricsGroup;
		public TextMeshProUGUI BiometricsHeader;
		public Stationeers.SensoryKit.EcgWaveformGraphic EcgGraphic;
		public Image EcgBpmBadgeBg;
		public TextMeshProUGUI EcgBpmValue;
		public TextMeshProUGUI EcgBpmUnit;
		public VisorInlineMetric FoodItem;
		public VisorInlineMetric WaterItem;

		public GameObject SuitGroup;
		public TextMeshProUGUI SuitHeaderText;
		public Image SuitHeaderRule;
		public GameObject SuitStripRow;
		public GameObject EmergencyIntegrityRow;
		public VisorInlineMetric EmergencyIntegrityItem;
		public TextMeshProUGUI EmergencyIntegrityLabel;
		public TextMeshProUGUI SuitPressure;
		public TextMeshProUGUI SuitTemp;
		public VisorInlineMetric BatteryItem;
		public VisorInlineMetric AirItem;
		public VisorInlineMetric WasteItem;
		public VisorInlineMetric CoolantItem;
		public VisorInlineMetric FilterItem;

		// Bottom right: External world (or Emergency Suit legal disclaimer in budget mode)
		public GameObject ExternalHeaderRow;
		public GameObject ExternalAtmosRow;
		public Image ExternalRuleLeft;
		public Image ExternalStatusBg;
		public TextMeshProUGUI ExternalStatusLabel;
		public TextMeshProUGUI ExternalPressure;
		public TextMeshProUGUI ExternalTemp;
		public TextMeshProUGUI ExternalClock;
		public GameObject EmergencyDisclaimerRoot;

		// Contextual EVA jetpack flight brackets flanking the crosshair
		public GameObject FlightRoot;
		public CanvasGroup FlightGroup;
		public RectTransform FlightVectorRect;
		public Image FlightVectorIcon;
		public RectTransform FlightVSpeedCaret;
		public TextMeshProUGUI FlightVSpeedText;
		public TextMeshProUGUI FlightSpeedText;
		public RectTransform FlightPropFill;
		public Image FlightPropFillImage;
		public Image FlightThrusterIcon;
		public TextMeshProUGUI FlightThrustText;
		public TextMeshProUGUI FlightPropText;
	}

	/// <summary>
	/// Compact inline status item for a single-row visor strip: monochrome icon paired with either
	/// 5 phosphor pips (for percentage ratios) or a direct numeric readout (for pressures/states).
	/// </summary>
	internal sealed class VisorInlineMetric {
		public GameObject Root;
		public RectTransform IconSlot;
		public LayoutElement IconSlotLayout;
		public Image Icon;
		public GameObject PipsRoot;
		public Image[] Pips;
		public TextMeshProUGUI Value;

		/// <summary>
		/// Assigns a tight-cropped <paramref name="sprite"/> and sizes its layout slot from its true aspect ratio
		/// and complexity-adjusted <paramref name="opticalHeight"/> (plus optional <paramref name="minSlotWidth"/>
		/// to align stacked rows).
		/// </summary>
		public void SetIcon(Sprite sprite, float opticalHeight, float minSlotWidth = 0f) {
			if (Icon == null) return;
			Icon.sprite = sprite;

			float aspect = (sprite != null && sprite.rect.height > 0.01f)
				? (sprite.rect.width / sprite.rect.height)
				: 1f;
			float iconWidth = Mathf.Round(opticalHeight * aspect * 2f) * 0.5f;
			Icon.rectTransform.sizeDelta = new Vector2(iconWidth, opticalHeight);

			float slotWidth = Mathf.Max(iconWidth, minSlotWidth);
			if (IconSlot != null) {
				IconSlot.sizeDelta = new Vector2(slotWidth, opticalHeight);
			}
			if (IconSlotLayout != null) {
				IconSlotLayout.minWidth = slotWidth;
				IconSlotLayout.preferredWidth = slotWidth;
				IconSlotLayout.minHeight = opticalHeight;
				IconSlotLayout.preferredHeight = opticalHeight;
			}
		}

		/// <summary>
		/// Displays a percentage metric as 5 phosphor pips beside the icon (no redundant '%' text).
		/// </summary>
		public void SetPips(float ratio, Color accentColor) {
			if (PipsRoot != null && !PipsRoot.activeSelf) PipsRoot.SetActive(true);
			if (Value != null && Value.gameObject.activeSelf) Value.gameObject.SetActive(false);

			float clamped = Mathf.Clamp01(ratio);
			int filled = clamped <= 0.001f ? 0 : Mathf.Clamp(Mathf.CeilToInt(clamped * Pips.Length), 1, Pips.Length);
			Color pipCol = new(accentColor.r, accentColor.g, accentColor.b, accentColor.a * 0.96f);
			Color unlitCol = new(accentColor.r, accentColor.g, accentColor.b, accentColor.a * 0.24f);

			if (Icon != null) Icon.color = accentColor;
			for (int i = 0; i < Pips.Length; i++) {
				Pips[i].color = i < filled ? pipCol : unlitCol;
			}
		}

		/// <summary>
		/// Displays a direct numeric/state metric (e.g. tank pressure in MPa/kPa) beside the icon with no pips.
		/// </summary>
		public void SetText(string valueText, Color accentColor) {
			if (PipsRoot != null && PipsRoot.activeSelf) PipsRoot.SetActive(false);
			if (Value != null && !Value.gameObject.activeSelf) Value.gameObject.SetActive(true);

			if (Icon != null) Icon.color = accentColor;
			if (Value != null) {
				Value.text = valueText;
				Value.color = accentColor;
			}
		}
	}

	/// <summary>
	/// Pre-allocated message row inside the top-left contextual visor <c>COMMS</c> feed.
	/// </summary>
	internal sealed class CommsMessageSlot {
		public GameObject Root;
		public CanvasGroup Group;
		public Image Pip;
		public TextMeshProUGUI Text;
	}

	/// <summary>
	/// Pre-allocated warning row inside the top-right contextual warning strip.
	/// </summary>
	internal sealed class WarningBadgeSlot {
		public GameObject Root;
		public RectTransform ContentRect;
		public CanvasGroup Group;
		public RectTransform BarRect;
		public Image AccentBar;
		public TextMeshProUGUI Label;
		public string ActiveKey;
		public bool IsCritical;
	}

	/// <summary>
	/// Pre-allocated cardinal label or minor degree tick on the sliding compass tape.
	/// </summary>
	internal sealed class CompassMarkerSlot {
		public float Degrees;
		public RectTransform Rect;
		public Graphic Graphic;
		public Color BaseColor;
	}

	/// <summary>
	/// Constructs the complete visor HUD inside a new <see cref="VisorOverlayHost"/>,
	/// or returns <c>null</c> if the helmet overlay is not yet available.
	/// </summary>
	public static HudElements Build() {
		VisorOverlayHost host = VisorOverlayHost.TryCreate(
			"DelightfulDiegetics_VisorPivot",
			ReferenceHeight,
			frustumFillRatio: 0.84f
		);
		if (host == null) return null;

		HudElements ui = new() { Host = host };
		RectTransform canvasRect = host.CanvasRect;

		BuildCornerBrackets(canvasRect, ui);
		BuildCompass(canvasRect, ui);
		BuildCommsPanel(canvasRect, ui);
		BuildWarningsStrip(canvasRect, ui);
		BuildBottomLeftTelemetry(canvasRect, ui);
		BuildBottomRightExternal(canvasRect, ui);
		BuildFlightHud(canvasRect, ui);

		ApplyProfile(ui, VisorProfile.SpaceHelmet);
		ui.CrtSweepGraphics = canvasRect.GetComponentsInChildren<Graphic>(includeInactive: true);
		host.ApplyLayer();
		return ui;
	}

	/// <summary>
	/// Adapts visor frustum scale, safe-area margins, and 3D dome curvature to match the active
	/// helmet's physical viewport obstructions (Space Helmet, Hardsuit brow latch, HARM bolsters/grab-bar,
	/// or flatter Sensor Lenses / Droid optics).
	/// </summary>
	public static void ApplyProfile(HudElements ui, VisorProfile profile) {
		if (ui?.Host == null) return;

		float frustumFill;
		float refHeight;
		Vector2 cornerMargin;
		float compassY;
		Vector2 bottomLeftPos;
		Vector2 bottomRightPos;
		Vector2 warningsPos;
		float yawDeg;
		float pitchCornerTop;
		float pitchPanelBottom;
		float zPull;
		float maxLagYaw = 2.2f;
		float maxLagPitch = 1.6f;

		switch (profile) {
		case VisorProfile.EmergencyHelmet:
			// Clears the Emergency Space Helmet's prominent lower-side rebreather bolsters and upper circular dome arc
			frustumFill = 0.78f;
			refHeight = 680f;
			cornerMargin = new Vector2(152f, 112f);
			compassY = -18f;
			bottomLeftPos = new Vector2(74f, 38f);
			bottomRightPos = new Vector2(-74f, 38f);
			warningsPos = new Vector2(-152f, -112f);
			yawDeg = 12f;
			pitchCornerTop = -4.5f;
			pitchPanelBottom = 5.5f;
			zPull = 26f;
			maxLagYaw = 1.0f;
			maxLagPitch = 0.9f;
			break;

		case VisorProfile.HardsuitHelmet:
			// Clears top-centre trapezoid brow latch and nudges clear of bottom chin rim
			frustumFill = 0.81f;
			refHeight = 700f;
			cornerMargin = new Vector2(28f, 28f);
			compassY = -32f;
			bottomLeftPos = new Vector2(42f, 40f);
			bottomRightPos = new Vector2(-42f, 40f);
			warningsPos = new Vector2(-42f, -40f);
			yawDeg = 14f;
			pitchCornerTop = -6f;
			pitchPanelBottom = 6.5f;
			zPull = 32f;
			maxLagYaw = 1.6f;
			maxLagPitch = 1.2f;
			break;

		case VisorProfile.HarmHelmet:
			// Fits inside the HARM helmet's armoured octagonal viewport with headroom for rapid-turn inertia sway
			frustumFill = 0.63f;
			refHeight = 565f;
			cornerMargin = new Vector2(22f, 20f);
			compassY = -14f;
			bottomLeftPos = new Vector2(46f, 48f);
			bottomRightPos = new Vector2(-46f, 48f);
			warningsPos = new Vector2(-44f, -32f);
			yawDeg = 9f;
			pitchCornerTop = -4.5f;
			pitchPanelBottom = 5f;
			zPull = 20f;
			maxLagYaw = 0.65f;
			maxLagPitch = 0.55f;
			break;

		case VisorProfile.SensorLenses:
			// Flatter, closer eyewear projection for Sensor Lenses (Biometrics) and unhelmeted Droids
			frustumFill = 0.79f;
			refHeight = 685f;
			cornerMargin = new Vector2(22f, 22f);
			compassY = -20f;
			bottomLeftPos = new Vector2(36f, 36f);
			bottomRightPos = new Vector2(-36f, 36f);
			warningsPos = new Vector2(-36f, -36f);
			yawDeg = 10f;
			pitchCornerTop = -4f;
			pitchPanelBottom = 4.5f;
			zPull = 22f;
			maxLagYaw = 1.4f;
			maxLagPitch = 1.0f;
			break;

		default:
			// Wide panoramic bubble dome (Space Helmet, Icarus Helmet)
			frustumFill = 0.84f;
			refHeight = ReferenceHeight;
			cornerMargin = new Vector2(24f, 24f);
			compassY = -18f;
			bottomLeftPos = new Vector2(38f, 34f);
			bottomRightPos = new Vector2(-38f, 34f);
			warningsPos = new Vector2(-38f, -38f);
			yawDeg = 16f;
			pitchCornerTop = -6f;
			pitchPanelBottom = 7f;
			zPull = 36f;
			break;
		}

		ui.Host.FrustumFillRatio = frustumFill;
		ui.Host.ReferenceHeight = refHeight;
		ui.Host.MaxLagYawDeg = maxLagYaw;
		ui.Host.MaxLagPitchDeg = maxLagPitch;

		if (ui.CornerTL != null) {
			ui.CornerTL.anchoredPosition = new Vector2(cornerMargin.x, -cornerMargin.y);
			ApplyVisorCurve(ui.CornerTL, new Vector3(pitchCornerTop, -yawDeg, 0f), zPull + 2f);
		}
		if (ui.CornerTR != null) {
			ui.CornerTR.anchoredPosition = new Vector2(-cornerMargin.x, -cornerMargin.y);
			ApplyVisorCurve(ui.CornerTR, new Vector3(pitchCornerTop, yawDeg, 0f), zPull + 2f);
		}
		if (ui.CornerBL != null) {
			ui.CornerBL.anchoredPosition = new Vector2(cornerMargin.x, cornerMargin.y);
			ApplyVisorCurve(ui.CornerBL, new Vector3(pitchPanelBottom, -yawDeg, 0f), zPull + 2f);
		}
		if (ui.CornerBR != null) {
			ui.CornerBR.anchoredPosition = new Vector2(-cornerMargin.x, cornerMargin.y);
			ApplyVisorCurve(ui.CornerBR, new Vector3(pitchPanelBottom, yawDeg, 0f), zPull + 2f);
		}
		if (ui.CompassRect != null) {
			ui.CompassRect.anchoredPosition = new Vector2(0f, compassY);
			ApplyVisorCurve(ui.CompassRect, new Vector3(pitchCornerTop - 1.5f, 0f, 0f), zPull * 0.45f);
		}
		if (ui.CommsRect != null) {
			ui.CommsRect.anchoredPosition = new Vector2(-warningsPos.x, warningsPos.y);
			ApplyVisorCurve(ui.CommsRect, new Vector3(pitchCornerTop + 1f, -yawDeg, 0f), zPull * 0.90f);
		}
		if (ui.WarningsRect != null) {
			ui.WarningsRect.anchoredPosition = warningsPos;
			ApplyVisorCurve(ui.WarningsRect, new Vector3(pitchCornerTop + 1f, yawDeg, 0f), zPull * 0.90f);
		}
		if (ui.BottomLeftRect != null) {
			ui.BottomLeftRect.anchoredPosition = bottomLeftPos;
			ApplyVisorCurve(ui.BottomLeftRect, new Vector3(pitchPanelBottom, -yawDeg, 0f), zPull);
		}
		if (ui.BottomRightRect != null) {
			ui.BottomRightRect.anchoredPosition = bottomRightPos;
			ApplyVisorCurve(ui.BottomRightRect, new Vector3(pitchPanelBottom, yawDeg, 0f), zPull);
		}
		if (ui.FlightLeftRect != null) {
			ApplyVisorCurve(ui.FlightLeftRect, new Vector3(0f, -yawDeg * 0.62f, 0f), zPull * 0.40f);
		}
		if (ui.FlightRightRect != null) {
			ApplyVisorCurve(ui.FlightRightRect, new Vector3(0f, yawDeg * 0.62f, 0f), zPull * 0.40f);
		}
	}

	/// <summary>
	/// Creates a fixed-width horizontal container spanning <paramref name="width"/> so inline items
	/// and flexible spacers fill the entire section box cleanly from edge to edge.
	/// </summary>
	private static GameObject CreateFullWidthStrip(Transform parent, string name, float width, float height, float spacing) {
		GameObject strip = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		strip.GetComponent<RectTransform>().sizeDelta = new Vector2(width, height);
		LayoutElement le = strip.GetComponent<LayoutElement>();
		le.minWidth = width;
		le.preferredWidth = width;
		le.flexibleWidth = 0f;
		le.minHeight = height;
		le.preferredHeight = height;

		HorizontalLayoutGroup hlg = strip.GetComponent<HorizontalLayoutGroup>();
		hlg.spacing = spacing;
		hlg.childControlWidth = true;
		hlg.childControlHeight = false;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;
		hlg.childAlignment = TextAnchor.MiddleLeft;
		return strip;
	}

	/// <summary>
	/// Inserts an invisible flexible horizontal spacer into a full-width strip to justify elements cleanly.
	/// </summary>
	private static GameObject AddFlexibleSpacer(Transform parent) {
		GameObject spacer = UiPrimitives.CreateChild(parent, "Spacer", typeof(RectTransform), typeof(LayoutElement));
		spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
		return spacer;
	}

	/// <summary>
	/// Appends an inline status item (aspect-true tight-cropped monochrome icon + 5 vertical phosphor pips or numeric text).
	/// </summary>
	private static VisorInlineMetric AddInlineMetric(
		Transform parent,
		string name,
		Sprite iconSprite,
		float opticalHeight = 15f,
		float minSlotWidth = 0f,
		float pipWidth = 3.5f,
		float pipHeight = 8f,
		float rowHeight = 16f,
		float valueFontSize = 11.5f
	) {
		GameObject item = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
		item.GetComponent<RectTransform>().sizeDelta = new Vector2(42f, rowHeight);
		LayoutElement itemLe = item.GetComponent<LayoutElement>();
		itemLe.minHeight = rowHeight;
		itemLe.preferredHeight = rowHeight;
		itemLe.flexibleWidth = 0f;

		HorizontalLayoutGroup hlg = item.GetComponent<HorizontalLayoutGroup>();
		hlg.spacing = 5f;
		hlg.childControlWidth = true;
		hlg.childControlHeight = false;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;
		hlg.childAlignment = TextAnchor.MiddleLeft;

		ContentSizeFitter csf = item.GetComponent<ContentSizeFitter>();
		csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

		// Tight-cropped icon centred inside an aspect-true layout slot (zero dead margin)
		GameObject slotGo = UiPrimitives.CreateChild(item.transform, "IconSlot", typeof(RectTransform), typeof(LayoutElement));
		RectTransform slotRect = slotGo.GetComponent<RectTransform>();
		LayoutElement slotLe = slotGo.GetComponent<LayoutElement>();
		slotLe.flexibleWidth = 0f;

		GameObject iconGo = UiPrimitives.CreateChild(slotGo.transform, "Icon", typeof(RectTransform), typeof(Image));
		RectTransform iconRect = iconGo.GetComponent<RectTransform>();
		iconRect.anchorMin = new Vector2(0.5f, 0.5f);
		iconRect.anchorMax = new Vector2(0.5f, 0.5f);
		iconRect.pivot = new Vector2(0.5f, 0.5f);
		iconRect.anchoredPosition = Vector2.zero;
		Image iconImg = iconGo.GetComponent<Image>();
		iconImg.preserveAspect = true;
		iconImg.color = AmberPrimary;
		iconImg.raycastTarget = false;

		// 5 compact vertical phosphor pips
		float pipsWidth = InlinePipCount * pipWidth + (InlinePipCount - 1) * 2f;
		GameObject pipsGo = UiPrimitives.CreateChild(
			item.transform, "Pips", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		pipsGo.GetComponent<RectTransform>().sizeDelta = new Vector2(pipsWidth, pipHeight);
		LayoutElement pipsLe = pipsGo.GetComponent<LayoutElement>();
		pipsLe.minWidth = pipsWidth;
		pipsLe.preferredWidth = pipsWidth;
		pipsLe.flexibleWidth = 0f;
		pipsLe.minHeight = pipHeight;
		pipsLe.preferredHeight = pipHeight;

		HorizontalLayoutGroup pipsLayout = pipsGo.GetComponent<HorizontalLayoutGroup>();
		pipsLayout.spacing = 2f;
		pipsLayout.childControlWidth = true;
		pipsLayout.childControlHeight = true;
		pipsLayout.childForceExpandWidth = true;
		pipsLayout.childForceExpandHeight = true;
		pipsLayout.childAlignment = TextAnchor.MiddleLeft;

		Image[] pips = new Image[InlinePipCount];
		for (int i = 0; i < InlinePipCount; i++) {
			GameObject pip = UiPrimitives.CreateChild(pipsGo.transform, $"Pip_{i}", typeof(RectTransform), typeof(Image));
			Image pipImg = pip.GetComponent<Image>();
			pipImg.color = AmberUnlit;
			pipImg.raycastTarget = false;
			pips[i] = pipImg;
		}

		// Compact value text for direct pressure/state metrics
		TextMeshProUGUI valueLbl = CreateVisorText(item.transform, "Value", string.Empty, valueFontSize, AmberPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
		valueLbl.rectTransform.sizeDelta = new Vector2(46f, rowHeight);
		ContentSizeFitter valCsf = valueLbl.gameObject.AddComponent<ContentSizeFitter>();
		valCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
		valCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
		valueLbl.gameObject.SetActive(false);

		VisorInlineMetric metric = new() {
			Root = item,
			IconSlot = slotRect,
			IconSlotLayout = slotLe,
			Icon = iconImg,
			PipsRoot = pipsGo,
			Pips = pips,
			Value = valueLbl
		};
		metric.SetIcon(iconSprite, opticalHeight, minSlotWidth);
		return metric;
	}

	/// <summary>
	/// Tilts <paramref name="rect"/> inward and pulls it closer along <c>-Z</c> so peripheral
	/// panels wrap naturally around the curved 3D helmet visor dome.
	/// </summary>
	private static void ApplyVisorCurve(RectTransform rect, Vector3 localEuler, float zPullForward) {
		rect.localRotation = Quaternion.Euler(localEuler);
		Vector3 pos = rect.localPosition;
		pos.z = -zPullForward;
		rect.localPosition = pos;
	}

	/// <summary>
	/// Creates a left-aligned vertical telemetry section with an uppercase header and hairline divider.
	/// </summary>
	private static GameObject CreateTelemetryBlock(
		Transform parent,
		string name,
		string title,
		out TextMeshProUGUI headerLabel,
		out Image ruleImage,
		float ruleWidth = 235f
	) {
		GameObject group = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(VerticalLayoutGroup));
		VerticalLayoutGroup layout = group.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 4.5f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.LowerLeft;

		headerLabel = AddSectionHeader(group.transform, title, TextAlignmentOptions.MidlineLeft, out ruleImage, ruleWidth);
		return group;
	}

	/// <summary>
	/// Appends a compact 17.5 px header+rule block (15 px header + 1px top pad + 1.5 px rule) matching EXTERIOR's exact header height.
	/// </summary>
	private static TextMeshProUGUI AddSectionHeader(
		Transform parent,
		string title,
		TextAlignmentOptions alignment,
		out Image ruleImage,
		float ruleWidth = 0f
	) {
		GameObject hdrBlock = UiPrimitives.CreateChild(parent, "HeaderBlock", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		LayoutElement blockLe = hdrBlock.GetComponent<LayoutElement>();
		if (ruleWidth > 0f) {
			blockLe.minWidth = ruleWidth;
			blockLe.preferredWidth = ruleWidth;
			blockLe.flexibleWidth = 0f;
		} else {
			blockLe.flexibleWidth = 1f;
		}
		blockLe.minHeight = 17.5f;
		blockLe.preferredHeight = 17.5f;

		VerticalLayoutGroup hdrVlg = hdrBlock.GetComponent<VerticalLayoutGroup>();
		hdrVlg.spacing = 0f;
		hdrVlg.padding = new RectOffset(0, 0, 1, 0);
		hdrVlg.childControlWidth = true;
		hdrVlg.childControlHeight = true;
		hdrVlg.childForceExpandWidth = true;
		hdrVlg.childForceExpandHeight = false;
		hdrVlg.childAlignment = TextAnchor.LowerLeft;

		TextMeshProUGUI header = CreateVisorText(hdrBlock.transform, "Header", title, FontHeader, AmberHeader, FontStyles.Bold, alignment);
		header.characterSpacing = 2.2f;
		UiPrimitives.SetFixedHeight(header.gameObject.AddComponent<LayoutElement>(), 15f, flexibleWidth: 1f);

		GameObject ruleGo = UiPrimitives.CreateChild(hdrBlock.transform, "Rule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		LayoutElement ruleLe = ruleGo.GetComponent<LayoutElement>();
		if (ruleWidth > 0f) {
			ruleLe.minWidth = ruleWidth;
			ruleLe.preferredWidth = ruleWidth;
			ruleLe.flexibleWidth = 0f;
			ruleLe.minHeight = 1.5f;
			ruleLe.preferredHeight = 1.5f;
		} else {
			UiPrimitives.SetFixedHeight(ruleLe, 1.5f, flexibleWidth: 1f);
		}
		Image ruleImg = ruleGo.GetComponent<Image>();
		ruleImg.color = AmberDim;
		ruleImg.raycastTarget = false;
		ruleImage = ruleImg;
		return header;
	}

	/// <summary>
	/// Creates a non-raycasted <see cref="TextMeshProUGUI"/> label configured with the Stationeers UI font.
	/// </summary>
	private static TextMeshProUGUI CreateVisorText(
		Transform parent,
		string name,
		string text,
		float fontSize,
		Color color,
		FontStyles style,
		TextAlignmentOptions alignment
	) {
		GameObject child = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(TextMeshProUGUI));
		TextMeshProUGUI label = child.GetComponent<TextMeshProUGUI>();
		UiAssets.ApplyFont(label);
		label.text = text;
		label.fontSize = fontSize;
		label.color = color;
		label.fontStyle = style;
		label.alignment = alignment;
		label.enableWordWrapping = false;
		label.overflowMode = TextOverflowModes.Overflow;
		label.raycastTarget = false;
		return label;
	}

	/// <summary>
	/// Creates an anchored solid-colour hairline <see cref="Image"/> with raycasts disabled.
	/// </summary>
	private static Image CreateLine(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color) {
		GameObject go = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image));
		RectTransform rect = go.GetComponent<RectTransform>();
		rect.anchorMin = anchor;
		rect.anchorMax = anchor;
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.anchoredPosition = pos;
		rect.sizeDelta = size;

		Image img = go.GetComponent<Image>();
		img.color = color;
		img.raycastTarget = false;
		return img;
	}

	/// <summary>
	/// Fades a UI graphic's vertex alpha smoothly to transparent toward either its left or right edge
	/// so repeating <see cref="RawImage.uvRect"/> hazard stripes can scroll cleanly without moving the fade.
	/// </summary>
	internal sealed class HorizontalEdgeFadeEffect : BaseMeshEffect {
		public bool FadeLeftEdge;

		/// <summary>
		/// Multiplies vertex alpha by a smooth horizontal gradient fading to 0 at the configured outer edge.
		/// </summary>
		public override void ModifyMesh(VertexHelper vh) {
			if (!IsActive() || vh.currentVertCount == 0) return;

			UIVertex v = default;
			float minX = float.MaxValue;
			float maxX = float.MinValue;
			for (int i = 0; i < vh.currentVertCount; i++) {
				vh.PopulateUIVertex(ref v, i);
				if (v.position.x < minX) minX = v.position.x;
				if (v.position.x > maxX) maxX = v.position.x;
			}

			float span = Mathf.Max(0.001f, maxX - minX);
			for (int i = 0; i < vh.currentVertCount; i++) {
				vh.PopulateUIVertex(ref v, i);
				float t = Mathf.Clamp01((v.position.x - minX) / span);
				float factor = FadeLeftEdge ? t : (1f - t);
				Color32 col = v.color;
				col.a = (byte)Mathf.RoundToInt(col.a * factor);
				v.color = col;
				vh.SetUIVertex(v, i);
			}
		}
	}
}
