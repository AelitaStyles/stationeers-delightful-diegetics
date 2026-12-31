// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Cartridges;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;
using DelightfulDiegetics.StationpediaUI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live adapter for <c>CircuitboardStationpedia</c>.
/// Displays an idle screen featuring the Stationeers helmet logo and pulse rings until touched,
/// then opens the interactive Stationpedia browser with an auto-return timer.
/// </summary>
internal sealed class StationpediaBoardAdapter : ConsoleBoardAdapter {
	private const float IdleReturnSeconds = 60f;

	private ScreenKioskIdleView _idleView;
	private GameObject _activeView;
	private TabletStationpediaUi _browser;
	private RectTransform _timeoutFill;

	private bool _isActive;
	private float _lastInteractionTime;

	/// <summary>Creates a UIKit adapter for a <c>CircuitboardStationpedia</c> instance.</summary>
	public StationpediaBoardAdapter(Motherboard board) : base(board) { }

	/// <inheritdoc />
	public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	public override bool HasConfigScreen => false;

	/// <inheritdoc />
	public override float RefreshInterval => 0.05f;

	/// <summary>Releases cached logo references on prefab teardown.</summary>
	public static void ResetAssets() => StationpediaBoardAssets.Reset();

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		RectTransform stage = StationpediaBoardAssets.CreateStage(content);

		_idleView = ScreenKioskIdleView.Create(
			stage,
			title: "STATIONPEDIA",
			onTap: OpenBrowser,
			accentColor: ScreenTheme.VariantAccent,
			badgeSprite: StationpediaBoardAssets.FindOfficialLogoSprite()
		);

		(_activeView, _browser, _timeoutFill) = StationpediaBoardAssets.BuildActiveView(
			stage,
			content.GetComponentInParent<ScreenViewportScaler>(),
			focusValidator: IsConsoleActiveAndPowered,
			onInteraction: MarkInteracted,
			onReturnIdle: ReturnToIdle
		);
		ApplyViewState();
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		_idleView?.ApplyLayout(layout);
		_browser?.OnViewportResized(virtualSize);
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (Board == null) {
			return;
		}

		string customTitle = GetCustomConsoleTitle();
		_idleView?.SetTitle(string.IsNullOrEmpty(customTitle) ? "STATIONPEDIA" : customTitle);

		if (!_isActive) {
			_idleView?.AnimatePingRings();
			return;
		}

		// Pause auto-return countdown while the player is actively typing in the search bar.
		if (_browser != null && _browser.IsSearchFocused) {
			_lastInteractionTime = Time.unscaledTime;
		}

		float elapsed = Time.unscaledTime - _lastInteractionTime;
		float remaining = Mathf.Clamp01(1f - (elapsed / IdleReturnSeconds));
		if (_timeoutFill != null) {
			_timeoutFill.anchorMax = new Vector2(remaining, 1f);
		}

		if (elapsed >= IdleReturnSeconds) {
			ReturnToIdle();
		}
	}

	/// <inheritdoc />
	public override void OnDeactivated() {
		if (_isActive) {
			ReturnToIdle();
		} else {
			_browser?.BlurSearch();
		}
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing) {
		if (disposing) {
			OnDeactivated();
		}
	}

	/// <summary>Wakes the console from its idle screensaver into the interactive Stationpedia browser.</summary>
	private void OpenBrowser() {
		_isActive = true;
		_lastInteractionTime = Time.unscaledTime;
		ApplyViewState();
	}

	/// <summary>Blurs search input and returns the console to its idle screensaver.</summary>
	private void ReturnToIdle() {
		_isActive = false;
		_browser?.ResetToHome();
		ApplyViewState();
	}

	/// <summary>Refreshes the idle inactivity timer on any user interaction.</summary>
	private void MarkInteracted() {
		_lastInteractionTime = Time.unscaledTime;
	}

	/// <summary>Returns <c>true</c> while the host console is alive, switched on, and powered.</summary>
	private bool IsConsoleActiveAndPowered() {
		if (!_isActive || Board == null || Board.ParentComputer == null) {
			return false;
		}
		var thing = Board.ParentComputer.AsThing();
		return thing != null && thing.OnOff && thing.Powered;
	}

	/// <summary>Toggles visibility between the idle screensaver and the active browser root.</summary>
	private void ApplyViewState() {
		if (_idleView != null && _idleView.Root != null) {
			_idleView.Root.SetActive(!_isActive);
		}
		if (_activeView != null) {
			_activeView.SetActive(_isActive);
		}
	}
}

/// <summary>
/// Asset cache and view-construction helpers for <see cref="StationpediaBoardAdapter"/>.
/// </summary>
internal static class StationpediaBoardAssets {
	private static Sprite _officialLogoSprite;
	private static bool _officialLogoSearched;

	/// <summary>Releases cached logo references on prefab teardown.</summary>
	public static void Reset() {
		// Never destroy _officialLogoSprite; it is owned by Stationeers' Base scene.
		_officialLogoSprite = null;
		_officialLogoSearched = false;
	}

	/// <summary>Creates the flexible full-screen stage container inside <paramref name="content"/>.</summary>
	public static RectTransform CreateStage(RectTransform content) {
		GameObject stageGo = UiPrimitives.CreateChild(content, "StationpediaStage", typeof(RectTransform), typeof(LayoutElement));
		LayoutElement stageLe = stageGo.GetComponent<LayoutElement>();
		stageLe.flexibleWidth = 1f;
		stageLe.flexibleHeight = 1f;
		return stageGo.GetComponent<RectTransform>();
	}

	/// <summary>Builds the active Stationpedia browser view mounted inside the console stage.</summary>
	public static (GameObject ActiveView, TabletStationpediaUi Browser, RectTransform TimeoutFill) BuildActiveView(
		RectTransform stage,
		ScreenViewportScaler scaler,
		Func<bool> focusValidator,
		Action onInteraction,
		Action onReturnIdle
	) {
		GameObject activeView = UiPrimitives.CreateChild(stage, "ActiveView", typeof(RectTransform), typeof(VerticalLayoutGroup));
		UiPrimitives.StretchFull(activeView.GetComponent<RectTransform>());
		UiPrimitives.ConfigureVerticalLayout(activeView.GetComponent<VerticalLayoutGroup>(), spacing: 6f);

		GameObject browserHost = ScreenLayoutBuilder.CreateFlexColumn(activeView.transform, "BrowserHost", flexibleWidth: 1f, spacing: 6f);
		TabletStationpediaUi browser = new(
			browserHost.GetComponent<RectTransform>(),
			scaler,
			focusValidator: focusValidator,
			onInteraction: onInteraction,
			onReturnIdle: onReturnIdle
		);

		(RectTransform timeoutFill, _) = ScreenKioskIdleView.CreateTimeoutBar(activeView.transform, ScreenTheme.VariantAccent);
		return (activeView, browser, timeoutFill);
	}

	/// <summary>Resolves the vanilla Stationpedia logo sprite for the idle screensaver.</summary>
	public static Sprite FindOfficialLogoSprite() {
		if (_officialLogoSprite != null || _officialLogoSearched) {
			return _officialLogoSprite;
		}
		_officialLogoSearched = true;

		Sprite[] loaded = Resources.FindObjectsOfTypeAll<Sprite>();
		for (int i = 0; i < loaded.Length; i++) {
			Sprite s = loaded[i];
			if (s != null && string.Equals(s.name, "gameicon513", StringComparison.OrdinalIgnoreCase)) {
				_officialLogoSprite = s;
				return _officialLogoSprite;
			}
		}

		return null;
	}
}
