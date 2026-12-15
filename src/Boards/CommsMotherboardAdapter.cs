// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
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

/// <summary>
/// Full 3D WorldSpace <see cref="ScreenStyle.Terminal"/> screen for <see cref="CommsMotherboard"/>
/// (<c>MotherboardComms</c>). Replaces both vanilla's contacts/log tabs and the 2D
/// <see cref="CommsTerminal"/> hail popup with an inline diegetic detail view.
/// </summary>
internal sealed class CommsMotherboardAdapter : ConsoleBoardAdapter {
	private readonly CommsMotherboard _commsBoard;
	private readonly StringBuilder _sigBuilder = new(512);

	private TextMeshProUGUI _titleLabel;
	private ScreenTabBar _tabBar;

	// Contacts tab
	private GameObject _contactsTabRoot;
	private RectTransform _dishListContent;
	private RectTransform _padListContent;
	private CommsDishAttitudeGraphic _dishAttitudeGraphic;
	private TextMeshProUGUI _dishAzimuthLabel;
	private TextMeshProUGUI _dishVerticalLabel;
	private TextMeshProUGUI _dishStatusLabel;
	private TextMeshProUGUI _dishAbortLabel;
	private TextMeshProUGUI _padStatusLabel;

	private GameObject _contactListRoot;
	private RectTransform _contactListContent;
	private TextMeshProUGUI _noContactsLabel;

	// Inline hail / interrogation / landing detail view (replaces 2D CommsTerminal)
	private GameObject _contactDetailRoot;
	private TextMeshProUGUI _detailTitleLabel;
	private TextMeshProUGUI _detailStatusLabel;
	private TextMeshProUGUI _detailSpecsLabel;
	private CommsSignalScopeGraphic _detailScopeGraphic;
	private RectTransform _detailSignalFillRect;
	private Image _detailSignalFillImage;
	private TextMeshProUGUI _detailSignalValueLabel;
	private TextMeshProUGUI _detailMessageLabel;
	private Button _detailActionButton;
	private string _lastDetailBtnLabel;
	private bool? _lastDetailBtnEnabled;

	// Log tab
	private GameObject _logTabRoot;
	private RectTransform _logListContent;
	private ScrollRect _logScrollRect;

	/// <summary>Cached UI widgets for a single scanned trader contact card.</summary>
	private sealed class ContactCardWidget {
		public long ContactId;
		public TraderContact Contact;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI TimeLabel;
		public Button ActionButton;
		public string LastBtnLabel;
		public bool LastBtnLight;
		public TextMeshProUGUI StatusLabel;
		public GameObject SignalBarsRoot;
		public Image[] SignalBars;
		public GameObject ProgressTrack;
		public RectTransform ProgressFillRect;
		public Image ProgressFillImage;
	}

	private readonly List<ContactCardWidget> _contactCards = new();
	private TraderContact _inspectedContact;
	private TraderContact _trackedInterrogatingContact;
	private SatelliteDish _trackedInterrogatingDish;
	private bool _wasUnpoweredDuringInterrogation;
	private string _abortNotice;
	private float _abortNoticeUntil;
	private string _lastHardwareSig = string.Empty;
	private string _lastContactsSig = string.Empty;
	private string _lastLogText = string.Empty;

	/// <inheritdoc />
	public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	public override int LiveScreenIndex => 0;

	/// <inheritdoc />
	public override float LiveReferenceSize => 480f;

	/// <inheritdoc />
	public override bool HasConfigScreen => false;

	/// <inheritdoc />
	public override float RefreshInterval => 0.20f;

	/// <summary>Creates a UIKit live screen adapter for <paramref name="board"/>.</summary>
	public CommsMotherboardAdapter(CommsMotherboard board) : base(board) {
		_commsBoard = board;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		var (headerRow, titleLbl) = ScreenBuilder.CreateHeader(content, "COMMS");
		_titleLabel = titleLbl;

		_tabBar = ScreenTabBar.Create(
			headerRow.transform,
			new[] { "CONTACTS", "LOG" },
			onSelected: OnTabSelected,
			height: 26f,
			tabWidth: 84f
		);

		BuildContactsTab(content);
		BuildLogTab(content);
		_tabBar.BindPanels(_contactsTabRoot, _logTabRoot);
	}

	/// <summary>Builds the split-pane Contacts tab with dish/pad selectors on the left and scanned contacts on the right.</summary>
	private void BuildContactsTab(RectTransform parent) {
		_contactsTabRoot = ScreenBuilder.CreatePage(parent, "ContactsTab", spacing: 6f);
		LayoutElement rootLe = _contactsTabRoot.GetComponent<LayoutElement>();
		rootLe.flexibleHeight = 1f;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			_contactsTabRoot.transform,
			leftWeight: 0.33f,
			leftMinWidth: 185f,
			leftPreferredWidth: 205f,
			rightMinWidth: 310f,
			rightPreferredWidth: 435f
		);

		// Left pane: Satellite dishes + seamless dual attitude schematic + landing pads
		GameObject dishHeaderRow = ScreenBuilder.CreateRow(leftPanel, "DishHeaderRow", height: 16f, spacing: 4f);
		TextMeshProUGUI dishTitle = UiPrimitives.CreateLabel(dishHeaderRow.transform, "DISHES", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		dishTitle.raycastTarget = false;
		dishTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_dishStatusLabel = UiPrimitives.CreateLabel(
			dishHeaderRow.transform, "NO DISH", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		_dishStatusLabel.alignment = TextAlignmentOptions.MidlineRight;
		_dishStatusLabel.enableWordWrapping = false;
		_dishStatusLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(_dishStatusLabel.gameObject.AddComponent<LayoutElement>(), 92f);

		// Reserve at least 82 px so two dish rows (30 px each) and auto-shown 38 px ▲/▼ step buttons
		// (38 + 6 + 38 = 82 px) never overflow onto the attitude schematic below.
		var (_, dishContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: 82f, showFrame: false, autoHideStepButtons: true);
		_dishListContent = dishContent;

		// Seamless dual dish schematic directly on the panel surface (matching SolarControlAdapter).
		GameObject attGo = UiPrimitives.CreateChild(leftPanel, "AttitudeGraphic", typeof(RectTransform), typeof(CommsDishAttitudeGraphic), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(attGo.GetComponent<LayoutElement>(), 88f, flexibleWidth: 1f);
		_dishAttitudeGraphic = attGo.GetComponent<CommsDishAttitudeGraphic>();
		_dishAttitudeGraphic.raycastTarget = false;

		// Per-dial degree readouts aligned directly beneath Azimuth (left) and Vertical (right) dials.
		GameObject attRow = ScreenBuilder.CreateRow(leftPanel, "DishAttitudeRow", height: 16f, spacing: 0f);
		_dishAzimuthLabel = UiPrimitives.CreateLabel(
			attRow.transform, "---°", 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_dishAzimuthLabel.alignment = TextAlignmentOptions.Center;
		_dishAzimuthLabel.enableWordWrapping = false;
		_dishAzimuthLabel.raycastTarget = false;
		_dishAzimuthLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_dishVerticalLabel = UiPrimitives.CreateLabel(
			attRow.transform, "--°", 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_dishVerticalLabel.alignment = TextAlignmentOptions.Center;
		_dishVerticalLabel.enableWordWrapping = false;
		_dishVerticalLabel.raycastTarget = false;
		_dishVerticalLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_dishAbortLabel = UiPrimitives.CreateLabel(
			leftPanel, string.Empty, 10.5f, ScreenTheme.VariantWarning, FontStyles.Bold);
		_dishAbortLabel.enableWordWrapping = false;
		_dishAbortLabel.overflowMode = TextOverflowModes.Ellipsis;
		_dishAbortLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_dishAbortLabel.gameObject.AddComponent<LayoutElement>(), 14f, flexibleWidth: 1f);
		_dishAbortLabel.gameObject.SetActive(false);

		ScreenBuilder.CreateDivider(leftPanel);

		GameObject padHeaderRow = ScreenBuilder.CreateRow(leftPanel, "PadHeaderRow", height: 16f, spacing: 4f);
		TextMeshProUGUI padTitle = UiPrimitives.CreateLabel(padHeaderRow.transform, "LANDING PADS", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		padTitle.raycastTarget = false;
		padTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

		_padStatusLabel = UiPrimitives.CreateLabel(
			padHeaderRow.transform, string.Empty, 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		_padStatusLabel.alignment = TextAlignmentOptions.MidlineRight;
		_padStatusLabel.enableWordWrapping = false;
		_padStatusLabel.overflowMode = TextOverflowModes.Ellipsis;
		_padStatusLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(_padStatusLabel.gameObject.AddComponent<LayoutElement>(), 78f);

		var (_, padContent, _, _) = ScreenListBuilder.Create(
			leftPanel, height: -1f, showFrame: false, autoHideStepButtons: true);
		_padListContent = padContent;

		// Right pane: Contact list view + inline hail detail view
		BuildContactListView(rightPanel);
		BuildContactDetailView(rightPanel);
		_contactDetailRoot.SetActive(false);
	}

	/// <summary>Builds the scrollable contact card list view inside the right pane.</summary>
	private void BuildContactListView(Transform parent) {
		_contactListRoot = ScreenBuilder.CreatePage(parent, "ContactListView", spacing: 6f);
		LayoutElement le = _contactListRoot.GetComponent<LayoutElement>();
		le.flexibleHeight = 1f;

		ScreenBuilder.CreateSectionHeader(_contactListRoot.transform, "SCANNED CONTACTS");

		var (_, listContent, _, _) = ScreenListBuilder.Create(
			_contactListRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_contactListContent = listContent;

		_noContactsLabel = UiPrimitives.CreateLabel(
			_contactListContent, "No contacts detected", 13f, ScreenTheme.TextMuted, FontStyles.Normal);
		_noContactsLabel.alignment = TextAlignmentOptions.Center;
		_noContactsLabel.raycastTarget = false;
		LayoutElement emptyLe = _noContactsLabel.gameObject.AddComponent<LayoutElement>();
		emptyLe.flexibleWidth = 1f;
		emptyLe.preferredHeight = 48f;
		_noContactsLabel.gameObject.SetActive(false);
	}

	/// <summary>Builds the inline contact hail and landing detail view replacing vanilla's 2D CommsTerminal.</summary>
	private void BuildContactDetailView(Transform parent) {
		_contactDetailRoot = ScreenBuilder.CreatePage(parent, "ContactDetailView", spacing: 6f);
		LayoutElement le = _contactDetailRoot.GetComponent<LayoutElement>();
		le.flexibleHeight = 1f;

		GameObject headerRow = ScreenBuilder.CreateRow(_contactDetailRoot.transform, "DetailHeader", height: 30f, spacing: 6f);
		_detailTitleLabel = UiPrimitives.CreateLabel(
			headerRow.transform, "CONTACT", 15f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_detailTitleLabel.enableWordWrapping = false;
		_detailTitleLabel.overflowMode = TextOverflowModes.Ellipsis;
		_detailTitleLabel.raycastTarget = false;
		LayoutElement titleLe = _detailTitleLabel.gameObject.AddComponent<LayoutElement>();
		titleLe.preferredWidth = 0f;
		titleLe.flexibleWidth = 1f;

		ScreenButtonBuilder.CreateCompactButton(
			headerRow.transform, "BACK", CloseContactDetail, width: 64f, height: 26f);

		GameObject statusRow = ScreenBuilder.CreateRow(_contactDetailRoot.transform, "DetailStatusRow", height: 18f, spacing: 6f);
		_detailStatusLabel = UiPrimitives.CreateLabel(
			statusRow.transform, string.Empty, 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		_detailStatusLabel.enableWordWrapping = false;
		_detailStatusLabel.raycastTarget = false;
		LayoutElement statusLe = _detailStatusLabel.gameObject.AddComponent<LayoutElement>();
		statusLe.preferredWidth = 0f;
		statusLe.flexibleWidth = 1f;

		_detailSpecsLabel = UiPrimitives.CreateLabel(
			statusRow.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		_detailSpecsLabel.alignment = TextAlignmentOptions.MidlineRight;
		_detailSpecsLabel.enableWordWrapping = false;
		_detailSpecsLabel.raycastTarget = false;
		LayoutElement specsLe = _detailSpecsLabel.gameObject.AddComponent<LayoutElement>();
		specsLe.preferredWidth = 140f;

		// Live RF carrier oscilloscope inset.
		GameObject scopeBg = UiPrimitives.CreateChild(_contactDetailRoot.transform, "ScopeLcd", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(scopeBg.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.SetFixedHeight(scopeBg.GetComponent<LayoutElement>(), 68f, flexibleWidth: 1f);

		GameObject scopeGo = UiPrimitives.CreateChild(scopeBg.transform, "SignalScope", typeof(RectTransform), typeof(CommsSignalScopeGraphic));
		UiPrimitives.StretchFull(scopeGo.GetComponent<RectTransform>(), new Vector2(4f, 3f), new Vector2(-4f, -3f));
		_detailScopeGraphic = scopeGo.GetComponent<CommsSignalScopeGraphic>();
		_detailScopeGraphic.raycastTarget = false;

		// Signal-to-threshold bar with a vertical lock tick at 100% required wattage (66.7% of track).
		GameObject sigRow = ScreenBuilder.CreateRow(_contactDetailRoot.transform, "SignalThresholdRow", height: 16f, spacing: 6f);
		TextMeshProUGUI sigTag = UiPrimitives.CreateLabel(sigRow.transform, "SIG", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		sigTag.raycastTarget = false;
		UiPrimitives.SetFixedWidth(sigTag.gameObject.AddComponent<LayoutElement>(), 26f);

		(GameObject sigTrack, RectTransform sigFillRect, Image sigFillImg) = CreateProgressBar(sigRow.transform, 0f, ScreenTheme.TextPrimary, height: 8f);
		_detailSignalFillRect = sigFillRect;
		_detailSignalFillImage = sigFillImg;
		GameObject lockTick = UiPrimitives.CreateChild(sigTrack.transform, "LockTick", typeof(RectTransform), typeof(Image));
		UiPrimitives.ConfigureSlicedImage(lockTick.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextPrimary, raycastTarget: false);
		RectTransform tickRt = lockTick.GetComponent<RectTransform>();
		tickRt.anchorMin = new Vector2(0.667f, 0f);
		tickRt.anchorMax = new Vector2(0.667f, 1f);
		tickRt.sizeDelta = new Vector2(2f, 4f);
		tickRt.anchoredPosition = Vector2.zero;

		_detailSignalValueLabel = UiPrimitives.CreateLabel(sigRow.transform, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Normal);
		_detailSignalValueLabel.alignment = TextAlignmentOptions.MidlineRight;
		_detailSignalValueLabel.enableWordWrapping = false;
		_detailSignalValueLabel.raycastTarget = false;
		UiPrimitives.SetFixedWidth(_detailSignalValueLabel.gameObject.AddComponent<LayoutElement>(), 104f);

		var (_, msgContent, _, _) = ScreenListBuilder.Create(
			_contactDetailRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_detailMessageLabel = UiPrimitives.CreateLabel(
			msgContent, string.Empty, 13f, ScreenTheme.TextPrimary, FontStyles.Normal);
		_detailMessageLabel.enableWordWrapping = true;
		_detailMessageLabel.alignment = TextAlignmentOptions.TopLeft;
		_detailMessageLabel.raycastTarget = false;
		LayoutElement msgLe = _detailMessageLabel.gameObject.AddComponent<LayoutElement>();
		msgLe.flexibleWidth = 1f;

		_detailActionButton = ScreenButtonBuilder.Create(
			_contactDetailRoot.transform, "INTERROGATE", OnDetailActionClicked, height: 32f, variant: ScreenVariant.Light);
	}

	/// <summary>Builds the scrollable World Log tab.</summary>
	private void BuildLogTab(RectTransform parent) {
		_logTabRoot = ScreenBuilder.CreatePage(parent, "LogTab", spacing: 6f);
		LayoutElement rootLe = _logTabRoot.GetComponent<LayoutElement>();
		rootLe.flexibleHeight = 1f;

		ScreenBuilder.CreateSectionHeader(_logTabRoot.transform, "COMMS LOG");

		var (scroll, logContent, _, _) = ScreenListBuilder.Create(
			_logTabRoot.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_logScrollRect = scroll;
		_logListContent = logContent;
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_commsBoard == null) return;

		string title = GetCustomConsoleTitle() ?? "COMMS";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		if (_tabBar != null && _tabBar.SelectedIndex == 1) {
			RefreshLogTab();
			return;
		}

		RefreshHardwareLists();
		RefreshContactsOrDetail();
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_inspectedContact = null;
		_trackedInterrogatingContact = null;
		_trackedInterrogatingDish = null;
		_wasUnpoweredDuringInterrogation = false;
		_abortNotice = null;
		_abortNoticeUntil = 0f;
	}

	/// <summary>Refreshes either the World Log or Contacts view when switching tabs.</summary>
	private void OnTabSelected(int index) {
		if (index == 1) {
			RefreshLogTab();
		} else {
			_lastContactsSig = string.Empty;
			RefreshLive();
		}
	}

	/// <summary>Rebuilds the left-pane dish and landing pad selector lists when connected hardware changes.</summary>
	private void RefreshHardwareLists() {
		List<SatelliteDish> dishes = _commsBoard.SatelliteDishes;
		List<ITraderDestination> pads = _commsBoard.LandingPads;
		int dishIdx = _commsBoard.SelectedDishIndex;
		int padIdx = _commsBoard.SelectedPadIndex;

		UpdateDishTelemetryText(_commsBoard.SelectedDish);
		UpdatePadStatusText(_commsBoard.SelectedLandingPad);

		_sigBuilder.Clear();
		_sigBuilder.Append(dishIdx).Append('|').Append(padIdx).Append('|');
		if (dishes != null) {
			for (int i = 0; i < dishes.Count; i++) {
				SatelliteDish d = dishes[i];
				_sigBuilder.Append(d != null ? d.ReferenceId : -1L).Append(':').Append(d != null ? d.DisplayName : string.Empty).Append(',');
			}
		}
		_sigBuilder.Append('|');
		if (pads != null) {
			for (int i = 0; i < pads.Count; i++) {
				ITraderDestination p = pads[i];
				if (!IsPadAlive(p)) {
					_sigBuilder.Append("-1:,");
					continue;
				}
				string padName = p is Thing padThing ? padThing.DisplayName : string.Empty;
				_sigBuilder.Append(p.ReferenceId).Append(':').Append(padName).Append(',');
			}
		}

		string sig = _sigBuilder.ToString();
		if (sig == _lastHardwareSig) return;
		_lastHardwareSig = sig;

		UiPrimitives.ClearChildren(_dishListContent);
		if (dishes == null || dishes.Count == 0) {
			CreateMutedHint(_dishListContent, "No dishes");
		} else {
			for (int i = 0; i < dishes.Count; i++) {
				SatelliteDish dish = dishes[i];
				if (dish == null) continue;
				int captured = i;
				ScreenListBuilder.CreateItem(
					_dishListContent,
					dish.DisplayName,
					() => SelectDish(captured),
					selected: i == dishIdx,
					height: 30f
				);
			}
		}

		UiPrimitives.ClearChildren(_padListContent);
		if (pads == null || pads.Count == 0) {
			CreateMutedHint(_padListContent, "No landing pads");
		} else {
			for (int i = 0; i < pads.Count; i++) {
				ITraderDestination pad = pads[i];
				if (!IsPadAlive(pad)) continue;
				int captured = i;
				string padName = pad is Thing padThing ? padThing.DisplayName : $"Pad {i + 1}";
				ScreenListBuilder.CreateItem(
					_padListContent,
					padName,
					() => SelectPad(captured),
					selected: i == padIdx,
					height: 30f
				);
			}
		}
	}

	/// <summary>Updates the selected satellite dish attitude schematic, single-line status, and any recent abort notice.</summary>
	private void UpdateDishTelemetryText(SatelliteDish dish) {
		if (_dishStatusLabel == null) return;
		if (dish == null) {
			_trackedInterrogatingContact = null;
			_trackedInterrogatingDish = null;
			_dishAttitudeGraphic?.SetAttitude(false, 0f, 0f, ScreenTheme.TextMuted);
			if (_dishAzimuthLabel != null) _dishAzimuthLabel.text = "---°";
			if (_dishVerticalLabel != null) _dishVerticalLabel.text = "--°";
			_dishStatusLabel.text = "NO DISH";
			_dishStatusLabel.color = ScreenTheme.TextMuted;
			_dishAbortLabel?.gameObject.SetActive(false);
			return;
		}

		// Detect an active interrogation aborting before completion (e.g. grid brownout under full transmit load).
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
		} else if (_trackedInterrogatingContact != null && _trackedInterrogatingDish == dish) {
			if (!_trackedInterrogatingContact.Contacted && !_trackedInterrogatingContact.BeingDestroyed) {
				_abortNotice = !dish.OnOff
					? "Aborted: dish off"
					: (!dish.Powered || _wasUnpoweredDuringInterrogation)
						? "Aborted: no power"
						: "Aborted: signal lost";
				_abortNoticeUntil = Time.unscaledTime + 6f;
			}
			_trackedInterrogatingContact = null;
			_trackedInterrogatingDish = null;
			_wasUnpoweredDuringInterrogation = false;
		}

		string pwr = HeavyMotherboardFormatting.FormatWatts(dish.Setting);
		bool hasAbort = !string.IsNullOrEmpty(_abortNotice) && Time.unscaledTime < _abortNoticeUntil;
		if (!hasAbort) {
			_abortNotice = null;
		}

		// SatelliteDish.Horizontal and Vertical are normalised 0..1 ratios (multiplied by MaximumHorizontal/MaximumVertical for degrees).
		float azDeg = (float)(dish.Horizontal * dish.MaximumHorizontal);
		float vertDeg = (float)(dish.Vertical * dish.MaximumVertical);
		bool isSlewing = dish.RotatableBehaviour != null && dish.RotatableBehaviour.IsMoving;
		float targetAz = dish.RotatableBehaviour != null
			? (float)(dish.RotatableBehaviour.TargetHorizontal * dish.MaximumHorizontal)
			: azDeg;
		float targetVert = dish.RotatableBehaviour != null
			? (float)(dish.RotatableBehaviour.TargetVertical * dish.MaximumVertical)
			: vertDeg;

		string statusText;
		Color statusColor;
		if (!dish.OnOff) {
			statusText = "OFF";
			statusColor = ScreenTheme.TextMuted;
		} else if (!dish.Powered) {
			statusText = "NO POWER";
			statusColor = ScreenTheme.VariantDanger;
		} else if (dish.InterrogatingContact != null) {
			statusText = $"TX {pwr}";
			statusColor = ScreenTheme.VariantWarning;
		} else if (isSlewing) {
			statusText = "SLEWING";
			statusColor = ScreenTheme.VariantWarning;
		} else {
			statusText = pwr;
			statusColor = ScreenTheme.TextPrimary;
		}

		Color pointerColor = !dish.OnOff
			? ScreenTheme.TextMuted
			: !dish.Powered
				? ScreenTheme.VariantDanger
				: ScreenTheme.VariantAccent;

		_dishAttitudeGraphic?.SetAttitude(true, azDeg, vertDeg, pointerColor, isSlewing, targetAz, targetVert);

		if (_dishAzimuthLabel != null) {
			string azText = $"{Mathf.RoundToInt(azDeg)}°";
			if (_dishAzimuthLabel.text != azText) {
				_dishAzimuthLabel.text = azText;
			}
		}
		if (_dishVerticalLabel != null) {
			string vertText = $"{Mathf.RoundToInt(vertDeg)}°";
			if (_dishVerticalLabel.text != vertText) {
				_dishVerticalLabel.text = vertText;
			}
		}

		if (_dishStatusLabel.text != statusText) {
			_dishStatusLabel.text = statusText;
		}
		if (_dishStatusLabel.color != statusColor) {
			_dishStatusLabel.color = statusColor;
		}

		if (_dishAbortLabel != null) {
			if (_dishAbortLabel.gameObject.activeSelf != hasAbort) {
				_dishAbortLabel.gameObject.SetActive(hasAbort);
			}
			if (hasAbort && _dishAbortLabel.text != _abortNotice) {
				_dishAbortLabel.text = _abortNotice;
			}
		}
	}

	/// <summary>Updates either the inspected contact hail panel or the scanned contact card list.</summary>
	private void RefreshContactsOrDetail() {
		SatelliteDish dish = _commsBoard.SelectedDish;
		CommsMotherboardUIData uiData = new(dish, _commsBoard.SelectedLandingPad);

		if (_inspectedContact != null) {
			if (!ContainsContact(uiData, _inspectedContact)) {
				CloseContactDetail();
			} else {
				_contactListRoot?.SetActive(false);
				_contactDetailRoot?.SetActive(true);
				RefreshContactDetail(_inspectedContact, dish);
				return;
			}
		}

		_contactDetailRoot?.SetActive(false);
		_contactListRoot?.SetActive(true);

		ScannedContactUIData[] contacts = uiData.ScannedContactsDatas;
		List<ScannedContactUIData> valid = new();
		_sigBuilder.Clear();
		if (contacts != null) {
			for (int i = 0; i < contacts.Length; i++) {
				ScannedContactUIData c = contacts[i];
				if (!c.IsValid()) continue;
				valid.Add(c);
				_sigBuilder.Append(c.TraderContact.ReferenceId).Append(';');
			}
		}

		bool hasContacts = valid.Count > 0;
		_noContactsLabel?.gameObject.SetActive(!hasContacts);

		string idSig = _sigBuilder.ToString();
		if (idSig != _lastContactsSig || _contactCards.Count != valid.Count) {
			_lastContactsSig = idSig;
			_contactCards.Clear();
			for (int i = _contactListContent.childCount - 1; i >= 0; i--) {
				Transform child = _contactListContent.GetChild(i);
				if (_noContactsLabel != null && child == _noContactsLabel.transform) continue;
				UnityEngine.Object.Destroy(child.gameObject);
			}
			for (int i = 0; i < valid.Count; i++) {
				_contactCards.Add(BuildContactCard(_contactListContent, valid[i]));
			}
		}

		for (int i = 0; i < valid.Count; i++) {
			UpdateContactCard(_contactCards[i], valid[i]);
		}
	}

	/// <summary>Creates a framed contact card widget for a single scanned trader contact.</summary>
	private ContactCardWidget BuildContactCard(Transform parent, ScannedContactUIData data) {
		TraderContact contact = data.TraderContact;
		RectTransform card = ScreenBuilder.CreateFramedPanel(parent, "ContactCard", padding: 6, spacing: 3f);
		LayoutElement cardLe = card.gameObject.AddComponent<LayoutElement>();
		cardLe.preferredHeight = 66f;
		cardLe.minHeight = 66f;
		cardLe.flexibleHeight = 0f;
		cardLe.flexibleWidth = 1f;

		// Row 1: Contact name + 5-bar signal meter + time remaining + action button
		GameObject topRow = ScreenBuilder.CreateRow(card.transform, "TopRow", height: 24f, spacing: 6f);
		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(
			topRow.transform, contact.ContactName ?? "Unknown", 13.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.preferredWidth = 0f;
		nameLe.flexibleWidth = 1f;

		var (signalRoot, signalBars) = CreateSignalStrengthBars(topRow.transform);

		TextMeshProUGUI timeLbl = UiPrimitives.CreateLabel(
			topRow.transform, string.Empty, 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		timeLbl.alignment = TextAlignmentOptions.MidlineRight;
		timeLbl.raycastTarget = false;
		LayoutElement timeLe = timeLbl.gameObject.AddComponent<LayoutElement>();
		timeLe.minWidth = 44f;
		timeLe.preferredWidth = 44f;

		ContactCardWidget widget = new() {
			ContactId = contact.ReferenceId,
			Contact = contact,
			NameLabel = nameLbl,
			TimeLabel = timeLbl,
			SignalBarsRoot = signalRoot,
			SignalBars = signalBars
		};

		widget.ActionButton = ScreenButtonBuilder.CreateCompactButton(
			topRow.transform, "HAIL", () => OpenContactDetail(widget.Contact), width: 64f, height: 22f);

		// Row 2: Clean status line (pad specs live inside the Hail detail screen)
		GameObject botRow = ScreenBuilder.CreateRow(card.transform, "BotRow", height: 18f, spacing: 6f);
		TextMeshProUGUI statusLbl = UiPrimitives.CreateLabel(
			botRow.transform, string.Empty, 11.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		statusLbl.enableWordWrapping = false;
		statusLbl.overflowMode = TextOverflowModes.Ellipsis;
		statusLbl.raycastTarget = false;
		LayoutElement stLe = statusLbl.gameObject.AddComponent<LayoutElement>();
		stLe.preferredWidth = 0f;
		stLe.flexibleWidth = 1f;
		widget.StatusLabel = statusLbl;

		// Compact progress bar (toggled in place when resolving or interrogating)
		(widget.ProgressTrack, widget.ProgressFillRect, widget.ProgressFillImage) =
			CreateProgressBar(card.transform, 0f, ScreenTheme.VariantLight, height: 4f);
		widget.ProgressTrack.SetActive(false);

		return widget;
	}

	/// <summary>Synchronises a contact card with progressive disclosure based on resolve/interrogation state.</summary>
	private static void UpdateContactCard(ContactCardWidget widget, ScannedContactUIData data) {
		widget.Contact = data.TraderContact;
		string name = data.TraderContact.ContactName ?? "Unknown";
		if (widget.NameLabel.text != name) widget.NameLabel.text = name;

		string eta = FormatCompactMinutes(data.TimeRemainingSeconds);
		if (widget.TimeLabel.text != eta) widget.TimeLabel.text = eta;
		Color etaCol = data.TimeRemainingSeconds > 0 && data.TimeRemainingSeconds < 120
			? ScreenTheme.VariantWarning
			: ScreenTheme.TextMuted;
		if (widget.TimeLabel.color != etaCol) widget.TimeLabel.color = etaCol;

		bool isResolving = data.ContactState == ContactState.Resolving || data.ContactState == ContactState.Unknown;

		// Hide HAIL button and signal bars while still resolving so unresolved cards stay calm and readable.
		if (widget.ActionButton.gameObject.activeSelf == isResolving) {
			widget.ActionButton.gameObject.SetActive(!isResolving);
		}
		if (widget.SignalBarsRoot != null && widget.SignalBarsRoot.activeSelf == isResolving) {
			widget.SignalBarsRoot.SetActive(!isResolving);
		}

		if (!isResolving) {
			string btnLabel = data.CurrentlyTrading
				? "LANDED"
				: data.ContactState == ContactState.Contacted ? "LAND" : "HAIL";
			if (widget.LastBtnLabel != btnLabel) {
				widget.LastBtnLabel = btnLabel;
				ScreenButtonBuilder.SetLabel(widget.ActionButton, btnLabel);
			}
			bool canOpen = !data.CurrentlyTrading && (data.ContactButtonInteractable || data.LandButtonInteractable || data.ContactState == ContactState.Interrogating);
			if (widget.ActionButton.interactable != canOpen) {
				widget.ActionButton.interactable = canOpen;
			}
			bool isLight = data.LandButtonInteractable;
			if (widget.LastBtnLight != isLight) {
				widget.LastBtnLight = isLight;
				ScreenButtonBuilder.SetVariant(widget.ActionButton, isLight ? ScreenVariant.Light : ScreenVariant.Neutral);
			}

			if (widget.SignalBars != null && data.ScanningDish != null) {
				float ratio = data.TraderContact.InterrogationWattageRatio(data.ScanningDish);
				int litBars = data.ContactState == ContactState.Contacted
					? 5
					: ratio >= 1f
						? 5
						: Mathf.Clamp(Mathf.CeilToInt(ratio * 4f), 0, 4);
				Color litColor = data.ContactState == ContactState.Contacted
					? ScreenTheme.VariantSuccess
					: ratio >= 1f
						? ScreenTheme.TextPrimary
						: ScreenTheme.TextMuted;
				Color dimColor = UiTheme.WithAlpha(ScreenTheme.PanelBorder, 0.35f);
				for (int i = 0; i < widget.SignalBars.Length; i++) {
					Color targetCol = i < litBars ? litColor : dimColor;
					if (widget.SignalBars[i].color != targetCol) {
						widget.SignalBars[i].color = targetCol;
					}
				}
			}
		}

		string status = FormatCardStatus(data);
		if (widget.StatusLabel.text != status) widget.StatusLabel.text = status;
		widget.StatusLabel.color = data.ContactState == ContactState.Contacted
			? ScreenTheme.VariantSuccess
			: data.ContactState == ContactState.Interrogating
				? ScreenTheme.VariantWarning
				: ScreenTheme.TextMuted;

		bool showProgress = data.ContactState == ContactState.Resolving || data.ContactState == ContactState.Interrogating;
		if (widget.ProgressTrack.activeSelf != showProgress) {
			widget.ProgressTrack.SetActive(showProgress);
		}
		if (showProgress) {
			float pct = data.ContactState == ContactState.Resolving && data.CurrentTimeTillResolve >= 9999
				? 0f
				: Mathf.Clamp01(data.ProgressBarPercentage());
			widget.ProgressFillRect.anchorMax = new Vector2(pct, 1f);
			widget.ProgressFillImage.color = data.ContactState == ContactState.Interrogating
				? ScreenTheme.VariantSuccess
				: ScreenTheme.VariantLight;
		}
	}

	/// <summary>Formats a human-friendly contact card status line, suppressing vanilla's 99999s slewing sentinel.</summary>
	private static string FormatCardStatus(ScannedContactUIData data) {
		if (data.CurrentlyTrading) return "Docked";
		switch (data.ContactState) {
			case ContactState.Resolving:
				if (data.CurrentTimeTillResolve >= 9999) return "Paused while dish moves";
				return $"Resolving: {FormatHumanSeconds(data.CurrentTimeTillResolve)}";
			case ContactState.Unknown:
				return "Resolving...";
			case ContactState.Resolved:
				return $"{data.DishAlignment}° off-axis";
			case ContactState.Interrogating:
				int pct = (int)Mathf.Clamp(data.NormalizedSecondsConnected / Mathf.Max(0.1f, data.SecondsRequiredToContact) * 100f, 0f, 100f);
				return $"Interrogating: {pct}%";
			case ContactState.Contacted:
				return "Ready to land";
			default:
				return string.Empty;
		}
	}

	/// <summary>Formats departure countdowns in calm human-scaled minutes (e.g. <c>12m</c>, <c>&lt;1m</c>).</summary>
	private static string FormatCompactMinutes(int seconds) {
		if (seconds <= 0) return "0m";
		if (seconds < 60) return "<1m";
		return $"{seconds / 60}m";
	}

	/// <summary>Formats resolve durations cleanly as <c>24s</c> or <c>3m 46s</c>.</summary>
	private static string FormatHumanSeconds(int seconds) {
		if (seconds <= 0) return "0s";
		if (seconds < 60) return $"{seconds}s";
		int mins = seconds / 60;
		int rem = seconds % 60;
		return rem > 0 ? $"{mins}m {rem}s" : $"{mins}m";
	}

	/// <summary>Creates a thin horizontal progress bar track and fill rect.</summary>
	private static (GameObject track, RectTransform fillRect, Image fillImg) CreateProgressBar(Transform parent, float ratio, Color fillColor, float height) {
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

	/// <summary>Creates a compact 5-bar rising signal strength meter inside a contact card row.</summary>
	private static (GameObject root, Image[] bars) CreateSignalStrengthBars(Transform parent) {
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
			rt.anchorMin = new Vector2(0f, 0f);
			rt.anchorMax = new Vector2(0f, 0f);
			rt.pivot = new Vector2(0f, 0f);
			rt.anchoredPosition = new Vector2(i * (barWidth + gap), 1f);
			rt.sizeDelta = new Vector2(barWidth, h);
			bars[i] = img;
		}
		return (container, bars);
	}

	/// <summary>Formats compact pad size, runway length, and atmosphere requirements for a trader contact.</summary>
	private static string FormatContactSpecs(TraderContact contact) {
		if (contact == null) return string.Empty;
		Vector2 pad = contact.RequiredPadSize();
		string size = $"{Mathf.CeilToInt(pad.x)}x{Mathf.CeilToInt(pad.y)}";
		string rwy = contact.RequiresThreshold && contact.RequiredRunwayLength > 0
			? $" RWY {contact.RequiredRunwayLength}"
			: string.Empty;
		string atm = contact.RequiredPadEnvironment == SpeciesClass.Human ? " O2" : string.Empty;
		return $"{size}{rwy}{atm}";
	}

	/// <summary>Updates the inline contact detail panel with signal strength, interrogation status, and landing readiness.</summary>
	private void RefreshContactDetail(TraderContact contact, SatelliteDish dish) {
		if (_detailTitleLabel != null) {
			_detailTitleLabel.text = contact.ContactName ?? "CONTACT";
		}

		if (dish == null) {
			if (_detailStatusLabel != null) _detailStatusLabel.text = "NO DISH SELECTED";
			if (_detailSpecsLabel != null) _detailSpecsLabel.text = FormatContactSpecs(contact);
			_detailScopeGraphic?.SetSignalState(0f, false, false, false);
			if (_detailSignalFillRect != null) _detailSignalFillRect.anchorMax = new Vector2(0f, 1f);
			if (_detailSignalValueLabel != null) _detailSignalValueLabel.text = string.Empty;
			if (_detailMessageLabel != null) _detailMessageLabel.text = string.Empty;
			if (_detailActionButton != null) {
				_lastDetailBtnLabel = "UNAVAILABLE";
				_lastDetailBtnEnabled = false;
				ScreenButtonBuilder.SetLabel(_detailActionButton, "UNAVAILABLE");
				_detailActionButton.interactable = false;
				ScreenButtonBuilder.SetVariant(_detailActionButton, ScreenVariant.Neutral);
			}
			return;
		}

		List<string> lines = contact.GetMessageText(_commsBoard) ?? new List<string>();
		bool hasLandingWarning = lines.Count > 1;
		float wattageOnContact = dish.GetWattageOnContact(contact);
		float ratio = contact.InterrogationWattageRatio(dish);
		float totalSec = contact.TotalInterrogationTimeAtWattage(wattageOnContact);
		float remSec = contact.InterrogationTimeRemainingAtWattage(wattageOnContact);

		string statusLine;
		string buttonLabel;
		bool buttonEnabled;

		if (contact.InterrogatingDish != null && contact.InterrogatingDish != dish) {
			lines.Add(GameStrings.CommsTerminalInterrogationInProgressAnother);
			statusLine = "INTERROGATING ON ANOTHER DISH";
			buttonLabel = "BUSY";
			buttonEnabled = false;
		} else if (contact.InterrogatingDish != null && !contact.Contacted) {
			lines.Add(GameStrings.CommsTerminalInterrogationInProgress);
			lines.Add($"Signal: {HeavyMotherboardFormatting.FormatWatts(wattageOnContact)} / {HeavyMotherboardFormatting.FormatWatts(dish.Setting)}");
			lines.Add($"ETA: {HeavyMotherboardFormatting.FormatDuration(remSec)}");
			statusLine = "INTERROGATION IN PROGRESS";
			buttonLabel = "INTERROGATING...";
			buttonEnabled = false;
		} else if (contact.Contacted) {
			ITraderDestination pad = _commsBoard.SelectedLandingPad;
			bool canLand = IsPadAlive(pad) && pad.CurrentTradingContact == null && pad.CanTraderLand(contact, out _) && !hasLandingWarning;
			if (canLand) {
				lines.Add(GameStrings.CommsTerminalContactingComplete);
			}
			statusLine = canLand ? "READY FOR LANDING" : "LANDING BLOCKED";
			buttonLabel = "LAND TRADER";
			buttonEnabled = canLand;
		} else {
			lines.Add($"Tx draw: {HeavyMotherboardFormatting.FormatWatts(dish.Setting)}");
			if (dish.DishScannedContacts.TryGetData(contact, out ScannedContactData scanData)) {
				float gainPct = Mathf.Clamp01(dish.DegreesToWattageMultiplierPlaceholder(scanData.LastScannedDegreeOffset)) * 100f;
				lines.Add($"Off-axis: {Mathf.RoundToInt(scanData.LastScannedDegreeOffset)}° ({Mathf.RoundToInt(gainPct)}% gain)");
			}
			if (ratio >= 1f) {
				if (dish.InterrogatingContact != null) {
					lines.Add(GameStrings.CommsTerminalDishBusy);
					statusLine = "DISH BUSY";
					buttonLabel = "DISH BUSY";
					buttonEnabled = false;
				} else {
					lines.Add($"Est. time: {HeavyMotherboardFormatting.FormatDuration(totalSec)}");
					statusLine = "SIGNAL LOCKED";
					buttonLabel = "INTERROGATE";
					buttonEnabled = true;
				}
			} else {
				lines.Add(GameStrings.CommsTerminalNotEnoughEnergy);
				statusLine = "INSUFFICIENT POWER";
				buttonLabel = "LOW POWER";
				buttonEnabled = false;
			}
		}

		if (_detailStatusLabel != null) {
			if (_detailStatusLabel.text != statusLine) {
				_detailStatusLabel.text = statusLine;
			}
			Color stCol = contact.Contacted
				? (buttonEnabled ? ScreenTheme.VariantSuccess : ScreenTheme.VariantDanger)
				: (contact.InterrogatingDish != null && !contact.Contacted)
					? ScreenTheme.VariantWarning
					: ratio >= 1f
						? ScreenTheme.VariantSuccess
						: ScreenTheme.VariantWarning;
			if (_detailStatusLabel.color != stCol) {
				_detailStatusLabel.color = stCol;
			}
		}

		if (_detailSpecsLabel != null) {
			string specs = FormatContactSpecs(contact);
			if (_detailSpecsLabel.text != specs) {
				_detailSpecsLabel.text = specs;
			}
		}

		bool isInterrogating = contact.InterrogatingDish == dish && !contact.Contacted;
		_detailScopeGraphic?.SetSignalState(ratio, isInterrogating, contact.Contacted, dish.Powered && dish.OnOff);

		if (_detailSignalFillRect != null && _detailSignalFillImage != null) {
			// Threshold tick sits at 66.7% (ratio == 1.0 maps to 0.667, capping at 1.5x).
			float barFill = Mathf.Clamp01(ratio / 1.5f);
			_detailSignalFillRect.anchorMax = new Vector2(barFill, 1f);
			_detailSignalFillImage.color = !dish.Powered
				? ScreenTheme.VariantDanger
				: (contact.Contacted || ratio >= 1f)
					? ScreenTheme.VariantSuccess
					: ScreenTheme.VariantWarning;
		}
		if (_detailSignalValueLabel != null) {
			string sigVal = $"{HeavyMotherboardFormatting.FormatWatts(wattageOnContact)} / {HeavyMotherboardFormatting.FormatWatts(contact.MinimumWattsToContact)}";
			if (_detailSignalValueLabel.text != sigVal) {
				_detailSignalValueLabel.text = sigVal;
			}
		}
		if (_detailMessageLabel != null) {
			string msg = CommsTerminal.ParseText(lines);
			if (_detailMessageLabel.text != msg) {
				_detailMessageLabel.text = msg;
			}
		}
		if (_detailActionButton != null) {
			if (_lastDetailBtnLabel != buttonLabel) {
				_lastDetailBtnLabel = buttonLabel;
				ScreenButtonBuilder.SetLabel(_detailActionButton, buttonLabel);
			}
			if (_lastDetailBtnEnabled != buttonEnabled) {
				_lastDetailBtnEnabled = buttonEnabled;
				_detailActionButton.interactable = buttonEnabled;
				ScreenButtonBuilder.SetVariant(_detailActionButton, buttonEnabled ? ScreenVariant.Light : ScreenVariant.Neutral);
				if (!buttonEnabled) {
					TextMeshProUGUI lbl = _detailActionButton.GetComponentInChildren<TextMeshProUGUI>();
					if (lbl != null) {
						lbl.color = ScreenTheme.TextMuted;
					}
				}
			}
		}
	}

	/// <summary>Starts trader interrogation or calls the contacted trader to the selected landing pad.</summary>
	private void OnDetailActionClicked() {
		if (_inspectedContact == null || _commsBoard == null) return;
		SatelliteDish dish = _commsBoard.SelectedDish;
		ITraderDestination pad = _commsBoard.SelectedLandingPad;

		if (_inspectedContact.Contacted) {
			if (IsPadAlive(pad) && pad.CurrentTradingContact == null && pad.CanTraderLand(_inspectedContact, out _)) {
				if (GameManager.RunSimulation) {
					pad.ServerCallTrader(isLanding: true, _inspectedContact);
				} else if (NetworkManager.IsClient) {
					NetworkClient.CallTrader(isLanding: true, _inspectedContact, pad);
				}
				CloseContactDetail();
			}
		} else if (dish != null
			&& dish.InterrogatingContact == null
			&& _inspectedContact.InterrogatingDish == null
			&& _inspectedContact.InterrogationWattageRatio(dish) >= 1f) {
			_trackedInterrogatingContact = _inspectedContact;
			_trackedInterrogatingDish = dish;
			_wasUnpoweredDuringInterrogation = false;
			CommsTerminal.InterrogateTrader(_inspectedContact, dish);
			CloseContactDetail();
		}

		_lastContactsSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_commsBoard);
	}

	/// <summary>Switches the right pane to the inline hail detail view for <paramref name="contact"/>.</summary>
	private void OpenContactDetail(TraderContact contact) {
		_inspectedContact = contact;
		RefreshContactsOrDetail();
	}

	/// <summary>Returns the right pane from contact detail back to the scanned contact list.</summary>
	private void CloseContactDetail() {
		_inspectedContact = null;
		_lastContactsSig = string.Empty;
		RefreshContactsOrDetail();
	}

	/// <summary>Selects satellite dish <paramref name="index"/> via vanilla motherboard command.</summary>
	private void SelectDish(int index) {
		Motherboard.UseComputer((int)ButtonCommands.Special2, _commsBoard.ReferenceId, _commsBoard.ReferenceId, index, sendToAll: true);
		_inspectedContact = null;
		_lastHardwareSig = string.Empty;
		_lastContactsSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_commsBoard);
	}

	/// <summary>Selects landing pad <paramref name="index"/> via vanilla motherboard command.</summary>
	private void SelectPad(int index) {
		Motherboard.UseComputer((int)ButtonCommands.Special1, _commsBoard.ReferenceId, _commsBoard.ReferenceId, index, sendToAll: true);
		_lastHardwareSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_commsBoard);
	}

	/// <summary>Updates the selected landing pad readiness summary below the pad list.</summary>
	private void UpdatePadStatusText(ITraderDestination pad) {
		if (_padStatusLabel == null) return;
		if (!IsPadAlive(pad)) {
			if (_padStatusLabel.text != "No pad selected") _padStatusLabel.text = "No pad selected";
			_padStatusLabel.color = ScreenTheme.TextMuted;
			return;
		}
		string status;
		Color col;
		if (pad.CurrentTradingContact != null) {
			status = "DOCKED";
			col = ScreenTheme.VariantSuccess;
		} else if (pad.Locked) {
			status = "LOCKED";
			col = ScreenTheme.VariantWarning;
		} else {
			status = "CLEAR";
			col = ScreenTheme.TextMuted;
		}
		if (_padStatusLabel.text != status) _padStatusLabel.text = status;
		if (_padStatusLabel.color != col) _padStatusLabel.color = col;
	}

	/// <summary>Updates the structured World Log tab entries and scrolls to the newest entry when changed.</summary>
	private void RefreshLogTab() {
		if (_logListContent == null) return;
		string text = WorldLog.GetLogText() ?? string.Empty;
		if (text == _lastLogText) return;
		_lastLogText = text;

		UiPrimitives.ClearChildren(_logListContent);
		if (string.IsNullOrWhiteSpace(text)) {
			CreateMutedHint(_logListContent, "No log entries");
			return;
		}

		string[] lines = text.Split('\n');
		int rowIdx = 0;
		for (int i = 0; i < lines.Length; i++) {
			string line = lines[i].Trim();
			if (line.Length == 0) continue;

			GameObject row = UiPrimitives.CreateChild(_logListContent, $"LogRow_{rowIdx}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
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
			rowIdx++;
		}

		if (_logScrollRect != null) {
			Canvas.ForceUpdateCanvases();
			_logScrollRect.verticalNormalizedPosition = 0f;
		}
	}

	/// <summary>Returns <c>true</c> if <paramref name="pad"/> is non-null and not being destroyed.</summary>
	private static bool IsPadAlive(ITraderDestination pad) => ThingLifetime.IsAlive(pad);

	/// <summary>Returns <c>true</c> if <paramref name="target"/> is still present in the current dish scan.</summary>
	private static bool ContainsContact(CommsMotherboardUIData uiData, TraderContact target) {
		if (target == null || uiData.ScannedContactsDatas == null) return false;
		for (int i = 0; i < uiData.ScannedContactsDatas.Length; i++) {
			if (uiData.ScannedContactsDatas[i].TraderContact == target) {
				return true;
			}
		}
		return false;
	}
}
