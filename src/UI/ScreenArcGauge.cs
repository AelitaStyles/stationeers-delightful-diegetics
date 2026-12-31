// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.UI;

using Stationeers.UiKit;
using Stationeers.ScreenKit;

namespace DelightfulDiegetics.UI;

/// <summary>
/// 220-degree semicircular vector arc gauge with outer scale ticks for WorldSpace console screens.
/// </summary>
public sealed class ScreenArcGauge : MaskableGraphic {
	private const float StartAngleDeg = -110f; // clockwise from 12 o'clock (-110 .. +110 = 220 deg sweep)
	private const float SweepAngleDeg = 220f;
	private const int ArcSegments = 44;

	private static readonly Color TickColor = new(0.58f, 0.62f, 0.68f, 0.45f);

	private float _fill;
	private ScreenVariant _variant = ScreenVariant.Neutral;

	/// <summary>Updates the normalised 0..1 arc fill and severity colour variant.</summary>
	public void SetState(float fill01, ScreenVariant variant) {
		float clamped = float.IsNaN(fill01) ? 0f : Mathf.Clamp01(fill01);
		if (Mathf.Abs(clamped - _fill) < 0.002f && variant == _variant) {
			return;
		}
		_fill = clamped;
		_variant = variant;
		SetVerticesDirty();
	}

	/// <summary>
	/// Computes the gauge circle centre and radius inside <paramref name="rect"/> so overlaid
	/// TMP readout labels can align directly to the mathematical centre of the dial.
	/// </summary>
	public static void ComputeGeometry(Rect rect, out Vector2 centre, out float radius, out float thickness) {
		// 220-degree horseshoe spans y in [-0.342*R .. +1.0*R] and x in [-1.0*R .. +1.0*R].
		// Include outer tick reach (+0.16*R) and safety margin so the 12 o'clock tick never crowds captions above.
		float maxRadiusByWidth = rect.width * 0.42f;
		float maxRadiusByHeight = rect.height / 1.62f;
		radius = Mathf.Min(maxRadiusByWidth, maxRadiusByHeight);
		thickness = Mathf.Clamp(radius * 0.14f, 8f, 20f);

		// Visually centre the horseshoe + top tick bounding box [-0.36*R .. +1.14*R] inside rect.
		centre = new Vector2(rect.center.x, rect.center.y - radius * 0.39f);
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();

		Rect rect = rectTransform.rect;
		if (rect.width <= 24f || rect.height <= 24f) {
			return;
		}

		ComputeGeometry(rect, out Vector2 centre, out float radius, out float thickness);
		if (radius <= 12f) {
			return;
		}

		// Background track arc.
		VectorMeshHelpers.AddArcBand(
			vh, centre, radius, thickness, StartAngleDeg, StartAngleDeg + SweepAngleDeg,
			ScreenTheme.GaugeTrack, ArcSegments, SweepAngleDeg);

		// Five subtle scale ticks around the outside rim (0%, 25%, 50%, 75%, 100%).
		float tickInner = radius + thickness * 0.65f;
		float tickOuter = tickInner + Mathf.Max(4f, radius * 0.055f);
		float tickWidth = Mathf.Max(1.5f, radius * 0.018f);
		for (int i = 0; i <= 4; i++) {
			float deg = StartAngleDeg + SweepAngleDeg * (i * 0.25f);
			float rad = deg * Mathf.Deg2Rad;
			VectorMeshHelpers.AddLine(
				vh,
				VectorMeshHelpers.CirclePoint(centre, rad, tickInner),
				VectorMeshHelpers.CirclePoint(centre, rad, tickOuter),
				tickWidth,
				TickColor);
		}

		// Active fill arc.
		if (_fill > 0.005f) {
			Color fillCol = ScreenTheme.GetVariantColors(_variant).fill;
			VectorMeshHelpers.AddArcBand(
				vh, centre, radius, thickness, StartAngleDeg, StartAngleDeg + SweepAngleDeg * _fill,
				fillCol, ArcSegments, SweepAngleDeg);
		}
	}
}
