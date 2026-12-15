// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Objects.Rockets;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Full 3-tab 3D WorldSpace <see cref="ScreenStyle.Terminal"/> flight control console for
/// <see cref="RocketMotherboard"/> (<c>MotherboardRockets</c>), replacing vanilla's 2D
/// <c>RocketCanvas</c> modal with diegetic <c>ROCKET</c>, <c>MAP</c>, and <c>LOCATION</c> tabs.
/// </summary>
internal sealed partial class RocketMotherboardAdapter : ConsoleBoardAdapter {
	private readonly RocketMotherboard _rocketBoard;
	private readonly StringBuilder _sigBuilder = new(512);

	private TextMeshProUGUI _titleLabel;
	private TMP_Dropdown _rocketDropdown;
	private ScreenTabBar _tabBar;

	private GameObject _emptyStateRoot;
	private GameObject _tabsHostRoot;
	private GameObject _rocketTabRoot;
	private GameObject _mapTabRoot;

	private string _lastRocketListSig = string.Empty;
	private SpaceMapNode _selectedMapNode;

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
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		var (headerRow, titleLbl) = ScreenBuilder.CreateHeader(content, "ROCKET");
		_titleLabel = titleLbl;

		_rocketDropdown = ScreenInputBuilder.CreateDropdown(
			headerRow.transform,
			Array.Empty<string>(),
			OnRocketDropdownChanged,
			height: 26f,
			fontSize: 11.5f
		);
		LayoutElement ddLe = _rocketDropdown.GetComponent<LayoutElement>();
		ddLe.minWidth = 110f;
		ddLe.preferredWidth = 140f;
		ddLe.flexibleWidth = 0f;

		_tabBar = ScreenTabBar.Create(
			headerRow.transform,
			new[] { "ROCKET", "MAP" },
			onSelected: OnMainTabSelected,
			height: 26f,
			tabWidth: 78f
		);

		_emptyStateRoot = ScreenBuilder.CreatePage(content, "NoRocketsState", spacing: 6f);
		LayoutElement emptyLe = _emptyStateRoot.GetComponent<LayoutElement>();
		emptyLe.flexibleHeight = 1f;
		TextMeshProUGUI emptyLbl = UiPrimitives.CreateLabel(
			_emptyStateRoot.transform, "No rockets connected", 14f, ScreenTheme.TextMuted, FontStyles.Normal);
		emptyLbl.alignment = TextAlignmentOptions.Center;
		emptyLbl.raycastTarget = false;
		LayoutElement elLe = emptyLbl.gameObject.AddComponent<LayoutElement>();
		elLe.flexibleWidth = 1f;
		elLe.flexibleHeight = 1f;

		_tabsHostRoot = ScreenBuilder.CreatePage(content, "RocketTabsHost", spacing: 0f);
		LayoutElement hostLe = _tabsHostRoot.GetComponent<LayoutElement>();
		hostLe.flexibleHeight = 1f;

		BuildRocketTab(_tabsHostRoot.transform);
		BuildMapTab(_tabsHostRoot.transform);
		_tabBar.BindPanels(_rocketTabRoot, _mapTabRoot);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_rocketBoard == null) return;

		string title = GetCustomConsoleTitle() ?? "ROCKET";
		if (_titleLabel != null && _titleLabel.text != title) {
			_titleLabel.text = title;
		}

		ConnectedRocketInfo[] rockets = _rocketBoard.ConnectedRockets;
		bool hasRockets = rockets != null && rockets.Length > 0;
		RefreshRocketSelector(rockets);

		_emptyStateRoot?.SetActive(!hasRockets);
		_tabsHostRoot?.SetActive(hasRockets);
		if (!hasRockets) {
			_abandonConfirmArmed = false;
			return;
		}

		ConnectedRocketInfo selected = _rocketBoard.SelectedRocket();
		if (selected == null || !selected.IsValid) {
			return;
		}

		int activeTab = _tabBar != null ? _tabBar.SelectedIndex : 0;
		if (activeTab == 0) {
			RefreshRocketTab(selected);
		} else {
			RefreshMapTab(selected);
		}
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		_abandonConfirmArmed = false;
		BlurRocketTabInputs();
		if (_rocketDropdown != null && _rocketDropdown.IsExpanded) {
			_rocketDropdown.Hide();
		}
		if (_reEntryDropdown != null && _reEntryDropdown.IsExpanded) {
			_reEntryDropdown.Hide();
		}
	}

	/// <summary>Invalidates the newly selected tab's cache and disarms abandon confirmation.</summary>
	private void OnMainTabSelected(int index) {
		_abandonConfirmArmed = false;
		if (index == 1) {
			_lastMapGraphSig = string.Empty;
			_lastLocationSig = string.Empty;
		} else {
			_lastDevicesSig = string.Empty;
			_lastPinsSig = string.Empty;
		}
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Switches the active connected rocket and clears cached tab state.</summary>
	private void OnRocketDropdownChanged(int index) {
		if (_rocketBoard == null || _rocketBoard.ConnectedRockets == null) return;
		if (index < 0 || index >= _rocketBoard.ConnectedRockets.Length) return;
		_abandonConfirmArmed = false;
		_rocketBoard.RocketSelected(index);
		_selectedMapNode = null;
		_lastDevicesSig = string.Empty;
		_lastMapGraphSig = string.Empty;
		_lastLocationSig = string.Empty;
		ConsoleBoardHost.NotifyDirty(_rocketBoard);
	}

	/// <summary>Synchronises the header rocket selector dropdown with currently linked rockets.</summary>
	private void RefreshRocketSelector(ConnectedRocketInfo[] rockets) {
		if (_rocketDropdown == null) return;
		if (_rocketDropdown.IsExpanded) return;

		int count = rockets != null ? rockets.Length : 0;
		int selIdx = Mathf.Clamp(_rocketBoard.SelectedIndex, 0, Math.Max(0, count - 1));

		_sigBuilder.Clear();
		_sigBuilder.Append(selIdx).Append('|');
		for (int i = 0; i < count; i++) {
			string name = rockets[i]?.Avionics?.GetRocketName() ?? $"Rocket {i + 1}";
			_sigBuilder.Append(name).Append(',');
		}

		string sig = _sigBuilder.ToString();
		if (sig == _lastRocketListSig) return;
		_lastRocketListSig = sig;

		List<TMP_Dropdown.OptionData> opts = new(count);
		for (int i = 0; i < count; i++) {
			string name = rockets[i]?.Avionics?.GetRocketName() ?? $"Rocket {i + 1}";
			opts.Add(new TMP_Dropdown.OptionData(name));
		}
		_rocketDropdown.options = opts;
		_rocketDropdown.SetValueWithoutNotify(selIdx);
		_rocketDropdown.RefreshShownValue();
		_rocketDropdown.interactable = count > 1;
		if (count == 0 && _rocketDropdown.captionText != null) {
			_rocketDropdown.captionText.text = "None";
		}
	}

	/// <summary>Creates a key-value telemetry row and returns its right-aligned value label.</summary>
	private static TextMeshProUGUI CreateTelemetryRow(Transform parent, string label, string initialValue = "-") {
		GameObject row = ScreenBuilder.CreateRow(parent, $"Row_{label}", height: 19f, spacing: 6f);
		TextMeshProUGUI keyLbl = UiPrimitives.CreateLabel(row.transform, label, 11.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		keyLbl.enableWordWrapping = false;
		keyLbl.raycastTarget = false;
		LayoutElement kLe = keyLbl.gameObject.AddComponent<LayoutElement>();
		kLe.minWidth = 86f;
		kLe.preferredWidth = 86f;

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(row.transform, initialValue, 12f, ScreenTheme.TextPrimary, FontStyles.Normal);
		valLbl.alignment = TextAlignmentOptions.MidlineRight;
		valLbl.enableWordWrapping = false;
		valLbl.overflowMode = TextOverflowModes.Ellipsis;
		valLbl.raycastTarget = false;
		LayoutElement vLe = valLbl.gameObject.AddComponent<LayoutElement>();
		vLe.preferredWidth = 0f;
		vLe.flexibleWidth = 1f;
		return valLbl;
	}

	/// <summary>Creates a compact labelled horizontal gauge bar with right-aligned value text.</summary>
	private static (GameObject row, TextMeshProUGUI valueLabel, RectTransform fillRect, Image fillImage) CreateGaugeRow(Transform parent, string label) {
		GameObject row = ScreenBuilder.CreateRow(parent, $"Gauge_{label}", height: 19f, spacing: 5f);
		TextMeshProUGUI keyLbl = UiPrimitives.CreateLabel(row.transform, label, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		keyLbl.enableWordWrapping = false;
		keyLbl.raycastTarget = false;
		UiPrimitives.SetFixedWidth(keyLbl.gameObject.AddComponent<LayoutElement>(), 74f);

		GameObject track = UiPrimitives.CreateChild(row.transform, "Track", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(track.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.SetFixedHeight(track.GetComponent<LayoutElement>(), 7f, flexibleWidth: 1f);

		GameObject fill = UiPrimitives.CreateChild(track.transform, "Fill", typeof(RectTransform), typeof(Image));
		Image fillImg = UiPrimitives.ConfigureSlicedImage(fill.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.TextPrimary, raycastTarget: false);
		RectTransform frt = fill.GetComponent<RectTransform>();
		frt.anchorMin = Vector2.zero;
		frt.anchorMax = new Vector2(0f, 1f);
		frt.offsetMin = Vector2.zero;
		frt.offsetMax = Vector2.zero;

		TextMeshProUGUI valLbl = UiPrimitives.CreateLabel(row.transform, "-", 11f, ScreenTheme.TextPrimary, FontStyles.Normal);
		valLbl.alignment = TextAlignmentOptions.MidlineRight;
		valLbl.enableWordWrapping = false;
		valLbl.overflowMode = TextOverflowModes.Ellipsis;
		valLbl.raycastTarget = false;
		UiPrimitives.SetFixedWidth(valLbl.gameObject.AddComponent<LayoutElement>(), 74f);
		return (row, valLbl, frt, fillImg);
	}

	/// <summary>Creates a pre-populated static horizontal gauge row (used inside rebuilt detail lists).</summary>
	private static void CreateStaticGaugeRow(Transform parent, string label, string valueText, float ratio01, Color fillColor) {
		var (_, valLbl, fillRect, fillImg) = CreateGaugeRow(parent, label);
		valLbl.text = valueText ?? "-";
		fillRect.anchorMax = new Vector2(Mathf.Clamp01(ratio01), 1f);
		fillImg.color = fillColor;
	}

	/// <summary>Maps live rocket state, altitude, and transit progress to a 0..1 flight profile strip position.</summary>
	private static float ComputeFlightProfileProgress(Rocket rocket) {
		if (rocket == null) return 0f;
		return rocket.RocketState switch {
			RocketState.OnLaunchMount => 0f,
			RocketState.Launching => Mathf.Lerp(0.05f, 0.48f, Mathf.Clamp01(rocket.GetAltitude() / 25000f)),
			RocketState.Landing => Mathf.Lerp(0.05f, 0.48f, Mathf.Clamp01(rocket.GetAltitude() / 25000f)),
			RocketState.InSpace => rocket.Progress > 0.001f ? Mathf.Lerp(0.50f, 1.0f, Mathf.Clamp01(rocket.Progress)) : 0.50f,
			_ => 0f
		};
	}
}
