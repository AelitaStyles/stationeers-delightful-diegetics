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
/// Secondary page section renderers (found-in, combustion, categories, TOC, operational details,
/// slots, logic, instructions, and versions) for <see cref="StationpediaPageRenderer"/>.
/// </summary>
internal sealed partial class StationpediaPageRenderer {
	/// <summary>
	/// Renders a collapsible 2-column grid of gas, ore, or fermentation sources.
	/// </summary>
	private void RenderFoundInSection(string header, List<StationFoundInInsert> primary, List<StationFoundInInsert> secondary = null) {
		List<StationFoundInInsert> combined = new();
		if (primary != null) combined.AddRange(primary);
		if (secondary != null) combined.AddRange(secondary);
		if (combined.Count == 0) return;

		Transform body = ScreenBuilder.CreateCollapsibleSection(_bodyContent, _bodyContent, header, defaultExpanded: true);
		ScreenListBuilder.CreateMultiColumnGrid(body, combined, columns: GridColumns, "FoundRow", rowHeight: 22f, spacing: 6f, AddFoundInCell);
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
	/// Formats a <see cref="Chemistry.GasType"/> enum into a human-readable display name.
	/// </summary>
	private static string FormatGasName(Chemistry.GasType gasType) =>
		CartridgeFormatting.FormatGasLabel(gasType.ToString());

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
		ScreenListBuilder.CreateMultiColumnGrid(body, items, columns: GridColumns, "GridRow", rowHeight: 30f, spacing: 5f, AddCategoryInsertCard, maxItems: maxItems);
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
