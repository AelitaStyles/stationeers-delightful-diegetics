// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Dual 2D vector schematic for a <see cref="Assets.Scripts.Objects.Electrical.SatelliteDish"/>,
/// matching <see cref="SolarPanelSchematicGraphic"/>: a top-down azimuth compass (0..360 deg)
/// with a foreshortened parabolic bowl and tripod feed horn on the left, and a side-profile
/// zenith-to-horizon elevation arc (0 deg straight up to 90 deg horizon) on the right.
/// </summary>
internal sealed class CommsDishAttitudeGraphic : MaskableGraphic {
	private static readonly Color RingColor = new(0.55f, 0.58f, 0.64f, 0.45f);
	private static readonly Color MajorTickColor = new(0.76f, 0.80f, 0.86f, 0.78f);
	private static readonly Color MinorTickColor = new(0.58f, 0.62f, 0.68f, 0.48f);
	private static readonly Color AccentColor = ScreenTheme.VariantAccent;

	private static readonly Color DishFillColor = new(0.16f, 0.24f, 0.35f, 0.72f);
	private static readonly Color DishFrameColor = UiTheme.Rgb(228, 232, 238);
	private static readonly Color DishRibColor = new(0.70f, 0.78f, 0.88f, 0.50f);
	private static readonly Color DishBackingColor = new(0.38f, 0.42f, 0.48f, 0.90f);
	private static readonly Color DishSurfaceColor = new(0.58f, 0.76f, 0.94f, 0.95f);
	private static readonly Color MastColor = new(0.62f, 0.66f, 0.72f, 0.85f);

	private static readonly float[] VerticalTicksDeg = [0f, 30f, 45f, 60f, 90f];

	private const int CircleSegments = 48;
	private const int ArcSegments = 24;
	private const int DiscSegments = 12;
	private const int DishCurveSegments = 8;
	private const int EllipseSegments = 24;

	private readonly Vector2[] _baseVerts = new Vector2[4];
	private readonly Vector2[] _outerEllipse = new Vector2[EllipseSegments];
	private readonly Vector2[] _innerEllipse = new Vector2[EllipseSegments];

	private float _azimuthDeg;
	private float _verticalDeg;
	private float _targetAzDeg;
	private float _targetVertDeg;
	private bool _isSlewing;
	private bool _hasDish;
	private Color _pointerColor = AccentColor;

	/// <summary>Updates the displayed dish orientation in degrees (<c>0..360</c> horizontal, <c>0..90</c> zenith-down vertical).</summary>
	public void SetAttitude(
		bool hasDish,
		float azimuthDeg,
		float verticalDeg,
		Color pointerColor,
		bool isSlewing = false,
		float targetAzDeg = 0f,
		float targetVertDeg = 0f
	) {
		float az = ((azimuthDeg % 360f) + 360f) % 360f;
		float vert = Mathf.Clamp(verticalDeg, 0f, 90f);
		float tAz = ((targetAzDeg % 360f) + 360f) % 360f;
		float tVert = Mathf.Clamp(targetVertDeg, 0f, 90f);

		if (hasDish == _hasDish
			&& isSlewing == _isSlewing
			&& Mathf.Abs(az - _azimuthDeg) < 0.2f
			&& Mathf.Abs(vert - _verticalDeg) < 0.2f
			&& (!isSlewing || (Mathf.Abs(tAz - _targetAzDeg) < 0.2f && Mathf.Abs(tVert - _targetVertDeg) < 0.2f))
			&& pointerColor == _pointerColor) {
			return;
		}

		_hasDish = hasDish;
		_azimuthDeg = az;
		_verticalDeg = vert;
		_isSlewing = isSlewing;
		_targetAzDeg = tAz;
		_targetVertDeg = tVert;
		_pointerColor = pointerColor;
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
		float thin = Mathf.Max(1.1f, dialDim * 0.013f);
		float med = Mathf.Max(1.6f, dialDim * 0.020f);
		float bold = Mathf.Max(2.2f, dialDim * 0.028f);

		Vector2 azCentre = new(rect.xMin + halfW * 0.5f, rect.center.y);
		DrawTopDownAzimuth(vh, azCentre, dialDim * 0.42f, thin, med, bold);

		Vector2 elCentre = new(rect.xMin + halfW + halfW * 0.5f, rect.center.y);
		DrawSideProfileElevation(vh, elCentre, dialDim * 0.42f, thin, med, bold);
	}

	/// <summary>Draws the top-down azimuth compass, bearing vector, and foreshortened parabolic bowl with tripod feed horn.</summary>
	private void DrawTopDownAzimuth(
		VertexHelper vh,
		Vector2 centre,
		float ringRadius,
		float thin,
		float med,
		float bold
	) {
		VectorMeshHelpers.AddRing(vh, centre, ringRadius, thin, RingColor, CircleSegments);
		DrawAzimuthTicks(vh, centre, ringRadius, thin, bold);

		if (!_hasDish) {
			VectorMeshHelpers.AddDisc(vh, centre, ringRadius * 0.08f, MinorTickColor, DiscSegments);
			return;
		}

		float azRad = _azimuthDeg * Mathf.Deg2Rad;
		float sinAz = Mathf.Sin(azRad);
		float cosAz = Mathf.Cos(azRad);
		Vector2 forward = new(sinAz, cosAz);
		Vector2 right = new(cosAz, -sinAz);

		if (_isSlewing) {
			DrawSlewingMarker(vh, centre, _targetAzDeg * Mathf.Deg2Rad, ringRadius, 0.80f, thin, med);
		}

		// Bearing pointer extending from centre to compass rim.
		Vector2 ringTip = centre + forward * (ringRadius * 0.97f);
		VectorMeshHelpers.AddLine(vh, centre, ringTip, med, _pointerColor);

		Vector2 tipBase = centre + forward * (ringRadius * 0.82f);
		float tipHalfW = ringRadius * 0.08f;
		VectorMeshHelpers.AddTriangle(vh, ringTip, tipBase - right * tipHalfW, tipBase + right * tipHalfW, _pointerColor);

		DrawTopDownParabolicBowl(vh, centre, forward, right, ringRadius, thin, med);
	}

	private static void DrawAzimuthTicks(VertexHelper vh, Vector2 centre, float ringRadius, float thin, float bold) {
		// Eight 45-degree ticks clockwise from 0 deg (top), matching SolarPanelSchematicGraphic.
		for (int i = 0; i < 8; i++) {
			float rad = i * (Mathf.PI * 0.25f);
			bool isZero = i == 0;
			bool isMajor = (i % 2) == 0;
			float inner = ringRadius - (isMajor ? ringRadius * 0.13f : ringRadius * 0.08f);
			float outerOffset = GetTickOuterOffset(isZero, isMajor, ringRadius, 0.14f, 0.08f, 0.04f);
			Color col = GetTickColor(isZero, isMajor);
			VectorMeshHelpers.AddLine(
				vh,
				VectorMeshHelpers.CirclePoint(centre, rad, inner),
				VectorMeshHelpers.CirclePoint(centre, rad, ringRadius + outerOffset),
				isZero ? bold : thin,
				col
			);
		}
	}

	private static void DrawSlewingMarker(
		VertexHelper vh,
		Vector2 origin,
		float targetRad,
		float arcRadius,
		float tickInnerRatio,
		float thin,
		float med
	) {
		Vector2 targetDir = new(Mathf.Sin(targetRad), Mathf.Cos(targetRad));
		VectorMeshHelpers.AddLine(vh, origin, origin + targetDir * (arcRadius * 0.94f), thin, UiTheme.WithAlpha(ScreenTheme.VariantWarning, 0.35f));
		VectorMeshHelpers.AddLine(
			vh,
			origin + targetDir * (arcRadius * tickInnerRatio),
			origin + targetDir * (arcRadius * 1.10f),
			med,
			ScreenTheme.VariantWarning
		);
	}

	private void DrawTopDownParabolicBowl(
		VertexHelper vh,
		Vector2 centre,
		Vector2 forward,
		Vector2 right,
		float ringRadius,
		float thin,
		float med
	) {
		// Top-down parabolic bowl: full circle at 0 deg (zenith), foreshortening smoothly toward 90 deg (horizon).
		float vertRad = _verticalDeg * Mathf.Deg2Rad;
		float dishR = ringRadius * 0.50f;
		float dishDepth = dishR * Mathf.Lerp(1.0f, 0.42f, Mathf.Sin(vertRad));

		for (int i = 0; i < EllipseSegments; i++) {
			float a = (Mathf.PI * 2f * i) / EllipseSegments;
			float c = Mathf.Cos(a);
			float s = Mathf.Sin(a);
			_outerEllipse[i] = centre + right * (c * dishR) + forward * (s * dishDepth);
			_innerEllipse[i] = centre + right * (c * dishR * 0.56f) + forward * (s * dishDepth * 0.56f);
		}

		VectorMeshHelpers.AddConvexPolygon(vh, _outerEllipse, DishFillColor);

		for (int i = 0; i < EllipseSegments; i++) {
			int next = (i + 1) % EllipseSegments;
			VectorMeshHelpers.AddLine(vh, _innerEllipse[i], _innerEllipse[next], thin, DishRibColor);
			VectorMeshHelpers.AddLine(vh, _outerEllipse[i], _outerEllipse[next], med, DishFrameColor);
		}

		// Three tripod feed-horn struts meeting at the projected LNB hub.
		Vector2 feedPos = centre + forward * (dishR * 0.34f * Mathf.Sin(vertRad));
		for (int leg = 0; leg < 3; leg++) {
			float legAngle = (Mathf.PI * 0.5f) + leg * (Mathf.PI * 2f / 3f);
			Vector2 rimAnchor = centre
				+ right * (Mathf.Cos(legAngle) * dishR * 0.92f)
				+ forward * (Mathf.Sin(legAngle) * dishDepth * 0.92f);
			VectorMeshHelpers.AddLine(vh, rimAnchor, feedPos, thin, DishRibColor);
		}
		VectorMeshHelpers.AddDisc(vh, feedPos, ringRadius * 0.075f, DishFrameColor, DiscSegments);
	}

	/// <summary>Draws the side-profile zenith-to-horizon arc (0..90 deg), pedestal mast, and parabolic reflector.</summary>
	private void DrawSideProfileElevation(
		VertexHelper vh,
		Vector2 centre,
		float radius,
		float thin,
		float med,
		float bold
	) {
		float groundY = centre.y - radius * 0.74f;
		float pivotX = centre.x - radius * 0.34f;
		Vector2 pivot = new(pivotX, groundY + radius * 0.54f);
		float arcRadius = radius * 1.12f;

		DrawElevationArcAndTicks(vh, pivot, radius, arcRadius, thin, bold);
		DrawPedestal(vh, centre, pivot, groundY, radius, thin, bold);

		if (!_hasDish) {
			VectorMeshHelpers.AddDisc(vh, pivot, radius * 0.08f, MinorTickColor, DiscSegments);
			return;
		}

		// Boresight basis: 0 deg = straight up (0, 1), 90 deg = horizon right (1, 0).
		float vertRad = _verticalDeg * Mathf.Deg2Rad;
		Vector2 aim = new(Mathf.Sin(vertRad), Mathf.Cos(vertRad));
		Vector2 perp = new(Mathf.Cos(vertRad), -Mathf.Sin(vertRad));

		if (_isSlewing) {
			DrawSlewingMarker(vh, pivot, _targetVertDeg * Mathf.Deg2Rad, arcRadius, 0.84f, thin, med);
		}

		// Aiming vector arrow extending to the elevation arc.
		Vector2 beamStart = pivot + aim * (radius * 0.16f);
		Vector2 beamTip = pivot + aim * (arcRadius - radius * 0.03f);
		VectorMeshHelpers.AddLine(vh, beamStart, beamTip, med, _pointerColor);

		Vector2 arrowBase = pivot + aim * (arcRadius - radius * 0.17f);
		float arrowHalfW = radius * 0.075f;
		VectorMeshHelpers.AddTriangle(vh, beamTip, arrowBase - perp * arrowHalfW, arrowBase + perp * arrowHalfW, _pointerColor);

		DrawSideParabolicReflector(vh, pivot, aim, perp, radius, thin, med, bold);
	}

	private static void DrawElevationArcAndTicks(
		VertexHelper vh,
		Vector2 pivot,
		float radius,
		float arcRadius,
		float thin,
		float bold
	) {
		// Quarter-circle arc spanning 0 deg (straight up / zenith) clockwise to 90 deg (horizon right).
		Vector2 prev = VectorMeshHelpers.CirclePoint(pivot, 0f, arcRadius);
		for (int i = 1; i <= ArcSegments; i++) {
			float rad = (Mathf.PI * 0.5f) * i / ArcSegments;
			Vector2 next = VectorMeshHelpers.CirclePoint(pivot, rad, arcRadius);
			VectorMeshHelpers.AddLine(vh, prev, next, thin, RingColor);
			prev = next;
		}

		// Elevation ticks at 0 (zenith, orange), 30, 45, 60, and 90 (horizon) degrees.
		for (int i = 0; i < VerticalTicksDeg.Length; i++) {
			float rad = VerticalTicksDeg[i] * Mathf.Deg2Rad;
			bool isZenith = i == 0;
			bool isMajor = i == 0 || i == 2 || i == 4;
			float inner = arcRadius - (isMajor ? radius * 0.12f : radius * 0.07f);
			float outerOffset = GetTickOuterOffset(isZenith, isMajor, radius, 0.13f, 0.08f, 0.04f);
			Color col = GetTickColor(isZenith, isMajor);
			VectorMeshHelpers.AddLine(
				vh,
				VectorMeshHelpers.CirclePoint(pivot, rad, inner),
				VectorMeshHelpers.CirclePoint(pivot, rad, arcRadius + outerOffset),
				isZenith ? bold : thin,
				col
			);
		}
	}

	private void DrawPedestal(
		VertexHelper vh,
		Vector2 centre,
		Vector2 pivot,
		float groundY,
		float radius,
		float thin,
		float bold
	) {
		// Ground line and trapezoidal pedestal base + mast (matching SolarPanelSchematicGraphic).
		VectorMeshHelpers.AddLine(
			vh,
			new Vector2(centre.x - radius * 0.86f, groundY),
			new Vector2(centre.x + radius * 0.86f, groundY),
			thin,
			RingColor
		);

		_baseVerts[0] = new Vector2(pivot.x - radius * 0.38f, groundY);
		_baseVerts[1] = new Vector2(pivot.x + radius * 0.38f, groundY);
		_baseVerts[2] = new Vector2(pivot.x + radius * 0.17f, groundY + radius * 0.16f);
		_baseVerts[3] = new Vector2(pivot.x - radius * 0.17f, groundY + radius * 0.16f);
		VectorMeshHelpers.AddConvexPolygon(vh, _baseVerts, DishBackingColor);
		VectorMeshHelpers.AddLine(vh, new Vector2(pivot.x, groundY + radius * 0.14f), pivot, bold * 1.15f, MastColor);
	}

	private static void DrawSideParabolicReflector(
		VertexHelper vh,
		Vector2 pivot,
		Vector2 aim,
		Vector2 perp,
		float radius,
		float thin,
		float med,
		float bold
	) {
		// Two-layer curved parabolic reflector (slate backing chassis + bright reflective face).
		float dishHalf = radius * 0.42f;
		float cupDepth = radius * 0.16f;
		Vector2 vertexPos = pivot + aim * (radius * 0.10f);
		Vector2 backOffset = -aim * (radius * 0.055f);

		Vector2 prevFront = Vector2.zero;
		Vector2 prevBack = Vector2.zero;
		Vector2 strutA = Vector2.zero;
		Vector2 strutB = Vector2.zero;
		for (int i = 0; i <= DishCurveSegments; i++) {
			float u = -1f + (2f * i / DishCurveSegments);
			Vector2 frontPt = vertexPos + perp * (u * dishHalf) + aim * (u * u * cupDepth);
			Vector2 backPt = frontPt + backOffset;
			if (i == 1) strutA = frontPt;
			if (i == DishCurveSegments - 1) strutB = frontPt;
			if (i > 0) {
				VectorMeshHelpers.AddLine(vh, prevBack, backPt, bold * 1.25f, DishBackingColor);
				VectorMeshHelpers.AddLine(vh, prevFront, frontPt, med * 1.1f, DishSurfaceColor);
			}
			prevFront = frontPt;
			prevBack = backPt;
		}

		// Converging feed-horn struts and LNB head.
		Vector2 feedTip = vertexPos + aim * (radius * 0.40f);
		VectorMeshHelpers.AddLine(vh, strutA, feedTip, thin, MastColor);
		VectorMeshHelpers.AddLine(vh, strutB, feedTip, thin, MastColor);
		VectorMeshHelpers.AddDisc(vh, feedTip, radius * 0.055f, DishFrameColor, DiscSegments);

		VectorMeshHelpers.AddDisc(vh, pivot, radius * 0.085f, DishFrameColor, DiscSegments);
	}

	private static float GetTickOuterOffset(bool isAccent, bool isMajor, float scale, float accentRatio, float majorRatio, float minorRatio) {
		if (isAccent) {
			return scale * accentRatio;
		}
		return isMajor ? scale * majorRatio : scale * minorRatio;
	}

	private static Color GetTickColor(bool isAccent, bool isMajor) {
		if (isAccent) {
			return AccentColor;
		}
		return isMajor ? MajorTickColor : MinorTickColor;
	}
}
