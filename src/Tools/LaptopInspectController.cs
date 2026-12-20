// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using DelightfulDiegetics.Networking;
using Stationeers.ModKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Raises a powered handheld <see cref="Laptop"/> smoothly into a readable viewing pose while
/// holding Alt (or typing into an inline screen field), keeping the 37 cm keyboard deck clear of
/// the player's torso and EVA suit in both first-person and third-person / multiplayer views, and
/// toggling a dedicated free-cursor <see cref="GraphicRaycaster"/> without disturbing desk crosshair use.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class LaptopInspectController : MonoBehaviour {
	private static readonly ConcurrentDictionary<Laptop, LaptopInspectController> ByLaptop = new();

	private const float InspectTransitionSpeed = 6.0f;
	private const float FirstPersonDistance = 0.20f;
	private const float FirstPersonVerticalOffset = 0.022f;
	private const float ThirdPersonForwardDistance = 0.58f;
	private const float ThirdPersonVerticalOffset = 0.05f;

	private readonly HandheldInspectState _inspect = new(DiegeticsNetwork.SendCartridgeInspect);
	private Laptop _laptop;
	private Canvas _canvas;
	private GraphicRaycaster _freeCursorRaycaster;
	private bool _raycasterActive;
	private bool _canvasConfigured;

	/// <summary>Attaches or retrieves a <see cref="LaptopInspectController"/> on <paramref name="laptop"/>.</summary>
	public static LaptopInspectController EnsureAttached(Laptop laptop) {
		if (GameManager.IsBatchMode || laptop == null) {
			return null;
		}
		if (ByLaptop.TryGetValue(laptop, out LaptopInspectController existing) && existing != null) {
			return existing;
		}
		return ComponentLookup.GetOrAdd<LaptopInspectController>(laptop);
	}

	/// <summary>Resets inspect state and clears tracked controllers on world teardown or shutdown.</summary>
	public static void ClearSessionState() {
		if (ByLaptop.IsEmpty) {
			return;
		}
		List<LaptopInspectController> snapshot = new(ByLaptop.Values);
		ByLaptop.Clear();
		for (int i = 0; i < snapshot.Count; i++) {
			if (snapshot[i] != null) {
				snapshot[i].Teardown();
			}
		}
	}

	/// <summary>Updates the inspect state received from a remote multiplayer peer.</summary>
	public void SetRemoteInspecting(bool inspecting) {
		_inspect.SetRemoteInspecting(inspecting);
	}

	/// <summary>Initialises the cached <see cref="Laptop"/> reference.</summary>
	private void Awake() {
		_laptop = GetComponent<Laptop>();
		if (_laptop == null || GameManager.IsBatchMode) {
			Destroy(this);
			return;
		}
		ByLaptop[_laptop] = this;
	}

	/// <summary>Tracks local Alt-to-inspect input and broadcasts inspect state changes to multiplayer peers.</summary>
	private void Update() {
		if (GameManager.IsBatchMode || _laptop == null) {
			return;
		}

		GameObject screenGo = _laptop.ComputerScreen;
		bool inputLatched = screenGo != null && ScreenInlineInput.IsAnyFocusedUnder(screenGo.transform);
		bool wantLocal = HandheldInspectState.IsLocalInspectInputActive() || inputLatched;
		bool localInspect = IsInspectableHeldLaptop(_laptop) && wantLocal;

		_inspect.SyncLocalInspect(_laptop, localInspect);
		_inspect.SetCrosshairHidden(localInspect);

		if (localInspect || _raycasterActive) {
			_raycasterActive = SetFreeCursorRaycasterEnabled(localInspect);
		}
	}

	/// <summary>Applies smooth inspect arm-IK weighting and enables free-cursor raycasting while zoomed.</summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode || WorldManager.IsGamePaused || _laptop == null) {
			return;
		}

		GameObject screenGo = _laptop.ComputerScreen;
		if (!_laptop.OnOff || !_laptop.Powered || _laptop.IsOccluded || screenGo == null) {
			_inspect.Reset(_laptop);
			return;
		}

		bool wantLocal = HandheldInspectState.IsLocalInspectInputActive()
			|| ScreenInlineInput.IsAnyFocusedUnder(screenGo.transform);
		_inspect.ApplyHeldItemIk(
			_laptop,
			screenGo.transform,
			wantLocal,
			InspectTransitionSpeed,
			firstPersonDistance: FirstPersonDistance,
			firstPersonVerticalOffset: FirstPersonVerticalOffset,
			thirdPersonForwardDistance: ThirdPersonForwardDistance,
			thirdPersonVerticalOffset: ThirdPersonVerticalOffset
		);
	}

	/// <summary>Resets inspect state and restores vanilla raycasting when the laptop is disabled.</summary>
	private void OnDisable() {
		_inspect.Reset(_laptop);
		if (_raycasterActive || _freeCursorRaycaster != null) {
			_raycasterActive = SetFreeCursorRaycasterEnabled(false);
		}
	}

	/// <summary>Cleans up inspect state and static tracking on destruction.</summary>
	private void OnDestroy() {
		Teardown();
	}

	/// <summary>Clears inspect IK, broadcasts exit if needed, and restores the vanilla raycaster state.</summary>
	private void Teardown() {
		_inspect.Reset(_laptop);
		if (_raycasterActive || _freeCursorRaycaster != null) {
			_raycasterActive = SetFreeCursorRaycasterEnabled(false);
		}
		_canvas = null;
		_freeCursorRaycaster = null;
		_canvasConfigured = false;
		if (!ReferenceEquals(_laptop, null)) {
			ByLaptop.TryRemove(_laptop, out _);
		}
	}

	/// <summary>Returns <c>true</c> when <paramref name="laptop"/> is open, powered, and held in a hand slot.</summary>
	private static bool IsInspectableHeldLaptop(Laptop laptop) {
		return laptop != null
			&& laptop.OnOff
			&& laptop.Powered
			&& !laptop.IsOccluded
			&& laptop.ComputerScreen != null
			&& HandheldInspectState.IsLocalActiveHeldItem(laptop);
	}

	/// <summary>Toggles free-cursor UI raycasting on the laptop's active motherboard screen.</summary>
	private bool SetFreeCursorRaycasterEnabled(bool enabled) =>
		TabletScreenHost.SetFreeCursorRaycasterEnabled(
			_laptop != null ? _laptop.ComputerScreen : null,
			enabled,
			ref _canvas,
			ref _freeCursorRaycaster,
			ref _canvasConfigured
		);
}
