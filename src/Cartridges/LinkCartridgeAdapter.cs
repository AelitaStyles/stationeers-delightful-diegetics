// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Interactive Tablet cartridge adapter for <c>CartridgeLink</c> that mirrors nearby
/// Fabricators, Consoles, and Pipe/Cable Analysers onto the handheld screen and supports
/// short-range pinning (up to <see cref="LinkCartridgeFormatting.MaxPinnedRangeMeters"/>).
/// </summary>
internal sealed class LinkCartridgeAdapter : CartridgeScreenAdapter {
	private LinkCartridgeWidgets _widgets;
	private Thing _pinnedTarget;
	private Thing _previewTarget;
	private ILinkMirrorView _activeMirror;
	private Motherboard _mirroredBoard;

	/// <inheritdoc />
	public override float RefreshInterval => 0.15f;

	/// <summary>Creates a Device Link adapter for <paramref name="cartridge"/>.</summary>
	public LinkCartridgeAdapter(Cartridge cartridge) : base(cartridge) { }

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		_widgets = LinkCartridgeLayout.Build(content, OnPinButtonClicked);
		_widgets.ApplyState(null, isPinned: false, LinkSignalState.Standby, -1f);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_widgets == null || _widgets.MirrorHost == null) {
			return;
		}

		Thing target = ResolveActiveTarget(out bool isPinned);
		float distance = LinkTargetResolver.ComputeDistanceMeters(Cartridge, target);
		bool isPowered = target != null && LinkMirrorFactory.IsDevicePowered(target);
		bool isSupported = target != null && LinkMirrorFactory.IsDeviceSupported(target);
		LinkSignalState state = LinkCartridgeFormatting.EvaluateState(target != null, isPinned, distance, isPowered, isSupported);

		_widgets.ApplyState(target, isPinned, state, distance);
		SyncMirrorForState(target, state);
	}

	/// <summary>Pins <paramref name="thing"/> immediately when the player scans a linkable device with the Tablet.</summary>
	public bool HandleScannedThing(Thing thing) {
		if (!LinkMirrorFactory.IsLinkableDevice(thing)) {
			return false;
		}
		_pinnedTarget = thing;
		_previewTarget = thing;
		Refresh();
		return true;
	}

	/// <inheritdoc />
	public override bool HandleScroll(Vector2 scrollDelta) =>
		_activeMirror != null && _activeMirror.HandleScroll(scrollDelta);

	/// <inheritdoc />
	public override void Cleanup() {
		DisposeMirror();
		_pinnedTarget = null;
		_previewTarget = null;
	}

	private Thing ResolveActiveTarget(out bool isPinned) {
		if (_pinnedTarget != null && !ThingLifetime.IsAlive(_pinnedTarget)) {
			_pinnedTarget = null;
		}
		if (_pinnedTarget != null) {
			isPinned = true;
			return _pinnedTarget;
		}

		isPinned = false;
		_previewTarget = LinkTargetResolver.FindAimedLinkableDevice();
		return _previewTarget;
	}

	private void SyncMirrorForState(Thing target, LinkSignalState state) {
		bool showMirror = state is LinkSignalState.Preview or LinkSignalState.Pinned;
		if (!showMirror || target == null) {
			DisposeMirror();
			return;
		}

		Motherboard currentBoard = target is Computer computer ? computer.CurrentMotherboard : null;
		bool needsRebuild = _activeMirror == null
			|| !ReferenceEquals(_activeMirror.Target, target)
			|| !ReferenceEquals(_mirroredBoard, currentBoard);

		if (needsRebuild) {
			DisposeMirror();
			_activeMirror = LinkMirrorFactory.TryCreate(target, _widgets.MirrorHost);
			_mirroredBoard = currentBoard;
			_widgets.BringOverlayToFront();
		}
		_activeMirror?.Refresh();
	}

	private void OnPinButtonClicked() {
		if (_pinnedTarget != null) {
			_pinnedTarget = null;
		} else if (_previewTarget != null && ThingLifetime.IsAlive(_previewTarget)) {
			_pinnedTarget = _previewTarget;
		}
		Refresh();
	}

	private void DisposeMirror() {
		_activeMirror?.Dispose();
		_activeMirror = null;
		_mirroredBoard = null;
	}
}

/// <summary>
/// Resolves aimed linkable devices and measures distance from the local Tablet or player.
/// </summary>
internal static class LinkTargetResolver {
	/// <summary>Finds a linkable device under the player's crosshair within preview range.</summary>
	public static Thing FindAimedLinkableDevice() {
		Thing cursorThing = CursorManager.Instance != null ? CursorManager.CursorThing : null;
		if (LinkMirrorFactory.IsLinkableDevice(cursorThing)) {
			return cursorThing;
		}

		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		if (cam == null || CursorManager.Instance == null) {
			return null;
		}

		Ray ray = new(cam.transform.position, cam.transform.forward);
		if (Physics.Raycast(ray, out RaycastHit hit, LinkCartridgeFormatting.PreviewRangeMeters, CursorManager.Instance.CursorHitMask)) {
			Thing found = Thing.Find(hit.collider);
			if (LinkMirrorFactory.IsLinkableDevice(found)) {
				return found;
			}
		}
		return null;
	}

	/// <summary>Computes the Euclidean distance in metres between <paramref name="cartridge"/>'s Tablet and <paramref name="target"/>.</summary>
	public static float ComputeDistanceMeters(Cartridge cartridge, Thing target) {
		if (target == null || !ThingLifetime.IsAlive(target)) {
			return -1f;
		}
		return TryGetOriginPosition(cartridge, out Vector3 origin)
			? Vector3.Distance(origin, target.transform.position)
			: -1f;
	}

	private static bool TryGetOriginPosition(Cartridge cartridge, out Vector3 position) {
		if (cartridge != null && cartridge.Tablet != null) {
			position = cartridge.Tablet.transform.position;
			return true;
		}
		if (InventoryManager.ParentHuman != null) {
			position = InventoryManager.ParentHuman.transform.position;
			return true;
		}
		position = Vector3.zero;
		return false;
	}
}

/// <summary>Widget references and state updates for <see cref="LinkCartridgeAdapter"/>.</summary>
internal sealed class LinkCartridgeWidgets {
	public TextMeshProUGUI TargetNameLabel;
	public TextMeshProUGUI StatusBadgeLabel;
	public Button PinButton;
	public RectTransform MirrorHost;
	public GameObject OverlayRoot;
	public TextMeshProUGUI OverlayTitle;
	public TextMeshProUGUI OverlayDetail;

	/// <summary>Updates header labels, pin button, and standby/fault overlay.</summary>
	public void ApplyState(Thing target, bool isPinned, LinkSignalState state, float distanceMeters) {
		TargetNameLabel.text = target != null ? ResolveTargetDisplayName(target) : "LINK";
		StatusBadgeLabel.text = LinkCartridgeFormatting.FormatHeaderStatus(state, distanceMeters);
		StatusBadgeLabel.color = ResolveStatusColor(state);

		PinButton.interactable = isPinned || target != null;
		ScreenButtonBuilder.SetLabel(PinButton, isPinned ? "UNPIN" : "PIN");
		ScreenButtonBuilder.SetVariant(PinButton, isPinned ? ScreenVariant.Accent : ScreenVariant.Neutral);

		bool showMirror = state is LinkSignalState.Preview or LinkSignalState.Pinned;
		OverlayRoot.SetActive(!showMirror);
		if (!showMirror) {
			OverlayTitle.text = LinkCartridgeFormatting.FormatOverlayTitle(state);
			string detail = LinkCartridgeFormatting.FormatOverlayDetail(state, distanceMeters);
			OverlayDetail.text = detail;
			OverlayDetail.gameObject.SetActive(!string.IsNullOrEmpty(detail));
		}
	}

	/// <summary>Ensures the status overlay stays above any freshly created mirror child.</summary>
	public void BringOverlayToFront() => OverlayRoot.transform.SetAsLastSibling();

	private static string ResolveTargetDisplayName(Thing target) {
		if (!string.IsNullOrEmpty(target.DisplayName)) {
			return target.DisplayName.ToUpperInvariant();
		}
		return !string.IsNullOrEmpty(target.PrefabName) ? target.PrefabName.ToUpperInvariant() : "DEVICE";
	}

	private static Color ResolveStatusColor(LinkSignalState state) => state switch {
		LinkSignalState.OutOfRange => ScreenTheme.VariantDanger,
		LinkSignalState.Unpowered => ScreenTheme.VariantWarning,
		_ => ScreenTheme.TextMuted
	};
}

/// <summary>Builds the header bar, mirror viewport, and standby overlay for <see cref="LinkCartridgeAdapter"/>.</summary>
internal static class LinkCartridgeLayout {
	/// <summary>Constructs all Link Cartridge chrome widgets inside <paramref name="content"/>.</summary>
	public static LinkCartridgeWidgets Build(RectTransform content, Action onPinClicked) {
		LinkCartridgeWidgets w = new();
		BuildHeaderBar(content, onPinClicked, w);
		BuildMirrorViewport(content, w);
		BuildStatusOverlay(w.MirrorHost, w);
		return w;
	}

	private static void BuildHeaderBar(RectTransform content, Action onPinClicked, LinkCartridgeWidgets w) {
		GameObject bar = ScreenBuilder.CreateRow(content, "LinkHeaderBar", height: 34f, spacing: 6f);
		ComponentLookup.GetOrAdd<LayoutElement>(bar).flexibleHeight = 0f;

		w.TargetNameLabel = UiPrimitives.CreateLabel(bar.transform, "LINK", 14f, ScreenTheme.TextPrimary, FontStyles.Bold);
		w.TargetNameLabel.enableWordWrapping = false;
		w.TargetNameLabel.overflowMode = TextOverflowModes.Ellipsis;
		LayoutElement nameLe = ComponentLookup.GetOrAdd<LayoutElement>(w.TargetNameLabel.gameObject);
		nameLe.preferredWidth = 0f;
		nameLe.flexibleWidth = 1f;

		w.StatusBadgeLabel = UiPrimitives.CreateLabel(bar.transform, string.Empty, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		w.StatusBadgeLabel.alignment = TextAlignmentOptions.MidlineRight;
		w.StatusBadgeLabel.enableWordWrapping = false;
		LayoutElement badgeLe = ComponentLookup.GetOrAdd<LayoutElement>(w.StatusBadgeLabel.gameObject);
		badgeLe.minWidth = 58f;
		badgeLe.preferredWidth = 58f;
		badgeLe.flexibleWidth = 0f;

		w.PinButton = ScreenButtonBuilder.Create(
			bar.transform, "PIN", onPinClicked, height: 28f, width: 64f, variant: ScreenVariant.Neutral);
	}

	private static void BuildMirrorViewport(RectTransform content, LinkCartridgeWidgets w) {
		GameObject hostGo = UiPrimitives.CreateChild(content, "LinkMirrorHost", typeof(RectTransform), typeof(LayoutElement), typeof(RectMask2D));
		LayoutElement le = hostGo.GetComponent<LayoutElement>();
		le.flexibleWidth = 1f;
		le.flexibleHeight = 1f;
		w.MirrorHost = hostGo.GetComponent<RectTransform>();
	}

	private static void BuildStatusOverlay(RectTransform parent, LinkCartridgeWidgets w) {
		w.OverlayRoot = UiPrimitives.CreateChild(parent, "LinkStatusOverlay", typeof(RectTransform), typeof(VerticalLayoutGroup));
		UiPrimitives.StretchFull(w.OverlayRoot.GetComponent<RectTransform>());
		VerticalLayoutGroup vlg = w.OverlayRoot.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(vlg, spacing: 8f, padding: new RectOffset(16, 16, 24, 24), alignment: TextAnchor.MiddleCenter);

		w.OverlayTitle = UiPrimitives.CreateLabel(w.OverlayRoot.transform, "NO LINK", 18f, ScreenTheme.TextPrimary, FontStyles.Bold);
		w.OverlayTitle.alignment = TextAlignmentOptions.Center;

		w.OverlayDetail = UiPrimitives.CreateLabel(w.OverlayRoot.transform, string.Empty, 12.5f, ScreenTheme.TextMuted, FontStyles.Normal);
		w.OverlayDetail.alignment = TextAlignmentOptions.Center;
		w.OverlayDetail.enableWordWrapping = true;
	}
}
