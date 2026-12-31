// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Interactive searchable recipe-list Console page for a survival fabricator.
/// </summary>
internal sealed class FabricatorBrowsePage {
	/// <summary>Pooled Console list row bound to a single recipe entry.</summary>
	private sealed class RecipeRow {
		public GameObject Root;
		public Button Button;
		public TextMeshProUGUI NameLabel;
		public FabricatorRecipeEntry BoundEntry;
		public bool IsBound;
		public bool BoundIsCurrent;
	}

	private readonly FabricatorBrowseWidgets _widgets;
	private readonly List<RecipeRow> _rowPool = new();

	private readonly List<FabricatorRecipeEntry> _allRecipes = new();
	private readonly List<FabricatorRecipeEntry> _filteredRecipes = new();
	private readonly Dictionary<int, DynamicThing> _prefabByHash = new();

	private readonly Action<FabricatorRecipeEntry> _onRecipeSelected;
	private readonly Func<bool> _isBrowseModeActive;

	private bool _craftableOnly;
	private string _searchQuery = string.Empty;
	private int _activeRecipeHash;

	/// <summary>Constructs the Browse page under <paramref name="parent"/>.</summary>
	public FabricatorBrowsePage(
		Transform parent,
		Func<bool> searchFocusValidator,
		Func<bool> isBrowseModeActive,
		Action<FabricatorRecipeEntry> onRecipeSelected,
		Action onCloseRequested
	) {
		_isBrowseModeActive = isBrowseModeActive;
		_onRecipeSelected = onRecipeSelected;
		_widgets = FabricatorBrowseLayout.Build(
			parent,
			searchFocusValidator,
			OnSearchSubmitted,
			OnSearchChanged,
			ToggleCraftableOnly,
			onCloseRequested
		);
	}

	/// <summary>Shows or hides the Browse page root.</summary>
	public void SetActive(bool active) => _widgets.Root.SetActive(active);

	/// <summary>Silently blurs the inline search box if currently focused.</summary>
	public void BlurSearchIfFocused() {
		if (_widgets.SearchInput != null && _widgets.SearchInput.IsFocused) {
			_widgets.SearchInput.Blur(submit: false, silent: true);
		}
	}

	/// <summary>Resets search text and craftable-only filters before opening Browse mode.</summary>
	public void ResetFilters() {
		_searchQuery = string.Empty;
		_craftableOnly = false;
		UpdateCraftableToggleVisual();
		_widgets.SearchInput?.SetValue(string.Empty, notify: false);
	}

	/// <summary>Re-snapshots available recipes and loaded reagents from <paramref name="fabricator"/>.</summary>
	public void RefreshRecipes(SimpleFabricatorBase fabricator) {
		DynamicThing currentProduct = fabricator.GetProduct(fabricator.CurrentIndex) ?? fabricator.CurrentProduct;
		_activeRecipeHash = currentProduct != null ? currentProduct.PrefabHash : 0;
		FabricatorReagentHelper.SnapshotRecipes(fabricator, _allRecipes, _prefabByHash);
		FabricatorBrowseStockStrip.Refresh(_widgets.StockLabel, fabricator);
	}

	/// <summary>Looks up a cached recipe prefab by its hash.</summary>
	public bool TryGetPrefab(int prefabHash, out DynamicThing prefab) =>
		_prefabByHash.TryGetValue(prefabHash, out prefab) && prefab != null;

	/// <summary>Filters and ranks cached recipes and binds the visible pooled rows.</summary>
	public void ApplyFilter(bool resetScroll) {
		FabricatorRecipeQuery.FilterAndRank(_allRecipes, _searchQuery, _craftableOnly, _filteredRecipes);

		bool isEmpty = _filteredRecipes.Count == 0;
		if (_widgets.EmptyLabel.gameObject.activeSelf != isEmpty) {
			_widgets.EmptyLabel.gameObject.SetActive(isEmpty);
		}

		for (int i = 0; i < _filteredRecipes.Count; i++) {
			BindRecipeRow(i, _filteredRecipes[i]);
		}
		HideUnusedRows(_filteredRecipes.Count);

		if (resetScroll && _widgets.Scroll != null) {
			_widgets.Scroll.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Binds a single pooled row to <paramref name="entry"/>, updating only changed visuals.</summary>
	private void BindRecipeRow(int index, FabricatorRecipeEntry entry) {
		RecipeRow row = GetOrCreateRecipeRow(index);
		bool isCurrent = entry.PrefabHash == _activeRecipeHash;
		bool hashChanged = !row.IsBound || row.BoundEntry.PrefabHash != entry.PrefabHash;

		if (hashChanged) {
			row.NameLabel.text = entry.DisplayName;
			_prefabByHash.TryGetValue(entry.PrefabHash, out DynamicThing prefab);
			ScreenListBuilder.SetItemIcon(row.Button, prefab != null ? prefab.Thumbnail : null);
		}

		bool currentChanged = !row.IsBound || row.BoundIsCurrent != isCurrent;
		if (currentChanged) {
			row.BoundIsCurrent = isCurrent;
			ScreenListBuilder.SetItemSelected(row.Button, isCurrent);
		}

		if (currentChanged || row.BoundEntry.Craftable != entry.Craftable) {
			FabricatorBrowseStockStrip.ApplyRowLabelColor(row.NameLabel, isCurrent, entry.Craftable);
		}

		row.BoundEntry = entry;
		row.IsBound = true;
		if (!row.Root.activeSelf) {
			row.Root.SetActive(true);
		}
	}

	/// <summary>Deactivates pooled recipe rows beyond <paramref name="activeCount"/>.</summary>
	private void HideUnusedRows(int activeCount) {
		for (int i = activeCount; i < _rowPool.Count; i++) {
			if (_rowPool[i].Root.activeSelf) {
				_rowPool[i].Root.SetActive(false);
			}
		}
	}

	/// <summary>Re-filters the recipe list live as the search text changes.</summary>
	private void OnSearchChanged(string text) {
		_searchQuery = text ?? string.Empty;
		if (_isBrowseModeActive()) {
			ApplyFilter(resetScroll: true);
		}
	}

	/// <summary>Applies the submitted search query and opens Detail directly when exactly one recipe matches.</summary>
	private void OnSearchSubmitted(string text) {
		_searchQuery = text ?? string.Empty;
		if (!_isBrowseModeActive()) {
			return;
		}
		ApplyFilter(resetScroll: true);
		if (_filteredRecipes.Count == 1) {
			_onRecipeSelected?.Invoke(_filteredRecipes[0]);
		}
	}

	/// <summary>Toggles between showing all recipes and only recipes currently stocked with required reagents.</summary>
	private void ToggleCraftableOnly() {
		_craftableOnly = !_craftableOnly;
		UpdateCraftableToggleVisual();
		ApplyFilter(resetScroll: true);
	}

	/// <summary>Updates the craftable filter button's label and colour variant.</summary>
	private void UpdateCraftableToggleVisual() {
		ScreenButtonBuilder.SetLabel(_widgets.CraftableToggleBtn, _craftableOnly ? "Ready" : "All");
		ScreenButtonBuilder.SetVariant(_widgets.CraftableToggleBtn, _craftableOnly ? ScreenVariant.Success : ScreenVariant.Neutral);
	}

	/// <summary>Returns a pooled Browse recipe row at <paramref name="index"/>, creating one if needed.</summary>
	private RecipeRow GetOrCreateRecipeRow(int index) {
		if (index < _rowPool.Count) {
			return _rowPool[index];
		}

		RecipeRow row = new();
		Button btn = ScreenListBuilder.CreateItem(
			_widgets.ListContent,
			string.Empty,
			(Sprite)null,
			() => _onRecipeSelected?.Invoke(row.BoundEntry),
			selected: false,
			height: 38f,
			iconColor: Color.white
		);

		TextMeshProUGUI nameLbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		FabricatorUiHelpers.ConfigureAutoSizeEllipsis(nameLbl, minSize: 10.5f, maxSize: 13.5f);

		row.Root = btn.gameObject;
		row.Button = btn;
		row.NameLabel = nameLbl;

		_rowPool.Add(row);
		return row;
	}
}

/// <summary>
/// Single-pane Recipe Detail Console sub-page showing required materials and the Print button.
/// </summary>
internal sealed class FabricatorDetailPage {
	/// <summary>Pooled Console metric row displaying one reagent requirement.</summary>
	private sealed class ReagentRow {
		public GameObject Root;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI AmountLabel;
	}

	private readonly FabricatorDetailWidgets _widgets;
	private readonly List<ReagentRow> _reagentRowPool = new();
	private readonly List<FabricatorReagentLine> _reagentBuffer = new();
	private string _lastQuantityLabel;

	/// <summary>Prefab hash currently shown on the Detail page.</summary>
	public int SelectedPrefabHash { get; set; }

	/// <summary>Constructs the Detail page under <paramref name="parent"/>.</summary>
	public FabricatorDetailPage(Transform parent, Action onBack, Action onPrintClicked, Action onCycleQuantityClicked) {
		_widgets = FabricatorDetailLayout.Build(parent, onBack, onPrintClicked, onCycleQuantityClicked);
	}

	/// <summary>Shows or hides the Detail page root.</summary>
	public void SetActive(bool active) => _widgets.Root.SetActive(active);

	/// <summary>Resets the reagent scroll viewport back to the top.</summary>
	public void ResetScroll() {
		if (_widgets.ReagentScroll != null) {
			_widgets.ReagentScroll.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Populates live material requirements, Print button state, and quantity label for <paramref name="prefab"/>.</summary>
	public void Refresh(SimpleFabricatorBase fabricator, DynamicThing prefab, string quantityLabel) {
		FabricatorDetailMetrics metrics = FabricatorReagentHelper.EvaluateDetail(fabricator, prefab, _reagentBuffer);

		UiPrimitives.SetTextIfChanged(_widgets.Title, FabricatorReagentHelper.GetDisplayName(prefab));
		FabricatorUiHelpers.SetThumbnail(_widgets.Icon, prefab.Thumbnail);
		UiPrimitives.SetTextIfChanged(_widgets.TimeLabel, $"Time: {FabricatorRecipeQuery.FormatDuration(metrics.PrintSeconds)}");

		string statusText = ResolveDetailStatus(fabricator, metrics.Busy, metrics.Craftable, out Color statusColor);
		UiPrimitives.SetTextIfChanged(_widgets.StatusLabel, statusText);
		_widgets.StatusLabel.color = statusColor;

		BindReagentRows();
		ScreenVariant printVariant = (metrics.CanPrint && metrics.Craftable) ? ScreenVariant.Accent : ScreenVariant.Neutral;
		if (_widgets.PrintButton != null) {
			_widgets.PrintButton.interactable = metrics.CanPrint;
			ScreenButtonBuilder.SetVariant(_widgets.PrintButton, printVariant);
		}
		if (_widgets.QuantityButton != null) {
			_widgets.QuantityButton.interactable = metrics.CanPrint;
			ScreenButtonBuilder.SetVariant(_widgets.QuantityButton, ScreenVariant.Neutral);
		}
		SetQuantityLabel(quantityLabel);
	}

	/// <summary>Updates the quantity specifier button label if it changed.</summary>
	public void SetQuantityLabel(string quantityLabel) {
		if (_widgets.QuantityButton == null || string.Equals(_lastQuantityLabel, quantityLabel, StringComparison.Ordinal)) {
			return;
		}
		_lastQuantityLabel = quantityLabel;
		ScreenButtonBuilder.SetLabel(_widgets.QuantityButton, quantityLabel);
	}

	/// <summary>Computes the Detail status label and colour from printer state.</summary>
	private static string ResolveDetailStatus(
		SimpleFabricatorBase fabricator,
		bool busy,
		bool craftable,
		out Color statusColor
	) {
		if (fabricator.Error != 0) {
			statusColor = ScreenTheme.VariantDanger;
			return "Fault";
		}
		if (fabricator.IsLocked) {
			statusColor = ScreenTheme.VariantWarning;
			return "Locked";
		}
		if (busy) {
			statusColor = ScreenTheme.VariantWarning;
			return "Printing";
		}
		if (craftable) {
			statusColor = ScreenTheme.VariantSuccess;
			return "Stocked";
		}
		statusColor = ScreenTheme.VariantWarning;
		return "Missing materials";
	}

	/// <summary>Binds all pooled reagent requirement rows from <see cref="_reagentBuffer"/>.</summary>
	private void BindReagentRows() {
		for (int i = 0; i < _reagentBuffer.Count; i++) {
			ReagentRow row = GetOrCreateReagentRow(i);
			FabricatorReagentLine line = _reagentBuffer[i];
			UiPrimitives.SetTextIfChanged(row.NameLabel, line.Name);
			string amtText = $"{FabricatorRecipeQuery.FormatAmount(line.Have, line.Unit)} / {FabricatorRecipeQuery.FormatAmount(line.Need, line.Unit)}";
			UiPrimitives.SetTextIfChanged(row.AmountLabel, amtText);
			row.AmountLabel.color = line.IsSatisfied ? ScreenTheme.TextPrimary : ScreenTheme.VariantWarning;
			if (!row.Root.activeSelf) {
				row.Root.SetActive(true);
			}
		}
		for (int i = _reagentBuffer.Count; i < _reagentRowPool.Count; i++) {
			if (_reagentRowPool[i].Root.activeSelf) {
				_reagentRowPool[i].Root.SetActive(false);
			}
		}
	}

	/// <summary>Returns a pooled Detail reagent requirement row at <paramref name="index"/>, creating one if needed.</summary>
	private ReagentRow GetOrCreateReagentRow(int index) {
		if (index < _reagentRowPool.Count) {
			return _reagentRowPool[index];
		}

		var (root, nameLabel, amountLabel) = FabricatorDetailLayout.CreateReagentRow(_widgets.ReagentContent);
		ReagentRow row = new() {
			Root = root,
			NameLabel = nameLabel,
			AmountLabel = amountLabel
		};
		_reagentRowPool.Add(row);
		return row;
	}
}

/// <summary>
/// Updates the at-a-glance loaded-reagents strip on the fabricator Browse page.
/// </summary>
internal static class FabricatorBrowseStockStrip {
	private static readonly List<FabricatorReagentLine> LoadedBuffer = new();

	/// <summary>Applies the recipe-row label colour based on selection and craftability.</summary>
	public static void ApplyRowLabelColor(TextMeshProUGUI label, bool isCurrent, bool craftable) {
		if (isCurrent) {
			label.color = ScreenTheme.TextDark;
		} else {
			label.color = craftable ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
		}
	}

	/// <summary>Refreshes <paramref name="stockLabel"/> from <paramref name="fabricator"/>'s reagent mixture.</summary>
	public static void Refresh(TextMeshProUGUI stockLabel, SimpleFabricatorBase fabricator) {
		if (stockLabel == null) {
			return;
		}
		FabricatorReagentHelper.CollectLoadedReagents(fabricator.ReagentMixture, LoadedBuffer);
		string stockText = FabricatorRecipeQuery.FormatLoadedSummary(LoadedBuffer, maxItems: 4);
		UiPrimitives.SetTextIfChanged(stockLabel, stockText);
		stockLabel.color = LoadedBuffer.Count > 0 ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}
}
