// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.UI;

/// <summary>
/// Forwarding alias to <see cref="ScreenVectorMesh"/> for Delightful Diegetics <see cref="MaskableGraphic"/> gauges and maps.
/// </summary>
public static class VectorMeshHelpers {
	/// <inheritdoc cref="ScreenVectorMesh.CirclePoint" />
	public static Vector2 CirclePoint(Vector2 centre, float clockwiseRadFromUp, float radius) =>
		ScreenVectorMesh.CirclePoint(centre, clockwiseRadFromUp, radius);

	/// <inheritdoc cref="ScreenVectorMesh.AddLine" />
	public static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color colour) =>
		ScreenVectorMesh.AddLine(vh, a, b, thickness, colour);

	/// <inheritdoc cref="ScreenVectorMesh.AddDashedLine" />
	public static void AddDashedLine(
		VertexHelper vh,
		Vector2 a,
		Vector2 b,
		float thickness,
		Color colour,
		float dashLen = 7f,
		float gapLen = 5f
	) => ScreenVectorMesh.AddDashedLine(vh, a, b, thickness, colour, dashLen, gapLen);

	/// <inheritdoc cref="ScreenVectorMesh.AddTriangle" />
	public static void AddTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color colour) =>
		ScreenVectorMesh.AddTriangle(vh, a, b, c, colour);

	/// <inheritdoc cref="ScreenVectorMesh.AddConvexPolygon" />
	public static void AddConvexPolygon(VertexHelper vh, Vector2[] pts, Color colour) =>
		ScreenVectorMesh.AddConvexPolygon(vh, pts, colour);

	/// <inheritdoc cref="ScreenVectorMesh.AddDisc" />
	public static void AddDisc(VertexHelper vh, Vector2 centre, float radius, Color colour, int segments = 14) =>
		ScreenVectorMesh.AddDisc(vh, centre, radius, colour, segments);

	/// <inheritdoc cref="ScreenVectorMesh.AddRing" />
	public static void AddRing(VertexHelper vh, Vector2 centre, float radius, float thickness, Color colour, int segments = 36) =>
		ScreenVectorMesh.AddRing(vh, centre, radius, thickness, colour, segments);

	/// <inheritdoc cref="ScreenVectorMesh.AddArcBand" />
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
	) => ScreenVectorMesh.AddArcBand(vh, centre, radius, thickness, fromDeg, toDeg, colour, segmentsForFullSweep, fullSweepDeg);
}
