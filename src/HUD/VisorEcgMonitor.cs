// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Renders a live-sweeping phosphor oscilloscope ECG heart-rate trace (or digital clock pulse
/// for robotic species) into a lightweight <see cref="Texture2D"/> for the Helmet Visor HUD.
/// </summary>
internal sealed class VisorEcgMonitor {
	public const int Width = 128;
	public const int Height = 26;
	private const float SweepPixelsPerSecond = 58f;
	private const int EraseGapColumns = 10;
	private const float BaselineY = 9.5f;
	private const float AmplitudeY = 12.5f;

	private readonly Color32[] _pixels = new Color32[Width * Height];
	private float _sweepX;
	private int _lastCol = -1;
	private float _lastSampleY = BaselineY;
	private float _beatPhase;

	/// <summary>Backing texture assigned to the visor ECG <see cref="UnityEngine.UI.RawImage"/>.</summary>
	public Texture2D Texture { get; private set; }

	/// <summary>
	/// Allocates the oscilloscope <see cref="Texture2D"/> and clears it to transparent.
	/// </summary>
	public VisorEcgMonitor() {
		Texture = new Texture2D(Width, Height, TextureFormat.RGBA32, mipChain: false) {
			name = "DD_VisorEcgTexture",
			wrapMode = TextureWrapMode.Clamp,
			filterMode = FilterMode.Bilinear
		};
		Clear();
	}

	/// <summary>
	/// Waveform profile rendered by <see cref="VisorEcgMonitor"/>.
	/// </summary>
	public enum WaveformMode : byte {
		Human,
		Zrilian,
		Robot
	}

	/// <summary>
	/// Advances the ECG sweep by <paramref name="dt"/> seconds using the current rate
	/// (<paramref name="bpm"/>), <paramref name="flatline"/>, species <paramref name="mode"/>,
	/// optional <paramref name="amplitudeScale"/> (e.g. Droid brownout sag), and
	/// <paramref name="noiseLevel"/> (e.g. Droid bus jitter on damage/EMP).
	/// </summary>
	public void Tick(
		float dt,
		float bpm,
		bool flatline,
		WaveformMode mode,
		float amplitudeScale = 1f,
		float noiseLevel = 0f
	) {
		if (Texture == null || dt <= 0f) return;

		float clampedDt = Mathf.Min(dt, 0.08f);
		_sweepX = (_sweepX + clampedDt * SweepPixelsPerSecond) % Width;

		int targetCol = Mathf.FloorToInt(_sweepX);
		if (targetCol == _lastCol) return;

		// Subtle phosphor decay across the whole buffer each column step.
		int steps = (targetCol - _lastCol + Width) % Width;
		if (steps <= 0 || steps > 16) {
			steps = 1;
			_lastCol = (targetCol - 1 + Width) % Width;
		}

		float decayPerStep = Mathf.Pow(0.986f, steps);
		for (int i = 0; i < _pixels.Length; i++) {
			byte a = _pixels[i].a;
			if (a > 0) {
				_pixels[i].a = (byte)(a * decayPerStep);
			}
		}

		float beatsPerSecond = Mathf.Max(0.28f, bpm / 60f);
		float stepDt = clampedDt / steps;

		for (int s = 0; s < steps; s++) {
			int col = (_lastCol + 1 + s) % Width;
			_beatPhase = (_beatPhase + stepDt * beatsPerSecond) % 1f;

			float sample = flatline
				? 0f
				: mode switch {
					WaveformMode.Robot => SampleRobotClock(_beatPhase, amplitudeScale, noiseLevel, col),
					WaveformMode.Zrilian => SampleZrilianWave(_beatPhase),
					_ => SampleCardiacWave(_beatPhase)
				};

			float y = Mathf.Clamp(BaselineY + sample * AmplitudeY, 1.5f, Height - 2.5f);

			// Clear a clean leading gap ahead of the write head.
			for (int g = 1; g <= EraseGapColumns; g++) {
				ClearColumn((col + g) % Width);
			}
			ClearColumn(col);

			// Connect previous sample vertically to current sample so steep R-peaks stay solid.
			DrawVerticalSpan(col, _lastSampleY, y);
			_lastSampleY = y;
		}

		// Bright phosphor write-head dot at the leading edge.
		PlotGlow(targetCol, Mathf.RoundToInt(_lastSampleY));

		_lastCol = targetCol;
		Texture.SetPixels32(_pixels);
		Texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	/// <summary>
	/// Resets the oscilloscope buffer to transparent and restarts the sweep at column 0.
	/// </summary>
	public void Clear() {
		System.Array.Clear(_pixels, 0, _pixels.Length);
		_sweepX = 0f;
		_lastCol = -1;
		_lastSampleY = BaselineY;
		_beatPhase = 0f;
		if (Texture != null) {
			Texture.SetPixels32(_pixels);
			Texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
		}
	}

	/// <summary>
	/// Destroys the backing <see cref="Texture2D"/>.
	/// </summary>
	public void Dispose() {
		if (Texture != null) {
			Object.Destroy(Texture);
			Texture = null;
		}
	}

	/// <summary>
	/// Evaluates a normalised P-QRS-T cardiac waveform over beat phase <paramref name="p"/> in [0, 1).
	/// </summary>
	private static float SampleCardiacWave(float p) {
		// Gentle P wave
		float pWave = 0.14f * Gaussian(p, 0.14f, 0.030f);
		// Sharp Q dip
		float qWave = -0.18f * Gaussian(p, 0.255f, 0.011f);
		// Tall crisp R peak
		float rWave = 1.00f * Gaussian(p, 0.285f, 0.013f);
		// Sharp S dip
		float sWave = -0.32f * Gaussian(p, 0.318f, 0.013f);
		// Broad T recovery wave
		float tWave = 0.24f * Gaussian(p, 0.49f, 0.045f);
		return pWave + qWave + rWave + sWave + tWave;
	}

	/// <summary>
	/// Evaluates a reptilian three-chambered dual-peak cardiac waveform for Zrilian telemetry:
	/// distinct sinus-venosus prepulse, tall primary R-spike, secondary ventricular notch, and broad T-wave.
	/// </summary>
	private static float SampleZrilianWave(float p) {
		float svWave = 0.16f * Gaussian(p, 0.12f, 0.025f);
		float qWave = -0.16f * Gaussian(p, 0.225f, 0.011f);
		float r1Wave = 0.96f * Gaussian(p, 0.255f, 0.013f);
		float dip = -0.22f * Gaussian(p, 0.295f, 0.013f);
		float r2Wave = 0.52f * Gaussian(p, 0.335f, 0.015f);
		float sWave = -0.26f * Gaussian(p, 0.375f, 0.014f);
		float tWave = 0.22f * Gaussian(p, 0.56f, 0.052f);
		return svWave + qWave + r1Wave + dip + r2Wave + sWave + tWave;
	}

	/// <summary>
	/// Evaluates a crisp digital square-pulse system clock for robotic chassis telemetry,
	/// with brownout amplitude sag and bus-jitter noise spikes under damage or EMP stun.
	/// </summary>
	private static float SampleRobotClock(float p, float amplitudeScale, float noiseLevel, int col) {
		float baseVal = 0f;
		if (p > 0.22f && p < 0.28f) baseVal = 0.78f;
		else if (p > 0.34f && p < 0.38f) baseVal = -0.35f;

		baseVal *= Mathf.Clamp(amplitudeScale, 0.4f, 1f);

		if (noiseLevel > 0.01f) {
			float n = Mathf.PerlinNoise(Time.unscaledTime * 31f + col * 0.73f, col * 1.37f);
			if (n > 0.76f) {
				baseVal += (n - 0.76f) * 3.0f * noiseLevel;
			} else if (n < 0.20f) {
				baseVal -= (0.20f - n) * 2.5f * noiseLevel;
			}
		}
		return baseVal;
	}

	/// <summary>
	/// Evaluates a normalised Gaussian bell curve at <paramref name="x"/>.
	/// </summary>
	private static float Gaussian(float x, float mean, float sigma) {
		float d = (x - mean) / sigma;
		return Mathf.Exp(-0.5f * d * d);
	}

	/// <summary>
	/// Clears all pixels in column <paramref name="col"/> to transparent.
	/// </summary>
	private void ClearColumn(int col) {
		for (int y = 0; y < Height; y++) {
			_pixels[y * Width + col] = default;
		}
	}

	/// <summary>
	/// Draws an anti-aliased vertical trace segment in column <paramref name="col"/> from <paramref name="y0"/> to <paramref name="y1"/>.
	/// </summary>
	private void DrawVerticalSpan(int col, float y0, float y1) {
		float minY = Mathf.Min(y0, y1);
		float maxY = Mathf.Max(y0, y1);
		int iyMin = Mathf.Max(0, Mathf.FloorToInt(minY) - 1);
		int iyMax = Mathf.Min(Height - 1, Mathf.CeilToInt(maxY) + 1);

		for (int y = iyMin; y <= iyMax; y++) {
			float dist = y < minY ? (minY - y) : (y > maxY ? (y - maxY) : 0f);
			float cov = Mathf.Clamp01(1.15f - dist * 0.85f);
			if (cov <= 0f) continue;

			// Subtle odd-row CRT phosphor scanline modulation strictly inside the trace pixels
			float scan = (y & 1) == 0 ? 1f : 0.78f;
			byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(cov * scan * 235f), 0, 255);
			int idx = y * Width + col;
			if (a > _pixels[idx].a) {
				_pixels[idx] = new Color32(255, 255, 255, a);
			}
		}
	}

	/// <summary>
	/// Plots a 3×3 bright phosphor glow at the leading write-head position (<paramref name="cx"/>, <paramref name="cy"/>).
	/// </summary>
	private void PlotGlow(int cx, int cy) {
		for (int dy = -1; dy <= 1; dy++) {
			int y = cy + dy;
			if (y < 0 || y >= Height) continue;
			for (int dx = -1; dx <= 1; dx++) {
				int x = (cx + dx + Width) % Width;
				float a = (dx == 0 && dy == 0) ? 1f : 0.45f;
				byte ba = (byte)Mathf.RoundToInt(a * 255f);
				int idx = y * Width + x;
				if (ba > _pixels[idx].a) {
					_pixels[idx] = new Color32(255, 255, 255, ba);
				}
			}
		}
	}
}
