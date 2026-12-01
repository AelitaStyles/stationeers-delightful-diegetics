// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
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
internal sealed class StationpediaPageRenderer {
	private static readonly Color HeroBacklightColor = UiTheme.WithAlpha(UiTheme.Rgb(165, 175, 190), 0.18f);

	private readonly RectTransform _bodyContent;
	private readonly Dictionary<string, RectTransform> _tocAnchors;
	private readonly Action<string> _onOpenPage;
	private readonly Action<string> _onScrollToAnchor;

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
			StationpediaUiWidgets.AddLinkChips(linkBody, extractedLinks, _onOpenPage);
		}

		RenderMetadataAndPropertiesGrid(page, ascended);

		if (PhaseChangeChartWidget.SupportsGas(page.GasType)) {
			PhaseChangeChartWidget.Create(_bodyContent, page.GasType);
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
	/// Renders the centred icon and bold page title at the top of the detail view.
	/// </summary>
	private void RenderCentredHeroHeader(StationpediaPage page, string title) {
		Sprite icon = StationpediaDataAdapter.ResolvePageIcon(page);
		if (icon != null) {
			GameObject iconRow = ScreenBuilder.CreateRow(_bodyContent, "HeroIconRow", height: 66f, spacing: 0f);
			HorizontalLayoutGroup hlg = iconRow.GetComponent<HorizontalLayoutGroup>();
			hlg.childAlignment = TextAnchor.MiddleCenter;
			hlg.childControlWidth = false;
			hlg.childForceExpandWidth = false;

			GameObject stageGo = UiPrimitives.CreateChild(iconRow.transform, "HeroIconStage", typeof(RectTransform), typeof(LayoutElement));
			UiPrimitives.SetFixedSize(stageGo.GetComponent<LayoutElement>(), 78f, 66f);

			GameObject glowGo = UiPrimitives.CreateChild(stageGo.transform, "HeroBacklight", typeof(RectTransform), typeof(Image));
			RectTransform glowRt = glowGo.GetComponent<RectTransform>();
			glowRt.anchorMin = new Vector2(0.5f, 0.5f);
			glowRt.anchorMax = new Vector2(0.5f, 0.5f);
			glowRt.pivot = new Vector2(0.5f, 0.5f);
			glowRt.sizeDelta = new Vector2(78f, 78f);
			Image glowImg = glowGo.GetComponent<Image>();
			glowImg.sprite = ScreenAssets.RadialGlow;
			glowImg.color = HeroBacklightColor;
			glowImg.raycastTarget = false;

			GameObject iconGo = UiPrimitives.CreateChild(stageGo.transform, "HeroIcon", typeof(RectTransform), typeof(Image));
			RectTransform iconRt = iconGo.GetComponent<RectTransform>();
			iconRt.anchorMin = new Vector2(0.5f, 0.5f);
			iconRt.anchorMax = new Vector2(0.5f, 0.5f);
			iconRt.pivot = new Vector2(0.5f, 0.5f);
			iconRt.sizeDelta = new Vector2(54f, 54f);
			Image img = iconGo.GetComponent<Image>();
			img.sprite = icon;
			img.preserveAspect = true;
			img.raycastTarget = false;
		}

		TextMeshProUGUI titleTxt = UiPrimitives.CreateLabel(_bodyContent, title, 17f, ScreenTheme.TextPrimary, FontStyles.Bold);
		titleTxt.alignment = TextAlignmentOptions.Center;
		titleTxt.enableWordWrapping = true;
		titleTxt.raycastTarget = false;
		LayoutElement le = titleTxt.gameObject.AddComponent<LayoutElement>();
		le.flexibleWidth = 1f;

		ScreenBuilder.CreateSpacer(_bodyContent, 4f);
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

		ScreenListBuilder.CreateTwoColumnGrid(
			propGroup.transform,
			items,
			"PropRow",
			rowHeight: 20f,
			spacing: 6f,
			(row, item) => AddPropertyCell(row, item.label, item.value, ascended, item.propKey),
			isWide: item => (item.label.Length + item.value.Length + 2) > 28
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
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "HOW TO MANUFACTURE", defaultExpanded: true);

		for (int i = 0; i < page.HowToBuild.Count; i++) {
			StationBuildCostInsert b = page.HowToBuild[i];
			if (b == null) continue;

			GameObject card = UiPrimitives.CreateChild(
				body,
				$"RecipeCard_{i}",
				typeof(RectTransform),
				typeof(Image),
				typeof(HorizontalLayoutGroup),
				typeof(LayoutElement)
			);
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
	}

	/// <summary>
	/// Renders the collapsible list of construction build states for <paramref name="page"/>,
	/// displaying each stage's thumbnail, manufacturing modifiers (when applicable), and required
	/// construction tools or materials with clickable inline links.
	/// </summary>
	private void RenderBuildStatesSection(StationpediaPage page) {
		if (page.BuildStates == null || page.BuildStates.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "BUILD STATES", defaultExpanded: true);

		for (int i = 0; i < page.BuildStates.Count; i++) {
			StationBuildCostInsert s = page.BuildStates[i];
			if (s == null) continue;

			GameObject card = UiPrimitives.CreateChild(
				body,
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

	/// <summary>
	/// Renders a collapsible 2-column grid of gas, ore, or fermentation sources.
	/// </summary>
	private void RenderFoundInSection(string header, List<StationFoundInInsert> primary, List<StationFoundInInsert> secondary = null) {
		List<StationFoundInInsert> combined = new();
		if (primary != null) combined.AddRange(primary);
		if (secondary != null) combined.AddRange(secondary);
		if (combined.Count == 0) return;

		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, header, defaultExpanded: true);
		ScreenListBuilder.CreateTwoColumnGrid(body, combined, "FoundRow", rowHeight: 22f, spacing: 6f, AddFoundInCell);
	}

	/// <summary>
	/// Renders a single source name and quantity cell inside a Found In grid row.
	/// </summary>
	private static void AddFoundInCell(Transform rowParent, StationFoundInInsert item) {
		if (item == null) {
			ScreenListBuilder.CreateGridSpacer(rowParent);
			return;
		}
		string text = string.IsNullOrWhiteSpace(item.QuantityOfThing)
			? item.NameOfThing ?? string.Empty
			: $"{item.NameOfThing}  <color=#F2F4F7>{item.QuantityOfThing}</color>";
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(rowParent, text, 12f, ScreenTheme.TextPrimary);
		lbl.enableWordWrapping = false;
		lbl.overflowMode = TextOverflowModes.Ellipsis;
		lbl.raycastTarget = false;
		LayoutElement le = lbl.gameObject.AddComponent<LayoutElement>();
		le.minWidth = 0f;
		le.preferredWidth = 0f;
		le.flexibleWidth = 1f;
		le.preferredHeight = 22f;
	}

	/// <summary>
	/// Simulates and renders combustion reaction cards with auto-ignition and flame temperatures.
	/// </summary>
	private void RenderCombustionSection(StationpediaPage page) {
		if (page.CombustionInserts == null || page.CombustionInserts.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "COMBUSTION", defaultExpanded: true);

		for (int i = 0; i < page.CombustionInserts.Count; i++) {
			StationCombustionInsert c = page.CombustionInserts[i];
			if (c == null || !Combustion.TryGetResult(c.FuelType, c.OxidiserType, out CombustionResult res)) {
				continue;
			}

			TemperatureKelvin fuelTemp = GetCombustionSampleTemp(c.FuelType);
			TemperatureKelvin oxTemp = GetCombustionSampleTemp(c.OxidiserType);

			Mole fuelMole = new(c.FuelType, res.FuelMoleCount, IdealGas.Energy(fuelTemp, Mole.SpecificHeat(c.FuelType), res.FuelMoleCount));
			Mole oxMole = new(c.OxidiserType, res.OxidiserMoleCount, IdealGas.Energy(oxTemp, Mole.SpecificHeat(c.OxidiserType), res.OxidiserMoleCount));
			GasMixture outMix = res.RunCombustion(fuelMole, oxMole, 1.0, out _, out _, out _);

			List<string> outParts = new();
			if (res.Outputs != null) {
				for (int o = 0; o < res.Outputs.Length; o++) {
					double outMols = res.Outputs[o].Quantity.ToDouble();
					if (outMols > 0.001) {
						outParts.Add($"<b>{outMols:0.#}x {FormatGasName(res.Outputs[o].GasType)}</b>");
					}
				}
			}

			double autoIgnC = (fuelMole.AutoIgnitionTemperature + oxMole.AutoIgnitionOffset - Chemistry.Temperature.ZeroDegrees).ToDouble();
			double flameC = (outMix.Temperature - Chemistry.Temperature.ZeroDegrees).ToDouble();
			string flameStr = flameC >= 1000.0 ? $"{flameC / 1000.0:0.00} k°C" : $"{flameC:0} °C";
			string ignStr = $"{autoIgnC:0} °C";

			GameObject card = UiPrimitives.CreateChild(
				body,
				$"CombustionCard_{i}",
				typeof(RectTransform),
				typeof(Image),
				typeof(VerticalLayoutGroup),
				typeof(LayoutElement)
			);
			UiPrimitives.ConfigureSlicedImage(card.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
			UiPrimitives.ConfigureVerticalLayout(card.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(12, 12, 10, 10));

			double fuelMols = res.FuelMoleCount.ToDouble();
			double oxMols = res.OxidiserMoleCount.ToDouble();
			string reaction = $"<b>{fuelMols:0.#}x {FormatGasName(c.FuelType)}</b> + <b>{oxMols:0.#}x {FormatGasName(c.OxidiserType)}</b>  ->  {string.Join(" + ", outParts)}";
			string temps = $"<color=#9498A0>Auto Ignition:</color> <color=#FFA040>{ignStr}</color>    <color=#9498A0>Output:</color> <color=#FFA040>{flameStr}</color>";
			TextMeshProUGUI reactionTxt = ScreenDisplayBuilder.CreateWrappedText(card.transform, reaction, ScreenTheme.TextPrimary, fontSize: 12f);
			reactionTxt.lineSpacing = 22f;
			ScreenDisplayBuilder.CreateWrappedText(card.transform, temps, ScreenTheme.TextMuted, fontSize: 12f);
		}
	}

	/// <summary>
	/// Returns the standard simulation temperature for a combustion reactant (boiling point for liquids, 20 °C for gases).
	/// </summary>
	private static TemperatureKelvin GetCombustionSampleTemp(Chemistry.GasType gasType) {
		return Mole.MatterState(gasType) == AtmosphereHelper.MatterState.Liquid
			? Mole.BoilingPoint(gasType)
			: Chemistry.Temperature.TwentyDegrees;
	}

	/// <summary>
	/// Inserts spaces into PascalCase <see cref="Chemistry.GasType"/> enum names (e.g. <c>CarbonDioxide</c> to <c>Carbon Dioxide</c>).
	/// </summary>
	private static string FormatGasName(Chemistry.GasType gasType) {
		string raw = gasType.ToString();
		StringBuilder sb = new(raw.Length + 4);
		for (int i = 0; i < raw.Length; i++) {
			char ch = raw[i];
			if (i > 0 && char.IsUpper(ch) && !char.IsUpper(raw[i - 1])) {
				sb.Append(' ');
			}
			sb.Append(ch);
		}
		return sb.ToString();
	}

	/// <summary>
	/// Renders all vanilla custom category lists referenced by <see cref="StationpediaPage.PageCustomCategories"/>
	/// (e.g. Ores, Ingots, Fabricators, Gases, Atmospherics, Electronics, Structures).
	/// </summary>
	private void RenderCustomCategoriesSection(StationpediaPage page) {
		if (page.PageCustomCategories == null || page.PageCustomCategories.Count == 0 || Stationpedia.DataHandler == null) {
			return;
		}

		for (int i = 0; i < page.PageCustomCategories.Count; i++) {
			string customCat = page.PageCustomCategories[i];
			if (string.IsNullOrWhiteSpace(customCat)) continue;
			if (!Stationpedia.DataHandler._listDictionary.TryGetValue(customCat, out Dictionary<string, List<StationCategoryInsert>> groups) || groups == null) {
				continue;
			}

			foreach (KeyValuePair<string, List<StationCategoryInsert>> kv in groups) {
				if (kv.Value == null || kv.Value.Count == 0) continue;
				string heading = string.IsNullOrWhiteSpace(kv.Key) ? customCat.ToUpperInvariant() : kv.Key.ToUpperInvariant();
				RenderCategoryGridSection(heading, kv.Value, maxItems: int.MaxValue);
			}
		}
	}

	/// <summary>
	/// Renders a collapsible 2-column grid of related item or kit link cards.
	/// </summary>
	private void RenderCategoryGridSection(string header, List<StationCategoryInsert> items, int maxItems = 30) {
		if (items == null || items.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, header, defaultExpanded: true);
		ScreenListBuilder.CreateTwoColumnGrid(body, items, "GridRow", rowHeight: 30f, spacing: 5f, AddCategoryInsertCard, maxItems: maxItems);
	}

	/// <summary>
	/// Renders a single clickable card for a <see cref="StationCategoryInsert"/> item.
	/// </summary>
	private void AddCategoryInsertCard(Transform rowParent, StationCategoryInsert item) {
		if (item == null || string.IsNullOrWhiteSpace(item.NameOfThing)) {
			ScreenListBuilder.CreateGridSpacer(rowParent);
			return;
		}
		string targetKey = item.PageLink;
		Action click = !string.IsNullOrWhiteSpace(targetKey) ? () => _onOpenPage(targetKey) : null;
		ScreenListBuilder.CreateGridCard(rowParent, item.NameOfThing, item.InsertImage, click);
	}

	/// <summary>
	/// Renders a collapsible table of contents linking to each top-level operational detail anchor.
	/// </summary>
	private void RenderToc(AscendedDeviceInfo ascended) {
		Transform body = ScreenBuilder.CreateCollapsibleSection(
			_bodyContent,
			_bodyContent,
			string.IsNullOrWhiteSpace(ascended.TocTitle) ? "CONTENTS" : ascended.TocTitle.ToUpperInvariant(),
			defaultExpanded: false
		);
		for (int i = 0; i < ascended.OperationalDetails.Count; i++) {
			AscendedOperationalDetail d = ascended.OperationalDetails[i];
			if (string.IsNullOrWhiteSpace(d.Title)) continue;
			string anchorKey = !string.IsNullOrWhiteSpace(d.TocId) ? d.TocId : d.Title;
			Button btn = ScreenListBuilder.CreateItem(body, d.Title, ScreenAssets.ChevronRight, () => _onScrollToAnchor(anchorKey), height: 24f, iconColor: ScreenTheme.TextMuted);
			TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
			if (lbl != null) lbl.fontSize = 12f;
		}
	}

	/// <summary>
	/// Recursively renders an <see cref="AscendedOperationalDetail"/> block and records its TOC anchor.
	/// </summary>
	private void RenderOperationalDetail(Transform parent, AscendedOperationalDetail detail, int depth) {
		if (detail == null) return;

		string title = string.IsNullOrWhiteSpace(detail.Title) ? "Details" : detail.Title;
		string anchorKey = !string.IsNullOrWhiteSpace(detail.TocId) ? detail.TocId : title;

		Transform bodyTransform;
		if (detail.Collapsible) {
			bool defaultExpanded = depth == 0;
			var (paneRect, paneBody) = ScreenBuilder.CreateCollapsiblePane(
				parent,
				_bodyContent,
				title,
				defaultExpanded: defaultExpanded,
				nested: depth > 0
			);
			_tocAnchors[anchorKey] = paneRect;
			bodyTransform = paneBody;
		} else {
			ScreenBuilder.CreateSpacer(parent, 4f);
			TextMeshProUGUI hdr = ScreenBuilder.CreateSectionHeader(parent, title.ToUpperInvariant(), ScreenTheme.TextPrimary);
			_tocAnchors[anchorKey] = hdr.rectTransform;

			GameObject bodyContainer = UiPrimitives.CreateChild(
				parent,
				"OpDetailBody",
				typeof(RectTransform),
				typeof(VerticalLayoutGroup),
				typeof(LayoutElement)
			);
			UiPrimitives.ConfigureVerticalLayout(
				bodyContainer.GetComponent<VerticalLayoutGroup>(),
				spacing: 8f,
				padding: new RectOffset(depth > 0 ? 12 : 4, 4, 6, 10)
			);
			bodyTransform = bodyContainer.transform;
		}

		List<(string key, string label)> links = new();
		if (!string.IsNullOrWhiteSpace(detail.Description)) StationpediaUiWidgets.AddRichBlock(bodyTransform, detail.Description, links, _onOpenPage);
		if (!string.IsNullOrWhiteSpace(detail.ImageFile)) StationpediaUiWidgets.AddEmbeddedImage(bodyTransform, detail.ImageFile);
		for (int i = 0; i < detail.Items.Count; i++) StationpediaUiWidgets.AddRichBlock(bodyTransform, $"- {detail.Items[i]}", links, _onOpenPage);
		for (int i = 0; i < detail.Steps.Count; i++) StationpediaUiWidgets.AddRichBlock(bodyTransform, $"{i + 1}. {detail.Steps[i]}", links, _onOpenPage);
		if (detail.Table.Count > 0) ScreenDisplayBuilder.CreateTable(bodyTransform, detail.Table);
		if (links.Count > 0) StationpediaUiWidgets.AddLinkChips(bodyTransform, links, _onOpenPage);

		for (int i = 0; i < detail.Children.Count; i++) {
			RenderOperationalDetail(bodyTransform, detail.Children[i], depth + 1);
		}
	}

	/// <summary>
	/// Renders the collapsible inventory slots section with optional Ascended slot descriptions.
	/// </summary>
	private void RenderSlotsSection(StationpediaPage page, AscendedDeviceInfo ascended) {
		if (page.SlotInserts == null || page.SlotInserts.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "SLOTS", defaultExpanded: true);
		for (int i = 0; i < page.SlotInserts.Count; i++) {
			StationSlotsInsert slot = page.SlotInserts[i];
			if (slot == null) continue;
			string label = $"{slot.SlotIndex}: {slot.SlotName}";
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Slot, slot.SlotName)
				?? StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Slot, slot.SlotType);
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, _bodyContent, label, slot.SlotType ?? string.Empty, detail);
		}
	}

	/// <summary>
	/// Renders a collapsible logic variables, modes, or connections section with optional Ascended details.
	/// </summary>
	private void RenderLogicSection(string header, List<StationLogicInsert> items, AscendedDeviceInfo ascended, AscendedFieldKind kind) {
		if (items == null || items.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, header, defaultExpanded: true);
		for (int i = 0; i < items.Count; i++) {
			StationLogicInsert item = items[i];
			if (item == null || string.IsNullOrWhiteSpace(item.LogicName)) continue;
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, kind, item.LogicName);
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, _bodyContent, item.LogicName, item.LogicAccessTypes ?? string.Empty, detail);
		}
	}

	/// <summary>
	/// Renders the collapsible device memory and instruction opcodes section.
	/// </summary>
	private void RenderInstructionsSection(StationpediaPage page, AscendedDeviceInfo ascended) {
		if (page.LogicInstructions == null || page.LogicInstructions.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "MEMORY / INSTRUCTIONS", defaultExpanded: false);
		for (int i = 0; i < page.LogicInstructions.Count; i++) {
			StationInstruction inst = page.LogicInstructions[i];
			if (inst == null || string.IsNullOrWhiteSpace(inst.Text)) continue;
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Memory, inst.Text)
				?? inst.Info;
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, _bodyContent, inst.Text, inst.Index ?? string.Empty, detail);
		}
	}

	/// <summary>
	/// Renders the collapsible structure versions and tiers section.
	/// </summary>
	private void RenderVersionsSection(StationpediaPage page, AscendedDeviceInfo ascended) {
		if (page.StructVersionInsert == null || page.StructVersionInsert.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, "VERSIONS / TIERS", defaultExpanded: false);
		for (int i = 0; i < page.StructVersionInsert.Count; i++) {
			StationStructureVersionInsert ver = page.StructVersionInsert[i];
			if (ver == null || string.IsNullOrWhiteSpace(ver.StructureVersion)) continue;
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Version, ver.StructureVersion);
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, _bodyContent, ver.StructureVersion, ver.BuildTimeMultiplier ?? string.Empty, detail);
		}
	}
}
