// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Prefabs;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Manages the UIKit overlay GameObject, suppressed vanilla child elements, and tablet
/// GraphicRaycaster state for a <see cref="CartridgeScreenHost"/>.
/// </summary>
internal sealed class CartridgeOverlayController {
	/// <summary>Name given to the overlay root object, used to find and skip it.</summary>
	private const string OverlayRootName = "DD_CartridgeScreen";

	/// <summary>Root object of the UIKit overlay.</summary>
	private GameObject _overlayRoot;
	/// <summary>Saved state of the vanilla screen elements hidden behind the overlay.</summary>
	private SuppressedScreenState _suppressedVanilla;
	/// <summary>Canvas of the tablet the cartridge is mounted in.</summary>
	private Canvas _tabletCanvas;
	/// <summary>Raycaster of the tablet canvas, enabled only while inspecting.</summary>
	private GraphicRaycaster _tabletRaycaster;
	/// <summary>Whether the tablet raycaster is currently enabled by this controller.</summary>
	private bool _raycasterActive;

	/// <summary><c>true</c> while the UIKit overlay is currently active.</summary>
	public bool IsActive { get; private set; }

	/// <summary><c>true</c> while the overlay root exists and is active in the scene hierarchy.</summary>
	public bool IsVisibleInHierarchy => _overlayRoot != null && _overlayRoot.activeInHierarchy;

	/// <summary>Mounts the adapter's UIKit screen inside the cartridge's RectTransform and suppresses vanilla children.</summary>
	public bool TryMount(CartridgeScreenAdapter adapter) {
		RectTransform rect = adapter.Cartridge.RectTransform;
		if (rect == null) {
			return false;
		}

		List<Transform> targets = new();
		adapter.CollectSuppressedVanillaChildren(rect, OverlayRootName, targets);
		_suppressedVanilla = SuppressedScreenState.CaptureChildrenAndSuppress(targets, OverlayRootName);

		var (root, content) = TabletScreenHost.CreateScreen(
			rect,
			name: OverlayRootName,
			style: adapter.Style,
			referenceSize: adapter.ReferenceSize
		);
		UiPrimitives.StretchFull(root.GetComponent<RectTransform>());
		LayoutElement le = root.AddComponent<LayoutElement>();
		le.ignoreLayout = true;
		root.transform.SetAsLastSibling();

		_overlayRoot = root;
		adapter.BuildScreen(content);
		IsActive = true;
		ConfigureCanvasSharpness(adapter.Cartridge);
		return true;
	}

	/// <summary>Ensures the cartridge tablet canvas has TexCoord1 enabled for crisp SDF text.</summary>
	public static void ConfigureCanvasSharpness(Cartridge cartridge) {
		if (cartridge != null && cartridge.Tablet != null) {
			TabletScreenHost.ConfigureCanvasSharpness(cartridge.Tablet);
		}
	}

	/// <summary>Shows or hides the UIKit overlay and restores/suppresses vanilla children accordingly.</summary>
	public bool SetActive(bool active) {
		if (IsActive == active) {
			return false;
		}
		IsActive = active;

		if (_suppressedVanilla != null) {
			if (active) {
				_suppressedVanilla.Suppress();
			} else {
				_suppressedVanilla.Restore();
			}
		}
		if (_overlayRoot != null) {
			_overlayRoot.SetActive(active);
		}
		return true;
	}

	/// <summary>Updates the tablet's GraphicRaycaster state during Alt-to-inspect.</summary>
	public void UpdateRaycaster(Tablet tablet, bool localInspect) {
		if (localInspect || _raycasterActive) {
			_raycasterActive = TabletScreenHost.SetRaycasterEnabled(
				tablet, localInspect, ref _tabletCanvas, ref _tabletRaycaster);
		}
	}

	/// <summary>Disables the tablet GraphicRaycaster and clears cached canvas references.</summary>
	public void DisableRaycaster(Tablet tablet, bool clearCache = false) {
		if (_raycasterActive || _tabletRaycaster != null) {
			_raycasterActive = TabletScreenHost.SetRaycasterEnabled(
				tablet, false, ref _tabletCanvas, ref _tabletRaycaster);
		}
		if (clearCache) {
			_tabletCanvas = null;
			_tabletRaycaster = null;
		}
	}

	/// <summary>Destroys the UIKit overlay and optionally restores suppressed vanilla children.</summary>
	public void Teardown(Tablet tablet, bool restoreVanilla) {
		DisableRaycaster(tablet, clearCache: true);
		if (restoreVanilla) {
			_suppressedVanilla?.Restore();
			if (_overlayRoot != null) {
				Object.Destroy(_overlayRoot);
				_overlayRoot = null;
			}
		}
		IsActive = false;
	}
}

/// <summary>
/// Static registry and lifecycle coordinator for all active <see cref="CartridgeScreenHost"/> instances.
/// </summary>
internal static class CartridgeHostTracker {
	/// <summary>Hosts currently attached to cartridges.</summary>
	private static readonly HashSet<CartridgeScreenHost> ActiveHosts = new();
	/// <summary>Lookup from a cartridge to its host, safe to read off the main thread.</summary>
	private static readonly ConcurrentDictionary<Cartridge, CartridgeScreenHost> ByCartridge = new();

	/// <summary>Looks up an attached host for <paramref name="cartridge"/>. Safe off-thread.</summary>
	public static bool TryGet(Cartridge cartridge, out CartridgeScreenHost host) {
		if (ReferenceEquals(cartridge, null)) {
			host = null;
			return false;
		}
		return ByCartridge.TryGetValue(cartridge, out host);
	}

	/// <summary>Registers <paramref name="host"/> as active for <paramref name="cartridge"/>.</summary>
	public static void Register(Cartridge cartridge, CartridgeScreenHost host) {
		ActiveHosts.Add(host);
		ByCartridge[cartridge] = host;
	}

	/// <summary>Removes <paramref name="host"/> from static tracking tables.</summary>
	public static void Unregister(Cartridge cartridge, CartridgeScreenHost host) {
		if (!ReferenceEquals(cartridge, null)) {
			ByCartridge.TryRemove(cartridge, out _);
		}
		ActiveHosts.Remove(host);
	}

	/// <summary>Attaches or reactivates a <see cref="CartridgeScreenHost"/> for <paramref name="cartridge"/>.</summary>
	public static CartridgeScreenHost EnsureAttached(Cartridge cartridge) {
		if (!IsEligibleForHost(cartridge)) {
			return null;
		}

		if (ByCartridge.TryGetValue(cartridge, out CartridgeScreenHost existing) && existing != null) {
			existing.Reactivate();
			return existing;
		}

		CartridgeScreenAdapter adapter = CartridgeScreenRegistry.TryCreateAdapter(cartridge);
		if (adapter == null) {
			return null;
		}

		CartridgeScreenHost host = cartridge.gameObject.AddComponent<CartridgeScreenHost>();
		host.Initialise(adapter);
		return host;
	}

	/// <summary>Applies runtime config toggles across all active cartridge hosts.</summary>
	public static void OnConfigToggled() {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread) {
			return;
		}

		bool enabled = DiegeticsConfig.IsDiegeticCartridgeScreensEnabled;
		foreach (CartridgeScreenHost host in ActiveHosts.Where(h => h != null)) {
			bool keepActive = enabled || host.IsCustomCartridge;
			host.SetOverlayActive(keepActive);
		}

		if (enabled && GameManager.GameState == GameState.Running) {
			AttachToAllMountedCartridges();
		}
	}

	/// <summary>Restores vanilla screens and clears all tracked cartridge hosts on world unload.</summary>
	public static void ClearSessionState() {
		GpsAdapter.ClearSessionWaypoints();
		if (ActiveHosts.Count == 0) {
			ByCartridge.Clear();
			return;
		}

		List<CartridgeScreenHost> snapshot = new(ActiveHosts);
		ActiveHosts.Clear();
		ByCartridge.Clear();
		for (int i = 0; i < snapshot.Count; i++) {
			CartridgeScreenHost host = snapshot[i];
			if (host != null) {
				host.Teardown(restoreVanilla: true);
			}
		}
	}

	/// <summary>Checks that a cartridge can have a host on the main thread and is allowed by config, and is not the Stationpedia cartridge.</summary>
	private static bool IsEligibleForHost(Cartridge cartridge) {
		if (GameManager.IsBatchMode || !GameManager.IsMainThread || cartridge == null) {
			return false;
		}
		bool isCustomCartridge = MedicalCartridgePrefabBuilder.IsMedicalCartridge(cartridge)
			|| LinkCartridgePrefabBuilder.IsLinkCartridge(cartridge);
		if (!isCustomCartridge && !DiegeticsConfig.IsDiegeticCartridgeScreensEnabled) {
			return false;
		}
		return !StationpediaCartridgeBehaviour.TryGet(cartridge, out _);
	}

	/// <summary>Attaches hosts to every cartridge that is mounted in a tablet.</summary>
	private static void AttachToAllMountedCartridges() {
		for (int i = 0; i < Cartridge.AllCartridges.Count; i++) {
			Cartridge c = Cartridge.AllCartridges[i];
			if (c != null && c.Tablet != null) {
				EnsureAttached(c);
			}
		}
	}
}
