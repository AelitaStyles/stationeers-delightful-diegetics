// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Vector cartographic overlay rendered above the planetary fog-of-war mask:
/// draws a coordinate graticule, <c>[0, 0]</c> origin axes, the host console's home reticle,
/// and the user's clicked sector inspection pin.
/// </summary>
internal sealed class MapGraticuleGraphic : MaskableGraphic {
	private static readonly Color MinorGridColor = new(0.55f, 0.58f, 0.64f, 0.14f);
	private static readonly Color AxisGridColor = new(0.68f, 0.72f, 0.78f, 0.28f);

	private bool _hasHome;
	private Vector2 _homeNorm;
	private bool _hasPin;
	private Vector2 _pinNorm;
	private float _invZoom = 1f;

	/// <summary>Updates normalised map coordinates (<c>-1..+1</c>) for the console home and clicked pin.</summary>
	public void SetMarkers(bool hasHome, Vector2 homeNorm, bool hasPin, Vector2 pinNorm, float zoom) {
		float iz = 1f / Mathf.Max(0.5f, zoom);
		if (hasHome == _hasHome
			&& hasPin == _hasPin
			&& (_homeNorm - homeNorm).sqrMagnitude < 0.00001f
			&& (_pinNorm - pinNorm).sqrMagnitude < 0.00001f
			&& Mathf.Abs(iz - _invZoom) < 0.005f) {
			return;
		}
		_hasHome = hasHome;
		_homeNorm = homeNorm;
		_hasPin = hasPin;
		_pinNorm = pinNorm;
		_invZoom = iz;
		SetVerticesDirty();
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();

		Rect rect = rectTransform.rect;
		if (rect.width <= 24f || rect.height <= 24f) {
			return;
		}

		float thin = Mathf.Max(0.8f, 1.0f * _invZoom);
		float med = Mathf.Max(1.1f, 1.5f * _invZoom);
		float halfW = rect.width * 0.5f;
		float halfH = rect.height * 0.5f;
		Vector2 c = rect.center;

		// 4x4 planetary gridlines plus brighter [0, 0] origin axes.
		for (int i = -3; i <= 3; i++) {
			float f = i / 4f;
			bool isAxis = i == 0;
			Color col = isAxis ? AxisGridColor : MinorGridColor;
			float x = c.x + f * halfW;
			float y = c.y + f * halfH;
			VectorMeshHelpers.AddLine(vh, new Vector2(x, rect.yMin), new Vector2(x, rect.yMax), thin, col);
			VectorMeshHelpers.AddLine(vh, new Vector2(rect.xMin, y), new Vector2(rect.xMax, y), thin, col);
		}

		// Console / base home reticle (hollow diamond + centre dot).
		if (_hasHome) {
			Vector2 hp = c + new Vector2(Mathf.Clamp(_homeNorm.x, -1f, 1f) * halfW, Mathf.Clamp(_homeNorm.y, -1f, 1f) * halfH);
			float r = 6.5f * _invZoom;
			Vector2 t = hp + new Vector2(0f, r);
			Vector2 rgt = hp + new Vector2(r, 0f);
			Vector2 b = hp + new Vector2(0f, -r);
			Vector2 lft = hp + new Vector2(-r, 0f);
			VectorMeshHelpers.AddLine(vh, t, rgt, med, ScreenTheme.TextPrimary);
			VectorMeshHelpers.AddLine(vh, rgt, b, med, ScreenTheme.TextPrimary);
			VectorMeshHelpers.AddLine(vh, b, lft, med, ScreenTheme.TextPrimary);
			VectorMeshHelpers.AddLine(vh, lft, t, med, ScreenTheme.TextPrimary);
			VectorMeshHelpers.AddDisc(vh, hp, 2.0f * _invZoom, ScreenTheme.TextPrimary, 8);
		}

		// Clicked sector inspection crosshair.
		if (_hasPin) {
			Vector2 pp = c + new Vector2(Mathf.Clamp(_pinNorm.x, -1f, 1f) * halfW, Mathf.Clamp(_pinNorm.y, -1f, 1f) * halfH);
			float inner = 3.5f * _invZoom;
			float outer = 9.0f * _invZoom;
			Color pinCol = ScreenTheme.VariantWarning;
			VectorMeshHelpers.AddRing(vh, pp, 5.5f * _invZoom, med, pinCol, 16);
			VectorMeshHelpers.AddLine(vh, pp + new Vector2(-outer, 0f), pp + new Vector2(-inner, 0f), med, pinCol);
			VectorMeshHelpers.AddLine(vh, pp + new Vector2(inner, 0f), pp + new Vector2(outer, 0f), med, pinCol);
			VectorMeshHelpers.AddLine(vh, pp + new Vector2(0f, -outer), pp + new Vector2(0f, -inner), med, pinCol);
			VectorMeshHelpers.AddLine(vh, pp + new Vector2(0f, inner), pp + new Vector2(0f, outer), med, pinCol);
		}
	}
}
