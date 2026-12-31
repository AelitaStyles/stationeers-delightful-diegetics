// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.UI;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Compat;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.StationpediaUI;

/// <summary>Renders Found-In and Category-Link multi-column grids for <see cref="StationpediaPageRenderer"/>.</summary>
internal static class StationpediaCategorySectionRenderer {
	/// <summary>Renders a collapsible multi-column grid of gas, ore, or fermentation sources.</summary>
	public static void RenderFoundIn(
		RectTransform bodyContent,
		string header,
		List<StationFoundInInsert> primary,
		List<StationFoundInInsert> secondary,
		int gridColumns
	) {
		List<StationFoundInInsert> combined = new();
		if (primary != null) combined.AddRange(primary);
		if (secondary != null) combined.AddRange(secondary);
		if (combined.Count == 0) return;

		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, header, defaultExpanded: true);
		ScreenListBuilder.CreateMultiColumnGrid(body, combined, columns: gridColumns, "FoundRow", rowHeight: 22f, spacing: 6f, AddFoundInCell);
	}

	/// <summary>Renders all vanilla custom category lists referenced by <see cref="StationpediaPage.PageCustomCategories"/>.</summary>
	public static void RenderCustomCategories(
		RectTransform bodyContent,
		StationpediaPage page,
		int gridColumns,
		Action<string> onOpenPage
	) {
		if (page.PageCustomCategories == null || page.PageCustomCategories.Count == 0 || Stationpedia.DataHandler == null) {
			return;
		}

		for (int i = 0; i < page.PageCustomCategories.Count; i++) {
			RenderCustomCategoryGroups(bodyContent, page.PageCustomCategories[i], gridColumns, onOpenPage);
		}
	}

	/// <summary>Renders a collapsible multi-column grid of related item or kit link cards.</summary>
	public static void RenderCategoryGrid(
		RectTransform bodyContent,
		string header,
		List<StationCategoryInsert> items,
		int gridColumns,
		Action<string> onOpenPage,
		int maxItems = 30
	) {
		if (items == null || items.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, header, defaultExpanded: true);
		ScreenListBuilder.CreateMultiColumnGrid(
			body,
			items,
			columns: gridColumns,
			"GridRow",
			rowHeight: 30f,
			spacing: 5f,
			(row, item) => AddCategoryInsertCard(row, item, onOpenPage),
			maxItems: maxItems
		);
	}

	private static void RenderCustomCategoryGroups(
		RectTransform bodyContent,
		string customCat,
		int gridColumns,
		Action<string> onOpenPage
	) {
		if (string.IsNullOrWhiteSpace(customCat)) return;
		if (!Stationpedia.DataHandler._listDictionary.TryGetValue(customCat, out Dictionary<string, List<StationCategoryInsert>> groups) || groups == null) {
			return;
		}

		foreach (KeyValuePair<string, List<StationCategoryInsert>> kv in groups) {
			if (kv.Value == null || kv.Value.Count == 0) continue;
			string heading = string.IsNullOrWhiteSpace(kv.Key) ? customCat.ToUpperInvariant() : kv.Key.ToUpperInvariant();
			RenderCategoryGrid(bodyContent, heading, kv.Value, gridColumns, onOpenPage, maxItems: int.MaxValue);
		}
	}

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

	private static void AddCategoryInsertCard(Transform rowParent, StationCategoryInsert item, Action<string> onOpenPage) {
		if (item == null || string.IsNullOrWhiteSpace(item.NameOfThing)) {
			ScreenListBuilder.CreateGridSpacer(rowParent);
			return;
		}
		string targetKey = item.PageLink;
		Action click = !string.IsNullOrWhiteSpace(targetKey) ? () => onOpenPage(targetKey) : null;
		ScreenListBuilder.CreateGridCard(rowParent, item.NameOfThing, item.InsertImage, click);
	}
}

/// <summary>Simulates Stationeers combustion reactions for Stationpedia display.</summary>
internal static class StationpediaCombustionSim {
	/// <summary>Simulates a single combustion insert and returns formatted equation and temperature strings.</summary>
	public static bool TrySimulateReaction(StationCombustionInsert c, out string reaction, out string temps) {
		reaction = null;
		temps = null;
		if (c == null || !Combustion.TryGetResult(c.FuelType, c.OxidiserType, out CombustionResult res)) {
			return false;
		}

		TemperatureKelvin fuelTemp = GetSampleTemp(c.FuelType);
		TemperatureKelvin oxTemp = GetSampleTemp(c.OxidiserType);

		Mole fuelMole = new(c.FuelType, res.FuelMoleCount, IdealGas.Energy(fuelTemp, Mole.SpecificHeat(c.FuelType), res.FuelMoleCount));
		Mole oxMole = new(c.OxidiserType, res.OxidiserMoleCount, IdealGas.Energy(oxTemp, Mole.SpecificHeat(c.OxidiserType), res.OxidiserMoleCount));
		GasMixture outMix = res.RunCombustion(fuelMole, oxMole, 1.0, out _, out _, out _);

		string outputsText = FormatOutputs(res);
		double autoIgnC = (fuelMole.AutoIgnitionTemperature + oxMole.AutoIgnitionOffset - Chemistry.Temperature.ZeroDegrees).ToDouble();
		double flameC = (outMix.Temperature - Chemistry.Temperature.ZeroDegrees).ToDouble();
		string flameStr = flameC >= 1000.0 ? $"{flameC / 1000.0:0.00} k°C" : $"{flameC:0} °C";
		string ignStr = $"{autoIgnC:0} °C";

		double fuelMols = res.FuelMoleCount.ToDouble();
		double oxMols = res.OxidiserMoleCount.ToDouble();
		reaction = $"<b>{fuelMols:0.#}x {FormatGasName(c.FuelType)}</b> + <b>{oxMols:0.#}x {FormatGasName(c.OxidiserType)}</b>  ->  {outputsText}";
		temps = $"<color=#9498A0>Auto Ignition:</color> <color=#FFA040>{ignStr}</color>    <color=#9498A0>Output:</color> <color=#FFA040>{flameStr}</color>";
		return true;
	}

	private static string FormatOutputs(CombustionResult res) {
		List<string> parts = new();
		if (res.Outputs == null) return string.Empty;
		for (int o = 0; o < res.Outputs.Length; o++) {
			double outMols = res.Outputs[o].Quantity.ToDouble();
			if (outMols > 0.001) {
				parts.Add($"<b>{outMols:0.#}x {FormatGasName(res.Outputs[o].GasType)}</b>");
			}
		}
		return string.Join(" + ", parts);
	}

	private static TemperatureKelvin GetSampleTemp(Chemistry.GasType gasType) {
		return Mole.MatterState(gasType) == AtmosphereHelper.MatterState.Liquid
			? Mole.BoilingPoint(gasType)
			: Chemistry.Temperature.TwentyDegrees;
	}

	private static string FormatGasName(Chemistry.GasType gasType) =>
		CartridgeFormatting.FormatGasLabel(gasType.ToString());
}

/// <summary>Renders combustion reaction cards for <see cref="StationpediaPageRenderer"/>.</summary>
internal static class StationpediaCombustionRenderer {
	/// <summary>Simulates and renders all combustion reactions listed on <paramref name="page"/>.</summary>
	public static void Render(RectTransform bodyContent, StationpediaPage page) {
		if (page.CombustionInserts == null || page.CombustionInserts.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "COMBUSTION", defaultExpanded: true);

		for (int i = 0; i < page.CombustionInserts.Count; i++) {
			if (StationpediaCombustionSim.TrySimulateReaction(page.CombustionInserts[i], out string reaction, out string temps)) {
				CreateCombustionCard(body, i, reaction, temps);
			}
		}
	}

	private static void CreateCombustionCard(Transform body, int index, string reaction, string temps) {
		GameObject card = UiPrimitives.CreateChild(
			body, $"CombustionCard_{index}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(card.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.LcdBlack, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(card.GetComponent<VerticalLayoutGroup>(), spacing: 6f, padding: new RectOffset(12, 12, 10, 10));

		TextMeshProUGUI reactionTxt = ScreenDisplayBuilder.CreateWrappedText(card.transform, reaction, ScreenTheme.TextPrimary, fontSize: 12f);
		reactionTxt.lineSpacing = 22f;
		ScreenDisplayBuilder.CreateWrappedText(card.transform, temps, ScreenTheme.TextMuted, fontSize: 12f);
	}
}

/// <summary>Renders Stationpedia Ascended TOC and operational detail hierarchies.</summary>
internal static class StationpediaOperationalRenderer {
	/// <summary>Renders optional Ascended table of contents and operational detail sections.</summary>
	public static void RenderOperationalSections(
		RectTransform bodyContent,
		AscendedDeviceInfo ascended,
		Dictionary<string, RectTransform> tocAnchors,
		Action<string> onOpenPage,
		Action<string> onScrollToAnchor
	) {
		if (ascended == null || ascended.OperationalDetails.Count == 0) return;

		if (ascended.GenerateToc) {
			RenderToc(bodyContent, ascended, onScrollToAnchor);
		}

		Transform opBody = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "OPERATIONAL DETAILS", defaultExpanded: true);
		for (int i = 0; i < ascended.OperationalDetails.Count; i++) {
			RenderOperationalDetail(bodyContent, opBody, ascended.OperationalDetails[i], depth: 0, tocAnchors, onOpenPage);
		}
	}

	private static void RenderToc(RectTransform bodyContent, AscendedDeviceInfo ascended, Action<string> onScrollToAnchor) {
		string tocHeading = string.IsNullOrWhiteSpace(ascended.TocTitle) ? "CONTENTS" : ascended.TocTitle.ToUpperInvariant();
		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, tocHeading, defaultExpanded: false);
		for (int i = 0; i < ascended.OperationalDetails.Count; i++) {
			AscendedOperationalDetail d = ascended.OperationalDetails[i];
			if (string.IsNullOrWhiteSpace(d.Title)) continue;
			string anchorKey = !string.IsNullOrWhiteSpace(d.TocId) ? d.TocId : d.Title;
			Button btn = ScreenListBuilder.CreateItem(body, d.Title, ScreenAssets.ChevronRight, () => onScrollToAnchor(anchorKey), height: 24f, iconColor: ScreenTheme.TextMuted);
			TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
			if (lbl != null) lbl.fontSize = 12f;
		}
	}

	private static void RenderOperationalDetail(
		RectTransform bodyContent,
		Transform parent,
		AscendedOperationalDetail detail,
		int depth,
		Dictionary<string, RectTransform> tocAnchors,
		Action<string> onOpenPage
	) {
		if (detail == null) return;
		Transform bodyTransform = CreateOperationalContainer(bodyContent, parent, detail, depth, tocAnchors);
		PopulateOperationalContent(bodyTransform, detail, onOpenPage);

		for (int i = 0; i < detail.Children.Count; i++) {
			RenderOperationalDetail(bodyContent, bodyTransform, detail.Children[i], depth + 1, tocAnchors, onOpenPage);
		}
	}

	private static Transform CreateOperationalContainer(
		RectTransform bodyContent,
		Transform parent,
		AscendedOperationalDetail detail,
		int depth,
		Dictionary<string, RectTransform> tocAnchors
	) {
		string title = string.IsNullOrWhiteSpace(detail.Title) ? "Details" : detail.Title;
		string anchorKey = !string.IsNullOrWhiteSpace(detail.TocId) ? detail.TocId : title;

		if (detail.Collapsible) {
			var (paneRect, paneBody) = ScreenBuilder.CreateCollapsiblePane(
				parent, bodyContent, title, defaultExpanded: depth == 0, nested: depth > 0);
			tocAnchors[anchorKey] = paneRect;
			return paneBody;
		}

		ScreenBuilder.CreateSpacer(parent, 4f);
		TextMeshProUGUI hdr = ScreenBuilder.CreateSectionHeader(parent, title.ToUpperInvariant(), ScreenTheme.TextPrimary);
		tocAnchors[anchorKey] = hdr.rectTransform;

		GameObject bodyContainer = UiPrimitives.CreateChild(
			parent, "OpDetailBody", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			bodyContainer.GetComponent<VerticalLayoutGroup>(),
			spacing: 8f,
			padding: new RectOffset(depth > 0 ? 12 : 4, 4, 6, 10)
		);
		return bodyContainer.transform;
	}

	private static void PopulateOperationalContent(Transform bodyTransform, AscendedOperationalDetail detail, Action<string> onOpenPage) {
		List<(string key, string label)> links = new();
		if (!string.IsNullOrWhiteSpace(detail.Description)) {
			StationpediaUiWidgets.AddRichBlock(bodyTransform, detail.Description, links, onOpenPage);
		}
		if (!string.IsNullOrWhiteSpace(detail.ImageFile)) {
			StationpediaUiWidgets.AddEmbeddedImage(bodyTransform, detail.ImageFile);
		}
		for (int i = 0; i < detail.Items.Count; i++) {
			StationpediaUiWidgets.AddRichBlock(bodyTransform, $"- {detail.Items[i]}", links, onOpenPage);
		}
		for (int i = 0; i < detail.Steps.Count; i++) {
			StationpediaUiWidgets.AddRichBlock(bodyTransform, $"{i + 1}. {detail.Steps[i]}", links, onOpenPage);
		}
		if (detail.Table.Count > 0) {
			ScreenDisplayBuilder.CreateTable(bodyTransform, detail.Table);
		}
		if (links.Count > 0) {
			StationpediaUiWidgets.AddLinkChips(bodyTransform, links, onOpenPage);
		}
	}
}

/// <summary>Renders slots, logic variables, instructions, and versions.</summary>
internal static class StationpediaMetadataSectionRenderer {
	/// <summary>Renders the collapsible inventory slots section with optional Ascended slot descriptions.</summary>
	public static void RenderSlots(RectTransform bodyContent, StationpediaPage page, AscendedDeviceInfo ascended) {
		if (page.SlotInserts == null || page.SlotInserts.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "SLOTS", defaultExpanded: true);
		for (int i = 0; i < page.SlotInserts.Count; i++) {
			StationSlotsInsert slot = page.SlotInserts[i];
			if (slot == null) continue;
			string label = $"{slot.SlotIndex}: {slot.SlotName}";
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Slot, slot.SlotName)
				?? StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Slot, slot.SlotType);
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, bodyContent, label, slot.SlotType ?? string.Empty, detail);
		}
	}

	/// <summary>Renders a collapsible logic variables, modes, or connections section.</summary>
	public static void RenderLogic(
		RectTransform bodyContent,
		string header,
		List<StationLogicInsert> items,
		AscendedDeviceInfo ascended,
		AscendedFieldKind kind
	) {
		if (items == null || items.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, header, defaultExpanded: true);
		for (int i = 0; i < items.Count; i++) {
			StationLogicInsert item = items[i];
			if (item == null || string.IsNullOrWhiteSpace(item.LogicName)) continue;
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, kind, item.LogicName);
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, bodyContent, item.LogicName, item.LogicAccessTypes ?? string.Empty, detail);
		}
	}

	/// <summary>Renders the collapsible device memory and instruction opcodes section.</summary>
	public static void RenderInstructions(RectTransform bodyContent, StationpediaPage page, AscendedDeviceInfo ascended) {
		if (page.LogicInstructions == null || page.LogicInstructions.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "MEMORY / INSTRUCTIONS", defaultExpanded: false);
		for (int i = 0; i < page.LogicInstructions.Count; i++) {
			StationInstruction inst = page.LogicInstructions[i];
			if (inst == null || string.IsNullOrWhiteSpace(inst.Text)) continue;
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Memory, inst.Text)
				?? inst.Info;
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, bodyContent, inst.Text, inst.Index ?? string.Empty, detail);
		}
	}

	/// <summary>Renders the collapsible structure versions and tiers section.</summary>
	public static void RenderVersions(RectTransform bodyContent, StationpediaPage page, AscendedDeviceInfo ascended) {
		if (page.StructVersionInsert == null || page.StructVersionInsert.Count == 0) return;
		Transform body = ScreenBuilder.CreateCollapsibleSection(bodyContent, bodyContent, "VERSIONS / TIERS", defaultExpanded: false);
		for (int i = 0; i < page.StructVersionInsert.Count; i++) {
			StationStructureVersionInsert ver = page.StructVersionInsert[i];
			if (ver == null || string.IsNullOrWhiteSpace(ver.StructureVersion)) continue;
			string detail = StationpediaAscendedCompat.ResolveFieldDetail(ascended, AscendedFieldKind.Version, ver.StructureVersion);
			ScreenDisplayBuilder.CreateExpandableMetricRow(body, bodyContent, ver.StructureVersion, ver.BuildTimeMultiplier ?? string.Empty, detail);
		}
	}
}
