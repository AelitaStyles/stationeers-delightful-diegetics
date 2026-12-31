// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using CharacterCustomisation;
using DelightfulDiegetics.Compat;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Frozen vital gauge reading captured for HOLD-safe rendering.</summary>
internal readonly struct MedicalVitalSnapshot {
	public readonly Sprite Icon;
	public readonly string Caption;
	public readonly float Ratio;
	public readonly string ValueText;
	public readonly Color AccentColor;

	public MedicalVitalSnapshot(Sprite icon, string caption, float ratio, string valueText, Color accentColor) {
		Icon = icon;
		Caption = caption;
		Ratio = ratio;
		ValueText = valueText;
		AccentColor = accentColor;
	}
}

/// <summary>Frozen snapshot of Medical Cartridge telemetry and live ECG waveform parameters.</summary>
internal sealed class MedicalTelemetrySnapshot {
	public static readonly Color NominalBarColor = UiTheme.Rgb(186, 190, 196);

	public readonly List<MedicalVitalSnapshot> Vitals = new(5);
	public readonly List<MedicalInjuryEntry> Injuries = new(8);

	public float LiveBpm = 68f;
	public bool LiveFlatline;
	public EcgWaveformGraphic.WaveformMode LiveWaveMode = EcgWaveformGraphic.WaveformMode.Human;
	public Color LiveEcgColor = ScreenTheme.VariantSuccess;

	public string TargetLabel = "SELF";
	public string StateText = string.Empty;
	public Color StateColor = ScreenTheme.TextPrimary;
	public bool HasTarget;

	public string LeadText = "ECG II";
	public string HrCaption = "HR";
	public string HrUnit = "BPM";
	public string HrValue = "-";
	public Color HrColor = ScreenTheme.TextPrimary;

	public string HealthCaption = "HEALTH";
	public float HealthRatio = 1f;
	public string HealthValue = "-";
	public Color HealthBarColor = NominalBarColor;
	public Color HealthTextColor = ScreenTheme.TextPrimary;

	public bool AnyInjuries;
	public float TotalTraumaRatio;
	public string TraumaValueText = "-";
	public Color TraumaBarColor = NominalBarColor;
	public Color TraumaTextColor = ScreenTheme.TextPrimary;
}

/// <summary>Resolves the entity currently targeted by a Medical Cartridge (aimed entity within 4 m, or Self).</summary>
internal static class MedicalTargetResolver {
	private const float TargetScanRangeMeters = 4.0f;
	private static readonly RaycastHit[] ScanHits = new RaycastHit[8];

	/// <summary>Resolves the scanned entity under the cursor or camera ray within range, defaulting to the holder.</summary>
	public static Entity Resolve(Cartridge cartridge, out bool isSelf) {
		Tablet tablet = cartridge != null ? cartridge.Tablet : null;
		Human holder = tablet != null ? tablet.RootParentHuman : null;
		if (!ThingLifetime.IsAlive(holder)) {
			isSelf = false;
			return null;
		}

		Human localHuman = InventoryManager.ParentHuman;
		if (!ReferenceEquals(holder, localHuman)) {
			isSelf = true;
			return holder;
		}

		Camera cam = CameraController.CurrentCamera != null ? CameraController.CurrentCamera : Camera.main;
		Entity cursorEntity = TryResolveCursorEntity(cam, localHuman);
		Entity aimed = cursorEntity != null ? cursorEntity : TryResolveRaycastEntity(cam, localHuman);
		if (aimed != null) {
			isSelf = false;
			return aimed;
		}

		isSelf = true;
		return localHuman;
	}

	private static Entity TryResolveCursorEntity(Camera cam, Human localHuman) {
		if (CursorManager.CursorThing is not Entity aimed
			|| !ThingLifetime.IsAlive(aimed)
			|| ReferenceEquals(aimed, localHuman)) {
			return null;
		}

		if (cam != null && (aimed.transform.position - cam.transform.position).sqrMagnitude > TargetScanRangeMeters * TargetScanRangeMeters) {
			return null;
		}
		return aimed;
	}

	private static Entity TryResolveRaycastEntity(Camera cam, Human localHuman) {
		if (cam == null) {
			return null;
		}

		int hitCount = Physics.RaycastNonAlloc(
			cam.transform.position,
			cam.transform.forward,
			ScanHits,
			TargetScanRangeMeters,
			Physics.DefaultRaycastLayers,
			QueryTriggerInteraction.Ignore
		);

		Entity nearestEntity = null;
		float nearestDist = float.MaxValue;
		for (int i = 0; i < hitCount; i++) {
			RaycastHit hit = ScanHits[i];
			if (hit.collider == null || hit.distance >= nearestDist) {
				continue;
			}
			Entity hitEntity = hit.collider.GetComponentInParent<Entity>();
			if (ReferenceEquals(hitEntity, localHuman)) {
				continue;
			}
			nearestDist = hit.distance;
			nearestEntity = ThingLifetime.IsAlive(hitEntity) ? hitEntity : null;
		}
		return nearestEntity;
	}
}

/// <summary>Computes organic cardiac BPM and oxygen quality for <see cref="MedicalTelemetrySampler"/>.</summary>
internal static class MedicalCardiacResolver {
	/// <summary>Returns clamped oxygen quality, falling back to oxygen damage when breathing simulation is disabled.</summary>
	public static float ResolveOxygenRatio(Entity target) {
		if (!float.IsNaN(target.OxygenQuality) && !float.IsInfinity(target.OxygenQuality)) {
			return Mathf.Clamp01(target.OxygenQuality);
		}
		return target.DamageState is EntityDamageState dmg
			? Mathf.Clamp01(1f - dmg.Oxygen / 100f)
			: 1f;
	}

	/// <summary>Computes live organic BPM from SensoryKit (self) or <see cref="CardiacBpmModel"/> (scanned patient).</summary>
	public static float ResolveOrganicBpm(Human human, Entity target, bool isSelf, bool isDead, EntityDamageState dmg) {
		if (isDead) {
			return 0f;
		}
		if (isSelf) {
			float live = SensoryFeedbackController.CurrentSnapshot.LiveBpm;
			if (live > 0.5f) {
				return live;
			}
		}
		if (human != null) {
			return PlayerStateHelper.ComputeOrganicTargetBpm(human, 0f);
		}

		OrganicBpmInputs inputs = OrganicBpmInputs.CreateHealthyBaseline(isZrilian: false);
		inputs.IsDead = false;
		inputs.UnscaledTime = Time.unscaledTime;
		inputs.HydrationRatio = target.HydrationRatio;
		inputs.OxygenQuality = ResolveOxygenRatio(target);
		if (dmg != null) {
			inputs.PeakOrganDamageRatio = Mathf.Clamp01(dmg.TotalRatio);
			inputs.ToxicDamage = dmg.Toxic;
			inputs.StunDamage = dmg.Stun;
			inputs.RadiationDamage = dmg.Radiation;
		}
		return CardiacBpmModel.ComputeOrganicTargetBpm(inputs);
	}
}

/// <summary>Samples live patient vitals, cardiac BPM/bus clock, and injuries into a <see cref="MedicalTelemetrySnapshot"/>.</summary>
internal static class MedicalTelemetrySampler {
	/// <summary>Captures current patient telemetry into <paramref name="snap"/>.</summary>
	public static void Capture(Cartridge cartridge, MedicalTelemetrySnapshot snap) {
		Entity target = MedicalTargetResolver.Resolve(cartridge, out bool isSelf);
		if (!ThingLifetime.IsAlive(target)) {
			CaptureOffline(snap);
			return;
		}

		snap.HasTarget = true;
		Human human = target as Human;
		bool isDroid = human != null && human.SpeciesClass == SpeciesClass.Robot;
		bool isZrilian = human != null && human.SpeciesClass == SpeciesClass.Zrilian;
		bool isDead = target.State == EntityState.Dead;

		CaptureIdentityAndHealth(target, human, isSelf, isDead, snap);

		snap.Vitals.Clear();
		if (isDroid) {
			CaptureDroidVitals(human, isDead, snap);
		} else {
			CaptureOrganicVitals(human, target, isSelf, isDead, isZrilian, snap);
		}

		MedicalInjurySampler.Capture(target, human, isDroid, snap);
	}

	/// <summary>Maps clinical <paramref name="severity"/> to danger, warning, or <paramref name="nominalColor"/>.</summary>
	public static Color ResolveSeverityColor(MedicalSeverity severity, Color nominalColor) => severity switch {
		MedicalSeverity.Critical or MedicalSeverity.Severe => ScreenTheme.VariantDanger,
		MedicalSeverity.Moderate or MedicalSeverity.Minor => ScreenTheme.VariantWarning,
		_ => nominalColor
	};

	/// <summary>Returns the gauge bar colour for <paramref name="severity"/>.</summary>
	public static Color GetBarColor(MedicalSeverity severity) =>
		ResolveSeverityColor(severity, MedicalTelemetrySnapshot.NominalBarColor);

	/// <summary>Returns the oscilloscope trace colour for <paramref name="severity"/>.</summary>
	public static Color GetEcgColor(MedicalSeverity severity) =>
		ResolveSeverityColor(severity, ScreenTheme.VariantSuccess);

	/// <summary>Returns the text colour for <paramref name="severity"/>.</summary>
	public static Color GetSeverityColor(MedicalSeverity severity) =>
		ResolveSeverityColor(severity, ScreenTheme.TextPrimary);

	private static void CaptureOffline(MedicalTelemetrySnapshot snap) {
		snap.HasTarget = false;
		snap.TargetLabel = "NO SIGNAL";
		snap.StateText = "OFFLINE";
		snap.StateColor = ScreenTheme.VariantDanger;
		snap.AnyInjuries = false;
		snap.TotalTraumaRatio = 0f;
		snap.TraumaValueText = "-";
		snap.TraumaBarColor = ScreenTheme.TextMuted;
		snap.TraumaTextColor = ScreenTheme.TextMuted;
		snap.Vitals.Clear();
		snap.Injuries.Clear();
		snap.LiveBpm = 0f;
		snap.LiveFlatline = true;
		snap.LiveEcgColor = ScreenTheme.VariantDanger;
	}

	private static void CaptureIdentityAndHealth(
		Entity target,
		Human human,
		bool isSelf,
		bool isDead,
		MedicalTelemetrySnapshot snap
	) {
		string name = !string.IsNullOrEmpty(target.DisplayName) ? target.DisplayName : "ENTITY";
		snap.TargetLabel = isSelf ? "SELF" : name.ToUpperInvariant();

		bool isUnconscious = target.State == EntityState.Unconscious;
		snap.StateText = ResolveEntityStateText(isDead, isUnconscious);
		snap.StateColor = GetSeverityColor(ResolveEntityStateSeverity(isDead, isUnconscious));

		float traumaRatio = ResolveTraumaRatio(target, human);
		float healthRatio = Mathf.Clamp01(1f - traumaRatio);
		MedicalSeverity healthSev = MedicalFormatting.ClassifyVitalRatio(healthRatio);
		MedicalSeverity traumaSev = MedicalFormatting.ClassifyInjuryRatio(traumaRatio);

		snap.TotalTraumaRatio = traumaRatio;
		snap.TraumaValueText = MedicalFormatting.FormatPercent(traumaRatio);
		snap.TraumaBarColor = GetBarColor(traumaSev);
		snap.TraumaTextColor = GetSeverityColor(traumaSev);
		snap.HealthRatio = healthRatio;
		snap.HealthValue = MedicalFormatting.FormatPercent(healthRatio);
		snap.HealthBarColor = GetBarColor(healthSev);
		snap.HealthTextColor = GetSeverityColor(healthSev);
	}

	private static void CaptureDroidVitals(Human human, bool isDead, MedicalTelemetrySnapshot snap) {
		float batteryRatio = PlayerStateHelper.GetPrimaryPowerRatio(human);
		bool hasPower = PlayerStateHelper.HasPoweredSuit(human);
		float busHz = isDead || batteryRatio <= 0.001f ? 0f : 50f + batteryRatio * 10f;
		MedicalSeverity batSev = MedicalFormatting.ClassifyVitalRatio(batteryRatio);

		snap.LiveWaveMode = EcgWaveformGraphic.WaveformMode.Robot;
		snap.LiveFlatline = isDead || !hasPower;
		snap.LiveBpm = snap.LiveFlatline ? 0f : busHz * 1.4f;
		snap.LiveEcgColor = snap.LiveFlatline ? ScreenTheme.VariantDanger : GetEcgColor(batSev);

		snap.LeadText = "BUS CLK";
		snap.HrCaption = "BUS";
		snap.HrUnit = "Hz";
		snap.HrValue = busHz <= 0.5f ? "0" : busHz.ToString("0.0", CultureInfo.InvariantCulture);
		snap.HrColor = snap.LiveFlatline ? ScreenTheme.VariantDanger : GetSeverityColor(batSev);
		snap.HealthCaption = "INTEGRITY";

		AddDroidVitalRows(batteryRatio, hasPower, batSev, snap.Vitals);
	}

	private static void AddDroidVitalRows(
		float batteryRatio,
		bool hasPower,
		MedicalSeverity batSev,
		List<MedicalVitalSnapshot> vitals
	) {
		vitals.Add(new MedicalVitalSnapshot(
			OreElementIcons.GetNamedSprite("Icon_Battery.png"),
			"BATTERY", batteryRatio, MedicalFormatting.FormatPercent(batteryRatio),
			GetBarColor(batSev)));
		vitals.Add(new MedicalVitalSnapshot(
			OreElementIcons.GetNamedSprite("Icon_LogicChip.png"),
			"POWER", hasPower ? 1f : 0f, hasPower ? "ONLINE" : "EMPTY",
			hasPower ? MedicalTelemetrySnapshot.NominalBarColor : ScreenTheme.VariantDanger));
	}

	private static void CaptureOrganicVitals(
		Human human,
		Entity target,
		bool isSelf,
		bool isDead,
		bool isZrilian,
		MedicalTelemetrySnapshot snap
	) {
		EntityDamageState dmg = target.DamageState as EntityDamageState;
		float bpm = MedicalCardiacResolver.ResolveOrganicBpm(human, target, isSelf, isDead, dmg);

		snap.LiveWaveMode = isZrilian ? EcgWaveformGraphic.WaveformMode.Zrilian : EcgWaveformGraphic.WaveformMode.Human;
		snap.LiveFlatline = isDead || bpm <= 0.5f;
		snap.LiveBpm = snap.LiveFlatline ? 0f : bpm;

		MedicalSeverity hrSev = ClassifyHeartRateSeverity(snap.LiveFlatline, bpm);
		snap.LiveEcgColor = GetEcgColor(hrSev);
		snap.LeadText = isZrilian ? "ECG II - Z" : "ECG II";
		snap.HrCaption = "HR";
		snap.HrUnit = "BPM";
		snap.HrValue = snap.LiveFlatline ? "0" : Mathf.RoundToInt(bpm).ToString(CultureInfo.InvariantCulture);
		snap.HrColor = GetSeverityColor(hrSev);
		snap.HealthCaption = "HEALTH";

		AddOrganicVitalRows(target, isZrilian, snap.Vitals);
	}

	private static void AddOrganicVitalRows(Entity target, bool isZrilian, List<MedicalVitalSnapshot> vitals) {
		float oxyRatio = MedicalCardiacResolver.ResolveOxygenRatio(target);
		float nutRatio = Mathf.Clamp01(target.NutritionRatio);
		float hydRatio = Mathf.Clamp01(target.HydrationRatio);
		float hygRatio = Mathf.Max(0f, target.HygieneRatio);
		float moodRatio = Mathf.Clamp01(target.MoodRatio);

		vitals.Add(new MedicalVitalSnapshot(
			OreElementIcons.GetNamedSprite(isZrilian ? "Icon_ChemCH4.png" : "Icon_ChemO2.png"),
			isZrilian ? "SpCH4" : "SpO2", oxyRatio, MedicalFormatting.FormatPercent(oxyRatio),
			GetBarColor(MedicalFormatting.ClassifyVitalRatio(oxyRatio))));
		vitals.Add(new MedicalVitalSnapshot(
			OreElementIcons.GetNamedSprite("Icon_Food.png"),
			"NUTRITION", nutRatio, MedicalFormatting.FormatPercent(nutRatio),
			GetBarColor(MedicalFormatting.ClassifyVitalRatio(nutRatio))));
		vitals.Add(new MedicalVitalSnapshot(
			OreElementIcons.GetNamedSprite("Icon_WaterBottle.png"),
			"HYDRATION", hydRatio, MedicalFormatting.FormatPercent(hydRatio),
			GetBarColor(MedicalFormatting.ClassifyVitalRatio(hydRatio))));
		vitals.Add(new MedicalVitalSnapshot(
			OreElementIcons.GetNamedSprite("Icon_Hygiene.png"),
			"HYGIENE", Mathf.Clamp01(hygRatio), MedicalFormatting.FormatPercentUnclamped(hygRatio),
			GetBarColor(MedicalFormatting.ClassifyVitalRatio(hygRatio))));
		vitals.Add(new MedicalVitalSnapshot(
			MedicalMonitorIcons.GetMoodFace(moodRatio),
			"MOOD", moodRatio, MedicalFormatting.FormatPercent(moodRatio),
			GetBarColor(MedicalFormatting.ClassifyVitalRatio(moodRatio))));
	}

	private static float ResolveTraumaRatio(Entity target, Human human) {
		if (human != null) {
			return PlayerStateHelper.GetPeakOrganDamageRatio(human);
		}
		float bodyDamage = target.DamageState is EntityDamageState dmg ? Mathf.Clamp01(dmg.TotalRatio) : 0f;
		float brainDamage = target.OrganBrain.IsAlive() && target.OrganBrain.DamageState != null
			? Mathf.Clamp01(target.OrganBrain.DamageState.TotalRatio)
			: 0f;
		return Mathf.Max(bodyDamage, brainDamage);
	}

	private static string ResolveEntityStateText(bool isDead, bool isUnconscious) {
		if (isDead) return "DEAD";
		return isUnconscious ? "UNCONSCIOUS" : string.Empty;
	}

	private static MedicalSeverity ResolveEntityStateSeverity(bool isDead, bool isUnconscious) {
		if (isDead) return MedicalSeverity.Critical;
		return isUnconscious ? MedicalSeverity.Severe : MedicalSeverity.Nominal;
	}

	private static MedicalSeverity ClassifyHeartRateSeverity(bool flatline, float bpm) {
		if (flatline) return MedicalSeverity.Critical;
		if (bpm > 135f) return MedicalSeverity.Severe;
		if (bpm > 105f) return MedicalSeverity.Moderate;
		return MedicalSeverity.Nominal;
	}
}

/// <summary>Populates the Medical Cartridge Injuries tab from Mayday Medical or vanilla damage channels.</summary>
internal static class MedicalInjurySampler {
	/// <summary>Captures live injury and condition entries into <paramref name="snap"/>.</summary>
	public static void Capture(Entity target, Human human, bool isDroid, MedicalTelemetrySnapshot snap) {
		if (human != null && MaydayMedicalCompat.TryPopulateInjuries(human, snap.Injuries, out bool maydayAny)) {
			snap.AnyInjuries = maydayAny;
			return;
		}
		CaptureVanillaInjuries(target, human, isDroid, snap);
	}

	private static void CaptureVanillaInjuries(Entity target, Human human, bool isDroid, MedicalTelemetrySnapshot snap) {
		EntityDamageState dmg = target.DamageState as EntityDamageState;
		float brute = dmg != null ? dmg.Brute : 0f;
		float burn = dmg != null ? dmg.Burn : 0f;
		float oxygen = dmg != null ? dmg.Oxygen : 0f;
		float toxic = dmg != null ? dmg.Toxic : 0f;
		float radiation = dmg != null ? dmg.Radiation : 0f;
		float stun = dmg != null ? dmg.Stun : 0f;

		ResolveOrganInjury(human, isDroid, out float organDamage, out string organLabel);
		bool anyInjuries = MedicalFormatting.PopulateInjuryEntries(
			brute, burn, oxygen, toxic, radiation, stun, snap.Injuries, organDamage, organLabel);
		if (target.OrganBrain.IsAlive() && target.OrganBrain.DamageState != null) {
			float brainDamage = Mathf.Clamp01(target.OrganBrain.DamageState.TotalRatio) * 100f;
			anyInjuries |= MedicalFormatting.AppendInjuryChannel("Brain", brainDamage, snap.Injuries);
		}
		snap.AnyInjuries = anyInjuries;
	}

	private static void ResolveOrganInjury(Human human, bool isDroid, out float organDamage, out string organLabel) {
		organDamage = 0f;
		organLabel = null;
		if (human == null) return;

		if (isDroid) {
			organLabel = "Battery";
			organDamage = PlayerStateHelper.GetDroidBatteryDamageRatio(human) * 100f;
		} else if (human.OrganLungs.IsAlive() && human.OrganLungs.DamageState != null) {
			organLabel = "Lungs";
			organDamage = Mathf.Clamp01(human.OrganLungs.DamageState.TotalRatio) * 100f;
		}
	}
}
