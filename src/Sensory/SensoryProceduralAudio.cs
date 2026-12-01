// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Generates lightweight procedural <see cref="AudioClip"/> assets via <see cref="AudioClip.Create"/>
/// for Geiger radiation clicks, opt-in concussion tinnitus, and fallback heartbeat thumps.
/// </summary>
internal static class SensoryProceduralAudio {
	internal const int SampleRate = 44100;

	/// <summary>
	/// Generates raw PCM samples for a crisp ~2.5 ms band-limited Geiger-Müller click.
	/// </summary>
	internal static float[] GenerateGeigerClickSamples() {
		int len = (int)(SampleRate * 0.0025f);
		float[] data = new float[len];
		System.Random rng = new(4219);
		for (int i = 0; i < len; i++) {
			float u = i / (float)len;
			float env = Mathf.Exp(-6.5f * u);
			float ring = Mathf.Sin(2f * Mathf.PI * 3400f * (i / (float)SampleRate));
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			data[i] = (0.65f * ring + 0.35f * noise) * env * 0.85f;
		}
		return data;
	}

	/// <summary>
	/// Creates a crisp ~2 ms band-limited Geiger-Müller click one-shot clip.
	/// </summary>
	public static AudioClip CreateGeigerClick() {
		float[] data = GenerateGeigerClickSamples();
		AudioClip clip = AudioClip.Create("DD_Proc_GeigerClick", data.Length, 1, SampleRate, stream: false);
		clip.SetData(data, 0);
		return clip;
	}

	/// <summary>
	/// Generates raw PCM samples for a seamless 1.0 s dual-sine ~3.92 kHz tinnitus loop.
	/// </summary>
	internal static float[] GenerateTinnitusLoopSamples() {
		// Exact 1.0 second loop with integer cycle counts so loop wrap is click-free.
		int len = SampleRate;
		float[] data = new float[len];
		for (int i = 0; i < len; i++) {
			float t = i / (float)SampleRate;
			float s = 0.75f * Mathf.Sin(2f * Mathf.PI * 3920f * t)
				+ 0.25f * Mathf.Sin(2f * Mathf.PI * 3932f * t);
			data[i] = s * 0.20f;
		}
		return data;
	}

	/// <summary>
	/// Creates a seamless looping dual-sine ~3.92 kHz tinnitus clip for opt-in concussion audio.
	/// </summary>
	public static AudioClip CreateTinnitusLoop() {
		float[] data = GenerateTinnitusLoopSamples();
		AudioClip clip = AudioClip.Create("DD_Proc_TinnitusLoop", data.Length, 1, SampleRate, stream: false);
		clip.SetData(data, 0);
		return clip;
	}

	/// <summary>
	/// Generates raw PCM samples for the fallback S1 ("lub") heartbeat thump.
	/// </summary>
	internal static float[] GenerateFallbackHeartbeatS1Samples() => GenerateHeartbeatThumpSamples(62f, 34f, 0.14f, 0.85f);

	/// <summary>
	/// Generates raw PCM samples for the fallback S2 ("dub") heartbeat thump.
	/// </summary>
	internal static float[] GenerateFallbackHeartbeatS2Samples() => GenerateHeartbeatThumpSamples(54f, 30f, 0.11f, 0.62f);

	/// <summary>
	/// Creates a damped low-frequency fallback S1 ("lub") heartbeat thump when the AssetBundle is absent.
	/// </summary>
	public static AudioClip CreateFallbackHeartbeatS1() => CreateHeartbeatThump("DD_Proc_HeartbeatS1", 62f, 34f, 0.14f, 0.85f);

	/// <summary>
	/// Creates a damped low-frequency fallback S2 ("dub") heartbeat thump when the AssetBundle is absent.
	/// </summary>
	public static AudioClip CreateFallbackHeartbeatS2() => CreateHeartbeatThump("DD_Proc_HeartbeatS2", 54f, 30f, 0.11f, 0.62f);

	/// <summary>
	/// Synthesises raw PCM samples for a single low-pass filtered damped thump.
	/// </summary>
	internal static float[] GenerateHeartbeatThumpSamples(float f0, float f1, float durSeconds, float amp) {
		int len = (int)(SampleRate * durSeconds);
		float[] data = new float[len];
		float phase = 0f;
		float rc = 1f / (2f * Mathf.PI * 180f);
		float dt = 1f / SampleRate;
		float alpha = dt / (rc + dt);
		float y = 0f;

		for (int i = 0; i < len; i++) {
			float u = i / (float)len;
			float env = Mathf.Sin(Mathf.Min(1f, u * 5f) * Mathf.PI * 0.5f) * Mathf.Exp(-5.2f * u);
			float freq = Mathf.Lerp(f0, f1, u);
			phase += 2f * Mathf.PI * freq / SampleRate;
			float x = (Mathf.Sin(phase) + 0.32f * Mathf.Sin(2f * phase)) * env * amp;
			y += alpha * (x - y);
			data[i] = Mathf.Clamp(y * 1.4f, -1f, 1f);
		}
		return data;
	}

	/// <summary>
	/// Synthesises a single low-pass filtered damped thump <see cref="AudioClip"/>.
	/// </summary>
	private static AudioClip CreateHeartbeatThump(string name, float f0, float f1, float durSeconds, float amp) {
		float[] data = GenerateHeartbeatThumpSamples(f0, f1, durSeconds, amp);
		AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, stream: false);
		clip.SetData(data, 0);
		return clip;
	}
}
