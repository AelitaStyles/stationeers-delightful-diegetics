// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Motherboards;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live and config adapter for vanilla <see cref="HashDisplay"/> circuitboards
/// (Prefab and Gas/Liquid hash modes).
/// </summary>
internal sealed class HashDisplayAdapter : ConsoleBoardAdapter {
	private readonly HashDisplay _hash;

	private GameObject _headerRow;
	private TextMeshProUGUI _headerTitle;
	private RectTransform _iconRect;
	private Image _iconImage;
	private TextMeshProUGUI _emptySignalLabel;
	private TextMeshProUGUI _itemNameLabel;
	private TextMeshProUGUI _wideNameLabel;
	private GameObject _tallTitleWell;
	private TextMeshProUGUI _tallNameLabel;

	/// <summary>Creates a UIKit adapter for the given <see cref="HashDisplay"/> board.</summary>
	public HashDisplayAdapter(HashDisplay board) : base(board) {
		_hash = board;
	}

	/// <inheritdoc />
	public override void BuildLiveScreen(RectTransform content) {
		(_headerTitle, _) = ScreenLayoutBuilder.CreateBadgedHeader(
			content, string.Empty, string.Empty, height: 26f, titleSize: 15f, badgeSize: 12f);
		_headerRow = _headerTitle.transform.parent.gameObject;
		_headerRow.SetActive(false);

		GameObject thumbnailWell = ScreenLayoutBuilder.CreateWell(content, "ThumbnailWell");

		GameObject iconGo = UiPrimitives.CreateChild(thumbnailWell.transform, "HashIcon", typeof(RectTransform), typeof(Image));
		_iconRect = iconGo.GetComponent<RectTransform>();
		UiPrimitives.StretchFull(_iconRect, new Vector2(22f, 22f), new Vector2(-22f, -22f));
		_iconImage = iconGo.GetComponent<Image>();
		_iconImage.preserveAspect = true;
		_iconImage.raycastTarget = false;
		_iconImage.enabled = false;

		_wideNameLabel = UiPrimitives.CreateLabel(thumbnailWell.transform, string.Empty, 32f, ScreenTheme.TextPrimary, FontStyles.Bold);
		RectTransform wideRt = _wideNameLabel.rectTransform;
		wideRt.anchorMin = new Vector2(0.42f, 0f);
		wideRt.anchorMax = new Vector2(1f, 1f);
		wideRt.offsetMin = new Vector2(12f, 16f);
		wideRt.offsetMax = new Vector2(-24f, -16f);
		_wideNameLabel.alignment = TextAlignmentOptions.MidlineLeft;
		_wideNameLabel.enableWordWrapping = true;
		_wideNameLabel.enableAutoSizing = true;
		_wideNameLabel.fontSizeMin = 18f;
		_wideNameLabel.fontSizeMax = 38f;
		_wideNameLabel.raycastTarget = false;
		_wideNameLabel.gameObject.SetActive(false);

		_emptySignalLabel = UiPrimitives.CreateCenteredLabel(
			thumbnailWell.transform, "NO SIGNAL", 20f, ScreenTheme.TextMuted, paddingX: 12f, paddingY: 8f, style: FontStyles.Bold);

		// Dedicated lower title panel on tall (1x2) consoles so the icon stays framed above a bold multi-line label.
		_tallTitleWell = ScreenLayoutBuilder.CreateWell(content, "HashTallTitleWell");
		UiPrimitives.SetFixedHeight(_tallTitleWell.GetComponent<LayoutElement>(), 184f, flexibleWidth: 1f);
		_tallNameLabel = UiPrimitives.CreateCenteredLabel(
			_tallTitleWell.transform, string.Empty, 34f, ScreenTheme.TextPrimary, paddingX: 18f, paddingY: 16f, style: FontStyles.Bold);
		_tallNameLabel.enableWordWrapping = true;
		_tallNameLabel.enableAutoSizing = true;
		_tallNameLabel.fontSizeMin = 18f;
		_tallNameLabel.fontSizeMax = 36f;
		_tallNameLabel.raycastTarget = false;
		_tallTitleWell.SetActive(false);

		_itemNameLabel = ScreenLayoutBuilder.CreateFooterLabel(
			content, string.Empty, fontSize: 18f, height: 26f, color: ScreenTheme.TextPrimary, style: FontStyles.Bold);
		_itemNameLabel.gameObject.SetActive(false);
	}

	/// <inheritdoc />
	protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) {
		if (_iconRect == null) {
			return;
		}
		bool isWide = layout == ScreenAspectLayout.Wide;
		bool isTall = layout == ScreenAspectLayout.Tall;
		_tallTitleWell?.SetActive(isTall);

		if (isWide) {
			_iconRect.anchorMin = new Vector2(0f, 0f);
			_iconRect.anchorMax = new Vector2(0.42f, 1f);
			_iconRect.offsetMin = new Vector2(22f, 22f);
			_iconRect.offsetMax = new Vector2(-8f, -22f);
		} else {
			float pad = isTall ? 32f : 22f;
			UiPrimitives.StretchFull(_iconRect, new Vector2(pad, pad), new Vector2(-pad, -pad));
		}
	}

	/// <inheritdoc />
	public override void RefreshLive() {
		if (_hash == null) {
			return;
		}

		UpdateHeader();

		Sprite sprite = _hash.DisplayImage != null && _hash.DisplayImage.enabled
			? _hash.DisplayImage.sprite
			: null;
		string label = _hash.DisplayTitle != null ? _hash.DisplayTitle.text : string.Empty;

		bool hasVisual = sprite != null;
		_iconImage.sprite = sprite;
		_iconImage.enabled = hasVisual;
		_emptySignalLabel.gameObject.SetActive(!hasVisual);

		bool isWide = CurrentLayout == ScreenAspectLayout.Wide;
		bool isTall = CurrentLayout == ScreenAspectLayout.Tall;
		if (hasVisual) {
			ApplyVisualSignal(label, isWide, isTall);
		} else if (_hash.Flag != 0) {
			ApplyUnknownSignal(isTall);
		} else {
			ApplyEmptySignal(isTall);
		}
	}

	private void UpdateHeader() {
		string customTitle = GetCustomConsoleTitle();
		bool hasHeader = !string.IsNullOrEmpty(customTitle);
		_headerRow.SetActive(hasHeader);
		if (hasHeader) {
			_headerTitle.text = customTitle;
		}
	}

	private void ApplyVisualSignal(string label, bool isWide, bool isTall) {
		string display = string.IsNullOrEmpty(label) ? $"Hash {_hash.Flag}" : label;
		_itemNameLabel.gameObject.SetActive(!isWide && !isTall);
		_wideNameLabel.gameObject.SetActive(isWide);
		SetTallLabel(isTall, display, ScreenTheme.TextPrimary);
		_itemNameLabel.text = display;
		_itemNameLabel.color = ScreenTheme.TextPrimary;
		_wideNameLabel.text = display;
		_wideNameLabel.color = ScreenTheme.TextPrimary;
	}

	private void ApplyUnknownSignal(bool isTall) {
		string unknown = $"Unknown ({_hash.Flag})";
		_itemNameLabel.gameObject.SetActive(!isTall);
		_wideNameLabel.gameObject.SetActive(false);
		SetTallLabel(isTall, unknown, ScreenTheme.TextMuted);
		_itemNameLabel.text = unknown;
		_itemNameLabel.color = ScreenTheme.TextMuted;
	}

	private void ApplyEmptySignal(bool isTall) {
		_itemNameLabel.gameObject.SetActive(false);
		_wideNameLabel.gameObject.SetActive(false);
		SetTallLabel(isTall, "-", ScreenTheme.TextMuted);
	}

	private void SetTallLabel(bool isTall, string text, Color color) {
		if (!isTall) {
			return;
		}
		_tallTitleWell.SetActive(true);
		_tallNameLabel.text = text;
		_tallNameLabel.color = color;
	}
}
