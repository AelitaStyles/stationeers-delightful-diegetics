// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using DelightfulDiegetics.Sensory;
using UnityEngine;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class SensoryProceduralAudioTests {
	private static void AssertValidPcmBuffer(float[] samples, int expectedMinLength) {
		Assert.NotNull(samples);
		Assert.True(samples.Length >= expectedMinLength, $"Expected at least {expectedMinLength} samples, got {samples.Length}.");

		float peakAbs = 0f;
		for (int i = 0; i < samples.Length; i++) {
			float s = samples[i];
			Assert.False(float.IsNaN(s), $"Sample {i} was NaN.");
			Assert.False(float.IsInfinity(s), $"Sample {i} was Infinity.");
			Assert.InRange(s, -1f, 1f);
			float a = MathF.Abs(s);
			if (a > peakAbs) peakAbs = a;
		}

		Assert.True(peakAbs > 0.01f, "Expected non-silent PCM waveform.");
	}

	[Fact]
	public void CreateGeigerClick_ProducesBoundedDeterministicFiniteSamples() {
		AudioClip clipA = SensoryProceduralAudio.CreateGeigerClick();
		AudioClip clipB = SensoryProceduralAudio.CreateGeigerClick();

		Assert.Equal("DD_Proc_GeigerClick", clipA.Name);
		Assert.Equal(1, clipA.Channels);
		Assert.Equal(SensoryProceduralAudio.SampleRate, clipA.Frequency);
		Assert.Equal((int)(SensoryProceduralAudio.SampleRate * 0.0025f), clipA.Samples.Length);
		AssertValidPcmBuffer(clipA.Samples, expectedMinLength: 100);

		// Fixed RNG seed (4219) ensures deterministic waveform across runs
		Assert.Equal(clipA.Samples, clipB.Samples);

		// Exponentially damped: tail amplitude must be far quieter than initial attack
		Assert.True(MathF.Abs(clipA.Samples[^1]) < 0.05f);
	}

	[Fact]
	public void CreateTinnitusLoop_ProducesExactOneSecondClickFreeLoop() {
		AudioClip clip = SensoryProceduralAudio.CreateTinnitusLoop();

		Assert.Equal("DD_Proc_TinnitusLoop", clip.Name);
		Assert.Equal(SensoryProceduralAudio.SampleRate, clip.Samples.Length);
		AssertValidPcmBuffer(clip.Samples, expectedMinLength: SensoryProceduralAudio.SampleRate);

		// Peak amplitude is bounded by 0.20 (dual-sine scaled by 0.20)
		for (int i = 0; i < clip.Samples.Length; i++) {
			Assert.InRange(clip.Samples[i], -0.201f, 0.201f);
		}

		// Seamless wrap: sample 0 is exactly 0 and sample N-1 approaches 0 smoothly without step discontinuity
		Assert.Equal(0f, clip.Samples[0], precision: 5);
		Assert.True(MathF.Abs(clip.Samples[^1] - clip.Samples[0]) < 0.15f);
	}

	[Fact]
	public void CreateFallbackHeartbeats_ProduceBoundedDampedThumps_WithS1StrongerThanS2() {
		AudioClip s1 = SensoryProceduralAudio.CreateFallbackHeartbeatS1();
		AudioClip s2 = SensoryProceduralAudio.CreateFallbackHeartbeatS2();

		Assert.Equal("DD_Proc_HeartbeatS1", s1.Name);
		Assert.Equal("DD_Proc_HeartbeatS2", s2.Name);
		AssertValidPcmBuffer(s1.Samples, expectedMinLength: 5000);
		AssertValidPcmBuffer(s2.Samples, expectedMinLength: 4000);
		Assert.True(s1.Samples.Length > s2.Samples.Length);

		float peakS1 = 0f;
		foreach (float s in s1.Samples) peakS1 = MathF.Max(peakS1, MathF.Abs(s));
		float peakS2 = 0f;
		foreach (float s in s2.Samples) peakS2 = MathF.Max(peakS2, MathF.Abs(s));

		Assert.True(peakS1 > peakS2, $"Expected S1 peak ({peakS1}) to exceed S2 peak ({peakS2}).");
	}
}
