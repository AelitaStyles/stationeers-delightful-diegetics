// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using DelightfulDiegetics.Boards;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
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
	Detail,

	/// <summary>Scrollable view listing all reagents currently loaded inside the printer.</summary>
	Materials
}

/// <summary>
/// Coordinates the single-pane <see cref="Stationeers.UiKit"/> Console terminal mounted
/// flush onto a survival <see cref="SimpleFabricatorBase"/> printer's built-in monitor area.
/// Uses <see cref="ScreenScaleMode.PhysicalDensity"/> so compact MkI monitors and wide MkII
/// touchscreens share legible physical text and button sizes.
/// </summary>
internal sealed class FabricatorScreenView {
	private const float ReferenceSize = 250f;
	private const float PixelsPerMeter = 1040f;
	private const float RoundedBezelWidthThresholdMeters = 0.34f;

	private readonly DeviceScreenHost _host;
	private readonly FabricatorIdlePage _idlePage;
	private readonly FabricatorPrintingPage _printingPage;
	private readonly FabricatorBrowsePage _browsePage;
	private readonly FabricatorDetailPage _detailPage;
	private readonly FabricatorMaterialsPage _materialsPage;
	private readonly ScreenBootOverlay _bootOverlay;
	private readonly Action<int> _onPrint;
	private readonly Action<DynamicThing, int> _onPrintRecipe;

	private FabricatorScreenMode _mode = FabricatorScreenMode.Off;
	private int _quantityIndex = FabricatorPrintQuantity.DefaultIndex;

	/// <summary>Current display mode shown on this monitor.</summary>
	public FabricatorScreenMode Mode => _mode;

	/// <summary><c>true</c> while the WorldSpace canvas GameObject is alive.</summary>
	public bool IsValid => _host != null && _host.IsValid;

	/// <summary>
	/// Callback invoked when the user opens a recipe's Detail page so the manager can commit
	/// the selected recipe to the fabricator and refresh live reagent counts immediately.
	/// </summary>
	public Action<DynamicThing> OnDetailOpened { get; set; }

	/// <summary>Constructs a new diegetic Console screen mounted under <paramref name="parent"/>.</summary>
	public FabricatorScreenView(
		Transform parent,
		string name,
		Action onOpenBrowse,
		Action onOpenMaterials,
		Action onPrevRecipe,
		Action onNextRecipe,
		Action<int> onPrint,
		Action onStopPrint,
		Action<DynamicThing, int> onPrintRecipe,
		Action onCloseRequested,
		Func<bool> searchFocusValidator
	) {
		_onPrint = onPrint;
		_onPrintRecipe = onPrintRecipe;

		_host = DeviceScreenHost.Create(
			parent,
			name,
			ScreenStyle.Terminal,
			referenceHeight: ReferenceSize,
			dynamicPixelsPerUnit: 4f,
			scaleMode: ScreenScaleMode.PhysicalDensity,
			pixelsPerMeter: PixelsPerMeter
		);
		if (_host == null) {
			return;
		}

		RectTransform content = _host.Content;
		FabricatorStatusLayouts.ConfigureHostContentPadding(content, roundedBezel: false, initial: true);

		_idlePage = new FabricatorIdlePage(content, onOpenBrowse, onPrevRecipe, onNextRecipe, OnIdlePrintClicked, CycleQuantity, onOpenMaterials);
		_printingPage = new FabricatorPrintingPage(content, onStopPrint);
		_browsePage = new FabricatorBrowsePage(
			content,
			searchFocusValidator,
			isBrowseModeActive: () => _mode == FabricatorScreenMode.Browse,
			onRecipeSelected: OpenDetail,
			onCloseRequested: onCloseRequested
		);
		_detailPage = new FabricatorDetailPage(content, ReturnToBrowse, OnDetailPrintClicked, CycleQuantity);
		_materialsPage = new FabricatorMaterialsPage(content, onCloseRequested);
		_bootOverlay = ScreenBootOverlay.Attach(content, Vector2.zero);

		SetMode(FabricatorScreenMode.Off);
	}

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

	/// <summary>Plays the industrial BIOS boot overlay on this fabricator monitor.</summary>
	public void PlayBootAnimation(string machineName) {
		if (DiegeticsConfig.IsScreenBootAnimationEnabled && _bootOverlay != null) {
			_bootOverlay.Play(machineName, "REAGENT BUS", duration: 2.40f);
		}
	}

	/// <summary>Stops and hides any active boot overlay on this monitor.</summary>
	public void CancelBootAnimation() {
		if (_bootOverlay != null) {
			_bootOverlay.Cancel();
		}
	}

	/// <summary>Returns the content root transform for companion screen overlays when mounted.</summary>
	public bool TryGetContentRoot(out RectTransform content) {
		content = _host?.Content;
		return content != null;
	}

	/// <summary>
	/// Positions and scales the WorldSpace canvas to sit flush inside <paramref name="pose"/>.
	/// Wide MkII / Rocket Manufactory monitors use a transparent Console backdrop so the physical
	/// curved 3D bezel recess forms the screen surface without a double-frame seam.
	/// </summary>
	public void ApplyPose(ScreenSurfacePose pose) {
		if (!IsValid || !pose.IsValid) {
			return;
		}

		bool roundedBezel = pose.WidthMeters > RoundedBezelWidthThresholdMeters;
		FabricatorStatusLayouts.ConfigureHostContentPadding(_host.Content, roundedBezel, initial: false);
		_host.SetBackdropColor(roundedBezel ? Color.clear : ScreenTheme.TerminalBackdrop);
		_host.ApplyPose(pose);
	}

	/// <summary>
	/// Switches the active page on the monitor, blurring inline search when leaving Browse
	/// and resetting progress caches when entering Printing.
	/// </summary>
	public void SetMode(FabricatorScreenMode mode) {
		if (!IsValid) {
			return;
		}

		bool modeChanged = mode != _mode;
		bool enteringPrinting = mode == FabricatorScreenMode.Printing && _mode != FabricatorScreenMode.Printing;
		_mode = mode;

		if (mode != FabricatorScreenMode.Browse) {
			_browsePage?.BlurSearchIfFocused();
		}
		if (enteringPrinting) {
			_printingPage?.ResetProgressCache();
		}

		bool active = mode != FabricatorScreenMode.Off;
		_host.SetActive(active);
		if (!active) {
			return;
		}

		_idlePage.SetActive(mode == FabricatorScreenMode.Idle);
		_printingPage.SetActive(mode == FabricatorScreenMode.Printing);
		_browsePage.SetActive(mode == FabricatorScreenMode.Browse);
		_detailPage.SetActive(mode == FabricatorScreenMode.Detail);
		_materialsPage.SetActive(mode == FabricatorScreenMode.Materials);
		if (modeChanged) {
			_host.NotifyScreenLodDirty();
		}
	}

	/// <summary>Refreshes the Idle screen from <paramref name="fabricator"/>'s current recipe and stock.</summary>
	public void RefreshIdle(SimpleFabricatorBase fabricator) {
		if (IsValid) {
			_idlePage.Refresh(fabricator, FabricatorPrintQuantity.GetLabel(_quantityIndex));
		}
	}

	/// <summary>Refreshes the live Printing progress screen from <paramref name="fabricator"/>'s active job.</summary>
	public void RefreshPrinting(SimpleFabricatorBase fabricator, bool waitingForMaterials) {
		if (IsValid) {
			_printingPage.Refresh(fabricator, waitingForMaterials);
		}
	}

	/// <summary>Opens the searchable recipe list for <paramref name="fabricator"/>, resetting filters and scroll position.</summary>
	public void OpenBrowse(SimpleFabricatorBase fabricator) {
		if (!IsValid || fabricator == null) {
			return;
		}

		_detailPage.SelectedPrefabHash = 0;
		_browsePage.ResetFilters();
		SetMode(FabricatorScreenMode.Browse);
		RefreshBrowseData(fabricator, resetScroll: true);
	}

	/// <summary>Opens the scrollable loaded-materials view for <paramref name="fabricator"/>.</summary>
	public void OpenMaterials(SimpleFabricatorBase fabricator) {
		if (!IsValid || fabricator == null) {
			return;
		}
		_materialsPage.ResetView();
		SetMode(FabricatorScreenMode.Materials);
		_materialsPage.Refresh(fabricator);
	}

	/// <summary>Re-snapshots available recipes and updates whichever interactive view is visible.</summary>
	public void RefreshBrowseData(SimpleFabricatorBase fabricator, bool resetScroll = false) {
		if (!IsValid || fabricator == null) {
			return;
		}

		if (_mode == FabricatorScreenMode.Materials) {
			_materialsPage.Refresh(fabricator);
			return;
		}

		_browsePage.RefreshRecipes(fabricator);
		if (_mode == FabricatorScreenMode.Detail) {
			RefreshDetailView(fabricator);
		} else {
			_browsePage.ApplyFilter(resetScroll);
		}
	}

	/// <summary>Populates the Detail sub-page's live material requirements and Print button state.</summary>
	public void RefreshDetailView(SimpleFabricatorBase fabricator) {
		if (!IsValid || fabricator == null) {
			return;
		}
		if (!_browsePage.TryGetPrefab(_detailPage.SelectedPrefabHash, out DynamicThing prefab)) {
			ReturnToBrowse();
			return;
		}
		_detailPage.Refresh(fabricator, prefab, FabricatorPrintQuantity.GetLabel(_quantityIndex));
	}

	/// <summary>Destroys the mounted WorldSpace canvas and clears references.</summary>
	public void Destroy() {
		_browsePage?.BlurSearchIfFocused();
		_host?.Destroy();
	}

	/// <summary>Switches to the Detail sub-page for <paramref name="entry"/> and notifies the manager.</summary>
	private void OpenDetail(FabricatorRecipeEntry entry) {
		_detailPage.SelectedPrefabHash = entry.PrefabHash;
		SetMode(FabricatorScreenMode.Detail);
		_detailPage.ResetScroll();
		_browsePage.TryGetPrefab(entry.PrefabHash, out DynamicThing selectedPrefab);
		OnDetailOpened?.Invoke(selectedPrefab);
	}

	/// <summary>Returns from the Detail sub-page to the filtered Browse recipe list.</summary>
	private void ReturnToBrowse() {
		SetMode(FabricatorScreenMode.Browse);
		_browsePage.ApplyFilter(resetScroll: false);
	}

	/// <summary>Cycles the print quantity specifier and updates the Idle and Detail button labels.</summary>
	private void CycleQuantity() {
		_quantityIndex = FabricatorPrintQuantity.NextIndex(_quantityIndex);
		string label = FabricatorPrintQuantity.GetLabel(_quantityIndex);
		_idlePage?.SetQuantityLabel(label);
		_detailPage?.SetQuantityLabel(label);
		_host?.NotifyScreenLodDirty();
	}

	/// <summary>Starts printing from the Idle page using the currently selected quantity.</summary>
	private void OnIdlePrintClicked() =>
		_onPrint?.Invoke(FabricatorPrintQuantity.GetCount(_quantityIndex));

	/// <summary>Forwards the selected recipe prefab and quantity when the Detail Print button is clicked.</summary>
	private void OnDetailPrintClicked() {
		if (_browsePage.TryGetPrefab(_detailPage.SelectedPrefabHash, out DynamicThing prefab)) {
			_onPrintRecipe?.Invoke(prefab, FabricatorPrintQuantity.GetCount(_quantityIndex));
		}
	}
}
