// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Compact horizontal 2D flight-profile strip for the Rocket motherboard tab:
/// visualises mission stages (<c>PAD -> ATMOS -> ORBIT -> TRANSIT -> TARGET</c>),
/// live rocket chevron position, and transit progress.
/// </summary>
internal sealed class RocketFlightProfileGraphic : MaskableGraphic {
	private static readonly Color TrackColor = new(0.42f, 0.46f, 0.52f, 0.50f);
	private static readonly Color NodeColor = new(0.68f, 0.72f, 0.78f, 0.85f);

	private float _progress01;
	private float _velocitySign;
	private Color _accentColor = ScreenTheme.TextPrimary;

	/// <summary>Updates the displayed flight stage position (<c>0..1</c>), velocity direction, and status colour.</summary>
	public void SetFlightState(float stageProgress01, float velocity, Color accentColor) {
		float p = Mathf.Clamp01(stageProgress01);
		float vSign = ComputeVelocitySign(velocity);
		if (Mathf.Abs(p - _progress01) < 0.004f
			&& Mathf.Abs(vSign - _velocitySign) < 0.1f
			&& accentColor == _accentColor) {
			return;
		}
		_progress01 = p;
		_velocitySign = vSign;
		_accentColor = accentColor;
		SetVerticesDirty();
	}

	private static float ComputeVelocitySign(float velocity) {
		if (velocity > 1f) {
			return 1f;
		}
		return velocity < -1f ? -1f : 0f;
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();

		Rect rect = rectTransform.rect;
		if (rect.width <= 32f || rect.height <= 12f) {
			return;
		}

		float padX = 12f;
		float left = rect.xMin + padX;
		float right = rect.xMax - padX;
		float span = right - left;
		float midY = rect.center.y;

		// Full baseline track across 5 mission waypoints (0=PAD, 0.25=ATMOS, 0.5=ORBIT, 0.75=TRANSIT, 1=TARGET).
		VectorMeshHelpers.AddLine(vh, new Vector2(left, midY), new Vector2(right, midY), 1.6f, TrackColor);

		float markerX = left + span * _progress01;
		if (_progress01 > 0.005f) {
			VectorMeshHelpers.AddLine(vh, new Vector2(left, midY), new Vector2(markerX, midY), 2.4f, _accentColor);
		}

		// Stage ticks at 0%, 25%, 50%, 75%, 100%.
		for (int i = 0; i < 5; i++) {
			float t = i * 0.25f;
			float x = left + span * t;
			bool reached = _progress01 + 0.01f >= t;
			Color c = reached ? _accentColor : NodeColor;
			if (i == 0 || i == 2 || i == 4) {
				VectorMeshHelpers.AddDisc(vh, new Vector2(x, midY), 3.4f, c, 10);
			} else {
				VectorMeshHelpers.AddLine(vh, new Vector2(x, midY - 4f), new Vector2(x, midY + 4f), 1.4f, c);
			}
		}

		// Live rocket chevron pointing along travel direction (right = outbound/ascending, left = returning/landing).
		float dir = _velocitySign < 0f ? -1f : 1f;
		Vector2 tip = new(markerX + dir * 6f, midY);
		Vector2 tailTop = new(markerX - dir * 4f, midY + 4.5f);
		Vector2 tailBot = new(markerX - dir * 4f, midY - 4.5f);
		VectorMeshHelpers.AddTriangle(vh, tip, tailTop, tailBot, _accentColor);
	}
}
