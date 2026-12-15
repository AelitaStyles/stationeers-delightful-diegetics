// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Compat;
using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.UI;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Renders full <see cref="StationpediaPage"/> detail views (hero header, properties grid,
/// Stationpedia Ascended operational details, recipes, combustion reactions, category links,
/// and expandable device metadata) into a tablet scroll container.
/// </summary>
internal sealed partial class StationpediaPageRenderer {
	private static readonly Color HeroBacklightColor = UiTheme.WithAlpha(UiTheme.Rgb(165, 175, 190), 0.18f);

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

		RenderCentredHeroHeader(page, title);

		if (!string.IsNullOrWhiteSpace(ascended?.PageImage)) {
			StationpediaUiWidgets.AddEmbeddedImage(_bodyContent, ascended.PageImage);
		}

		List<(string key, string label)> extractedLinks = new();
		if (!string.IsNullOrWhiteSpace(ascended?.PageDescriptionPrepend)) {
			StationpediaUiWidgets.AddRichBlock(_bodyContent, ascended.PageDescriptionPrepend, extractedLinks, _onOpenPage);
		}

		string mainDesc = !string.IsNullOrWhiteSpace(ascended?.PageDescription)
			? ascended.PageDescription
			: (!string.IsNullOrWhiteSpace(page.Parsed) ? page.Parsed : page.Description);
		if (!string.IsNullOrWhiteSpace(mainDesc)) {
			StationpediaUiWidgets.AddRichBlock(_bodyContent, mainDesc, extractedLinks, _onOpenPage);
		}

		if (!string.IsNullOrWhiteSpace(ascended?.PageDescriptionAppend)) {
			StationpediaUiWidgets.AddRichBlock(_bodyContent, ascended.PageDescriptionAppend, extractedLinks, _onOpenPage);
		}

		if (extractedLinks.Count > 0) {
			Transform linkBody = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "REFERENCED PAGES", defaultExpanded: false);
			StationpediaUiWidgets.AddLinkChips(linkBody, extractedLinks, _onOpenPage, columns: GridColumns);
		}

		RenderMetadataAndPropertiesGrid(page, ascended);

		if (PhaseChangeChartWidget.SupportsGas(page.GasType)) {
			PhaseChangeChartWidget.Create(_bodyContent, page.GasType, isWide: _isWide, isTall: _isTall);
		}

		if (ascended != null && ascended.GenerateToc && ascended.OperationalDetails.Count > 0) {
			RenderToc(ascended);
		}

		if (ascended != null && ascended.OperationalDetails.Count > 0) {
			Transform opBody = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "OPERATIONAL DETAILS", defaultExpanded: true);
			for (int i = 0; i < ascended.OperationalDetails.Count; i++) {
				RenderOperationalDetail(opBody, ascended.OperationalDetails[i], depth: 0);
			}
		}

		RenderManufactureCardsSection(page);
		RenderBuildStatesSection(page);

		RenderCustomCategoriesSection(page);

		RenderFoundInSection("GASES AND LIQUIDS", page.FoundInGas);
		RenderFoundInSection("FOUND IN", page.FoundInOre, page.FoundInFermentation);
		RenderCombustionSection(page);

		RenderCategoryGridSection("CONSTRUCTED FROM", page.ConstructedByKits);
		RenderCategoryGridSection("CONSTRUCTS", page.ConstructedThings);
		RenderCategoryGridSection("PRODUCES", page.ProducedThingsInserts);
		RenderCategoryGridSection("RESOURCES USED", page.ResourcesUsed);
		RenderCategoryGridSection("USED IN", page.UsedIn);

		RenderSlotsSection(page, ascended);
		RenderLogicSection("LOGIC VARIABLES", page.LogicInsert, ascended, AscendedFieldKind.Logic);
		RenderLogicSection("LOGIC SLOT VARIABLES", page.LogicSlotInsert, ascended, AscendedFieldKind.Logic);
		RenderLogicSection("MODES", page.ModeInsert, ascended, AscendedFieldKind.Mode);
		RenderLogicSection("CONNECTIONS", page.ConnectionInsert, ascended, AscendedFieldKind.Connection);
		RenderInstructionsSection(page, ascended);
		RenderVersionsSection(page, ascended);

		return title;
	}

	/// <summary>
	/// Renders the icon and bold page title at the top of the detail view
	/// (compact horizontal header on wide 2x1 consoles, centred stack otherwise).
	/// </summary>
	private void RenderCentredHeroHeader(StationpediaPage page, string title) {
		Sprite icon = StationpediaDataAdapter.ResolvePageIcon(page);
		if (_isWide) {
			GameObject heroRow = ScreenBuilder.CreateRow(_bodyContent, "WideHeroRow", height: icon != null ? 54f : 30f, spacing: 12f);
			if (icon != null) {
				CreateHeroIconStage(heroRow.transform, icon, stageWidth: 56f, stageHeight: 54f, iconSize: 46f);
			}
			TextMeshProUGUI wideTitle = UiPrimitives.CreateLabel(heroRow.transform, title, 20f, ScreenTheme.TextPrimary, FontStyles.Bold);
			wideTitle.alignment = TextAlignmentOptions.MidlineLeft;
			wideTitle.enableWordWrapping = true;
			wideTitle.raycastTarget = false;
			LayoutElement wideLe = wideTitle.gameObject.AddComponent<LayoutElement>();
			wideLe.flexibleWidth = 1f;
			wideLe.preferredHeight = icon != null ? 54f : 30f;
			return;
		}

		if (icon != null) {
			GameObject iconRow = ScreenBuilder.CreateRow(_bodyContent, "HeroIconRow", height: 66f, spacing: 0f);
			HorizontalLayoutGroup hlg = iconRow.GetComponent<HorizontalLayoutGroup>();
			hlg.childAlignment = TextAnchor.MiddleCenter;
			hlg.childControlWidth = false;
			hlg.childForceExpandWidth = false;

			CreateHeroIconStage(iconRow.transform, icon, stageWidth: 78f, stageHeight: 66f, iconSize: 54f);
		}

		TextMeshProUGUI titleTxt = UiPrimitives.CreateLabel(_bodyContent, title, 17f, ScreenTheme.TextPrimary, FontStyles.Bold);
		titleTxt.alignment = TextAlignmentOptions.Center;
		titleTxt.enableWordWrapping = true;
		titleTxt.raycastTarget = false;
		LayoutElement le = titleTxt.gameObject.AddComponent<LayoutElement>();
		le.flexibleWidth = 1f;

		ScreenBuilder.CreateSpacer(_bodyContent, 4f);
	}

	/// <summary>Creates a framed square stage displaying an article's hero item icon.</summary>
	private static void CreateHeroIconStage(Transform parent, Sprite icon, float stageWidth, float stageHeight, float iconSize) {
		GameObject stageGo = UiPrimitives.CreateChild(parent, "HeroIconStage", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(stageGo.GetComponent<LayoutElement>(), stageWidth, stageHeight);

		GameObject glowGo = UiPrimitives.CreateChild(stageGo.transform, "HeroBacklight", typeof(RectTransform), typeof(Image));
		RectTransform glowRt = glowGo.GetComponent<RectTransform>();
		glowRt.anchorMin = new Vector2(0.5f, 0.5f);
		glowRt.anchorMax = new Vector2(0.5f, 0.5f);
		glowRt.pivot = new Vector2(0.5f, 0.5f);
		glowRt.sizeDelta = new Vector2(stageWidth, stageWidth);
		Image glowImg = glowGo.GetComponent<Image>();
		glowImg.sprite = ScreenAssets.RadialGlow;
		glowImg.color = HeroBacklightColor;
		glowImg.raycastTarget = false;

		GameObject iconGo = UiPrimitives.CreateChild(stageGo.transform, "HeroIcon", typeof(RectTransform), typeof(Image));
		RectTransform iconRt = iconGo.GetComponent<RectTransform>();
		iconRt.anchorMin = new Vector2(0.5f, 0.5f);
		iconRt.anchorMax = new Vector2(0.5f, 0.5f);
		iconRt.pivot = new Vector2(0.5f, 0.5f);
		iconRt.sizeDelta = new Vector2(iconSize, iconSize);
		Image img = iconGo.GetComponent<Image>();
		img.sprite = icon;
		img.preserveAspect = true;
		img.raycastTarget = false;
	}

	/// <summary>
	/// Collects all non-empty physical and electrical page properties into a 2-column summary grid.
	/// </summary>
	private void RenderMetadataAndPropertiesGrid(StationpediaPage page, AscendedDeviceInfo ascended) {
		List<(string label, string value, string propKey)> items = new();
		void AddMeta(string label, string value, string propKey = null) {
			if (!string.IsNullOrWhiteSpace(value)) {
				items.Add((label, value.Trim(), propKey ?? label));
			}
		}

		AddMeta("Prefab Hash", page.PrefabHashString, "PrefabHash");
		AddMeta("Paintable", page.PaintableText, "Paintable");
		AddMeta("Prefab Name", page.PrefabName, "PrefabName");
		AddMeta("Stack Size", page.StackSizeText, "StackSize");
		AddMeta("Flashpoint", page.FlashpointText, "Flashpoint");
		AddMeta("Autoignition", page.AutoIgnitionText, "AutoIgnition");
		AddMeta("Specific Heat", page.SpecificHeatText, "SpecificHeat");
		AddMeta("Latent Heat", page.LatentHeatText, "LatentHeat");
		AddMeta("Moles / L", page.MolesPerLitreText, "MolesPerLitre");
		AddMeta("In-World Mol/L", page.MolesPerLitreInWorldText, "MolesPerLitreInWorld");
		AddMeta("Freezing Temp", page.FreezeTemperatureText, "FreezeTemperature");
		AddMeta("Min Cond. Pres.", page.MinLiquidPressure, "MinLiquidPressure");
		AddMeta("Boiling Temp", page.BoilingTemperatureText, "BoilingTemperature");
		AddMeta("Max Liquid Temp", page.MaxLiquidTemperatureText, "MaxLiquidTemperature");
		AddMeta("Base Power", page.BasePowerDraw, "BasePowerDraw");
		AddMeta("Power Storage", page.PowerStorage, "PowerStorage");
		AddMeta("Power Gen.", page.PowerGeneration, "PowerGeneration");
		AddMeta("Max Pressure", page.MaxPressure, "MaxPressure");
		AddMeta("Volume", page.Volume, "Volume");
		AddMeta("Pressure Break", page.PressureBreakText, "PressureBreak");
		AddMeta("Cable Break", page.CableBreakText, "CableBreak");
		AddMeta("Nutrition", page.Nutrition, "Nutrition");
		AddMeta("Growth Time", page.GrowthTime, "GrowthTime");
		if (page.HasMemory) {
			AddMeta("Memory Size", page.MemorySize, "MemorySize");
		}
		AddMeta("Rocket Mass", page.RocketMass, "RocketMass");

		if (items.Count == 0) return;

		GameObject propGroup = UiPrimitives.CreateChild(
			_bodyContent,
			"PropertiesGroup",
			typeof(RectTransform),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		UiPrimitives.ConfigureVerticalLayout(
			propGroup.GetComponent<VerticalLayoutGroup>(),
			spacing: 2f,
			padding: new RectOffset(0, 0, 2, 4)
		);

		int maxInlineChars = _isWide ? 32 : 28;
		ScreenListBuilder.CreateMultiColumnGrid(
			propGroup.transform,
			items,
			columns: GridColumns,
			"PropRow",
			rowHeight: 20f,
			spacing: 6f,
			(row, item) => AddPropertyCell(row, item.label, item.value, ascended, item.propKey),
			isWide: item => (item.label.Length + item.value.Length + 2) > maxInlineChars
		);
	}

	/// <summary>
	/// Adds a single property cell, making it tap-to-expand when Stationpedia Ascended provides extra detail.
	/// </summary>
	private void AddPropertyCell(Transform rowParent, string label, string value, AscendedDeviceInfo ascended, string propKey) {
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
			LayoutRebuilder.ForceRebuildLayoutImmediate(_bodyContent);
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

	/// <summary>
	/// Renders the collapsible crafting and printer recipe cards for <paramref name="page"/>.
	/// </summary>
	private void RenderManufactureCardsSection(StationpediaPage page) {
		if (page.HowToBuild == null || page.HowToBuild.Count == 0) return;
		List<StationBuildCostInsert> valid = new(page.HowToBuild.Count);
		for (int i = 0; i < page.HowToBuild.Count; i++) {
			if (page.HowToBuild[i] != null) valid.Add(page.HowToBuild[i]);
		}
		if (valid.Count == 0) return;

		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "HOW TO MANUFACTURE", defaultExpanded: true);
		bool pairColumns = _isWide && valid.Count >= 2;
		Transform currentPair = null;

		for (int i = 0; i < valid.Count; i++) {
			StationBuildCostInsert b = valid[i];
			Transform cardParent = body;
			if (pairColumns) {
				if ((i % 2) == 0) {
					GameObject pairGo = UiPrimitives.CreateChild(body, $"RecipePair_{i}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
					UiPrimitives.ConfigureHorizontalLayout(pairGo.GetComponent<HorizontalLayoutGroup>(), spacing: 8f);
					pairGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
					currentPair = pairGo.transform;
				}
				cardParent = currentPair;
			}

			GameObject card = UiPrimitives.CreateChild(
				cardParent,
				$"RecipeCard_{i}",
				typeof(RectTransform),
				typeof(Image),
				typeof(HorizontalLayoutGroup),
				typeof(LayoutElement)
			);
			card.GetComponent<LayoutElement>().flexibleWidth = 1f;
			Image cardBg = UiPrimitives.ConfigureSlicedImage(
				card.GetComponent<Image>(),
				ScreenAssets.FlatFill,
				string.IsNullOrWhiteSpace(b.PageLink) ? ScreenTheme.LcdBlack : Color.white,
				raycastTarget: !string.IsNullOrWhiteSpace(b.PageLink)
			);
			HorizontalLayoutGroup hlg = card.GetComponent<HorizontalLayoutGroup>();
			hlg.spacing = 12f;
			hlg.padding = new RectOffset(12, 12, 10, 10);
			hlg.childAlignment = TextAnchor.UpperLeft;
			hlg.childControlWidth = true;
			hlg.childControlHeight = true;
			hlg.childForceExpandWidth = false;
			hlg.childForceExpandHeight = false;

			if (!string.IsNullOrWhiteSpace(b.PageLink)) {
				string link = b.PageLink;
				Button cardBtn = card.AddComponent<Button>();
				ColorBlock darkCardColors = UiTheme.CreateColorBlock(
					normal: ScreenTheme.LcdBlack,
					highlighted: UiTheme.Rgb(28, 31, 37),
					pressed: UiTheme.Rgb(44, 48, 56),
					disabled: ScreenTheme.LcdBlack
				);
				UiPrimitives.ConfigureButton(cardBtn, cardBg, darkCardColors, () => _onOpenPage(link));
				ScreenAudio.Attach(card);
			}

			if (b.PrinterImage != null) {
				GameObject iconGo = UiPrimitives.CreateChild(card.transform, "PrinterIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
				Image img = iconGo.GetComponent<Image>();
				img.sprite = b.PrinterImage;
				img.preserveAspect = true;
				img.raycastTarget = false;
				UiPrimitives.SetFixedSize(iconGo.GetComponent<LayoutElement>(), 40f, 40f);
			}

			GameObject textCol = UiPrimitives.CreateChild(card.transform, "RecipeText", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
			UiPrimitives.ConfigureVerticalLayout(textCol.GetComponent<VerticalLayoutGroup>(), spacing: 6f);
			textCol.GetComponent<LayoutElement>().flexibleWidth = 1f;

			string tierSuffix = string.IsNullOrWhiteSpace(b.TierName) ? string.Empty : $" <color=#D0D4DC>({b.TierName})</color>";
			string printerHeading = $"<b><color=#4CE062>{b.PrinterName ?? "Recipe"}</color></b>{tierSuffix}";
			ScreenDisplayBuilder.CreateWrappedText(textCol.transform, printerHeading, ScreenTheme.TextPrimary, fontSize: 13f);

			string details = !string.IsNullOrWhiteSpace(b.Details) ? b.Details : b.Description;
			if (!string.IsNullOrWhiteSpace(details)) {
				string fallbackPrinterLink = b.PageLink;
				Action nonLinkClick = !string.IsNullOrWhiteSpace(fallbackPrinterLink) ? () => _onOpenPage(fallbackPrinterLink) : null;
				AddLinkedMutedText(textCol.transform, details, lineSpacing: 18f, paragraphSpacing: 22f, nonLinkClick);
			}
		}

		if (pairColumns && (valid.Count % 2) == 1 && currentPair != null) {
			ScreenListBuilder.CreateGridSpacer(currentPair);
		}
	}

	/// <summary>
	/// Renders the collapsible list of construction build states for <paramref name="page"/>,
	/// displaying each stage's thumbnail, manufacturing modifiers (when applicable), and required
	/// construction tools or materials with clickable inline links.
	/// </summary>
	private void RenderBuildStatesSection(StationpediaPage page) {
		if (page.BuildStates == null || page.BuildStates.Count == 0) return;
		List<StationBuildCostInsert> valid = new(page.BuildStates.Count);
		for (int i = 0; i < page.BuildStates.Count; i++) {
			if (page.BuildStates[i] != null) valid.Add(page.BuildStates[i]);
		}
		if (valid.Count == 0) return;

		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "BUILD STATES", defaultExpanded: true);
		bool pairColumns = _isWide && valid.Count >= 2;
		Transform currentPair = null;

		for (int i = 0; i < valid.Count; i++) {
			StationBuildCostInsert s = valid[i];
			Transform cardParent = body;
			if (pairColumns) {
				if ((i % 2) == 0) {
					GameObject pairGo = UiPrimitives.CreateChild(body, $"StatePair_{i}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
					UiPrimitives.ConfigureHorizontalLayout(pairGo.GetComponent<HorizontalLayoutGroup>(), spacing: 8f);
					pairGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
					currentPair = pairGo.transform;
				}
				cardParent = currentPair;
			}

			GameObject card = UiPrimitives.CreateChild(
				cardParent,
				$"BuildStateCard_{i}",
				typeof(RectTransform),
				typeof(Image),
				typeof(HorizontalLayoutGroup),
				typeof(LayoutElement)
			);
			UiPrimitives.ConfigureSlicedImage(
				card.GetComponent<Image>(),
				ScreenAssets.FramedWell,
				Color.white,
				raycastTarget: false
			);
			HorizontalLayoutGroup hlg = card.GetComponent<HorizontalLayoutGroup>();
			hlg.spacing = 10f;
			hlg.padding = new RectOffset(10, 10, 10, 10);
			hlg.childAlignment = TextAnchor.UpperLeft;
			hlg.childControlWidth = true;
			hlg.childControlHeight = true;
			hlg.childForceExpandWidth = false;
			hlg.childForceExpandHeight = false;
			card.GetComponent<LayoutElement>().flexibleWidth = 1f;

			if (s.PrinterImage != null) {
				GameObject iconGo = UiPrimitives.CreateChild(card.transform, "StateIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
				Image img = iconGo.GetComponent<Image>();
				img.sprite = s.PrinterImage;
				img.preserveAspect = true;
				img.raycastTarget = false;
				UiPrimitives.SetFixedSize(iconGo.GetComponent<LayoutElement>(), 36f, 36f);
			}

			GameObject textCol = UiPrimitives.CreateChild(card.transform, "StateText", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
			UiPrimitives.ConfigureVerticalLayout(textCol.GetComponent<VerticalLayoutGroup>(), spacing: 5f);
			textCol.GetComponent<LayoutElement>().flexibleWidth = 1f;

			string heading = !string.IsNullOrWhiteSpace(s.PrinterName) ? s.PrinterName.Trim() : $"State {i + 1}";
			ScreenDisplayBuilder.CreateWrappedText(textCol.transform, $"<b>{heading}</b>", ScreenTheme.TextPrimary, fontSize: 13f);

			bool hasDetails = !string.IsNullOrWhiteSpace(s.Details);
			bool hasDescription = !string.IsNullOrWhiteSpace(s.Description);

			if (hasDetails) {
				AddLinkedMutedText(textCol.transform, s.Details, lineSpacing: 6f);
			}
			if (hasDescription) {
				AddLinkedMutedText(textCol.transform, s.Description, lineSpacing: 6f);
			}
			if (!hasDetails && !hasDescription && i == 0) {
				ScreenDisplayBuilder.CreateWrappedText(textCol.transform, "Initial placement", ScreenTheme.TextMuted, fontSize: 12f);
			}
		}

		if (pairColumns && (valid.Count % 2) == 1 && currentPair != null) {
			ScreenListBuilder.CreateGridSpacer(currentPair);
		}
	}

	/// <summary>
	/// Adds a wrapped muted text block and attaches an inline TMP link handler if <paramref name="raw"/> contains links.
	/// </summary>
	private void AddLinkedMutedText(Transform parent, string raw, float lineSpacing, float paragraphSpacing = 0f, Action nonLinkClick = null) {
		string trimmed = raw.Trim();
		TextMeshProUGUI txt = ScreenDisplayBuilder.CreateWrappedText(parent, trimmed, ScreenTheme.TextMuted, fontSize: 12f);
		txt.lineSpacing = lineSpacing;
		if (paragraphSpacing > 0f) {
			txt.paragraphSpacing = paragraphSpacing;
		}
		if (trimmed.IndexOf("<link=", StringComparison.OrdinalIgnoreCase) >= 0) {
			ScreenDisplayBuilder.AttachLinkHandler(txt, _onOpenPage, nonLinkClick);
		}
	}
}
