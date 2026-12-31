// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Real-time 2D RF carrier oscilloscope for the Comms contact detail screen.
/// Visualises received signal strength against the interrogation lock threshold with
/// live phase motion, noise floor when below lock, and a clean carrier when locked.
/// </summary>
internal sealed class CommsSignalScopeGraphic : MaskableGraphic {
	private static readonly Color GridColor = new(0.52f, 0.56f, 0.62f, 0.18f);
	private static readonly Color ThresholdColor = new(0.84f, 0.86f, 0.90f, 0.42f);

	private const int SampleCount = 48;
	private const float TargetFps = 20f;

	private float _signalRatio;
	private bool _isInterrogating;
	private bool _isContacted;
	private bool _isPowered = true;
	private float _phase;
	private float _nextRedrawTime;

	/// <summary>Updates signal parameters driving the oscilloscope trace.</summary>
	public void SetSignalState(float wattageRatio, bool isInterrogating, bool isContacted, bool isPowered) {
		_signalRatio = Mathf.Max(0f, wattageRatio);
		_isInterrogating = isInterrogating;
		_isContacted = isContacted;
		_isPowered = isPowered;
	}

	private void Update() {
		if (!isActiveAndEnabled) return;
		float now = Time.unscaledTime;
		if (now < _nextRedrawTime) return;
		_nextRedrawTime = now + (1f / TargetFps);

		float speed = GetPhaseSpeed();
		_phase += speed / TargetFps;
		if (_phase > Mathf.PI * 200f) {
			_phase -= Mathf.PI * 200f;
		}
		SetVerticesDirty();
	}

	private float GetPhaseSpeed() {
		if (_isInterrogating) {
			return 10f;
		}
		if (_isContacted) {
			return 4.5f;
		}
		return _signalRatio >= 1f ? 6.5f : 3.2f;
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();

		Rect rect = rectTransform.rect;
		if (rect.width <= 24f || rect.height <= 16f) {
			return;
		}

		const float padX = 6f;
		const float padY = 5f;
		float left = rect.xMin + padX;
		float right = rect.xMax - padX;
		float midY = rect.center.y;
		float halfH = (rect.height * 0.5f) - padY;
		float threshY = halfH * 0.55f;

		DrawGraticule(vh, rect, left, right, midY, padY, threshY);

		if (!_isPowered) {
			VectorMeshHelpers.AddLine(vh, new Vector2(left, midY), new Vector2(right, midY), 1.8f, ScreenTheme.VariantDanger);
			return;
		}

		DrawCarrierTrace(vh, left, right - left, midY, halfH, threshY);
	}

	private static void DrawGraticule(
		VertexHelper vh,
		Rect rect,
		float left,
		float right,
		float midY,
		float padY,
		float threshY
	) {
		float width = right - left;
		// Subtle graticule: centreline + 4 vertical divisions.
		VectorMeshHelpers.AddLine(vh, new Vector2(left, midY), new Vector2(right, midY), 1f, GridColor);
		for (int i = 1; i < 4; i++) {
			float gx = left + width * (i / 4f);
			VectorMeshHelpers.AddLine(vh, new Vector2(gx, rect.yMin + padY), new Vector2(gx, rect.yMax - padY), 1f, GridColor);
		}

		// Dashed lock threshold envelope lines at +/- 55% amplitude.
		DrawDashedHorizontal(vh, left, right, midY + threshY, 1f, ThresholdColor);
		DrawDashedHorizontal(vh, left, right, midY - threshY, 1f, ThresholdColor);
	}

	private void DrawCarrierTrace(
		VertexHelper vh,
		float left,
		float width,
		float midY,
		float halfH,
		float threshY
	) {
		bool locked = _isContacted || _signalRatio >= 1f;
		Color traceColor = GetTraceColor(locked);

		// Amplitude scales smoothly: 0.55f aligns with the dashed threshold at ratio == 1.0.
		float baseAmp = _isContacted
			? halfH * 0.72f
			: Mathf.Clamp(_signalRatio, 0.08f, 1.45f) * threshY;
		float noiseAmp = locked ? 0f : Mathf.Lerp(halfH * 0.22f, halfH * 0.06f, Mathf.Clamp01(_signalRatio));
		float carrierFreq = GetCarrierFrequency();
		float lineThickness = locked ? 1.8f : 1.4f;

		Vector2 prev = Vector2.zero;
		for (int i = 0; i <= SampleCount; i++) {
			float t = i / (float)SampleCount;
			Vector2 pt = EvaluateTracePoint(left, width, midY, halfH, t, carrierFreq, baseAmp, noiseAmp);
			if (i > 0) {
				VectorMeshHelpers.AddLine(vh, prev, pt, lineThickness, traceColor);
			}
			prev = pt;
		}
	}

	private Vector2 EvaluateTracePoint(
		float left,
		float width,
		float midY,
		float halfH,
		float t,
		float carrierFreq,
		float baseAmp,
		float noiseAmp
	) {
		float x = left + t * width;
		// Taper envelope gently near edges so the scope trace sits cleanly inside the frame.
		float envWindow = Mathf.Lerp(0.35f, 1f, Mathf.Sin(t * Mathf.PI));
		float carrier = Mathf.Sin((t * carrierFreq * Mathf.PI * 2f) - _phase);
		if (_isInterrogating) {
			// Pulse-modulated transmit burst during active interrogation.
			float pulse = 0.72f + 0.28f * Mathf.Sin((t * 2f * Mathf.PI) - _phase * 0.5f);
			carrier *= pulse;
		}

		float noise = noiseAmp > 0f
			? (Mathf.Sin(t * 37f + _phase * 3.1f) * 0.55f + Mathf.Sin(t * 71f - _phase * 5.3f) * 0.45f) * noiseAmp
			: 0f;

		float y = midY + Mathf.Clamp((carrier * baseAmp + noise) * envWindow, -halfH, halfH);
		return new Vector2(x, y);
	}

	private Color GetTraceColor(bool locked) {
		if (_isContacted) {
			return ScreenTheme.VariantSuccess;
		}
		if (_isInterrogating) {
			return ScreenTheme.VariantWarning;
		}
		return locked ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	private float GetCarrierFrequency() {
		if (_isInterrogating) {
			return 4.5f;
		}
		return _isContacted ? 3.0f : 3.5f;
	}

	/// <summary>Draws a subtle dashed horizontal guide line across the oscilloscope well.</summary>
	private static void DrawDashedHorizontal(VertexHelper vh, float left, float right, float y, float thickness, Color color) {
		const float dash = 6f;
		const float gap = 5f;
		float x = left;
		while (x < right) {
			float end = Mathf.Min(x + dash, right);
			VectorMeshHelpers.AddLine(vh, new Vector2(x, y), new Vector2(end, y), thickness, color);
			x += dash + gap;
		}
	}
}
