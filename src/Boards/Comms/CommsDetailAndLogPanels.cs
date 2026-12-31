// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WorldLogSystem;

namespace DelightfulDiegetics.Boards;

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
