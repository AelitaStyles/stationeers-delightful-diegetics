// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Threading;
using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Stationeers.SensoryKit;
using UnityEngine;
using Weather;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Drives the thread-safe IC10 <see cref="SoundAlert"/> inbox and below-compass storm, alert,
/// and cold-boot POST hazard banner for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed class VisorCompassBannerUpdater {
	private const float SoundAlertMinHoldDuration = 2.6f;
	private const float BannerAnimSpeed = 2.5f;

	// Thread-safe off-main-thread SoundAlert inbox for IC10 writes.
	private static readonly object SoundAlertLock = new();
	private static long _localEquippedSuitId;
	private static long _pendingSoundAlertSuitId;
	private static byte _pendingSoundAlertCode;

	private SoundAlert _activeSuitAlert;
	private float _suitAlertRemainingTime;
	private float _bannerAnimProgress;
	private float _bannerStripePhase;
	private string _bannerText = string.Empty;
	private Color _bannerColor = VisorHudBuilder.AmberPrimary;
	private bool _bannerAnimated;
	private bool _bannerCritical;

	/// <summary>
	/// Updates the locally equipped suit ReferenceId used to filter off-thread <see cref="SoundAlert"/> writes.
	/// </summary>
	public static void SetLocalEquippedSuitId(long suitReferenceId) {
		Interlocked.Exchange(ref _localEquippedSuitId, suitReferenceId);
	}

	/// <summary>
	/// Records a <see cref="SoundAlert"/> written to the local player's equipped suit (safe to call off-main-thread).
	/// Remote players' suits are ignored before locking so they cannot overwrite a local suit alert.
	/// </summary>
	public static void NotifySuitSoundAlert(long suitReferenceId, byte soundAlertCode) {
		if (suitReferenceId == 0 || suitReferenceId != Interlocked.Read(ref _localEquippedSuitId)) return;
		lock (SoundAlertLock) {
			_pendingSoundAlertSuitId = suitReferenceId;
			_pendingSoundAlertCode = soundAlertCode;
		}
	}

	/// <summary>Discards any queued off-thread sound alert while visor systems are inactive.</summary>
	public static void DrainPendingSoundAlert() {
		lock (SoundAlertLock) {
			_pendingSoundAlertSuitId = 0;
			_pendingSoundAlertCode = 0;
		}
	}

	/// <summary>Resets all banner and sound-alert state on world teardown.</summary>
	public void Reset() {
		_bannerAnimProgress = 0f;
		_bannerStripePhase = 0f;
		_activeSuitAlert = SoundAlert.None;
		_suitAlertRemainingTime = 0f;
		_bannerText = string.Empty;
		_bannerAnimated = false;
		_bannerCritical = false;
		SetLocalEquippedSuitId(0);
		DrainPendingSoundAlert();
	}

	/// <summary>
	/// Drives the below-compass alert banner with fading diagonal hazard stripes.
	/// </summary>
	public void Update(
		VisorHudBuilder.HudElements ui,
		Human human,
		ISuit suit,
		bool systemsActive,
		bool coldBootActive,
		float coldBootElapsed,
		bool coldBootIsRobot
	) {
		if (ui.CompassBannerRoot == null || ui.CompassBannerContent == null || ui.CompassBannerGroup == null) return;

		bool liveSoundAlert = UpdateSuitSoundAlertState(suit);
		bool wantBanner = ResolveBannerContent(
			human, suit, systemsActive, liveSoundAlert, coldBootActive, coldBootElapsed, coldBootIsRobot);

		if (!StepBannerVisibility(ui, wantBanner)) return;
		RenderBannerVisuals(ui);
	}

	private static void ConsumePendingSoundAlert(out long pendingId, out byte pendingCode) {
		lock (SoundAlertLock) {
			pendingId = _pendingSoundAlertSuitId;
			pendingCode = _pendingSoundAlertCode;
			_pendingSoundAlertSuitId = 0;
			_pendingSoundAlertCode = 0;
		}
	}

	private bool UpdateSuitSoundAlertState(ISuit suit) {
		long equippedSuitId = suit?.AsThing != null ? suit.AsThing.ReferenceId : 0;
		ConsumePendingSoundAlert(out long pendingId, out byte pendingCode);
		if (pendingCode != 0 && equippedSuitId != 0 && equippedSuitId == pendingId) {
			_activeSuitAlert = (SoundAlert)pendingCode;
			_suitAlertRemainingTime = SoundAlertMinHoldDuration;
		}

		ISoundAlert soundSuit = suit as ISoundAlert;
		bool liveSoundAlert = soundSuit != null && soundSuit.SoundAlert != 0;
		if (liveSoundAlert) {
			UpdateLiveSoundAlert((SoundAlert)soundSuit.SoundAlert);
		} else {
			DecayHeldSoundAlert();
		}
		return liveSoundAlert;
	}

	private void UpdateLiveSoundAlert(SoundAlert live) {
		if (live != _activeSuitAlert) {
			_activeSuitAlert = live;
			_suitAlertRemainingTime = SoundAlertMinHoldDuration;
		} else if (_suitAlertRemainingTime > 0f && !WorldManager.IsGamePaused) {
			_suitAlertRemainingTime = Mathf.Max(0f, _suitAlertRemainingTime - Time.unscaledDeltaTime);
		}
	}

	private void DecayHeldSoundAlert() {
		if (_suitAlertRemainingTime > 0f) {
			if (WorldManager.IsGamePaused) return;
			_suitAlertRemainingTime = Mathf.Max(0f, _suitAlertRemainingTime - Time.unscaledDeltaTime);
			if (_suitAlertRemainingTime <= 0f) {
				_activeSuitAlert = SoundAlert.None;
			}
			return;
		}
		_activeSuitAlert = SoundAlert.None;
	}

	private bool ResolveBannerContent(
		Human human,
		ISuit suit,
		bool systemsActive,
		bool liveSoundAlert,
		bool coldBootActive,
		float coldBootElapsed,
		bool coldBootIsRobot
	) {
		if (!systemsActive) return false;

		if (IsActiveStormAffecting(human)) {
			SetBannerState("STORM", VisorHudBuilder.CriticalRed, animated: true, critical: true);
			return true;
		}
		if ((liveSoundAlert || _suitAlertRemainingTime > 0f)
			&& TryMapSuitSoundAlert(_activeSuitAlert, out string label, out Color col, out bool crit)) {
			SetBannerState(label, col, animated: crit || col == VisorHudBuilder.WarningOrange, critical: crit);
			return true;
		}
		if (coldBootActive && coldBootElapsed >= VisorEffectsUpdater.ColdBootPostLockTime && coldBootElapsed < VisorEffectsUpdater.ColdBootBannerEndTime) {
			ApplyColdBootPostBanner(human, suit, coldBootIsRobot);
			return true;
		}
		return false;
	}

	private static bool IsActiveStormAffecting(Human human) =>
		human != null
		&& WeatherManager.IsWeatherEventRunning
		&& WeatherManager.CurrentEventAffects(human.transform.position.y);

	private void SetBannerState(string text, Color color, bool animated, bool critical) {
		_bannerText = text;
		_bannerColor = color;
		_bannerAnimated = animated;
		_bannerCritical = critical;
	}

	private void ApplyColdBootPostBanner(Human human, ISuit suit, bool coldBootIsRobot) {
		bool hasFault = VisorColdBootDiagnostics.HasHardwareWarning(human, suit, coldBootIsRobot);
		bool allowAnim = !SensoryConfig.EffectiveSensoryVisuals || SensoryConfig.EffectiveSensoryRadiationFlashes;
		string faultLabel = coldBootIsRobot ? "CHECK SYSTEMS" : "CHECK SUIT";
		SetBannerState(
			hasFault ? faultLabel : "SYSTEMS ONLINE",
			hasFault ? VisorHudBuilder.WarningOrange : VisorHudBuilder.AmberPrimary,
			animated: hasFault && allowAnim,
			critical: false
		);
	}

	private bool StepBannerVisibility(VisorHudBuilder.HudElements ui, bool wantBanner) {
		float target = wantBanner ? 1f : 0f;
		_bannerAnimProgress = Mathf.MoveTowards(_bannerAnimProgress, target, Time.unscaledDeltaTime * BannerAnimSpeed);

		if (_bannerAnimProgress <= 0.001f) {
			if (ui.CompassBannerRoot.activeSelf) ui.CompassBannerRoot.SetActive(false);
			return false;
		}
		if (!ui.CompassBannerRoot.activeSelf) ui.CompassBannerRoot.SetActive(true);
		return true;
	}

	private void RenderBannerVisuals(VisorHudBuilder.HudElements ui) {
		float inv = 1f - _bannerAnimProgress;
		float eased = 1f - inv * inv * inv;
		ui.CompassBannerContent.anchoredPosition = new Vector2(0f, Mathf.Lerp(40f, -9f, eased));

		float stripeScaleX = Mathf.Lerp(0.30f, 1f, eased);
		if (ui.CompassStripeLeftRect != null) ui.CompassStripeLeftRect.localScale = new Vector3(stripeScaleX, 1f, 1f);
		if (ui.CompassStripeRightRect != null) ui.CompassStripeRightRect.localScale = new Vector3(stripeScaleX, 1f, 1f);

		if (ui.CompassBannerLabel != null) {
			if (ui.CompassBannerLabel.text != _bannerText) ui.CompassBannerLabel.text = _bannerText;
			ui.CompassBannerLabel.color = _bannerColor;
		}

		UpdateBannerHazardStripes(ui);
		float pulse = _bannerCritical ? (0.86f + 0.14f * Mathf.Sin(Time.unscaledTime * 5.2f)) : 0.96f;
		ui.CompassBannerGroup.alpha = eased * pulse;
	}

	private void UpdateBannerHazardStripes(VisorHudBuilder.HudElements ui) {
		if (_bannerAnimated && !WorldManager.IsGamePaused) {
			float scrollSpeed = _bannerCritical ? 1.55f : 0.85f;
			_bannerStripePhase = Mathf.Repeat(_bannerStripePhase + Time.unscaledDeltaTime * scrollSpeed, 1f);
		}
		float uvOffset = _bannerAnimated ? _bannerStripePhase : 0f;

		if (ui.CompassStripeLeft != null) {
			ui.CompassStripeLeft.color = _bannerColor;
			ui.CompassStripeLeft.uvRect = new Rect(uvOffset, 0f, 5.5f, 1f);
		}
		if (ui.CompassStripeRight != null) {
			ui.CompassStripeRight.color = _bannerColor;
			ui.CompassStripeRight.uvRect = new Rect(-uvOffset, 0f, 5.5f, 1f);
		}
	}

	private static bool TryMapSuitSoundAlert(SoundAlert alert, out string label, out Color color, out bool isCritical) {
		(string Label, Color Color, bool IsCritical)? mapped = alert switch {
			SoundAlert.StormIncoming => ("STORM INCOMING", VisorHudBuilder.WarningOrange, false),
			SoundAlert.TraderIncoming => ("TRADER INCOMING", VisorHudBuilder.AmberPrimary, false),
			SoundAlert.TraderLanded => ("TRADER LANDED", VisorHudBuilder.AmberPrimary, false),
			SoundAlert.RocketLaunching => ("ROCKET LAUNCHING", VisorHudBuilder.AmberPrimary, false),
			SoundAlert.LiftOff => ("LIFT OFF", VisorHudBuilder.AmberPrimary, false),
			SoundAlert.AirlockCycling => ("AIRLOCK CYCLING", VisorHudBuilder.AmberPrimary, false),
			SoundAlert.Depressurising => ("DEPRESSURISING", VisorHudBuilder.WarningOrange, false),
			SoundAlert.Pressurising => ("PRESSURISING", VisorHudBuilder.AmberPrimary, false),
			SoundAlert.FireFireFire => ("FIRE DETECTED", VisorHudBuilder.CriticalRed, true),
			SoundAlert.Danger => ("DANGER", VisorHudBuilder.CriticalRed, true),
			SoundAlert.SystemFailure => ("SYSTEM FAILURE", VisorHudBuilder.CriticalRed, true),
			SoundAlert.MalfunctionDetected => ("MALFUNCTION", VisorHudBuilder.CriticalRed, true),
			SoundAlert.IntruderAlert => ("INTRUDER ALERT", VisorHudBuilder.CriticalRed, true),
			SoundAlert.Warning => ("WARNING", VisorHudBuilder.WarningOrange, false),
			SoundAlert.Alert => ("ALERT", VisorHudBuilder.WarningOrange, false),
			SoundAlert.PowerLow => ("POWER LOW", VisorHudBuilder.WarningOrange, false),
			SoundAlert.PressureHigh => ("PRESSURE HIGH", VisorHudBuilder.WarningOrange, false),
			SoundAlert.PressureLow => ("PRESSURE LOW", VisorHudBuilder.WarningOrange, false),
			SoundAlert.TemperatureHigh => ("TEMP HIGH", VisorHudBuilder.WarningOrange, false),
			SoundAlert.TemperatureLow => ("TEMP LOW", VisorHudBuilder.WarningOrange, false),
			SoundAlert.PollutantsDetected => ("POLLUTANTS", VisorHudBuilder.WarningOrange, false),
			SoundAlert.HighCarbonDioxide => ("HIGH CO2", VisorHudBuilder.WarningOrange, false),
			_ => null
		};
		if (mapped.HasValue) {
			(label, color, isCritical) = mapped.Value;
			return true;
		}
		label = string.Empty;
		color = VisorHudBuilder.AmberPrimary;
		isCritical = false;
		return false;
	}
}
