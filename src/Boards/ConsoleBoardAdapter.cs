// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Optional board-specific role annotation and interactability override for a row in
/// <see cref="CircuitboardConfigView"/> (for example exterior/interior airlock doors or vent directions).
/// </summary>
public readonly struct ConfigDeviceBadge {
	/// <summary>Short uppercase role label displayed on the right side of the device row.</summary>
	public readonly string RoleText;

	/// <summary>Text colour for <see cref="RoleText"/>.</summary>
	public readonly Color RoleColor;

	/// <summary>Whether the device row remains clickable when not enslaved.</summary>
	public readonly bool CanInteract;

	/// <summary>Creates a configuration device badge descriptor.</summary>
	public ConfigDeviceBadge(string roleText, Color roleColor, bool canInteract = true) {
		RoleText = roleText;
		RoleColor = roleColor;
		CanInteract = canInteract;
	}
}

/// <summary>
/// Base class for UIKit live and configuration screens attached non-destructively
/// to vanilla (or opted-in compat) <see cref="Motherboard"/> and <see cref="Circuitboard"/> instances.
/// </summary>
public abstract class ConsoleBoardAdapter : IDisposable {
	/// <summary>Underlying Stationeers motherboard or circuitboard being adapted.</summary>
	public Motherboard Board { get; }

	/// <summary>Most recent virtual viewport size reported by <see cref="ScreenViewportScaler"/>.</summary>
	protected Vector2 CurrentViewportSize { get; private set; } = new(400f, 400f);

	/// <summary>Current aspect-ratio layout bucket derived from <see cref="CurrentViewportSize"/>.</summary>
	protected ScreenAspectLayout CurrentLayout { get; private set; } = ScreenAspectLayout.Square;

	/// <summary>Visual backdrop style for the live screen (<see cref="ScreenStyle.Console"/> or <see cref="ScreenStyle.Terminal"/>).</summary>
	public virtual ScreenStyle LiveScreenStyle => ScreenStyle.Console;

	/// <summary>Viewport scaling mode for the live screen.</summary>
	public virtual ScreenScaleMode LiveScaleMode => ScreenScaleMode.FitReference;

	/// <summary>Virtual reference size for the live screen.</summary>
	public virtual float LiveReferenceSize => 400f;

	/// <summary>Whether this board replaces the live screen at <see cref="LiveScreenIndex"/>.</summary>
	public virtual bool HasLiveScreen => true;

	/// <summary>Index into <see cref="Motherboard.Screens"/> where the live screen mounts (0 for most boards, 1 for <c>MultiScreenMotherboard</c>).</summary>
	public virtual int LiveScreenIndex => 0;

	/// <summary>Whether this board has a configuration screen at <c>Screens[1]</c>.</summary>
	public virtual bool HasConfigScreen => Board is Circuitboard;

	/// <summary>Minimum interval in seconds between periodic live refreshes while visible.</summary>
	public virtual float RefreshInterval => 0.15f;

	/// <summary>Initialises the adapter for <paramref name="board"/>.</summary>
	protected ConsoleBoardAdapter(Motherboard board) {
		Board = board;
	}

	/// <summary>
	/// Updates the tracked viewport size and notifies subclasses when the console screen changes dimensions.
	/// </summary>
	public void NotifyViewportResized(Vector2 virtualSize) {
		if (virtualSize.x <= 1f || virtualSize.y <= 1f) {
			return;
		}
		CurrentViewportSize = virtualSize;
		CurrentLayout = ScreenViewportScaler.ClassifyAspect(virtualSize);
		OnViewportResized(virtualSize, CurrentLayout);
	}

	/// <summary>
	/// Optional hook invoked whenever the enclosing <see cref="ScreenViewportScaler"/> reports new virtual dimensions.
	/// </summary>
	protected virtual void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) { }

	/// <summary>
	/// Builds the UIKit live screen hierarchy inside <paramref name="content"/>.
	/// </summary>
	public abstract void BuildLiveScreen(RectTransform content);

	/// <summary>
	/// Refreshes the live screen from current board state (always invoked on the main thread).
	/// </summary>
	public abstract void RefreshLive();

	/// <summary>
	/// Optional hook to build board-specific settings controls (for example mode or lock toggles)
	/// above the device list inside the shared configuration view.
	/// </summary>
	public virtual void BuildConfigExtras(RectTransform extrasContainer) { }

	/// <summary>
	/// Refreshes board-specific settings controls inside the configuration view.
	/// </summary>
	public virtual void RefreshConfigExtras() { }

	/// <summary>
	/// Optional hook supplying a board-specific role badge and interactability override
	/// for a device row in <see cref="CircuitboardConfigView"/>.
	/// </summary>
	public virtual ConfigDeviceBadge? DescribeConfigDevice(Device device) => null;

	/// <summary>
	/// Called when the host console loses power, the board is removed, or the overlay is disabled.
	/// Subclasses should release inline keyboard focus and reset transient interactive views.
	/// </summary>
	public virtual void OnDeactivated() { }

	/// <summary>
	/// Releases any custom runtime textures or resources owned by this adapter.
	/// </summary>
	public void Dispose() {
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Override in subclasses to release custom runtime textures or resources owned by this adapter.
	/// </summary>
	protected virtual void Dispose(bool disposing) { }

	/// <summary>
	/// Returns the host computer's custom name in uppercase if renamed with a Labeller,
	/// or <c>null</c> when it still has its default prefab name.
	/// </summary>
	protected string GetCustomConsoleTitle() =>
		ScreenBuilder.GetCustomThingTitle(Board != null && Board.ParentComputer != null ? Board.ParentComputer.AsThing() : null);

	/// <summary>
	/// Creates a centred muted empty-state hint label inside a console scroll list or panel.
	/// </summary>
	protected static void CreateMutedHint(Transform parent, string text, float height = 24f) {
		TMPro.TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, 12f, ScreenTheme.TextMuted);
		lbl.alignment = TMPro.TextAlignmentOptions.Center;
		lbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(lbl.gameObject.AddComponent<UnityEngine.UI.LayoutElement>(), height, flexibleWidth: 1f);
	}
}
