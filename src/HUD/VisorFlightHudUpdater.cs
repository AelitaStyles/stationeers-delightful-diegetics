// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Drives the contextual EVA jetpack flight brackets, velocity vector marker, and empty-jetpack
/// activation warning timer for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed class VisorFlightHudUpdater {
	private const float FlightFadeSpeed = 6.5f;
	private const float FlightMaxVSpeed = 8f;
	private const float FlightVectorMaxRadius = 108f;
	private const float JetpackEmptyWarnDuration = 4.5f;

	private float _flightAlpha;
	private float _jetpackEmptyWarnTimer;

	/// <summary><c>true</c> while the synthetic empty-jetpack warning badge should be displayed.</summary>
	public bool IsJetpackEmptyWarningActive => _jetpackEmptyWarnTimer > 0f;

	/// <summary>Resets flight fade and empty-jetpack warning state on world teardown.</summary>
	public void Reset() {
		_flightAlpha = 0f;
		_jetpackEmptyWarnTimer = 0f;
	}

	/// <summary>
	/// Updates the contextual EVA jetpack flight brackets (vertical speed rail, velocity, thrust, and propellant).
	/// </summary>
	public void UpdateFlightTelemetry(
		VisorHudBuilder.HudElements ui,
		Human human,
		Vector3 smoothedVelocity,
		bool helmetActive
	) {
		if (ui.FlightRoot == null || ui.FlightGroup == null) return;

		Jetpack jetpack = null;
		bool jetpackActive = helmetActive
			&& human.IsAlive()
			&& human.TryGetJetpack(out jetpack)
			&& jetpack.IsAlive()
			&& jetpack.JetPackActivate;

		if (!StepFlightAlpha(ui, jetpackActive) || !human.IsAlive()) return;

		UpdateVerticalSpeedRail(ui, smoothedVelocity);
		UpdateFlightVelocityVector(ui, smoothedVelocity);

		if (jetpack.IsAlive()) {
			VisorJetpackPropellantUpdater.UpdateThrustAndPropellant(ui, human, jetpack);
		}
	}

	/// <summary>
	/// Detects when the player tries to engage an attached jetpack whose tank or battery is empty.
	/// Returns <c>true</c> if the warning state transitioned and telemetry should refresh immediately.
	/// </summary>
	public bool UpdateJetpackEmptyAttempt(Human human, bool systemsActive) {
		if (!VisorJetpackPropellantUpdater.TryGetEmptyJetpack(human, systemsActive, out Jetpack jetpack)) {
			_jetpackEmptyWarnTimer = 0f;
			return false;
		}

		bool attempted = jetpack.JetPackActivate || KeyManager.GetButtonDown(KeyMap.Jetpack);
		if (attempted) {
			bool wasInactive = _jetpackEmptyWarnTimer <= 0f;
			_jetpackEmptyWarnTimer = JetpackEmptyWarnDuration;
			return wasInactive;
		}

		if (_jetpackEmptyWarnTimer <= 0f || WorldManager.IsGamePaused) return false;
		_jetpackEmptyWarnTimer = Mathf.Max(0f, _jetpackEmptyWarnTimer - Time.unscaledDeltaTime);
		return _jetpackEmptyWarnTimer <= 0f;
	}

	private bool StepFlightAlpha(VisorHudBuilder.HudElements ui, bool jetpackActive) {
		float targetAlpha = jetpackActive ? 1f : 0f;
		_flightAlpha = Mathf.MoveTowards(_flightAlpha, targetAlpha, Time.unscaledDeltaTime * FlightFadeSpeed);

		if (_flightAlpha <= 0.001f) {
			if (ui.FlightRoot.activeSelf) ui.FlightRoot.SetActive(false);
			return false;
		}

		if (!ui.FlightRoot.activeSelf) ui.FlightRoot.SetActive(true);
		ui.FlightGroup.alpha = _flightAlpha;
		return true;
	}

	private static void UpdateVerticalSpeedRail(VisorHudBuilder.HudElements ui, Vector3 smoothedVelocity) {
		float vSpeed = smoothedVelocity.y;
		float totalSpeed = smoothedVelocity.magnitude;
		float halfRail = VisorHudBuilder.FlightRailHeight * 0.5f;

		if (ui.FlightVSpeedCaret != null) {
			Vector2 cp = ui.FlightVSpeedCaret.anchoredPosition;
			cp.y = Mathf.Clamp(vSpeed / FlightMaxVSpeed, -1f, 1f) * halfRail;
			ui.FlightVSpeedCaret.anchoredPosition = cp;
		}

		if (ui.FlightVSpeedText != null) {
			string nextVSpeed = FormatVerticalSpeed(vSpeed);
			if (ui.FlightVSpeedText.text != nextVSpeed) ui.FlightVSpeedText.text = nextVSpeed;
		}
		if (ui.FlightSpeedText != null) {
			string nextSpeed = VisorFormatting.FormatValueWithUnit($"{totalSpeed:0.0}", "m/s", VisorHudBuilder.AmberSecondary, unitSizePct: 82);
			if (ui.FlightSpeedText.text != nextSpeed) ui.FlightSpeedText.text = nextSpeed;
		}
	}

	private static string FormatVerticalSpeed(float vSpeed) {
		if (vSpeed > 0.05f) return $"+{vSpeed:0.0}";
		if (vSpeed < -0.05f) return $"{vSpeed:0.0}";
		return "0.0";
	}

	private static void UpdateFlightVelocityVector(VisorHudBuilder.HudElements ui, Vector3 smoothedVelocity) {
		if (ui.FlightVectorRect == null || ui.FlightVectorIcon == null) return;

		float totalSpeed = smoothedVelocity.magnitude;
		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		float visibility = Mathf.Clamp01((totalSpeed - 0.25f) / 0.75f);
		if (cam == null || visibility <= 0.01f) {
			ui.FlightVectorIcon.color = Color.clear;
			return;
		}

		Vector3 localDir = cam.transform.InverseTransformDirection(smoothedVelocity / totalSpeed);
		bool retrograde = localDir.z < -0.15f;
		Vector3 projDir = retrograde ? -localDir : localDir;

		float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
		float focal = (ui.Host.ReferenceHeight * 0.5f) / Mathf.Max(0.1f, Mathf.Tan(halfFovRad));
		float z = Mathf.Max(0.25f, projDir.z);
		Vector2 screenPos = new(projDir.x / z * focal, projDir.y / z * focal);
		if (screenPos.magnitude > FlightVectorMaxRadius) {
			screenPos = screenPos.normalized * FlightVectorMaxRadius;
		}

		ui.FlightVectorRect.anchoredPosition = screenPos;
		ui.FlightVectorIcon.sprite = retrograde ? VisorIconSprites.Retrograde : VisorIconSprites.Prograde;
		Color baseCol = retrograde ? VisorHudBuilder.WarningOrange : VisorHudBuilder.AmberPrimary;
		ui.FlightVectorIcon.color = new Color(baseCol.r, baseCol.g, baseCol.b, visibility * 0.85f);
	}
}
