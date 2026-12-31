// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

using Stationeers.UiKit;
using Stationeers.ScreenKit;

namespace DelightfulDiegetics.UI;

/// <summary>
/// Lightweight <see cref="MaskableGraphic"/> vector canvas for 2D WorldSpace orbital and schematic
/// graphs. Renders solid/dashed edges, circular rings, filled discs, and selection markers in local
/// <see cref="RectTransform"/> coordinates so everything clips cleanly inside a <see cref="RectMask2D"/>.
/// </summary>
public sealed class VectorMapCanvas : MaskableGraphic {
	/// <summary>Queued 2D vector line segment for <see cref="VectorMapCanvas"/>.</summary>
	private struct EdgeRecord {
		public Vector2 A;
		public Vector2 B;
		public float Thickness;
		public Color Color;
		public bool Dashed;
	}

	/// <summary>Queued 2D ring or filled disc primitive for <see cref="VectorMapCanvas"/>.</summary>
	private struct CircleRecord {
		public Vector2 Centre;
		public float Radius;
		public float Thickness;
		public Color Color;
		public bool Filled;
	}

	private readonly List<EdgeRecord> _edges = new();
	private readonly List<CircleRecord> _circles = new();

	/// <summary>Removes all queued vector primitives and marks the mesh dirty.</summary>
	public void ClearPrimitives() {
		if (_edges.Count == 0 && _circles.Count == 0) return;
		_edges.Clear();
		_circles.Clear();
		SetVerticesDirty();
	}

	/// <summary>Queues a solid or dashed line segment in local coordinates.</summary>
	public void AddLine(Vector2 a, Vector2 b, float thickness, Color color, bool dashed = false) {
		_edges.Add(new EdgeRecord {
			A = a,
			B = b,
			Thickness = Mathf.Max(0.5f, thickness),
			Color = color,
			Dashed = dashed
		});
	}

	/// <summary>Queues a filled circular disc in local coordinates.</summary>
	public void AddDisc(Vector2 centre, float radius, Color color) {
		if (radius <= 0.1f) return;
		_circles.Add(new CircleRecord {
			Centre = centre,
			Radius = radius,
			Thickness = 0f,
			Color = color,
			Filled = true
		});
	}

	/// <summary>Queues a circular ring outline in local coordinates.</summary>
	public void AddRing(Vector2 centre, float radius, float thickness, Color color) {
		if (radius <= 0.1f) return;
		_circles.Add(new CircleRecord {
			Centre = centre,
			Radius = radius,
			Thickness = Mathf.Max(0.5f, thickness),
			Color = color,
			Filled = false
		});
	}

	/// <summary>Commits queued primitives so Unity rebuilds the graphic mesh on the next render pass.</summary>
	public void Commit() {
		SetVerticesDirty();
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();

		for (int i = 0; i < _edges.Count; i++) {
			EdgeRecord e = _edges[i];
			if (!e.Dashed) {
				VectorMeshHelpers.AddLine(vh, e.A, e.B, e.Thickness, e.Color);
			} else {
				VectorMeshHelpers.AddDashedLine(vh, e.A, e.B, e.Thickness, e.Color, dashLen: 7f, gapLen: 5f);
			}
		}

		for (int i = 0; i < _circles.Count; i++) {
			CircleRecord c = _circles[i];
			if (c.Filled) {
				VectorMeshHelpers.AddDisc(vh, c.Centre, c.Radius, c.Color, segments: 18);
			} else {
				VectorMeshHelpers.AddRing(vh, c.Centre, c.Radius, c.Thickness, c.Color, segments: 24);
			}
		}
	}
}
