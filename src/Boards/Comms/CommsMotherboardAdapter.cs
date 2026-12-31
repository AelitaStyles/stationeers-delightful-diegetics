// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Full 3D WorldSpace <see cref="ScreenStyle.Terminal"/> screen for <see cref="CommsMotherboard"/>
/// (<c>MotherboardComms</c>). Replaces both vanilla's contacts/log tabs and the 2D
/// <see cref="CommsTerminal"/> hail popup with an inline diegetic detail view.
/// </summary>
internal sealed class CommsMotherboardAdapter : ConsoleBoardAdapter {
	private readonly CommsMotherboard _commsBoard;

	private TextMeshProUGUI _titleLabel;
	private ScreenTabBar _tabBar;
	private GameObject _contactsTabRoot;

	private CommsHardwareSidebarPanel _hardwareSidebar;
	private CommsContactListView _contactListView;
	private CommsContactDetailView _contactDetailView;
	private CommsLogTabPanel _logTabPanel;

	private TraderContact _inspectedContact;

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
		_logTabPanel = new CommsLogTabPanel(content);
		_tabBar.BindPanels(_contactsTabRoot, _logTabPanel.Root);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_commsBoard == null) {
			return;
		}

		string title = GetCustomConsoleTitle() ?? "COMMS";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		if (_tabBar != null && _tabBar.SelectedIndex == 1) {
			_logTabPanel?.Refresh();
			return;
		}

		_hardwareSidebar?.Refresh(_commsBoard);
		RefreshContactsOrDetail();
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_inspectedContact = null;
		_hardwareSidebar?.ResetTracking();
	}

	private void BuildContactsTab(RectTransform parent) {
		_contactsTabRoot = ScreenBuilder.CreatePage(parent, "ContactsTab", spacing: 6f);
		_contactsTabRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		var (leftPanel, rightPanel) = ScreenLayoutBuilder.CreateSplitPane(
			_contactsTabRoot.transform,
			leftWeight: 0.33f,
			leftMinWidth: 185f,
			leftPreferredWidth: 205f,
			rightMinWidth: 310f,
			rightPreferredWidth: 435f,
			paneSpacing: 4f
		);

		_hardwareSidebar = new CommsHardwareSidebarPanel(leftPanel, SelectDish, SelectPad, NudgeDish);
		_contactListView = new CommsContactListView(rightPanel, OpenContactDetail);
		_contactDetailView = new CommsContactDetailView(rightPanel, CloseContactDetail, OnDetailActionClicked);
	}

	private void OnTabSelected(int index) {
		if (index == 1) {
			_logTabPanel?.Refresh();
		} else {
			_contactListView?.Invalidate();
			RefreshLive();
		}
	}

	private void RefreshContactsOrDetail() {
		SatelliteDish dish = _commsBoard.SelectedDish;
		CommsMotherboardUIData uiData = new(dish, _commsBoard.SelectedLandingPad);

		if (_inspectedContact != null) {
			if (!CommsContactActions.ContainsContact(uiData, _inspectedContact)) {
				CloseContactDetail();
			} else {
				_contactListView?.SetActive(false);
				_contactDetailView?.SetActive(true);
				_contactDetailView?.Refresh(_commsBoard, _inspectedContact, dish);
				return;
			}
		}

		_contactDetailView?.SetActive(false);
		_contactListView?.SetActive(true);
		_contactListView?.Refresh(uiData.ScannedContactsDatas);
	}

	private void OnDetailActionClicked() {
		if (_inspectedContact == null || _commsBoard == null) {
			return;
		}

		if (_inspectedContact.Contacted) {
			if (CommsContactActions.TryLandContact(_commsBoard.SelectedLandingPad, _inspectedContact)) {
				CloseContactDetail();
			}
		} else if (CommsContactActions.TryInterrogateContact(_commsBoard.SelectedDish, _inspectedContact)) {
			_hardwareSidebar?.TrackInterrogation(_inspectedContact, _commsBoard.SelectedDish);
			CloseContactDetail();
		}

		_contactListView?.Invalidate();
		ConsoleBoardHost.NotifyDirty(_commsBoard);
	}

	private void OpenContactDetail(TraderContact contact) {
		_inspectedContact = contact;
		RefreshContactsOrDetail();
	}

	private void CloseContactDetail() {
		_inspectedContact = null;
		_contactListView?.Invalidate();
		RefreshContactsOrDetail();
	}

	private void SelectDish(int index) {
		Motherboard.UseComputer((int)ButtonCommands.Special2, _commsBoard.ReferenceId, _commsBoard.ReferenceId, index, sendToAll: true);
		_inspectedContact = null;
		_hardwareSidebar?.Invalidate();
		_contactListView?.Invalidate();
		ConsoleBoardHost.NotifyDirty(_commsBoard);
	}

	private void SelectPad(int index) {
		Motherboard.UseComputer((int)ButtonCommands.Special1, _commsBoard.ReferenceId, _commsBoard.ReferenceId, index, sendToAll: true);
		_hardwareSidebar?.Invalidate();
		ConsoleBoardHost.NotifyDirty(_commsBoard);
	}

	private void NudgeDish(bool isVertical, int deltaDegrees) {
		if (_commsBoard == null) {
			return;
		}
		if (CommsContactActions.TryNudgeDish(_commsBoard.SelectedDish, isVertical, deltaDegrees)) {
			ConsoleBoardHost.NotifyDirty(_commsBoard);
		}
	}
}
