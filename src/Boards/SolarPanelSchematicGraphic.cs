// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Dual 2D schematic display for a Stationeers Solar Panel: a top-down azimuth compass
/// (0..360 deg with 45-degree marks) and a side-profile elevation arc (15..165 deg).
/// </summary>
internal sealed class SolarPanelSchematicGraphic : MaskableGraphic {
	private static readonly Color RingColor = new(0.55f, 0.58f, 0.64f, 0.45f);
	private static readonly Color MajorTickColor = new(0.76f, 0.80f, 0.86f, 0.78f);
	private static readonly Color MinorTickColor = new(0.58f, 0.62f, 0.68f, 0.48f);
	private static readonly Color AccentColor = ScreenTheme.VariantAccent;

	private static readonly Color PanelFillColor = new(0.16f, 0.24f, 0.35f, 0.72f);
	private static readonly Color PanelFrameColor = UiTheme.Rgb(228, 232, 238);
	private static readonly Color PanelGridColor = new(0.70f, 0.78f, 0.88f, 0.52f);
	private static readonly Color PanelBackingColor = new(0.38f, 0.42f, 0.48f, 0.90f);
	private static readonly Color PanelGlassColor = new(0.58f, 0.76f, 0.94f, 0.95f);
	private static readonly Color MastColor = new(0.62f, 0.66f, 0.72f, 0.85f);

	private static readonly float[] ElevationTickOffsets = [-75f, -45f, 0f, 45f, 75f];

	private const int CircleSegments = 48;
	private const int ArcSegments = 28;
	private const int DiscSegments = 12;
	private const float CornerChamfer = 0.22f;

	private readonly Vector2[] _octVerts = new Vector2[8];
	private readonly Vector2[] _baseVerts = new Vector2[4];

	private float _horizontal;
	private float _vertical = 0.5f;

	/// <summary>Updates the displayed panel orientation, redrawing only when changed.</summary>
	public void SetOrientation(float horizontal01, float vertical01) {
		float h = Mathf.Clamp01(horizontal01);
		float v = Mathf.Clamp01(vertical01);

		if (Mathf.Abs(h - _horizontal) < 0.001f && Mathf.Abs(v - _vertical) < 0.001f) {
			return;
		}

		_horizontal = h;
		_vertical = v;
		SetVerticesDirty();
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();

		Rect rect = rectTransform.rect;
		if (rect.width <= 16f || rect.height <= 16f) {
			return;
		}

		bool stackVertically = rect.height > rect.width * 1.15f;
		float cellW = stackVertically ? rect.width : rect.width * 0.5f;
		float cellH = stackVertically ? rect.height * 0.5f : rect.height;
		float dialDim = Mathf.Min(cellW, cellH);
		float thin = Mathf.Max(1.2f, dialDim * 0.011f);
		float med = Mathf.Max(1.8f, dialDim * 0.016f);
		float bold = Mathf.Max(2.4f, dialDim * 0.022f);

		Vector2 azimuthCentre = stackVertically
			? new Vector2(rect.center.x, rect.yMin + cellH * 1.5f)
			: new Vector2(rect.xMin + cellW * 0.5f, rect.center.y);
		DrawTopDownAzimuth(vh, azimuthCentre, dialDim * 0.43f, thin, med, bold);

		Vector2 elevationCentre = stackVertically
			? new Vector2(rect.center.x, rect.yMin + cellH * 0.5f)
			: new Vector2(rect.xMin + cellW * 1.5f, rect.center.y);
		DrawSideProfileElevation(vh, elevationCentre, dialDim * 0.43f, thin, med, bold);
	}

	/// <summary>Draws the top-down azimuth compass ring, heading pointer, and octagonal 3x3 panel.</summary>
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

		// Heading pointer extending from panel centre to compass ring rim.
		float yawRad = _horizontal * Mathf.PI * 2f;
		float sinY = Mathf.Sin(yawRad);
		float cosY = Mathf.Cos(yawRad);
		Vector2 forward = new(sinY, cosY);
		Vector2 right = new(cosY, -sinY);

		Vector2 ringTip = centre + forward * (ringRadius - ringRadius * 0.02f);
		VectorMeshHelpers.AddLine(vh, centre, ringTip, med, AccentColor);

		Vector2 tipBase = centre + forward * (ringRadius - ringRadius * 0.14f);
		float tipHalfW = ringRadius * 0.07f;
		VectorMeshHelpers.AddTriangle(vh, ringTip, tipBase - right * tipHalfW, tipBase + right * tipHalfW, AccentColor);

		DrawTopDownOctagonalPanel(vh, centre, forward, right, ringRadius, thin, med, bold);
	}

	private static void DrawAzimuthTicks(VertexHelper vh, Vector2 centre, float ringRadius, float thin, float bold) {
		// Eight 45-degree ticks (0, 45, 90, 135, 180, 225, 270, 315) clockwise from top.
		for (int i = 0; i < 8; i++) {
			float rad = i * (Mathf.PI * 0.25f);
			bool isZero = i == 0;
			bool isMajor = (i % 2) == 0;
			float inner = ringRadius - (isMajor ? ringRadius * 0.13f : ringRadius * 0.08f);
			float outer = ringRadius + GetAzimuthTickOuterOffset(isZero, isMajor, ringRadius);
			Color col = GetTickColor(isZero, isMajor);
			VectorMeshHelpers.AddLine(vh, VectorMeshHelpers.CirclePoint(centre, rad, inner), VectorMeshHelpers.CirclePoint(centre, rad, outer), isZero ? bold : thin, col);
		}
	}

	private void DrawTopDownOctagonalPanel(
		VertexHelper vh,
		Vector2 centre,
		Vector2 forward,
		Vector2 right,
		float ringRadius,
		float thin,
		float med,
		float bold
	) {
		// Top-down chamfered octagonal 3x3 solar panel silhouette, foreshortened by pitch away from flat (90 deg).
		float pitchRad = (_vertical - 0.5f) * 150f * Mathf.Deg2Rad;
		float tiltScale = Mathf.Lerp(0.62f, 1.0f, Mathf.Abs(Mathf.Cos(pitchRad)));

		float halfX = ringRadius * 0.54f;
		float halfY = halfX * tiltScale;
		float innerX = halfX * (1f - CornerChamfer * 2f);
		float innerY = halfY * (1f - CornerChamfer * 2f);

		_octVerts[0] = LocalPoint(centre, right, forward, -innerX, -halfY);
		_octVerts[1] = LocalPoint(centre, right, forward,  innerX, -halfY);
		_octVerts[2] = LocalPoint(centre, right, forward,  halfX, -innerY);
		_octVerts[3] = LocalPoint(centre, right, forward,  halfX,  innerY);
		_octVerts[4] = LocalPoint(centre, right, forward,  innerX,  halfY);
		_octVerts[5] = LocalPoint(centre, right, forward, -innerX,  halfY);
		_octVerts[6] = LocalPoint(centre, right, forward, -halfX,  innerY);
		_octVerts[7] = LocalPoint(centre, right, forward, -halfX, -innerY);

		VectorMeshHelpers.AddConvexPolygon(vh, _octVerts, PanelFillColor);

		// 3x3 solar cell divider grid.
		float thirdX = halfX / 3f;
		float thirdY = halfY / 3f;
		VectorMeshHelpers.AddLine(vh,
			LocalPoint(centre, right, forward, -thirdX, -halfY),
			LocalPoint(centre, right, forward, -thirdX,  halfY), thin, PanelGridColor);
		VectorMeshHelpers.AddLine(vh,
			LocalPoint(centre, right, forward,  thirdX, -halfY),
			LocalPoint(centre, right, forward,  thirdX,  halfY), thin, PanelGridColor);
		VectorMeshHelpers.AddLine(vh,
			LocalPoint(centre, right, forward, -halfX, -thirdY),
			LocalPoint(centre, right, forward,  halfX, -thirdY), thin, PanelGridColor);
		VectorMeshHelpers.AddLine(vh,
			LocalPoint(centre, right, forward, -halfX,  thirdY),
			LocalPoint(centre, right, forward,  halfX,  thirdY), thin, PanelGridColor);

		// Outer octagonal frame with the leading edge accented in orange.
		for (int i = 0; i < 8; i++) {
			bool isLeadingEdge = i == 4;
			VectorMeshHelpers.AddLine(vh, _octVerts[i], _octVerts[(i + 1) % 8], isLeadingEdge ? bold : med, isLeadingEdge ? AccentColor : PanelFrameColor);
		}
	}

	private static float GetAzimuthTickOuterOffset(bool isZero, bool isMajor, float ringRadius) {
		if (isZero) {
			return ringRadius * 0.15f;
		}
		return isMajor ? ringRadius * 0.09f : ringRadius * 0.05f;
	}

	private static Color GetTickColor(bool isAccent, bool isMajor) {
		if (isAccent) {
			return AccentColor;
		}
		return isMajor ? MajorTickColor : MinorTickColor;
	}

	/// <summary>Draws the side-profile elevation arc, pedestal mast, and tilting solar panel head.</summary>
	private void DrawSideProfileElevation(
		VertexHelper vh,
		Vector2 centre,
		float radius,
		float thin,
		float med,
		float bold
	) {
		float groundY = centre.y - radius * 0.72f;
		Vector2 pivot = new(centre.x, groundY + radius * 0.56f);
		float arcRadius = radius * 0.96f;

		// Elevation arc spanning vanilla 15..165 deg (-75..+75 deg from straight up).
		const float minDeg = -75f;
		const float maxDeg = 75f;
		Vector2 prev = VectorMeshHelpers.CirclePoint(pivot, minDeg * Mathf.Deg2Rad, arcRadius);
		for (int i = 1; i <= ArcSegments; i++) {
			float deg = Mathf.Lerp(minDeg, maxDeg, i / (float)ArcSegments);
			Vector2 next = VectorMeshHelpers.CirclePoint(pivot, deg * Mathf.Deg2Rad, arcRadius);
			VectorMeshHelpers.AddLine(vh, prev, next, thin, RingColor);
			prev = next;
		}

		// Elevation ticks at 15, 45, 90 (straight up), 135, and 165 deg.
		for (int i = 0; i < ElevationTickOffsets.Length; i++) {
			float offset = ElevationTickOffsets[i];
			float rad = offset * Mathf.Deg2Rad;
			bool isTop = Mathf.Abs(offset) < 0.1f;
			bool isEnd = Mathf.Abs(offset) > 70f;
			float inner = arcRadius - (isTop || isEnd ? radius * 0.11f : radius * 0.07f);
			float outer = arcRadius + (isTop ? radius * 0.13f : radius * 0.07f);
			Color col = GetTickColor(isTop, isEnd);
			VectorMeshHelpers.AddLine(vh, VectorMeshHelpers.CirclePoint(pivot, rad, inner), VectorMeshHelpers.CirclePoint(pivot, rad, outer), isTop ? bold : thin, col);
		}

		// Ground line and Stationeers solar panel pedestal base + mast.
		VectorMeshHelpers.AddLine(vh,
			new Vector2(centre.x - radius * 0.84f, groundY),
			new Vector2(centre.x + radius * 0.84f, groundY),
			thin, RingColor);

		_baseVerts[0] = new Vector2(centre.x - radius * 0.44f, groundY);
		_baseVerts[1] = new Vector2(centre.x + radius * 0.44f, groundY);
		_baseVerts[2] = new Vector2(centre.x + radius * 0.20f, groundY + radius * 0.16f);
		_baseVerts[3] = new Vector2(centre.x - radius * 0.20f, groundY + radius * 0.16f);
		VectorMeshHelpers.AddConvexPolygon(vh, _baseVerts, PanelBackingColor);

		VectorMeshHelpers.AddLine(vh, new Vector2(centre.x, groundY + radius * 0.14f), pivot, bold * 1.15f, MastColor);

		// Side-profile solar panel head rotating -75..+75 deg around pivot.
		float pitchRad = (_vertical - 0.5f) * 150f * Mathf.Deg2Rad;
		Vector2 normal = new(Mathf.Sin(pitchRad), Mathf.Cos(pitchRad));
		Vector2 tangent = new(Mathf.Cos(pitchRad), -Mathf.Sin(pitchRad));

		Vector2 panelOrigin = pivot + normal * (radius * 0.14f);
		Vector2 arcTip = pivot + normal * (arcRadius - radius * 0.03f);
		VectorMeshHelpers.AddLine(vh, panelOrigin, arcTip, med, AccentColor);

		Vector2 tipBase = pivot + normal * (arcRadius - radius * 0.16f);
		float tipHalfW = radius * 0.07f;
		VectorMeshHelpers.AddTriangle(vh, arcTip, tipBase - tangent * tipHalfW, tipBase + tangent * tipHalfW, AccentColor);

		// Backing chassis bar (underside of the panel).
		float panelHalfLen = radius * 0.66f;
		float chassisThick = Mathf.Max(3.5f, radius * 0.10f);
		Vector2 backCentre = pivot + normal * (radius * 0.10f);
		VectorMeshHelpers.AddLine(vh, backCentre - tangent * panelHalfLen, backCentre + tangent * panelHalfLen, chassisThick, PanelBackingColor);

		// Photovoltaic glass top face (3 distinct cell segments along the top edge).
		Vector2 glassCentre = backCentre + normal * (chassisThick * 0.62f);
		float glassThick = Mathf.Max(2.2f, radius * 0.06f);
		float segSpan = (panelHalfLen * 2f) / 3f;
		float gap = radius * 0.035f;
		for (int s = 0; s < 3; s++) {
			float startT = -panelHalfLen + s * segSpan + gap;
			float endT = -panelHalfLen + (s + 1) * segSpan - gap;
			VectorMeshHelpers.AddLine(vh, glassCentre + tangent * startT, glassCentre + tangent * endT, glassThick, PanelGlassColor);
		}

		VectorMeshHelpers.AddDisc(vh, pivot, radius * 0.085f, PanelFrameColor, DiscSegments);
	}

	/// <summary>Transforms local 2D coordinates into the rotated panel basis.</summary>
	private static Vector2 LocalPoint(Vector2 centre, Vector2 right, Vector2 up, float x, float y) =>
		centre + right * x + up * y;
}
