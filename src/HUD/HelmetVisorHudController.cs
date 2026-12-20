// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Drives the 3D WorldSpace Helmet Visor HUD and Biometrics Sensor Lenses optical projection
/// via <see cref="VisorOverlayHost"/>. Coordinates power fading, rig mounting, and per-frame
/// updates through <see cref="VisorHudPipeline"/>.
/// </summary>
internal sealed class HelmetVisorHudController : MonoBehaviour {
	private const float PowerFadeSpeed = 4.2f;

	private static HelmetVisorHudController _instance;

	private readonly VisorHudPipeline _pipeline = new();
	private VisorHudBuilder.HudElements _ui;
	private float _powerAlpha;

	/// <summary>
	/// Records a <see cref="SoundAlert"/> written to the local player's equipped suit (safe to call off-main-thread).
	/// Remote players' suits are ignored before locking so they cannot overwrite a local suit alert.
	/// </summary>
	internal static void NotifySuitSoundAlert(long suitReferenceId, byte soundAlertCode) {
		VisorCompassBannerUpdater.NotifySuitSoundAlert(suitReferenceId, soundAlertCode);
	}

	/// <summary>
	/// Appends an incoming or outgoing multiplayer chat message to the 3D visor <c>COMMS</c> feed.
	/// </summary>
	internal static void NotifyChatMessage(string displayName, string chatText, bool isLocal) {
		if (GameManager.IsBatchMode || _instance == null || string.IsNullOrWhiteSpace(chatText)) return;
		_instance._pipeline.AddCommsMessage(displayName, chatText, isLocal);
	}

	/// <summary>
	/// <c>true</c> while the 3D helmet visor or biometrics optical HUD is currently visible.
	/// </summary>
	public static bool IsOpticalHudActive => _instance != null && InventoryManager.ShowUi && _instance._powerAlpha > 0.15f;

	/// <summary>
	/// <c>true</c> while the 3D helmet/Droid visor systems (including the top-left <c>COMMS</c> feed) are active.
	/// </summary>
	public static bool IsCommsHudActive =>
		_instance != null && InventoryManager.ShowUi && _instance._pipeline.WasHelmetActive && _instance._powerAlpha > 0.15f;

	/// <summary>
	/// Ensures the persistent visor HUD controller exists on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new("DelightfulDiegetics_VisorHudController");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<HelmetVisorHudController>();
	}

	/// <summary>
	/// Tears down the mounted visor rig and resets per-world state on world unload.
	/// </summary>
	public static void ClearSessionState() {
		if (_instance != null) _instance.ResetSessionState();
	}

	/// <summary>
	/// Destroys the visor rig and controller on plugin unload.
	/// </summary>
	public static void Shutdown() {
		if (_instance == null) return;
		_instance.ResetSessionState();
		Destroy(_instance.gameObject);
		_instance = null;
	}

	/// <summary>
	/// Destroys the mounted visor rig and clears the singleton reference on destruction.
	/// </summary>
	private void OnDestroy() {
		DestroyRig();
		ClearInstanceIfCurrent(this);
	}

	private static void ClearInstanceIfCurrent(HelmetVisorHudController candidate) {
		if (ReferenceEquals(_instance, candidate)) {
			_instance = null;
		}
	}

	/// <summary>
	/// Evaluates helmet/lenses power state, fades the optical HUD, and updates inertia, compass, and telemetry.
	/// </summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode) return;
		if (GameManager.GameState != GameState.Running) {
			if (_ui != null) ResetSessionState();
			return;
		}

		VisorFrameState state = VisorFrameState.Capture();
		_pipeline.TickUnmountedHousekeeping(in state, _ui);

		if (state.AnyActive) EnsureRigMounted();
		if (_ui == null || !_ui.Host.IsValid) return;

		// Respect vanilla's Hide HUD toggle (KeyMap.ToggleUi / '*') instantly without resetting boot state.
		if (!InventoryManager.ShowUi) {
			_ui.Host.SetActive(false);
			return;
		}

		UpdateMountedVisor(in state);
	}

	private void UpdateMountedVisor(in VisorFrameState state) {
		bool budgetSuitMode = _pipeline.AdvanceTimersAndBudgetMode(in state, _ui);
		float targetAlpha = state.AnyActive ? VisorEffectsUpdater.GetConfiguredOpacity() * state.CapDim : 0f;
		_powerAlpha = Mathf.MoveTowards(_powerAlpha, targetAlpha, Time.unscaledDeltaTime * PowerFadeSpeed);

		if (_powerAlpha <= 0.001f) {
			_ui.Host.SetActive(false);
			return;
		}

		_ui.Host.SetActive(true);
		_pipeline.RenderActiveFrame(_ui, in state, _powerAlpha, targetAlpha, budgetSuitMode);
	}

	/// <summary>
	/// Ensures the visor <see cref="VisorOverlayHost"/> is built and mounted under the active helmet overlay.
	/// </summary>
	private void EnsureRigMounted() {
		if (_ui != null && _ui.Host.IsMountedUnderCurrentOverlay()) return;

		DestroyRig();
		_ui = VisorHudBuilder.Build();
		_pipeline.ResetForRigRebuild();
	}

	/// <summary>
	/// Destroys the visor rig and resets all per-session telemetry and alert state.
	/// </summary>
	private void ResetSessionState() {
		DestroyRig();
		_pipeline.Reset();
		_powerAlpha = 0f;
	}

	/// <summary>
	/// Destroys the mounted <see cref="VisorOverlayHost"/>, ECG texture, and clears UI references.
	/// </summary>
	private void DestroyRig() {
		if (_ui != null) {
			if (_ui.EcgGraphic != null) _ui.EcgGraphic.ClearTrace();
			_ui.Host?.Destroy();
			_ui = null;
		}
	}
}
