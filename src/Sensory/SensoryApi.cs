// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Entities;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Reusable per-frame modifier bag populated by external mods (e.g. a medical overhaul) to contribute
/// cardiac, physiological, or optical symptoms into Delightful Diegetics' unified sensory channels
/// without fighting over <c>CameraColorControl</c>, <c>CameraVignette</c>, or <c>Human.PlayBreathAudio</c>.
/// </summary>
public sealed class SensoryExternalModifiers {
	/// <summary>Additive BPM delta applied to the organic cardiac model (e.g. +35 epinephrine, -20 sedative).</summary>
	public float BpmDelta;

	/// <summary>Minimum floor [0..1] applied to smoothed symptom severities.</summary>
	public float HypoxiaFloor;
	public float HypothermiaFloor;
	public float HyperthermiaFloor;
	public float ToxinsFloor;
	public float TraumaFloor;

	/// <summary>Minimum floor applied directly to optical post-process channels.</summary>
	public float BlurFloor;
	public float ChromaFloor;
	public float DesatFloor;
	public float TunnelFloor;

	/// <summary>Optional suppression flags for medication or anaesthetic overrides.</summary>
	public bool SuppressShiver;
	public bool SuppressHeatGlare;

	/// <summary>
	/// Clears all fields back to neutral defaults before each frame's contributor pass.
	/// </summary>
	public void Reset() {
		BpmDelta = 0f;
		HypoxiaFloor = 0f;
		HypothermiaFloor = 0f;
		HyperthermiaFloor = 0f;
		ToxinsFloor = 0f;
		TraumaFloor = 0f;
		BlurFloor = 0f;
		ChromaFloor = 0f;
		DesatFloor = 0f;
		TunnelFloor = 0f;
		SuppressShiver = false;
		SuppressHeatGlare = false;
	}
}

/// <summary>
/// Implemented by external mods that want to feed custom medical or environmental symptoms into
/// Delightful Diegetics' unified sensory audio and visual channels.
/// </summary>
public interface ISensoryContributor {
	/// <summary>
	/// Contributes per-frame symptom floors or BPM deltas for <paramref name="human"/>.
	/// </summary>
	void Apply(Human human, SensoryExternalModifiers modifiers);
}

/// <summary>
/// Public extensibility seam allowing future companion mods (e.g. a medical mod or standalone sensory library)
/// to either contribute symptoms into Delightful Diegetics' sensory channels or claim exclusive host ownership.
/// </summary>
public static class SensoryApi {
	private static readonly List<ISensoryContributor> Contributors = new();

	/// <summary>
	/// When <c>true</c>, Delightful Diegetics yields camera post-processing, airway arbitration, and sensory audio
	/// to an external sensory host (preventing duplicate audio or competing camera overrides).
	/// </summary>
	public static bool IsYieldedToExternalHost { get; private set; }

	/// <summary>Whether at least one external <see cref="ISensoryContributor"/> is currently registered.</summary>
	internal static bool HasContributors => Contributors.Count > 0;

	/// <summary>
	/// Yields Delightful Diegetics' built-in sensory host and breathing patches to an external mod.
	/// </summary>
	public static void YieldToExternalHost() {
		IsYieldedToExternalHost = true;
	}

	/// <summary>
	/// Reclaims sensory host ownership for Delightful Diegetics.
	/// </summary>
	public static void ReclaimHost() {
		IsYieldedToExternalHost = false;
	}

	/// <summary>
	/// Registers an external <see cref="ISensoryContributor"/> to feed symptoms into the unified sensory pipeline.
	/// </summary>
	public static void RegisterContributor(ISensoryContributor contributor) {
		if (contributor == null || Contributors.Contains(contributor)) return;
		Contributors.Add(contributor);
	}

	/// <summary>
	/// Unregisters a previously registered <see cref="ISensoryContributor"/>.
	/// </summary>
	public static void UnregisterContributor(ISensoryContributor contributor) {
		if (contributor == null) return;
		Contributors.Remove(contributor);
	}

	/// <summary>
	/// Evaluates all registered contributors into <paramref name="target"/> without per-frame allocations.
	/// </summary>
	internal static void EvaluateContributors(Human human, SensoryExternalModifiers target) {
		target.Reset();
		if (human == null || Contributors.Count == 0) return;

		for (int i = 0; i < Contributors.Count; i++) {
			try {
				Contributors[i]?.Apply(human, target);
			} catch (Exception ex) {
				DelightfulDiegeticsPlugin.Log?.LogWarning($"[SensoryApi] Contributor error: {ex.Message}");
			}
		}
	}
}
