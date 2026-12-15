// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using DLC;
using Reagents;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Fabricators;

/// <summary>Recipe browser and detail view partial for <see cref="FabricatorScreenView"/>.</summary>
internal sealed partial class FabricatorScreenView {
	/// <summary>
	/// Opens the searchable recipe list for <paramref name="fabricator"/>, resetting filters and scroll position.
	/// </summary>
	public void OpenBrowse(SimpleFabricatorBase fabricator) {
		if (!IsValid || fabricator == null) return;

		_detailPrefabHash = 0;
		_searchQuery = string.Empty;
		_craftableOnly = false;
		UpdateCraftableToggleVisual();
		_searchInput?.SetValue(string.Empty, notify: false);

		SetMode(FabricatorScreenMode.Browse);
		RefreshBrowseData(fabricator, resetScroll: true);
	}

	/// <summary>
	/// Re-snapshots available recipes and reagent craftability from <paramref name="fabricator"/>
	/// in O(N) via indexed <see cref="SimpleFabricatorBase.GetRecipeSafe(int)"/>, updating whichever
	/// of the Browse or Detail pages is currently visible.
	/// </summary>
	public void RefreshBrowseData(SimpleFabricatorBase fabricator, bool resetScroll = false) {
		if (!IsValid || fabricator == null) return;

		_allRecipes.Clear();
		_prefabByHash.Clear();

		DynamicThing currentProduct = fabricator.CurrentProduct;
		_activeRecipeHash = currentProduct != null ? currentProduct.PrefabHash : 0;

		List<DynamicThing> valid = fabricator.ValidDynamicThings;
		ReagentMixture mixture = fabricator.ReagentMixture;

		if (valid != null) {
			for (int i = 0; i < valid.Count; i++) {
				DynamicThing item = valid[i];
				if (item == null || !SharedDLCManager.CheckSharedAccess(item.DLCType)) continue;

				Recipe recipe = fabricator.GetRecipeSafe(i);
				bool craftable = !recipe.IsNaN() && mixture != null && mixture.Contains(recipe);

				_prefabByHash[item.PrefabHash] = item;
				_allRecipes.Add(new FabricatorRecipeEntry(
					i,
					item.PrefabHash,
					item.DisplayName,
					item.PrefabName,
					GetSortingClassName(item.SortingClass),
					craftable
				));
			}
		}

		if (_mode == FabricatorScreenMode.Detail) {
			RefreshDetailView(fabricator);
		} else {
			ApplyBrowseFilter(resetScroll);
		}
	}

	/// <summary>
	/// Populates the Detail sub-page's live material requirements and Print button state from <paramref name="fabricator"/>.
	/// </summary>
	public void RefreshDetailView(SimpleFabricatorBase fabricator) {
		if (!IsValid || fabricator == null) return;
		if (!_prefabByHash.TryGetValue(_detailPrefabHash, out DynamicThing prefab) || prefab == null) {
			ReturnToBrowse();
			return;
		}

		Recipe recipe = fabricator.GetRecipeSafe(prefab);
		ReagentMixture mixture = fabricator.ReagentMixture;
		bool hasRecipe = !recipe.IsNaN();
		bool craftable = hasRecipe && mixture != null && mixture.Contains(recipe);
		bool busy = fabricator.Activate != 0 || fabricator.IsBusy();

		float printSeconds = hasRecipe ? recipe.Time * Mathf.Max(0.1f, fabricator.ManufactureTimeMultiplier) : 0f;
		UiPrimitives.SetTextIfChanged(_detailTitle, prefab.DisplayName);
		SetThumbnail(_detailIcon, prefab.Thumbnail);
		UiPrimitives.SetTextIfChanged(_detailTimeLabel, $"Time: {FabricatorRecipeQuery.FormatDuration(printSeconds)}");

		string statusText;
		Color statusColor;
		if (fabricator.Error != 0) {
			statusText = "Fault";
			statusColor = ScreenTheme.VariantDanger;
		} else if (fabricator.IsLocked) {
			statusText = "Locked";
			statusColor = ScreenTheme.VariantWarning;
		} else if (busy) {
			statusText = "Printing";
			statusColor = ScreenTheme.VariantWarning;
		} else if (craftable) {
			statusText = "Stocked";
			statusColor = ScreenTheme.VariantSuccess;
		} else {
			statusText = "Missing materials";
			statusColor = ScreenTheme.VariantWarning;
		}
		UiPrimitives.SetTextIfChanged(_detailStatusLabel, statusText);
		_detailStatusLabel.color = statusColor;

		CollectRecipeReagents(recipe, mixture, _reagentBuffer);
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

		bool canPrint = hasRecipe
			&& !busy
			&& !fabricator.IsLocked
			&& fabricator.Error == 0
			&& fabricator.OnOff
			&& fabricator.Powered;
		_printButton.interactable = canPrint;
		ScreenButtonBuilder.SetVariant(_printButton, (canPrint && craftable) ? ScreenVariant.Accent : ScreenVariant.Neutral);
	}

	/// <summary>
	/// Builds the Browse Console page using <see cref="ScreenInputBuilder"/>, <see cref="ScreenButtonBuilder"/>,
	/// and <see cref="ScreenListBuilder"/> (including automatic <c>▲</c> / <c>▼</c> 3D crosshair step buttons).
	/// </summary>
	private GameObject BuildBrowseView(
		Transform parent,
		Func<bool> searchFocusValidator,
		out ScreenInlineInput searchInput,
		out Button craftableToggle,
		out ScrollRect scrollRect,
		out RectTransform listContent,
		out TextMeshProUGUI emptyLabel
	) {
		GameObject page = ScreenBuilder.CreatePage(parent, "BrowsePage", spacing: 6f);

		GameObject topBar = ScreenBuilder.CreateRow(page.transform, "FilterBar", height: 32f, spacing: 4f);
		var (searchBtn, searchLbl) = ScreenInputBuilder.CreatePrompt(
			topBar.transform,
			"Filter Recipes",
			"Filter...",
			string.Empty,
			OnSearchSubmitted,
			height: 32f,
			onValueChanged: OnSearchChanged,
			unlockCursorWhenFocused: false,
			focusValidator: searchFocusValidator
		);
		if (searchLbl != null) {
			searchLbl.fontSize = 14f;
		}
		searchInput = searchBtn.GetComponent<ScreenInlineInput>();

		craftableToggle = ScreenButtonBuilder.Create(
			topBar.transform,
			"All",
			ToggleCraftableOnly,
			height: 32f,
			width: 62f,
			variant: ScreenVariant.Neutral
		);

		ScreenButtonBuilder.CreateIconButton(
			topBar.transform,
			"CloseBtn",
			ScreenAssets.ClearCross,
			() => _onCloseRequested?.Invoke(),
			size: 32f,
			variant: ScreenVariant.Neutral
		);

		var (scroll, content, _, _) = ScreenListBuilder.Create(
			page.transform,
			height: -1f,
			showFrame: true,
			autoHideStepButtons: true
		);
		scrollRect = scroll;
		listContent = content;

		emptyLabel = UiPrimitives.CreateLabel(listContent, "No matches", 14f, ScreenTheme.TextMuted);
		emptyLabel.alignment = TextAlignmentOptions.Center;
		emptyLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(emptyLabel.gameObject.AddComponent<LayoutElement>(), 30f, flexibleWidth: 1f);
		emptyLabel.gameObject.SetActive(false);

		return page;
	}

	/// <summary>
	/// Builds the Recipe Detail Console sub-page using <see cref="ScreenLayoutBuilder.CreateSubPageHeader"/>,
	/// <see cref="ScreenListBuilder"/>, <see cref="ScreenDisplayBuilder.CreateMetricRow"/>, and Console buttons.
	/// </summary>
	private GameObject BuildDetailView(
		Transform parent,
		out TextMeshProUGUI titleLabel,
		out Image iconImage,
		out TextMeshProUGUI timeLabel,
		out TextMeshProUGUI statusLabel,
		out ScrollRect reagentScroll,
		out RectTransform reagentContent,
		out Button printBtn
	) {
		GameObject page = ScreenBuilder.CreatePage(parent, "DetailPage", spacing: 6f);

		titleLabel = ScreenLayoutBuilder.CreateSubPageHeader(
			page.transform,
			"Recipe",
			ReturnToBrowse,
			rowName: "DetailHeader",
			ellipsis: true
		);
		titleLabel.enableWordWrapping = true;
		titleLabel.enableAutoSizing = true;
		titleLabel.fontSizeMin = 11f;
		titleLabel.fontSizeMax = 15f;

		GameObject summaryRow = ScreenBuilder.CreateRow(page.transform, "SummaryRow", height: 42f, spacing: 8f);
		GameObject iconSlot = UiPrimitives.CreateChild(summaryRow.transform, "IconSlot", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(iconSlot.GetComponent<LayoutElement>(), 40f, 40f);
		iconImage = CreateThumbnailImage(iconSlot.transform, "DetailIcon", 38f);

		GameObject metaCol = ScreenBuilder.CreateColumn(summaryRow.transform, "MetaCol", spacing: 2f);
		VerticalLayoutGroup metaVlg = metaCol.GetComponent<VerticalLayoutGroup>();
		metaVlg.childAlignment = TextAnchor.MiddleLeft;
		metaVlg.childForceExpandHeight = false;

		timeLabel = UiPrimitives.CreateLabel(metaCol.transform, "Time: 1s", 13f, ScreenTheme.TextMuted);
		timeLabel.enableWordWrapping = false;
		timeLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(timeLabel.gameObject.AddComponent<LayoutElement>(), 18f, flexibleWidth: 1f);

		statusLabel = UiPrimitives.CreateLabel(metaCol.transform, "Stocked", 14f, ScreenTheme.VariantSuccess, FontStyles.Bold);
		statusLabel.enableWordWrapping = false;
		statusLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(statusLabel.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		var (scroll, reqRoot, _, _) = ScreenListBuilder.Create(
			page.transform,
			height: -1f,
			showFrame: true,
			autoHideStepButtons: true
		);
		reagentScroll = scroll;
		reagentContent = reqRoot;

		GameObject actions = ScreenBuilder.CreateRow(page.transform, "ActionBar", height: 36f, spacing: 6f);
		printBtn = ScreenButtonBuilder.Create(
			actions.transform,
			"Print",
			OnPrintClicked,
			height: 36f,
			width: -1f,
			variant: ScreenVariant.Accent
		);
		printBtn.GetComponent<LayoutElement>().flexibleWidth = 1f;

		return page;
	}

	/// <summary>
	/// Re-filters the recipe list live as the search text changes.
	/// </summary>
	private void OnSearchChanged(string text) {
		_searchQuery = text ?? string.Empty;
		if (_mode == FabricatorScreenMode.Browse) {
			ApplyBrowseFilter(resetScroll: true);
		}
	}

	/// <summary>
	/// Applies the submitted search query and opens the Detail page directly when exactly one recipe matches.
	/// </summary>
	private void OnSearchSubmitted(string text) {
		_searchQuery = text ?? string.Empty;
		if (_mode == FabricatorScreenMode.Browse) {
			ApplyBrowseFilter(resetScroll: true);
			if (_filteredRecipes.Count == 1) {
				OpenDetail(_filteredRecipes[0]);
			}
		}
	}

	/// <summary>
	/// Toggles between showing all recipes and only recipes currently stocked with required reagents.
	/// </summary>
	private void ToggleCraftableOnly() {
		_craftableOnly = !_craftableOnly;
		UpdateCraftableToggleVisual();
		ApplyBrowseFilter(resetScroll: true);
	}

	/// <summary>
	/// Updates the craftable filter button's label and colour variant to reflect <see cref="_craftableOnly"/>.
	/// </summary>
	private void UpdateCraftableToggleVisual() {
		ScreenButtonBuilder.SetLabel(_craftableToggleBtn, _craftableOnly ? "Ready" : "All");
		ScreenButtonBuilder.SetVariant(_craftableToggleBtn, _craftableOnly ? ScreenVariant.Success : ScreenVariant.Neutral);
	}

	/// <summary>
	/// Filters and ranks <see cref="_allRecipes"/> and binds the visible pooled rows.
	/// </summary>
	private void ApplyBrowseFilter(bool resetScroll) {
		FabricatorRecipeQuery.FilterAndRank(_allRecipes, _searchQuery, _craftableOnly, _filteredRecipes);

		bool isEmpty = _filteredRecipes.Count == 0;
		if (_browseEmptyLabel.gameObject.activeSelf != isEmpty) {
			_browseEmptyLabel.gameObject.SetActive(isEmpty);
		}

		for (int i = 0; i < _filteredRecipes.Count; i++) {
			RecipeRow row = GetOrCreateRecipeRow(i);
			FabricatorRecipeEntry entry = _filteredRecipes[i];
			bool isCurrent = entry.PrefabHash == _activeRecipeHash;
			bool hashChanged = !row.IsBound || row.BoundEntry.PrefabHash != entry.PrefabHash;

			if (hashChanged) {
				row.NameLabel.text = entry.DisplayName;
				_prefabByHash.TryGetValue(entry.PrefabHash, out DynamicThing prefab);
				Sprite thumb = prefab != null ? prefab.Thumbnail : null;
				ScreenListBuilder.SetItemIcon(row.Button, thumb);
			}

			bool currentChanged = !row.IsBound || row.BoundIsCurrent != isCurrent;
			if (currentChanged) {
				row.BoundIsCurrent = isCurrent;
				ScreenListBuilder.SetItemSelected(row.Button, isCurrent);
			}

			if (currentChanged || row.BoundEntry.Craftable != entry.Craftable) {
				row.NameLabel.color = isCurrent
					? ScreenTheme.TextDark
					: (entry.Craftable ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted);
			}

			row.BoundEntry = entry;
			row.IsBound = true;
			if (!row.Root.activeSelf) {
				row.Root.SetActive(true);
			}
		}

		for (int i = _filteredRecipes.Count; i < _recipeRowPool.Count; i++) {
			if (_recipeRowPool[i].Root.activeSelf) {
				_recipeRowPool[i].Root.SetActive(false);
			}
		}

		if (resetScroll && _browseScroll != null) {
			_browseScroll.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>
	/// Switches to the Detail sub-page for <paramref name="entry"/> and asks the manager to populate live reagents.
	/// </summary>
	private void OpenDetail(FabricatorRecipeEntry entry) {
		_detailPrefabHash = entry.PrefabHash;
		SetMode(FabricatorScreenMode.Detail);
		if (_detailReagentScroll != null) {
			_detailReagentScroll.verticalNormalizedPosition = 1f;
		}
		_prefabByHash.TryGetValue(_detailPrefabHash, out DynamicThing selectedPrefab);
		OnDetailOpened?.Invoke(selectedPrefab);
	}

	/// <summary>
	/// Returns from the Detail sub-page to the filtered Browse recipe list.
	/// </summary>
	private void ReturnToBrowse() {
		SetMode(FabricatorScreenMode.Browse);
		ApplyBrowseFilter(resetScroll: false);
	}

	/// <summary>
	/// Forwards the selected recipe prefab to the manager when the Detail Print button is clicked.
	/// </summary>
	private void OnPrintClicked() {
		if (_prefabByHash.TryGetValue(_detailPrefabHash, out DynamicThing prefab) && prefab != null) {
			_onPrintRecipe?.Invoke(prefab);
		}
	}

	/// <summary>
	/// Returns a pooled Browse recipe row at <paramref name="index"/>, creating one if needed.
	/// </summary>
	private RecipeRow GetOrCreateRecipeRow(int index) {
		if (index < _recipeRowPool.Count) {
			return _recipeRowPool[index];
		}

		RecipeRow row = new();
		Button btn = ScreenListBuilder.CreateItem(
			_browseListContent,
			string.Empty,
			(Sprite)null,
			() => OpenDetail(row.BoundEntry),
			selected: false,
			height: 38f,
			iconColor: Color.white
		);

		TextMeshProUGUI nameLbl = btn.GetComponentInChildren<TextMeshProUGUI>();
		if (nameLbl != null) {
			nameLbl.enableWordWrapping = true;
			nameLbl.enableAutoSizing = true;
			nameLbl.fontSizeMin = 10.5f;
			nameLbl.fontSizeMax = 13.5f;
			nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		}

		row.Root = btn.gameObject;
		row.Button = btn;
		row.NameLabel = nameLbl;

		_recipeRowPool.Add(row);
		return row;
	}

	/// <summary>
	/// Returns a pooled Detail reagent requirement row at <paramref name="index"/>, creating one if needed.
	/// </summary>
	private ReagentRow GetOrCreateReagentRow(int index) {
		if (index < _reagentRowPool.Count) {
			return _reagentRowPool[index];
		}

		var (labelText, valueText) = ScreenDisplayBuilder.CreateMetricRow(
			_detailReagentContent,
			string.Empty,
			string.Empty,
			height: 24f
		);
		labelText.fontSize = 14f;
		valueText.fontSize = 14f;

		ReagentRow row = new() {
			Root = labelText.transform.parent.gameObject,
			NameLabel = labelText,
			AmountLabel = valueText
		};
		_reagentRowPool.Add(row);
		return row;
	}
}
