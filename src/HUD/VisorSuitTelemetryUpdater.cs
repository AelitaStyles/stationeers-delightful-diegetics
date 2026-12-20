// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Updates the bottom-left Suit hardware telemetry block for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal static class VisorSuitTelemetryUpdater {
	/// <summary>
	/// Returns <c>true</c> if <paramref name="suit"/> is a <see cref="SuitBase"/> with a dedicated coolant canister slot
	/// distinct from its air and waste tank slots.
	/// </summary>
	public static bool HasDedicatedCoolantSlot(ISuit suit, out SuitBase suitBase) {
		if (suit is SuitBase sb
			&& sb.HasCoolantTankSlot
			&& sb.CoolantTankSlot != null
			&& !ReferenceEquals(sb.CoolantTankSlot, sb.AirTankSlot)
			&& !ReferenceEquals(sb.CoolantTankSlot, sb.WasteTankSlot)) {
			suitBase = sb;
			return true;
		}
		suitBase = null;
		return false;
	}

	/// <summary>
	/// Updates the bottom-left Suit hardware telemetry block.
	/// </summary>
	public static void Update(
		VisorHudBuilder.HudElements ui,
		ISuit suit,
		SpeciesClass species,
		bool isCalibrating,
		float lampTestRatio,
		bool budgetMode
	) {
		if (suit == null || !suit.AsThing.IsAlive()) return;
		Color nominalPrimary = budgetMode ? VisorHudBuilder.P1GreenPrimary : VisorHudBuilder.AmberPrimary;
		bool hasCoolantSlot = HasDedicatedCoolantSlot(suit, out SuitBase coolantSuit);

		if (isCalibrating) {
			UpdateSuitColdBoot(ui, suit, hasCoolantSlot, lampTestRatio);
			return;
		}

		UpdateSuitInternalAtmos(ui, suit, species == SpeciesClass.Zrilian, nominalPrimary);

		bool isEmergencySuit = PlayerStateHelper.IsEmergencySuit(suit);
		bool slotlessEmergency = IsSlotlessEmergencySuit(suit, isEmergencySuit);
		ToggleEmergencyStripRows(ui, slotlessEmergency);

		if (slotlessEmergency) {
			UpdateEmergencyIntegrityStrip(ui, suit, nominalPrimary);
		} else {
			UpdateSuitHardwareStrip(ui, suit, nominalPrimary);
		}

		UpdateSuitCoolantAndFilter(ui, suit, hasCoolantSlot, coolantSuit, isEmergencySuit);
	}

	private static bool IsSlotlessEmergencySuit(ISuit suit, bool isEmergencySuit) =>
		isEmergencySuit && !suit.Battery.IsAlive() && !suit.AirTank.IsAlive() && !suit.WasteTank.IsAlive();

	private static void ToggleEmergencyStripRows(VisorHudBuilder.HudElements ui, bool slotlessEmergency) {
		if (ui.SuitStripRow != null && ui.SuitStripRow.activeSelf == slotlessEmergency) {
			ui.SuitStripRow.SetActive(!slotlessEmergency);
		}
		if (ui.EmergencyIntegrityRow != null && ui.EmergencyIntegrityRow.activeSelf != slotlessEmergency) {
			ui.EmergencyIntegrityRow.SetActive(slotlessEmergency);
		}
	}

	private static void UpdateSuitColdBoot(VisorHudBuilder.HudElements ui, ISuit suit, bool hasCoolantSlot, float lampTestRatio) {
		ui.SuitPressure.color = VisorHudBuilder.AmberSecondary;
		ui.SuitPressure.text = VisorFormatting.FormatValueWithUnit("---", "kPa", VisorHudBuilder.AmberSecondary, unitSizePct: 72);
		ui.SuitTemp.color = VisorHudBuilder.AmberSecondary;
		ui.SuitTemp.text = VisorFormatting.FormatValueWithUnit("---", "°C", VisorHudBuilder.AmberSecondary, unitSizePct: 74, spaceBeforeUnit: false);
		ui.BatteryItem.SetPips(lampTestRatio, VisorHudBuilder.AmberPrimary);
		ui.AirItem.SetText("---", VisorHudBuilder.AmberSecondary);

		SetOptionalMetricDash(ui.WasteItem, suit.HasWasteTankSlot);
		SetOptionalMetricDash(ui.CoolantItem, hasCoolantSlot);

		if (ui.FilterItem.Root.activeSelf) {
			ui.FilterItem.Root.SetActive(false);
		}
	}

	private static void SetOptionalMetricDash(VisorHudBuilder.VisorInlineMetric item, bool visible) {
		if (visible) {
			item.Root.SetActive(true);
			item.SetText("---", VisorHudBuilder.AmberSecondary);
		} else if (item.Root.activeSelf) {
			item.Root.SetActive(false);
		}
	}

	private static void UpdateSuitInternalAtmos(VisorHudBuilder.HudElements ui, ISuit suit, bool zrilian, Color nominalPrimary) {
		Atmosphere internalAtmos = suit.InternalAtmosphere;
		if (internalAtmos == null) {
			ui.SuitPressure.color = VisorHudBuilder.CriticalRed;
			ui.SuitPressure.text = VisorFormatting.FormatValueWithUnit("--", "kPa", VisorHudBuilder.CriticalRed, unitSizePct: 72);
			ui.SuitTemp.color = VisorHudBuilder.CriticalRed;
			ui.SuitTemp.text = VisorFormatting.FormatValueWithUnit("--", "°C", VisorHudBuilder.CriticalRed, unitSizePct: 74, spaceBeforeUnit: false);
			return;
		}

		float kPa = internalAtmos.PressureGassesAndLiquids.ToFloat();
		float tempC = internalAtmos.Temperature.ToFloat() - 273.15f;
		StatusUpdates su = StatusUpdates.Instance;

		Color pCol = ResolveInternalPressureColor(kPa, su, nominalPrimary);
		Color tCol = ResolveInternalTempColor(tempC, zrilian, su, nominalPrimary);

		ui.SuitPressure.color = pCol;
		ui.SuitPressure.text = VisorFormatting.FormatValueWithUnit($"{kPa:0}", "kPa", pCol, unitSizePct: 72);
		ui.SuitTemp.color = tCol;
		ui.SuitTemp.text = VisorFormatting.FormatValueWithUnit($"{tempC:0}", "°C", tCol, unitSizePct: 74, spaceBeforeUnit: false);
	}

	private static Color ResolveInternalPressureColor(float kPa, StatusUpdates su, Color nominalPrimary) {
		if (IsInternalPressureCritical(kPa, su)) return VisorHudBuilder.CriticalRed;
		if (IsInternalPressureWarning(kPa, su)) return VisorHudBuilder.WarningOrange;
		return nominalPrimary;
	}

	private static bool IsInternalPressureCritical(float kPa, StatusUpdates su) =>
		kPa < 20f || kPa > 250f
		|| PlayerStateHelper.IsStatusActive(su?.PressureLowCritical)
		|| PlayerStateHelper.IsStatusActive(su?.PressureHighCritical);

	private static bool IsInternalPressureWarning(float kPa, StatusUpdates su) =>
		kPa < 50f || kPa > 150f
		|| PlayerStateHelper.IsStatusActive(su?.PressureLowWarning)
		|| PlayerStateHelper.IsStatusActive(su?.PressureHighWarning);

	private static Color ResolveInternalTempColor(float tempC, bool zrilian, StatusUpdates su, Color nominalPrimary) {
		if (IsInternalTempCritical(tempC, zrilian, su)) return VisorHudBuilder.CriticalRed;
		if (IsInternalTempWarning(tempC, zrilian, su)) return VisorHudBuilder.WarningOrange;
		return nominalPrimary;
	}

	private static bool IsInternalTempCritical(float tempC, bool zrilian, StatusUpdates su) {
		float lowCrit = zrilian ? -18f : 0f;
		float highCrit = zrilian ? 76f : 50f;
		return tempC < lowCrit || tempC > highCrit
			|| PlayerStateHelper.IsStatusActive(su?.TemperatureLowCritical)
			|| PlayerStateHelper.IsStatusActive(su?.TemperatureHighCritical);
	}

	private static bool IsInternalTempWarning(float tempC, bool zrilian, StatusUpdates su) {
		float lowWarn = zrilian ? -5f : 10f;
		float highWarn = zrilian ? 62f : 38f;
		return tempC < lowWarn || tempC > highWarn
			|| PlayerStateHelper.IsStatusActive(su?.TemperatureLowWarning)
			|| PlayerStateHelper.IsStatusActive(su?.TemperatureHighWarning);
	}

	private static void UpdateEmergencyIntegrityStrip(VisorHudBuilder.HudElements ui, ISuit suit, Color nominalPrimary) {
		float dmgRatio = suit.AsThing.DamageState != null ? Mathf.Clamp01(suit.AsThing.DamageState.TotalRatio) : 0f;
		float integrityRatio = Mathf.Clamp01(1f - dmgRatio);
		int intPct = Mathf.Clamp(Mathf.RoundToInt(integrityRatio * 100f), 0, 100);
		Color intCol = VisorFormatting.LowThresholdColor(intPct, 15f, 40f, nominalPrimary);

		ui.EmergencyIntegrityItem?.SetPips(integrityRatio, intCol);
		if (ui.EmergencyIntegrityLabel != null) {
			ui.EmergencyIntegrityLabel.color = intCol;
			ui.EmergencyIntegrityLabel.text = $"{intPct}%";
		}
	}

	private static void UpdateSuitHardwareStrip(VisorHudBuilder.HudElements ui, ISuit suit, Color nominalPrimary) {
		float batRatio = suit.Battery.IsAlive() ? Mathf.Clamp01(suit.Battery.PowerRatio) : 0f;
		Color batCol = VisorFormatting.LowThresholdColor(batRatio, 0.10f, 0.25f, nominalPrimary);
		ui.BatteryItem.SetPips(batRatio, batCol);

		UpdateSuitAirTank(ui, suit, nominalPrimary);
		UpdateSuitWasteTank(ui, suit, nominalPrimary);
	}

	/// <summary>
	/// Evaluates the worn suit's air tank severity (0 = nominal, 1 = low, 2 = critical) using
	/// total moles rather than raw gas pressure, so cold or partially condensed Zrilian volatiles
	/// canisters with plenty of moles are not misreported as critical.
	/// </summary>
	public static int EvaluateAirTankSeverity(ISuit suit) {
		if (suit == null || !suit.AirTank.IsAlive() || suit.AirTank.IsBroken || suit.AirTank.InternalAtmosphere == null) {
			return 2;
		}
		float totalMoles = suit.AirTank.InternalAtmosphere.TotalMoles.ToFloat();
		float molesPerMinute = AtmosphericsManager.Instance != null ? Human.MolesPerMinute.ToFloat() : 0.576f;
		if (totalMoles < molesPerMinute * 5f) return 2;
		if (totalMoles < molesPerMinute * 30f) return 1;
		return 0;
	}

	private static void UpdateSuitAirTank(VisorHudBuilder.HudElements ui, ISuit suit, Color nominalPrimary) {
		if (!suit.AirTank.IsAlive() || suit.AirTank.InternalAtmosphere == null) {
			ui.AirItem.SetText("--", VisorHudBuilder.CriticalRed);
			return;
		}
		float airKpa = suit.AirTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
		int severity = EvaluateAirTankSeverity(suit);
		Color airCol = ResolveSeverityColor(severity, nominalPrimary);
		ui.AirItem.SetText(VisorFormatting.FormatPressure(airKpa, airCol, unitSizePct: 78), airCol);
	}

	private static Color ResolveSeverityColor(int severity, Color nominalPrimary) {
		if (severity >= 2) return VisorHudBuilder.CriticalRed;
		if (severity == 1) return VisorHudBuilder.WarningOrange;
		return nominalPrimary;
	}

	private static void UpdateSuitWasteTank(VisorHudBuilder.HudElements ui, ISuit suit, Color nominalPrimary) {
		if (!suit.HasWasteTankSlot) {
			if (ui.WasteItem.Root.activeSelf) ui.WasteItem.Root.SetActive(false);
			return;
		}
		ui.WasteItem.Root.SetActive(true);
		if (!suit.WasteTank.IsAlive() || suit.WasteTank.InternalAtmosphere == null) {
			ui.WasteItem.SetText("--", VisorHudBuilder.WarningOrange);
			return;
		}
		float wasteKpa = suit.WasteTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
		float maxWaste = suit.WasteMaxPressure.ToFloat();
		float wasteRatio = maxWaste > 0.01f ? wasteKpa / maxWaste : 0f;
		Color wasteCol = VisorFormatting.HighThresholdColor(wasteRatio, 0.90f, 0.65f, nominalPrimary);
		ui.WasteItem.SetText(VisorFormatting.FormatPressure(wasteKpa, wasteCol, unitSizePct: 78), wasteCol);
	}

	private static void UpdateSuitCoolantAndFilter(
		VisorHudBuilder.HudElements ui,
		ISuit suit,
		bool hasCoolantSlot,
		SuitBase coolantSuit,
		bool isEmergencySuit
	) {
		UpdateSuitCoolant(ui, hasCoolantSlot, coolantSuit);
		UpdateSuitFilter(ui, suit, isEmergencySuit);
	}

	private static void UpdateSuitCoolant(VisorHudBuilder.HudElements ui, bool hasCoolantSlot, SuitBase coolantSuit) {
		if (!hasCoolantSlot) {
			if (ui.CoolantItem.Root.activeSelf) ui.CoolantItem.Root.SetActive(false);
			return;
		}

		ui.CoolantItem.Root.SetActive(true);
		GasCanister coolant = coolantSuit.CoolantTank;
		if (!HasUsableCoolant(coolant)) {
			ui.CoolantItem.SetText("--", VisorHudBuilder.CriticalRed);
			return;
		}

		float coolC = coolant.InternalAtmosphere.Temperature.ToFloat() - 273.15f;
		Color coolCol = ResolveCoolantColor(coolantSuit);
		ui.CoolantItem.SetText(VisorFormatting.FormatValueWithUnit($"{coolC:0}", "°C", coolCol, unitSizePct: 78, spaceBeforeUnit: false), coolCol);
	}

	private static bool HasUsableCoolant(GasCanister coolant) =>
		coolant.IsAlive() && !coolant.IsBroken && coolant.InternalAtmosphere != null
		&& coolant.InternalAtmosphere.TotalMoles.ToFloat() > 0.001f;

	private static Color ResolveCoolantColor(SuitBase coolantSuit) {
		if (coolantSuit.IsCoolantCritical()) return VisorHudBuilder.CriticalRed;
		if (coolantSuit.IsCoolantWarning()) return VisorHudBuilder.WarningOrange;
		return VisorHudBuilder.AmberSecondary;
	}

	private static void UpdateSuitFilter(VisorHudBuilder.HudElements ui, ISuit suit, bool isEmergencySuit) {
		bool showFilter = (!isEmergencySuit || suit.HasFilters) && (suit.EmptyFilter || suit.LowFilter);
		ui.FilterItem.Root.SetActive(showFilter);
		if (!showFilter) return;

		ui.FilterItem.SetText(
			suit.EmptyFilter ? "EMPTY" : "LOW",
			suit.EmptyFilter ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange
		);
	}
}
