// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using DelightfulDiegetics.Compat;
using UnityEngine;
using Weather;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Suit alerts, hazard notifications, and Comms integration partial for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed partial class HelmetVisorHudController {
	/// <summary>
	/// Smoothly slides the compass tape markers horizontally and updates the numeric heading readout.
	/// </summary>
	private void UpdateCompass(Human human) {
		if (human == null) return;
		Camera cam = Camera.main;
		Transform refTransform = cam != null ? cam.transform : human.transform;
		float heading = Mathf.Repeat(refTransform.eulerAngles.y, 360f);
		int deg = Mathf.RoundToInt(heading) % 360;

		if (deg != _lastHeadingDeg) {
			_lastHeadingDeg = deg;
			_ui.CompassHeading.text = $"{deg:000}°";
		}

		float halfWidth = VisorHudBuilder.CompassTapeHalfWidth;
		float pxPerDeg = VisorHudBuilder.CompassPixelsPerDegree;
		List<VisorHudBuilder.CompassMarkerSlot> markers = _ui.CompassMarkers;

		for (int i = 0; i < markers.Count; i++) {
			VisorHudBuilder.CompassMarkerSlot marker = markers[i];
			float delta = Mathf.DeltaAngle(heading, marker.Degrees);
			float x = delta * pxPerDeg;
			float distFromEdge = halfWidth - Mathf.Abs(x);

			if (distFromEdge <= 0f) {
				if (marker.Rect.gameObject.activeSelf) {
					marker.Rect.gameObject.SetActive(false);
				}
				continue;
			}

			if (!marker.Rect.gameObject.activeSelf) {
				marker.Rect.gameObject.SetActive(true);
			}

			Vector2 pos = marker.Rect.anchoredPosition;
			pos.x = x;
			marker.Rect.anchoredPosition = pos;

			float edgeFade = Mathf.Clamp01(distFromEdge / CompassEdgeFadeWidth);
			Color col = marker.BaseColor;
			col.a *= edgeFade;
			marker.Graphic.color = col;
		}
	}

	/// <summary>
	/// Drives the below-compass alert banner with fading diagonal hazard stripes:
	/// automatically displays red <c>STORM</c> when an active storm is hitting the player, or
	/// displays <see cref="AdvancedSuit.SoundAlert"/> alerts (e.g. orange <c>STORM INCOMING</c>,
	/// amber <c>TRADER INCOMING</c> / <c>TRADER LANDED</c>) sent via suit IC10 or a paired transmitter.
	/// </summary>
	private void UpdateCompassBanner(Human human, ISuit suit, bool systemsActive) {
		if (_ui.CompassBannerRoot == null || _ui.CompassBannerContent == null || _ui.CompassBannerGroup == null) return;

		// Consume any pending off-thread SoundAlert pulse for the local player's equipped suit (SuitBase or legacy AdvancedSuit).
		ISoundAlert soundSuit = suit as ISoundAlert;
		long equippedSuitId = suit?.AsThing != null ? suit.AsThing.ReferenceId : 0;
		long pendingId;
		byte pendingCode;
		lock (SoundAlertLock) {
			pendingId = _pendingSoundAlertSuitId;
			pendingCode = _pendingSoundAlertCode;
			_pendingSoundAlertSuitId = 0;
			_pendingSoundAlertCode = 0;
		}
		if (pendingCode != 0 && equippedSuitId != 0 && equippedSuitId == pendingId) {
			_activeSuitAlert = (SoundAlert)pendingCode;
			_suitAlertRemainingTime = SoundAlertMinHoldDuration;
		}

		// While SoundAlert is actively non-zero, keep the banner shown; once it returns to 0,
		// count down any remaining minimum readability hold and retract cleanly back into the compass line.
		bool liveSoundAlert = soundSuit != null && soundSuit.SoundAlert != 0;
		if (liveSoundAlert) {
			SoundAlert live = (SoundAlert)soundSuit.SoundAlert;
			if (live != _activeSuitAlert) {
				_activeSuitAlert = live;
				_suitAlertRemainingTime = SoundAlertMinHoldDuration;
			} else if (_suitAlertRemainingTime > 0f && !WorldManager.IsGamePaused) {
				_suitAlertRemainingTime = Mathf.Max(0f, _suitAlertRemainingTime - Time.unscaledDeltaTime);
			}
		} else if (_suitAlertRemainingTime > 0f && !WorldManager.IsGamePaused) {
			_suitAlertRemainingTime = Mathf.Max(0f, _suitAlertRemainingTime - Time.unscaledDeltaTime);
			if (_suitAlertRemainingTime <= 0f) {
				_activeSuitAlert = SoundAlert.None;
			}
		} else if (_activeSuitAlert != SoundAlert.None) {
			_activeSuitAlert = SoundAlert.None;
		}

		bool activeStorm = systemsActive
			&& human != null
			&& WeatherManager.IsWeatherEventRunning
			&& WeatherManager.CurrentEventAffects(human.transform.position.y);

		bool wantBanner = false;
		if (activeStorm) {
			wantBanner = true;
			_bannerText = "STORM";
			_bannerColor = VisorHudBuilder.CriticalRed;
			_bannerAnimated = true;
			_bannerCritical = true;
		} else if (systemsActive && (liveSoundAlert || _suitAlertRemainingTime > 0f)
			&& TryMapSuitSoundAlert(_activeSuitAlert, out string label, out Color col, out bool crit)) {
			wantBanner = true;
			_bannerText = label;
			_bannerColor = col;
			_bannerCritical = crit;
			_bannerAnimated = crit || col == VisorHudBuilder.WarningOrange;
		}

		float target = wantBanner ? 1f : 0f;
		_bannerAnimProgress = Mathf.MoveTowards(_bannerAnimProgress, target, Time.unscaledDeltaTime * BannerAnimSpeed);

		if (_bannerAnimProgress <= 0.001f) {
			if (_ui.CompassBannerRoot.activeSelf) {
				_ui.CompassBannerRoot.SetActive(false);
			}
			return;
		}

		if (!_ui.CompassBannerRoot.activeSelf) {
			_ui.CompassBannerRoot.SetActive(true);
		}

		// Emerge from the CompassRule hairline, glide smoothly down past the heading, and rest cleanly below it.
		float eased = 1f - (1f - _bannerAnimProgress) * (1f - _bannerAnimProgress) * (1f - _bannerAnimProgress);
		_ui.CompassBannerContent.anchoredPosition = new Vector2(0f, Mathf.Lerp(40f, -9f, eased));

		float stripeScaleX = Mathf.Lerp(0.30f, 1f, eased);
		if (_ui.CompassStripeLeftRect != null) {
			_ui.CompassStripeLeftRect.localScale = new Vector3(stripeScaleX, 1f, 1f);
		}
		if (_ui.CompassStripeRightRect != null) {
			_ui.CompassStripeRightRect.localScale = new Vector3(stripeScaleX, 1f, 1f);
		}

		if (_ui.CompassBannerLabel != null) {
			_ui.CompassBannerLabel.text = _bannerText;
			_ui.CompassBannerLabel.color = _bannerColor;
		}

		// Scroll diagonal hazard stripes smoothly outward on orange (warning) and red (critical) alerts.
		if (_bannerAnimated && !WorldManager.IsGamePaused) {
			float scrollSpeed = _bannerCritical ? 1.55f : 0.85f;
			_bannerStripePhase = Mathf.Repeat(_bannerStripePhase + Time.unscaledDeltaTime * scrollSpeed, 1f);
		}
		float uvOffset = _bannerAnimated ? _bannerStripePhase : 0f;

		if (_ui.CompassStripeLeft != null) {
			_ui.CompassStripeLeft.color = _bannerColor;
			_ui.CompassStripeLeft.uvRect = new Rect(uvOffset, 0f, 5.5f, 1f);
		}
		if (_ui.CompassStripeRight != null) {
			_ui.CompassStripeRight.color = _bannerColor;
			_ui.CompassStripeRight.uvRect = new Rect(-uvOffset, 0f, 5.5f, 1f);
		}

		float pulse = _bannerCritical ? (0.86f + 0.14f * Mathf.Sin(Time.unscaledTime * 5.2f)) : 0.96f;
		_ui.CompassBannerGroup.alpha = eased * pulse;
	}

	/// <summary>
	/// Maps an <see cref="AdvancedSuit.SoundAlert"/> value to a below-compass visor banner label and colour.
	/// </summary>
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

	/// <summary>
	/// Records a formatted chat transmission into the rolling visor <c>COMMS</c> buffer.
	/// </summary>
	private void AddCommsMessage(string displayName, string chatText, bool isLocal) {
		string formatted = CommsTextFormatter.FormatVisorCommsLine(displayName, chatText, isLocal);

		while (_commsEntries.Count >= VisorHudBuilder.MaxCommsMessages) {
			_commsEntries.RemoveAt(0);
		}
		_commsEntries.Add(new CommsEntry {
			FormattedText = formatted,
			IsLocal = isLocal,
			Age = 0f
		});
	}

	/// <summary>
	/// Updates the top-left 3D visor <c>COMMS</c> panel: ages and fades chat transmissions, mirrors
	/// <c>Player Communications</c> voice mode when installed, and hides cleanly when idle.
	/// </summary>
	private void UpdateCommsPanel(bool systemsActive) {
		if (_ui?.CommsContainer == null || _ui.CommsGroup == null) return;

		float dt = WorldManager.IsGamePaused ? 0f : Time.unscaledDeltaTime;
		for (int i = _commsEntries.Count - 1; i >= 0; i--) {
			_commsEntries[i].Age += dt;
			if (_commsEntries[i].Age >= CommsTotalDuration) {
				_commsEntries.RemoveAt(i);
			}
		}

		string voiceLabel = null;
		bool hasVoiceMode = systemsActive && CommsModCompat.TryGetVoiceModeLabel(out voiceLabel);
		bool showPanel = systemsActive && (_commsEntries.Count > 0 || hasVoiceMode);

		if (!showPanel) {
			if (_ui.CommsContainer.activeSelf) {
				_ui.CommsContainer.SetActive(false);
			}
			_ui.CommsGroup.alpha = 0f;
			return;
		}

		if (!_ui.CommsContainer.activeSelf) {
			_ui.CommsContainer.SetActive(true);
		}

		if (_ui.CommsVoiceLabel != null) {
			_ui.CommsVoiceLabel.text = hasVoiceMode ? $"VOX {voiceLabel}" : string.Empty;
		}

		float peakAlpha = hasVoiceMode ? 0.85f : 0f;
		for (int i = 0; i < _ui.CommsSlots.Count; i++) {
			VisorHudBuilder.CommsMessageSlot slot = _ui.CommsSlots[i];
			if (i < _commsEntries.Count) {
				CommsEntry entry = _commsEntries[i];
				float msgAlpha = entry.Age <= CommsHoldDuration
					? 1f
					: Mathf.Clamp01(1f - (entry.Age - CommsHoldDuration) / CommsFadeDuration);
				peakAlpha = Mathf.Max(peakAlpha, msgAlpha);

				if (!slot.Root.activeSelf) slot.Root.SetActive(true);
				slot.Group.alpha = msgAlpha;
				slot.Pip.color = entry.IsLocal ? VisorHudBuilder.AmberDim : VisorHudBuilder.AmberPrimary;
				if (slot.Text.text != entry.FormattedText) {
					slot.Text.text = entry.FormattedText;
				}
			} else if (slot.Root.activeSelf) {
				slot.Root.SetActive(false);
			}
		}

		_ui.CommsGroup.alpha = peakAlpha;
	}

	/// <summary>
	/// Detects when the player tries to engage an attached jetpack whose tank or battery is empty,
	/// triggering a top-right slide-in warning. Never triggers if no jetpack is attached.
	/// </summary>
	private void UpdateJetpackEmptyAttempt(Human human, bool systemsActive) {
		if (!systemsActive || human == null || !human.TryGetJetpack(out Jetpack jetpack) || jetpack == null) {
			_jetpackEmptyWarnTimer = 0f;
			return;
		}

		bool isEmpty = IsJetpackEmpty(jetpack);
		if (!isEmpty) {
			_jetpackEmptyWarnTimer = 0f;
			return;
		}

		bool attempted = jetpack.JetPackActivate || KeyManager.GetButtonDown(KeyMap.Jetpack);
		if (attempted) {
			bool wasInactive = _jetpackEmptyWarnTimer <= 0f;
			_jetpackEmptyWarnTimer = JetpackEmptyWarnDuration;
			if (wasInactive) {
				_nextTelemetryTime = 0f;
			}
		} else if (_jetpackEmptyWarnTimer > 0f && !WorldManager.IsGamePaused) {
			_jetpackEmptyWarnTimer = Mathf.Max(0f, _jetpackEmptyWarnTimer - Time.unscaledDeltaTime);
			if (_jetpackEmptyWarnTimer <= 0f) {
				_nextTelemetryTime = 0f;
			}
		}
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="jetpack"/> has no usable propellant or battery charge.
	/// </summary>
	private static bool IsJetpackEmpty(Jetpack jetpack) {
		if (jetpack == null) return false;
		if (jetpack.IsGasPowered) {
			if (jetpack.PropellentSlot == null
				|| !jetpack.PropellentSlot.Contains(out GasCanister propCan)
				|| propCan.InternalAtmosphere == null) {
				return true;
			}
			return propCan.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() < 50f;
		}
		if (jetpack is JetpackElectric elecJet) {
			return elecJet.Battery == null || elecJet.Battery.PowerStored <= 0f;
		}
		return !jetpack.HasPropellent;
	}

	/// <summary>
	/// Polls active <see cref="StatusUpdates.AllStatusUpdates"/> entries to populate the top-right
	/// contextual warning strip and enqueue centre-visor escalation banners on severity transitions.
	/// Aggregates peak severity per alert name because Warning and Critical entries share a <c>DisplayName</c>.
	/// </summary>
	private void UpdateActiveWarnings() {
		List<StatusUpdate> all = StatusUpdates.AllStatusUpdates;
		if (all == null || StatusUpdates.firstTime) {
			HideWarningBadgesFrom(0);
			return;
		}

		_currentAlertSeverity.Clear();
		_activeAlertUpdates.Clear();

		StatusUpdates suMgr = StatusUpdates.Instance;
		for (int i = 0; i < all.Count; i++) {
			StatusUpdate su = all[i];
			if (su == null || string.IsNullOrEmpty(su.DisplayName)) continue;
			if (su.Type != StatusUpdateType.Warning && su.Type != StatusUpdateType.Critical) continue;

			bool active = su._lastFlashState || su._lastStaticState;
			int severity = !active ? 0 : (su.Type == StatusUpdateType.Critical ? 2 : 1);
			string key = GetAlertFamilyKey(suMgr, su);

			if (!_currentAlertSeverity.TryGetValue(key, out int existing) || severity > existing) {
				_currentAlertSeverity[key] = severity;
				if (active) {
					_activeAlertUpdates[key] = su;
				}
			}
		}

		// Inject synthetic top-right warning when the player attempts to use an attached empty jetpack.
		_currentAlertSeverity[JetpackEmptyAlertKey] = _jetpackEmptyWarnTimer > 0f ? 2 : 0;
		if (_jetpackEmptyWarnTimer > 0f) {
			_lastAlertLabel[JetpackEmptyAlertKey] = "JETPACK EMPTY";
		}

		bool canAnimateNewAlert = _helmetActiveElapsedTime >= InitialAlertAnimSuppressSeconds;
		foreach (KeyValuePair<string, int> pair in _currentAlertSeverity) {
			_lastAlertSeverity.TryGetValue(pair.Key, out int prevSeverity);
			_lastAlertSeverity[pair.Key] = pair.Value;

			if (pair.Value == 0) {
				_alertAnimElapsed.Remove(pair.Key);
				if (prevSeverity > 0 && (canAnimateNewAlert || pair.Key == JetpackEmptyAlertKey)) {
					EnqueueExitingAlert(pair.Key, prevSeverity == 2);
				}
			} else {
				if (_activeAlertUpdates.TryGetValue(pair.Key, out StatusUpdate activeSu)) {
					_lastAlertLabel[pair.Key] = FormatAlertLabel(activeSu);
				}
				RemoveExitingAlert(pair.Key);
				if (pair.Value > prevSeverity) {
					bool animate = canAnimateNewAlert || pair.Key == JetpackEmptyAlertKey;
					_alertAnimElapsed[pair.Key] = animate ? 0f : AlertTotalAnimDuration;
				}
			}
		}

		RebuildVisibleWarningBadges();
	}

	/// <summary>
	/// Rebuilds the visible warning badge slots from active alerts (criticals first) followed by swiping-out alerts.
	/// </summary>
	private void RebuildVisibleWarningBadges() {
		int slotIdx = 0;

		// Render critical alerts before warnings so critical alarms always take priority slots.
		FillWarningBadges(targetSeverity: 2, ref slotIdx);
		FillWarningBadges(targetSeverity: 1, ref slotIdx);

		for (int i = 0; i < _exitingAlerts.Count && slotIdx < _ui.WarningBadges.Count; i++) {
			ExitingAlert exiting = _exitingAlerts[i];
			VisorHudBuilder.WarningBadgeSlot badge = _ui.WarningBadges[slotIdx++];
			Color col = exiting.IsCritical ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange;
			badge.Root.SetActive(true);
			badge.ActiveKey = exiting.Key;
			badge.IsCritical = exiting.IsCritical;
			badge.Label.text = exiting.Label;
			badge.AccentBar.color = col;
		}

		HideWarningBadgesFrom(slotIdx);
	}

	/// <summary>
	/// Queues a cleared alert to swipe off the right edge of the visor.
	/// </summary>
	private void EnqueueExitingAlert(string key, bool wasCritical) {
		RemoveExitingAlert(key);
		string label = _lastAlertLabel.TryGetValue(key, out string cached) ? cached : key.ToUpperInvariant();
		_exitingAlerts.Add(new ExitingAlert {
			Key = key,
			Label = label,
			IsCritical = wasCritical,
			Elapsed = 0f
		});
	}

	/// <summary>
	/// Removes any in-flight exit animation matching <paramref name="key"/>.
	/// </summary>
	private void RemoveExitingAlert(string key) {
		for (int i = _exitingAlerts.Count - 1; i >= 0; i--) {
			if (_exitingAlerts[i].Key == key) {
				_exitingAlerts.RemoveAt(i);
			}
		}
	}

	/// <summary>
	/// Finds an active exit animation for <paramref name="key"/>, or returns <c>null</c>.
	/// </summary>
	private ExitingAlert FindExitingAlert(string key) {
		for (int i = 0; i < _exitingAlerts.Count; i++) {
			if (_exitingAlerts[i].Key == key) {
				return _exitingAlerts[i];
			}
		}
		return null;
	}

	/// <summary>
	/// Deactivates all unused warning badge slots starting at <paramref name="startIndex"/>.
	/// </summary>
	private void HideWarningBadgesFrom(int startIndex) {
		for (int i = startIndex; i < _ui.WarningBadges.Count; i++) {
			VisorHudBuilder.WarningBadgeSlot badge = _ui.WarningBadges[i];
			badge.ActiveKey = null;
			if (badge.Root.activeSelf) {
				badge.Root.SetActive(false);
			}
		}
	}

	/// <summary>
	/// Populates available warning badge slots for active alerts matching <paramref name="targetSeverity"/>.
	/// </summary>
	private void FillWarningBadges(int targetSeverity, ref int slotIdx) {
		bool critical = targetSeverity == 2;
		Color col = critical ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange;

		foreach (KeyValuePair<string, int> pair in _currentAlertSeverity) {
			if (slotIdx >= _ui.WarningBadges.Count) return;
			if (pair.Value != targetSeverity) continue;

			string label = _activeAlertUpdates.TryGetValue(pair.Key, out StatusUpdate su)
				? FormatAlertLabel(su)
				: (_lastAlertLabel.TryGetValue(pair.Key, out string cached) ? cached : pair.Key.ToUpperInvariant());

			VisorHudBuilder.WarningBadgeSlot badge = _ui.WarningBadges[slotIdx++];
			badge.Root.SetActive(true);
			badge.ActiveKey = pair.Key;
			badge.IsCritical = critical;
			badge.Label.text = label;
			badge.AccentBar.color = col;
		}
	}

	/// <summary>
	/// Advances each active warning badge through its clipped slide-in, solid-bar hold, pip retraction,
	/// and swipe-out exit animation when cleared.
	/// </summary>
	private void UpdateWarningBadgeAnimations() {
		float dt = WorldManager.IsGamePaused ? 0f : Time.unscaledDeltaTime;
		float pulse = 0.68f + 0.32f * Mathf.Sin(Time.unscaledTime * 7.5f);
		float holdEnd = AlertSlideInDuration + AlertHoldSolidDuration;

		bool anyExitCompleted = false;
		for (int i = _exitingAlerts.Count - 1; i >= 0; i--) {
			_exitingAlerts[i].Elapsed += dt;
			if (_exitingAlerts[i].Elapsed >= AlertSwipeOutDuration) {
				_exitingAlerts.RemoveAt(i);
				anyExitCompleted = true;
			}
		}
		if (anyExitCompleted) {
			RebuildVisibleWarningBadges();
		}

		for (int i = 0; i < _ui.WarningBadges.Count; i++) {
			VisorHudBuilder.WarningBadgeSlot badge = _ui.WarningBadges[i];
			if (!badge.Root.activeSelf || string.IsNullOrEmpty(badge.ActiveKey)) continue;

			Color accentCol = badge.IsCritical ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange;

			ExitingAlert exiting = FindExitingAlert(badge.ActiveKey);
			if (exiting != null) {
				float t = Mathf.Clamp01(exiting.Elapsed / AlertSwipeOutDuration);
				float eased = t * t;
				badge.ContentRect.anchoredPosition = new Vector2(Mathf.Lerp(0f, VisorHudBuilder.WarningRowWidth, eased), 0f);
				badge.BarRect.sizeDelta = new Vector2(VisorHudBuilder.WarningPipWidth, VisorHudBuilder.WarningPipHeight);
				badge.Label.color = accentCol;
				badge.Group.alpha = (1f - eased) * 0.92f;
				continue;
			}

			_alertAnimElapsed.TryGetValue(badge.ActiveKey, out float elapsed);
			if (elapsed < AlertTotalAnimDuration) {
				elapsed = Mathf.Min(AlertTotalAnimDuration, elapsed + dt);
				_alertAnimElapsed[badge.ActiveKey] = elapsed;
			}

			if (elapsed < AlertSlideInDuration) {
				float t = elapsed / AlertSlideInDuration;
				float eased = 1f - (1f - t) * (1f - t) * (1f - t);
				badge.ContentRect.anchoredPosition = new Vector2(Mathf.Lerp(VisorHudBuilder.WarningRowWidth, 0f, eased), 0f);
				badge.BarRect.sizeDelta = new Vector2(VisorHudBuilder.WarningRowWidth, VisorHudBuilder.WarningRowHeight);
				badge.Label.color = VisorHudBuilder.DarkInk;
				badge.Group.alpha = 0.96f;
			} else if (elapsed < holdEnd) {
				badge.ContentRect.anchoredPosition = Vector2.zero;
				badge.BarRect.sizeDelta = new Vector2(VisorHudBuilder.WarningRowWidth, VisorHudBuilder.WarningRowHeight);
				badge.Label.color = VisorHudBuilder.DarkInk;
				badge.Group.alpha = 0.96f;
			} else if (elapsed < AlertTotalAnimDuration) {
				float t = (elapsed - holdEnd) / AlertRetractDuration;
				float eased = t * t * (3f - 2f * t);
				float w = Mathf.Lerp(VisorHudBuilder.WarningRowWidth, VisorHudBuilder.WarningPipWidth, eased);
				float h = Mathf.Lerp(VisorHudBuilder.WarningRowHeight, VisorHudBuilder.WarningPipHeight, eased);
				badge.ContentRect.anchoredPosition = Vector2.zero;
				badge.BarRect.sizeDelta = new Vector2(w, h);
				badge.Label.color = Color.Lerp(VisorHudBuilder.DarkInk, accentCol, eased);
				badge.Group.alpha = 0.94f;
			} else {
				badge.ContentRect.anchoredPosition = Vector2.zero;
				badge.BarRect.sizeDelta = new Vector2(VisorHudBuilder.WarningPipWidth, VisorHudBuilder.WarningPipHeight);
				badge.Label.color = accentCol;
				badge.Group.alpha = badge.IsCritical ? pulse : 0.92f;
			}
		}
	}
}
