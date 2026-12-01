// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;

namespace UnityEngine;

/// <summary>
/// Minimal standalone test stub for <c>UnityEngine.Mathf</c> so pure-math mod code compiles
/// and executes under <c>dotnet test</c> with zero Unity or Stationeers assemblies.
/// </summary>
internal static class Mathf {
	public const float PI = MathF.PI;

	public static float Abs(float f) => MathF.Abs(f);
	public static float Sin(float f) => MathF.Sin(f);
	public static float Exp(float power) => MathF.Exp(power);
	public static float Min(float a, float b) => a < b ? a : b;
	public static float Max(float a, float b) => a > b ? a : b;

	public static float Clamp(float value, float min, float max) {
		if (value < min) return min;
		if (value > max) return max;
		return value;
	}

	public static float Clamp01(float value) {
		if (value < 0f) return 0f;
		if (value > 1f) return 1f;
		return value;
	}

	public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);

	public static float InverseLerp(float a, float b, float value) {
		if (a != b) {
			return Clamp01((value - a) / (b - a));
		}
		return 0f;
	}

	public static float MoveTowards(float current, float target, float maxDelta) {
		if (MathF.Abs(target - current) <= maxDelta) {
			return target;
		}
		return current + MathF.Sign(target - current) * maxDelta;
	}
}

/// <summary>
/// Minimal standalone test stub for <c>UnityEngine.AudioClip</c> that captures metadata and PCM samples.
/// </summary>
internal sealed class AudioClip {
	public string Name { get; }
	public int LengthSamples { get; }
	public int Channels { get; }
	public int Frequency { get; }
	public bool Stream { get; }
	public float[] Samples { get; private set; } = Array.Empty<float>();

	private AudioClip(string name, int lengthSamples, int channels, int frequency, bool stream) {
		Name = name;
		LengthSamples = lengthSamples;
		Channels = channels;
		Frequency = frequency;
		Stream = stream;
	}

	public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream) =>
		new(name, lengthSamples, channels, frequency, stream);

	public bool SetData(float[] data, int offsetSamples) {
		if (data == null || offsetSamples < 0) return false;
		Samples = (float[])data.Clone();
		return true;
	}
}
