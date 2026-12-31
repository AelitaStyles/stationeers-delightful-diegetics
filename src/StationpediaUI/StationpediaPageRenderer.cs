// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.UI;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Compat;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.StationpediaUI;

/// <summary>
/// Renders full <see cref="StationpediaPage"/> detail views (hero header, properties grid,
/// Stationpedia Ascended operational details, recipes, combustion reactions, category links,
/// and expandable device metadata) into a tablet scroll container.
/// </summary>
internal sealed class StationpediaPageRenderer {
	private readonly RectTransform _bodyContent;
	private readonly Dictionary<string, RectTransform> _tocAnchors;
	private readonly Action<string> _onOpenPage;
	private readonly Action<string> _onScrollToAnchor;
	private bool _isWide;
	private bool _isTall;

	private int GridColumns => _isWide ? 3 : 2;

	/// <summary>
	/// Initialises a page renderer targeting <paramref name="bodyContent"/>.
	/// </summary>
	public StationpediaPageRenderer(
		RectTransform bodyContent,
		Dictionary<string, RectTransform> tocAnchors,
		Action<string> onOpenPage,
		Action<string> onScrollToAnchor
	) {
		_bodyContent = bodyContent;
		_tocAnchors = tocAnchors;
		_onOpenPage = onOpenPage;
		_onScrollToAnchor = onScrollToAnchor;
	}

	/// <summary>Updates layout flags for wide (2x1) and tall (1x2) console screens.</summary>
	public void SetViewportMetrics(bool isWide, bool isTall) {
		_isWide = isWide;
		_isTall = isTall;
	}

	/// <summary>
	/// Populates the detail view for <paramref name="page"/> and returns the resolved display title.
	/// </summary>
	public string Render(StationpediaPage page) {
		if (page.PageCustomCategories.Count == 0 && !string.IsNullOrEmpty(page.Text)) {
			page.ParsePage();
		}

		AscendedDeviceInfo ascended = StationpediaAscendedCompat.GetDeviceInfo(page.Key);
		string title = !string.IsNullOrWhiteSpace(ascended?.DisplayName)
			? ascended.DisplayName
			: StationpediaDataAdapter.GetCleanTitle(page);

		StationpediaHeroRenderer.RenderHeroHeader(_bodyContent, page, title, _isWide);
		StationpediaHeroRenderer.RenderDescriptionsAndLinks(_bodyContent, page, ascended, GridColumns, _onOpenPage);
		StationpediaPropertiesRenderer.RenderPropertiesGrid(_bodyContent, page, ascended, _isWide, GridColumns);

		if (PhaseChangeChartWidget.SupportsGas(page.GasType)) {
			PhaseChangeChartWidget.Create(_bodyContent, page.GasType, isWide: _isWide, isTall: _isTall);
		}

		StationpediaOperationalRenderer.RenderOperationalSections(_bodyContent, ascended, _tocAnchors, _onOpenPage, _onScrollToAnchor);
		StationpediaBuildCardsRenderer.RenderManufactureCards(_bodyContent, page, _isWide, _onOpenPage);
		StationpediaBuildCardsRenderer.RenderBuildStates(_bodyContent, page, _isWide, _onOpenPage);

		StationpediaCategorySectionRenderer.RenderCustomCategories(_bodyContent, page, GridColumns, _onOpenPage);
		StationpediaCategorySectionRenderer.RenderFoundIn(_bodyContent, "GASES AND LIQUIDS", page.FoundInGas, null, GridColumns);
		StationpediaCategorySectionRenderer.RenderFoundIn(_bodyContent, "FOUND IN", page.FoundInOre, page.FoundInFermentation, GridColumns);
		StationpediaCombustionRenderer.Render(_bodyContent, page);

		RenderRelatedCategoryGrids(page);
		RenderDeviceMetadataSections(page, ascended);

		return title;
	}

	private void RenderRelatedCategoryGrids(StationpediaPage page) {
		StationpediaCategorySectionRenderer.RenderCategoryGrid(_bodyContent, "CONSTRUCTED FROM", page.ConstructedByKits, GridColumns, _onOpenPage);
		StationpediaCategorySectionRenderer.RenderCategoryGrid(_bodyContent, "CONSTRUCTS", page.ConstructedThings, GridColumns, _onOpenPage);
		StationpediaCategorySectionRenderer.RenderCategoryGrid(_bodyContent, "PRODUCES", page.ProducedThingsInserts, GridColumns, _onOpenPage);
		StationpediaCategorySectionRenderer.RenderCategoryGrid(_bodyContent, "RESOURCES USED", page.ResourcesUsed, GridColumns, _onOpenPage);
		StationpediaCategorySectionRenderer.RenderCategoryGrid(_bodyContent, "USED IN", page.UsedIn, GridColumns, _onOpenPage);
	}

	private void RenderDeviceMetadataSections(StationpediaPage page, AscendedDeviceInfo ascended) {
		StationpediaMetadataSectionRenderer.RenderSlots(_bodyContent, page, ascended);
		StationpediaMetadataSectionRenderer.RenderLogic(_bodyContent, "LOGIC VARIABLES", page.LogicInsert, ascended, AscendedFieldKind.Logic);
		StationpediaMetadataSectionRenderer.RenderLogic(_bodyContent, "LOGIC SLOT VARIABLES", page.LogicSlotInsert, ascended, AscendedFieldKind.Logic);
		StationpediaMetadataSectionRenderer.RenderLogic(_bodyContent, "MODES", page.ModeInsert, ascended, AscendedFieldKind.Mode);
		StationpediaMetadataSectionRenderer.RenderLogic(_bodyContent, "CONNECTIONS", page.ConnectionInsert, ascended, AscendedFieldKind.Connection);
		StationpediaMetadataSectionRenderer.RenderInstructions(_bodyContent, page, ascended);
		StationpediaMetadataSectionRenderer.RenderVersions(_bodyContent, page, ascended);
	}
}

/// <summary>Renders the hero icon/title header and description text blocks.</summary>
internal static class StationpediaHeroRenderer {
	private static readonly Color HeroBacklightColor = UiTheme.WithAlpha(UiTheme.Rgb(165, 175, 190), 0.18f);

	/// <summary>Renders the hero icon stage and bold page title.</summary>
	public static void RenderHeroHeader(RectTransform bodyContent, StationpediaPage page, string title, bool isWide) {
		Sprite icon = StationpediaDataAdapter.ResolvePageIcon(page);
		if (isWide) {
			RenderWideHeroHeader(bodyContent, icon, title);
			return;
		}
		RenderStackedHeroHeader(bodyContent, icon, title);
	}

	/// <summary>Renders the page image, description blocks, and collapsible referenced-pages chips.</summary>
	public static void RenderDescriptionsAndLinks(
		RectTransform bodyContent,
		StationpediaPage page,
		AscendedDeviceInfo ascended,
		int gridColumns,
		Action<string> onOpenPage
	) {
		if (!string.IsNullOrWhiteSpace(ascended?.PageImage)) {
			StationpediaUiWidgets.AddEmbeddedImage(bodyContent, ascended.PageImage);
		}

		List<(string key, string label)> extractedLinks = new();
		if (!string.IsNullOrWhiteSpace(ascended?.PageDescriptionPrepend)) {
			StationpediaUiWidgets.AddRichBlock(bodyContent, ascended.PageDescriptionPrepend, extractedLinks, onOpenPage);
		}

		string mainDesc = ResolveMainDescription(page, ascended);
		if (!string.IsNullOrWhiteSpace(mainDesc)) {
			StationpediaUiWidgets.AddRichBlock(bodyContent, mainDesc, extractedLinks, onOpenPage);
		}

		if (!string.IsNullOrWhiteSpace(ascended?.PageDescriptionAppend)) {
			StationpediaUiWidgets.AddRichBlock(bodyContent, ascended.PageDescriptionAppend, extractedLinks, onOpenPage);
		}

		if (extractedLinks.Count > 0) {
			Transform linkBody = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "REFERENCED PAGES", defaultExpanded: false);
			StationpediaUiWidgets.AddLinkChips(linkBody, extractedLinks, onOpenPage, columns: gridColumns);
		}
	}

	private static string ResolveMainDescription(StationpediaPage page, AscendedDeviceInfo ascended) {
		if (!string.IsNullOrWhiteSpace(ascended?.PageDescription)) return ascended.PageDescription;
		if (!string.IsNullOrWhiteSpace(page.Parsed)) return page.Parsed;
		return page.Description;
	}

	private static void RenderWideHeroHeader(RectTransform bodyContent, Sprite icon, string title) {
		float rowHeight = icon != null ? 54f : 30f;
		GameObject heroRow = ScreenBuilder.CreateRow(bodyContent, "WideHeroRow", height: rowHeight, spacing: 12f);
		if (icon != null) {
			CreateHeroIconStage(heroRow.transform, icon, stageWidth: 56f, stageHeight: 54f, iconSize: 46f);
		}
		TextMeshProUGUI wideTitle = UiPrimitives.CreateLabel(heroRow.transform, title, 20f, ScreenTheme.TextPrimary, FontStyles.Bold);
		wideTitle.alignment = TextAlignmentOptions.MidlineLeft;
		wideTitle.enableWordWrapping = true;
		wideTitle.raycastTarget = false;
		LayoutElement wideLe = wideTitle.gameObject.AddComponent<LayoutElement>();
		wideLe.flexibleWidth = 1f;
		wideLe.preferredHeight = rowHeight;
	}

	private static void RenderStackedHeroHeader(RectTransform bodyContent, Sprite icon, string title) {
		if (icon != null) {
			GameObject iconRow = ScreenBuilder.CreateRow(bodyContent, "HeroIconRow", height: 66f, spacing: 0f);
			HorizontalLayoutGroup hlg = iconRow.GetComponent<HorizontalLayoutGroup>();
			hlg.childAlignment = TextAnchor.MiddleCenter;
			hlg.childControlWidth = false;
			hlg.childForceExpandWidth = false;
			CreateHeroIconStage(iconRow.transform, icon, stageWidth: 78f, stageHeight: 66f, iconSize: 54f);
		}

		TextMeshProUGUI titleTxt = UiPrimitives.CreateLabel(bodyContent, title, 17f, ScreenTheme.TextPrimary, FontStyles.Bold);
		titleTxt.alignment = TextAlignmentOptions.Center;
		titleTxt.enableWordWrapping = true;
		titleTxt.raycastTarget = false;
		titleTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
		ScreenBuilder.CreateSpacer(bodyContent, 4f);
	}

	private static void CreateHeroIconStage(Transform parent, Sprite icon, float stageWidth, float stageHeight, float iconSize) {
		GameObject stageGo = UiPrimitives.CreateChild(parent, "HeroIconStage", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(stageGo.GetComponent<LayoutElement>(), stageWidth, stageHeight);

		GameObject glowGo = UiPrimitives.CreateChild(stageGo.transform, "HeroBacklight", typeof(RectTransform), typeof(Image));
		CenterRect(glowGo.GetComponent<RectTransform>(), stageWidth, stageWidth);
		Image glowImg = glowGo.GetComponent<Image>();
		glowImg.sprite = ScreenAssets.RadialGlow;
		glowImg.color = HeroBacklightColor;
		glowImg.raycastTarget = false;

		GameObject iconGo = UiPrimitives.CreateChild(stageGo.transform, "HeroIcon", typeof(RectTransform), typeof(Image));
		CenterRect(iconGo.GetComponent<RectTransform>(), iconSize, iconSize);
		Image img = iconGo.GetComponent<Image>();
		img.sprite = icon;
		img.preserveAspect = true;
		img.raycastTarget = false;
	}

	private static void CenterRect(RectTransform rt, float w, float h) {
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.sizeDelta = new Vector2(w, h);
	}
}

/// <summary>Renders the multi-column physical and electrical properties grid.</summary>
internal static class StationpediaPropertiesRenderer {
	/// <summary>Collects non-empty physical and electrical properties into a multi-column summary grid.</summary>
	public static void RenderPropertiesGrid(
		RectTransform bodyContent,
		StationpediaPage page,
		AscendedDeviceInfo ascended,
		bool isWide,
		int gridColumns
	) {
		List<(string label, string value, string propKey)> items = CollectPageProperties(page);
		if (items.Count == 0) return;

		GameObject propGroup = UiPrimitives.CreateChild(
			bodyContent, "PropertiesGroup", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			propGroup.GetComponent<VerticalLayoutGroup>(), spacing: 2f, padding: new RectOffset(0, 0, 2, 4));

		int maxInlineChars = isWide ? 32 : 28;
		ScreenListBuilder.CreateMultiColumnGrid(
			propGroup.transform,
			items,
			columns: gridColumns,
			"PropRow",
			rowHeight: 20f,
			spacing: 6f,
			(row, item) => AddPropertyCell(bodyContent, row, item.label, item.value, ascended, item.propKey),
			isWide: item => (item.label.Length + item.value.Length + 2) > maxInlineChars
		);
	}

	private static List<(string label, string value, string propKey)> CollectPageProperties(StationpediaPage page) {
		List<(string label, string value, string propKey)> items = new();
		void Add(string label, string value, string propKey) {
			if (!string.IsNullOrWhiteSpace(value)) {
				items.Add((label, value.Trim(), propKey));
			}
		}

		Add("Prefab Hash", page.PrefabHashString, "PrefabHash");
		Add("Paintable", page.PaintableText, "Paintable");
		Add("Prefab Name", page.PrefabName, "PrefabName");
		Add("Stack Size", page.StackSizeText, "StackSize");
		Add("Flashpoint", page.FlashpointText, "Flashpoint");
		Add("Autoignition", page.AutoIgnitionText, "AutoIgnition");
		Add("Specific Heat", page.SpecificHeatText, "SpecificHeat");
		Add("Latent Heat", page.LatentHeatText, "LatentHeat");
		Add("Moles / L", page.MolesPerLitreText, "MolesPerLitre");
		Add("In-World Mol/L", page.MolesPerLitreInWorldText, "MolesPerLitreInWorld");
		Add("Freezing Temp", page.FreezeTemperatureText, "FreezeTemperature");
		Add("Min Cond. Pres.", page.MinLiquidPressure, "MinLiquidPressure");
		Add("Boiling Temp", page.BoilingTemperatureText, "BoilingTemperature");
		Add("Max Liquid Temp", page.MaxLiquidTemperatureText, "MaxLiquidTemperature");
		Add("Base Power", page.BasePowerDraw, "BasePowerDraw");
		Add("Power Storage", page.PowerStorage, "PowerStorage");
		Add("Power Gen.", page.PowerGeneration, "PowerGeneration");
		Add("Max Pressure", page.MaxPressure, "MaxPressure");
		Add("Volume", page.Volume, "Volume");
		Add("Pressure Break", page.PressureBreakText, "PressureBreak");
		Add("Cable Break", page.CableBreakText, "CableBreak");
		Add("Nutrition", page.Nutrition, "Nutrition");
		Add("Growth Time", page.GrowthTime, "GrowthTime");
		if (page.HasMemory) {
			Add("Memory Size", page.MemorySize, "MemorySize");
		}
		Add("Rocket Mass", page.RocketMass, "RocketMass");
		return items;
	}

	private static void AddPropertyCell(
		RectTransform bodyContent,
		Transform rowParent,
		string label,
		string value,
		AscendedDeviceInfo ascended,
		string propKey
	) {
		string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Property, propKey);
		string formatted = $"<color=#9498A0>{label}:</color> <color=#F2F4F7>{value}</color>";

		if (string.IsNullOrWhiteSpace(detail)) {
			TextMeshProUGUI txt = UiPrimitives.CreateLabel(rowParent, formatted, 12f, ScreenTheme.TextPrimary);
			txt.enableWordWrapping = false;
			txt.overflowMode = TextOverflowModes.Ellipsis;
			txt.raycastTarget = false;
			LayoutElement le = txt.gameObject.AddComponent<LayoutElement>();
			le.minWidth = 0f;
			le.preferredWidth = 0f;
			le.flexibleWidth = 1f;
			le.preferredHeight = 20f;
			return;
		}

		GameObject drawer = null;
		bool open = false;
		Button btn = ScreenListBuilder.CreateItem(rowParent, $"{label}: {value}", () => {
			open = !open;
			if (drawer == null) {
				drawer = ScreenDisplayBuilder.CreateInlineDrawer(rowParent.parent, detail);
				drawer.transform.SetSiblingIndex(rowParent.GetSiblingIndex() + 1);
			}
			drawer.SetActive(open);
			LayoutRebuilder.ForceRebuildLayoutImmediate(bodyContent);
		}, height: 20f);
		TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) {
			lbl.fontSize = 12f;
			lbl.text = formatted;
		}
		LayoutElement btnLayout = btn.GetComponent<LayoutElement>();
		if (btnLayout != null) {
			btnLayout.minWidth = 0f;
			btnLayout.preferredWidth = 0f;
			btnLayout.flexibleWidth = 1f;
		}
	}
}

/// <summary>Shared card container and linked-text builders for Stationpedia recipe/state cards.</summary>
internal static class StationpediaCardPrimitives {
	/// <summary>Creates a horizontal pair row container for 2-column wide layouts.</summary>
	public static Transform ResolveCardParent(
		Transform body,
		bool pairColumns,
		string pairPrefix,
		int index,
		ref Transform currentPair
	) {
		if (!pairColumns) return body;
		if ((index % 2) == 0) {
			GameObject pairGo = UiPrimitives.CreateChild(body, $"{pairPrefix}_{index}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
			UiPrimitives.ConfigureHorizontalLayout(pairGo.GetComponent<HorizontalLayoutGroup>(), spacing: 8f);
			pairGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
			currentPair = pairGo.transform;
		}
		return currentPair;
	}

	/// <summary>Creates a padded horizontal card shell.</summary>
	public static GameObject CreateCardShell(
		Transform parent,
		string name,
		Sprite bgSprite,
		Color bgColor,
		bool raycast,
		float spacing,
		int pad,
		int padV
	) {
		GameObject card = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		card.GetComponent<LayoutElement>().flexibleWidth = 1f;
		UiPrimitives.ConfigureSlicedImage(card.GetComponent<Image>(), bgSprite, bgColor, raycastTarget: raycast);
		HorizontalLayoutGroup hlg = card.GetComponent<HorizontalLayoutGroup>();
		hlg.spacing = spacing;
		hlg.padding = new RectOffset(pad, pad, padV, padV);
		hlg.childAlignment = TextAnchor.UpperLeft;
		hlg.childControlWidth = true;
		hlg.childControlHeight = true;
		hlg.childForceExpandWidth = false;
		hlg.childForceExpandHeight = false;
		return card;
	}

	/// <summary>Wires a dark clickable card button navigating to <paramref name="link"/>.</summary>
	public static void AttachDarkCardLink(GameObject card, string link, Action<string> onOpenPage) {
		Button cardBtn = card.AddComponent<Button>();
		ColorBlock darkCardColors = UiTheme.CreateColorBlock(
			normal: ScreenTheme.LcdBlack,
			highlighted: UiTheme.Rgb(28, 31, 37),
			pressed: UiTheme.Rgb(44, 48, 56),
			disabled: ScreenTheme.LcdBlack
		);
		UiPrimitives.ConfigureButton(cardBtn, card.GetComponent<Image>(), darkCardColors, () => onOpenPage(link));
		ScreenAudio.Attach(card);
	}

	/// <summary>Adds a fixed-size aspect-preserving icon to a card.</summary>
	public static void AddCardIcon(Transform parent, string name, Sprite sprite, float size) {
		if (sprite == null) return;
		GameObject iconGo = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		Image img = iconGo.GetComponent<Image>();
		img.sprite = sprite;
		img.preserveAspect = true;
		img.raycastTarget = false;
		UiPrimitives.SetFixedSize(iconGo.GetComponent<LayoutElement>(), size, size);
	}

	/// <summary>Creates a flexible vertical text column inside a card.</summary>
	public static Transform CreateTextColumn(Transform parent, string name, float spacing) {
		GameObject textCol = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(textCol.GetComponent<VerticalLayoutGroup>(), spacing: spacing);
		textCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
		return textCol.transform;
	}

	/// <summary>Adds wrapped muted text and attaches a TMP link handler when links are present.</summary>
	public static void AddLinkedMutedText(
		Transform parent,
		string raw,
		float lineSpacing,
		float paragraphSpacing,
		Action<string> onOpenPage,
		Action nonLinkClick
	) {
		string trimmed = raw.Trim();
		TextMeshProUGUI txt = ScreenDisplayBuilder.CreateWrappedText(parent, trimmed, ScreenTheme.TextMuted, fontSize: 12f);
		txt.lineSpacing = lineSpacing;
		if (paragraphSpacing > 0f) {
			txt.paragraphSpacing = paragraphSpacing;
		}
		if (trimmed.IndexOf("<link=", StringComparison.OrdinalIgnoreCase) >= 0) {
			ScreenDisplayBuilder.AttachLinkHandler(txt, onOpenPage, nonLinkClick);
		}
	}
}

/// <summary>Renders How-To-Manufacture recipe cards and Construction Build State cards.</summary>
internal static class StationpediaBuildCardsRenderer {
	/// <summary>Renders the collapsible crafting and printer recipe cards for <paramref name="page"/>.</summary>
	public static void RenderManufactureCards(
		RectTransform bodyContent,
		StationpediaPage page,
		bool isWide,
		Action<string> onOpenPage
	) {
		List<StationBuildCostInsert> valid = FilterNonNull(page.HowToBuild);
		if (valid.Count == 0) return;

		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "HOW TO MANUFACTURE", defaultExpanded: true);
		bool pairColumns = isWide && valid.Count >= 2;
		Transform currentPair = null;

		for (int i = 0; i < valid.Count; i++) {
			Transform cardParent = StationpediaCardPrimitives.ResolveCardParent(body, pairColumns, "RecipePair", i, ref currentPair);
			BuildManufactureCard(cardParent, valid[i], i, onOpenPage);
		}

		if (pairColumns && (valid.Count % 2) == 1 && currentPair != null) {
			ScreenListBuilder.CreateGridSpacer(currentPair);
		}
	}

	/// <summary>Renders the collapsible list of construction build states for <paramref name="page"/>.</summary>
	public static void RenderBuildStates(
		RectTransform bodyContent,
		StationpediaPage page,
		bool isWide,
		Action<string> onOpenPage
	) {
		List<StationBuildCostInsert> valid = FilterNonNull(page.BuildStates);
		if (valid.Count == 0) return;

		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "BUILD STATES", defaultExpanded: true);
		bool pairColumns = isWide && valid.Count >= 2;
		Transform currentPair = null;

		for (int i = 0; i < valid.Count; i++) {
			Transform cardParent = StationpediaCardPrimitives.ResolveCardParent(body, pairColumns, "StatePair", i, ref currentPair);
			BuildStateCard(cardParent, valid[i], i, onOpenPage);
		}

		if (pairColumns && (valid.Count % 2) == 1 && currentPair != null) {
			ScreenListBuilder.CreateGridSpacer(currentPair);
		}
	}

	private static List<StationBuildCostInsert> FilterNonNull(List<StationBuildCostInsert> source) {
		List<StationBuildCostInsert> valid = new();
		if (source == null) return valid;
		for (int i = 0; i < source.Count; i++) {
			if (source[i] != null) valid.Add(source[i]);
		}
		return valid;
	}

	private static void BuildManufactureCard(Transform cardParent, StationBuildCostInsert b, int index, Action<string> onOpenPage) {
		bool hasLink = !string.IsNullOrWhiteSpace(b.PageLink);
		GameObject card = StationpediaCardPrimitives.CreateCardShell(
			cardParent, $"RecipeCard_{index}", ScreenAssets.FlatFill, hasLink ? Color.white : ScreenTheme.LcdBlack, hasLink, spacing: 12f, pad: 12, padV: 10);

		if (hasLink) {
			StationpediaCardPrimitives.AttachDarkCardLink(card, b.PageLink, onOpenPage);
		}

		StationpediaCardPrimitives.AddCardIcon(card.transform, "PrinterIcon", b.PrinterImage, 40f);
		Transform textCol = StationpediaCardPrimitives.CreateTextColumn(card.transform, "RecipeText", 6f);

		string tierSuffix = string.IsNullOrWhiteSpace(b.TierName) ? string.Empty : $" <color=#D0D4DC>({b.TierName})</color>";
		ScreenDisplayBuilder.CreateWrappedText(textCol, $"<b><color=#4CE062>{b.PrinterName ?? "Recipe"}</color></b>{tierSuffix}", ScreenTheme.TextPrimary, fontSize: 13f);

		string details = !string.IsNullOrWhiteSpace(b.Details) ? b.Details : b.Description;
		if (!string.IsNullOrWhiteSpace(details)) {
			Action nonLinkClick = hasLink ? () => onOpenPage(b.PageLink) : null;
			StationpediaCardPrimitives.AddLinkedMutedText(textCol, details, lineSpacing: 18f, paragraphSpacing: 22f, onOpenPage, nonLinkClick);
		}
	}

	private static void BuildStateCard(Transform cardParent, StationBuildCostInsert s, int index, Action<string> onOpenPage) {
		GameObject card = StationpediaCardPrimitives.CreateCardShell(
			cardParent, $"BuildStateCard_{index}", ScreenAssets.FramedWell, Color.white, raycast: false, spacing: 10f, pad: 10, padV: 10);
		StationpediaCardPrimitives.AddCardIcon(card.transform, "StateIcon", s.PrinterImage, 36f);
		Transform textCol = StationpediaCardPrimitives.CreateTextColumn(card.transform, "StateText", 5f);

		string heading = !string.IsNullOrWhiteSpace(s.PrinterName) ? s.PrinterName.Trim() : $"State {index + 1}";
		ScreenDisplayBuilder.CreateWrappedText(textCol, $"<b>{heading}</b>", ScreenTheme.TextPrimary, fontSize: 13f);

		bool hasDetails = !string.IsNullOrWhiteSpace(s.Details);
		bool hasDescription = !string.IsNullOrWhiteSpace(s.Description);
		if (hasDetails) StationpediaCardPrimitives.AddLinkedMutedText(textCol, s.Details, lineSpacing: 6f, paragraphSpacing: 0f, onOpenPage, null);
		if (hasDescription) StationpediaCardPrimitives.AddLinkedMutedText(textCol, s.Description, lineSpacing: 6f, paragraphSpacing: 0f, onOpenPage, null);
		if (!hasDetails && !hasDescription && index == 0) {
			ScreenDisplayBuilder.CreateWrappedText(textCol, "Initial placement", ScreenTheme.TextMuted, fontSize: 12f);
		}
	}
}
