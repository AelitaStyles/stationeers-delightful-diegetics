// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Manages the top-right contextual warning badge strip, severity aggregation, and slide-in /
/// retract / swipe-out animations for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed class VisorWarningsUpdater {
	private const float AlertSlideInDuration = 0.32f;
	private const float AlertHoldSolidDuration = 2.40f;
	private const float AlertRetractDuration = 0.45f;
	private const float AlertTotalAnimDuration = AlertSlideInDuration + AlertHoldSolidDuration + AlertRetractDuration;
	private const float AlertSwipeOutDuration = 0.28f;
	private const string JetpackEmptyAlertKey = "DD_JetpackEmpty";
	private const int SeverityNone = 0;
	private const int SeverityNotice = 1;
	private const int SeverityWarning = 2;
	private const int SeverityCritical = 3;

	/// <summary>Tracks a cleared warning badge while it plays its swipe-out exit animation.</summary>
	private sealed class ExitingAlert {
		public string Key;
		public string Label;
		public Color AccentColor;
		public bool IsCritical;
		public float Elapsed;
	}

	private readonly Dictionary<string, int> _lastAlertSeverity = new();
	private readonly Dictionary<string, int> _currentAlertSeverity = new();
	private readonly Dictionary<string, StatusUpdate> _activeAlertUpdates = new();
	private readonly Dictionary<string, string> _lastAlertLabel = new();
	private readonly Dictionary<string, float> _alertAnimElapsed = new();
	private readonly List<ExitingAlert> _exitingAlerts = new();

	/// <summary>
	/// Returns the active warning severity (0 = none/notice, 1 = warning, 2 = critical) for canonical alert <paramref name="familyKey"/>.
	/// </summary>
	public int GetAlertSeverity(string familyKey) {
		if (!_currentAlertSeverity.TryGetValue(familyKey, out int sev) || sev < SeverityWarning) {
			return 0;
		}
		return sev - 1;
	}

	/// <summary>Clears cached alert transitions on cold-boot start.</summary>
	public void ClearForColdBoot() {
		_lastAlertSeverity.Clear();
		_alertAnimElapsed.Clear();
		_exitingAlerts.Clear();
	}

	/// <summary>Clears all alert state on world teardown.</summary>
	public void Reset() {
		_lastAlertSeverity.Clear();
		_currentAlertSeverity.Clear();
		_activeAlertUpdates.Clear();
		_lastAlertLabel.Clear();
		_alertAnimElapsed.Clear();
		_exitingAlerts.Clear();
	}

	/// <summary>
	/// Polls active <see cref="StatusUpdates.AllStatusUpdates"/> entries to populate the top-right
	/// contextual warning strip.
	/// </summary>
	public void UpdateActiveWarnings(
		VisorHudBuilder.HudElements ui,
		Human human,
		ISuit suit,
		bool jetpackEmptyWarnActive,
		bool canAnimateNewAlert
	) {
		List<StatusUpdate> all = StatusUpdates.AllStatusUpdates;
		if (all == null || StatusUpdates.firstTime) {
			HideWarningBadgesFrom(ui, 0);
			return;
		}

		StatusUpdates suMgr = StatusUpdates.Instance;
		CollectCurrentSeverities(all, suMgr, suit, jetpackEmptyWarnActive);
		ApplyAlertTransitions(suMgr, human, canAnimateNewAlert);
		RebuildVisibleWarningBadges(ui, suMgr, human);
	}

	/// <summary>
	/// Advances each active warning badge through its clipped slide-in, solid-bar hold, pip retraction,
	/// and swipe-out exit animation when cleared.
	/// </summary>
	public void UpdateAnimations(VisorHudBuilder.HudElements ui, Human human) {
		float dt = WorldManager.IsGamePaused ? 0f : Time.unscaledDeltaTime;
		if (TickExitingAlerts(dt)) {
			RebuildVisibleWarningBadges(ui, StatusUpdates.Instance, human);
		}

		float pulse = 0.68f + 0.32f * Mathf.Sin(Time.unscaledTime * 7.5f);
		for (int i = 0; i < ui.WarningBadges.Count; i++) {
			AnimateSingleBadge(ui.WarningBadges[i], dt, pulse);
		}
	}

	private void CollectCurrentSeverities(List<StatusUpdate> all, StatusUpdates suMgr, ISuit suit, bool jetpackEmptyWarnActive) {
		_currentAlertSeverity.Clear();
		_activeAlertUpdates.Clear();

		bool isEmergencySuit = PlayerStateHelper.IsEmergencySuit(suit);
		for (int i = 0; i < all.Count; i++) {
			RecordStatusUpdate(all[i], suMgr, suit, isEmergencySuit);
		}

		_currentAlertSeverity[JetpackEmptyAlertKey] = jetpackEmptyWarnActive ? SeverityCritical : SeverityNone;
		if (jetpackEmptyWarnActive) {
			_lastAlertLabel[JetpackEmptyAlertKey] = "JETPACK EMPTY";
		}
	}

	private void RecordStatusUpdate(StatusUpdate su, StatusUpdates suMgr, ISuit suit, bool isEmergencySuit) {
		if (!IsTrackableStatus(su, suMgr)) return;

		string key = VisorFormatting.GetAlertFamilyKey(suMgr, su);
		bool suppressed = IsSuppressedAlert(key, suit, isEmergencySuit);
		bool active = !suppressed && (su._lastFlashState || su._lastStaticState);
		int severity = ResolveAlertSeverity(active, su.Type);

		if (!_currentAlertSeverity.TryGetValue(key, out int existing) || severity > existing) {
			_currentAlertSeverity[key] = severity;
			if (active) _activeAlertUpdates[key] = su;
		}
	}

	private static bool IsTrackableStatus(StatusUpdate su, StatusUpdates suMgr) =>
		su != null
		&& !string.IsNullOrEmpty(su.DisplayName)
		&& (su.Type == StatusUpdateType.Warning
			|| su.Type == StatusUpdateType.Critical
			|| (suMgr != null && ReferenceEquals(su, suMgr.RefreshedNotice)));

	private static int ResolveAlertSeverity(bool active, StatusUpdateType type) {
		if (!active) return SeverityNone;
		if (type == StatusUpdateType.Critical) return SeverityCritical;
		return type == StatusUpdateType.Warning ? SeverityWarning : SeverityNotice;
	}

	private static Color ResolveSeverityColor(int severity) {
		if (severity >= SeverityCritical) return VisorHudBuilder.CriticalRed;
		if (severity == SeverityWarning) return VisorHudBuilder.WarningOrange;
		return VisorHudBuilder.P1GreenPrimary;
	}

	private static bool IsSuppressedAlert(string key, ISuit suit, bool isEmergencySuit) =>
		(isEmergencySuit && IsSuppressedEmergencySlotAlert(key, suit))
		|| (key == "AIR_TANK" && suit != null && VisorSuitTelemetryUpdater.EvaluateAirTankSeverity(suit) == 0);

	private static bool IsSuppressedEmergencySlotAlert(string key, ISuit suit) =>
		(key == "POWER" && !suit.Battery.IsAlive())
		|| (key == "AIR_TANK" && !suit.AirTank.IsAlive())
		|| (key == "WASTE" && !suit.WasteTank.IsAlive())
		|| (key == "FILTER" && !suit.HasFilters);

	private void ApplyAlertTransitions(StatusUpdates suMgr, Human human, bool canAnimateNewAlert) {
		foreach (KeyValuePair<string, int> pair in _currentAlertSeverity) {
			_lastAlertSeverity.TryGetValue(pair.Key, out int prevSeverity);
			_lastAlertSeverity[pair.Key] = pair.Value;

			if (pair.Value == SeverityNone) {
				HandleClearedAlert(pair.Key, prevSeverity, canAnimateNewAlert);
			} else {
				HandleActiveAlert(pair.Key, pair.Value, prevSeverity, suMgr, human, canAnimateNewAlert);
			}
		}
	}

	private void HandleClearedAlert(string key, int prevSeverity, bool canAnimateNewAlert) {
		_alertAnimElapsed.Remove(key);
		if (prevSeverity > SeverityNone && (canAnimateNewAlert || key == JetpackEmptyAlertKey)) {
			EnqueueExitingAlert(key, prevSeverity);
		}
	}

	private void HandleActiveAlert(
		string key,
		int severity,
		int prevSeverity,
		StatusUpdates suMgr,
		Human human,
		bool canAnimateNewAlert
	) {
		if (_activeAlertUpdates.TryGetValue(key, out StatusUpdate activeSu)) {
			_lastAlertLabel[key] = FormatBadgeLabel(activeSu, suMgr, human);
		}
		RemoveExitingAlert(key);
		if (severity > prevSeverity) {
			bool animate = canAnimateNewAlert || key == JetpackEmptyAlertKey;
			_alertAnimElapsed[key] = animate ? 0f : AlertTotalAnimDuration;
		}
	}

	private void RebuildVisibleWarningBadges(VisorHudBuilder.HudElements ui, StatusUpdates suMgr, Human human) {
		int slotIdx = 0;

		// Render critical alerts before warnings, and positive notices last so they never crowd out alarms.
		FillWarningBadges(ui, targetSeverity: SeverityCritical, suMgr, human, ref slotIdx);
		FillWarningBadges(ui, targetSeverity: SeverityWarning, suMgr, human, ref slotIdx);
		FillWarningBadges(ui, targetSeverity: SeverityNotice, suMgr, human, ref slotIdx);
		FillExitingBadges(ui, ref slotIdx);
		HideWarningBadgesFrom(ui, slotIdx);
	}

	private void FillExitingBadges(VisorHudBuilder.HudElements ui, ref int slotIdx) {
		for (int i = 0; i < _exitingAlerts.Count && slotIdx < ui.WarningBadges.Count; i++) {
			ExitingAlert exiting = _exitingAlerts[i];
			VisorHudBuilder.WarningBadgeSlot badge = ui.WarningBadges[slotIdx++];
			badge.Root.SetActive(true);
			badge.ActiveKey = exiting.Key;
			badge.AccentColor = exiting.AccentColor;
			badge.IsCritical = exiting.IsCritical;
			badge.Label.text = exiting.Label;
			badge.AccentBar.color = exiting.AccentColor;
		}
	}

	private void FillWarningBadges(
		VisorHudBuilder.HudElements ui,
		int targetSeverity,
		StatusUpdates suMgr,
		Human human,
		ref int slotIdx
	) {
		bool critical = targetSeverity >= SeverityCritical;
		Color col = ResolveSeverityColor(targetSeverity);

		foreach (KeyValuePair<string, int> pair in _currentAlertSeverity) {
			if (slotIdx >= ui.WarningBadges.Count) return;
			if (pair.Value != targetSeverity) continue;

			VisorHudBuilder.WarningBadgeSlot badge = ui.WarningBadges[slotIdx++];
			badge.Root.SetActive(true);
			badge.ActiveKey = pair.Key;
			badge.AccentColor = col;
			badge.IsCritical = critical;
			badge.Label.text = ResolveBadgeLabel(pair.Key, suMgr, human);
			badge.AccentBar.color = col;
		}
	}

	private string ResolveBadgeLabel(string key, StatusUpdates suMgr, Human human) {
		if (_activeAlertUpdates.TryGetValue(key, out StatusUpdate su)) {
			return FormatBadgeLabel(su, suMgr, human);
		}
		return _lastAlertLabel.TryGetValue(key, out string cached) ? cached : key.ToUpperInvariant();
	}

	private static string FormatBadgeLabel(StatusUpdate su, StatusUpdates suMgr, Human human) {
		string label = VisorFormatting.FormatAlertLabel(su);
		if (suMgr != null && ReferenceEquals(su, suMgr.RefreshedNotice) && human.IsAlive() && human.Hygiene > 1f) {
			int hygienePct = Mathf.RoundToInt(human.Hygiene * 100f);
			return $"{label} {hygienePct}%";
		}
		return label;
	}

	private static void HideWarningBadgesFrom(VisorHudBuilder.HudElements ui, int startIndex) {
		for (int i = startIndex; i < ui.WarningBadges.Count; i++) {
			VisorHudBuilder.WarningBadgeSlot badge = ui.WarningBadges[i];
			badge.ActiveKey = null;
			if (badge.Root.activeSelf) badge.Root.SetActive(false);
		}
	}

	private void EnqueueExitingAlert(string key, int prevSeverity) {
		RemoveExitingAlert(key);
		string label = _lastAlertLabel.TryGetValue(key, out string cached) ? cached : key.ToUpperInvariant();
		_exitingAlerts.Add(new ExitingAlert {
			Key = key,
			Label = label,
			AccentColor = ResolveSeverityColor(prevSeverity),
			IsCritical = prevSeverity >= SeverityCritical,
			Elapsed = 0f
		});
	}

	private void RemoveExitingAlert(string key) {
		for (int i = _exitingAlerts.Count - 1; i >= 0; i--) {
			if (_exitingAlerts[i].Key == key) _exitingAlerts.RemoveAt(i);
		}
	}

	private ExitingAlert FindExitingAlert(string key) {
		for (int i = 0; i < _exitingAlerts.Count; i++) {
			if (_exitingAlerts[i].Key == key) return _exitingAlerts[i];
		}
		return null;
	}

	private bool TickExitingAlerts(float dt) {
		bool anyExitCompleted = false;
		for (int i = _exitingAlerts.Count - 1; i >= 0; i--) {
			_exitingAlerts[i].Elapsed += dt;
			if (_exitingAlerts[i].Elapsed >= AlertSwipeOutDuration) {
				_exitingAlerts.RemoveAt(i);
				anyExitCompleted = true;
			}
		}
		return anyExitCompleted;
	}

	private void AnimateSingleBadge(VisorHudBuilder.WarningBadgeSlot badge, float dt, float pulse) {
		if (!badge.Root.activeSelf || string.IsNullOrEmpty(badge.ActiveKey)) return;

		Color accentCol = badge.AccentColor;
		ExitingAlert exiting = FindExitingAlert(badge.ActiveKey);
		if (exiting != null) {
			ApplyExitingBadgeFrame(badge, exiting.Elapsed, accentCol);
			return;
		}

		float elapsed = AdvanceActiveBadgeTimer(badge.ActiveKey, dt);
		ApplyActiveBadgeFrame(badge, elapsed, accentCol, pulse);
	}

	private float AdvanceActiveBadgeTimer(string key, float dt) {
		_alertAnimElapsed.TryGetValue(key, out float elapsed);
		if (elapsed < AlertTotalAnimDuration) {
			elapsed = Mathf.Min(AlertTotalAnimDuration, elapsed + dt);
			_alertAnimElapsed[key] = elapsed;
		}
		return elapsed;
	}

	private static void ApplyExitingBadgeFrame(VisorHudBuilder.WarningBadgeSlot badge, float elapsed, Color accentCol) {
		float t = Mathf.Clamp01(elapsed / AlertSwipeOutDuration);
		float eased = t * t;
		badge.ContentRect.anchoredPosition = new Vector2(Mathf.Lerp(0f, VisorHudBuilder.WarningRowWidth, eased), 0f);
		badge.BarRect.sizeDelta = new Vector2(VisorHudBuilder.WarningPipWidth, VisorHudBuilder.WarningPipHeight);
		badge.Label.color = accentCol;
		badge.Group.alpha = (1f - eased) * 0.92f;
	}

	private static void ApplyActiveBadgeFrame(VisorHudBuilder.WarningBadgeSlot badge, float elapsed, Color accentCol, float pulse) {
		float holdEnd = AlertSlideInDuration + AlertHoldSolidDuration;
		if (elapsed < AlertSlideInDuration) {
			float t = elapsed / AlertSlideInDuration;
			float inv = 1f - t;
			float eased = 1f - inv * inv * inv;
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
			badge.ContentRect.anchoredPosition = Vector2.zero;
			badge.BarRect.sizeDelta = new Vector2(
				Mathf.Lerp(VisorHudBuilder.WarningRowWidth, VisorHudBuilder.WarningPipWidth, eased),
				Mathf.Lerp(VisorHudBuilder.WarningRowHeight, VisorHudBuilder.WarningPipHeight, eased)
			);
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
