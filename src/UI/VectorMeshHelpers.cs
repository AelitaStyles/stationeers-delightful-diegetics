// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.UI;

/// <summary>
/// Shared 2D vector geometry primitives for custom <see cref="MaskableGraphic"/> gauges, maps, and reticles.
/// </summary>
public static class VectorMeshHelpers {
	/// <summary>
	/// Computes a point on a circle at <paramref name="clockwiseRadFromUp"/> clockwise from 12 o'clock.
	/// </summary>
	public static Vector2 CirclePoint(Vector2 centre, float clockwiseRadFromUp, float radius) =>
		new(centre.x + Mathf.Sin(clockwiseRadFromUp) * radius, centre.y + Mathf.Cos(clockwiseRadFromUp) * radius);

	/// <summary>
	/// Appends a thickened quad segment between <paramref name="a"/> and <paramref name="b"/>.
	/// </summary>
	public static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color colour) {
		Vector2 diff = b - a;
		float len = diff.magnitude;
		if (len < 0.001f) {
			return;
		}
		float perpX = -diff.y;
		float perpY = diff.x;
		Vector2 perp = new Vector2(perpX, perpY) * (thickness * 0.5f / len);
		int start = vh.currentVertCount;
		UIVertex vert = UIVertex.simpleVert;
		vert.color = colour;
		vert.position = a - perp; vh.AddVert(vert);
		vert.position = a + perp; vh.AddVert(vert);
		vert.position = b + perp; vh.AddVert(vert);
		vert.position = b - perp; vh.AddVert(vert);
		vh.AddTriangle(start, start + 1, start + 2);
		vh.AddTriangle(start, start + 2, start + 3);
	}

	/// <summary>
	/// Appends a dashed line between <paramref name="a"/> and <paramref name="b"/>.
	/// </summary>
	public static void AddDashedLine(
		VertexHelper vh,
		Vector2 a,
		Vector2 b,
		float thickness,
		Color colour,
		float dashLen = 7f,
		float gapLen = 5f
	) {
		Vector2 diff = b - a;
		float total = diff.magnitude;
		float step = dashLen + gapLen;
		if (total < 0.1f || dashLen <= 0f || step <= 0.001f) {
			return;
		}
		Vector2 dir = diff / total;
		for (float d = 0f; d < total; d += step) {
			float end = Mathf.Min(total, d + dashLen);
			AddLine(vh, a + dir * d, a + dir * end, thickness, colour);
		}
	}

	/// <summary>
	/// Appends a single solid-coloured triangle to <paramref name="vh"/>.
	/// </summary>
	public static void AddTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color colour) {
		int start = vh.currentVertCount;
		UIVertex vert = UIVertex.simpleVert;
		vert.color = colour;
		vert.position = a; vh.AddVert(vert);
		vert.position = b; vh.AddVert(vert);
		vert.position = c; vh.AddVert(vert);
		vh.AddTriangle(start, start + 1, start + 2);
	}

	/// <summary>
	/// Appends a triangle-fan convex polygon to <paramref name="vh"/>.
	/// </summary>
	public static void AddConvexPolygon(VertexHelper vh, Vector2[] pts, Color colour) {
		if (pts == null || pts.Length < 3) {
			return;
		}
		int start = vh.currentVertCount;
		UIVertex vert = UIVertex.simpleVert;
		vert.color = colour;
		for (int i = 0; i < pts.Length; i++) {
			vert.position = pts[i];
			vh.AddVert(vert);
		}
		for (int i = 1; i < pts.Length - 1; i++) {
			vh.AddTriangle(start, start + i, start + i + 1);
		}
	}

	/// <summary>
	/// Appends a filled regular polygon approximating a disc.
	/// </summary>
	public static void AddDisc(VertexHelper vh, Vector2 centre, float radius, Color colour, int segments = 14) {
		if (segments < 3 || radius <= 0f) {
			return;
		}
		int start = vh.currentVertCount;
		UIVertex vert = UIVertex.simpleVert;
		vert.color = colour;
		for (int i = 0; i < segments; i++) {
			vert.position = CirclePoint(centre, i * (Mathf.PI * 2f / segments), radius);
			vh.AddVert(vert);
		}
		for (int i = 1; i < segments - 1; i++) {
			vh.AddTriangle(start, start + i, start + i + 1);
		}
	}

	/// <summary>
	/// Appends an outlined circle composed of <paramref name="segments"/> line segments.
	/// </summary>
	public static void AddRing(VertexHelper vh, Vector2 centre, float radius, float thickness, Color colour, int segments = 36) {
		if (segments < 3 || radius <= 0f) {
			return;
		}
		Vector2 prev = CirclePoint(centre, 0f, radius);
		for (int i = 1; i <= segments; i++) {
			Vector2 next = CirclePoint(centre, i * (Mathf.PI * 2f / segments), radius);
			AddLine(vh, prev, next, thickness, colour);
			prev = next;
		}
	}

	/// <summary>
	/// Appends a triangle-strip arc band spanning <paramref name="fromDeg"/> to <paramref name="toDeg"/>
	/// (measured clockwise in degrees from 12 o'clock).
	/// </summary>
	public static void AddArcBand(
		VertexHelper vh,
		Vector2 centre,
		float radius,
		float thickness,
		float fromDeg,
		float toDeg,
		Color colour,
		int segmentsForFullSweep = 44,
		float fullSweepDeg = 220f
	) {
		float span = toDeg - fromDeg;
		if (span <= 0.2f) {
			return;
		}
		int steps = Mathf.Max(2, Mathf.CeilToInt(segmentsForFullSweep * (span / Mathf.Max(1f, fullSweepDeg))));
		float innerR = radius - thickness * 0.5f;
		float outerR = radius + thickness * 0.5f;

		int baseVert = vh.currentVertCount;
		UIVertex v = UIVertex.simpleVert;
		v.color = colour;

		for (int i = 0; i <= steps; i++) {
			float deg = Mathf.Lerp(fromDeg, toDeg, i / (float)steps);
			float rad = deg * Mathf.Deg2Rad;
			float sin = Mathf.Sin(rad);
			float cos = Mathf.Cos(rad);

			v.position = new Vector2(centre.x + sin * innerR, centre.y + cos * innerR);
			vh.AddVert(v);
			v.position = new Vector2(centre.x + sin * outerR, centre.y + cos * outerR);
			vh.AddVert(v);
		}

		for (int i = 0; i < steps; i++) {
			int i0 = baseVert + i * 2;
			vh.AddTriangle(i0, i0 + 1, i0 + 3);
			vh.AddTriangle(i0, i0 + 3, i0 + 2);
		}
	}
}
