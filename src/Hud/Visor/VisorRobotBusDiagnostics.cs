// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Computed Droid system bus frequency, brownout amplitude sag, and damage/EMP noise sample.
/// </summary>
internal readonly struct RobotBusSample {
	public readonly float TargetBpm;
	public readonly float WaveAmplitude;
	public readonly float BusNoise;
	public readonly bool Warn;
	public readonly bool Crit;

	public RobotBusSample(float targetBpm, float waveAmplitude, float busNoise, bool warn, bool crit) {
		TargetBpm = targetBpm;
		WaveAmplitude = waveAmplitude;
		BusNoise = busNoise;
		Warn = warn;
		Crit = crit;
	}
}

/// <summary>
/// Computes Droid system bus telemetry and collects active Droid diagnostic status badges
/// for <see cref="VisorBiometricsUpdater"/>.
/// </summary>
internal static class VisorRobotBusDiagnostics {
	/// <summary>
	/// Computes the Droid system bus frequency, brownout amplitude sag, and damage/EMP noise level.
	/// </summary>
	public static RobotBusSample ComputeBusTelemetry(
		Human human,
		float damage,
		Vector3 smoothedVelocity,
		float solarEmIntensity
	) {
		bool warn = false;
		bool crit = false;
		float busNoise = 0f;

		float actuatorLoad = Mathf.Clamp01(smoothedVelocity.magnitude / 6.5f) * 34f;
		float thermalLoad = EvaluateThermalLoad(human, ref warn, ref crit);
		float targetBpm = EvaluatePowerBus(human, actuatorLoad, thermalLoad, out float waveAmplitude, ref busNoise, ref warn, ref crit);
		AccumulateBusNoise(human, damage, solarEmIntensity, ref busNoise, ref warn, ref crit);

		return new RobotBusSample(targetBpm, waveAmplitude, busNoise, warn, crit);
	}

	/// <summary>
	/// Appends active Droid hardware, thermal, and EMP fault badges to <paramref name="cycles"/>.
	/// </summary>
	public static void CollectStatuses(
		Human human,
		float damage,
		List<(string Label, string SubLabel, Color Color, bool IsCritical)> cycles
	) {
		AddPowerStatus(human, cycles);
		AddCellAndChassisStatuses(human, damage, cycles);
		AddEnvironmentStatuses(human, cycles);
	}

	private static float EvaluateThermalLoad(Human human, ref bool warn, ref bool crit) {
		StatusUpdates su = StatusUpdates.Instance;
		float tempC = ResolveAmbientTempC(human);

		float coldLoad = EvaluateColdLoad(su, tempC, ref warn);
		if (coldLoad > 0f) return coldLoad;
		return EvaluateHeatLoad(su, tempC, ref warn, ref crit);
	}

	private static float ResolveAmbientTempC(Human human) {
		Atmosphere worldAtmos = human.WorldAtmosphere;
		if (worldAtmos == null || worldAtmos.PressureGassesAndLiquids.ToFloat() <= 0.5f) return 20f;
		return worldAtmos.Temperature.ToFloat() - 273.15f;
	}

	private static float EvaluateColdLoad(StatusUpdates su, float tempC, ref bool warn) {
		if (PlayerStateHelper.IsStatusActive(su?.TemperatureLowCritical) || tempC < -30f) {
			warn = true;
			return 32f;
		}
		if (PlayerStateHelper.IsStatusActive(su?.TemperatureLowWarning) || tempC < 0f) return 18f;
		return 0f;
	}

	private static float EvaluateHeatLoad(StatusUpdates su, float tempC, ref bool warn, ref bool crit) {
		if (PlayerStateHelper.IsStatusActive(su?.TemperatureHighCritical) || tempC > 80f) {
			crit = true;
			return 36f;
		}
		if (PlayerStateHelper.IsStatusActive(su?.TemperatureHighWarning) || tempC > 55f) {
			warn = true;
			return 20f;
		}
		return 0f;
	}

	private static float EvaluatePowerBus(
		Human human,
		float actuatorLoad,
		float thermalLoad,
		out float waveAmplitude,
		ref float busNoise,
		ref bool warn,
		ref bool crit
	) {
		waveAmplitude = 1f;
		if (PlayerStateHelper.IsDroidOnReserveCapacitor(human)) {
			waveAmplitude = 0.34f;
			busNoise = Mathf.Max(busNoise, 0.55f);
			crit = true;
			return 24f;
		}

		float robotBat = PlayerStateHelper.GetPrimaryPowerRatio(human);
		if (robotBat < 0.20f) {
			float brownout = 1f - (robotBat / 0.20f);
			waveAmplitude = Mathf.Lerp(0.95f, 0.52f, brownout);
			if (robotBat < 0.10f) crit = true;
			else warn = true;
			return Mathf.Lerp(58f, 34f, brownout);
		}

		return Mathf.Clamp(64f + actuatorLoad + thermalLoad, 60f, 132f);
	}

	private static void AccumulateBusNoise(
		Human human,
		float damage,
		float solarEmIntensity,
		ref float busNoise,
		ref bool warn,
		ref bool crit
	) {
		ApplyNoiseSource(damage, 0.05f, 0.50f, 0.22f, 0.90f, ref busNoise, ref warn, ref crit);
		ApplyNoiseSource(PlayerStateHelper.GetDroidBatteryDamageRatio(human), 0.08f, 0.55f, 0.20f, 0.75f, ref busNoise, ref warn, ref crit);

		float submersion = PlayerStateHelper.GetDroidLiquidSubmersion(human);
		if (submersion > 0.08f) {
			busNoise = Mathf.Max(busNoise, Mathf.Lerp(0.25f, 0.70f, submersion));
			warn = true;
		}

		float stun = human.DamageState != null ? human.DamageState.Stun : 0f;
		if (stun > 0.5f) {
			busNoise = Mathf.Max(busNoise, Mathf.Lerp(0.35f, 0.95f, Mathf.Clamp01(stun / 50f)));
			warn = true;
		}
		if (solarEmIntensity > 0.01f) {
			busNoise = Mathf.Max(busNoise, 0.30f * solarEmIntensity);
		}
	}

	private static void ApplyNoiseSource(
		float ratio,
		float minThreshold,
		float critThreshold,
		float minNoise,
		float maxNoise,
		ref float busNoise,
		ref bool warn,
		ref bool crit
	) {
		if (ratio <= minThreshold) return;
		busNoise = Mathf.Max(busNoise, Mathf.Lerp(minNoise, maxNoise, ratio));
		if (ratio > critThreshold) crit = true;
		else warn = true;
	}

	private static void AddPowerStatus(Human human, List<(string Label, string SubLabel, Color Color, bool IsCritical)> cycles) {
		if (PlayerStateHelper.IsDroidOnReserveCapacitor(human)) {
			AddEntry(cycles, "CAP", "0%", isCritical: true);
			return;
		}
		float robotBat = PlayerStateHelper.GetPrimaryPowerRatio(human);
		if (PlayerStateHelper.IsUsingHandheldAuxBattery(human)) {
			AddEntry(cycles, "AUX", $"{Mathf.RoundToInt(robotBat * 100f)}%", robotBat < 0.12f);
		} else if (robotBat < 0.20f) {
			AddEntry(cycles, "PWR", $"{Mathf.RoundToInt(robotBat * 100f)}%", robotBat < 0.10f);
		}
	}

	private static void AddCellAndChassisStatuses(
		Human human,
		float damage,
		List<(string Label, string SubLabel, Color Color, bool IsCritical)> cycles
	) {
		float cellDmg = PlayerStateHelper.GetDroidBatteryDamageRatio(human);
		if (cellDmg > 0.08f) {
			int cellHp = Mathf.RoundToInt((1f - cellDmg) * 100f);
			AddEntry(cycles, "CELL", $"{cellHp}%", cellDmg > 0.55f);
		}
		if (damage > 0.05f) {
			AddEntry(cycles, "DMG", $"{Mathf.RoundToInt(damage * 100f)}%", damage > 0.50f);
		}
	}

	private static void AddEnvironmentStatuses(Human human, List<(string Label, string SubLabel, Color Color, bool IsCritical)> cycles) {
		if (PlayerStateHelper.GetDroidLiquidSubmersion(human) > 0.10f) {
			AddEntry(cycles, "SHORT", "LIQ", isCritical: false);
		}
		if (human.DamageState != null && human.DamageState.Stun > 0.5f) {
			AddEntry(cycles, "EMP", $"{(int)human.DamageState.Stun}%", human.DamageState.Stun > 40f);
		}
		Atmosphere worldAtmos = human.WorldAtmosphere;
		if (worldAtmos == null || worldAtmos.PressureGassesAndLiquids.ToFloat() <= 0.5f) return;

		float tempC = worldAtmos.Temperature.ToFloat() - 273.15f;
		if (tempC < -30f || tempC > 75f) {
			AddEntry(cycles, "THRM", $"{tempC:0}°", tempC < -60f || tempC > 95f);
		}
	}

	private static void AddEntry(
		List<(string Label, string SubLabel, Color Color, bool IsCritical)> cycles,
		string label,
		string subLabel,
		bool isCritical
	) {
		Color col = isCritical ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange;
		cycles.Add((label, subLabel, col, isCritical));
	}
}
