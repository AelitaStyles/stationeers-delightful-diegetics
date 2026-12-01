// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using CharacterCustomisation;
using Objects.Items;
using Stationeers.ModKit;
using UnityEngine;
using Weather;

namespace DelightfulDiegetics;

/// <summary>
/// Shared queries for the local player's helmet, suit, optics, atmosphere, and storm exposure.
/// </summary>
internal static class PlayerStateHelper {
	/// <summary>
	/// Returns <c>true</c> if <paramref name="mask"/> is a sealed EVA visor helmet rather than a filter mask.
	/// </summary>
	public static bool IsEvaVisorHelmet(GasMask mask) => mask.IsAlive() && mask is not FilterMask;

	/// <summary>
	/// Returns the worn closed EVA visor helmet, or <c>null</c> if open, absent, or a filter mask.
	/// </summary>
	public static GasMask GetClosedEvaHelmet(Human human) {
		if (!human.IsAlive()) return null;
		GasMask helmet = human.HeadAsSpaceHelmet ?? human.HelmetSlot?.Get<GasMask>();
		return IsEvaVisorHelmet(helmet) && !helmet.IsOpen ? helmet : null;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="suit"/> is live and has remaining battery charge.
	/// </summary>
	public static bool IsSuitPowered(ISuit suit) {
		return suit != null
			&& suit.AsThing.IsAlive()
			&& suit.Battery.IsAlive()
			&& !suit.Battery.IsEmpty
			&& suit.Battery.PowerStored > 0f;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="human"/> is a powered Droid or wearing a powered EVA suit.
	/// </summary>
	public static bool HasPoweredSuit(Human human) {
		if (!human.IsAlive()) return false;
		if (human.SpeciesClass == SpeciesClass.Robot) {
			return human.RobotBattery.IsAlive() && human.RobotBattery.PowerStored > 0f;
		}
		return IsSuitPowered(human.Suit);
	}

	/// <summary>
	/// Returns <c>true</c> if the local player is a powered Droid or wearing a powered EVA suit.
	/// </summary>
	public static bool HasPoweredSuit() => HasPoweredSuit(InventoryManager.ParentHuman);

	/// <summary>
	/// Returns <c>true</c> if <paramref name="human"/> is wearing powered, switched-on <see cref="SensorLenses"/>.
	/// </summary>
	public static bool TryGetPoweredSensorLenses(Human human, out SensorLenses lenses) {
		lenses = human.IsAlive() ? human.GlassesSlot?.Get<SensorLenses>() : null;
		if (!lenses.IsAlive() || !lenses.OnOff || !lenses.Powered || !lenses.Battery.IsAlive() || lenses.Battery.IsEmpty) {
			lenses = null;
			return false;
		}
		return true;
	}

	/// <summary>
	/// Returns the active battery ratio (0..1) for a Droid or suited player, or 1 when unsuited.
	/// </summary>
	public static float GetPrimaryPowerRatio(Human human) {
		if (human == null) return 1f;
		if (human.SpeciesClass == SpeciesClass.Robot) {
			return human.RobotBattery != null ? Mathf.Clamp01(human.RobotBattery.PowerRatio) : 0f;
		}
		return human.Suit?.Battery != null ? Mathf.Clamp01(human.Suit.Battery.PowerRatio) : 1f;
	}

	/// <summary>
	/// Reads the effective breathing/environmental temperature in Celsius when pressure exceeds 0.25 kPa.
	/// </summary>
	public static bool TryGetEffectiveTemperatureC(Human human, bool hasClosedHelmet, out float tempC) {
		tempC = 20f;
		if (human == null) return false;

		Atmosphere atmos = hasClosedHelmet
			? (human.BreathingAtmosphere ?? human.WorldAtmosphere)
			: human.WorldAtmosphere;
		if (atmos == null || atmos.PressureGassesAndLiquids.ToFloat() <= 0.25f) {
			return false;
		}

		tempC = atmos.Temperature.ToFloat() - 273.15f;
		return true;
	}

	/// <summary>
	/// Evaluates whether <paramref name="human"/> is exposed outdoors to an active weather event,
	/// scaling wind buffeting and solar EM interference by the worn suit's shielding.
	/// </summary>
	public static bool TryGetStormExposure(
		Human human,
		ISuit suit,
		out bool isSolarStorm,
		out float windIntensity,
		out float emIntensity
	) {
		isSolarStorm = false;
		windIntensity = 0f;
		emIntensity = 0f;

		if (human == null || !WeatherManager.IsWeatherEventRunning) return false;
		if (!WeatherManager.CurrentEventAffects(human.transform.position.y)) return false;

		// Sealed rooms and non-global atmospheres shield the player from direct storm effects.
		if (human.Room != null || (human.WorldAtmosphere != null && !human.WorldAtmosphere.IsGlobalAtmosphere)) {
			return false;
		}

		WeatherEvent ev = WeatherManager.CurrentWeatherEvent;
		if (ev != null) {
			isSolarStorm = ev.SolarStormCameraEffect.Value > 0.01f;
			windIntensity = Mathf.Clamp01(ev.WindStrength.Value / 2.5f);
		}
		if (!isSolarStorm && windIntensity <= 0.01f) {
			windIntensity = 0.6f;
		}

		if (suit is SuitBase suitBase) {
			if (suitBase.StormMovementSpeedMultiplier >= 0.95f) {
				windIntensity *= 0.25f;
			}
			emIntensity = isSolarStorm ? Mathf.Clamp(suitBase.RadiationFactor / 0.1f, 0.25f, 1f) : 0f;
		} else {
			emIntensity = isSolarStorm ? 1f : 0f;
		}

		return true;
	}

	/// <summary>
	/// Returns solar storm electromagnetic/radiation exposure in [0, 1] when exposed outdoors.
	/// </summary>
	public static float GetSolarStormExposure(Human human) {
		if (human == null) return 0f;
		return TryGetStormExposure(human, human.Suit, out bool isSolarStorm, out _, out float emIntensity) && isSolarStorm
			? emIntensity
			: 0f;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="status"/> is currently active in <see cref="StatusUpdates"/>.
	/// </summary>
	public static bool IsStatusActive(StatusUpdate status) =>
		status != null && (status._lastFlashState || status._lastStaticState);

	/// <summary>
	/// Returns the highest normalised damage ratio across body, brain, and lungs (or robot battery for Droids).
	/// </summary>
	public static float GetPeakOrganDamageRatio(Human human) {
		if (human == null) return 0f;
		bool robot = human.SpeciesClass == SpeciesClass.Robot;
		float bodyDamage = human.DamageState != null ? Mathf.Clamp01(human.DamageState.TotalRatio) : 0f;
		float brainDamage = human.OrganBrain?.DamageState != null
			? Mathf.Clamp01(human.OrganBrain.DamageState.TotalRatio)
			: 0f;
		float organDamage = robot
			? (human.RobotBattery?.DamageState != null ? Mathf.Clamp01(human.RobotBattery.DamageState.TotalRatio) : 0f)
			: (human.OrganLungs?.DamageState != null ? Mathf.Clamp01(human.OrganLungs.DamageState.TotalRatio) : 0f);
		return Mathf.Max(bodyDamage, Mathf.Max(brainDamage, organDamage));
	}

	/// <summary>
	/// Returns <c>true</c> when a Droid's torso battery slot is empty/missing and power is being drawn
	/// from a backup <see cref="BatteryCell"/> held in the left hand.
	/// </summary>
	public static bool IsUsingHandheldAuxBattery(Human human) {
		if (human == null || human.SpeciesClass != SpeciesClass.Robot) return false;
		BatteryCell slotCell = human.UniformSlot?.Get<BatteryCell>();
		if (slotCell != null && !slotCell.IsEmpty && slotCell.PowerStored > 0f) {
			return false;
		}
		return human.LeftHandSlot != null
			&& human.LeftHandSlot.Contains<BatteryCell>(out BatteryCell handCell)
			&& handCell != null
			&& !handCell.IsEmpty
			&& handCell.PowerStored > 0f;
	}

	/// <summary>
	/// Returns <c>true</c> when an awake Droid has zero battery power remaining and is running on
	/// short-lived internal board capacitors before stun shutdown.
	/// </summary>
	public static bool IsDroidOnReserveCapacitor(Human human) {
		if (human == null || human.SpeciesClass != SpeciesClass.Robot) return false;
		if (human.IsDead || human.State != EntityState.Alive) return false;
		return human.RobotBattery == null || human.RobotBattery.IsEmpty || human.RobotBattery.PowerStored <= 0f;
	}

	/// <summary>
	/// Returns the normalised damage ratio (0..1) of the Droid's active <see cref="Human.RobotBattery"/>.
	/// </summary>
	public static float GetDroidBatteryDamageRatio(Human human) {
		if (human == null || human.SpeciesClass != SpeciesClass.Robot) return 0f;
		return human.RobotBattery?.DamageState != null
			? Mathf.Clamp01(human.RobotBattery.DamageState.TotalRatio)
			: 0f;
	}

	/// <summary>
	/// Returns unsealed liquid immersion depth in [0, 1] for a Droid wading or submerged in world/room liquid,
	/// or 0 when dry or sealed inside a full EVA suit and closed helmet.
	/// </summary>
	public static float GetDroidLiquidSubmersion(Human human) {
		if (human == null || human.SpeciesClass != SpeciesClass.Robot) return 0f;
		if (human.Suit != null && GetClosedEvaHelmet(human) != null) return 0f;

		if (GlobalAtmosphereLiquid.IsUnderGlobalLiquid(human.Position)) {
			return 1f;
		}
		Atmosphere worldAtmos = human.WorldAtmosphere;
		if (worldAtmos != null && !worldAtmos.IsGlobalAtmosphere && worldAtmos.LiquidVolumeRatio > 0.02f) {
			return Mathf.Clamp01((worldAtmos.LiquidVolumeRatio - 0.02f) / 0.58f);
		}
		return 0f;
	}

	/// <summary>
	/// Returns the resting cardiac rate in BPM for an organic <see cref="Human"/>.
	/// </summary>
	public static float GetRestingBpm(Human human) =>
		CardiacBpmModel.GetRestingBpm(human != null && human.SpeciesClass == SpeciesClass.Zrilian);

	/// <summary>
	/// Computes the canonical target organic heart rate (BPM) shared by the Visor ECG trace,
	/// heartbeat audio, and beat-pulsing tunnel overlay. Incorporates species resting pulse,
	/// exertion, stress, G-load, trauma, hypoxia, suit leaks, dehydration, acute hits, and
	/// thermal response (shivering vs hypothermic bradycardia / Zrilian cold torpor).
	/// </summary>
	public static float ComputeOrganicTargetBpm(Human human, float speed, float acuteHitBoost = 0f) {
		if (human == null || human.SpeciesClass == SpeciesClass.Robot) return 0f;

		float damage = GetPeakOrganDamageRatio(human);
		ISuit suit = human.Suit;
		StatusUpdates su = StatusUpdates.Instance;
		Atmosphere envAtmos = human.BreathingAtmosphere ?? suit?.InternalAtmosphere ?? human.WorldAtmosphere;
		float tempC = envAtmos != null && envAtmos.PressureGassesAndLiquids.ToFloat() > 0.5f
			? envAtmos.Temperature.ToFloat() - 273.15f
			: 20f;

		var inputs = new OrganicBpmInputs {
			IsZrilian = human.SpeciesClass == SpeciesClass.Zrilian,
			IsDead = human.IsDead || human.State == EntityState.Dead,
			PeakOrganDamageRatio = damage,
			UnscaledTime = Time.unscaledTime,
			Speed = speed,
			Exertion = human.Exertion,
			Stress = human.Stress,
			GForce = human.GForce,
			AcuteHitBoost = acuteHitBoost,
			ToxicDamage = human.DamageState != null ? human.DamageState.Toxic : 0f,
			StunDamage = human.DamageState != null ? human.DamageState.Stun : 0f,
			RadiationDamage = human.DamageState != null ? human.DamageState.Radiation : 0f,
			ToxinsWarning = IsStatusActive(su?.ToxinsWarning),
			ToxinsCritical = IsStatusActive(su?.ToxinsCritical),
			HydrationRatio = human.HydrationRatio,
			Breathlessness = human.Breathlessness,
			OxygenQuality = human.OxygenQuality,
			OxygenOrPressureWarning = IsStatusActive(su?.OxygenWarning) || IsStatusActive(su?.PressureLowWarning),
			OxygenOrPressureCritical = IsStatusActive(su?.OxygenCritical) || IsStatusActive(su?.PressureLowCritical),
			LeakWarning = IsStatusActive(su?.LeakWarning),
			LeakCritical = IsStatusActive(su?.LeakCritical),
			AirTankLow = suit?.AirTank?.InternalAtmosphere != null
				&& suit.AirTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() < 1000f,
			TemperatureC = tempC,
			TemperatureHighWarning = IsStatusActive(su?.TemperatureHighWarning),
			TemperatureHighCritical = IsStatusActive(su?.TemperatureHighCritical),
			TemperatureLowWarning = IsStatusActive(su?.TemperatureLowWarning),
			TemperatureLowCritical = IsStatusActive(su?.TemperatureLowCritical)
		};

		return CardiacBpmModel.ComputeOrganicTargetBpm(in inputs);
	}

	/// <summary>
	/// Advances <paramref name="currentBpm"/> towards <paramref name="targetBpm"/> using realistic
	/// asymmetric adrenaline onset vs recovery slew rates.
	/// </summary>
	public static float StepBpm(float currentBpm, float targetBpm, float dt, bool flatline) =>
		CardiacBpmModel.StepBpm(currentBpm, targetBpm, dt, flatline);
}
