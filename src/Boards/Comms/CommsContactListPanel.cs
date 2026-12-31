// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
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

namespace DelightfulDiegetics.Boards;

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
