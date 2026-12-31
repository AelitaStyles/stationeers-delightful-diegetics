// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Motherboards;
using Objects.Rockets;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Full 2-tab 3D WorldSpace <see cref="ScreenStyle.Terminal"/> flight control console for
/// <see cref="RocketMotherboard"/> (<c>MotherboardRockets</c>), replacing vanilla's 2D
/// <c>RocketCanvas</c> modal with diegetic <c>ROCKET</c> and unified <c>MAP</c> tabs.
/// </summary>
internal sealed class RocketMotherboardAdapter : ConsoleBoardAdapter {
	private readonly RocketMotherboard _rocketBoard;
	private readonly StringBuilder _sigBuilder = new(256);
	private readonly RocketFlightTabView _flightTab;
	private readonly RocketMapTabView _mapTab;

	private TextMeshProUGUI _titleLabel;
	private TMP_Dropdown _rocketDropdown;
	private ScreenTabBar _tabBar;
	private GameObject _emptyStateRoot;
	private GameObject _tabsHostRoot;
	private string _lastRocketListSig = string.Empty;

	/// <inheritdoc />
	public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	public override int LiveScreenIndex => 0;

	/// <inheritdoc />
	public override float LiveReferenceSize => 520f;

	/// <inheritdoc />
	public override bool HasConfigScreen => false;

	/// <inheritdoc />
	public override float RefreshInterval => 0.20f;

	/// <summary>Creates a UIKit live screen adapter for <paramref name="board"/>.</summary>
	public RocketMotherboardAdapter(RocketMotherboard board) : base(board) {
		_rocketBoard = board;
		RocketMotherboardBackend backend = new(board);
		_flightTab = new RocketFlightTabView(backend);
		_mapTab = new RocketMapTabView(backend);
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		(_titleLabel, _rocketDropdown, _tabBar, _emptyStateRoot, _tabsHostRoot) =
			RocketHeaderBuilder.BuildShell(content, OnRocketDropdownChanged, OnMainTabSelected);

		_flightTab.Build(_tabsHostRoot.transform);
		_mapTab.Build(_tabsHostRoot.transform);
		_tabBar.BindPanels(_flightTab.Root, _mapTab.Root);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_rocketBoard == null) return;

		UpdateTitle();

		ConnectedRocketInfo[] rockets = _rocketBoard.ConnectedRockets;
		bool hasRockets = rockets != null && rockets.Length > 0;
		RefreshRocketSelector(rockets);

		if (_emptyStateRoot != null) {
			_emptyStateRoot.SetActive(!hasRockets);
		}
		if (_tabsHostRoot != null) {
			_tabsHostRoot.SetActive(hasRockets);
		}
		if (!hasRockets) {
			_flightTab.DisarmAbandon();
			return;
		}

		ConnectedRocketInfo selected = _rocketBoard.SelectedRocket();
		if (selected == null || !selected.IsValid) return;

		RefreshActiveTab(selected.Avionics);
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_flightTab.OnDeactivated();
		if (_rocketDropdown != null && _rocketDropdown.IsExpanded) {
			_rocketDropdown.Hide();
		}
	}

	private void UpdateTitle() {
		string title = GetCustomConsoleTitle() ?? "ROCKET";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}
	}

	private void RefreshActiveTab(RocketAvionicsDevice avionics) {
		int activeTab = _tabBar != null ? _tabBar.SelectedIndex : 0;
		if (activeTab == 0) {
			_flightTab.Refresh(avionics);
		} else {
			_mapTab.Refresh(avionics);
		}
	}

	private void OnMainTabSelected(int index) {
		_flightTab.DisarmAbandon();
		if (index == 1) {
			_mapTab.Invalidate();
		} else {
			_flightTab.InvalidateSubTabs();
		}
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void OnRocketDropdownChanged(int index) {
		if (_rocketBoard == null || _rocketBoard.ConnectedRockets == null) return;
		if (index < 0 || index >= _rocketBoard.ConnectedRockets.Length) return;
		_flightTab.DisarmAbandon();
		_rocketBoard.RocketSelected(index);
		_mapTab.ResetSelection();
		_flightTab.InvalidateSubTabs();
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	private void RefreshRocketSelector(ConnectedRocketInfo[] rockets) {
		if (_rocketDropdown == null || _rocketDropdown.IsExpanded) return;

		int count = rockets != null ? rockets.Length : 0;
		int selIdx = Mathf.Clamp(_rocketBoard.SelectedIndex, 0, Math.Max(0, count - 1));
		string sig = RocketHeaderBuilder.BuildRocketListSignature(_sigBuilder, rockets, count, selIdx);
		if (sig == _lastRocketListSig) return;
		_lastRocketListSig = sig;

		RocketHeaderBuilder.ApplyRocketDropdownOptions(_rocketDropdown, rockets, count, selIdx);
	}
}

/// <summary>
/// Header bar, rocket selector dropdown, and empty-state shell builder for <see cref="RocketMotherboardAdapter"/>.
/// </summary>
internal static class RocketHeaderBuilder {
	/// <summary>Builds the shared Rocket header bar, optional rocket selector dropdown, tab bar, and empty state.</summary>
	public static (
		TextMeshProUGUI TitleLabel,
		TMP_Dropdown RocketDropdown,
		ScreenTabBar TabBar,
		GameObject EmptyStateRoot,
		GameObject TabsHostRoot
	) BuildShell(
		RectTransform content,
		Action<int> onRocketSelected,
		Action<int> onTabSelected,
		string emptyStateText = "No rockets connected"
	) {
		var (headerRow, titleLbl) = ScreenBuilder.CreateHeader(content, "ROCKET");

		TMP_Dropdown dropdown = null;
		if (onRocketSelected != null) {
			dropdown = ScreenInputBuilder.CreateDropdown(
				headerRow.transform,
				Array.Empty<string>(),
				onRocketSelected,
				height: 26f,
				fontSize: 11.5f
			);
			LayoutElement ddLe = dropdown.GetComponent<LayoutElement>();
			ddLe.minWidth = 110f;
			ddLe.preferredWidth = 140f;
			ddLe.flexibleWidth = 0f;
		}

		ScreenTabBar tabBar = ScreenTabBar.Create(
			headerRow.transform,
			new[] { "ROCKET", "MAP" },
			onSelected: onTabSelected,
			height: 26f,
			tabWidth: 78f
		);

		GameObject emptyStateRoot = ScreenBuilder.CreatePage(content, "NoRocketsState", spacing: 6f);
		emptyStateRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;
		TextMeshProUGUI emptyLbl = UiPrimitives.CreateLabel(
			emptyStateRoot.transform, emptyStateText, 14f, ScreenTheme.TextMuted, FontStyles.Normal);
		emptyLbl.alignment = TextAlignmentOptions.Center;
		emptyLbl.raycastTarget = false;
		LayoutElement elLe = emptyLbl.gameObject.AddComponent<LayoutElement>();
		elLe.flexibleWidth = 1f;
		elLe.flexibleHeight = 1f;

		GameObject tabsHostRoot = ScreenBuilder.CreatePage(content, "RocketTabsHost", spacing: 0f);
		tabsHostRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;

		return (titleLbl, dropdown, tabBar, emptyStateRoot, tabsHostRoot);
	}

	/// <summary>Builds a change-detection signature covering the connected rocket list and active selection.</summary>
	public static string BuildRocketListSignature(StringBuilder sb, ConnectedRocketInfo[] rockets, int count, int selIdx) {
		sb.Clear();
		sb.Append(selIdx).Append('|');
		for (int i = 0; i < count; i++) {
			sb.Append(GetRocketDisplayName(rockets[i], i)).Append(',');
		}
		return sb.ToString();
	}

	/// <summary>Populates <paramref name="dropdown"/> options from the connected rocket list without firing change callbacks.</summary>
	public static void ApplyRocketDropdownOptions(TMP_Dropdown dropdown, ConnectedRocketInfo[] rockets, int count, int selIdx) {
		List<TMP_Dropdown.OptionData> opts = new(count);
		for (int i = 0; i < count; i++) {
			opts.Add(new TMP_Dropdown.OptionData(GetRocketDisplayName(rockets[i], i)));
		}
		dropdown.options = opts;
		dropdown.SetValueWithoutNotify(selIdx);
		dropdown.RefreshShownValue();
		dropdown.interactable = count > 1;
		if (count == 0 && dropdown.captionText != null) {
			dropdown.captionText.text = "None";
		}
	}

	private static string GetRocketDisplayName(ConnectedRocketInfo info, int index) =>
		info?.Avionics?.GetRocketName() ?? $"Rocket {index + 1}";
}
