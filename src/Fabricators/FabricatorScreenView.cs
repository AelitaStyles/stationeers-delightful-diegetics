// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using DelightfulDiegetics.Boards;
using Reagents;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Fabricators;

/// <summary>
/// Active display mode for a printer's built-in WorldSpace monitor.
/// </summary>
internal enum FabricatorScreenMode : byte {
	/// <summary>Monitor canvas is hidden (unpowered, out of range, occluded, or unbuilt).</summary>
	Off = 0,

	/// <summary>Idle screen showing the loaded recipe, material status, and Recipes / Print buttons.</summary>
	Idle,

	/// <summary>Live fabrication progress screen with item preview and console gauge.</summary>
	Printing,

	/// <summary>Interactive searchable recipe list mounted directly on the printer's monitor.</summary>
	Browse,

	/// <summary>Single-pane recipe detail view showing required materials and the Print button.</summary>
	Detail
}

/// <summary>
/// Builds and updates the single-pane <see cref="Stationeers.UiKit"/> Console terminal mounted
/// flush onto a survival <see cref="SimpleFabricatorBase"/> printer's built-in monitor area.
/// Uses <see cref="ScreenScaleMode.PhysicalDensity"/> so compact MkI monitors and wide MkII
/// touchscreens share legible physical text and button sizes.
/// </summary>
internal sealed partial class FabricatorScreenView {
	private const float ReferenceSize = 250f;
	private const float PixelsPerMeter = 1040f;
	private const float RoundedBezelWidthThresholdMeters = 0.34f;

	/// <summary>
	/// Pooled Console list row created via <see cref="ScreenListBuilder.CreateItem(Transform, string, Sprite, Action, bool, float, Color?)"/>.
	/// </summary>
	private sealed class RecipeRow {
		public GameObject Root;
		public Button Button;
		public TextMeshProUGUI NameLabel;
		public FabricatorRecipeEntry BoundEntry;
		public bool IsBound;
		public bool BoundIsCurrent;
	}

	/// <summary>
	/// Pooled Console metric row created via <see cref="ScreenDisplayBuilder.CreateMetricRow"/>.
	/// </summary>
	private sealed class ReagentRow {
		public GameObject Root;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI AmountLabel;
	}

	private static readonly Dictionary<SortingClass, string> SortingClassNames = new();

	private readonly DeviceScreenHost _host;

	// Mode pages
	private readonly GameObject _idleRoot;
	private readonly GameObject _printingRoot;
	private readonly GameObject _browseRoot;
	private readonly GameObject _detailRoot;
	private readonly ScreenBootOverlay _bootOverlay;

	// Idle controls
	private readonly Image _idlePreviewIcon;
	private readonly TextMeshProUGUI _idleRecipeName;
	private readonly TextMeshProUGUI _idleCostLabel;
	private readonly Button _idlePrintButton;

	// Printing controls
	private readonly GameObject _printWarningBanner;
	private readonly Image _printIcon;
	private readonly TextMeshProUGUI _printItemName;
	private readonly TextMeshProUGUI _printStatusLabel;
	private readonly ScreenGauge _printGauge;
	private readonly Button _printStopButton;

	// Browse controls
	private readonly ScreenInlineInput _searchInput;
	private readonly Button _craftableToggleBtn;
	private readonly ScrollRect _browseScroll;
	private readonly RectTransform _browseListContent;
	private readonly TextMeshProUGUI _browseEmptyLabel;
	private readonly List<RecipeRow> _recipeRowPool = new();

	// Detail controls
	private readonly TextMeshProUGUI _detailTitle;
	private readonly Image _detailIcon;
	private readonly TextMeshProUGUI _detailTimeLabel;
	private readonly TextMeshProUGUI _detailStatusLabel;
	private readonly ScrollRect _detailReagentScroll;
	private readonly RectTransform _detailReagentContent;
	private readonly List<ReagentRow> _reagentRowPool = new();
	private readonly Button _printButton;

	// Cached data for the active browse/detail session
	private readonly List<FabricatorRecipeEntry> _allRecipes = new();
	private readonly List<FabricatorRecipeEntry> _filteredRecipes = new();
	private readonly List<FabricatorReagentLine> _reagentBuffer = new();
	private readonly Dictionary<int, DynamicThing> _prefabByHash = new();
	private readonly StringBuilder _costBuilder = new(64);

	private readonly Action _onOpenBrowse;
	private readonly Action _onQuickPrint;
	private readonly Action _onStopPrint;
	private readonly Action<DynamicThing> _onPrintRecipe;
	private readonly Action _onCloseRequested;

	private FabricatorScreenMode _mode = FabricatorScreenMode.Off;
	private bool _craftableOnly;
	private string _searchQuery = string.Empty;
	private int _detailPrefabHash;
	private int _activeRecipeHash;
	private float _smoothedProgress;
	private int _lastIdleProductHash = int.MinValue;
	private bool _lastIdleCanPrint;
	private bool _lastIdleStocked;
	private bool _idlePrintBound;
	private int _lastPrintPercent = -1;
	private int _lastPrintProductHash = int.MinValue;
	private bool _lastPrintWaiting;
	private bool _printWaitingBound;

	/// <summary>Current display mode shown on this monitor.</summary>
	public FabricatorScreenMode Mode => _mode;

	/// <summary><c>true</c> while the WorldSpace canvas GameObject is alive.</summary>
	public bool IsValid => _host != null && _host.IsValid;

	/// <summary>
	/// Registers this monitor's <see cref="DeviceScreenHost"/> with Interactive Screen LOD via <see cref="ScreenLodBridge"/>.
	/// </summary>
	public bool RegisterWithScreenLod(Thing owner, Func<bool> canRender, Func<bool> isPinnedLive) {
		return _host != null && _host.RegisterWithScreenLod(
			owner,
			profileKind: ScreenLodBridge.ProfileSmallDevice,
			eventDriven: false,
			canRender: canRender,
			isPinnedLive: isPinnedLive,
			aimGateRaycaster: true
		);
	}

	/// <summary>
	/// Raised when the user taps a recipe row to enter Detail view so the manager can populate live reagents immediately.
	/// </summary>
	/// <summary>
	/// Callback invoked when the user opens a recipe's Detail page so the manager can commit
	/// the selected recipe to the fabricator and refresh live reagent counts immediately.
	/// </summary>
	public Action<DynamicThing> OnDetailOpened { get; set; }

	/// <summary>
	/// Constructs a new diegetic Console screen mounted under <paramref name="parent"/>.
	/// </summary>
	public FabricatorScreenView(
		Transform parent,
		string name,
		Action onOpenBrowse,
		Action onQuickPrint,
		Action onStopPrint,
		Action<DynamicThing> onPrintRecipe,
		Action onCloseRequested,
		Func<bool> searchFocusValidator
	) {
		_onOpenBrowse = onOpenBrowse;
		_onQuickPrint = onQuickPrint;
		_onStopPrint = onStopPrint;
		_onPrintRecipe = onPrintRecipe;
		_onCloseRequested = onCloseRequested;

		_host = DeviceScreenHost.Create(
			parent,
			name,
			ScreenStyle.Terminal,
			referenceHeight: ReferenceSize,
			dynamicPixelsPerUnit: 4f,
			scaleMode: ScreenScaleMode.PhysicalDensity,
			pixelsPerMeter: PixelsPerMeter
		);
		if (_host == null) return;

		RectTransform content = _host.Content;
		VerticalLayoutGroup contentVlg = content.GetComponent<VerticalLayoutGroup>();
		if (contentVlg != null) {
			contentVlg.padding = new RectOffset(10, 10, 10, 10);
			contentVlg.spacing = 6f;
		}

		_idleRoot = BuildIdleView(
			content,
			out _idlePreviewIcon,
			out _idleRecipeName,
			out _idleCostLabel,
			out _idlePrintButton
		);

		_printingRoot = BuildPrintingView(
			content,
			out _printWarningBanner,
			out _printIcon,
			out _printItemName,
			out _printStatusLabel,
			out _printGauge,
			out _printStopButton
		);

		_browseRoot = BuildBrowseView(
			content,
			searchFocusValidator,
			out _searchInput,
			out _craftableToggleBtn,
			out _browseScroll,
			out _browseListContent,
			out _browseEmptyLabel
		);

		_detailRoot = BuildDetailView(
			content,
			out _detailTitle,
			out _detailIcon,
			out _detailTimeLabel,
			out _detailStatusLabel,
			out _detailReagentScroll,
			out _detailReagentContent,
			out _printButton
		);

		_bootOverlay = ScreenBootOverlay.Attach(content, Vector2.zero);

		SetMode(FabricatorScreenMode.Off);
	}

	/// <summary>Plays the industrial BIOS boot overlay on this fabricator monitor.</summary>
	public void PlayBootAnimation(string machineName) {
		if (DiegeticsConfig.IsScreenBootAnimationEnabled) {
			_bootOverlay?.Play(machineName, "REAGENT BUS", duration: 2.40f);
		}
	}

	/// <summary>Stops and hides any active boot overlay on this monitor.</summary>
	public void CancelBootAnimation() {
		_bootOverlay?.Cancel();
	}

	/// <summary>
	/// Positions and scales the WorldSpace canvas to sit flush inside <paramref name="pose"/>.
	/// Wide MkII / Rocket Manufactory monitors use a transparent Console backdrop so the physical
	/// curved 3D bezel recess forms the screen surface without a double-frame seam, paired with
	/// safe-area padding that clears the curved corners.
	/// </summary>
	public void ApplyPose(ScreenSurfacePose pose) {
		if (!IsValid || !pose.IsValid) return;

		bool roundedBezel = pose.WidthMeters > RoundedBezelWidthThresholdMeters;
		VerticalLayoutGroup contentVlg = _host.Content != null ? _host.Content.GetComponent<VerticalLayoutGroup>() : null;
		if (contentVlg != null) {
			contentVlg.padding = roundedBezel
				? new RectOffset(24, 24, 18, 18)
				: new RectOffset(8, 8, 8, 8);
		}

		_host.SetBackdropColor(roundedBezel ? Color.clear : ScreenTheme.TerminalBackdrop);
		_host.ApplyPose(pose);
	}

	/// <summary>
	/// Switches the active page on the monitor, blurring inline search when leaving Browse
	/// and resetting progress caches when entering Printing.
	/// </summary>
	public void SetMode(FabricatorScreenMode mode) {
		if (!IsValid) return;

		bool modeChanged = mode != _mode;
		bool enteringPrinting = mode == FabricatorScreenMode.Printing && _mode != FabricatorScreenMode.Printing;
		_mode = mode;

		if (mode != FabricatorScreenMode.Browse && _searchInput != null && _searchInput.IsFocused) {
			_searchInput.Blur(submit: false, silent: true);
		}

		if (enteringPrinting) {
			_smoothedProgress = 0f;
			_lastPrintPercent = -1;
			_lastPrintProductHash = int.MinValue;
			_printWaitingBound = false;
		}

		bool active = mode != FabricatorScreenMode.Off;
		_host.SetActive(active);
		if (!active) {
			return;
		}

		_idleRoot.SetActive(mode == FabricatorScreenMode.Idle);
		_printingRoot.SetActive(mode == FabricatorScreenMode.Printing);
		_browseRoot.SetActive(mode == FabricatorScreenMode.Browse);
		_detailRoot.SetActive(mode == FabricatorScreenMode.Detail);
		if (modeChanged) {
			_host.NotifyScreenLodDirty();
		}
	}

	/// <summary>
	/// Destroys the mounted WorldSpace canvas and clears references.
	/// </summary>
	public void Destroy() {
		if (_searchInput != null && _searchInput.IsFocused) {
			_searchInput.Blur(submit: false, silent: true);
		}
		_host?.Destroy();
	}

	// --- Shared Reagent & UI Helpers ---

	/// <summary>
	/// Populates <paramref name="output"/> with all non-zero reagents loaded in <paramref name="mixture"/>,
	/// sorted descending by mass.
	/// </summary>
	private static void CollectLoadedReagents(ReagentMixture mixture, List<FabricatorReagentLine> output) {
		output.Clear();
		if (mixture == null || Reagent.AllReagents == null) return;

		for (int i = 0; i < Reagent.AllReagents.Count; i++) {
			Reagent r = Reagent.AllReagents[i];
			if (r == null) continue;
			double qty = mixture.Get(r.Hash);
			if (qty > 0.0001) {
				output.Add(new FabricatorReagentLine(r.DisplayName, r.TypeNameShort, qty, 0.0, r.Unit));
			}
		}

		output.Sort(static (a, b) => b.Have.CompareTo(a.Have));
	}

	/// <summary>
	/// Populates <paramref name="output"/> with each reagent required by <paramref name="recipe"/>
	/// alongside the quantity currently loaded in <paramref name="mixture"/>.
	/// </summary>
	private static void CollectRecipeReagents(Recipe recipe, ReagentMixture mixture, List<FabricatorReagentLine> output) {
		output.Clear();
		if (recipe.IsNaN() || Reagent.AllReagents == null) return;

		for (int i = 0; i < Reagent.AllReagents.Count; i++) {
			Reagent r = Reagent.AllReagents[i];
			if (r == null) continue;
			double need = recipe.Get(r);
			if (need > 0.0001) {
				double have = mixture != null ? mixture.Get(r.Hash) : 0.0;
				output.Add(new FabricatorReagentLine(r.DisplayName, r.TypeNameShort, have, need, r.Unit));
			}
		}
	}

	/// <summary>
	/// Returns a cached string name for <paramref name="sortingClass"/> without per-call <c>Enum.ToString()</c> allocations.
	/// </summary>
	private static string GetSortingClassName(SortingClass sortingClass) {
		if (!SortingClassNames.TryGetValue(sortingClass, out string name)) {
			name = sortingClass.ToString();
			SortingClassNames[sortingClass] = name;
		}
		return name;
	}

	/// <summary>
	/// Creates a centred aspect-preserving item thumbnail image (hidden until assigned a sprite).
	/// </summary>
	private static Image CreateThumbnailImage(Transform parent, string name, float size) {
		GameObject go = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(Image));
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.sizeDelta = new Vector2(size, size);
		Image img = go.GetComponent<Image>();
		img.preserveAspect = true;
		img.raycastTarget = false;
		img.enabled = false;
		return img;
	}

	/// <summary>
	/// Assigns <paramref name="sprite"/> to <paramref name="img"/> and toggles visibility when null.
	/// </summary>
	private static void SetThumbnail(Image img, Sprite sprite) {
		if (img == null) return;
		if (!ReferenceEquals(img.sprite, sprite)) {
			img.sprite = sprite;
		}
		bool shouldEnable = sprite != null;
		if (img.enabled != shouldEnable) {
			img.enabled = shouldEnable;
		}
	}
}
