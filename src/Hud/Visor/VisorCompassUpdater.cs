// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Drives the top-centre sliding compass tape and numeric heading readout for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed class VisorCompassUpdater {
	private const float CompassEdgeFadeWidth = 26f;

	private int _lastHeadingDeg = -1;

	/// <summary>Resets cached heading on cold-boot start or world teardown.</summary>
	public void Reset() {
		_lastHeadingDeg = -1;
	}

	/// <summary>
	/// Smoothly slides the compass tape markers horizontally and updates the numeric heading readout.
	/// </summary>
	public void Update(
		VisorHudBuilder.HudElements ui,
		Human human,
		bool coldBootActive,
		float coldBootElapsed,
		float coldBootCompassLockTime
	) {
		if (!human.IsAlive()) return;
		float heading = ComputeDisplayedHeading(human, coldBootActive, coldBootElapsed);
		UpdateHeadingLabel(ui, heading, coldBootActive && coldBootElapsed < coldBootCompassLockTime);
		UpdateCompassMarkers(ui.CompassMarkers, heading);
	}

	private static float ComputeDisplayedHeading(Human human, bool coldBootActive, float coldBootElapsed) {
		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		Transform refTransform = cam != null ? cam.transform : human.transform;
		// Stationeers defines North (0°) as -Z (eulerAngles.y == 180°), matching vanilla PlayerStateWindow.
		float heading = Mathf.Repeat(refTransform.eulerAngles.y + 180f, 360f);

		if (coldBootActive && coldBootElapsed < 1.18f) {
			float u = Mathf.Clamp01((coldBootElapsed - 0.20f) / 0.98f);
			float inv = 1f - u;
			heading = Mathf.Repeat(heading + inv * inv * inv * 135f, 360f);
		}
		return heading;
	}

	private void UpdateHeadingLabel(VisorHudBuilder.HudElements ui, float heading, bool calibratingHeading) {
		if (calibratingHeading) {
			if (_lastHeadingDeg != -2) {
				_lastHeadingDeg = -2;
				ui.CompassHeading.text = "---°";
				ui.CompassHeading.color = VisorHudBuilder.AmberSecondary;
			}
			return;
		}

		int deg = Mathf.RoundToInt(heading) % 360;
		if (deg != _lastHeadingDeg) {
			_lastHeadingDeg = deg;
			ui.CompassHeading.text = $"{deg:000}°";
			ui.CompassHeading.color = VisorHudBuilder.AmberPrimary;
		}
	}

	private static void UpdateCompassMarkers(List<VisorHudBuilder.CompassMarkerSlot> markers, float heading) {
		float halfWidth = VisorHudBuilder.CompassTapeHalfWidth;
		float pxPerDeg = VisorHudBuilder.CompassPixelsPerDegree;

		for (int i = 0; i < markers.Count; i++) {
			VisorHudBuilder.CompassMarkerSlot marker = markers[i];
			float x = Mathf.DeltaAngle(heading, marker.Degrees) * pxPerDeg;
			float distFromEdge = halfWidth - Mathf.Abs(x);

			if (distFromEdge <= 0f) {
				if (marker.Rect.gameObject.activeSelf) marker.Rect.gameObject.SetActive(false);
				continue;
			}

			if (!marker.Rect.gameObject.activeSelf) marker.Rect.gameObject.SetActive(true);
			Vector2 pos = marker.Rect.anchoredPosition;
			pos.x = x;
			marker.Rect.anchoredPosition = pos;

			Color col = marker.BaseColor;
			col.a *= Mathf.Clamp01(distFromEdge / CompassEdgeFadeWidth);
			marker.Graphic.color = col;
		}
	}
}
