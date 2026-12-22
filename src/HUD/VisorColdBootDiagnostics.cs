// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using Stationeers.ModKit;
using Stationeers.SensoryKit;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Evaluates suit and Droid hardware health on cold-boot POST completion so the visor banner
/// reports <c>CHECK SUIT</c> / <c>CHECK SYSTEMS</c> when a real fault exists.
/// </summary>
internal static class VisorColdBootDiagnostics {
	/// <summary>Returns <c>true</c> if the worn suit or Droid currently has a hardware fault.</summary>
	public static bool HasHardwareWarning(Human human, ISuit suit, bool isRobot) =>
		isRobot ? HasRobotWarning(human) : HasSuitWarning(suit);

	private static bool HasRobotWarning(Human human) {
		if (human == null) return false;
		return PlayerStateHelper.IsDroidOnReserveCapacitor(human)
			|| PlayerStateHelper.IsUsingHandheldAuxBattery(human)
			|| PlayerStateHelper.GetPrimaryPowerRatio(human) < 0.20f
			|| PlayerStateHelper.GetDroidBatteryDamageRatio(human) > 0.08f
			|| PlayerStateHelper.GetPeakOrganDamageRatio(human) > 0.05f
			|| PlayerStateHelper.GetDroidLiquidSubmersion(human) > 0.10f;
	}

	private static bool HasSuitWarning(ISuit suit) {
		if (suit == null || !suit.AsThing.IsAlive()) return false;
		if (HasSuitSupplyWarning(suit) || HasSuitWasteOrCoolantWarning(suit)) return true;
		if (suit.AsThing.DamageState != null && suit.AsThing.DamageState.TotalRatio > 0.05f) return true;

		StatusUpdates su = StatusUpdates.Instance;
		return PlayerStateHelper.IsStatusActive(su?.LeakWarning) || PlayerStateHelper.IsStatusActive(su?.LeakCritical);
	}

	private static bool HasSuitSupplyWarning(ISuit suit) {
		if (!PlayerStateHelper.HasBatteryCharge(suit.Battery) || PlayerStateHelper.GetBatteryChargeRatio(suit.Battery) < 0.20f) return true;
		if (VisorSuitTelemetryUpdater.EvaluateAirTankSeverity(suit) > 0) return true;
		return suit.EmptyFilter || suit.LowFilter;
	}

	private static bool HasSuitWasteOrCoolantWarning(ISuit suit) {
		if (suit.HasWasteTankSlot && HasSuitWasteWarning(suit)) return true;
		if (VisorSuitTelemetryUpdater.HasDedicatedCoolantSlot(suit, out SuitBase sb)
			&& (!sb.CoolantTank.IsAlive() || sb.CoolantTank.IsBroken || sb.IsCoolantWarning() || sb.IsCoolantCritical())) {
			return true;
		}
		return false;
	}

	private static bool HasSuitWasteWarning(ISuit suit) {
		if (!suit.WasteTank.IsAlive() || suit.WasteTank.InternalAtmosphere == null) return true;
		float maxWaste = suit.WasteMaxPressure.ToFloat();
		return maxWaste > 0.01f && suit.WasteTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() / maxWaste > 0.65f;
	}
}
