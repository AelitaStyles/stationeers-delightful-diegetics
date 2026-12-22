// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WorldLogSystem;

namespace DelightfulDiegetics.Boards;

/// <summary>Shared UI widget helpers and formatting for <see cref="CommsMotherboardAdapter"/> panels.</summary>
internal static class CommsUiHelpers {
	/// <summary>Creates a 5-bar signal strength meter widget.</summary>
	public static (GameObject Root, Image[] Bars) CreateSignalStrengthBars(Transform parent) {
		GameObject container = UiPrimitives.CreateChild(parent, "SignalBars", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(container.GetComponent<LayoutElement>(), 26f, 16f);

		Image[] bars = new Image[5];
		const float barWidth = 3.5f;
		const float gap = 1.8f;
		for (int i = 0; i < bars.Length; i++) {
			float h = 4f + i * 2.5f;
			GameObject barGo = UiPrimitives.CreateChild(container.transform, $"Bar_{i}", typeof(RectTransform), typeof(Image));
			Image img = UiPrimitives.ConfigureSlicedImage(
				barGo.GetComponent<Image>(), ScreenAssets.FlatFill, UiTheme.WithAlpha(ScreenTheme.PanelBorder, 0.35f), raycastTarget: false);
			RectTransform rt = barGo.GetComponent<RectTransform>();
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.zero;
			rt.pivot = Vector2.zero;
			rt.anchoredPosition = new Vector2(i * (barWidth + gap), 1f);
			rt.sizeDelta = new Vector2(barWidth, h);
			bars[i] = img;
		}
		return (container, bars);
	}

	/// <summary>Creates a horizontal progress bar with a dark track and coloured fill rect.</summary>
	public static (GameObject Track, RectTransform FillRect, Image FillImg) CreateProgressBar(
		Transform parent,
		float ratio,
		Color fillColor,
		float height
	) {
		GameObject track = UiPrimitives.CreateChild(parent, "ProgressTrack", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(track.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.SetFixedHeight(track.GetComponent<LayoutElement>(), height, flexibleWidth: 1f);

		GameObject fill = UiPrimitives.CreateChild(track.transform, "Fill", typeof(RectTransform), typeof(Image));
		Image fillImg = UiPrimitives.ConfigureSlicedImage(fill.GetComponent<Image>(), ScreenAssets.FlatFill, fillColor, raycastTarget: false);
		RectTransform frt = fill.GetComponent<RectTransform>();
		frt.anchorMin = Vector2.zero;
		frt.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
		frt.offsetMin = Vector2.zero;
		frt.offsetMax = Vector2.zero;
		return (track, frt, fillImg);
	}

	/// <summary>Creates a centred muted placeholder label inside a comms list or panel.</summary>
	public static void CreateMutedHint(Transform parent, string text, float height = 24f) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, 12f, ScreenTheme.TextMuted);
		lbl.alignment = TextAlignmentOptions.Center;
		lbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(lbl.gameObject.AddComponent<LayoutElement>(), height, flexibleWidth: 1f);
	}

	/// <summary>Returns <c>true</c> for non-trading broadcast relay contacts (no <see cref="TraderDataInstance"/>).</summary>
	public static bool IsNonTradingRelay(TraderContact contact) => contact != null && contact.DataInstance == null;

	/// <summary>Formats a trader contact's required pad size, runway length, and atmosphere flags (or <c>RELAY</c> for non-trading relays).</summary>
	public static string FormatContactSpecs(TraderContact contact) {
		if (contact == null) {
			return string.Empty;
		}
		if (IsNonTradingRelay(contact)) {
			return "RELAY";
		}
		Vector2 pad = contact.RequiredPadSize();
		string size = $"PAD {Mathf.CeilToInt(pad.x)}x{Mathf.CeilToInt(pad.y)}";
		string rwy = contact.RequiresThreshold && contact.RequiredRunwayLength > 0
			? $" RWY {contact.RequiredRunwayLength}"
			: string.Empty;
		string atm = contact.RequiredPadEnvironment == SpeciesClass.Human ? " O2" : string.Empty;
		return $"{size}{rwy}{atm}";
	}

	/// <summary>Formats a dish axis angle in degrees, appending the target angle while slewing.</summary>
	public static string FormatAttitudeDegrees(float currentDeg, float targetDeg, bool wrap360) {
		int cur = Mathf.RoundToInt(currentDeg);
		int tgt = Mathf.RoundToInt(targetDeg);
		if (wrap360) {
			cur = ((cur % 360) + 360) % 360;
			tgt = ((tgt % 360) + 360) % 360;
		}
		return cur != tgt ? $"{cur}°>{tgt}°" : $"{cur}°";
	}

	/// <summary>Formats a short status subtitle for a scanned contact card.</summary>
	public static string FormatCardStatus(ScannedContactUIData data) {
		if (data.CurrentlyTrading) {
			return "Docked";
		}
		return data.ContactState switch {
			ContactState.Resolving => data.CurrentTimeTillResolve >= 9999
				? "Paused while dish moves"
				: $"Resolving: {FormatHumanSeconds(data.CurrentTimeTillResolve)}",
			ContactState.Unknown => "Resolving...",
			ContactState.Resolved => $"{data.DishAlignment}° off-axis",
			ContactState.Interrogating => FormatInterrogatingStatus(data),
			ContactState.Contacted => IsNonTradingRelay(data.TraderContact) ? "Connected" : "Ready to land",
			_ => string.Empty
		};
	}

	/// <summary>Formats a duration in seconds as a compact minute readout (e.g. <c>&lt;1m</c> or <c>4m</c>).</summary>
	public static string FormatCompactMinutes(int seconds) {
		if (seconds <= 0) {
			return "0m";
		}
		return seconds < 60 ? "<1m" : $"{seconds / 60}m";
	}

	private static string FormatInterrogatingStatus(ScannedContactUIData data) {
		int pct = (int)Mathf.Clamp(data.NormalizedSecondsConnected / Mathf.Max(0.1f, data.SecondsRequiredToContact) * 100f, 0f, 100f);
		return IsNonTradingRelay(data.TraderContact) ? $"Linking: {pct}%" : $"Interrogating: {pct}%";
	}

	private static string FormatHumanSeconds(int seconds) {
		if (seconds <= 0) {
			return "0s";
		}
		if (seconds < 60) {
			return $"{seconds}s";
		}
		int mins = seconds / 60;
		int rem = seconds % 60;
		return rem > 0 ? $"{mins}m {rem}s" : $"{mins}m";
	}
}

/// <summary>
/// Compact tactile dish steering strip (<c>H-</c> / <c>H+</c>, step toggle, <c>V-</c> / <c>V+</c>)
/// mounted directly beneath the live dish attitude schematic.
/// </summary>
internal sealed class CommsDishControlBar {
	private static readonly int[] StepDegrees = [1, 10, 30];

	private readonly Action<bool, int> _onNudgeDish;
	private readonly Button[] _nudgeButtons;
	private readonly Button _stepButton;

	private int _stepIndex = 1;
	private bool? _lastCanControl;

	/// <summary>Creates the dish steering button strip inside <paramref name="parent"/>.</summary>
	public CommsDishControlBar(Transform parent, Action<bool, int> onNudgeDish) {
		_onNudgeDish = onNudgeDish;

		GameObject row = ScreenBuilder.CreateRow(parent, "DishControlRow", height: 22f, spacing: 3f);
		Button hMinus = CreateControlButton(row.transform, "H-", () => Nudge(isVertical: false, sign: -1), width: -1f);
		Button hPlus = CreateControlButton(row.transform, "H+", () => Nudge(isVertical: false, sign: 1), width: -1f);
		_stepButton = CreateControlButton(row.transform, $"{StepDegrees[_stepIndex]}°", CycleStep, width: 34f, ScreenVariant.Light);
		Button vMinus = CreateControlButton(row.transform, "V-", () => Nudge(isVertical: true, sign: -1), width: -1f);
		Button vPlus = CreateControlButton(row.transform, "V+", () => Nudge(isVertical: true, sign: 1), width: -1f);

		_nudgeButtons = [hMinus, hPlus, vMinus, vPlus];
	}

	/// <summary>Enables or disables the steering nudge buttons when a satellite dish is selected.</summary>
	public void SetInteractable(bool canControl) {
		if (_lastCanControl == canControl) {
			return;
		}
		_lastCanControl = canControl;
		for (int i = 0; i < _nudgeButtons.Length; i++) {
			if (_nudgeButtons[i] != null) {
				_nudgeButtons[i].interactable = canControl;
			}
		}
	}

	private void Nudge(bool isVertical, int sign) {
		_onNudgeDish?.Invoke(isVertical, sign * StepDegrees[_stepIndex]);
	}

	private void CycleStep() {
		_stepIndex = (_stepIndex + 1) % StepDegrees.Length;
		ScreenButtonBuilder.SetLabel(_stepButton, $"{StepDegrees[_stepIndex]}°");
	}

	private static Button CreateControlButton(
		Transform parent,
		string label,
		Action onClick,
		float width,
		ScreenVariant variant = ScreenVariant.Neutral
	) {
		Button btn = ScreenButtonBuilder.CreateCompactButton(parent, label, onClick, width: width, height: 22f, fontSize: 10.5f, variant: variant);
		TextMeshProUGUI text = btn.GetComponentInChildren<TextMeshProUGUI>(true);
		if (text != null) {
			UiPrimitives.StretchFull(text.rectTransform, new Vector2(2f, 1f), new Vector2(-2f, -1f));
		}
		return btn;
	}
}

/// <summary>
/// Left-pane satellite dish and landing pad selector sidebar with live attitude schematic,
/// direct dish steering controls, and interrogation-abort tracking for <see cref="CommsMotherboardAdapter"/>.
/// </summary>
internal sealed class CommsHardwareSidebarPanel {
	private readonly Action<int> _onSelectDish;
	private readonly Action<int> _onSelectPad;

	private readonly RectTransform _dishListContent;
	private readonly RectTransform _padListContent;
	private readonly CommsDishAttitudeGraphic _dishAttitudeGraphic;
	private readonly TextMeshProUGUI _dishAzimuthLabel;
	private readonly TextMeshProUGUI _dishVerticalLabel;
	private readonly CommsDishControlBar _dishControlBar;
	private readonly TextMeshProUGUI _dishStatusLabel;
	private readonly TextMeshProUGUI _dishAbortLabel;
	private readonly TextMeshProUGUI _padStatusLabel;

	private TraderContact _trackedInterrogatingContact;
	private SatelliteDish _trackedInterrogatingDish;
	private bool _wasUnpoweredDuringInterrogation;
	private string _abortNotice;
	private float _abortNoticeUntil;
	private string _lastHardwareSig = string.Empty;

	/// <summary>Builds the Comms hardware sidebar inside <paramref name="leftPanel"/>.</summary>
	public CommsHardwareSidebarPanel(
		RectTransform leftPanel,
		Action<int> onSelectDish,
		Action<int> onSelectPad,
		Action<bool, int> onNudgeDish
	) {
		_onSelectDish = onSelectDish;
		_onSelectPad = onSelectPad;

		(_dishStatusLabel, _dishListContent, _dishAttitudeGraphic, _dishAzimuthLabel, _dishVerticalLabel, _dishControlBar, _dishAbortLabel, _padStatusLabel, _padListContent) =
			CommsSidebarBuilder.Build(leftPanel, onNudgeDish);
	}

	/// <summary>Invalidates the cached hardware list signature so the next refresh rebuilds rows.</summary>
	public void Invalidate() => _lastHardwareSig = string.Empty;

	/// <summary>Begins tracking an active interrogation so unexpected dish power loss raises an abort notice.</summary>
	public void TrackInterrogation(TraderContact contact, SatelliteDish dish) {
		_trackedInterrogatingContact = contact;
		_trackedInterrogatingDish = dish;
		_wasUnpoweredDuringInterrogation = false;
	}

	/// <summary>Clears interrogation abort tracking and any active notice banner.</summary>
	public void ResetTracking() {
		_trackedInterrogatingContact = null;
		_trackedInterrogatingDish = null;
		_wasUnpoweredDuringInterrogation = false;
		_abortNotice = null;
		_abortNoticeUntil = 0f;
	}

	/// <summary>Refreshes dish attitude telemetry, pad status, and hardware selector rows.</summary>
	public void Refresh(CommsMotherboard board) {
		UpdateDishTelemetry(board.SelectedDish);
		UpdatePadStatus(board.SelectedLandingPad);

		List<SatelliteDish> dishes = board.SatelliteDishes;
		List<ITraderDestination> pads = board.LandingPads;
		int dishIdx = board.SelectedDishIndex;
		int padIdx = board.SelectedPadIndex;

		string sig = CommsHardwareSignatureBuilder.Build(dishes, pads, dishIdx, padIdx);
		if (sig == _lastHardwareSig) {
			return;
		}
		_lastHardwareSig = sig;

		CommsHardwareSignatureBuilder.RebuildDishList(_dishListContent, dishes, dishIdx, _onSelectDish);
		CommsHardwareSignatureBuilder.RebuildPadList(_padListContent, pads, padIdx, _onSelectPad);
	}

	private void UpdateDishTelemetry(SatelliteDish dish) {
		if (_dishStatusLabel == null) {
			return;
		}
		if (dish == null) {
			ApplyNoDishTelemetry();
			return;
		}

		UpdateInterrogationAbortTracking(dish);
		bool hasAbort = !string.IsNullOrEmpty(_abortNotice) && Time.unscaledTime < _abortNoticeUntil;
		if (!hasAbort) {
			_abortNotice = null;
		}

		bool isSlewing = UpdateDishAttitude(dish);
		(string statusText, Color statusColor) = ResolveDishStatus(dish, isSlewing);
		SetLabelIfChanged(_dishStatusLabel, statusText);
		if (_dishStatusLabel.color != statusColor) {
			_dishStatusLabel.color = statusColor;
		}

		ApplyAbortNotice(hasAbort);
	}

	private bool UpdateDishAttitude(SatelliteDish dish) {
		float azDeg = (float)(dish.Horizontal * dish.MaximumHorizontal);
		float vertDeg = (float)(dish.Vertical * dish.MaximumVertical);
		RotatableBehaviour rot = dish.RotatableBehaviour;
		bool isSlewing = rot != null && rot.IsMoving;
		float targetAz = rot != null ? (float)(rot.TargetHorizontal * dish.MaximumHorizontal) : azDeg;
		float targetVert = rot != null ? (float)(rot.TargetVertical * dish.MaximumVertical) : vertDeg;
		bool showTargetMarker = isSlewing || Mathf.Abs(targetAz - azDeg) >= 0.5f || Mathf.Abs(targetVert - vertDeg) >= 0.5f;

		_dishControlBar?.SetInteractable(true);
		if (_dishAttitudeGraphic != null) {
			_dishAttitudeGraphic.SetAttitude(true, azDeg, vertDeg, ResolvePointerColor(dish), showTargetMarker, targetAz, targetVert);
		}
		SetLabelIfChanged(_dishAzimuthLabel, CommsUiHelpers.FormatAttitudeDegrees(azDeg, targetAz, wrap360: true));
		SetLabelIfChanged(_dishVerticalLabel, CommsUiHelpers.FormatAttitudeDegrees(vertDeg, targetVert, wrap360: false));
		return isSlewing;
	}

	private void ApplyNoDishTelemetry() {
		_trackedInterrogatingContact = null;
		_trackedInterrogatingDish = null;
		_dishControlBar?.SetInteractable(false);
		if (_dishAttitudeGraphic != null) {
			_dishAttitudeGraphic.SetAttitude(false, 0f, 0f, ScreenTheme.TextMuted);
		}
		SetLabelIfChanged(_dishAzimuthLabel, "---°");
		SetLabelIfChanged(_dishVerticalLabel, "--°");
		_dishStatusLabel.text = "NO DISH";
		_dishStatusLabel.color = ScreenTheme.TextMuted;
		if (_dishAbortLabel != null) {
			_dishAbortLabel.gameObject.SetActive(false);
		}
	}

	private void UpdateInterrogationAbortTracking(SatelliteDish dish) {
		if (dish.InterrogatingContact != null) {
			if (_trackedInterrogatingContact != dish.InterrogatingContact || _trackedInterrogatingDish != dish) {
				_wasUnpoweredDuringInterrogation = false;
			}
			_trackedInterrogatingContact = dish.InterrogatingContact;
			_trackedInterrogatingDish = dish;
			if (!dish.Powered) {
				_wasUnpoweredDuringInterrogation = true;
			}
			_abortNotice = null;
			_abortNoticeUntil = 0f;
			return;
		}

		if (_trackedInterrogatingContact == null || _trackedInterrogatingDish != dish) {
			return;
		}

		if (!_trackedInterrogatingContact.Contacted && !_trackedInterrogatingContact.BeingDestroyed) {
			_abortNotice = ResolveAbortReason(dish, _wasUnpoweredDuringInterrogation);
			_abortNoticeUntil = Time.unscaledTime + 6f;
		}
		_trackedInterrogatingContact = null;
		_trackedInterrogatingDish = null;
		_wasUnpoweredDuringInterrogation = false;
	}

	private static string ResolveAbortReason(SatelliteDish dish, bool wasUnpowered) {
		if (!dish.OnOff) {
			return "Aborted: dish off";
		}
		return (!dish.Powered || wasUnpowered) ? "Aborted: no power" : "Aborted: signal lost";
	}

	private static (string Text, Color Color) ResolveDishStatus(SatelliteDish dish, bool isSlewing) {
		if (!dish.OnOff) {
			return ("OFF", ScreenTheme.TextMuted);
		}
		if (!dish.Powered) {
			return ("NO POWER", ScreenTheme.VariantDanger);
		}
		string pwr = HeavyMotherboardFormatting.FormatWatts(dish.Setting);
		if (dish.InterrogatingContact != null) {
			return ($"TX {pwr}", ScreenTheme.VariantWarning);
		}
		if (isSlewing) {
			return ("SLEWING", ScreenTheme.VariantWarning);
		}
		return (pwr, ScreenTheme.TextPrimary);
	}

	private static Color ResolvePointerColor(SatelliteDish dish) {
		if (!dish.OnOff) {
			return ScreenTheme.TextMuted;
		}
		return !dish.Powered ? ScreenTheme.VariantDanger : ScreenTheme.VariantAccent;
	}

	private void ApplyAbortNotice(bool hasAbort) {
		if (_dishAbortLabel == null) {
			return;
		}
		if (_dishAbortLabel.gameObject.activeSelf != hasAbort) {
			_dishAbortLabel.gameObject.SetActive(hasAbort);
		}
		if (hasAbort) {
			SetLabelIfChanged(_dishAbortLabel, _abortNotice);
		}
	}

	private void UpdatePadStatus(ITraderDestination pad) {
		if (_padStatusLabel == null) {
			return;
		}
		if (!ThingLifetime.IsAlive(pad)) {
			SetLabelIfChanged(_padStatusLabel, "No pad selected");
			_padStatusLabel.color = ScreenTheme.TextMuted;
			return;
		}
		(string status, Color col) = ResolvePadStatus(pad);
		SetLabelIfChanged(_padStatusLabel, status);
		if (_padStatusLabel.color != col) {
			_padStatusLabel.color = col;
		}
	}

	private static (string Text, Color Color) ResolvePadStatus(ITraderDestination pad) {
		if (pad.CurrentTradingContact != null) {
			return ("DOCKED", ScreenTheme.VariantSuccess);
		}
		return pad.Locked ? ("LOCKED", ScreenTheme.VariantWarning) : ("CLEAR", ScreenTheme.TextMuted);
	}

	private static void SetLabelIfChanged(TextMeshProUGUI label, string text) {
		if (label != null && label.text != text) {
			label.text = text;
		}
	}
}

/// <summary>UI construction helper for <see cref="CommsHardwareSidebarPanel"/>.</summary>
internal static class CommsSidebarBuilder {
	/// <summary>Builds the dish list, live attitude schematic, steering strip, and landing pad list.</summary>
	public static (
		TextMeshProUGUI DishStatus,
		RectTransform DishList,
		CommsDishAttitudeGraphic AttitudeGraphic,
		TextMeshProUGUI AzLabel,
		TextMeshProUGUI VertLabel,
		CommsDishControlBar ControlBar,
		TextMeshProUGUI AbortLabel,
		TextMeshProUGUI PadStatus,
		RectTransform PadList
	) Build(RectTransform leftPanel, Action<bool, int> onNudgeDish) {
		var (dishStatus, dishContent) = BuildDishHeaderAndList(leftPanel);
		var (graphic, azLabel, vertLabel, controlBar, abortLabel) = BuildAttitudeBlock(leftPanel, onNudgeDish);
		ScreenBuilder.CreateDivider(leftPanel);
		var (padStatus, padContent) = BuildPadHeaderAndList(leftPanel);
		return (dishStatus, dishContent, graphic, azLabel, vertLabel, controlBar, abortLabel, padStatus, padContent);
	}

	private static (TextMeshProUGUI StatusLabel, RectTransform ListContent) BuildDishHeaderAndList(RectTransform leftPanel) {
		GameObject dishHeaderRow = ScreenBuilder.CreateRow(leftPanel, "DishHeaderRow", height: 16f, spacing: 4f);
		TextMeshProUGUI dishTitle = UiPrimitives.CreateLabel(dishHeaderRow.transform, "DISHES", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		dishTitle.raycastTarget = false;
		dishTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI statusLabel = UiPrimitives.CreateLabel(dishHeaderRow.transform, "NO DISH", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		statusLabel.alignment = TextAlignmentOptions.MidlineRight;
		statusLabel.enableWordWrapping = false;
		statusLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(statusLabel.gameObject.AddComponent<LayoutElement>(), 92f);

		// Reserve 84 px so two dish rows (28 px each) and auto-shown 38 px step buttons (82 px) never overflow.
		var (dishScroll, dishContent, _, _) = ScreenListBuilder.Create(leftPanel, height: 84f, showFrame: false, autoHideStepButtons: true);
		if (dishScroll != null && dishScroll.transform.parent != null
			&& dishScroll.transform.parent.TryGetComponent(out HorizontalLayoutGroup wrapperLayout)) {
			wrapperLayout.childForceExpandHeight = true;
		}
		return (statusLabel, dishContent);
	}

	private static (CommsDishAttitudeGraphic Graphic, TextMeshProUGUI AzLabel, TextMeshProUGUI VertLabel, CommsDishControlBar ControlBar, TextMeshProUGUI AbortLabel)
		BuildAttitudeBlock(RectTransform leftPanel, Action<bool, int> onNudgeDish) {
		GameObject attGo = UiPrimitives.CreateChild(leftPanel, "AttitudeGraphic", typeof(RectTransform), typeof(CommsDishAttitudeGraphic), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(attGo.GetComponent<LayoutElement>(), 72f, flexibleWidth: 1f);
		CommsDishAttitudeGraphic graphic = attGo.GetComponent<CommsDishAttitudeGraphic>();
		graphic.raycastTarget = false;

		GameObject attRow = ScreenBuilder.CreateRow(leftPanel, "DishAttitudeRow", height: 15f, spacing: 0f);
		TextMeshProUGUI azLabel = CreateCenteredDegreeLabel(attRow.transform, "---°");
		TextMeshProUGUI vertLabel = CreateCenteredDegreeLabel(attRow.transform, "--°");

		CommsDishControlBar controlBar = new(leftPanel, onNudgeDish);

		TextMeshProUGUI abortLabel = UiPrimitives.CreateLabel(leftPanel, string.Empty, 10.5f, ScreenTheme.VariantWarning, FontStyles.Bold);
		abortLabel.enableWordWrapping = false;
		abortLabel.overflowMode = TextOverflowModes.Ellipsis;
		abortLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(abortLabel.gameObject.AddComponent<LayoutElement>(), 14f, flexibleWidth: 1f);
		abortLabel.gameObject.SetActive(false);

		return (graphic, azLabel, vertLabel, controlBar, abortLabel);
	}

	private static TextMeshProUGUI CreateCenteredDegreeLabel(Transform parent, string initial) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, initial, 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		lbl.alignment = TextAlignmentOptions.Center;
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		return lbl;
	}

	private static (TextMeshProUGUI StatusLabel, RectTransform ListContent) BuildPadHeaderAndList(RectTransform leftPanel) {
		GameObject padHeaderRow = ScreenBuilder.CreateRow(leftPanel, "PadHeaderRow", height: 16f, spacing: 4f);
		TextMeshProUGUI padTitle = UiPrimitives.CreateLabel(padHeaderRow.transform, "LANDING PADS", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		padTitle.raycastTarget = false;
		padTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI statusLabel = UiPrimitives.CreateLabel(padHeaderRow.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		statusLabel.alignment = TextAlignmentOptions.MidlineRight;
		statusLabel.enableWordWrapping = false;
		statusLabel.overflowMode = TextOverflowModes.Ellipsis;
		statusLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(statusLabel.gameObject.AddComponent<LayoutElement>(), 78f);

		var (_, padContent, _, _) = ScreenListBuilder.Create(leftPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		return (statusLabel, padContent);
	}
}

/// <summary>Cached widget references for a single scanned contact card.</summary>
internal sealed class CommsContactCardWidget {
	public TraderContact Contact;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI TimeLabel;
	public Button ActionButton;
	public string LastBtnLabel;
	public bool LastBtnLight;
	public TextMeshProUGUI StatusLabel;
	public TextMeshProUGUI SpecsLabel;
	public GameObject SignalBarsRoot;
	public Image[] SignalBars;
	public GameObject ProgressTrack;
	public RectTransform ProgressFillRect;
	public Image ProgressFillImage;
}

/// <summary>UI construction helper for <see cref="CommsContactListView"/>.</summary>
internal static class CommsContactCardBuilder {
	/// <summary>Builds the scrollable contact list container and empty-state placeholder label.</summary>
	public static (GameObject Root, RectTransform ListContent, TextMeshProUGUI NoContactsLabel) BuildRoot(Transform parent) {
		GameObject root = ScreenBuilder.CreatePage(parent, "ContactListView", spacing: 6f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		ScreenBuilder.CreateSectionHeader(root.transform, "SCANNED CONTACTS");

		var (_, listContent, _, _) = ScreenListBuilder.Create(root.transform, height: -1f, showFrame: true, autoHideStepButtons: true);

		TextMeshProUGUI noContactsLabel = UiPrimitives.CreateLabel(listContent, "No contacts detected", 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		noContactsLabel.alignment = TextAlignmentOptions.Center;
		noContactsLabel.raycastTarget = false;
		LayoutElement emptyLe = noContactsLabel.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 48f;
		noContactsLabel.gameObject.SetActive(false);
		return (root, listContent, noContactsLabel);
	}

	/// <summary>Builds a single scanned trader contact card widget.</summary>
	public static CommsContactCardWidget BuildCard(
		RectTransform listContent,
		ScannedContactUIData data,
		Action<TraderContact> onOpenDetail
	) {
		TraderContact contact = data.TraderContact;
		RectTransform card = ScreenBuilder.CreateFramedPanel(listContent, "ContactCard", padding: 6, spacing: 3f);
		LayoutElement cardLe = card.gameObject.AddComponent<LayoutElement>();
		cardLe.preferredHeight = 66f;
		cardLe.minHeight = 66f;
		cardLe.flexibleHeight = 0f;
		cardLe.flexibleWidth = 1f;

		GameObject topRow = ScreenBuilder.CreateRow(card.transform, "TopRow", height: 24f, spacing: 6f);
		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(topRow.transform, contact.ContactName ?? "Unknown", 13.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.preferredWidth = 0f;
		nameLe.flexibleWidth = 1f;

		var (signalRoot, signalBars) = CommsUiHelpers.CreateSignalStrengthBars(topRow.transform);

		TextMeshProUGUI timeLbl = UiPrimitives.CreateLabel(topRow.transform, string.Empty, 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		timeLbl.alignment = TextAlignmentOptions.MidlineRight;
		timeLbl.raycastTarget = false;
		LayoutElement timeLe = timeLbl.gameObject.AddComponent<LayoutElement>();
		timeLe.minWidth = 44f;
		timeLe.preferredWidth = 44f;

		CommsContactCardWidget widget = new() {
			Contact = contact,
			NameLabel = nameLbl,
			TimeLabel = timeLbl,
			SignalBarsRoot = signalRoot,
			SignalBars = signalBars
		};
		widget.ActionButton = ScreenButtonBuilder.CreateCompactButton(
			topRow.transform, "HAIL", () => onOpenDetail(widget.Contact), width: 64f, height: 22f);

		GameObject botRow = ScreenBuilder.CreateRow(card.transform, "BotRow", height: 18f, spacing: 6f);
		TextMeshProUGUI statusLbl = UiPrimitives.CreateLabel(botRow.transform, string.Empty, 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		statusLbl.enableWordWrapping = false;
		statusLbl.overflowMode = TextOverflowModes.Ellipsis;
		statusLbl.raycastTarget = false;
		LayoutElement stLe = statusLbl.gameObject.AddComponent<LayoutElement>();
		stLe.preferredWidth = 0f;
		stLe.flexibleWidth = 1f;
		widget.StatusLabel = statusLbl;

		TextMeshProUGUI specsLbl = UiPrimitives.CreateLabel(botRow.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		specsLbl.alignment = TextAlignmentOptions.MidlineRight;
		specsLbl.enableWordWrapping = false;
		specsLbl.overflowMode = TextOverflowModes.Ellipsis;
		specsLbl.raycastTarget = false;
		LayoutElement spLe = specsLbl.gameObject.AddComponent<LayoutElement>();
		spLe.minWidth = 84f;
		spLe.preferredWidth = 128f;
		widget.SpecsLabel = specsLbl;

		(widget.ProgressTrack, widget.ProgressFillRect, widget.ProgressFillImage) =
			CommsUiHelpers.CreateProgressBar(card.transform, 0f, ScreenTheme.VariantLight, height: 4f);
		widget.ProgressTrack.SetActive(false);

		return widget;
	}
}

/// <summary>
/// Scrollable scanned trader contact card list for <see cref="CommsMotherboardAdapter"/>.
/// </summary>
internal sealed class CommsContactListView {
	private readonly Action<TraderContact> _onOpenDetail;
	private readonly StringBuilder _sigBuilder = new(256);
	private readonly List<CommsContactCardWidget> _cards = new();
	private readonly List<ScannedContactUIData> _validScratch = new();

	private readonly GameObject _root;
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _noContactsLabel;

	private string _lastContactsSig = string.Empty;

	public CommsContactListView(Transform parent, Action<TraderContact> onOpenDetail) {
		_onOpenDetail = onOpenDetail;
		(_root, _listContent, _noContactsLabel) = CommsContactCardBuilder.BuildRoot(parent);
	}

	/// <summary>Shows or hides the scanned contacts list page.</summary>
	public void SetActive(bool active) {
		if (_root != null) _root.SetActive(active);
	}

	/// <summary>Invalidates the cached contacts signature so cards rebuild on the next refresh.</summary>
	public void Invalidate() => _lastContactsSig = string.Empty;

	/// <summary>Refreshes the contact cards from <paramref name="contacts"/>.</summary>
	public void Refresh(ScannedContactUIData[] contacts) {
		string idSig = CollectValidContacts(contacts);
		if (_noContactsLabel != null) {
			_noContactsLabel.gameObject.SetActive(_validScratch.Count == 0);
		}

		if (idSig != _lastContactsSig || _cards.Count != _validScratch.Count) {
			RebuildCardWidgets(idSig);
		}

		for (int i = 0; i < _validScratch.Count; i++) {
			UpdateContactCard(_cards[i], _validScratch[i]);
		}
	}

	private string CollectValidContacts(ScannedContactUIData[] contacts) {
		_validScratch.Clear();
		_sigBuilder.Clear();
		if (contacts != null) {
			for (int i = 0; i < contacts.Length; i++) {
				ScannedContactUIData c = contacts[i];
				if (!c.IsValid()) {
					continue;
				}
				_validScratch.Add(c);
				_sigBuilder.Append(c.TraderContact.ReferenceId).Append(';');
			}
		}
		return _sigBuilder.ToString();
	}

	private void RebuildCardWidgets(string idSig) {
		_lastContactsSig = idSig;
		_cards.Clear();
		for (int i = _listContent.childCount - 1; i >= 0; i--) {
			Transform child = _listContent.GetChild(i);
			if (_noContactsLabel != null && child == _noContactsLabel.transform) {
				continue;
			}
			UnityEngine.Object.Destroy(child.gameObject);
		}
		for (int i = 0; i < _validScratch.Count; i++) {
			_cards.Add(CommsContactCardBuilder.BuildCard(_listContent, _validScratch[i], _onOpenDetail));
		}
	}

	private static void UpdateContactCard(CommsContactCardWidget widget, ScannedContactUIData data) {
		widget.Contact = data.TraderContact;
		UpdateCardHeader(widget, data);

		bool isResolving = data.ContactState == ContactState.Resolving || data.ContactState == ContactState.Unknown;
		SetActiveIfChanged(widget.ActionButton.gameObject, !isResolving);
		SetActiveIfChanged(widget.SignalBarsRoot, !isResolving);

		if (!isResolving) {
			UpdateCardActionButton(widget, data);
			UpdateCardSignalBars(widget, data);
		}

		UpdateCardStatusAndProgress(widget, data);
	}

	private static void UpdateCardHeader(CommsContactCardWidget widget, ScannedContactUIData data) {
		string name = data.TraderContact.ContactName ?? "Unknown";
		if (widget.NameLabel.text != name) {
			widget.NameLabel.text = name;
		}
		bool isRelay = CommsUiHelpers.IsNonTradingRelay(data.TraderContact);
		string eta = isRelay ? "GEO" : CommsUiHelpers.FormatCompactMinutes(data.TimeRemainingSeconds);
		if (widget.TimeLabel.text != eta) {
			widget.TimeLabel.text = eta;
		}
		Color etaCol = !isRelay && data.TimeRemainingSeconds > 0 && data.TimeRemainingSeconds < 120
			? ScreenTheme.VariantWarning
			: ScreenTheme.TextMuted;
		if (widget.TimeLabel.color != etaCol) {
			widget.TimeLabel.color = etaCol;
		}
	}

	private static void UpdateCardActionButton(CommsContactCardWidget widget, ScannedContactUIData data) {
		string btnLabel = ResolveCardButtonLabel(data);
		if (widget.LastBtnLabel != btnLabel) {
			widget.LastBtnLabel = btnLabel;
			ScreenButtonBuilder.SetLabel(widget.ActionButton, btnLabel);
		}

		bool canOpen = !data.CurrentlyTrading
			&& (data.ContactButtonInteractable || data.LandButtonInteractable || data.ContactState == ContactState.Interrogating);
		if (widget.ActionButton.interactable != canOpen) {
			widget.ActionButton.interactable = canOpen;
		}

		bool isLight = data.LandButtonInteractable;
		if (widget.LastBtnLight != isLight) {
			widget.LastBtnLight = isLight;
			ScreenButtonBuilder.SetVariant(widget.ActionButton, isLight ? ScreenVariant.Light : ScreenVariant.Neutral);
		}
	}

	private static string ResolveCardButtonLabel(ScannedContactUIData data) {
		if (CommsUiHelpers.IsNonTradingRelay(data.TraderContact)) {
			return data.ContactState == ContactState.Contacted ? "LINKED" : "LINK";
		}
		if (data.CurrentlyTrading) {
			return "LANDED";
		}
		return data.ContactState == ContactState.Contacted ? "LAND" : "HAIL";
	}

	private static void UpdateCardSignalBars(CommsContactCardWidget widget, ScannedContactUIData data) {
		if (widget.SignalBars == null || data.ScanningDish == null) {
			return;
		}

		float ratio = data.TraderContact.InterrogationWattageRatio(data.ScanningDish);
		int litBars = ComputeLitBars(data.ContactState, ratio);
		Color litColor = ResolveSignalBarColor(data.ContactState, ratio);
		Color dimColor = UiTheme.WithAlpha(ScreenTheme.PanelBorder, 0.35f);

		for (int i = 0; i < widget.SignalBars.Length; i++) {
			Color targetCol = i < litBars ? litColor : dimColor;
			if (widget.SignalBars[i].color != targetCol) {
				widget.SignalBars[i].color = targetCol;
			}
		}
	}

	private static int ComputeLitBars(ContactState state, float ratio) {
		if (state == ContactState.Contacted || ratio >= 1f) {
			return 5;
		}
		return Mathf.Clamp(Mathf.CeilToInt(ratio * 4f), 0, 4);
	}

	private static Color ResolveSignalBarColor(ContactState state, float ratio) {
		if (state == ContactState.Contacted) {
			return ScreenTheme.VariantSuccess;
		}
		return ratio >= 1f ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	private static void UpdateCardStatusAndProgress(CommsContactCardWidget widget, ScannedContactUIData data) {
		string status = CommsUiHelpers.FormatCardStatus(data);
		if (widget.StatusLabel.text != status) {
			widget.StatusLabel.text = status;
		}
		widget.StatusLabel.color = ResolveCardStatusColor(data.ContactState);
		UpdateCardSpecs(widget, data.TraderContact);

		bool showProgress = data.ContactState == ContactState.Resolving || data.ContactState == ContactState.Interrogating;
		SetActiveIfChanged(widget.ProgressTrack, showProgress);
		if (!showProgress) {
			return;
		}

		float pct = data.ContactState == ContactState.Resolving && data.CurrentTimeTillResolve >= 9999
			? 0f
			: Mathf.Clamp01(data.ProgressBarPercentage());
		widget.ProgressFillRect.anchorMax = new Vector2(pct, 1f);
		widget.ProgressFillImage.color = data.ContactState == ContactState.Interrogating
			? ScreenTheme.VariantSuccess
			: ScreenTheme.VariantLight;
	}

	private static void UpdateCardSpecs(CommsContactCardWidget widget, TraderContact contact) {
		if (widget.SpecsLabel == null) {
			return;
		}
		string specs = CommsUiHelpers.FormatContactSpecs(contact);
		if (widget.SpecsLabel.text != specs) {
			widget.SpecsLabel.text = specs;
		}
	}

	private static Color ResolveCardStatusColor(ContactState state) {
		if (state == ContactState.Contacted) {
			return ScreenTheme.VariantSuccess;
		}
		return state == ContactState.Interrogating ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
	}

	private static void SetActiveIfChanged(GameObject go, bool active) {
		if (go != null && go.activeSelf != active) {
			go.SetActive(active);
		}
	}
}

/// <summary>
/// Inline hail, interrogation, and landing detail panel replacing vanilla's 2D <see cref="CommsTerminal"/>
/// for <see cref="CommsMotherboardAdapter"/>.
/// </summary>
internal sealed class CommsContactDetailView {
	private readonly GameObject _root;
	private readonly TextMeshProUGUI _titleLabel;
	private readonly TextMeshProUGUI _statusLabel;
	private readonly TextMeshProUGUI _specsLabel;
	private readonly CommsSignalScopeGraphic _scopeGraphic;
	private readonly RectTransform _signalFillRect;
	private readonly Image _signalFillImage;
	private readonly TextMeshProUGUI _signalValueLabel;
	private readonly TextMeshProUGUI _messageLabel;
	private readonly Button _actionButton;

	private string _lastBtnLabel;
	private bool? _lastBtnEnabled;

	public CommsContactDetailView(Transform parent, Action onBack, Action onActionClicked) {
		(_root, _titleLabel, _statusLabel, _specsLabel, _scopeGraphic, _signalFillRect, _signalFillImage, _signalValueLabel, _messageLabel, _actionButton) =
			CommsDetailViewBuilder.Build(parent, onBack, onActionClicked);
	}

	/// <summary>Shows or hides the contact detail view.</summary>
	public void SetActive(bool active) {
		if (_root != null) _root.SetActive(active);
	}

	/// <summary>Refreshes signal scope, pad readiness, and action button state for <paramref name="contact"/>.</summary>
	public void Refresh(CommsMotherboard board, TraderContact contact, SatelliteDish dish) {
		if (_titleLabel != null) {
			_titleLabel.text = contact.ContactName ?? "CONTACT";
		}
		if (dish == null) {
			ApplyNoDishState(contact);
			return;
		}

		CommsDetailSnapshot snap = CommsDetailEvaluator.Evaluate(board, contact, dish);
		ApplyStatusAndSpecs(snap.StatusLine, snap.StatusColor, snap.Specs);
		ApplyScopeAndSignalBar(snap);
		ApplyMessageAndButton(snap.ParsedMessage, snap.ButtonLabel, snap.ButtonEnabled);
	}

	private void ApplyNoDishState(TraderContact contact) {
		SetLabelIfChanged(_statusLabel, "NO DISH SELECTED");
		SetLabelIfChanged(_specsLabel, CommsUiHelpers.FormatContactSpecs(contact));
		if (_scopeGraphic != null) {
			_scopeGraphic.SetSignalState(0f, false, false, false);
		}
		if (_signalFillRect != null) {
			_signalFillRect.anchorMax = new Vector2(0f, 1f);
		}
		SetLabelIfChanged(_signalValueLabel, string.Empty);
		SetLabelIfChanged(_messageLabel, string.Empty);
		if (_actionButton != null) {
			_lastBtnLabel = "UNAVAILABLE";
			_lastBtnEnabled = false;
			ScreenButtonBuilder.SetLabel(_actionButton, "UNAVAILABLE");
			_actionButton.interactable = false;
			ScreenButtonBuilder.SetVariant(_actionButton, ScreenVariant.Neutral);
		}
	}

	private void ApplyStatusAndSpecs(string statusLine, Color statusColor, string specs) {
		if (_statusLabel != null) {
			SetLabelIfChanged(_statusLabel, statusLine);
			if (_statusLabel.color != statusColor) {
				_statusLabel.color = statusColor;
			}
		}
		SetLabelIfChanged(_specsLabel, specs);
	}

	private void ApplyScopeAndSignalBar(CommsDetailSnapshot snap) {
		if (_scopeGraphic != null) {
			_scopeGraphic.SetSignalState(snap.Ratio, snap.IsInterrogating, snap.IsContacted, snap.IsPoweredAndOn);
		}

		if (_signalFillRect != null && _signalFillImage != null) {
			// Threshold tick sits at 66.7% (ratio == 1.0 maps to 0.667, capping at 1.5x).
			_signalFillRect.anchorMax = new Vector2(Mathf.Clamp01(snap.Ratio / 1.5f), 1f);
			_signalFillImage.color = snap.SignalFillColor;
		}

		SetLabelIfChanged(_signalValueLabel, snap.SignalValueText);
	}

	private void ApplyMessageAndButton(string parsedMessage, string buttonLabel, bool buttonEnabled) {
		SetLabelIfChanged(_messageLabel, parsedMessage);
		if (_actionButton == null) {
			return;
		}
		if (_lastBtnLabel != buttonLabel) {
			_lastBtnLabel = buttonLabel;
			ScreenButtonBuilder.SetLabel(_actionButton, buttonLabel);
		}
		if (_lastBtnEnabled != buttonEnabled) {
			_lastBtnEnabled = buttonEnabled;
			_actionButton.interactable = buttonEnabled;
			ScreenButtonBuilder.SetVariant(_actionButton, buttonEnabled ? ScreenVariant.Light : ScreenVariant.Neutral);
			if (!buttonEnabled) {
				TextMeshProUGUI lbl = _actionButton.GetComponentInChildren<TextMeshProUGUI>();
				if (lbl != null) {
					lbl.color = ScreenTheme.TextMuted;
				}
			}
		}
	}

	private static void SetLabelIfChanged(TextMeshProUGUI label, string text) {
		if (label != null && label.text != text) {
			label.text = text;
		}
	}
}

/// <summary>UI construction helper for <see cref="CommsContactDetailView"/>.</summary>
internal static class CommsDetailViewBuilder {
	public static (
		GameObject Root,
		TextMeshProUGUI Title,
		TextMeshProUGUI Status,
		TextMeshProUGUI Specs,
		CommsSignalScopeGraphic Scope,
		RectTransform SignalFillRect,
		Image SignalFillImg,
		TextMeshProUGUI SignalValueLabel,
		TextMeshProUGUI MessageLabel,
		Button ActionButton
	) Build(Transform parent, Action onBack, Action onActionClicked) {
		GameObject root = ScreenBuilder.CreatePage(parent, "ContactDetailView", spacing: 6f);
		root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (title, status, specs) = BuildHeaderRows(root.transform, onBack);
		CommsSignalScopeGraphic scope = BuildScopeInset(root.transform);
		var (fillRect, fillImg, valLabel) = BuildSignalBarRow(root.transform);
		TextMeshProUGUI msg = BuildMessageArea(root.transform);
		Button actionBtn = ScreenButtonBuilder.Create(root.transform, "INTERROGATE", onActionClicked, height: 32f, variant: ScreenVariant.Light);
		root.SetActive(false);
		return (root, title, status, specs, scope, fillRect, fillImg, valLabel, msg, actionBtn);
	}

	private static (TextMeshProUGUI Title, TextMeshProUGUI Status, TextMeshProUGUI Specs) BuildHeaderRows(Transform parent, Action onBack) {
		GameObject headerRow = ScreenBuilder.CreateRow(parent, "DetailHeader", height: 30f, spacing: 6f);
		TextMeshProUGUI title = UiPrimitives.CreateLabel(headerRow.transform, "CONTACT", 15f, ScreenTheme.TextPrimary, FontStyles.Bold);
		title.enableWordWrapping = false;
		title.overflowMode = TextOverflowModes.Ellipsis;
		title.raycastTarget = false;
		LayoutElement titleLe = title.gameObject.AddComponent<LayoutElement>();
		titleLe.preferredWidth = 0f;
		titleLe.flexibleWidth = 1f;
		ScreenButtonBuilder.CreateCompactButton(headerRow.transform, "BACK", onBack, width: 64f, height: 26f);

		GameObject statusRow = ScreenBuilder.CreateRow(parent, "DetailStatusRow", height: 18f, spacing: 6f);
		TextMeshProUGUI status = UiPrimitives.CreateLabel(statusRow.transform, string.Empty, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		status.enableWordWrapping = false;
		status.raycastTarget = false;
		LayoutElement statusLe = status.gameObject.AddComponent<LayoutElement>();
		statusLe.preferredWidth = 0f;
		statusLe.flexibleWidth = 1f;

		TextMeshProUGUI specs = UiPrimitives.CreateLabel(statusRow.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		specs.alignment = TextAlignmentOptions.MidlineRight;
		specs.enableWordWrapping = false;
		specs.raycastTarget = false;
		specs.gameObject.AddComponent<LayoutElement>().preferredWidth = 140f;
		return (title, status, specs);
	}

	private static CommsSignalScopeGraphic BuildScopeInset(Transform parent) {
		GameObject scopeBg = UiPrimitives.CreateChild(parent, "ScopeLcd", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(scopeBg.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.SetFixedHeight(scopeBg.GetComponent<LayoutElement>(), 68f, flexibleWidth: 1f);

		GameObject scopeGo = UiPrimitives.CreateChild(scopeBg.transform, "SignalScope", typeof(RectTransform), typeof(CommsSignalScopeGraphic));
		UiPrimitives.StretchFull(scopeGo.GetComponent<RectTransform>(), new Vector2(4f, 3f), new Vector2(-4f, -3f));
		CommsSignalScopeGraphic graphic = scopeGo.GetComponent<CommsSignalScopeGraphic>();
		graphic.raycastTarget = false;
		return graphic;
	}

	private static (RectTransform FillRect, Image FillImg, TextMeshProUGUI ValueLabel) BuildSignalBarRow(Transform parent) {
		GameObject sigRow = ScreenBuilder.CreateRow(parent, "SignalThresholdRow", height: 16f, spacing: 6f);
		TextMeshProUGUI sigTag = UiPrimitives.CreateLabel(sigRow.transform, "SIG", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		sigTag.raycastTarget = false;
		UiPrimitives.SetFixedWidth(sigTag.gameObject.AddComponent<LayoutElement>(), 26f);

		(GameObject sigTrack, RectTransform sigFillRect, Image sigFillImg) =
			CommsUiHelpers.CreateProgressBar(sigRow.transform, 0f, ScreenTheme.TextPrimary, height: 8f);
		GameObject lockTick = UiPrimitives.CreateChild(sigTrack.transform, "LockTick", typeof(RectTransform), typeof(Image));
		UiPrimitives.ConfigureSlicedImage(lockTick.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextPrimary, raycastTarget: false);
		RectTransform tickRt = lockTick.GetComponent<RectTransform>();
		tickRt.anchorMin = new Vector2(0.667f, 0f);
		tickRt.anchorMax = new Vector2(0.667f, 1f);
		tickRt.sizeDelta = new Vector2(2f, 4f);
		tickRt.anchoredPosition = Vector2.zero;

		TextMeshProUGUI valLabel = UiPrimitives.CreateLabel(sigRow.transform, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Normal);
		valLabel.alignment = TextAlignmentOptions.MidlineRight;
		valLabel.enableWordWrapping = false;
		valLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(valLabel.gameObject.AddComponent<LayoutElement>(), 104f);
		return (sigFillRect, sigFillImg, valLabel);
	}

	private static TextMeshProUGUI BuildMessageArea(Transform parent) {
		var (_, msgContent, _, _) = ScreenListBuilder.Create(parent, height: -1f, showFrame: true, autoHideStepButtons: true);
		TextMeshProUGUI msg = UiPrimitives.CreateLabel(msgContent, string.Empty, 13f, ScreenTheme.TextPrimary, FontStyles.Normal);
		msg.enableWordWrapping = true;
		msg.alignment = TextAlignmentOptions.TopLeft;
		msg.raycastTarget = false;
		msg.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		return msg;
	}
}

/// <summary>Evaluated display snapshot for <see cref="CommsContactDetailView"/>.</summary>
internal readonly struct CommsDetailSnapshot {
	public readonly string StatusLine;
	public readonly Color StatusColor;
	public readonly string Specs;
	public readonly float Ratio;
	public readonly bool IsInterrogating;
	public readonly bool IsContacted;
	public readonly bool IsPoweredAndOn;
	public readonly Color SignalFillColor;
	public readonly string SignalValueText;
	public readonly string ParsedMessage;
	public readonly string ButtonLabel;
	public readonly bool ButtonEnabled;

	public CommsDetailSnapshot(
		string statusLine,
		Color statusColor,
		string specs,
		float ratio,
		bool isInterrogating,
		bool isContacted,
		bool isPoweredAndOn,
		Color signalFillColor,
		string signalValueText,
		string parsedMessage,
		string buttonLabel,
		bool buttonEnabled
	) {
		StatusLine = statusLine;
		StatusColor = statusColor;
		Specs = specs;
		Ratio = ratio;
		IsInterrogating = isInterrogating;
		IsContacted = isContacted;
		IsPoweredAndOn = isPoweredAndOn;
		SignalFillColor = signalFillColor;
		SignalValueText = signalValueText;
		ParsedMessage = parsedMessage;
		ButtonLabel = buttonLabel;
		ButtonEnabled = buttonEnabled;
	}
}

/// <summary>Evaluates trader contact interrogation/landing readiness for <see cref="CommsContactDetailView"/>.</summary>
internal static class CommsDetailEvaluator {
	/// <summary>Evaluates signal strength, message lines, and primary action readiness for a trader contact.</summary>
	public static CommsDetailSnapshot Evaluate(CommsMotherboard board, TraderContact contact, SatelliteDish dish) {
		List<string> lines = CommsUiHelpers.IsNonTradingRelay(contact)
			? new List<string>()
			: (contact.GetMessageText(board) ?? new List<string>());
		float wattageOnContact = dish.GetWattageOnContact(contact);
		float ratio = contact.InterrogationWattageRatio(dish);

		var (statusLine, buttonLabel, buttonEnabled) = EvaluateAction(board, contact, dish, lines, wattageOnContact, ratio);
		Color statusColor = ResolveStatusColor(contact, ratio, buttonEnabled);
		Color signalColor = ResolveSignalFillColor(dish.Powered, contact.Contacted, ratio);
		string sigVal = $"{HeavyMotherboardFormatting.FormatWatts(wattageOnContact)} / {HeavyMotherboardFormatting.FormatWatts(contact.MinimumWattsToContact)}";

		return new CommsDetailSnapshot(
			statusLine: statusLine,
			statusColor: statusColor,
			specs: CommsUiHelpers.FormatContactSpecs(contact),
			ratio: ratio,
			isInterrogating: contact.InterrogatingDish == dish && !contact.Contacted,
			isContacted: contact.Contacted,
			isPoweredAndOn: dish.Powered && dish.OnOff,
			signalFillColor: signalColor,
			signalValueText: sigVal,
			parsedMessage: CommsTerminal.ParseText(lines),
			buttonLabel: buttonLabel,
			buttonEnabled: buttonEnabled
		);
	}

	private static (string StatusLine, string ButtonLabel, bool ButtonEnabled) EvaluateAction(
		CommsMotherboard board,
		TraderContact contact,
		SatelliteDish dish,
		List<string> lines,
		float wattageOnContact,
		float ratio
	) {
		if (contact.InterrogatingDish != null && contact.InterrogatingDish != dish) {
			lines.Add(GameStrings.CommsTerminalInterrogationInProgressAnother);
			return ("INTERROGATING ON ANOTHER DISH", "BUSY", false);
		}
		if (contact.InterrogatingDish != null && !contact.Contacted) {
			float remSec = contact.InterrogationTimeRemainingAtWattage(wattageOnContact);
			bool isRelay = CommsUiHelpers.IsNonTradingRelay(contact);
			lines.Add(isRelay ? "Establishing relay link..." : GameStrings.CommsTerminalInterrogationInProgress);
			lines.Add($"Signal: {HeavyMotherboardFormatting.FormatWatts(wattageOnContact)} / {HeavyMotherboardFormatting.FormatWatts(dish.Setting)}");
			lines.Add($"ETA: {HeavyMotherboardFormatting.FormatDuration(remSec)}");
			return isRelay ? ("LINKING RELAY", "LINKING...", false) : ("INTERROGATION IN PROGRESS", "INTERROGATING...", false);
		}
		if (contact.Contacted) {
			if (CommsUiHelpers.IsNonTradingRelay(contact)) {
				lines.Add("Unregistered geostationary carrier locked.");
				lines.Add("Transponder ID: [REDACTED] (no corporate registry match).");
				lines.Add("Downlink active for networked Radio and TV consoles.");
				return ("RELAY LINKED", "LINKED", false);
			}
			return EvaluateContactedState(board, contact, lines);
		}
		return EvaluateReadyToInterrogate(contact, dish, lines, wattageOnContact, ratio);
	}

	private static (string StatusLine, string ButtonLabel, bool ButtonEnabled) EvaluateContactedState(
		CommsMotherboard board,
		TraderContact contact,
		List<string> lines
	) {
		bool hasLandingWarning = lines.Count > 1;
		ITraderDestination pad = board.SelectedLandingPad;
		bool canLand = ThingLifetime.IsAlive(pad) && pad.CurrentTradingContact == null && pad.CanTraderLand(contact, out _) && !hasLandingWarning;
		if (canLand) {
			lines.Add(GameStrings.CommsTerminalContactingComplete);
		}
		return (canLand ? "READY FOR LANDING" : "LANDING BLOCKED", "LAND TRADER", canLand);
	}

	private static (string StatusLine, string ButtonLabel, bool ButtonEnabled) EvaluateReadyToInterrogate(
		TraderContact contact,
		SatelliteDish dish,
		List<string> lines,
		float wattageOnContact,
		float ratio
	) {
		lines.Add($"Tx draw: {HeavyMotherboardFormatting.FormatWatts(dish.Setting)}");
		if (dish.DishScannedContacts.TryGetData(contact, out ScannedContactData scanData)) {
			float gainPct = Mathf.Clamp01(dish.DegreesToWattageMultiplierPlaceholder(scanData.LastScannedDegreeOffset)) * 100f;
			lines.Add($"Off-axis: {Mathf.RoundToInt(scanData.LastScannedDegreeOffset)}° ({Mathf.RoundToInt(gainPct)}% gain)");
		}
		if (ratio < 1f) {
			lines.Add(GameStrings.CommsTerminalNotEnoughEnergy);
			return ("INSUFFICIENT POWER", "LOW POWER", false);
		}
		if (dish.InterrogatingContact != null) {
			lines.Add(GameStrings.CommsTerminalDishBusy);
			return ("DISH BUSY", "DISH BUSY", false);
		}
		float totalSec = contact.TotalInterrogationTimeAtWattage(wattageOnContact);
		lines.Add($"Est. time: {HeavyMotherboardFormatting.FormatDuration(totalSec)}");
		return ("SIGNAL LOCKED", CommsUiHelpers.IsNonTradingRelay(contact) ? "LINK" : "INTERROGATE", true);
	}

	private static Color ResolveStatusColor(TraderContact contact, float ratio, bool buttonEnabled) {
		if (contact.Contacted) {
			return (buttonEnabled || CommsUiHelpers.IsNonTradingRelay(contact))
				? ScreenTheme.VariantSuccess
				: ScreenTheme.VariantDanger;
		}
		if (contact.InterrogatingDish != null) {
			return ScreenTheme.VariantWarning;
		}
		return ratio >= 1f ? ScreenTheme.VariantSuccess : ScreenTheme.VariantWarning;
	}

	private static Color ResolveSignalFillColor(bool powered, bool contacted, float ratio) {
		if (!powered) {
			return ScreenTheme.VariantDanger;
		}
		return (contacted || ratio >= 1f) ? ScreenTheme.VariantSuccess : ScreenTheme.VariantWarning;
	}
}

/// <summary>Scrollable World Log tab panel for <see cref="CommsMotherboardAdapter"/>.</summary>
internal sealed class CommsLogTabPanel {
	private readonly GameObject _root;
	private readonly RectTransform _listContent;
	private readonly ScrollRect _scrollRect;
	private string _lastLogText = string.Empty;

	/// <summary>Root GameObject of the Comms Log tab page.</summary>
	public GameObject Root => _root;

	public CommsLogTabPanel(RectTransform parent) {
		_root = ScreenBuilder.CreatePage(parent, "LogTab", spacing: 6f);
		_root.GetComponent<LayoutElement>().flexibleHeight = 1f;

		ScreenBuilder.CreateSectionHeader(_root.transform, "COMMS LOG");

		var (scroll, logContent, _, _) = ScreenListBuilder.Create(_root.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_scrollRect = scroll;
		_listContent = logContent;
	}

	/// <summary>Refreshes the scrollable log list when <see cref="WorldLog"/> text changes.</summary>
	public void Refresh() {
		if (_listContent == null) {
			return;
		}
		string text = WorldLog.GetLogText() ?? string.Empty;
		if (text == _lastLogText) {
			return;
		}
		_lastLogText = text;

		UiPrimitives.ClearChildren(_listContent);
		if (string.IsNullOrWhiteSpace(text)) {
			CommsUiHelpers.CreateMutedHint(_listContent, "No log entries");
			return;
		}

		PopulateLogRows(text.Split('\n'));
		if (_scrollRect != null) {
			Canvas.ForceUpdateCanvases();
			_scrollRect.verticalNormalizedPosition = 0f;
		}
	}

	private void PopulateLogRows(string[] lines) {
		int rowIdx = 0;
		for (int i = 0; i < lines.Length; i++) {
			string line = lines[i].Trim();
			if (line.Length == 0) {
				continue;
			}
			CreateLogRow(line, rowIdx++);
		}
	}

	private void CreateLogRow(string line, int rowIdx) {
		GameObject row = UiPrimitives.CreateChild(_listContent, $"LogRow_{rowIdx}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		Color rowBg = (rowIdx % 2 == 0)
			? UiTheme.WithAlpha(ScreenTheme.RowFill, 0.45f)
			: UiTheme.WithAlpha(ScreenTheme.LcdBlack, 0.55f);
		UiPrimitives.ConfigureSlicedImage(row.GetComponent<Image>(), ScreenAssets.FlatFill, rowBg, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(row.GetComponent<VerticalLayoutGroup>(), spacing: 0f, padding: new RectOffset(6, 6, 4, 4));
		row.GetComponent<LayoutElement>().flexibleWidth = 1f;

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(row.transform, line, 11.5f, ScreenTheme.TextPrimary, FontStyles.Normal);
		lbl.enableWordWrapping = true;
		lbl.alignment = TextAlignmentOptions.TopLeft;
		lbl.raycastTarget = false;
		lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
	}
}

/// <summary>Contact lookup and network-safe hail/landing dispatch helpers for <see cref="CommsMotherboardAdapter"/>.</summary>
internal static class CommsContactActions {
	/// <summary>Returns <c>true</c> if <paramref name="target"/> is present in <paramref name="uiData"/>.</summary>
	public static bool ContainsContact(CommsMotherboardUIData uiData, TraderContact target) {
		if (target == null || uiData.ScannedContactsDatas == null) {
			return false;
		}
		for (int i = 0; i < uiData.ScannedContactsDatas.Length; i++) {
			if (uiData.ScannedContactsDatas[i].TraderContact == target) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Dispatches a server/client landing call for <paramref name="contact"/> on <paramref name="pad"/>.</summary>
	public static bool TryLandContact(ITraderDestination pad, TraderContact contact) {
		if (!ThingLifetime.IsAlive(pad) || pad.CurrentTradingContact != null || !pad.CanTraderLand(contact, out _)) {
			return false;
		}
		if (GameManager.RunSimulation) {
			pad.ServerCallTrader(isLanding: true, contact);
		} else if (NetworkManager.IsClient) {
			NetworkClient.CallTrader(isLanding: true, contact, pad);
		}
		return true;
	}

	/// <summary>Starts trader interrogation on <paramref name="dish"/> when power and availability requirements are met.</summary>
	public static bool TryInterrogateContact(SatelliteDish dish, TraderContact contact) {
		if (dish == null
			|| dish.InterrogatingContact != null
			|| contact.InterrogatingDish != null
			|| contact.InterrogationWattageRatio(dish) < 1f) {
			return false;
		}
		CommsTerminal.InterrogateTrader(contact, dish);
		return true;
	}

	/// <summary>
	/// Adjusts <paramref name="dish"/> target azimuth or elevation by <paramref name="deltaDegrees"/>
	/// safely across singleplayer, listen-server, and multiplayer client sessions.
	/// </summary>
	public static bool TryNudgeDish(SatelliteDish dish, bool isVertical, int deltaDegrees) {
		if (dish == null || dish.RotatableBehaviour == null || deltaDegrees == 0) {
			return false;
		}
		if (GameManager.RunSimulation) {
			return ApplyServerDishNudge(dish, isVertical, deltaDegrees);
		}
		if (NetworkManager.IsClient) {
			return SendClientDishNudge(dish, isVertical, deltaDegrees);
		}
		return false;
	}

	private static bool ApplyServerDishNudge(SatelliteDish dish, bool isVertical, int deltaDegrees) {
		if (isVertical) {
			double current = Math.Round(dish.RotatableBehaviour.TargetVertical * dish.MaximumVertical);
			double clamped = Math.Max(0.0, Math.Min(dish.MaximumVertical, current + deltaDegrees));
			dish.SetLogicValue(LogicType.Vertical, clamped);
			return true;
		}
		double currentAz = Math.Round(dish.RotatableBehaviour.TargetHorizontal * dish.MaximumHorizontal);
		double wrapped = RocketMath.ModuloCorrect(currentAz + deltaDegrees, dish.MaximumHorizontal);
		dish.SetLogicValue(LogicType.Horizontal, wrapped);
		return true;
	}

	private static bool SendClientDishNudge(SatelliteDish dish, bool isVertical, int deltaDegrees) {
		Interactable interactable = ResolveDishInteractable(dish, isVertical, deltaDegrees > 0);
		Thing sourceThing = InventoryManager.ParentHuman;
		Slot sourceSlot = InventoryManager.ActiveHandSlot;
		if (interactable == null || sourceThing == null || sourceSlot == null) {
			return false;
		}

		int absDegrees = Math.Abs(deltaDegrees);
		bool altKey = absDegrees == 1;
		int clicks = altKey ? 1 : Math.Max(1, absDegrees / 10);
		Interaction interaction = new(sourceThing, sourceSlot, dish, altKey);
		for (int i = 0; i < clicks; i++) {
			NetworkClient.InteractWith(interactable, interaction);
		}
		return true;
	}

	private static Interactable ResolveDishInteractable(SatelliteDish dish, bool isVertical, bool positive) {
		if (isVertical) {
			return positive ? dish.InteractButton4 : dish.InteractButton3;
		}
		return positive ? dish.InteractButton2 : dish.InteractButton1;
	}
}

/// <summary>
/// Builds change-detection signatures for Comms dish and landing-pad lists.
/// </summary>
internal static class CommsHardwareSignatureBuilder {
	private static readonly StringBuilder Builder = new(256);

	/// <summary>Builds a combined signature for the connected dishes, landing pads, and selected indices.</summary>
	public static string Build(
		List<SatelliteDish> dishes,
		List<ITraderDestination> pads,
		int dishIdx,
		int padIdx
	) {
		Builder.Clear();
		Builder.Append(dishIdx).Append('|').Append(padIdx).Append('|');
		AppendDishes(dishes);
		Builder.Append('|');
		AppendPads(pads);
		return Builder.ToString();
	}

	/// <summary>Rebuilds the dish selector button rows.</summary>
	public static void RebuildDishList(
		RectTransform dishListContent,
		List<SatelliteDish> dishes,
		int selectedIndex,
		Action<int> onSelectDish
	) {
		UiPrimitives.ClearChildren(dishListContent);
		if (dishes == null || dishes.Count == 0) {
			CommsUiHelpers.CreateMutedHint(dishListContent, "No dishes");
			return;
		}
		for (int i = 0; i < dishes.Count; i++) {
			SatelliteDish dish = dishes[i];
			if (dish == null) {
				continue;
			}
			int captured = i;
			ScreenListBuilder.CreateItem(dishListContent, dish.DisplayName, () => onSelectDish(captured), selected: i == selectedIndex, height: 28f);
		}
	}

	/// <summary>Rebuilds the landing-pad selector button rows.</summary>
	public static void RebuildPadList(
		RectTransform padListContent,
		List<ITraderDestination> pads,
		int selectedIndex,
		Action<int> onSelectPad
	) {
		UiPrimitives.ClearChildren(padListContent);
		if (pads == null || pads.Count == 0) {
			CommsUiHelpers.CreateMutedHint(padListContent, "No landing pads");
			return;
		}
		for (int i = 0; i < pads.Count; i++) {
			ITraderDestination pad = pads[i];
			if (!ThingLifetime.IsAlive(pad)) {
				continue;
			}
			int captured = i;
			string padName = pad is Thing padThing ? padThing.DisplayName : $"Pad {i + 1}";
			ScreenListBuilder.CreateItem(padListContent, padName, () => onSelectPad(captured), selected: i == selectedIndex, height: 30f);
		}
	}

	private static void AppendDishes(List<SatelliteDish> dishes) {
		if (dishes == null) {
			return;
		}
		for (int i = 0; i < dishes.Count; i++) {
			SatelliteDish d = dishes[i];
			Builder.Append(d != null ? d.ReferenceId : -1L).Append(':')
				.Append(d != null ? d.DisplayName : string.Empty).Append(',');
		}
	}

	private static void AppendPads(List<ITraderDestination> pads) {
		if (pads == null) {
			return;
		}
		for (int i = 0; i < pads.Count; i++) {
			ITraderDestination p = pads[i];
			if (!ThingLifetime.IsAlive(p)) {
				Builder.Append("-1:,");
				continue;
			}
			string padName = p is Thing padThing ? padThing.DisplayName : string.Empty;
			Builder.Append(p.ReferenceId).Append(':').Append(padName).Append(',');
		}
	}
}
