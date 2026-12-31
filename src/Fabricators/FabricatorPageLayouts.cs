// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Fabricators;

/// <summary>Built widget references for <see cref="FabricatorIdlePage"/>.</summary>
internal readonly struct FabricatorIdleWidgets {
	/// <summary>Root object of the idle page.</summary>
	public readonly GameObject Root;
	/// <summary>Compact strip showing loaded reagents inside the fabricator.</summary>
	public readonly TextMeshProUGUI StockLabel;
	/// <summary>Thumbnail of the selected recipe.</summary>
	public readonly Image PreviewIcon;
	/// <summary>Label showing the selected recipe name.</summary>
	public readonly TextMeshProUGUI RecipeName;
	/// <summary>Label showing the recipe cost.</summary>
	public readonly TextMeshProUGUI CostLabel;
	/// <summary>Button that starts printing the selected recipe for the chosen quantity.</summary>
	public readonly Button PrintButton;
	/// <summary>Button that cycles the print quantity specifier (<c>INF</c>, <c>x1</c>..<c>x50</c>).</summary>
	public readonly Button QuantityButton;

	/// <summary>Initialises idle page widget references.</summary>
	public FabricatorIdleWidgets(
		GameObject root,
		TextMeshProUGUI stockLabel,
		Image previewIcon,
		TextMeshProUGUI recipeName,
		TextMeshProUGUI costLabel,
		Button printButton,
		Button quantityButton
	) {
		Root = root;
		StockLabel = stockLabel;
		PreviewIcon = previewIcon;
		RecipeName = recipeName;
		CostLabel = costLabel;
		PrintButton = printButton;
		QuantityButton = quantityButton;
	}
}

/// <summary>Built widget references for <see cref="FabricatorPrintingPage"/>.</summary>
internal readonly struct FabricatorPrintingWidgets {
	/// <summary>Root object of the printing page.</summary>
	public readonly GameObject Root;
	/// <summary>Banner shown when materials are missing.</summary>
	public readonly GameObject WarningBanner;
	/// <summary>Icon of the item being printed.</summary>
	public readonly Image ItemIcon;
	/// <summary>Label showing the name of the item being printed.</summary>
	public readonly TextMeshProUGUI ItemName;
	/// <summary>Label showing a status or warning message.</summary>
	public readonly TextMeshProUGUI StatusLabel;
	/// <summary>Gauge showing print progress.</summary>
	public readonly ScreenGauge Gauge;
	/// <summary>Button that stops the print.</summary>
	public readonly Button StopButton;

	/// <summary>Initialises printing page widget references.</summary>
	public FabricatorPrintingWidgets(
		GameObject root,
		GameObject warningBanner,
		Image itemIcon,
		TextMeshProUGUI itemName,
		TextMeshProUGUI statusLabel,
		ScreenGauge gauge,
		Button stopButton
	) {
		Root = root;
		WarningBanner = warningBanner;
		ItemIcon = itemIcon;
		ItemName = itemName;
		StatusLabel = statusLabel;
		Gauge = gauge;
		StopButton = stopButton;
	}
}

/// <summary>Builds uGUI hierarchies for the fabricator Idle and Printing status pages.</summary>
internal static class FabricatorStatusLayouts {
	/// <summary>Constructs the Idle Console page hierarchy under <paramref name="parent"/>.</summary>
	public static FabricatorIdleWidgets BuildIdle(
		Transform parent,
		Action onOpenBrowse,
		Action onPrevRecipe,
		Action onNextRecipe,
		Action onPrint,
		Action onCycleQuantity,
		Action onOpenMaterials = null
	) {
		GameObject root = ScreenBuilder.CreatePage(parent, "IdlePage", spacing: 5f);

		TextMeshProUGUI stockLabel = CreateLoadedStockStrip(root.transform, "IdleStockLabel");

		GameObject hero = ScreenBuilder.CreateColumn(root.transform, "Hero", spacing: 3f);
		VerticalLayoutGroup heroVlg = hero.GetComponent<VerticalLayoutGroup>();
		heroVlg.childAlignment = TextAnchor.MiddleCenter;
		heroVlg.childForceExpandHeight = false;

		Image previewIcon = BuildRecipeNavRow(hero.transform, onPrevRecipe, onNextRecipe);

		TextMeshProUGUI recipeName = FabricatorUiHelpers.CreateCenteredAutoLabel(
			hero.transform, "No Recipe", maxSize: 18f, minSize: 13f, ScreenTheme.TextPrimary, minHeight: 20f, preferredHeight: 36f
		);
		TextMeshProUGUI costLabel = FabricatorUiHelpers.CreateSingleLineLabel(
			hero.transform, "Empty", fontSize: 13f, ScreenTheme.TextMuted, height: 18f, bold: true, centered: true
		);

		GameObject actionBar = ScreenBuilder.CreateRow(root.transform, "ActionBar", height: 34f, spacing: 4f);
		if (onOpenMaterials != null) {
			FabricatorMaterialsIconButton.Build(actionBar.transform, onOpenMaterials);
		}
		Button browseBtn = ScreenButtonBuilder.Create(
			actionBar.transform, "Recipes", () => onOpenBrowse?.Invoke(), height: 34f, width: -1f, variant: ScreenVariant.Neutral
		);
		browseBtn.GetComponent<LayoutElement>().flexibleWidth = 1.1f;

		Button printButton = ScreenButtonBuilder.Create(
			actionBar.transform, "Print", () => onPrint?.Invoke(), height: 34f, width: -1f, variant: ScreenVariant.Neutral
		);
		printButton.GetComponent<LayoutElement>().flexibleWidth = 1f;
		printButton.interactable = false;

		Button quantityButton = ScreenButtonBuilder.Create(
			actionBar.transform,
			FabricatorPrintQuantity.GetLabel(FabricatorPrintQuantity.DefaultIndex),
			() => onCycleQuantity?.Invoke(),
			height: 34f,
			width: 56f,
			variant: ScreenVariant.Neutral
		);
		quantityButton.interactable = false;

		return new FabricatorIdleWidgets(root, stockLabel, previewIcon, recipeName, costLabel, printButton, quantityButton);
	}

	/// <summary>Applies consistent root content padding for compact MkI and wide MkII fabricator bezels.</summary>
	internal static void ConfigureHostContentPadding(RectTransform content, bool roundedBezel, bool initial) {
		VerticalLayoutGroup vlg = content != null ? content.GetComponent<VerticalLayoutGroup>() : null;
		if (vlg == null) return;

		if (initial) {
			vlg.padding = new RectOffset(10, 10, 10, 10);
			vlg.spacing = 6f;
			return;
		}
		vlg.padding = roundedBezel ? new RectOffset(24, 24, 18, 18) : new RectOffset(8, 8, 8, 8);
	}

	/// <summary>Creates a compact single-line loaded-reagents strip for Idle and Browse pages.</summary>
	internal static TextMeshProUGUI CreateLoadedStockStrip(Transform parent, string objectName) {
		TextMeshProUGUI label = FabricatorUiHelpers.CreateSingleLineLabel(
			parent, "Empty", fontSize: 12f, ScreenTheme.TextMuted, height: 18f, bold: true, centered: true
		);
		label.gameObject.name = objectName;
		label.enableAutoSizing = true;
		label.fontSizeMin = 9.5f;
		label.fontSizeMax = 12f;
		return label;
	}

	/// <summary>Builds the horizontal recipe thumbnail row flanked by previous and next stepper arrows.</summary>
	private static Image BuildRecipeNavRow(Transform parent, Action onPrevRecipe, Action onNextRecipe) {
		GameObject navRow = ScreenBuilder.CreateRow(parent, "RecipeNavRow", height: 62f, spacing: 4f);
		HorizontalLayoutGroup navHlg = navRow.GetComponent<HorizontalLayoutGroup>();
		navHlg.childAlignment = TextAnchor.MiddleCenter;

		ScreenButtonBuilder.Create(
			navRow.transform, "<", () => onPrevRecipe?.Invoke(), height: 36f, width: 28f, variant: ScreenVariant.Neutral
		);

		GameObject iconWrap = UiPrimitives.CreateChild(navRow.transform, "IconWrap", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(iconWrap.GetComponent<LayoutElement>(), 62f, flexibleWidth: 1f);
		Image previewIcon = FabricatorUiHelpers.CreateThumbnailImage(iconWrap.transform, "PreviewIcon", 58f);

		ScreenButtonBuilder.Create(
			navRow.transform, ">", () => onNextRecipe?.Invoke(), height: 36f, width: 28f, variant: ScreenVariant.Neutral
		);
		return previewIcon;
	}

	/// <summary>Constructs the Printing Console page hierarchy under <paramref name="parent"/>.</summary>
	public static FabricatorPrintingWidgets BuildPrinting(Transform parent, Action onStopPrint) {
		GameObject root = ScreenBuilder.CreatePage(parent, "PrintingPage", spacing: 6f);

		var (bannerBg, bannerText) = ScreenDisplayBuilder.CreateStatusBadge(
			root.transform, "MISSING MATERIALS", ScreenVariant.Warning, height: 26f, width: -1f
		);
		bannerBg.gameObject.name = "MissingMaterialsBanner";
		bannerBg.GetComponent<LayoutElement>().flexibleWidth = 1f;
		bannerText.fontSize = 13f;
		GameObject warningBanner = bannerBg.gameObject;
		warningBanner.SetActive(false);

		GameObject hero = ScreenBuilder.CreateColumn(root.transform, "PrintHero", spacing: 4f);
		VerticalLayoutGroup heroVlg = hero.GetComponent<VerticalLayoutGroup>();
		heroVlg.childAlignment = TextAnchor.MiddleCenter;
		heroVlg.childForceExpandHeight = false;

		GameObject iconWrap = UiPrimitives.CreateChild(hero.transform, "PrintIconWrap", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(iconWrap.GetComponent<LayoutElement>(), 66f, flexibleWidth: 1f);
		Image itemIcon = FabricatorUiHelpers.CreateThumbnailImage(iconWrap.transform, "PrintIcon", 62f);

		TextMeshProUGUI itemName = FabricatorUiHelpers.CreateCenteredAutoLabel(
			hero.transform, string.Empty, maxSize: 18f, minSize: 13f, ScreenTheme.TextPrimary, minHeight: 20f, preferredHeight: 38f
		);
		TextMeshProUGUI statusLabel = FabricatorUiHelpers.CreateCenteredAutoLabel(
			hero.transform, string.Empty, maxSize: 14f, minSize: 11f, ScreenTheme.VariantWarning, minHeight: 20f, preferredHeight: 26f
		);
		statusLabel.gameObject.SetActive(false);

		ScreenGauge gauge = ScreenDisplayBuilder.CreateGauge(
			root.transform, initialValue: 0f, variant: ScreenVariant.Accent, vertical: false, thickness: 28f, initialLabel: "0%"
		);
		if (gauge.Label != null) {
			gauge.Label.fontSize = 14f;
		}

		GameObject actionBar = ScreenBuilder.CreateRow(root.transform, "PrintActionBar", height: 34f, spacing: 6f);
		Button stopButton = ScreenButtonBuilder.Create(
			actionBar.transform, "Stop", () => onStopPrint?.Invoke(), height: 34f, width: -1f, variant: ScreenVariant.Danger
		);
		stopButton.GetComponent<LayoutElement>().flexibleWidth = 1f;

		return new FabricatorPrintingWidgets(root, warningBanner, itemIcon, itemName, statusLabel, gauge, stopButton);
	}
}

/// <summary>Built widget references for <see cref="FabricatorBrowsePage"/>.</summary>
internal readonly struct FabricatorBrowseWidgets {
	/// <summary>Root object of the browse page.</summary>
	public readonly GameObject Root;
	/// <summary>Recipe filter text input.</summary>
	public readonly ScreenInlineInput SearchInput;
	/// <summary>Button toggling the craftable-only filter.</summary>
	public readonly Button CraftableToggleBtn;
	/// <summary>Compact strip showing loaded reagents inside the fabricator.</summary>
	public readonly TextMeshProUGUI StockLabel;
	/// <summary>Scroll view containing the recipe list.</summary>
	public readonly ScrollRect Scroll;
	/// <summary>Content transform that recipe rows are added to.</summary>
	public readonly RectTransform ListContent;
	/// <summary>Label shown when no recipes match the filter.</summary>
	public readonly TextMeshProUGUI EmptyLabel;

	/// <summary>Initialises browse page widget references.</summary>
	public FabricatorBrowseWidgets(
		GameObject root,
		ScreenInlineInput searchInput,
		Button craftableToggleBtn,
		TextMeshProUGUI stockLabel,
		ScrollRect scroll,
		RectTransform listContent,
		TextMeshProUGUI emptyLabel
	) {
		Root = root;
		SearchInput = searchInput;
		CraftableToggleBtn = craftableToggleBtn;
		StockLabel = stockLabel;
		Scroll = scroll;
		ListContent = listContent;
		EmptyLabel = emptyLabel;
	}
}

/// <summary>Built widget references for <see cref="FabricatorDetailPage"/>.</summary>
internal readonly struct FabricatorDetailWidgets {
	/// <summary>Root object of the detail page.</summary>
	public readonly GameObject Root;
	/// <summary>Label showing the recipe title.</summary>
	public readonly TextMeshProUGUI Title;
	/// <summary>Icon of the recipe output.</summary>
	public readonly Image Icon;
	/// <summary>Label showing the print time.</summary>
	public readonly TextMeshProUGUI TimeLabel;
	/// <summary>Label showing whether the recipe is stocked.</summary>
	public readonly TextMeshProUGUI StatusLabel;
	/// <summary>Scroll view containing the reagent rows.</summary>
	public readonly ScrollRect ReagentScroll;
	/// <summary>Content transform that reagent rows are added to.</summary>
	public readonly RectTransform ReagentContent;
	/// <summary>Button that starts printing the recipe for the chosen quantity.</summary>
	public readonly Button PrintButton;
	/// <summary>Button that cycles the print quantity specifier (<c>INF</c>, <c>x1</c>..<c>x50</c>).</summary>
	public readonly Button QuantityButton;

	/// <summary>Initialises detail page widget references.</summary>
	public FabricatorDetailWidgets(
		GameObject root,
		TextMeshProUGUI title,
		Image icon,
		TextMeshProUGUI timeLabel,
		TextMeshProUGUI statusLabel,
		ScrollRect reagentScroll,
		RectTransform reagentContent,
		Button printButton,
		Button quantityButton
	) {
		Root = root;
		Title = title;
		Icon = icon;
		TimeLabel = timeLabel;
		StatusLabel = statusLabel;
		ReagentScroll = reagentScroll;
		ReagentContent = reagentContent;
		PrintButton = printButton;
		QuantityButton = quantityButton;
	}
}

/// <summary>Builds the uGUI hierarchy for the fabricator Browse page.</summary>
internal static class FabricatorBrowseLayout {
	/// <summary>Constructs the Browse Console page hierarchy under <paramref name="parent"/>.</summary>
	public static FabricatorBrowseWidgets Build(
		Transform parent,
		Func<bool> searchFocusValidator,
		Action<string> onSearchSubmitted,
		Action<string> onSearchChanged,
		Action onToggleCraftable,
		Action onCloseRequested
	) {
		GameObject root = ScreenBuilder.CreatePage(parent, "BrowsePage", spacing: 6f);

		GameObject topBar = ScreenBuilder.CreateRow(root.transform, "FilterBar", height: 32f, spacing: 4f);
		var (searchBtn, searchLbl) = ScreenInputBuilder.CreatePrompt(
			topBar.transform,
			"Filter Recipes",
			"Filter...",
			string.Empty,
			onSearchSubmitted,
			height: 32f,
			onValueChanged: onSearchChanged,
			unlockCursorWhenFocused: false,
			focusValidator: searchFocusValidator
		);
		if (searchLbl != null) {
			searchLbl.fontSize = 14f;
		}
		ScreenInlineInput searchInput = searchBtn.GetComponent<ScreenInlineInput>();

		Button craftableToggleBtn = ScreenButtonBuilder.Create(
			topBar.transform, "All", onToggleCraftable, height: 32f, width: 62f, variant: ScreenVariant.Neutral
		);

		ScreenButtonBuilder.CreateIconButton(
			topBar.transform, "CloseBtn", ScreenAssets.ClearCross, () => onCloseRequested?.Invoke(), size: 32f, variant: ScreenVariant.Neutral
		);

		TextMeshProUGUI stockLabel = FabricatorStatusLayouts.CreateLoadedStockStrip(root.transform, "BrowseStockLabel");

		var (scroll, listContent, _, _) = ScreenListBuilder.Create(
			root.transform, height: -1f, showFrame: true, autoHideStepButtons: true
		);

		TextMeshProUGUI emptyLabel = FabricatorUiHelpers.CreateSingleLineLabel(
			listContent, "No matches", fontSize: 14f, ScreenTheme.TextMuted, height: 30f, centered: true
		);
		emptyLabel.gameObject.SetActive(false);

		return new FabricatorBrowseWidgets(root, searchInput, craftableToggleBtn, stockLabel, scroll, listContent, emptyLabel);
	}
}

/// <summary>Builds the uGUI hierarchy for the fabricator Detail page and its reagent rows.</summary>
internal static class FabricatorDetailLayout {
	/// <summary>Constructs the Detail Console sub-page hierarchy under <paramref name="parent"/>.</summary>
	public static FabricatorDetailWidgets Build(
		Transform parent,
		Action onBack,
		Action onPrintClicked,
		Action onCycleQuantityClicked
	) {
		GameObject root = ScreenBuilder.CreatePage(parent, "DetailPage", spacing: 6f);

		TextMeshProUGUI title = ScreenLayoutBuilder.CreateSubPageHeader(
			root.transform, "Recipe", onBack, rowName: "DetailHeader", ellipsis: true
		);
		FabricatorUiHelpers.ConfigureAutoSizeEllipsis(title, minSize: 11f, maxSize: 15f);

		GameObject summaryRow = ScreenBuilder.CreateRow(root.transform, "SummaryRow", height: 42f, spacing: 8f);
		GameObject iconSlot = UiPrimitives.CreateChild(summaryRow.transform, "IconSlot", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(iconSlot.GetComponent<LayoutElement>(), 40f, 40f);
		Image icon = FabricatorUiHelpers.CreateThumbnailImage(iconSlot.transform, "DetailIcon", 38f);

		GameObject metaCol = ScreenBuilder.CreateColumn(summaryRow.transform, "MetaCol", spacing: 2f);
		VerticalLayoutGroup metaVlg = metaCol.GetComponent<VerticalLayoutGroup>();
		metaVlg.childAlignment = TextAnchor.MiddleLeft;
		metaVlg.childForceExpandHeight = false;

		TextMeshProUGUI timeLabel = FabricatorUiHelpers.CreateSingleLineLabel(
			metaCol.transform, "Time: 1s", fontSize: 13f, ScreenTheme.TextMuted, height: 18f
		);
		TextMeshProUGUI statusLabel = FabricatorUiHelpers.CreateSingleLineLabel(
			metaCol.transform, "Stocked", fontSize: 14f, ScreenTheme.VariantSuccess, height: 20f, bold: true
		);

		var (reagentScroll, reagentContent, _, _) = ScreenListBuilder.Create(
			root.transform, height: -1f, showFrame: true, autoHideStepButtons: true
		);

		GameObject actions = ScreenBuilder.CreateRow(root.transform, "ActionBar", height: 34f, spacing: 6f);
		Button printButton = ScreenButtonBuilder.Create(
			actions.transform, "Print", () => onPrintClicked?.Invoke(), height: 34f, width: -1f, variant: ScreenVariant.Accent
		);
		printButton.GetComponent<LayoutElement>().flexibleWidth = 1f;

		Button quantityButton = ScreenButtonBuilder.Create(
			actions.transform,
			FabricatorPrintQuantity.GetLabel(FabricatorPrintQuantity.DefaultIndex),
			() => onCycleQuantityClicked?.Invoke(),
			height: 34f,
			width: 72f,
			variant: ScreenVariant.Neutral
		);

		return new FabricatorDetailWidgets(root, title, icon, timeLabel, statusLabel, reagentScroll, reagentContent, printButton, quantityButton);
	}

	/// <summary>Creates a single metric row for displaying a recipe reagent requirement.</summary>
	public static (GameObject Root, TextMeshProUGUI NameLabel, TextMeshProUGUI AmountLabel) CreateReagentRow(Transform parent) {
		var (labelText, valueText) = ScreenDisplayBuilder.CreateMetricRow(parent, string.Empty, string.Empty, height: 24f);
		labelText.fontSize = 14f;
		valueText.fontSize = 14f;
		return (labelText.transform.parent.gameObject, labelText, valueText);
	}
}
