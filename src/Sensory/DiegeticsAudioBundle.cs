// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Stationeers.PrefabKit;
using UnityEngine;

namespace DelightfulDiegetics.Sensory;

/// <summary>
/// Loads and caches sensory <see cref="AudioClip"/> assets from the embedded
/// <c>DelightfulDiegetics.Assets.delightfuldiegetics.assets</c> Unity AssetBundle,
/// returning <c>null</c> gracefully when the bundle is absent so callers can fall back
/// to procedural or vanilla audio.
/// </summary>
internal static class DiegeticsAudioBundle {
	private const string BundleFileName = "delightfuldiegetics.assets";
	private const string EmbeddedResourceName = "DelightfulDiegetics.Assets." + BundleFileName;

	private static AssetBundle _bundle;
	private static bool _attemptedLoad;
	private static readonly Dictionary<string, AudioClip> ClipCache = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Looks up an <see cref="AudioClip"/> by its canonical asset name (without file extension).
	/// Returns <c>null</c> on headless servers or when the clip/bundle is unavailable.
	/// </summary>
	public static AudioClip GetClip(string clipName) {
		if (GameManager.IsBatchMode || string.IsNullOrEmpty(clipName)) return null;

		if (ClipCache.TryGetValue(clipName, out AudioClip cached)) {
			return cached;
		}

		AssetBundle bundle = EnsureLoaded();
		if (bundle == null) {
			return null;
		}

		AudioClip clip = EmbeddedBundleLoader.FindAssetByNames<AudioClip>(bundle, clipName);
		ClipCache[clipName] = clip;
		return clip;
	}

	/// <summary>
	/// Loads the embedded audio AssetBundle once.
	/// </summary>
	private static AssetBundle EnsureLoaded() {
		if (_attemptedLoad) return _bundle;
		_attemptedLoad = true;
		if (GameManager.IsBatchMode) return null;

		try {
			_bundle = EmbeddedBundleLoader.LoadEmbedded(Assembly.GetExecutingAssembly(), BundleFileName, EmbeddedResourceName);
			if (_bundle != null) {
				DelightfulDiegeticsPlugin.Log?.LogInfo("[Sensory] Loaded embedded audio AssetBundle.");
			}
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"[Sensory] Could not load audio AssetBundle (falling back to procedural/vanilla): {ex.Message}");
			_bundle = null;
		}

		return _bundle;
	}

	/// <summary>
	/// Clears cached clip references and unloads the AssetBundle on plugin shutdown.
	/// </summary>
	public static void Unload() {
		ClipCache.Clear();
		if (_bundle != null) {
			_bundle.Unload(unloadAllLoadedObjects: true);
			_bundle = null;
		}
		_attemptedLoad = false;
	}
}
