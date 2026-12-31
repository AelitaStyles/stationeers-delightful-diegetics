// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Analysers;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Fabricators;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Active mirrored display controller hosted inside <see cref="LinkCartridgeAdapter"/>.
/// </summary>
internal interface ILinkMirrorView : IDisposable {
	/// <summary>The world device currently mirrored by this view.</summary>
	Thing Target { get; }

	/// <summary>Refreshes the mirrored UI from live device telemetry.</summary>
	void Refresh();

	/// <summary>Forwards tablet mouse-wheel scroll deltas to the mirrored UI.</summary>
	bool HandleScroll(Vector2 scrollDelta);
}

/// <summary>
/// Resolves linkable devices, checks power/support status, and creates <see cref="ILinkMirrorView"/> instances.
/// </summary>
internal static class LinkMirrorFactory {
	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is a device type supported by the Link Cartridge.</summary>
	public static bool IsLinkableDevice(Thing thing) {
		if (!ThingLifetime.IsAlive(thing)) {
			return false;
		}
		return thing is SimpleFabricatorBase or Computer or PipeAnalysizer or CableAnalyser;
	}

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is powered and ready to mirror.</summary>
	public static bool IsDevicePowered(Thing thing) {
		if (thing is SimpleFabricatorBase fab) {
			return fab.IsStructureCompleted && fab.OnOff && fab.Powered;
		}
		if (thing is Computer computer) {
			return computer.OnOff && computer.Powered;
		}
		if (thing is PipeAnalysizer pipe) {
			return pipe.OnOff && pipe.Powered;
		}
		if (thing is CableAnalyser cable) {
			return cable.CableNetwork != null;
		}
		return false;
	}

	/// <summary>Returns <c>true</c> when <paramref name="thing"/> has a supported screen adapter to mirror.</summary>
	public static bool IsDeviceSupported(Thing thing) {
		if (thing is Computer computer) {
			return computer.CurrentMotherboard != null
				&& ConsoleBoardRegistry.TryCreateAdapter(computer.CurrentMotherboard) != null;
		}
		return IsLinkableDevice(thing);
	}

	/// <summary>Creates a live <see cref="ILinkMirrorView"/> mounted under <paramref name="parent"/>.</summary>
	public static ILinkMirrorView TryCreate(Thing target, RectTransform parent) {
		if (target is SimpleFabricatorBase fab) {
			return new FabricatorLinkMirror(fab, parent);
		}
		if (target is Computer computer) {
			return ConsoleLinkMirror.TryCreate(computer, parent);
		}
		if (target is PipeAnalysizer pipe) {
			return new AnalyserLinkMirror(pipe, isCable: false, parent);
		}
		if (target is CableAnalyser cable) {
			return new AnalyserLinkMirror(cable, isCable: true, parent);
		}
		return null;
	}
}

/// <summary>
/// Mirrors a survival <see cref="SimpleFabricatorBase"/> terminal (Idle, Printing, Browse, Detail)
/// inside the Link Cartridge tablet viewport, sharing <see cref="FabricatorPrinterSlot"/> state.
/// </summary>
internal sealed class FabricatorLinkMirror : ILinkMirrorView {
	private readonly SimpleFabricatorBase _fabricator;
	private readonly FabricatorPrinterSlot _slot;
	private readonly GameObject _root;
	private readonly FabricatorIdlePage _idlePage;
	private readonly FabricatorPrintingPage _printingPage;
	private readonly FabricatorBrowsePage _browsePage;
	private readonly FabricatorDetailPage _detailPage;
	private readonly FabricatorMaterialsPage _materialsPage;

	private FabricatorScreenMode _mode = FabricatorScreenMode.Idle;
	private int _quantityIndex = FabricatorPrintQuantity.DefaultIndex;
	private bool _interactiveOpen;

	/// <inheritdoc />
	public Thing Target => _fabricator;

	/// <summary>Builds a fabricator terminal mirror inside <paramref name="parent"/>.</summary>
	public FabricatorLinkMirror(SimpleFabricatorBase fabricator, RectTransform parent) {
		_fabricator = fabricator;
		_slot = FabricatorScreenManager.GetOrCreateSlot(fabricator);

		_root = LinkMirrorScrollHelper.CreateMirrorRoot(parent, "LinkFabricatorMirror");

		_idlePage = new FabricatorIdlePage(
			_root.transform,
			OpenBrowse,
			() => _slot?.CycleRecipe(-1),
			() => _slot?.CycleRecipe(1),
			OnIdlePrintClicked,
			CycleQuantity,
			OpenMaterials
		);
		_printingPage = new FabricatorPrintingPage(_root.transform, () => _slot?.HandleStopPrint());
		_browsePage = new FabricatorBrowsePage(
			_root.transform,
			searchFocusValidator: () => _interactiveOpen && LinkMirrorFactory.IsDevicePowered(_fabricator),
			isBrowseModeActive: () => _mode == FabricatorScreenMode.Browse,
			onRecipeSelected: OpenDetail,
			onCloseRequested: CloseInteractive
		);
		_detailPage = new FabricatorDetailPage(_root.transform, ReturnToBrowse, OnDetailPrintClicked, CycleQuantity);
		_materialsPage = new FabricatorMaterialsPage(_root.transform, CloseInteractive);
		ApplyMode(FabricatorScreenMode.Idle);
	}

	/// <inheritdoc />
	public void Refresh() {
		if (!LinkMirrorFactory.IsDevicePowered(_fabricator)) {
			return;
		}
		if (_interactiveOpen) {
			RefreshInteractivePage();
			return;
		}

		bool waiting = _slot != null && _slot.WaitingForMaterials;
		bool printing = _fabricator.Activate != 0 || waiting;
		if (printing) {
			ApplyMode(FabricatorScreenMode.Printing);
			_printingPage.Refresh(_fabricator, waiting);
		} else {
			ApplyMode(FabricatorScreenMode.Idle);
			_idlePage.Refresh(_fabricator, FabricatorPrintQuantity.GetLabel(_quantityIndex));
		}
	}

	/// <inheritdoc />
	public bool HandleScroll(Vector2 scrollDelta) => LinkMirrorScrollHelper.ScrollChild(_root, scrollDelta);

	/// <inheritdoc />
	public void Dispose() {
		_browsePage?.BlurSearchIfFocused();
		if (_root != null) {
			Object.Destroy(_root);
		}
	}

	private void OpenBrowse() {
		_interactiveOpen = true;
		_detailPage.SelectedPrefabHash = 0;
		_browsePage.ResetFilters();
		ApplyMode(FabricatorScreenMode.Browse);
		_browsePage.RefreshRecipes(_fabricator);
		_browsePage.ApplyFilter(resetScroll: true);
	}

	private void OpenMaterials() {
		_interactiveOpen = true;
		_materialsPage.ResetView();
		ApplyMode(FabricatorScreenMode.Materials);
		_materialsPage.Refresh(_fabricator);
	}

	private void CloseInteractive() {
		_interactiveOpen = false;
		Refresh();
	}

	private void OpenDetail(FabricatorRecipeEntry entry) {
		_detailPage.SelectedPrefabHash = entry.PrefabHash;
		ApplyMode(FabricatorScreenMode.Detail);
		_detailPage.ResetScroll();
		if (_browsePage.TryGetPrefab(entry.PrefabHash, out DynamicThing selected)) {
			_slot?.SelectRecipe(selected);
			_detailPage.Refresh(_fabricator, selected, FabricatorPrintQuantity.GetLabel(_quantityIndex));
		}
	}

	private void ReturnToBrowse() {
		ApplyMode(FabricatorScreenMode.Browse);
		_browsePage.ApplyFilter(resetScroll: false);
	}

	private void RefreshInteractivePage() {
		if (_mode == FabricatorScreenMode.Materials) {
			_materialsPage.Refresh(_fabricator);
			return;
		}
		_browsePage.RefreshRecipes(_fabricator);
		if (_mode == FabricatorScreenMode.Detail) {
			if (_browsePage.TryGetPrefab(_detailPage.SelectedPrefabHash, out DynamicThing prefab)) {
				_detailPage.Refresh(_fabricator, prefab, FabricatorPrintQuantity.GetLabel(_quantityIndex));
			} else {
				ReturnToBrowse();
			}
		} else {
			_browsePage.ApplyFilter(resetScroll: false);
		}
	}

	private void ApplyMode(FabricatorScreenMode mode) {
		bool enteringPrinting = mode == FabricatorScreenMode.Printing && _mode != FabricatorScreenMode.Printing;
		_mode = mode;
		if (mode != FabricatorScreenMode.Browse) {
			_browsePage?.BlurSearchIfFocused();
		}
		if (enteringPrinting) {
			_printingPage?.ResetProgressCache();
		}
		_idlePage.SetActive(mode == FabricatorScreenMode.Idle);
		_printingPage.SetActive(mode == FabricatorScreenMode.Printing);
		_browsePage.SetActive(mode == FabricatorScreenMode.Browse);
		_detailPage.SetActive(mode == FabricatorScreenMode.Detail);
		_materialsPage.SetActive(mode == FabricatorScreenMode.Materials);
	}

	private void CycleQuantity() {
		_quantityIndex = FabricatorPrintQuantity.NextIndex(_quantityIndex);
		string label = FabricatorPrintQuantity.GetLabel(_quantityIndex);
		_idlePage.SetQuantityLabel(label);
		_detailPage.SetQuantityLabel(label);
	}

	private void OnIdlePrintClicked() => _slot?.HandlePrint(FabricatorPrintQuantity.GetCount(_quantityIndex));

	private void OnDetailPrintClicked() {
		if (_browsePage.TryGetPrefab(_detailPage.SelectedPrefabHash, out DynamicThing prefab)) {
			_slot?.ApplyAndStartRecipe(prefab, FabricatorPrintQuantity.GetCount(_quantityIndex));
			CloseInteractive();
		}
	}
}

/// <summary>
/// Mirrors a <see cref="Computer"/> / Console's active <see cref="Motherboard"/> via its
/// <see cref="ConsoleBoardAdapter"/> inside the Link Cartridge tablet viewport.
/// </summary>
internal sealed class ConsoleLinkMirror : ILinkMirrorView {
	private readonly Computer _computer;
	private readonly Motherboard _board;
	private readonly ConsoleBoardAdapter _adapter;
	private readonly RectTransform _parent;
	private readonly GameObject _root;
	private readonly RectTransform _rootRect;
	private Vector2 _lastParentSize;

	/// <inheritdoc />
	public Thing Target => _computer;

	private ConsoleLinkMirror(Computer computer, Motherboard board, ConsoleBoardAdapter adapter, RectTransform parent, GameObject root) {
		_computer = computer;
		_board = board;
		_adapter = adapter;
		_parent = parent;
		_root = root;
		_rootRect = root.GetComponent<RectTransform>();
	}

	/// <summary>Creates a console board mirror if <paramref name="computer"/> has a supported motherboard.</summary>
	public static ConsoleLinkMirror TryCreate(Computer computer, RectTransform parent) {
		Motherboard board = computer != null ? computer.CurrentMotherboard : null;
		ConsoleBoardAdapter adapter = ConsoleBoardRegistry.TryCreateAdapter(board);
		if (adapter == null) {
			return null;
		}

		GameObject root = LinkMirrorScrollHelper.CreateScaledMirrorRoot(parent, "LinkConsoleMirror", adapter.LiveReferenceSize, out Vector2 virtualSize);
		RectTransform rt = root.GetComponent<RectTransform>();
		adapter.BuildLiveScreen(rt);
		if (virtualSize.x > 1f && virtualSize.y > 1f) {
			adapter.NotifyViewportResized(virtualSize);
		}
		adapter.RefreshLive();
		return new ConsoleLinkMirror(computer, board, adapter, parent, root);
	}

	/// <inheritdoc />
	public void Refresh() {
		if (_computer == null || !ReferenceEquals(_computer.CurrentMotherboard, _board)) {
			return;
		}
		if (LinkMirrorScrollHelper.SyncScaledViewport(_parent, _rootRect, _adapter.LiveReferenceSize, ref _lastParentSize, out Vector2 virtualSize)) {
			_adapter.NotifyViewportResized(virtualSize);
		}
		_adapter.RefreshLive();
	}

	/// <inheritdoc />
	public bool HandleScroll(Vector2 scrollDelta) => LinkMirrorScrollHelper.ScrollChild(_root, scrollDelta);

	/// <inheritdoc />
	public void Dispose() {
		_adapter?.OnDeactivated();
		_adapter?.Dispose();
		if (_root != null) {
			Object.Destroy(_root);
		}
	}
}

/// <summary>
/// Mirrors a <see cref="PipeAnalysizer"/> or <see cref="CableAnalyser"/> monochrome green LCD
/// inside the Link Cartridge tablet viewport, including mode cycling and species pagination.
/// </summary>
internal sealed class AnalyserLinkMirror : ILinkMirrorView {
	private const float AnalyserReferenceHeight = 116f;

	private readonly Device _device;
	private readonly bool _isCable;
	private readonly GameObject _root;
	private readonly RectTransform _frameRect;
	private readonly RectTransform _innerRect;
	private readonly AnalyserScreenWidgets _widgets;
	private readonly List<PipeSpeciesSample> _sampleScratch = new(8);
	private readonly List<RankedPipeSpecies> _rankedScratch = new(8);

	private PipeDisplayMode _pipeMode;
	private int _pipePageIndex;
	private string _lastSignature = string.Empty;
	private Vector2 _lastFrameSize;

	/// <inheritdoc />
	public Thing Target => _device;

	/// <summary>Builds a green monochrome LCD mirror card inside <paramref name="parent"/>.</summary>
	public AnalyserLinkMirror(Device device, bool isCable, RectTransform parent) {
		_device = device;
		_isCable = isCable;
		_pipeMode = AnalyserScreenPresenter.ResolveInitialPipeMode(device as PipeAnalysizer);

		_root = UiPrimitives.CreateChild(parent, "LinkAnalyserMirror", typeof(RectTransform), typeof(Image));
		RectTransform rt = _root.GetComponent<RectTransform>();
		UiPrimitives.StretchFull(rt);
		Image bg = _root.GetComponent<Image>();
		bg.color = ScreenTheme.LcdBacklightGreen;
		bg.raycastTarget = false;

		GameObject frame = UiPrimitives.CreateChild(_root.transform, "LcdFrame", typeof(RectTransform));
		_frameRect = frame.GetComponent<RectTransform>();
		UiPrimitives.StretchFull(_frameRect);
		_frameRect.offsetMin = new Vector2(8f, 8f);
		_frameRect.offsetMax = new Vector2(-8f, -8f);

		GameObject inner = UiPrimitives.CreateChild(_frameRect, "LcdScaled", typeof(RectTransform));
		_innerRect = inner.GetComponent<RectTransform>();
		LinkMirrorScrollHelper.SyncScaledViewport(_frameRect, _innerRect, AnalyserReferenceHeight, ref _lastFrameSize, out _);

		_widgets = AnalyserScreenLayout.Build(
			_innerRect,
			isCable,
			isPortrait: false,
			onCycleMode: isCable ? null : CycleMode,
			onStepPage: isCable ? null : StepPage
		);
	}

	/// <inheritdoc />
	public void Refresh() {
		LinkMirrorScrollHelper.SyncScaledViewport(_frameRect, _innerRect, AnalyserReferenceHeight, ref _lastFrameSize, out _);
		if (_isCable && _device is CableAnalyser cable) {
			AnalyserScreenPresenter.TryApplyCable(cable, backlight: null, _widgets, ref _lastSignature);
		} else if (!_isCable && _device is PipeAnalysizer pipe) {
			AnalyserScreenPresenter.TryApplyPipe(pipe, _pipeMode, ref _pipePageIndex, _sampleScratch, _rankedScratch, backlight: null, _widgets, ref _lastSignature);
		}
	}

	/// <inheritdoc />
	public bool HandleScroll(Vector2 scrollDelta) {
		if (_isCable || scrollDelta.y == 0f) {
			return false;
		}
		StepPage(scrollDelta.y < 0f ? 1 : -1);
		return true;
	}

	/// <inheritdoc />
	public void Dispose() {
		if (_root != null) {
			Object.Destroy(_root);
		}
	}

	private void CycleMode() {
		_pipeMode = AnalyserFormatting.NextPipeDisplayMode(_pipeMode);
		_lastSignature = string.Empty;
		Refresh();
	}

	private void StepPage(int delta) {
		_pipePageIndex = Math.Max(0, _pipePageIndex + delta);
		_lastSignature = string.Empty;
		Refresh();
	}
}

/// <summary>Shared root container and scroll forwarding helpers for Link Cartridge mirrors.</summary>
internal static class LinkMirrorScrollHelper {
	/// <summary>Creates a full-stretch vertical layout root for a mirrored screen inside <paramref name="parent"/>.</summary>
	public static GameObject CreateMirrorRoot(RectTransform parent, string name) {
		GameObject root = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(VerticalLayoutGroup));
		UiPrimitives.StretchFull(root.GetComponent<RectTransform>());
		VerticalLayoutGroup vlg = root.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(vlg, spacing: 6f, padding: new RectOffset(4, 4, 4, 4));
		vlg.childForceExpandHeight = true;
		return root;
	}

	/// <summary>Creates a vertical layout root scaled to <paramref name="referenceHeight"/> inside <paramref name="parent"/>.</summary>
	public static GameObject CreateScaledMirrorRoot(RectTransform parent, string name, float referenceHeight, out Vector2 virtualSize) {
		GameObject root = UiPrimitives.CreateChild(parent, name, typeof(RectTransform), typeof(VerticalLayoutGroup));
		VerticalLayoutGroup vlg = root.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(vlg, spacing: 6f, padding: new RectOffset(6, 6, 6, 6));

		Vector2 last = Vector2.zero;
		SyncScaledViewport(parent, root.GetComponent<RectTransform>(), referenceHeight, ref last, out virtualSize);
		return root;
	}

	/// <summary>
	/// Scales <paramref name="target"/> inside <paramref name="parent"/> so its virtual height matches
	/// <paramref name="referenceHeight"/> without clipping or underscaling on the Tablet viewport.
	/// </summary>
	public static bool SyncScaledViewport(
		RectTransform parent,
		RectTransform target,
		float referenceHeight,
		ref Vector2 lastParentSize,
		out Vector2 virtualSize
	) {
		virtualSize = Vector2.zero;
		if (parent == null || target == null || referenceHeight <= 1f) {
			return false;
		}

		Vector2 parentSize = parent.rect.size;
		if (parentSize.x <= 1f || parentSize.y <= 1f) {
			return false;
		}
		if (Mathf.Approximately(parentSize.x, lastParentSize.x) && Mathf.Approximately(parentSize.y, lastParentSize.y)) {
			return false;
		}

		lastParentSize = parentSize;
		float scale = parentSize.y / referenceHeight;
		virtualSize = new Vector2(parentSize.x / scale, referenceHeight);

		target.anchorMin = new Vector2(0.5f, 0.5f);
		target.anchorMax = new Vector2(0.5f, 0.5f);
		target.pivot = new Vector2(0.5f, 0.5f);
		target.anchoredPosition = Vector2.zero;
		target.sizeDelta = virtualSize;
		target.localScale = new Vector3(scale, scale, 1f);
		return true;
	}

	/// <summary>Applies tablet mouse-wheel scroll deltas to the first active <see cref="ScrollRect"/> under <paramref name="root"/>.</summary>
	public static bool ScrollChild(GameObject root, Vector2 scrollDelta) {
		if (scrollDelta == Vector2.zero || root == null) {
			return false;
		}
		ScrollRect scroll = root.GetComponentInChildren<ScrollRect>(includeInactive: false);
		if (scroll == null || scroll.content == null || scroll.viewport == null) {
			return false;
		}
		float scrollable = scroll.content.rect.height - scroll.viewport.rect.height;
		if (scrollable <= 1f) {
			return true;
		}
		float step = (scrollDelta.y * 42f) / scrollable;
		scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + step);
		return true;
	}
}
