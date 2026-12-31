// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Reagents;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Idle Console page for a survival fabricator: centred item icon, bold auto-sized name,
/// material status line, and Recipes / Print buttons.
/// </summary>
internal sealed class FabricatorIdlePage {
	private readonly FabricatorIdleWidgets _widgets;
	private readonly List<FabricatorReagentLine> _reagentBuffer = new();
	private readonly List<FabricatorReagentLine> _loadedBuffer = new();
	private readonly StringBuilder _costBuilder = new(64);

	private int _lastProductHash = int.MinValue;
	private bool _lastCanPrint;
	private bool _lastStocked;
	private bool _printBound;
	private string _lastQuantityLabel;

	/// <summary>Constructs the Idle page under <paramref name="parent"/>.</summary>
	public FabricatorIdlePage(
		Transform parent,
		Action onOpenBrowse,
		Action onPrevRecipe,
		Action onNextRecipe,
		Action onPrint,
		Action onCycleQuantity,
		Action onOpenMaterials = null
	) {
		_widgets = FabricatorStatusLayouts.BuildIdle(parent, onOpenBrowse, onPrevRecipe, onNextRecipe, onPrint, onCycleQuantity, onOpenMaterials);
	}

	/// <summary>Shows or hides the Idle page root.</summary>
	public void SetActive(bool active) => _widgets.Root.SetActive(active);

	/// <summary>
	/// Refreshes the Idle screen from <paramref name="fabricator"/>'s loaded reagents, current recipe, and stock,
	/// skipping unchanged fields to avoid unnecessary TMP mesh rebuilds.
	/// </summary>
	public void Refresh(SimpleFabricatorBase fabricator, string quantityLabel) {
		if (fabricator == null) {
			return;
		}

		RefreshLoadedStock(fabricator);

		DynamicThing product = fabricator.GetProduct(fabricator.CurrentIndex) ?? fabricator.CurrentProduct;
		UpdateProductHeader(product);

		string costText = ResolveIdleStatus(fabricator, product, out bool canQuickPrint, out bool isStocked, out Color costColor);
		UiPrimitives.SetTextIfChanged(_widgets.CostLabel, costText);
		_widgets.CostLabel.color = costColor;
		UpdatePrintButtons(canQuickPrint, isStocked);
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

	/// <summary>Refreshes the top at-a-glance loaded-reagents strip from <paramref name="fabricator"/>'s mixture.</summary>
	private void RefreshLoadedStock(SimpleFabricatorBase fabricator) {
		if (_widgets.StockLabel == null) {
			return;
		}
		FabricatorReagentHelper.CollectLoadedReagents(fabricator.ReagentMixture, _loadedBuffer);
		string stockText = FabricatorRecipeQuery.FormatLoadedSummary(_loadedBuffer, maxItems: 4);
		UiPrimitives.SetTextIfChanged(_widgets.StockLabel, stockText);
		_widgets.StockLabel.color = _loadedBuffer.Count > 0 ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	/// <summary>Updates the recipe name and preview thumbnail when the selected product hash changes.</summary>
	private void UpdateProductHeader(DynamicThing product) {
		int productHash = product != null ? product.PrefabHash : 0;
		if (productHash == _lastProductHash) {
			return;
		}
		_lastProductHash = productHash;
		if (product != null) {
			_widgets.RecipeName.text = FabricatorReagentHelper.GetDisplayName(product);
			FabricatorUiHelpers.SetThumbnail(_widgets.PreviewIcon, product.Thumbnail);
		} else {
			_widgets.RecipeName.text = "No Recipe";
			FabricatorUiHelpers.SetThumbnail(_widgets.PreviewIcon, null);
		}
	}

	/// <summary>Computes the Idle status text, colour, and print readiness flags.</summary>
	private string ResolveIdleStatus(
		SimpleFabricatorBase fabricator,
		DynamicThing product,
		out bool canQuickPrint,
		out bool isStocked,
		out Color costColor
	) {
		canQuickPrint = false;
		isStocked = false;
		costColor = ScreenTheme.TextMuted;

		if (fabricator.Error != 0) {
			costColor = ScreenTheme.VariantDanger;
			return "Fault";
		}
		if (fabricator.IsLocked) {
			costColor = ScreenTheme.VariantWarning;
			return "Locked";
		}
		if (product == null) {
			return "Select a recipe";
		}

		return EvaluateRecipeStatus(fabricator, product, out canQuickPrint, out isStocked, out costColor);
	}

	/// <summary>Evaluates reagent stock and quick-print eligibility for a selected recipe product.</summary>
	private string EvaluateRecipeStatus(
		SimpleFabricatorBase fabricator,
		DynamicThing product,
		out bool canQuickPrint,
		out bool isStocked,
		out Color costColor
	) {
		Recipe recipe = fabricator.GetRecipeSafe(product);
		ReagentMixture mixture = fabricator.ReagentMixture;
		bool hasRecipe = !recipe.IsNaN();
		isStocked = hasRecipe && mixture != null && mixture.Contains(recipe);
		canQuickPrint = hasRecipe && fabricator.OnOff && fabricator.Powered && fabricator.Activate == 0 && !fabricator.IsBusy();

		FabricatorReagentHelper.CollectRecipeReagents(recipe, mixture, _reagentBuffer);
		costColor = isStocked ? ScreenTheme.TextMuted : ScreenTheme.VariantWarning;
		return FabricatorReagentHelper.FormatIdleMaterialStatus(_reagentBuffer, _costBuilder, isStocked);
	}

	/// <summary>Updates the Print and Quantity button interactability and variants only when state changes.</summary>
	private void UpdatePrintButtons(bool canQuickPrint, bool isStocked) {
		if (_printBound && canQuickPrint == _lastCanPrint && isStocked == _lastStocked) {
			return;
		}
		_printBound = true;
		_lastCanPrint = canQuickPrint;
		_lastStocked = isStocked;

		ScreenVariant printVariant = (canQuickPrint && isStocked) ? ScreenVariant.Accent : ScreenVariant.Neutral;
		if (_widgets.PrintButton != null) {
			_widgets.PrintButton.interactable = canQuickPrint;
			ScreenButtonBuilder.SetVariant(_widgets.PrintButton, printVariant);
		}
		if (_widgets.QuantityButton != null) {
			_widgets.QuantityButton.interactable = canQuickPrint;
			ScreenButtonBuilder.SetVariant(_widgets.QuantityButton, ScreenVariant.Neutral);
		}
	}
}

/// <summary>
/// Live Printing Console page for a survival fabricator: top warning strip (when waiting for materials),
/// centred item preview, shortfall readout, <see cref="ScreenGauge"/> progress bar, and Stop / Cancel button.
/// </summary>
internal sealed class FabricatorPrintingPage {
	private readonly FabricatorPrintingWidgets _widgets;
	private readonly List<FabricatorReagentLine> _reagentBuffer = new();
	private readonly StringBuilder _costBuilder = new(64);

	private float _smoothedProgress;
	private int _lastPercent = -1;
	private int _lastProductHash = int.MinValue;
	private bool _lastWaiting;
	private bool _waitingBound;

	/// <summary>Constructs the Printing page under <paramref name="parent"/>.</summary>
	public FabricatorPrintingPage(Transform parent, Action onStopPrint) {
		_widgets = FabricatorStatusLayouts.BuildPrinting(parent, onStopPrint);
	}

	/// <summary>Shows or hides the Printing page root.</summary>
	public void SetActive(bool active) => _widgets.Root.SetActive(active);

	/// <summary>Resets cached progress and banner state when entering Printing mode.</summary>
	public void ResetProgressCache() {
		_smoothedProgress = 0f;
		_lastPercent = -1;
		_lastProductHash = int.MinValue;
		_waitingBound = false;
	}

	/// <summary>
	/// Refreshes the live Printing progress screen from <paramref name="fabricator"/>'s active job,
	/// or displays a missing-materials error while armed for continuous auto-print.
	/// </summary>
	public void Refresh(SimpleFabricatorBase fabricator, bool waitingForMaterials) {
		if (fabricator == null) {
			return;
		}

		DynamicThing product = fabricator.CurrentProduct;
		UpdateProductHeader(product);
		ApplyWaitingLayout(waitingForMaterials);

		if (waitingForMaterials) {
			RefreshWaitingStatus(fabricator, product);
			return;
		}

		RefreshActiveGauge(fabricator);
	}

	/// <summary>Updates the printing item name and thumbnail when the product hash changes.</summary>
	private void UpdateProductHeader(DynamicThing product) {
		int productHash = product != null ? product.PrefabHash : 0;
		if (productHash == _lastProductHash) {
			return;
		}
		_lastProductHash = productHash;
		if (product != null) {
			_widgets.ItemName.text = FabricatorReagentHelper.GetDisplayName(product);
			FabricatorUiHelpers.SetThumbnail(_widgets.ItemIcon, product.Thumbnail);
		} else {
			_widgets.ItemName.text = "Printing";
			FabricatorUiHelpers.SetThumbnail(_widgets.ItemIcon, null);
		}
	}

	/// <summary>Toggles between waiting-for-materials banner mode and active progress gauge mode.</summary>
	private void ApplyWaitingLayout(bool waitingForMaterials) {
		if (_waitingBound && waitingForMaterials == _lastWaiting) {
			return;
		}
		_waitingBound = true;
		_lastWaiting = waitingForMaterials;
		_widgets.WarningBanner.SetActive(waitingForMaterials);
		_widgets.StatusLabel.gameObject.SetActive(waitingForMaterials);
		_widgets.Gauge.gameObject.SetActive(!waitingForMaterials);
		ScreenButtonBuilder.SetLabel(_widgets.StopButton, waitingForMaterials ? "Cancel" : "Stop");
		ScreenButtonBuilder.SetVariant(_widgets.StopButton, waitingForMaterials ? ScreenVariant.Neutral : ScreenVariant.Danger);
	}

	/// <summary>Updates the missing-materials shortfall label and resets gauge smoothing.</summary>
	private void RefreshWaitingStatus(SimpleFabricatorBase fabricator, DynamicThing product) {
		string statusText = "Waiting for materials";
		if (product != null) {
			Recipe recipe = fabricator.GetRecipeSafe(product);
			FabricatorReagentHelper.CollectRecipeReagents(recipe, fabricator.ReagentMixture, _reagentBuffer);
			string shortfall = FabricatorReagentHelper.FormatIdleMaterialStatus(_reagentBuffer, _costBuilder, stocked: false);
			if (!string.IsNullOrEmpty(shortfall)) {
				statusText = shortfall;
			}
		}
		UiPrimitives.SetTextIfChanged(_widgets.StatusLabel, statusText);
		_smoothedProgress = 0f;
		_lastPercent = -1;
	}

	/// <summary>Smooths and renders the fabrication progress bar and percentage readout.</summary>
	private void RefreshActiveGauge(SimpleFabricatorBase fabricator) {
		float pct = Mathf.Clamp01(fabricator.Processing / 100f);
		float blend = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
		_smoothedProgress = Mathf.Lerp(_smoothedProgress, pct, blend);
		if (pct <= 0.01f || pct >= 0.99f) {
			_smoothedProgress = pct;
		}

		_widgets.Gauge.SetValue(_smoothedProgress);

		int pctInt = Mathf.RoundToInt(pct * 100f);
		if (pctInt != _lastPercent && _widgets.Gauge.Label != null) {
			_lastPercent = pctInt;
			_widgets.Gauge.Label.text = $"{pctInt}%";
		}
	}
}
