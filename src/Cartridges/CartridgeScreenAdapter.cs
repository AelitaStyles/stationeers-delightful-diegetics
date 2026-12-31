// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Items;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Base class for non-destructive UIKit screens attached to vanilla utility <see cref="Cartridge"/> instances.
/// </summary>
public abstract class CartridgeScreenAdapter {
	/// <summary>Underlying Stationeers cartridge instance.</summary>
	public Cartridge Cartridge { get; }

	/// <summary>Screen visual backdrop style.</summary>
	public virtual ScreenStyle Style => ScreenStyle.Terminal;

	/// <summary>Virtual reference size for the tablet screen.</summary>
	public virtual float ReferenceSize => 380f;

	/// <summary>
	/// Collects the vanilla child <see cref="Transform"/>s under <paramref name="cartridgeRect"/>
	/// to soft-hide when this adapter is active.
	/// </summary>
	public virtual void CollectSuppressedVanillaChildren(
		RectTransform cartridgeRect,
		string overlayRootName,
		System.Collections.Generic.List<Transform> targets
	) {
		if (cartridgeRect == null) {
			return;
		}
		for (int i = 0; i < cartridgeRect.childCount; i++) {
			Transform child = cartridgeRect.GetChild(i);
			if (child != null && child.name != overlayRootName) {
				targets.Add(child);
			}
		}
	}

	/// <summary>Minimum interval in seconds between periodic refreshes while visible.</summary>
	public virtual float RefreshInterval => 0.15f;

	/// <summary>Optional <see cref="ScrollRect"/> scrolled by tablet mouse-wheel input.</summary>
	protected ScrollRect ScrollView { get; set; }

	/// <summary>Initialises the adapter for <paramref name="cartridge"/>.</summary>
	protected CartridgeScreenAdapter(Cartridge cartridge) {
		Cartridge = cartridge;
	}

	/// <summary>Builds the UIKit screen hierarchy inside <paramref name="content"/>.</summary>
	public abstract void BuildScreen(RectTransform content);

	/// <summary>Refreshes the UIKit screen from current cartridge state (main thread).</summary>
	public abstract void Refresh();

	/// <summary>
	/// Handles mouse-wheel scroll deltas forwarded from <see cref="Cartridge.OnScroll"/>.
	/// Returns <c>true</c> if the scroll was consumed by this adapter.
	/// </summary>
	public virtual bool HandleScroll(Vector2 scrollDelta) {
		if (ScrollView == null || scrollDelta == Vector2.zero) {
			return false;
		}
		float contentHeight = ScrollView.content != null ? ScrollView.content.rect.height : 0f;
		float viewportHeight = ScrollView.viewport != null ? ScrollView.viewport.rect.height : 0f;
		float scrollable = contentHeight - viewportHeight;
		if (scrollable <= 1f) {
			return true;
		}
		float step = (scrollDelta.y * 42f) / scrollable;
		ScrollView.verticalNormalizedPosition = Mathf.Clamp01(ScrollView.verticalNormalizedPosition + step);
		return true;
	}

	/// <summary>Releases any runtime textures or resources owned by this adapter.</summary>
	public virtual void Cleanup() { }
}
