// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Scrollable Console page listing all loaded reagents currently inside a survival
/// <see cref="SimpleFabricatorBase"/> printer, opened from the Idle screen's materials icon button.
/// </summary>
internal sealed class FabricatorMaterialsPage {
	private readonly FabricatorMaterialsWidgets _widgets;
	private readonly List<FabricatorReagentLine> _reagentBuffer = new();
	private readonly StringBuilder _sigBuilder = new(128);

	private string _lastSignature = string.Empty;

	/// <summary>Constructs the Materials page under <paramref name="parent"/>.</summary>
	public FabricatorMaterialsPage(Transform parent, Action onClose) {
		_widgets = FabricatorMaterialsLayout.Build(parent, onClose);
	}

	/// <summary>Shows or hides the Materials page root.</summary>
	public void SetActive(bool active) => _widgets.Root.SetActive(active);

	/// <summary>Resets scroll position and cached signature when opening the page.</summary>
	public void ResetView() {
		_lastSignature = string.Empty;
		if (_widgets.ScrollRect != null) {
			_widgets.ScrollRect.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Refreshes the scrollable reagent rows from <paramref name="fabricator"/>'s current mixture.</summary>
	public void Refresh(SimpleFabricatorBase fabricator) {
		if (fabricator == null) {
			return;
		}

		FabricatorReagentHelper.CollectLoadedReagents(fabricator.ReagentMixture, _reagentBuffer);
		string sig = BuildSignature();
		if (string.Equals(sig, _lastSignature, StringComparison.Ordinal)) {
			return;
		}
		_lastSignature = sig;

		FabricatorMaterialsLayout.RebuildRows(_widgets.ListContent, _reagentBuffer);
	}

	private string BuildSignature() {
		_sigBuilder.Clear();
		for (int i = 0; i < _reagentBuffer.Count; i++) {
			FabricatorReagentLine line = _reagentBuffer[i];
			_sigBuilder.Append(line.Name);
			_sigBuilder.Append('=');
			_sigBuilder.Append(FabricatorRecipeQuery.FormatAmount(line.Have, line.Unit));
			_sigBuilder.Append('|');
		}
		return _sigBuilder.ToString();
	}
}

/// <summary>Built widget references for <see cref="FabricatorMaterialsPage"/>.</summary>
internal readonly struct FabricatorMaterialsWidgets {
	public readonly GameObject Root;
	public readonly ScrollRect ScrollRect;
	public readonly RectTransform ListContent;

	public FabricatorMaterialsWidgets(GameObject root, ScrollRect scrollRect, RectTransform listContent) {
		Root = root;
		ScrollRect = scrollRect;
		ListContent = listContent;
	}
}

/// <summary>Builds the compact shipping-pallet icon button for opening the loaded-materials view.</summary>
internal static class FabricatorMaterialsIconButton {
	/// <summary>Creates the compact square shipping-pallet icon button that opens the loaded-materials list.</summary>
	public static void Build(Transform parent, Action onOpenMaterials) {
		Button btn = ScreenButtonBuilder.Create(
			parent, string.Empty, () => onOpenMaterials?.Invoke(), height: 34f, width: 34f, variant: ScreenVariant.Neutral
		);
		btn.gameObject.name = "Btn_Materials";

		GameObject iconGo = UiPrimitives.CreateChild(btn.transform, "PalletIcon", typeof(RectTransform), typeof(Image));
		RectTransform rt = iconGo.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.anchoredPosition = Vector2.zero;
		rt.sizeDelta = new Vector2(20f, 20f);

		Image img = iconGo.GetComponent<Image>();
		img.sprite = Hud.VisorIconSprites.ShippingPallet;
		img.color = ScreenTheme.TextPrimary;
		img.preserveAspect = true;
		img.raycastTarget = false;
	}
}

/// <summary>Builds and populates uGUI rows for <see cref="FabricatorMaterialsPage"/>.</summary>
internal static class FabricatorMaterialsLayout {

	/// <summary>Constructs the Materials header and scrollable list under <paramref name="parent"/>.</summary>
	public static FabricatorMaterialsWidgets Build(Transform parent, Action onClose) {
		GameObject root = ScreenBuilder.CreatePage(parent, "MaterialsPage", spacing: 5f);

		GameObject header = ScreenBuilder.CreateRow(root.transform, "MaterialsHeader", height: 28f, spacing: 6f);
		TextMeshProUGUI title = UiPrimitives.CreateLabel(header.transform, "MATERIALS", 14f, ScreenTheme.TextPrimary, FontStyles.Bold);
		title.enableWordWrapping = false;
		LayoutElement titleLe = title.gameObject.AddComponent<LayoutElement>();
		titleLe.flexibleWidth = 1f;
		titleLe.preferredWidth = 0f;

		ScreenButtonBuilder.Create(header.transform, "Back", onClose, height: 28f, width: 58f, variant: ScreenVariant.Neutral);

		(ScrollRect scrollRect, RectTransform listContent, _, _) = ScreenListBuilder.Create(
			root.transform, showStepButtons: true, itemSpacing: 3f);
		root.SetActive(false);
		return new FabricatorMaterialsWidgets(root, scrollRect, listContent);
	}

	/// <summary>Replaces all reagent rows inside <paramref name="listContent"/> from <paramref name="reagents"/>.</summary>
	public static void RebuildRows(RectTransform listContent, List<FabricatorReagentLine> reagents) {
		for (int i = listContent.childCount - 1; i >= 0; i--) {
			Object.Destroy(listContent.GetChild(i).gameObject);
		}

		if (reagents.Count == 0) {
			TextMeshProUGUI empty = UiPrimitives.CreateLabel(listContent, "Empty", 13f, ScreenTheme.TextMuted);
			empty.alignment = TextAlignmentOptions.Center;
			empty.raycastTarget = false;
			LayoutElement emptyLe = empty.gameObject.AddComponent<LayoutElement>();
			emptyLe.preferredHeight = 36f;
			emptyLe.flexibleWidth = 1f;
			return;
		}

		for (int i = 0; i < reagents.Count; i++) {
			CreateReagentRow(listContent, reagents[i]);
		}
	}

	private static void CreateReagentRow(RectTransform listContent, FabricatorReagentLine line) {
		GameObject row = ScreenBuilder.CreateRow(listContent, $"Mat_{line.ShortName}", height: 24f, spacing: 6f);
		Image bg = row.AddComponent<Image>();
		bg.color = ScreenTheme.RowFill;
		bg.raycastTarget = false;
		row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(8, 8, 2, 2);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(row.transform, line.Name, 13f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.preferredWidth = 0f;
		nameLe.flexibleWidth = 1f;

		string amountText = FabricatorRecipeQuery.FormatAmount(line.Have, line.Unit);
		TextMeshProUGUI qtyLbl = UiPrimitives.CreateLabel(row.transform, amountText, 13f, ScreenTheme.TextPrimary, FontStyles.Bold);
		qtyLbl.alignment = TextAlignmentOptions.MidlineRight;
		qtyLbl.enableWordWrapping = false;
		qtyLbl.raycastTarget = false;
		LayoutElement qtyLe = qtyLbl.gameObject.AddComponent<LayoutElement>();
		qtyLe.minWidth = 54f;
		qtyLe.preferredWidth = 54f;
		qtyLe.flexibleWidth = 0f;
	}
}
