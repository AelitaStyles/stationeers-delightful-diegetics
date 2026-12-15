// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Dual 2D vector schematic for a <see cref="Assets.Scripts.Objects.Electrical.SatelliteDish"/>,
/// styled after <see cref="SolarPanelSchematicGraphic"/>: a top-down azimuth compass (0..360 deg)
/// with a foreshortened parabolic dish silhouette on the left, and a side-profile elevation
/// quadrant (0..90 deg) with pedestal mast and curved reflector on the right.
/// </summary>
internal sealed class CommsDishAttitudeGraphic : MaskableGraphic {
	private static readonly Color RingColor = new(0.55f, 0.58f, 0.64f, 0.44f);
	private static readonly Color MajorTickColor = new(0.76f, 0.80f, 0.86f, 0.78f);
	private static readonly Color MinorTickColor = new(0.58f, 0.62f, 0.68f, 0.46f);
	private static readonly Color BackingColor = new(0.36f, 0.40f, 0.46f, 0.92f);
	private static readonly Color MastColor = new(0.62f, 0.66f, 0.72f, 0.88f);
	private static readonly Color DishFillColor = new(0.24f, 0.27f, 0.32f, 0.86f);
	private static readonly Color DishRimColor = UiTheme.Rgb(228, 232, 238);

	private const int CircleSegments = 40;
	private const int ArcSegments = 24;
	private const int DiscSegments = 12;
	private const int DishCurveSegments = 6;
	private const int EllipseSegments = 20;

	private readonly Vector2[] _baseVerts = new Vector2[4];
	private readonly Vector2[] _ellipseVerts = new Vector2[EllipseSegments];

	private float _azimuthDeg;
	private float _elevationDeg;
	private float _targetAzDeg;
	private float _targetElDeg;
	private bool _isSlewing;
	private float _fovDeg = 60f;
	private bool _hasDish;
	private Color _beamColor = ScreenTheme.TextPrimary;

	/// <summary>Updates the displayed dish orientation, optional slew target ghost, and status colour.</summary>
	public void SetAttitude(
		bool hasDish,
		float azimuthDeg,
		float elevationDeg,
		float fovDeg,
		Color beamColor,
		bool isSlewing = false,
		float targetAzDeg = 0f,
		float targetElDeg = 0f
	) {
		float az = ((azimuthDeg % 360f) + 360f) % 360f;
		float el = Mathf.Clamp(elevationDeg, 0f, 90f);
		float tAz = ((targetAzDeg % 360f) + 360f) % 360f;
		float tEl = Mathf.Clamp(targetElDeg, 0f, 90f);
		float fov = Mathf.Clamp(fovDeg, 10f, 180f);

		if (hasDish == _hasDish
			&& isSlewing == _isSlewing
			&& Mathf.Abs(az - _azimuthDeg) < 0.25f
			&& Mathf.Abs(el - _elevationDeg) < 0.25f
			&& (!isSlewing || (Mathf.Abs(tAz - _targetAzDeg) < 0.25f && Mathf.Abs(tEl - _targetElDeg) < 0.25f))
			&& Mathf.Abs(fov - _fovDeg) < 0.5f
			&& beamColor == _beamColor) {
			return;
		}

		_hasDish = hasDish;
		_azimuthDeg = az;
		_elevationDeg = el;
		_isSlewing = isSlewing;
		_targetAzDeg = tAz;
		_targetElDeg = tEl;
		_fovDeg = fov;
		_beamColor = beamColor;
		SetVerticesDirty();
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();

		Rect rect = rectTransform.rect;
		if (rect.width <= 28f || rect.height <= 24f) {
			return;
		}

		float halfW = rect.width * 0.5f;
		float dialDim = Mathf.Min(halfW, rect.height);
		float thin = Mathf.Max(1.0f, dialDim * 0.014f);
		float med = Mathf.Max(1.5f, dialDim * 0.022f);
		float bold = Mathf.Max(2.1f, dialDim * 0.030f);

		Vector2 azCentre = new(rect.xMin + halfW * 0.5f, rect.center.y);
		DrawAzimuthCompass(vh, azCentre, dialDim * 0.41f, thin, med, bold);

		Vector2 elCentre = new(rect.xMin + halfW + halfW * 0.5f, rect.center.y);
		DrawElevationProfile(vh, elCentre, dialDim * 0.42f, thin, med, bold);
	}

	/// <summary>Draws the top-down azimuth compass ring, scan cone, bearing arrow, and foreshortened dish.</summary>
	private void DrawAzimuthCompass(
		VertexHelper vh,
		Vector2 centre,
		float radius,
		float thin,
		float med,
		float bold
	) {
		VectorMeshHelpers.AddRing(vh, centre, radius, thin, RingColor, CircleSegments);

		// Eight 45-degree ticks clockwise from north (top).
		for (int i = 0; i < 8; i++) {
			float rad = i * (Mathf.PI * 0.25f);
			bool isNorth = i == 0;
			bool isMajor = (i % 2) == 0;
			float inner = radius - (isMajor ? radius * 0.14f : radius * 0.09f);
			float outer = radius + (isNorth ? radius * 0.13f : isMajor ? radius * 0.08f : radius * 0.04f);
			Color col = isNorth ? DishRimColor : isMajor ? MajorTickColor : MinorTickColor;
			VectorMeshHelpers.AddLine(
				vh,
				VectorMeshHelpers.CirclePoint(centre, rad, inner),
				VectorMeshHelpers.CirclePoint(centre, rad, outer),
				isNorth ? bold : thin,
				col
			);
		}

		if (!_hasDish) {
			VectorMeshHelpers.AddDisc(vh, centre, radius * 0.09f, MinorTickColor, DiscSegments);
			return;
		}

		float azRad = _azimuthDeg * Mathf.Deg2Rad;
		float halfConeRad = Mathf.Min(_fovDeg, 80f) * 0.5f * Mathf.Deg2Rad;

		// Subtle translucent scan cone wedge behind the dish silhouette.
		const int wedgeSteps = 8;
		Color wedgeColor = UiTheme.WithAlpha(_beamColor, 0.12f);
		float coneRadius = radius * 0.93f;
		for (int i = 0; i < wedgeSteps; i++) {
			float a0 = azRad - halfConeRad + (2f * halfConeRad * i / wedgeSteps);
			float a1 = azRad - halfConeRad + (2f * halfConeRad * (i + 1) / wedgeSteps);
			VectorMeshHelpers.AddTriangle(
				vh,
				centre,
				VectorMeshHelpers.CirclePoint(centre, a0, coneRadius),
				VectorMeshHelpers.CirclePoint(centre, a1, coneRadius),
				wedgeColor
			);
		}

		Vector2 forward = new(Mathf.Sin(azRad), Mathf.Cos(azRad));
		Vector2 right = new(forward.y, -forward.x);

		// Bearing pointer extending from centre to compass ring rim.
		if (_isSlewing) {
			float tRad = _targetAzDeg * Mathf.Deg2Rad;
			Vector2 tInner = VectorMeshHelpers.CirclePoint(centre, tRad, radius * 0.80f);
			Vector2 tOuter = VectorMeshHelpers.CirclePoint(centre, tRad, radius * 1.08f);
			VectorMeshHelpers.AddLine(vh, tInner, tOuter, med, ScreenTheme.VariantWarning);
		}
		Vector2 tip = centre + forward * (radius * 0.96f);
		VectorMeshHelpers.AddLine(vh, centre, tip, med, _beamColor);

		Vector2 arrowBase = centre + forward * (radius * 0.80f);
		float arrowHalfW = radius * 0.09f;
		VectorMeshHelpers.AddTriangle(vh, tip, arrowBase - right * arrowHalfW, arrowBase + right * arrowHalfW, _beamColor);

		// Top-down foreshortened circular dish silhouette (opens to a full circle at EL 90 deg).
		float elRad = _elevationDeg * Mathf.Deg2Rad;
		float dishR = radius * 0.42f;
		float dishDepth = dishR * Mathf.Lerp(0.36f, 1.0f, Mathf.Sin(elRad));

		for (int i = 0; i < EllipseSegments; i++) {
			float a = (Mathf.PI * 2f * i) / EllipseSegments;
			float lx = Mathf.Cos(a) * dishR;
			float ly = Mathf.Sin(a) * dishDepth;
			_ellipseVerts[i] = centre + right * lx + forward * ly;
		}
		VectorMeshHelpers.AddConvexPolygon(vh, _ellipseVerts, DishFillColor);

		for (int i = 0; i < EllipseSegments; i++) {
			VectorMeshHelpers.AddLine(vh, _ellipseVerts[i], _ellipseVerts[(i + 1) % EllipseSegments], med, DishRimColor);
		}

		// Feed-horn crosshair and central hub dot.
		Vector2 feedPos = centre + forward * (dishR * 0.24f * Mathf.Cos(elRad));
		VectorMeshHelpers.AddLine(vh, centre - right * (dishR * 0.55f), feedPos, thin, MastColor);
		VectorMeshHelpers.AddLine(vh, centre + right * (dishR * 0.55f), feedPos, thin, MastColor);
		VectorMeshHelpers.AddDisc(vh, feedPos, radius * 0.065f, _beamColor, DiscSegments);
	}

	/// <summary>Draws the side-profile 0..90 degree elevation arc, pedestal mast, and curved parabolic dish.</summary>
	private void DrawElevationProfile(
		VertexHelper vh,
		Vector2 centre,
		float radius,
		float thin,
		float med,
		float bold
	) {
		float groundY = centre.y - radius * 0.82f;
		float pivotX = centre.x - radius * 0.42f;
		// Keep pivot high enough above groundY so the dish reflector clears the ground cleanly at EL 00 deg.
		Vector2 pivot = new(pivotX, groundY + radius * 0.52f);
		float arcRadius = radius * 1.18f;

		// Ground baseline.
		VectorMeshHelpers.AddLine(
			vh,
			new Vector2(centre.x - radius * 0.88f, groundY),
			new Vector2(centre.x + radius * 0.88f, groundY),
			thin,
			RingColor
		);

		// Subtle horizontal and zenith reference axes from pivot.
		VectorMeshHelpers.AddLine(vh, pivot, pivot + new Vector2(arcRadius * 1.02f, 0f), thin, UiTheme.WithAlpha(RingColor, 0.30f));
		VectorMeshHelpers.AddLine(vh, pivot, pivot + new Vector2(0f, arcRadius * 1.02f), thin, UiTheme.WithAlpha(RingColor, 0.30f));

		// Quarter-circle elevation arc (0 deg horizon right -> 90 deg zenith up).
		Vector2 prev = pivot + new Vector2(arcRadius, 0f);
		for (int i = 1; i <= ArcSegments; i++) {
			float a = (Mathf.PI * 0.5f) * i / ArcSegments;
			Vector2 next = pivot + new Vector2(Mathf.Cos(a) * arcRadius, Mathf.Sin(a) * arcRadius);
			VectorMeshHelpers.AddLine(vh, prev, next, thin, RingColor);
			prev = next;
		}

		// Elevation ticks at 0, 30, 45, 60, and 90 degrees.
		float[] tickDegs = [0f, 30f, 45f, 60f, 90f];
		for (int i = 0; i < tickDegs.Length; i++) {
			float rad = tickDegs[i] * Mathf.Deg2Rad;
			Vector2 dir = new(Mathf.Cos(rad), Mathf.Sin(rad));
			bool isMajor = i == 0 || i == 2 || i == 4;
			float inner = arcRadius - (isMajor ? radius * 0.13f : radius * 0.08f);
			float outer = arcRadius + (isMajor ? radius * 0.08f : radius * 0.04f);
			VectorMeshHelpers.AddLine(
				vh,
				pivot + dir * inner,
				pivot + dir * outer,
				isMajor ? med : thin,
				isMajor ? MajorTickColor : MinorTickColor
			);
		}

		// Trapezoidal pedestal base + vertical mast (matching SolarPanelSchematicGraphic).
		_baseVerts[0] = new Vector2(pivot.x - radius * 0.36f, groundY);
		_baseVerts[1] = new Vector2(pivot.x + radius * 0.36f, groundY);
		_baseVerts[2] = new Vector2(pivot.x + radius * 0.16f, groundY + radius * 0.16f);
		_baseVerts[3] = new Vector2(pivot.x - radius * 0.16f, groundY + radius * 0.16f);
		VectorMeshHelpers.AddConvexPolygon(vh, _baseVerts, BackingColor);
		VectorMeshHelpers.AddLine(vh, new Vector2(pivot.x, groundY + radius * 0.14f), pivot, bold * 1.1f, MastColor);

		if (!_hasDish) {
			VectorMeshHelpers.AddDisc(vh, pivot, radius * 0.09f, MinorTickColor, DiscSegments);
			return;
		}

		// Dish boresight basis (0 deg = horizon right, 90 deg = straight up).
		float elRad = _elevationDeg * Mathf.Deg2Rad;
		Vector2 aim = new(Mathf.Cos(elRad), Mathf.Sin(elRad));
		Vector2 perp = new(-aim.y, aim.x);

		// Boresight pointer and arrowhead extending to the elevation arc.
		if (_isSlewing) {
			float tElRad = _targetElDeg * Mathf.Deg2Rad;
			Vector2 tAim = new(Mathf.Cos(tElRad), Mathf.Sin(tElRad));
			VectorMeshHelpers.AddLine(vh, pivot + tAim * (arcRadius * 0.84f), pivot + tAim * (arcRadius * 1.08f), med, ScreenTheme.VariantWarning);
		}
		Vector2 beamStart = pivot + aim * (radius * 0.14f);
		Vector2 beamTip = pivot + aim * (arcRadius - radius * 0.03f);
		VectorMeshHelpers.AddLine(vh, beamStart, beamTip, med, _beamColor);

		Vector2 arrowBase = pivot + aim * (arcRadius - radius * 0.18f);
		float arrowHalfW = radius * 0.08f;
		VectorMeshHelpers.AddTriangle(vh, beamTip, arrowBase - perp * arrowHalfW, arrowBase + perp * arrowHalfW, _beamColor);

		// Smooth 6-segment curved parabolic reflector (backing rib + bright reflective face).
		float dishHalf = radius * 0.38f;
		float cupDepth = radius * 0.14f;
		Vector2 vertexPos = pivot + aim * (radius * 0.08f);
		Vector2 backOffset = -aim * (radius * 0.045f);

		Vector2 prevFront = Vector2.zero;
		Vector2 prevBack = Vector2.zero;
		for (int i = 0; i <= DishCurveSegments; i++) {
			float u = -1f + (2f * i / DishCurveSegments);
			Vector2 frontPt = vertexPos + perp * (u * dishHalf) + aim * (u * u * cupDepth);
			Vector2 backPt = frontPt + backOffset;
			if (i > 0) {
				VectorMeshHelpers.AddLine(vh, prevBack, backPt, bold * 1.15f, BackingColor);
				VectorMeshHelpers.AddLine(vh, prevFront, frontPt, med * 1.15f, DishRimColor);
			}
			prevFront = frontPt;
			prevBack = backPt;
		}

		// Feed-horn struts and focal point receiver.
		Vector2 rimTop = vertexPos + perp * (dishHalf * 0.72f) + aim * (0.52f * cupDepth);
		Vector2 rimBot = vertexPos - perp * (dishHalf * 0.72f) + aim * (0.52f * cupDepth);
		Vector2 feedTip = vertexPos + aim * (radius * 0.30f);
		VectorMeshHelpers.AddLine(vh, rimTop, feedTip, thin, MastColor);
		VectorMeshHelpers.AddLine(vh, rimBot, feedTip, thin, MastColor);
		VectorMeshHelpers.AddDisc(vh, feedTip, radius * 0.055f, _beamColor, DiscSegments);

		// Pivot hub cap.
		VectorMeshHelpers.AddDisc(vh, pivot, radius * 0.085f, DishRimColor, DiscSegments);
	}
}
