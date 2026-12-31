// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Compat;
using System;
using System.Collections.Generic;
using Assets.Scripts.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.StationpediaUI;

/// <summary>
/// Stationpedia-specific UI widget helpers (page grids, rich-link blocks, link chips, and bundled images)
/// built on top of <see cref="Stationeers.UiKit"/>.
/// </summary>
internal static class StationpediaUiWidgets {
	/// <summary>
	/// Renders a 2-column grid of clickable <see cref="StationpediaPage"/> cards with icons.
	/// </summary>
	public static void RenderPageGrid(Transform parent, IReadOnlyList<StationpediaPage> pages, Action<string> onOpenPage, int columns = 2) {
		ScreenListBuilder.CreateMultiColumnGrid(
			parent,
			pages,
			columns: columns,
			"PageGridRow",
			rowHeight: 30f,
			spacing: 5f,
			(row, page) => {
				if (page == null) {
					ScreenListBuilder.CreateGridSpacer(row);
					return;
				}
				string key = page.Key;
				ScreenListBuilder.CreateGridCard(
					row,
					StationpediaDataAdapter.GetCleanTitle(page),
					StationpediaDataAdapter.ResolvePageIcon(page),
					() => onOpenPage(key)
				);
			}
		);
	}

	/// <summary>
	/// Parses Stationpedia link macros out of <paramref name="raw"/> and adds the cleaned text block
	/// with comfortable line/paragraph spacing and direct inline TMP link clicking.
	/// </summary>
	public static void AddRichBlock(
		Transform parent,
		string raw,
		List<(string key, string label)> linksOut,
		Action<string> onOpenPage = null
	) {
		string cleaned = StationpediaDataAdapter.CleanTextAndExtractLinks(raw, linksOut);
		ScreenLayoutBuilder.AddRichBlock(parent, cleaned, onOpenPage);
	}

	/// <summary>
	/// Renders up to 12 extracted page links as a 2-column grid of navigation chips.
	/// </summary>
	public static void AddLinkChips(Transform parent, List<(string key, string label)> links, Action<string> onOpenPage, int columns = 2) {
		ScreenLayoutBuilder.AddLinkChips(parent, links, onOpenPage, columns: columns);
	}

	/// <summary>
	/// Loads and displays a bundled Stationpedia Ascended image scaled to fit the tablet width.
	/// </summary>
	public static void AddEmbeddedImage(Transform parent, string fileName) {
		Sprite sprite = StationpediaAscendedCompat.LoadImageSprite(fileName);
		if (sprite == null) return;

		GameObject imgGo = UiPrimitives.CreateChild(parent, "EmbeddedImage", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image img = imgGo.GetComponent<Image>();
		img.sprite = sprite;
		img.preserveAspect = true;
		img.raycastTarget = false;

		float aspect = sprite.rect.height > 0f ? sprite.rect.width / sprite.rect.height : 1.5f;
		float targetH = Mathf.Clamp(340f / Mathf.Max(aspect, 0.5f), 80f, 190f);
		UiPrimitives.SetFixedHeight(imgGo.GetComponent<LayoutElement>(), targetH, flexibleWidth: 1f);
	}
}
