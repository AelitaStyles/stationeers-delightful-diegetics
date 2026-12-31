// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using DelightfulDiegetics.Cartridges;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Analysers;

/// <summary>UI row widgets for a single gas/liquid species composition bar.</summary>
internal sealed class AnalyserSpeciesRow {
	public GameObject Root;
	public LayoutElement RowLayout;
	public Image IconImage;
	public LayoutElement IconLayout;
	public RectTransform BarFill;
	public TextMeshProUGUI PercentLabel;
}

/// <summary>Holds the mounted monochrome LCD widget references for an <see cref="AnalyserScreenView"/>.</summary>
internal sealed class AnalyserScreenWidgets {
	public GameObject HeaderRow;
	public GameObject PipeTempRow;
	public GameObject Divider;
	public TextMeshProUGUI TopLeftLabel;
	public TextMeshProUGUI TopRightLabel;
	public TextMeshProUGUI PipeTempValue;
	public TextMeshProUGUI PipeSecondaryValue;
	public Button ModeButton;
	public TextMeshProUGUI ModeButtonLabel;
	public TextMeshProUGUI FaultBanner;
	public GameObject BodyContainer;
	public VerticalLayoutGroup BodyLayout;
	public bool IsPortrait;
	public AnalyserSpeciesRow[] SpeciesRows;
	public GameObject PageBar;
	public Button PrevPageButton;
	public Button NextPageButton;
	public TextMeshProUGUI PageLabel;
	public TextMeshProUGUI CableRequiredValue;
	public TextMeshProUGUI CablePotentialValue;
	public RectTransform CableBarFill;
	public TextMeshProUGUI CablePercentLabel;

	/// <summary>Hides all LCD content sections (blank/off state).</summary>
	public void HideAllSections() {
		HeaderRow.SetActive(false);
		if (PipeTempRow != null) PipeTempRow.SetActive(false);
		if (TopRightLabel != null) TopRightLabel.gameObject.SetActive(false);
		if (ModeButton != null) ModeButton.gameObject.SetActive(false);
		Divider.SetActive(false);
		BodyContainer.SetActive(false);
		if (PageBar != null) PageBar.SetActive(false);
		FaultBanner.gameObject.SetActive(false);
	}

	/// <summary>Applies a non-normal pipe status banner and optional header telemetry.</summary>
	public void ApplyPipeFault(PipeTelemetrySnapshot snap) {
		HeaderRow.SetActive(snap.ShowHeader);
		if (PipeTempRow != null) PipeTempRow.SetActive(snap.ShowHeader);
		Divider.SetActive(snap.ShowHeader);
		ApplyPipeHeaderValues(snap, showModeButton: snap.ShowHeader);
		BodyContainer.SetActive(false);
		if (PageBar != null) PageBar.SetActive(false);
		FaultBanner.gameObject.SetActive(true);
		FaultBanner.text = snap.StatusText;
		FaultBanner.enabled = snap.FlashOn;
	}

	/// <summary>Applies normal pipe telemetry and dominant species bars.</summary>
	public void ApplyPipeNormal(PipeTelemetrySnapshot snap, List<RankedPipeSpecies> ranked) {
		HeaderRow.SetActive(true);
		if (PipeTempRow != null) PipeTempRow.SetActive(true);
		Divider.SetActive(true);
		ApplyPipeHeaderValues(snap, showModeButton: true);
		FaultBanner.gameObject.SetActive(false);
		BodyContainer.SetActive(true);

		for (int i = 0; i < SpeciesRows.Length; i++) {
			int speciesIndex = snap.PageStartIndex + i;
			ApplySpeciesRow(SpeciesRows[i], speciesIndex < ranked.Count, ranked, speciesIndex);
		}
		ApplyPipePagination(snap);
	}

	private void ApplyPipePagination(PipeTelemetrySnapshot snap) {
		if (PageBar == null) return;

		bool showPaging = snap.TotalPages > 1;
		PageBar.SetActive(showPaging);
		ApplyCompactRowSizing(showPaging);
		if (!showPaging) return;

		if (PageLabel != null) {
			PageLabel.text = $"{snap.PageIndex + 1}/{snap.TotalPages}";
		}
		if (PrevPageButton != null) {
			PrevPageButton.interactable = snap.PageIndex > 0;
		}
		if (NextPageButton != null) {
			NextPageButton.interactable = snap.PageIndex < snap.TotalPages - 1;
		}
	}

	private void ApplyCompactRowSizing(bool compact) {
		if (SpeciesRows == null || SpeciesRows.Length == 0) return;

		float rowHeight = ResolveSpeciesRowHeight(IsPortrait, compact);
		if (BodyLayout != null) {
			BodyLayout.spacing = compact ? 1f : 2f;
		}

		for (int i = 0; i < SpeciesRows.Length; i++) {
			AnalyserSpeciesRow row = SpeciesRows[i];
			if (row.RowLayout != null) {
				row.RowLayout.minHeight = rowHeight;
				row.RowLayout.preferredHeight = rowHeight;
			}
			if (row.IconLayout != null) {
				row.IconLayout.minWidth = rowHeight;
				row.IconLayout.preferredWidth = rowHeight;
				row.IconLayout.minHeight = rowHeight;
				row.IconLayout.preferredHeight = rowHeight;
			}
		}
	}

	private static float ResolveSpeciesRowHeight(bool isPortrait, bool compact) {
		if (isPortrait) {
			return compact ? 17f : 21f;
		}
		return compact ? 17.5f : 23f;
	}

	/// <summary>Populates pipe header hero, temperature, secondary summary, and mode badge.</summary>
	private void ApplyPipeHeaderValues(PipeTelemetrySnapshot snap, bool showModeButton) {
		TopLeftLabel.text = snap.HeroText;
		if (PipeTempValue != null) {
			PipeTempValue.text = snap.TemperatureText;
		}
		if (PipeSecondaryValue != null) {
			PipeSecondaryValue.text = snap.SecondaryText;
		}
		if (ModeButton != null) {
			ModeButton.gameObject.SetActive(showModeButton);
		}
		if (ModeButtonLabel != null) {
			ModeButtonLabel.text = snap.ModeLabel;
		}
	}

	/// <summary>Applies live cable load telemetry and load bar fill.</summary>
	public void ApplyCableNormal(CableTelemetrySnapshot snap) {
		bool isOverload = snap.Status == CableAnalyserStatus.Overload;
		HeaderRow.SetActive(true);
		Divider.SetActive(true);
		TopLeftLabel.text = snap.ActualText;
		TopRightLabel.gameObject.SetActive(isOverload);
		TopRightLabel.text = isOverload ? "OVERLOAD" : string.Empty;
		FaultBanner.gameObject.SetActive(false);
		BodyContainer.SetActive(true);

		CableRequiredValue.text = snap.RequiredText;
		CablePotentialValue.text = snap.PotentialText;
		CableBarFill.anchorMax = new Vector2(Mathf.Clamp01(snap.LoadRatio), 1f);
		CablePercentLabel.text = snap.PercentText;
	}

	private static void ApplySpeciesRow(
		AnalyserSpeciesRow row,
		bool hasSpecies,
		List<RankedPipeSpecies> ranked,
		int index
	) {
		if (!hasSpecies) {
			row.Root.SetActive(false);
			return;
		}

		RankedPipeSpecies sp = ranked[index];
		row.Root.SetActive(true);
		Sprite icon = OreElementIcons.GetGasSprite(sp.Name);
		row.IconImage.sprite = icon;
		row.IconImage.enabled = icon != null;
		row.PercentLabel.text = sp.ValueText;
		row.BarFill.anchorMax = new Vector2(Mathf.Clamp01(sp.Share), 1f);
	}
}

/// <summary>
/// Builds the monochrome LCD widget hierarchy for portrait and landscape
/// Cable Analyser and Pipe Analyser screens.
/// </summary>
internal static class AnalyserScreenLayout {
	/// <summary>Constructs all monochrome LCD widgets under <paramref name="contentRoot"/>.</summary>
	public static AnalyserScreenWidgets Build(
		Transform contentRoot,
		bool isCable,
		bool isPortrait,
		Action onCycleMode = null,
		Action<int> onStepPage = null
	) {
		AnalyserScreenWidgets widgets = new();
		GameObject root = MonochromeLcdBuilder.CreateSurface(
			contentRoot,
			"MonochromeLcd",
			padding: GetRootPadding(isCable, isPortrait),
			spacing: GetRootSpacing(isCable, isPortrait)
		);

		BuildHeader(root.transform, isCable, isPortrait, onCycleMode, widgets);
		widgets.Divider = MonochromeLcdBuilder.CreateDivider(
			root.transform, "Divider", height: isCable ? 2f : 1.5f);
		widgets.FaultBanner = BuildFaultBanner(root.transform);
		widgets.BodyContainer = BuildBodyContainer(root.transform, isCable, isPortrait);
		widgets.BodyLayout = widgets.BodyContainer.GetComponent<VerticalLayoutGroup>();
		widgets.IsPortrait = isPortrait;

		if (isCable) {
			widgets.SpeciesRows = Array.Empty<AnalyserSpeciesRow>();
			PopulateCableBody(widgets.BodyContainer.transform, isPortrait, widgets);
		} else {
			widgets.SpeciesRows = isPortrait
				? BuildPipeSpeciesRowsPortrait(widgets.BodyContainer.transform)
				: BuildPipeSpeciesRowsLandscape(widgets.BodyContainer.transform);
			AnalyserModeButtonBuilder.BuildPageBar(root.transform, isPortrait, onStepPage, widgets);
		}

		return widgets;
	}

	private static void BuildHeader(
		Transform root,
		bool isCable,
		bool isPortrait,
		Action onCycleMode,
		AnalyserScreenWidgets widgets
	) {
		float heroHeight = GetHeroHeight(isCable, isPortrait);
		float heroMaxFont = GetHeroMaxFont(isCable, isPortrait);
		widgets.HeaderRow = ScreenBuilder.CreateRow(root, "SummaryRow", height: heroHeight, spacing: 4f);
		widgets.TopLeftLabel = MonochromeLcdBuilder.CreateLabel(
			widgets.HeaderRow.transform, "-", heroMaxFont, autoSize: true, minFontSize: 12f);
		SetFlexibleWidth(widgets.TopLeftLabel.gameObject);

		if (isCable) {
			BuildCableHeaderAccessory(root, widgets.HeaderRow.transform, isPortrait, widgets);
		} else {
			AnalyserModeButtonBuilder.Build(widgets.HeaderRow.transform, isPortrait, onCycleMode, widgets);
			BuildPipeTempRow(root, isPortrait, widgets);
		}
	}

	private static void BuildCableHeaderAccessory(
		Transform root,
		Transform headerRow,
		bool isPortrait,
		AnalyserScreenWidgets widgets
	) {
		if (isPortrait) {
			widgets.TopRightLabel = MonochromeLcdBuilder.CreateLabel(root, string.Empty, 13f);
			LayoutElement overLe = widgets.TopRightLabel.gameObject.AddComponent<LayoutElement>();
			overLe.preferredHeight = 14f;
			overLe.flexibleWidth = 1f;
			widgets.TopRightLabel.gameObject.SetActive(false);
			return;
		}

		widgets.TopRightLabel = MonochromeLcdBuilder.CreateLabel(
			headerRow, string.Empty, 16f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 10f);
		SetFixedWidth(widgets.TopRightLabel.gameObject, 54f);
	}

	private static void BuildPipeTempRow(Transform root, bool isPortrait, AnalyserScreenWidgets widgets) {
		const float tempRowHeight = 13f;
		const float tempValSize = 12.5f;
		_ = isPortrait;

		widgets.PipeTempRow = ScreenBuilder.CreateRow(root, "TempRow", height: tempRowHeight, spacing: 4f);
		widgets.PipeTempValue = MonochromeLcdBuilder.CreateLabel(
			widgets.PipeTempRow.transform, "-", tempValSize, alignment: TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 9.5f);
		SetFlexibleWidth(widgets.PipeTempValue.gameObject);

		widgets.PipeSecondaryValue = MonochromeLcdBuilder.CreateLabel(
			widgets.PipeTempRow.transform, string.Empty, tempValSize, muted: true, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 9.5f);
		SetFlexibleWidth(widgets.PipeSecondaryValue.gameObject);
	}

	private static TextMeshProUGUI BuildFaultBanner(Transform root) {
		TextMeshProUGUI banner = MonochromeLcdBuilder.CreateLabel(
			root, string.Empty, 28f, alignment: TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
		LayoutElement faultLe = banner.gameObject.AddComponent<LayoutElement>();
		faultLe.flexibleWidth = 1f;
		faultLe.flexibleHeight = 1f;
		banner.gameObject.SetActive(false);
		return banner;
	}

	private static GameObject BuildBodyContainer(Transform root, bool isCable, bool isPortrait) {
		GameObject body = UiPrimitives.CreateChild(
			root, "Body", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		VerticalLayoutGroup bodyVlg = body.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(
			bodyVlg,
			spacing: GetBodySpacing(isCable, isPortrait),
			padding: GetBodyPadding(isCable, isPortrait),
			alignment: TextAnchor.UpperLeft
		);
		if (!isCable || isPortrait) {
			bodyVlg.childForceExpandHeight = true;
		}
		LayoutElement bodyLe = body.GetComponent<LayoutElement>();
		bodyLe.flexibleWidth = 1f;
		bodyLe.flexibleHeight = 1f;
		return body;
	}

	private static void PopulateCableBody(Transform parent, bool isPortrait, AnalyserScreenWidgets widgets) {
		if (isPortrait) {
			BuildCableBodyPortrait(parent, widgets);
		} else {
			BuildCableBodyLandscape(parent, widgets);
		}
	}

	private static AnalyserSpeciesRow[] BuildPipeSpeciesRowsLandscape(Transform parent) {
		AnalyserSpeciesRow[] rows = new AnalyserSpeciesRow[AnalyserFormatting.MaxDominantSpecies];
		for (int i = 0; i < rows.Length; i++) {
			GameObject rowGo = ScreenBuilder.CreateRow(parent, $"SpeciesRow{i}", height: 23f, spacing: 5f);
			LayoutElement rowLe = rowGo.GetComponent<LayoutElement>();
			rowLe.flexibleHeight = 1f;

			Image iconImg = MonochromeLcdBuilder.CreateIcon(rowGo.transform, "ElementIcon", null, size: 23f);
			LayoutElement iconLe = iconImg.GetComponent<LayoutElement>();
			RectTransform fillRt = MonochromeLcdBuilder.CreateBar(rowGo.transform, "BarTrack", height: 10f);
			TextMeshProUGUI pctLbl = MonochromeLcdBuilder.CreateLabel(
				rowGo.transform, string.Empty, 15f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 9.5f);
			SetFixedWidth(pctLbl.gameObject, 42f);

			rowGo.SetActive(false);
			rows[i] = new AnalyserSpeciesRow {
				Root = rowGo,
				RowLayout = rowLe,
				IconImage = iconImg,
				IconLayout = iconLe,
				BarFill = fillRt,
				PercentLabel = pctLbl
			};
		}
		return rows;
	}

	private static AnalyserSpeciesRow[] BuildPipeSpeciesRowsPortrait(Transform parent) {
		AnalyserSpeciesRow[] rows = new AnalyserSpeciesRow[AnalyserFormatting.MaxDominantSpecies];
		for (int i = 0; i < rows.Length; i++) {
			GameObject rowGo = ScreenBuilder.CreateRow(parent, $"SpeciesRow{i}", height: 21f, spacing: 4f);
			LayoutElement rowLe = rowGo.GetComponent<LayoutElement>();
			rowLe.flexibleHeight = 1f;

			Image iconImg = MonochromeLcdBuilder.CreateIcon(rowGo.transform, "ElementIcon", null, size: 21f);
			LayoutElement iconLe = iconImg.GetComponent<LayoutElement>();
			GameObject rightCol = UiPrimitives.CreateChild(
				rowGo.transform, "BarStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
			UiPrimitives.ConfigureVerticalLayout(
				rightCol.GetComponent<VerticalLayoutGroup>(),
				spacing: 1f,
				padding: new RectOffset(0, 0, 0, 0),
				alignment: TextAnchor.MiddleLeft
			);
			SetFlexibleWidth(rightCol);

			TextMeshProUGUI pctLbl = MonochromeLcdBuilder.CreateLabel(
				rightCol.transform, string.Empty, 12.5f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 8.5f);
			LayoutElement pctLe = pctLbl.gameObject.AddComponent<LayoutElement>();
			pctLe.preferredHeight = 11f;
			pctLe.flexibleWidth = 1f;

			RectTransform fillRt = MonochromeLcdBuilder.CreateBar(rightCol.transform, "BarTrack", height: 5.5f);

			rowGo.SetActive(false);
			rows[i] = new AnalyserSpeciesRow {
				Root = rowGo,
				RowLayout = rowLe,
				IconImage = iconImg,
				IconLayout = iconLe,
				BarFill = fillRt,
				PercentLabel = pctLbl
			};
		}
		return rows;
	}

	private static void BuildCableBodyLandscape(Transform parent, AnalyserScreenWidgets widgets) {
		widgets.CableRequiredValue = CreateCableMetricRowLandscape(parent, "REQ");
		widgets.CablePotentialValue = CreateCableMetricRowLandscape(parent, "POT");

		GameObject barRow = ScreenBuilder.CreateRow(parent, "LoadBarRow", height: 20f, spacing: 5f);
		widgets.CableBarFill = MonochromeLcdBuilder.CreateBar(barRow.transform, "Track", height: 12f);
		widgets.CablePercentLabel = MonochromeLcdBuilder.CreateLabel(
			barRow.transform, "0%", 18f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 12f);
		SetFixedWidth(widgets.CablePercentLabel.gameObject, 40f);
	}

	private static void BuildCableBodyPortrait(Transform parent, AnalyserScreenWidgets widgets) {
		widgets.CableRequiredValue = CreateCableMetricBlockPortrait(parent, "REQ");
		widgets.CablePotentialValue = CreateCableMetricBlockPortrait(parent, "POT");

		GameObject barBlock = UiPrimitives.CreateChild(
			parent, "LoadBarBlock", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			barBlock.GetComponent<VerticalLayoutGroup>(),
			spacing: 3f,
			padding: new RectOffset(0, 0, 0, 0),
			alignment: TextAnchor.LowerLeft
		);
		LayoutElement blockLe = barBlock.GetComponent<LayoutElement>();
		blockLe.flexibleWidth = 1f;
		blockLe.flexibleHeight = 1f;

		widgets.CablePercentLabel = MonochromeLcdBuilder.CreateLabel(
			barBlock.transform, "0%", 16f, alignment: TextAlignmentOptions.MidlineRight);
		LayoutElement pctLe = widgets.CablePercentLabel.gameObject.AddComponent<LayoutElement>();
		pctLe.preferredHeight = 17f;
		pctLe.flexibleWidth = 1f;

		widgets.CableBarFill = MonochromeLcdBuilder.CreateBar(barBlock.transform, "Track", height: 13f);
	}

	private static TextMeshProUGUI CreateCableMetricRowLandscape(Transform parent, string caption) {
		GameObject row = ScreenBuilder.CreateRow(parent, $"Metric_{caption}", height: 24f, spacing: 4f);
		row.GetComponent<LayoutElement>().flexibleHeight = 1f;

		TextMeshProUGUI capLbl = MonochromeLcdBuilder.CreateLabel(row.transform, caption, 18f, muted: true);
		SetFixedWidth(capLbl.gameObject, 38f);

		TextMeshProUGUI valLbl = MonochromeLcdBuilder.CreateLabel(
			row.transform, "0 W", 21f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 13f);
		SetFlexibleWidth(valLbl.gameObject);
		return valLbl;
	}

	private static TextMeshProUGUI CreateCableMetricBlockPortrait(Transform parent, string caption) {
		GameObject block = UiPrimitives.CreateChild(
			parent, $"Metric_{caption}", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			block.GetComponent<VerticalLayoutGroup>(),
			spacing: 2f,
			padding: new RectOffset(0, 0, 0, 0),
			alignment: TextAnchor.MiddleLeft
		);
		LayoutElement blockLe = block.GetComponent<LayoutElement>();
		blockLe.flexibleWidth = 1f;
		blockLe.flexibleHeight = 1f;

		TextMeshProUGUI capLbl = MonochromeLcdBuilder.CreateLabel(block.transform, caption, 12.5f, muted: true);
		LayoutElement capLe = capLbl.gameObject.AddComponent<LayoutElement>();
		capLe.preferredHeight = 14f;
		capLe.flexibleWidth = 1f;

		TextMeshProUGUI valLbl = MonochromeLcdBuilder.CreateLabel(
			block.transform, "0 W", 20f, autoSize: true, minFontSize: 13f);
		LayoutElement valLe = valLbl.gameObject.AddComponent<LayoutElement>();
		valLe.preferredHeight = 22f;
		valLe.flexibleWidth = 1f;
		return valLbl;
	}

	private static RectOffset GetRootPadding(bool isCable, bool isPortrait) {
		if (isPortrait) {
			return isCable ? new RectOffset(6, 6, 5, 5) : new RectOffset(5, 5, 4, 4);
		}
		return isCable ? new RectOffset(4, 4, 3, 3) : new RectOffset(5, 5, 2, 2);
	}

	private static float GetRootSpacing(bool isCable, bool isPortrait) {
		if (isCable) return isPortrait ? 4f : 2f;
		return isPortrait ? 2f : 1f;
	}

	private static float GetHeroHeight(bool isCable, bool isPortrait) {
		if (isCable) return 32f;
		return isPortrait ? 21f : 20f;
	}

	private static float GetHeroMaxFont(bool isCable, bool isPortrait) {
		if (isCable) return isPortrait ? 29f : 28f;
		return isPortrait ? 23f : 21f;
	}

	private static float GetBodySpacing(bool isCable, bool isPortrait) {
		if (isCable) return isPortrait ? 5f : 2f;
		return isPortrait ? 4f : 2f;
	}

	private static RectOffset GetBodyPadding(bool isCable, bool isPortrait) {
		bool needsTopPad = (isCable && isPortrait) || (!isCable && !isPortrait);
		return needsTopPad ? new RectOffset(0, 0, 2, 0) : new RectOffset(0, 0, 0, 0);
	}

	private static void SetFixedWidth(GameObject go, float width) => UiPrimitives.SetFixedWidth(go, width);

	private static void SetFlexibleWidth(GameObject go) => UiPrimitives.SetFlexibleWidth(go, flexibleWidth: 1f, preferredWidth: 0f);
}

/// <summary>
/// Builds the inverted monochrome LCD soft-key button that cycles pipe analyser readout units.
/// </summary>
internal static class AnalyserModeButtonBuilder {
	private static readonly Color ModeButtonFillNormal = ScreenTheme.LcdInk;
	private static readonly Color ModeButtonFillHover = new(0.14f, 0.24f, 0.11f, 1f);
	private static readonly Color ModeButtonFillPressed = new(0.03f, 0.06f, 0.02f, 1f);
	private static readonly Color ModeButtonTextColor = ScreenTheme.LcdBacklightGreen;

	/// <summary>Creates the mode toggle button inside <paramref name="headerRow"/>.</summary>
	public static void Build(
		Transform headerRow,
		bool isPortrait,
		Action onCycleMode,
		AnalyserScreenWidgets widgets
	) {
		float width = isPortrait ? 30f : 34f;
		float height = isPortrait ? 20f : 18f;
		float fontSize = isPortrait ? 11f : 12f;
		(Button btn, TextMeshProUGUI lbl) = CreateSoftKey(headerRow, "ModeButton", "%", width, height, fontSize, onCycleMode);
		widgets.ModeButton = btn;
		widgets.ModeButtonLabel = lbl;
	}

	/// <summary>Creates the compact species pagination footer (&lt; 1/2 &gt;) shown when more than 3 species are present.</summary>
	public static void BuildPageBar(
		Transform root,
		bool isPortrait,
		Action<int> onStepPage,
		AnalyserScreenWidgets widgets
	) {
		float barHeight = isPortrait ? 13f : 14f;
		float btnWidth = isPortrait ? 20f : 24f;
		float fontSize = isPortrait ? 9.5f : 10.5f;

		GameObject bar = ScreenBuilder.CreateRow(root, "PageBar", height: barHeight, spacing: 4f);
		HorizontalLayoutGroup barHlg = bar.GetComponent<HorizontalLayoutGroup>();
		barHlg.padding = new RectOffset(8, 8, 0, 0);
		(Button prevBtn, _) = CreateSoftKey(bar.transform, "PrevPageButton", "<", btnWidth, barHeight, fontSize, () => onStepPage?.Invoke(-1));

		TextMeshProUGUI pageLbl = MonochromeLcdBuilder.CreateLabel(
			bar.transform, "1/1", fontSize, muted: true, alignment: TextAlignmentOptions.Center, autoSize: true, minFontSize: 8f);
		LayoutElement pageLe = ComponentLookup.GetOrAdd<LayoutElement>(pageLbl.gameObject);
		pageLe.preferredWidth = 0f;
		pageLe.flexibleWidth = 1f;

		(Button nextBtn, _) = CreateSoftKey(bar.transform, "NextPageButton", ">", btnWidth, barHeight, fontSize, () => onStepPage?.Invoke(1));

		bar.SetActive(false);
		widgets.PageBar = bar;
		widgets.PrevPageButton = prevBtn;
		widgets.NextPageButton = nextBtn;
		widgets.PageLabel = pageLbl;
	}

	private static (Button Button, TextMeshProUGUI Label) CreateSoftKey(
		Transform parent,
		string name,
		string text,
		float width,
		float height,
		float fontSize,
		Action onClick
	) {
		GameObject btnGo = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
		Image bg = btnGo.GetComponent<Image>();
		bg.color = Color.white;
		bg.raycastTarget = true;

		Button btn = btnGo.GetComponent<Button>();
		btn.targetGraphic = bg;
		btn.transition = Selectable.Transition.ColorTint;
		btn.colors = CreateModeButtonColors();
		if (onClick != null) {
			btn.onClick.AddListener(() => onClick());
		}
		ScreenAudio.Attach(btnGo, playClick: true, playHover: true);

		LayoutElement le = btnGo.GetComponent<LayoutElement>();
		le.minWidth = width;
		le.preferredWidth = width;
		le.minHeight = height;
		le.preferredHeight = height;
		le.flexibleWidth = 0f;

		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(
			btnGo.transform, text, fontSize, ModeButtonTextColor, FontStyles.Bold);
		UiPrimitives.StretchFull(lbl.rectTransform);
		lbl.alignment = TextAlignmentOptions.Center;
		lbl.enableWordWrapping = false;
		lbl.enableAutoSizing = true;
		lbl.fontSizeMin = 8f;
		lbl.fontSizeMax = fontSize;
		lbl.raycastTarget = false;

		return (btn, lbl);
	}

	private static ColorBlock CreateModeButtonColors() => new() {
		normalColor = ModeButtonFillNormal,
		highlightedColor = ModeButtonFillHover,
		pressedColor = ModeButtonFillPressed,
		selectedColor = ModeButtonFillNormal,
		disabledColor = ScreenTheme.LcdInkTrack,
		colorMultiplier = 1f,
		fadeDuration = 0.06f
	};
}
