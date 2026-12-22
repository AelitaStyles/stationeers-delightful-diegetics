// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using DelightfulDiegetics.Fabricators;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Api;

/// <summary>
/// Public soft-dependency API allowing companion mods (such as Cozy Living) to trigger
/// custom diegetic screen effects on Delightful Diegetics fabricator monitors.
/// </summary>
public static class DiegeticFabricatorApi {
	/// <summary>
	/// Plays a glitchy phosphor-terminal firmware-upload overlay on <paramref name="fabricator"/>'s
	/// built-in diegetic monitor and invokes <paramref name="onCompleted"/> when finished.
	/// Returns <c>false</c> when diegetic fabricator screens are disabled or no monitor is mounted.
	/// </summary>
	public static bool TryStartFirmwareUpload(
		SimpleFabricatorBase fabricator,
		float durationSeconds,
		string title = "FIRMWARE OVERRIDE",
		Action onCompleted = null
	) => TryStartFirmwareUpload(fabricator, durationSeconds, title, verified: false, onCompleted);

	/// <summary>
	/// Plays a firmware-upload overlay on <paramref name="fabricator"/>'s built-in diegetic monitor
	/// and invokes <paramref name="onCompleted"/> when finished. Pass <paramref name="verified"/>
	/// <c>true</c> for a clean verified-firmware install screen without glitch effects.
	/// </summary>
	public static bool TryStartFirmwareUpload(
		SimpleFabricatorBase fabricator,
		float durationSeconds,
		string title,
		bool verified,
		Action onCompleted = null
	) {
		if (GameManager.IsBatchMode || !FabricatorScreenManager.IsFeatureEnabled || !ThingLifetime.IsAlive(fabricator)) {
			return false;
		}
		FabricatorPrinterSlot slot = FabricatorScreenManager.GetOrCreateSlot(fabricator);
		if (slot?.View == null || !slot.View.IsValid || !slot.View.TryGetContentRoot(out RectTransform content)) {
			return false;
		}
		if (slot.View.Mode == FabricatorScreenMode.Off) {
			slot.View.SetMode(FabricatorScreenMode.Idle);
		}
		FabricatorFirmwareOverlay overlay = content.GetComponentInChildren<FabricatorFirmwareOverlay>(includeInactive: true)
			?? FabricatorFirmwareOverlay.Attach(content);
		overlay.Play(durationSeconds, title, onCompleted, verified);
		return true;
	}
}
