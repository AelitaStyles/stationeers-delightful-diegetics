// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using CharacterCustomisation;
using DelightfulDiegetics.Prefabs;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Per-frame snapshot of the local player's helmet, suit, sensor lenses, power source, and storm exposure
/// used by <see cref="HelmetVisorHudController"/>.
/// </summary>
internal struct VisorFrameState {
	public Human Human;
	public ISuit Suit;
	public GasMask ClosedEvaHelmet;
	public SensorLenses Lenses;
	public bool IsRobot;
	public bool IsEmergencySuit;
	public bool RobotOnCapacitor;
	public bool HelmetActive;
	public bool BiometricsActive;
	public bool SystemsActive;
	public bool AnyActive;
	public long PowerSourceId;
	public bool SourcePowered;
	public float CapDim;
	public float SuitWearRatio;

	/// <summary>
	/// Evaluates the current player equipment and power state for this frame.
	/// </summary>
	public static VisorFrameState Capture() {
		VisorFrameState s = default;
		bool isTutorial = GameManager.IsTutorial || GameManager.IsNewTutorial;
		s.Human = InventoryManager.ParentHuman;
		bool humanAlive = s.Human.IsAlive();
		ISuit liveSuit = humanAlive && s.Human.Suit != null && s.Human.Suit.AsThing.IsAlive() ? s.Human.Suit : null;
		VisorCompassBannerUpdater.SetLocalEquippedSuitId(liveSuit != null ? liveSuit.AsThing.ReferenceId : 0);

		bool allowHud = !isTutorial && !CameraController.IsThirdPerson && humanAlive && DiegeticsConfig.ShouldShowVisorHud;
		if (!allowHud) {
			s.CapDim = 1f;
			return s;
		}

		PopulateActiveEquipment(ref s, liveSuit);
		return s;
	}

	/// <summary>
	/// Computes the combined flicker multiplier for low battery, Droid capacitors, damaged cells, and phosphor hum.
	/// </summary>
	public readonly float ComputeFlickerMultiplier(float currentAlpha, float targetAlpha, float solarEmIntensity, out float lowBatFlicker) {
		BatteryCell primaryBat = ResolvePrimaryBattery();
		BatteryCell lensesBat = BiometricsActive && Lenses != null ? Lenses.Battery : null;
		float cellDamage = IsRobot ? PlayerStateHelper.GetDroidBatteryDamageRatio(Human) : 0f;
		lowBatFlicker = VisorEffectsUpdater.ComputeLowBatteryFlicker(primaryBat, lensesBat, RobotOnCapacitor, cellDamage);
		float phosphorFlicker = VisorEffectsUpdater.ComputePhosphorFlicker(currentAlpha, targetAlpha, solarEmIntensity);
		return lowBatFlicker * phosphorFlicker;
	}

	/// <summary>
	/// Queries outdoor storm exposure for the local player when visor systems are active.
	/// </summary>
	public readonly bool TryGetStormExposure(out float solarEmIntensity, out float windIntensity) {
		solarEmIntensity = 0f;
		windIntensity = 0f;
		if (!SystemsActive) return false;
		if (!PlayerStateHelper.TryGetStormExposure(Human, Suit, out bool solarStorm, out windIntensity, out float emIntensity)) {
			return false;
		}
		if (solarStorm) solarEmIntensity = emIntensity;
		return true;
	}

	private readonly BatteryCell ResolvePrimaryBattery() {
		if (IsRobot) return Human.RobotBattery;
		return HelmetActive ? Suit?.Battery : null;
	}

	private static void PopulateActiveEquipment(ref VisorFrameState s, ISuit liveSuit) {
		s.Suit = liveSuit;
		s.ClosedEvaHelmet = PlayerStateHelper.GetClosedEvaHelmet(s.Human);
		bool hasPoweredLenses = PlayerStateHelper.TryGetPoweredSensorLenses(s.Human, out s.Lenses);

		PopulateSystemActivation(ref s, hasPoweredLenses);
		PopulatePowerAndWear(ref s);
	}

	private static void PopulateSystemActivation(ref VisorFrameState s, bool hasPoweredLenses) {
		s.IsRobot = s.Human.SpeciesClass == SpeciesClass.Robot;
		s.IsEmergencySuit = PlayerStateHelper.IsEmergencySuit(s.Suit);
		s.RobotOnCapacitor = s.IsRobot && PlayerStateHelper.IsDroidOnReserveCapacitor(s.Human);

		bool robotHudActive = s.IsRobot && (PlayerStateHelper.HasPoweredSuit(s.Human) || s.RobotOnCapacitor);
		s.HelmetActive = s.ClosedEvaHelmet != null && (PlayerStateHelper.IsSuitPowered(s.Suit) || s.IsEmergencySuit);
		s.BiometricsActive = hasPoweredLenses && BiometricsSensorPrefabBuilder.IsBiometricsChip(s.Lenses.Sensor);
		s.SystemsActive = s.HelmetActive || robotHudActive;
		s.AnyActive = s.SystemsActive || s.BiometricsActive;
	}

	private static void PopulatePowerAndWear(ref VisorFrameState s) {
		s.PowerSourceId = ResolvePowerSourceId(s.Human, s.Suit, s.IsRobot);
		s.SourcePowered = s.IsRobot
			? PlayerStateHelper.HasPoweredSuit(s.Human)
			: (PlayerStateHelper.IsSuitPowered(s.Suit) || s.IsEmergencySuit);

		float stunRatio = s.Human.DamageState != null ? Mathf.Clamp01(s.Human.DamageState.Stun / 100f) : 0f;
		s.CapDim = s.RobotOnCapacitor && !s.HelmetActive ? Mathf.Lerp(0.74f, 0.30f, stunRatio) : 1f;
		var suitThing = s.Suit?.AsThing;
		s.SuitWearRatio = suitThing != null && suitThing.DamageState != null ? Mathf.Clamp01(suitThing.DamageState.TotalRatio) : 0f;
	}

	private static long ResolvePowerSourceId(Human human, ISuit suit, bool isRobot) {
		if (isRobot) return human != null ? human.ReferenceId : 0;
		return suit?.AsThing != null ? suit.AsThing.ReferenceId : 0;
	}
}
