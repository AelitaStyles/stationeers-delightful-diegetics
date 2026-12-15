// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Reagents;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Fabricators;

/// <summary>Idle, printing, and missing-materials status view partial for <see cref="FabricatorScreenView"/>.</summary>
internal sealed partial class FabricatorScreenView {
	/// <summary>
	/// Refreshes the Idle screen from <paramref name="fabricator"/>'s current recipe and stock,
	/// skipping unchanged fields to avoid unnecessary TMP mesh rebuilds.
	/// </summary>
	public void RefreshIdle(SimpleFabricatorBase fabricator) {
		if (!IsValid || fabricator == null) return;

		DynamicThing product = fabricator.CurrentProduct;
		int productHash = product != null ? product.PrefabHash : 0;
		if (productHash != _lastIdleProductHash) {
			_lastIdleProductHash = productHash;
			if (product != null) {
				_idleRecipeName.text = product.DisplayName;
				SetThumbnail(_idlePreviewIcon, product.Thumbnail);
			} else {
				_idleRecipeName.text = "No Recipe";
				SetThumbnail(_idlePreviewIcon, null);
			}
		}

		bool canQuickPrint = false;
		bool isStocked = false;
		Color costColor = ScreenTheme.TextMuted;
		string costText;

		if (fabricator.Error != 0) {
			costText = "Fault";
			costColor = ScreenTheme.VariantDanger;
		} else if (fabricator.IsLocked) {
			costText = "Locked";
			costColor = ScreenTheme.VariantWarning;
		} else if (product == null) {
			CollectLoadedReagents(fabricator.ReagentMixture, _reagentBuffer);
			costText = FabricatorRecipeQuery.FormatLoadedSummary(_reagentBuffer, 2);
		} else {
			Recipe recipe = fabricator.GetRecipeSafe(product);
			ReagentMixture mixture = fabricator.ReagentMixture;
			bool hasRecipe = !recipe.IsNaN();
			isStocked = hasRecipe && mixture != null && mixture.Contains(recipe);
			canQuickPrint = hasRecipe && fabricator.OnOff && fabricator.Powered && fabricator.Activate == 0 && !fabricator.IsBusy();

			CollectRecipeReagents(recipe, mixture, _reagentBuffer);
			costText = FormatIdleMaterialStatus(isStocked);
			costColor = isStocked ? ScreenTheme.TextMuted : ScreenTheme.VariantWarning;
		}

		UiPrimitives.SetTextIfChanged(_idleCostLabel, costText);
		_idleCostLabel.color = costColor;

		if (_idlePrintButton != null && (!_idlePrintBound || canQuickPrint != _lastIdleCanPrint || isStocked != _lastIdleStocked)) {
			_idlePrintBound = true;
			_lastIdleCanPrint = canQuickPrint;
			_lastIdleStocked = isStocked;
			_idlePrintButton.interactable = canQuickPrint;
			ScreenButtonBuilder.SetVariant(_idlePrintButton, (canQuickPrint && isStocked) ? ScreenVariant.Accent : ScreenVariant.Neutral);
		}
	}

	/// <summary>
	/// Refreshes the live Printing progress screen from <paramref name="fabricator"/>'s active job,
	/// or displays a missing-materials error while armed for continuous auto-print.
	/// </summary>
	public void RefreshPrinting(SimpleFabricatorBase fabricator, bool waitingForMaterials) {
		if (!IsValid || fabricator == null) return;

		DynamicThing product = fabricator.CurrentProduct;
		int productHash = product != null ? product.PrefabHash : 0;
		if (productHash != _lastPrintProductHash) {
			_lastPrintProductHash = productHash;
			if (product != null) {
				_printItemName.text = product.DisplayName;
				SetThumbnail(_printIcon, product.Thumbnail);
			} else {
				_printItemName.text = "Printing";
				SetThumbnail(_printIcon, null);
			}
		}

		if (!_printWaitingBound || waitingForMaterials != _lastPrintWaiting) {
			_printWaitingBound = true;
			_lastPrintWaiting = waitingForMaterials;
			if (_printWarningBanner != null) {
				_printWarningBanner.SetActive(waitingForMaterials);
			}
			if (_printStatusLabel != null) {
				_printStatusLabel.gameObject.SetActive(waitingForMaterials);
			}
			if (_printGauge != null) {
				_printGauge.gameObject.SetActive(!waitingForMaterials);
			}
			if (_printStopButton != null) {
				ScreenButtonBuilder.SetLabel(_printStopButton, waitingForMaterials ? "Cancel" : "Stop");
				ScreenButtonBuilder.SetVariant(_printStopButton, waitingForMaterials ? ScreenVariant.Neutral : ScreenVariant.Danger);
			}
		}

		if (waitingForMaterials) {
			string statusText = "Waiting for materials";
			if (product != null) {
				Recipe recipe = fabricator.GetRecipeSafe(product);
				CollectRecipeReagents(recipe, fabricator.ReagentMixture, _reagentBuffer);
				string shortfall = FormatIdleMaterialStatus(stocked: false);
				if (!string.IsNullOrEmpty(shortfall)) {
					statusText = shortfall;
				}
			}
			UiPrimitives.SetTextIfChanged(_printStatusLabel, statusText);

			_smoothedProgress = 0f;
			_lastPrintPercent = -1;
			return;
		}

		float pct = Mathf.Clamp01(fabricator.Processing / 100f);
		float blend = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
		_smoothedProgress = Mathf.Lerp(_smoothedProgress, pct, blend);
		if (pct <= 0.01f || pct >= 0.99f) {
			_smoothedProgress = pct;
		}

		_printGauge.SetValue(_smoothedProgress);

		int pctInt = Mathf.RoundToInt(pct * 100f);
		if (pctInt != _lastPrintPercent && _printGauge.Label != null) {
			_lastPrintPercent = pctInt;
			_printGauge.Label.text = $"{pctInt}%";
		}
	}

	/// <summary>
	/// Formats either the concise recipe cost (when stocked) or the missing material shortfall.
	/// </summary>
	private string FormatIdleMaterialStatus(bool stocked) {
		if (_reagentBuffer.Count == 0) {
			return string.Empty;
		}

		_costBuilder.Clear();
		if (stocked) {
			int shown = Math.Min(_reagentBuffer.Count, 2);
			for (int i = 0; i < shown; i++) {
				if (i > 0) _costBuilder.Append(", ");
				FabricatorReagentLine line = _reagentBuffer[i];
				_costBuilder.Append(FabricatorRecipeQuery.FormatAmount(line.Need, line.Unit));
				_costBuilder.Append(' ');
				_costBuilder.Append(line.ShortName);
			}
			if (_reagentBuffer.Count > shown) {
				_costBuilder.Append(" +");
				_costBuilder.Append(_reagentBuffer.Count - shown);
			}
			return _costBuilder.ToString();
		}

		_costBuilder.Append("Need ");
		int missingShown = 0;
		int missingExtra = 0;
		for (int i = 0; i < _reagentBuffer.Count; i++) {
			FabricatorReagentLine line = _reagentBuffer[i];
			if (line.IsSatisfied) continue;
			if (missingShown < 2) {
				if (missingShown > 0) _costBuilder.Append(", ");
				double deficit = Math.Max(0.0, line.Need - line.Have);
				_costBuilder.Append(FabricatorRecipeQuery.FormatAmount(deficit, line.Unit));
				_costBuilder.Append(' ');
				_costBuilder.Append(line.ShortName);
				missingShown++;
			} else {
				missingExtra++;
			}
		}
		if (missingExtra > 0) {
			_costBuilder.Append(" +");
			_costBuilder.Append(missingExtra);
		}
		return _costBuilder.ToString();
	}

	/// <summary>
	/// Builds the Idle Console page: centred item icon, bold auto-sized name, material line, and Recipes / Print buttons.
	/// </summary>
	private GameObject BuildIdleView(
		Transform parent,
		out Image previewIcon,
		out TextMeshProUGUI recipeName,
		out TextMeshProUGUI costLabel,
		out Button quickPrintButton
	) {
		GameObject page = ScreenBuilder.CreatePage(parent, "IdlePage", spacing: 6f);

		GameObject hero = ScreenBuilder.CreateColumn(page.transform, "Hero", spacing: 4f);
		VerticalLayoutGroup heroVlg = hero.GetComponent<VerticalLayoutGroup>();
		heroVlg.childAlignment = TextAnchor.MiddleCenter;
		heroVlg.childForceExpandHeight = false;

		GameObject iconWrap = UiPrimitives.CreateChild(hero.transform, "IconWrap", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(iconWrap.GetComponent<LayoutElement>(), 82f, flexibleWidth: 1f);
		previewIcon = CreateThumbnailImage(iconWrap.transform, "PreviewIcon", 78f);

		recipeName = UiPrimitives.CreateLabel(hero.transform, "No Recipe", 20f, ScreenTheme.TextPrimary, FontStyles.Bold);
		recipeName.alignment = TextAlignmentOptions.Center;
		recipeName.enableWordWrapping = true;
		recipeName.enableAutoSizing = true;
		recipeName.fontSizeMin = 14f;
		recipeName.fontSizeMax = 20f;
		recipeName.overflowMode = TextOverflowModes.Ellipsis;
		recipeName.raycastTarget = false;
		LayoutElement nameLe = recipeName.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.minHeight = 24f;
		nameLe.preferredHeight = 44f;

		costLabel = UiPrimitives.CreateLabel(hero.transform, "Empty", 14f, ScreenTheme.TextMuted, FontStyles.Bold);
		costLabel.alignment = TextAlignmentOptions.Center;
		costLabel.enableWordWrapping = false;
		costLabel.overflowMode = TextOverflowModes.Ellipsis;
		costLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(costLabel.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		GameObject actionBar = ScreenBuilder.CreateRow(page.transform, "ActionBar", height: 36f, spacing: 6f);
		Button browseBtn = ScreenButtonBuilder.Create(
			actionBar.transform,
			"Recipes",
			() => _onOpenBrowse?.Invoke(),
			height: 36f,
			width: -1f,
			variant: ScreenVariant.Neutral
		);
		browseBtn.GetComponent<LayoutElement>().flexibleWidth = 1f;

		quickPrintButton = ScreenButtonBuilder.Create(
			actionBar.transform,
			"Print",
			() => _onQuickPrint?.Invoke(),
			height: 36f,
			width: -1f,
			variant: ScreenVariant.Neutral
		);
		quickPrintButton.GetComponent<LayoutElement>().flexibleWidth = 1f;
		quickPrintButton.interactable = false;

		return page;
	}

	/// <summary>
	/// Builds the live Printing Console page: top warning strip (when waiting for materials),
	/// centred item preview, shortfall readout, <see cref="ScreenGauge"/> progress bar (when active),
	/// and a Stop / Cancel button.
	/// </summary>
	private GameObject BuildPrintingView(
		Transform parent,
		out GameObject warningBanner,
		out Image itemIcon,
		out TextMeshProUGUI itemName,
		out TextMeshProUGUI statusLabel,
		out ScreenGauge gauge,
		out Button stopButton
	) {
		GameObject page = ScreenBuilder.CreatePage(parent, "PrintingPage", spacing: 6f);

		var (bannerBg, bannerText) = ScreenDisplayBuilder.CreateStatusBadge(
			page.transform,
			"MISSING MATERIALS",
			ScreenVariant.Warning,
			height: 26f,
			width: -1f
		);
		bannerBg.gameObject.name = "MissingMaterialsBanner";
		LayoutElement bannerLe = bannerBg.GetComponent<LayoutElement>();
		bannerLe.flexibleWidth = 1f;
		bannerText.fontSize = 13f;
		warningBanner = bannerBg.gameObject;
		warningBanner.SetActive(false);

		GameObject hero = ScreenBuilder.CreateColumn(page.transform, "PrintHero", spacing: 4f);
		VerticalLayoutGroup heroVlg = hero.GetComponent<VerticalLayoutGroup>();
		heroVlg.childAlignment = TextAnchor.MiddleCenter;
		heroVlg.childForceExpandHeight = false;

		GameObject iconWrap = UiPrimitives.CreateChild(hero.transform, "PrintIconWrap", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedHeight(iconWrap.GetComponent<LayoutElement>(), 66f, flexibleWidth: 1f);
		itemIcon = CreateThumbnailImage(iconWrap.transform, "PrintIcon", 62f);

		itemName = UiPrimitives.CreateLabel(hero.transform, string.Empty, 18f, ScreenTheme.TextPrimary, FontStyles.Bold);
		itemName.alignment = TextAlignmentOptions.Center;
		itemName.enableWordWrapping = true;
		itemName.enableAutoSizing = true;
		itemName.fontSizeMin = 13f;
		itemName.fontSizeMax = 18f;
		itemName.overflowMode = TextOverflowModes.Ellipsis;
		itemName.raycastTarget = false;
		LayoutElement nameLe = itemName.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.minHeight = 20f;
		nameLe.preferredHeight = 38f;

		statusLabel = UiPrimitives.CreateLabel(hero.transform, string.Empty, 14f, ScreenTheme.VariantWarning, FontStyles.Bold);
		statusLabel.alignment = TextAlignmentOptions.Center;
		statusLabel.enableWordWrapping = true;
		statusLabel.enableAutoSizing = true;
		statusLabel.fontSizeMin = 11f;
		statusLabel.fontSizeMax = 14f;
		statusLabel.overflowMode = TextOverflowModes.Ellipsis;
		statusLabel.raycastTarget = false;
		LayoutElement statusLe = statusLabel.gameObject.AddComponent<LayoutElement>();
		statusLe.flexibleWidth = 1f;
		statusLe.minHeight = 20f;
		statusLe.preferredHeight = 26f;
		statusLabel.gameObject.SetActive(false);

		gauge = ScreenDisplayBuilder.CreateGauge(
			page.transform,
			initialValue: 0f,
			variant: ScreenVariant.Accent,
			vertical: false,
			thickness: 28f,
			initialLabel: "0%"
		);
		if (gauge.Label != null) {
			gauge.Label.fontSize = 14f;
		}

		GameObject actionBar = ScreenBuilder.CreateRow(page.transform, "PrintActionBar", height: 34f, spacing: 6f);
		stopButton = ScreenButtonBuilder.Create(
			actionBar.transform,
			"Stop",
			() => _onStopPrint?.Invoke(),
			height: 34f,
			width: -1f,
			variant: ScreenVariant.Danger
		);
		stopButton.GetComponent<LayoutElement>().flexibleWidth = 1f;

		return page;
	}
}
