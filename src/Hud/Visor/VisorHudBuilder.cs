// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Builds the monochrome industrial-amber holographic UI hierarchy hosted inside a
/// <see cref="VisorOverlayHost"/> for the Helmet Visor HUD and Biometrics Sensor Lenses.
/// </summary>
internal static class VisorHudBuilder {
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

	/// <summary>Optical sizing, panel anchor, and parallax lag parameters for one visor profile.</summary>
	private readonly struct ProfileMetrics {
		public readonly float FrustumFill;
		public readonly float RefHeight;
		public readonly Vector2 CornerMargin;
		public readonly float CompassY;
		public readonly Vector2 BottomLeftPos;
		public readonly Vector2 BottomRightPos;
		public readonly Vector2 WarningsPos;
		public readonly float YawDeg;
		public readonly float PitchCornerTop;
		public readonly float PitchPanelBottom;
		public readonly float ZPull;
		public readonly float MaxLagYaw;
		public readonly float MaxLagPitch;

		public ProfileMetrics(
			float frustumFill,
			float refHeight,
			Vector2 cornerMargin,
			float compassY,
			Vector2 bottomLeftPos,
			Vector2 bottomRightPos,
			Vector2 warningsPos,
			float yawDeg,
			float pitchCornerTop,
			float pitchPanelBottom,
			float zPull,
			float maxLagYaw = 2.2f,
			float maxLagPitch = 1.6f
		) {
			FrustumFill = frustumFill;
			RefHeight = refHeight;
			CornerMargin = cornerMargin;
			CompassY = compassY;
			BottomLeftPos = bottomLeftPos;
			BottomRightPos = bottomRightPos;
			WarningsPos = warningsPos;
			YawDeg = yawDeg;
			PitchCornerTop = pitchCornerTop;
			PitchPanelBottom = pitchPanelBottom;
			ZPull = zPull;
			MaxLagYaw = maxLagYaw;
			MaxLagPitch = maxLagPitch;
		}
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
		public Color AccentColor;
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

		VisorCompassPanelBuilder.BuildCornerBrackets(canvasRect, ui);
		VisorCompassPanelBuilder.BuildCompass(canvasRect, ui);
		VisorHudPanelBuilder.BuildCommsPanel(canvasRect, ui);
		VisorHudPanelBuilder.BuildWarningsStrip(canvasRect, ui);
		VisorHudTelemetryPanelBuilder.BuildBottomLeftTelemetry(canvasRect, ui);
		VisorExternalPanelBuilder.BuildBottomRightExternal(canvasRect, ui);
		VisorFlightPanelBuilder.BuildFlightHud(canvasRect, ui);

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

		ProfileMetrics m = GetProfileMetrics(profile);
		ui.Host.FrustumFillRatio = m.FrustumFill;
		ui.Host.ReferenceHeight = m.RefHeight;
		ui.Host.MaxLagYawDeg = m.MaxLagYaw;
		ui.Host.MaxLagPitchDeg = m.MaxLagPitch;

		ApplyCornerMetrics(ui, m);
		ApplyPanelMetrics(ui, m);
	}

	private static ProfileMetrics GetProfileMetrics(VisorProfile profile) => profile switch {
		VisorProfile.EmergencyHelmet => new ProfileMetrics(
			0.78f, 680f, new Vector2(152f, 112f), -18f,
			new Vector2(74f, 38f), new Vector2(-74f, 38f), new Vector2(-152f, -112f),
			12f, -4.5f, 5.5f, 26f, 1.0f, 0.9f),
		VisorProfile.HardsuitHelmet => new ProfileMetrics(
			0.81f, 700f, new Vector2(28f, 28f), -32f,
			new Vector2(42f, 40f), new Vector2(-42f, 40f), new Vector2(-42f, -40f),
			14f, -6f, 6.5f, 32f, 1.6f, 1.2f),
		VisorProfile.HarmHelmet => new ProfileMetrics(
			0.63f, 565f, new Vector2(22f, 20f), -14f,
			new Vector2(46f, 48f), new Vector2(-46f, 48f), new Vector2(-44f, -32f),
			9f, -4.5f, 5f, 20f, 0.65f, 0.55f),
		VisorProfile.SensorLenses => new ProfileMetrics(
			0.79f, 685f, new Vector2(22f, 22f), -20f,
			new Vector2(36f, 36f), new Vector2(-36f, 36f), new Vector2(-36f, -36f),
			10f, -4f, 4.5f, 22f, 1.4f, 1.0f),
		_ => new ProfileMetrics(
			0.84f, ReferenceHeight, new Vector2(24f, 24f), -18f,
			new Vector2(38f, 34f), new Vector2(-38f, 34f), new Vector2(-38f, -38f),
			16f, -6f, 7f, 36f)
	};

	private static void ApplyCornerMetrics(HudElements ui, ProfileMetrics m) {
		PositionAndCurve(ui.CornerTL, new Vector2(m.CornerMargin.x, -m.CornerMargin.y), new Vector3(m.PitchCornerTop, -m.YawDeg, 0f), m.ZPull + 2f);
		PositionAndCurve(ui.CornerTR, new Vector2(-m.CornerMargin.x, -m.CornerMargin.y), new Vector3(m.PitchCornerTop, m.YawDeg, 0f), m.ZPull + 2f);
		PositionAndCurve(ui.CornerBL, new Vector2(m.CornerMargin.x, m.CornerMargin.y), new Vector3(m.PitchPanelBottom, -m.YawDeg, 0f), m.ZPull + 2f);
		PositionAndCurve(ui.CornerBR, new Vector2(-m.CornerMargin.x, m.CornerMargin.y), new Vector3(m.PitchPanelBottom, m.YawDeg, 0f), m.ZPull + 2f);
	}

	private static void ApplyPanelMetrics(HudElements ui, ProfileMetrics m) {
		PositionAndCurve(ui.CompassRect, new Vector2(0f, m.CompassY), new Vector3(m.PitchCornerTop - 1.5f, 0f, 0f), m.ZPull * 0.45f);
		PositionAndCurve(ui.CommsRect, new Vector2(-m.WarningsPos.x, m.WarningsPos.y), new Vector3(m.PitchCornerTop + 1f, -m.YawDeg, 0f), m.ZPull * 0.90f);
		PositionAndCurve(ui.WarningsRect, m.WarningsPos, new Vector3(m.PitchCornerTop + 1f, m.YawDeg, 0f), m.ZPull * 0.90f);
		PositionAndCurve(ui.BottomLeftRect, m.BottomLeftPos, new Vector3(m.PitchPanelBottom, -m.YawDeg, 0f), m.ZPull);
		PositionAndCurve(ui.BottomRightRect, m.BottomRightPos, new Vector3(m.PitchPanelBottom, m.YawDeg, 0f), m.ZPull);

		if (ui.FlightLeftRect != null) {
			VisorHudUiPrimitives.ApplyVisorCurve(ui.FlightLeftRect, new Vector3(0f, -m.YawDeg * 0.62f, 0f), m.ZPull * 0.40f);
		}
		if (ui.FlightRightRect != null) {
			VisorHudUiPrimitives.ApplyVisorCurve(ui.FlightRightRect, new Vector3(0f, m.YawDeg * 0.62f, 0f), m.ZPull * 0.40f);
		}
	}

	private static void PositionAndCurve(RectTransform rect, Vector2 anchoredPos, Vector3 euler, float zPull) {
		if (rect == null) return;
		rect.anchoredPosition = anchoredPos;
		VisorHudUiPrimitives.ApplyVisorCurve(rect, euler, zPull);
	}
}
