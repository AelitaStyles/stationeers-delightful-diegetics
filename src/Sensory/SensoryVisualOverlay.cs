// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Resolves progressive physiological and robotic visual symptoms through five non-competing
/// physical channels:
/// <list type="number">
/// <item><description>Retinal perfusion / peripheral tunnel (<c>CameraVignette.intensity</c>)</description></item>
/// <item><description>Cone starvation / colour washout (<c>CameraColorControl.Saturation</c>)</description></item>
/// <item><description>Photophobia glare vs metabolic dimming (<c>Brightness</c> &amp; <c>Contrast</c>)</description></item>
/// <item><description>Corneal focus &amp; optical dispersion (<c>blur</c> &amp; <c>chromaticAberration</c>)</description></item>
/// <item><description>Discrete sensor / vitreous hits (Bayer CMOS hot-pixels, phosphenes, ISO grain, sync tears)</description></item>
/// </list>
/// </summary>
internal sealed class SensoryVisualOverlay {
	private const int GrainTexSize = 256;
	private const int MaxFlashPool = 8;
	private const int MaxSyncBands = 3;

	private static readonly Color[] SyncBandColors = {
		new(0.52f, 0.94f, 1.00f, 0f),
		new(0.95f, 0.98f, 1.00f, 0f),
		new(1.00f, 0.74f, 0.32f, 0f)
	};

	/// <summary>
	/// Pooled radiation CMOS hot-pixel or cosmic-ray retinal phosphene particle.
	/// </summary>
	private struct FlashParticle {
		public RawImage Image;
		public RectTransform Rect;
		public float Timer;
		public float Duration;
		public float MaxAlpha;
	}

	private static readonly FieldInfo CameraVignetteField = AccessTools.Field(typeof(CameraController), "CameraVignette");
	private static FieldInfo _vignetteIntensityField;
	private static FieldInfo _vignetteBlurField;
	private static FieldInfo _vignetteChromaField;
	private static bool _vignetteFieldsResolved;

	private GameObject _canvasRoot;
	private CanvasGroup _rootGroup;
	private RawImage _grainImage;
	private RawImage[] _syncBandImages;
	private RectTransform[] _syncBandRects;
	private FlashParticle[] _flashes;

	private Texture2D _grainTex;
	private Texture2D _whiteTex;

	// Transient physiological & sensor timers
	private float _flinchPitch;
	private float _flinchRoll;
	private float _concussionPulse;
	private float _droidFaultPulse;
	private float _dryEyeTimer = 12f;
	private float _dryEyeWavePhase;
	private float _coldTearTimer = 6f;
	private float _coldTearWavePhase;
	private float _shiverBurstTimer;
	private float _shiverCooldown = 5f;
	private float _flashSpawnTimer = 1.2f;
	private float _tearTimer;
	private float _tearDuration = 0.08f;
	private float _tearAlpha;
	private float _grainScrollTimer;

	// Baseline post-process snapshots for clean restoration
	private bool _cameraOverridesApplied;
	private bool _hasCapturedColorBaseline;
	private float _vanillaContrast = 1f;
	private bool _hasCapturedVignetteBaseline;
	private float _vanillaChromaticAberration;

	/// <summary>
	/// Builds the non-raycasted ScreenSpaceOverlay canvas for discrete sensor/vitreous artefacts.
	/// </summary>
	public void Initialize(Transform parent) {
		if (GameManager.IsBatchMode || _canvasRoot != null) return;

		_grainTex = CreateIsoGrainTexture(GrainTexSize);
		_whiteTex = CreateSolidWhiteTexture();

		_canvasRoot = new GameObject("DD_SensoryVisualCanvas");
		_canvasRoot.transform.SetParent(parent, worldPositionStays: false);

		Canvas canvas = _canvasRoot.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = -50; // Behind UIKit modals, tooltips, and pause menus

		_rootGroup = _canvasRoot.AddComponent<CanvasGroup>();
		_rootGroup.interactable = false;
		_rootGroup.blocksRaycasts = false;
		_rootGroup.alpha = 1f;

		_grainImage = CreateFullScreenLayer(_canvasRoot.transform, "IsoGrain", _grainTex, new Color(1f, 1f, 1f, 0f));

		_syncBandImages = new RawImage[MaxSyncBands];
		_syncBandRects = new RectTransform[MaxSyncBands];
		for (int i = 0; i < MaxSyncBands; i++) {
			GameObject bandGo = new($"HSyncBand_{i}", typeof(RectTransform), typeof(RawImage));
			bandGo.transform.SetParent(_canvasRoot.transform, worldPositionStays: false);
			RectTransform bandRt = bandGo.GetComponent<RectTransform>();
			bandRt.anchorMin = new Vector2(0f, 0.5f);
			bandRt.anchorMax = new Vector2(1f, 0.5f);
			bandRt.sizeDelta = new Vector2(0f, 1.5f);
			RawImage bandImg = bandGo.GetComponent<RawImage>();
			bandImg.texture = _whiteTex;
			bandImg.color = SyncBandColors[i];
			bandImg.raycastTarget = false;
			_syncBandRects[i] = bandRt;
			_syncBandImages[i] = bandImg;
		}

		_flashes = new FlashParticle[MaxFlashPool];
		for (int i = 0; i < MaxFlashPool; i++) {
			GameObject fGo = new($"RadFlash_{i}", typeof(RectTransform), typeof(RawImage));
			fGo.transform.SetParent(_canvasRoot.transform, worldPositionStays: false);
			RectTransform rt = fGo.GetComponent<RectTransform>();
			rt.anchorMin = new Vector2(0.5f, 0.5f);
			rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.sizeDelta = new Vector2(3f, 3f);
			RawImage img = fGo.GetComponent<RawImage>();
			img.texture = _whiteTex;
			img.color = new Color(0.85f, 0.93f, 1f, 0f);
			img.raycastTarget = false;
			_flashes[i] = new FlashParticle { Image = img, Rect = rt };
		}
	}

	/// <summary>
	/// Updates discrete sensor/vitreous canvas hits and transient concussion, dry-eye, flinch, and shiver timers.
	/// </summary>
	public void Tick(in SensorySnapshot snap, float dt) {
		if (GameManager.IsBatchMode || _canvasRoot == null) return;

		float intensity = DiegeticsConfig.EffectiveSensoryVisualIntensity;
		if (!snap.Valid || intensity <= 0.001f || WorldManager.IsGamePaused || snap.IsDead || CameraController.CinematicMode) {
			ClearVisuals();
			return;
		}

		float clampedDt = Mathf.Min(dt, 0.1f);
		_rootGroup.alpha = 1f;

		// 1. Concussive optical shock (organic) vs decaying sensor-plane fault pulse (Droid)
		if (!snap.IsRobot) {
			if (snap.BruteHitIntensity > 0.06f) {
				_concussionPulse = Mathf.Clamp01(Mathf.Max(_concussionPulse, snap.BruteHitIntensity));
			}
			_droidFaultPulse = 0f;
		} else {
			float faultSpike = Mathf.Max(
				Mathf.Max(snap.DroidFaultIntensity, snap.StunSpikeIntensity),
				Mathf.Max(snap.BruteHitIntensity * 0.85f, snap.BurnTickIntensity * 0.75f)
			);
			if (faultSpike > 0.05f) {
				_droidFaultPulse = Mathf.Clamp01(Mathf.Max(_droidFaultPulse, faultSpike));
			}
			_concussionPulse = 0f;
		}
		_concussionPulse = Mathf.MoveTowards(_concussionPulse, 0f, clampedDt * 1.85f);
		_droidFaultPulse = Mathf.MoveTowards(_droidFaultPulse, 0f, clampedDt * 2.60f);

		// 2. Dehydration tear-film dry-eye blur wave (< ~14% hydration; clears like a blink)
		if (!snap.IsRobot && !snap.IsUnconscious && snap.Thirst > 0.52f) {
			if (_dryEyeWavePhase > 0f) {
				_dryEyeWavePhase = Mathf.MoveTowards(_dryEyeWavePhase, 0f, clampedDt / 1.6f);
			} else {
				_dryEyeTimer -= clampedDt;
				if (_dryEyeTimer <= 0f) {
					_dryEyeWavePhase = 1f;
					_dryEyeTimer = Mathf.Lerp(22f, 11f, snap.Thirst) * Random.Range(0.8f, 1.2f);
				}
			}
		} else {
			_dryEyeWavePhase = Mathf.MoveTowards(_dryEyeWavePhase, 0f, clampedDt * 2f);
			_dryEyeTimer = Mathf.Min(_dryEyeTimer, 10f);
		}

		// 2b. Cold-air lacrimation (watery-eye tear swell when Human helmet is open in cold air; clears like a blink)
		if (!snap.IsRobot && !snap.IsZrilian && !snap.IsUnconscious && !snap.HasClosedHelmet && snap.Hypothermia > 0.22f) {
			if (_coldTearWavePhase > 0f) {
				_coldTearWavePhase = Mathf.MoveTowards(_coldTearWavePhase, 0f, clampedDt / 2.4f);
			} else {
				_coldTearTimer -= clampedDt;
				if (_coldTearTimer <= 0f) {
					_coldTearWavePhase = 1f;
					_coldTearTimer = Mathf.Lerp(11f, 4.5f, snap.Hypothermia) * Random.Range(0.8f, 1.2f);
				}
			}
		} else {
			_coldTearWavePhase = Mathf.MoveTowards(_coldTearWavePhase, 0f, clampedDt * 2f);
			_coldTearTimer = Mathf.Min(_coldTearTimer, 5f);
		}

		// 3. Droid High-ISO / Thermal Dark-Current Grain (and faint CMOS noise floor on powered optics in heavy radiation)
		float grainDrive = snap.IsRobot
			? SoftUnion(
				Mathf.Max(snap.DroidPowerStrain * 0.90f, snap.DroidHullDamage * 0.65f),
				Mathf.Max(Mathf.Max(snap.DroidHeatStrain * 0.88f, snap.DroidCellDamage * 0.55f), snap.StunRatio * 0.85f)
			)
			: (snap.HasPoweredOptics ? snap.Radiation * 0.35f : 0f);
		float grainAlpha = Mathf.Clamp01(grainDrive * 0.16f * intensity);
		Color coolCmos = new(0.90f, 0.95f, 1.00f, grainAlpha);
		Color warmAmpGlow = new(1.00f, 0.78f, 0.74f, grainAlpha);
		_grainImage.color = snap.IsRobot ? Color.Lerp(coolCmos, warmAmpGlow, snap.DroidHeatStrain * 0.85f) : coolCmos;
		if (grainAlpha > 0.005f) {
			_grainScrollTimer += clampedDt;
			if (_grainScrollTimer >= 0.045f) {
				_grainScrollTimer = 0f;
				_grainImage.uvRect = new Rect(Random.value, Random.value, 3.5f, 2.0f);
			}
		}

		// 4. Droid Multi-Line Staggered H-Sync Glitch (gated by photosensitivity flash setting)
		if (snap.IsRobot && DiegeticsConfig.EffectiveSensoryRadiationFlashes && _syncBandRects != null) {
			float continuousSyncInstability = Mathf.Max(
				Mathf.Max(snap.DroidHullDamage > 0.38f ? snap.DroidHullDamage * 1.4f : 0f, snap.StunRatio > 0.30f ? snap.StunRatio * 2.2f : 0f),
				Mathf.Max(snap.DroidOnCapacitor ? 2.4f : 0f, snap.DroidSubmersion > 0.25f ? snap.DroidSubmersion * 1.5f : 0f)
			);
			if (snap.DroidFaultIntensity > 0.12f || (continuousSyncInstability > 0.05f && Random.value < clampedDt * continuousSyncInstability)) {
				_tearDuration = Random.Range(0.045f, 0.115f);
				_tearTimer = _tearDuration;
				float strength = Mathf.Max(snap.DroidFaultIntensity, Mathf.Clamp01(continuousSyncInstability * 0.55f));
				_tearAlpha = Mathf.Clamp01(strength * 0.30f * intensity);
				float baseY = Random.Range(0.14f, 0.86f);
				for (int i = 0; i < MaxSyncBands; i++) {
					float y = Mathf.Clamp(baseY + (i - 1) * Random.Range(0.008f, 0.026f), 0.06f, 0.94f);
					float xMin = Random.value < 0.35f ? Random.Range(0.0f, 0.28f) : 0f;
					float xMax = Random.value < 0.35f ? Random.Range(0.72f, 1.0f) : 1f;
					_syncBandRects[i].anchorMin = new Vector2(xMin, y);
					_syncBandRects[i].anchorMax = new Vector2(xMax, y);
					_syncBandRects[i].sizeDelta = new Vector2(0f, Random.Range(1.0f, 2.8f));
				}
			}
		} else if (!DiegeticsConfig.EffectiveSensoryRadiationFlashes) {
			_tearTimer = 0f;
		}
		if (_syncBandImages != null) {
			if (_tearTimer > 0f) {
				_tearTimer -= clampedDt;
				float decay = _tearDuration > 0f ? Mathf.Clamp01(_tearTimer / _tearDuration) : 0f;
				for (int i = 0; i < MaxSyncBands; i++) {
					Color c = SyncBandColors[i];
					c.a = _tearAlpha * decay * (i == 1 ? 1.0f : 0.72f);
					_syncBandImages[i].color = c;
				}
			} else {
				for (int i = 0; i < MaxSyncBands; i++) {
					Color c = SyncBandColors[i];
					c.a = 0f;
					_syncBandImages[i].color = c;
				}
			}
		}

		// 5. Radiation Bayer CMOS hot-pixels/streaks (optics/Droid) & Cosmic-Ray Phosphenes (naked eye)
		TickRadiationFlashes(in snap, clampedDt, intensity);

		// 6. Transient Motion Comfort (organic neck flinch vs critically damped Droid gimbal jolt)
		if (DiegeticsConfig.EffectiveSensoryMotionEffects && !snap.IsUnconscious && CanApplyCameraMotion()) {
			float hit = Mathf.Max(snap.BruteHitIntensity, snap.BurnTickIntensity * 0.65f);
			if (hit > 0.05f) {
				float joltScale = snap.IsRobot ? 0.72f : 1.0f;
				_flinchPitch += Random.Range(0.6f, 1.35f) * hit * joltScale * intensity;
				_flinchRoll += (Random.value < 0.5f ? -1f : 1f) * Random.Range(0.5f, 1.25f) * hit * joltScale * intensity;
			}
			float damp = Mathf.Exp(-clampedDt * (snap.IsRobot ? 22.0f : 9.0f));
			_flinchPitch *= damp;
			_flinchRoll *= damp;

			if (!snap.IsRobot && !snap.IsZrilian && !snap.SuppressShiver && snap.Hypothermia > 0.32f) {
				if (_shiverBurstTimer > 0f) {
					_shiverBurstTimer -= clampedDt;
				} else {
					_shiverCooldown -= clampedDt;
					if (_shiverCooldown <= 0f) {
						_shiverBurstTimer = Random.Range(0.45f, 0.95f);
						_shiverCooldown = Mathf.Lerp(9.0f, 3.2f, snap.Hypothermia) * Random.Range(0.75f, 1.25f);
					}
				}
			} else {
				_shiverBurstTimer = 0f;
			}
		} else {
			_flinchPitch = 0f;
			_flinchRoll = 0f;
			_shiverBurstTimer = 0f;
		}
	}

	/// <summary>
	/// Resolves all active conditions into non-competing scene-space post-processing channels
	/// (<c>CameraVignette</c> intensity/blur/chromaticAberration and <c>CameraColorControl</c>
	/// Saturation/Brightness/Contrast) plus optional standing first-person camera motion.
	/// </summary>
	public void ApplyCameraLateUpdate(in SensorySnapshot snap) {
		if (GameManager.IsBatchMode) return;

		float intensity = DiegeticsConfig.EffectiveSensoryVisualIntensity;
		if (!snap.Valid || intensity <= 0.001f || WorldManager.IsGamePaused || snap.IsDead || CameraController.CinematicMode) {
			RestoreCameraOverrides();
			return;
		}

		CameraController cam = CameraController.Instance;
		if (cam == null) return;

		float stunPoints = snap.StunRatio * 100f;
		float vanillaStunVig = Mathf.Lerp(0f, 0.5f, stunPoints / 80f);
		float vanillaStunBlur = Mathf.Lerp(0f, 1f, stunPoints / 50f);
		float vanillaStunSat = Mathf.Lerp(1f, 0f, stunPoints / 100f);
		float vanillaStunBright = Mathf.Lerp(0.98f, 0f, stunPoints / 100f);

		// Perfusion factor: stun, severe hypoxia, and blood-loss shock naturally attenuate heat photophobia
		float perfusion = (1f - snap.StunRatio) * (1f - snap.Hypoxia * 0.72f) * (1f - snap.Trauma * 0.50f);

		// --- Channels 2 & 3: Cone Saturation + Exposure / Photophobia Contrast ---
		if (cam.CameraColorControl != null) {
			if (!_hasCapturedColorBaseline) {
				_vanillaContrast = cam.CameraColorControl.Contrast;
				_hasCapturedColorBaseline = true;
			}

			float desat;
			if (!snap.IsRobot) {
				float hypoxiaDesat = snap.Hypoxia * (snap.IsZrilian ? 0.82f : 0.72f);
				float traumaDesat = snap.Trauma * 0.55f;
				float coldDesat = snap.Hypothermia * (snap.IsZrilian ? 0.54f : 0.42f);
				float hungerDesat = snap.Hunger * (0.24f + snap.Exertion01 * 0.10f);
				float thirstDesat = snap.Thirst * 0.24f;
				desat = SoftUnion(hypoxiaDesat, SoftUnion(traumaDesat, SoftUnion(coldDesat, Mathf.Max(hungerDesat, thirstDesat))));
			} else {
				desat = SoftUnion(
					SoftUnion(snap.DroidPowerStrain * 0.44f, snap.DroidHullDamage * 0.22f),
					Mathf.Max(snap.DroidHeatStrain * 0.24f, snap.DroidSubmersion * 0.30f)
				);
			}

			desat = SoftUnion(desat, snap.ExternalDesatFloor);
			cam.CameraColorControl.Saturation = Mathf.Clamp01(vanillaStunSat * (1f - desat * intensity));

			if (!snap.IsRobot) {
				float heatGlare = !snap.SuppressHeatGlare && snap.Hyperthermia > 0.12f
					? snap.Hyperthermia * (0.82f + snap.BeatPulse01 * 0.18f) * perfusion
					: 0f;
				float hypoxiaDim = snap.Hypoxia * (snap.IsZrilian ? 0.14f : 0.08f);
				float torporDim = snap.IsZrilian ? snap.Hypothermia * 0.12f : 0f;
				float metabolicDim = SoftUnion(
					SoftUnion(hypoxiaDim, torporDim),
					SoftUnion(snap.Trauma * 0.06f, snap.Hunger * (0.03f + snap.Exertion01 * 0.05f))
				);
				float coldFlatten = snap.Hypothermia * (snap.IsZrilian ? 0.16f : 0.09f);
				float fatigueFlatten = Mathf.Max(snap.Hunger, snap.Thirst) * 0.05f;

				float brightDelta = (heatGlare * 0.11f - metabolicDim) * intensity;
				float targetBright = Mathf.Clamp(vanillaStunBright + brightDelta * (1f - snap.StunRatio), 0f, 1.14f);
				cam.CameraColorControl.Brightness = targetBright;

				float contrastDelta = (heatGlare * 0.20f - coldFlatten - fatigueFlatten) * intensity;
				cam.CameraColorControl.Contrast = Mathf.Clamp(_vanillaContrast + contrastDelta, 0.5f, 2.2f);
			} else {
				// Cryogenic cold spikes cell internal resistance under actuator load; damaged cells introduce ripple
				float cryoLoadSag = snap.DroidCryoStrain * (0.04f + snap.Exertion01 * 0.08f);
				float cellRipple = snap.DroidCellDamage > 0.05f
					? Mathf.PerlinNoise(Time.unscaledTime * 24f, 6.7f) * 0.07f * snap.DroidCellDamage
					: 0f;
				float sagDim = (snap.DroidPowerStrain * (snap.DroidOnCapacitor ? 0.18f : 0.11f) + cryoLoadSag + cellRipple) * intensity;
				cam.CameraColorControl.Brightness = Mathf.Max(0f, vanillaStunBright - sagDim * (1f - snap.StunRatio));

				// CMOS thermal dark-current ("amp glow") lifts black levels and compresses dynamic range in high heat
				float darkCurrentFlatten = snap.DroidHeatStrain * 0.18f * intensity;
				cam.CameraColorControl.Contrast = Mathf.Clamp(_vanillaContrast - darkCurrentFlatten, 0.5f, 2.2f);
			}

			_cameraOverridesApplied = true;
		}

		// --- Channels 1 & 4: Retinal Perfusion Tunnel + Corneal Focus & Chromatic Dispersion ---
		if (TryGetCameraVignetteFields(cam, out object vignette)) {
			if (!_hasCapturedVignetteBaseline && _vignetteChromaField != null) {
				_vanillaChromaticAberration = (float)_vignetteChromaField.GetValue(vignette);
				_hasCapturedVignetteBaseline = true;
			}

			// Channel 1: Multiplicative scene-space peripheral tunnel (never paints muddy fog over snow/sky)
			float tunnelDrive;
			if (!snap.IsRobot) {
				float traumaTunnel = snap.Trauma * (0.62f + snap.BeatPulse01 * 0.26f);
				float hypoxiaTunnel = snap.Hypoxia * 0.78f;
				float torporTunnel = snap.IsZrilian ? snap.Hypothermia * 0.52f : 0f;
				float hungerTunnel = snap.Hunger * (0.28f + snap.Exertion01 * 0.22f);
				float thirstTunnel = snap.Thirst * 0.26f;
				tunnelDrive = SoftUnion(
					SoftUnion(hypoxiaTunnel, torporTunnel),
					SoftUnion(traumaTunnel, Mathf.Max(hungerTunnel, thirstTunnel))
				);
			} else {
				float powerVig = snap.DroidPowerStrain * (snap.DroidOnCapacitor ? 0.80f : 0.65f);
				tunnelDrive = SoftUnion(powerVig, Mathf.Max(snap.DroidHullDamage * 0.38f, snap.DroidCryoStrain * 0.30f));
			}

			tunnelDrive = SoftUnion(tunnelDrive, snap.ExternalTunnelFloor);
			float targetVig = Mathf.Max(vanillaStunVig, tunnelDrive * 0.46f * intensity);
			_vignetteIntensityField?.SetValue(vignette, targetVig);

			// Channel 4a: Peripheral focus blur (heat throb, toxins, Zrilian cold torpor / Human watery eyes, dry-eye blink, concussion)
			float blurDrive = 0f;
			float chromaDrive = 0f;
			if (!snap.IsRobot) {
				float slowWave = 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 1.9f);
				float heatBlur = Mathf.InverseLerp(0.20f, 1.0f, snap.Hyperthermia) * (0.30f + snap.BeatPulse01 * 0.14f);
				float toxBlur = Mathf.InverseLerp(0.15f, 1.0f, snap.Toxins) * 0.42f * slowWave;
				float tearSwell = Mathf.Sin(_coldTearWavePhase * Mathf.PI);
				float coldBlur;
				float coldTearChroma = 0f;
				if (snap.IsZrilian) {
					coldBlur = Mathf.InverseLerp(0.25f, 1.0f, snap.Hypothermia) * 0.28f;
				} else if (!snap.HasClosedHelmet) {
					float baseWatery = Mathf.InverseLerp(0.18f, 1.0f, snap.Hypothermia) * 0.36f;
					coldBlur = Mathf.Clamp01(baseWatery + tearSwell * snap.Hypothermia * 0.32f);
					coldTearChroma = (baseWatery * 0.9f + tearSwell * snap.Hypothermia * 1.1f);
				} else {
					// Sealed freezing suit: subtle ocular focus sluggishness at severe hypothermia
					coldBlur = Mathf.InverseLerp(0.40f, 1.0f, snap.Hypothermia) * 0.24f;
				}
				float dryEyeBlur = Mathf.Sin(_dryEyeWavePhase * Mathf.PI) * snap.Thirst * 0.24f;
				float concussionBlur = _concussionPulse * 0.38f;

				blurDrive = Mathf.Max(
					Mathf.Max(heatBlur, toxBlur),
					Mathf.Max(coldBlur, Mathf.Max(dryEyeBlur, concussionBlur))
				) * intensity;

				// Channel 4b: Optical chromatic dispersion (toxins diplopia, watery-eye prism, acute concussive hit punch)
				float toxChroma = Mathf.InverseLerp(0.12f, 1.0f, snap.Toxins) * 2.6f * slowWave;
				float concussionChroma = _concussionPulse * 3.4f;
				chromaDrive = Mathf.Max(Mathf.Max(toxChroma, coldTearChroma), concussionChroma) * intensity;
			} else {
				blurDrive = Mathf.Max(
					Mathf.Max(snap.DroidSubmersion * 0.32f, snap.DroidCryoStrain * 0.24f),
					Mathf.Max(snap.DroidHeatStrain * 0.18f, _droidFaultPulse * 0.22f)
				) * intensity;
				chromaDrive = Mathf.Max(
					Mathf.Max(_droidFaultPulse * 3.2f, snap.StunRatio * 2.4f),
					snap.DroidSubmersion * 0.9f
				) * intensity;
			}

			blurDrive = Mathf.Max(blurDrive, snap.ExternalBlurFloor * intensity);
			chromaDrive = Mathf.Max(chromaDrive, snap.ExternalChromaFloor * intensity);

			_vignetteBlurField?.SetValue(vignette, Mathf.Max(vanillaStunBlur, blurDrive));
			if (_vignetteChromaField != null) {
				_vignetteChromaField.SetValue(vignette, _vanillaChromaticAberration + chromaDrive);
			}

			_cameraOverridesApplied = true;
		}

		// --- Standing First-Person Camera Motion (impact flinch, cold shiver, heat-dizzy sway, toxin drift, Droid OIS jitter) ---
		if (DiegeticsConfig.EffectiveSensoryMotionEffects && CanApplyCameraMotion() && cam.MainCameraTransform != null) {
			float pitch = _flinchPitch;
			float roll = _flinchRoll;
			if (!snap.IsRobot) {
				if (_shiverBurstTimer > 0f) {
					float amp = Mathf.Lerp(0.05f, 0.18f, snap.Hypothermia) * intensity;
					float t = Time.unscaledTime * 44f;
					pitch += Mathf.Sin(t) * amp;
					roll += Mathf.Cos(t * 1.37f) * amp * 1.2f;
				}
				float dizzy = Mathf.Max(
					Mathf.InverseLerp(0.42f, 1.0f, snap.Hyperthermia),
					Mathf.InverseLerp(0.35f, 1.0f, snap.Toxins) * 0.85f
				);
				if (dizzy > 0.01f) {
					float swayAmp = dizzy * 0.32f * intensity;
					float t = Time.unscaledTime * 2.1f;
					pitch += Mathf.Sin(t * 0.78f) * swayAmp * 0.65f;
					roll += Mathf.Sin(t) * swayAmp;
				}
			} else if (_droidFaultPulse > 0.05f) {
				float oisAmp = _droidFaultPulse * 0.12f * intensity;
				float t = Time.unscaledTime * 68f;
				pitch += Mathf.Sin(t) * oisAmp;
				roll += Mathf.Cos(t * 1.43f) * oisAmp;
			}

			if (Mathf.Abs(pitch) > 0.002f || Mathf.Abs(roll) > 0.002f) {
				cam.MainCameraTransform.localRotation *= Quaternion.Euler(-pitch, 0f, roll);
			}
		}
	}

	/// <summary>
	/// Combines two normalised [0..1] contributions smoothly via <c>1 - (1 - a)(1 - b)</c>.
	/// </summary>
	private static float SoftUnion(float a, float b) => 1f - (1f - Mathf.Clamp01(a)) * (1f - Mathf.Clamp01(b));

	/// <summary>
	/// Returns <c>true</c> only when the local camera is in standing first-person mode where
	/// <see cref="CameraController"/> overwrites <see cref="CameraController.MainCameraTransform"/>
	/// rotation every frame.
	/// </summary>
	private static bool CanApplyCameraMotion() {
		return !CameraController.IsThirdPerson
			&& !CameraController.CinematicMode
			&& !Cursor.visible
			&& InventoryManager.Parent?.ParentSlot == null;
	}

	/// <summary>
	/// Restores camera overrides, hides overlays, and forgets captured post-process baselines on world teardown
	/// so the next world captures fresh baselines from its own <see cref="CameraController"/>.
	/// </summary>
	public void ClearSessionState() {
		ClearVisuals();
		_hasCapturedColorBaseline = false;
		_hasCapturedVignetteBaseline = false;
	}

	/// <summary>
	/// Immediately hides all discrete overlay elements, restores camera post-process overrides,
	/// and resets transient timers.
	/// </summary>
	public void ClearVisuals() {
		RestoreCameraOverrides();
		if (_rootGroup != null) _rootGroup.alpha = 0f;
		_flinchPitch = 0f;
		_flinchRoll = 0f;
		_concussionPulse = 0f;
		_droidFaultPulse = 0f;
		_dryEyeWavePhase = 0f;
		_coldTearWavePhase = 0f;
		_shiverBurstTimer = 0f;
		_tearTimer = 0f;
		if (_syncBandImages != null) {
			for (int i = 0; i < _syncBandImages.Length; i++) {
				if (_syncBandImages[i] != null) {
					Color sc = SyncBandColors[i];
					sc.a = 0f;
					_syncBandImages[i].color = sc;
				}
			}
		}
		if (_flashes != null) {
			for (int i = 0; i < _flashes.Length; i++) {
				_flashes[i].Timer = 0f;
				if (_flashes[i].Image != null) {
					Color c = _flashes[i].Image.color;
					c.a = 0f;
					_flashes[i].Image.color = c;
				}
			}
		}
	}

	/// <summary>
	/// Restores <see cref="CameraController.CameraColorControl"/> and <c>CameraVignette</c> fields
	/// to vanilla's stun/baseline targets when sensory visuals are disabled mid-game, paused, or torn down.
	/// </summary>
	private void RestoreCameraOverrides() {
		if (!_cameraOverridesApplied) return;
		_cameraOverridesApplied = false;

		CameraController cam = CameraController.Instance;
		if (cam == null) return;

		Human human = InventoryManager.ParentHuman;
		float stun = 0f;
		if (human?.DamageState != null) {
			stun = human.IsDead ? human.DamageState.MaxDamage : human.DamageState.Stun;
		}

		if (cam.CameraColorControl != null) {
			cam.CameraColorControl.Saturation = Mathf.Lerp(1f, 0f, stun / 100f);
			cam.CameraColorControl.Brightness = human != null ? Mathf.Lerp(0.98f, 0f, stun / 100f) : 0.95f;
			if (_hasCapturedColorBaseline) {
				cam.CameraColorControl.Contrast = _vanillaContrast;
			}
		}

		if (TryGetCameraVignetteFields(cam, out object vignette)) {
			_vignetteIntensityField?.SetValue(vignette, Mathf.Lerp(0f, 0.5f, stun / 80f));
			_vignetteBlurField?.SetValue(vignette, Mathf.Lerp(0f, 1f, stun / 50f));
			if (_hasCapturedVignetteBaseline && _vignetteChromaField != null) {
				_vignetteChromaField.SetValue(vignette, _vanillaChromaticAberration);
			}
		}
	}

	/// <summary>
	/// Resolves <c>intensity</c>, <c>blur</c>, and <c>chromaticAberration</c> fields on
	/// <see cref="CameraController"/>'s vignette component via cached reflection.
	/// </summary>
	private static bool TryGetCameraVignetteFields(CameraController cam, out object vignette) {
		vignette = CameraVignetteField?.GetValue(cam);
		if (vignette == null) return false;

		if (!_vignetteFieldsResolved) {
			_vignetteFieldsResolved = true;
			System.Type t = vignette.GetType();
			_vignetteIntensityField = AccessTools.Field(t, "intensity");
			_vignetteBlurField = AccessTools.Field(t, "blur");
			_vignetteChromaField = AccessTools.Field(t, "chromaticAberration");
		}
		return true;
	}

	/// <summary>
	/// Destroys generated textures, restores camera overrides, and destroys the overlay canvas on shutdown.
	/// </summary>
	public void Dispose() {
		RestoreCameraOverrides();
		if (_canvasRoot != null) {
			Object.Destroy(_canvasRoot);
			_canvasRoot = null;
		}
		if (_grainTex != null) { Object.Destroy(_grainTex); _grainTex = null; }
		if (_whiteTex != null) { Object.Destroy(_whiteTex); _whiteTex = null; }
		_rootGroup = null;
		_grainImage = null;
		_syncBandImages = null;
		_syncBandRects = null;
		_flashes = null;
		_hasCapturedColorBaseline = false;
		_hasCapturedVignetteBaseline = false;
	}

	/// <summary>
	/// Spawns and animates Bayer CMOS radiation hot-pixels/streaks (optics/Droid) or rare
	/// blue-white cosmic-ray retinal phosphenes (naked organic eyes).
	/// </summary>
	private void TickRadiationFlashes(in SensorySnapshot snap, float dt, float intensity) {
		if (_flashes == null) return;

		bool allowFlashes = DiegeticsConfig.EffectiveSensoryRadiationFlashes && snap.Radiation > 0.08f;
		if (allowFlashes) {
			_flashSpawnTimer -= dt;
			if (_flashSpawnTimer <= 0f) {
				bool opticCmos = snap.HasPoweredOptics || snap.IsRobot;
				float rate = opticCmos
					? Mathf.Lerp(1.2f, 15f, snap.Radiation * snap.Radiation)
					: Mathf.Lerp(0.18f, 1.4f, snap.Radiation);
				_flashSpawnTimer = Mathf.Max(0.045f, (1f / rate) * Random.Range(0.5f, 1.6f));
				SpawnFlash(opticCmos, snap.Radiation, intensity);
			}
		}

		for (int i = 0; i < _flashes.Length; i++) {
			ref FlashParticle p = ref _flashes[i];
			if (p.Timer <= 0f) continue;
			p.Timer -= dt;
			float u = p.Duration > 0f ? Mathf.Clamp01(p.Timer / p.Duration) : 0f;
			Color c = p.Image.color;
			c.a = u * p.MaxAlpha;
			p.Image.color = c;
		}
	}

	/// <summary>
	/// Activates a pooled flash particle as either a Bayer CMOS hot-pixel/readout streak or a retinal phosphene.
	/// </summary>
	private void SpawnFlash(bool opticCmos, float radSeverity, float intensity) {
		for (int i = 0; i < _flashes.Length; i++) {
			ref FlashParticle p = ref _flashes[i];
			if (p.Timer > 0f) continue;

			// Keep flashes clear of the dead-centre crosshair
			float ax = Random.Range(0.05f, 0.95f);
			float ay = Random.Range(0.05f, 0.95f);
			if (Mathf.Abs(ax - 0.5f) < 0.14f && Mathf.Abs(ay - 0.5f) < 0.14f) {
				ax = ax < 0.5f ? 0.22f : 0.78f;
			}
			p.Rect.anchorMin = new Vector2(ax, ay);
			p.Rect.anchorMax = new Vector2(ax, ay);
			p.Rect.anchoredPosition = Vector2.zero;

			if (opticCmos) {
				bool isStreak = radSeverity > 0.45f && Random.value < 0.28f;
				p.Rect.sizeDelta = isStreak ? new Vector2(Random.Range(18f, 68f), 1.2f) : new Vector2(Random.Range(1.5f, 3.2f), Random.Range(1.5f, 3.2f));
				p.Rect.localRotation = Quaternion.identity;
				p.Duration = Random.Range(0.035f, 0.095f);
				p.MaxAlpha = Mathf.Clamp01(Mathf.Lerp(0.32f, 0.72f, radSeverity) * intensity);

				// Real Bayer-array CMOS radiation strikes occasionally saturate a single R/G/B photosite
				float roll = Random.value;
				Color hitCol = !isStreak && roll < 0.12f ? new Color(1.0f, 0.28f, 0.22f, p.MaxAlpha)
					: !isStreak && roll < 0.26f ? new Color(0.30f, 1.0f, 0.42f, p.MaxAlpha)
					: !isStreak && roll < 0.34f ? new Color(0.35f, 0.62f, 1.0f, p.MaxAlpha)
					: new Color(0.96f, 0.98f, 1.0f, p.MaxAlpha);
				p.Image.color = hitCol;
			} else {
				// Subtle blue-white cosmic-ray retinal phosphene pinprick/micro-streak
				p.Rect.sizeDelta = new Vector2(Random.Range(4f, 14f), 1.8f);
				p.Rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 180f));
				p.Duration = Random.Range(0.08f, 0.16f);
				p.MaxAlpha = Mathf.Clamp01(Mathf.Lerp(0.14f, 0.34f, radSeverity) * intensity);
				p.Image.color = new Color(0.72f, 0.86f, 1.0f, p.MaxAlpha);
			}

			p.Timer = p.Duration;
			return;
		}
	}

	/// <summary>
	/// Creates a stretched, non-raycasted full-screen <see cref="RawImage"/> layer.
	/// </summary>
	private static RawImage CreateFullScreenLayer(Transform parent, string name, Texture2D tex, Color color) {
		GameObject go = new(name, typeof(RectTransform), typeof(RawImage));
		go.transform.SetParent(parent, worldPositionStays: false);
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = Vector2.zero;
		rt.anchorMax = Vector2.one;
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
		RawImage img = go.GetComponent<RawImage>();
		img.texture = tex;
		img.color = color;
		img.raycastTarget = false;
		return img;
	}

	/// <summary>
	/// Generates a tileable monochrome high-ISO sensor grain texture for Droid undervoltage/damage.
	/// </summary>
	private static Texture2D CreateIsoGrainTexture(int size) {
		Texture2D tex = new(size, size, TextureFormat.RGBA32, mipChain: false) {
			name = "DD_SensoryIsoGrain",
			wrapMode = TextureWrapMode.Repeat,
			filterMode = FilterMode.Point
		};
		Color32[] px = new Color32[size * size];
		System.Random rng = new(9001);
		for (int i = 0; i < px.Length; i++) {
			byte v = (byte)rng.Next(40, 255);
			byte a = (byte)(rng.Next(0, 100) < 35 ? rng.Next(80, 220) : 0);
			px[i] = new Color32(v, v, v, a);
		}
		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}

	/// <summary>
	/// Generates a 1×1 solid white texture for procedural streaks and phosphenes.
	/// </summary>
	private static Texture2D CreateSolidWhiteTexture() {
		Texture2D tex = new(1, 1, TextureFormat.RGBA32, mipChain: false) { name = "DD_SensoryWhite" };
		tex.SetPixel(0, 0, Color.white);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}
}
