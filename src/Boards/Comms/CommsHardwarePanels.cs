// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
