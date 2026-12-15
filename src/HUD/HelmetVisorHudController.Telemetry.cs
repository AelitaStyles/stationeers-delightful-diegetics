// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.HUD;

/// <summary>
/// Suit hardware and external world atmosphere telemetry partial for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal sealed partial class HelmetVisorHudController {
	private static readonly string AmberPrimaryUnitHex = ToUnitHex(VisorHudBuilder.AmberPrimary);
	private static readonly string AmberSecondaryUnitHex = ToUnitHex(VisorHudBuilder.AmberSecondary);
	private static readonly string WarningOrangeUnitHex = ToUnitHex(VisorHudBuilder.WarningOrange);
	private static readonly string CriticalRedUnitHex = ToUnitHex(VisorHudBuilder.CriticalRed);
	private static readonly string P1GreenPrimaryUnitHex = ToUnitHex(VisorHudBuilder.P1GreenPrimary);

	/// <summary>
	/// Returns <c>true</c> if <paramref name="suit"/> is a <see cref="SuitBase"/> with a dedicated coolant canister slot
	/// distinct from its air and waste tank slots.
	/// </summary>
	private static bool HasDedicatedCoolantSlot(ISuit suit, out SuitBase suitBase) {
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
	/// Updates the bottom-left Suit hardware telemetry block: internal atmos on line 1 plus a single
	/// horizontal status strip on line 2 (Battery pips, Air &amp; Waste pressures, and Filter when low/empty).
	/// </summary>
	private void UpdateSuitTelemetry(ISuit suit, bool budgetMode = false) {
		if (suit == null || !suit.AsThing.IsAlive()) return;
		Color nominalPrimary = budgetMode ? VisorHudBuilder.P1GreenPrimary : VisorHudBuilder.AmberPrimary;
		bool hasCoolantSlot = HasDedicatedCoolantSlot(suit, out SuitBase coolantSuit);

		if (IsColdBootCalibrating) {
			UpdateSuitColdBoot(suit, hasCoolantSlot);
			return;
		}

		UpdateSuitInternalAtmos(suit, nominalPrimary);

		bool isEmergencySuit = PlayerStateHelper.IsEmergencySuit(suit);
		bool slotlessEmergency = isEmergencySuit && !suit.Battery.IsAlive() && !suit.AirTank.IsAlive() && !suit.WasteTank.IsAlive();

		if (_ui.SuitStripRow != null && _ui.SuitStripRow.activeSelf == slotlessEmergency) {
			_ui.SuitStripRow.SetActive(!slotlessEmergency);
		}
		if (_ui.EmergencyIntegrityRow != null && _ui.EmergencyIntegrityRow.activeSelf != slotlessEmergency) {
			_ui.EmergencyIntegrityRow.SetActive(slotlessEmergency);
		}

		if (slotlessEmergency) {
			UpdateEmergencyIntegrityStrip(suit, nominalPrimary);
		} else {
			UpdateSuitHardwareStrip(suit, nominalPrimary);
		}

		UpdateSuitCoolantAndFilter(suit, hasCoolantSlot, coolantSuit, isEmergencySuit);
	}

	/// <summary>
	/// Displays placeholder dashes and the 5-pip lamp test on the suit block during cold boot.
	/// </summary>
	private void UpdateSuitColdBoot(ISuit suit, bool hasCoolantSlot) {
		_ui.SuitPressure.color = VisorHudBuilder.AmberSecondary;
		_ui.SuitPressure.text = FormatValueWithUnit("---", "kPa", VisorHudBuilder.AmberSecondary, unitSizePct: 72);
		_ui.SuitTemp.color = VisorHudBuilder.AmberSecondary;
		_ui.SuitTemp.text = FormatValueWithUnit("---", "°C", VisorHudBuilder.AmberSecondary, unitSizePct: 74, spaceBeforeUnit: false);
		_ui.BatteryItem.SetPips(ColdBootLampTestRatio, VisorHudBuilder.AmberPrimary);
		_ui.AirItem.SetText("---", VisorHudBuilder.AmberSecondary);

		if (suit.HasWasteTankSlot) {
			_ui.WasteItem.Root.SetActive(true);
			_ui.WasteItem.SetText("---", VisorHudBuilder.AmberSecondary);
		} else if (_ui.WasteItem.Root.activeSelf) {
			_ui.WasteItem.Root.SetActive(false);
		}

		if (hasCoolantSlot) {
			_ui.CoolantItem.Root.SetActive(true);
			_ui.CoolantItem.SetText("---", VisorHudBuilder.AmberSecondary);
		} else if (_ui.CoolantItem.Root.activeSelf) {
			_ui.CoolantItem.Root.SetActive(false);
		}

		if (_ui.FilterItem.Root.activeSelf) {
			_ui.FilterItem.Root.SetActive(false);
		}
	}

	/// <summary>
	/// Updates the suit internal pressure and temperature readouts.
	/// </summary>
	private void UpdateSuitInternalAtmos(ISuit suit, Color nominalPrimary) {
		Atmosphere internalAtmos = suit.InternalAtmosphere;
		if (internalAtmos == null) {
			_ui.SuitPressure.color = VisorHudBuilder.CriticalRed;
			_ui.SuitPressure.text = FormatValueWithUnit("--", "kPa", VisorHudBuilder.CriticalRed, unitSizePct: 72);
			_ui.SuitTemp.color = VisorHudBuilder.CriticalRed;
			_ui.SuitTemp.text = FormatValueWithUnit("--", "°C", VisorHudBuilder.CriticalRed, unitSizePct: 74, spaceBeforeUnit: false);
			return;
		}

		float kPa = internalAtmos.PressureGassesAndLiquids.ToFloat();
		float tempC = internalAtmos.Temperature.ToFloat() - 273.15f;
		StatusUpdates su = StatusUpdates.Instance;
		bool zrilian = _appliedSpecies == SpeciesClass.Zrilian;

		Color pCol = kPa < 20f || kPa > 250f
			|| PlayerStateHelper.IsStatusActive(su?.PressureLowCritical)
			|| PlayerStateHelper.IsStatusActive(su?.PressureHighCritical)
			? VisorHudBuilder.CriticalRed
			: kPa < 50f || kPa > 150f
				|| PlayerStateHelper.IsStatusActive(su?.PressureLowWarning)
				|| PlayerStateHelper.IsStatusActive(su?.PressureHighWarning)
				? VisorHudBuilder.WarningOrange
				: nominalPrimary;

		float lowCrit = zrilian ? -18f : 0f;
		float lowWarn = zrilian ? -5f : 10f;
		float highWarn = zrilian ? 62f : 38f;
		float highCrit = zrilian ? 76f : 50f;

		Color tCol = tempC < lowCrit || tempC > highCrit
			|| PlayerStateHelper.IsStatusActive(su?.TemperatureLowCritical)
			|| PlayerStateHelper.IsStatusActive(su?.TemperatureHighCritical)
			? VisorHudBuilder.CriticalRed
			: tempC < lowWarn || tempC > highWarn
				|| PlayerStateHelper.IsStatusActive(su?.TemperatureLowWarning)
				|| PlayerStateHelper.IsStatusActive(su?.TemperatureHighWarning)
				? VisorHudBuilder.WarningOrange
				: nominalPrimary;

		_ui.SuitPressure.color = pCol;
		_ui.SuitPressure.text = FormatValueWithUnit($"{kPa:0}", "kPa", pCol, unitSizePct: 72);
		_ui.SuitTemp.color = tCol;
		_ui.SuitTemp.text = FormatValueWithUnit($"{tempC:0}", "°C", tCol, unitSizePct: 74, spaceBeforeUnit: false);
	}

	/// <summary>
	/// Updates the garment integrity pip bar for slotless emergency suits.
	/// </summary>
	private void UpdateEmergencyIntegrityStrip(ISuit suit, Color nominalPrimary) {
		float dmgRatio = suit.AsThing.DamageState != null ? Mathf.Clamp01(suit.AsThing.DamageState.TotalRatio) : 0f;
		float integrityRatio = Mathf.Clamp01(1f - dmgRatio);
		int intPct = Mathf.Clamp(Mathf.RoundToInt(integrityRatio * 100f), 0, 100);
		Color intCol = intPct < 15
			? VisorHudBuilder.CriticalRed
			: intPct < 40
				? VisorHudBuilder.WarningOrange
				: nominalPrimary;
		_ui.EmergencyIntegrityItem?.SetPips(integrityRatio, intCol);
		if (_ui.EmergencyIntegrityLabel != null) {
			_ui.EmergencyIntegrityLabel.color = intCol;
			_ui.EmergencyIntegrityLabel.text = $"{intPct}%";
		}
	}

	/// <summary>
	/// Updates the battery pips, air canister pressure, and waste canister pressure strip.
	/// </summary>
	private void UpdateSuitHardwareStrip(ISuit suit, Color nominalPrimary) {
		float batRatio = suit.Battery.IsAlive() ? Mathf.Clamp01(suit.Battery.PowerRatio) : 0f;
		Color batCol = batRatio < 0.10f
			? VisorHudBuilder.CriticalRed
			: batRatio < 0.25f
				? VisorHudBuilder.WarningOrange
				: nominalPrimary;
		_ui.BatteryItem.SetPips(batRatio, batCol);

		bool airPresent = suit.AirTank.IsAlive() && suit.AirTank.InternalAtmosphere != null;
		if (airPresent) {
			float airKpa = suit.AirTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
			Color airCol = airKpa < 500f
				? VisorHudBuilder.CriticalRed
				: airKpa < 1500f
					? VisorHudBuilder.WarningOrange
					: nominalPrimary;
			_ui.AirItem.SetText(FormatPressure(airKpa, airCol, unitSizePct: 78), airCol);
		} else {
			_ui.AirItem.SetText("--", VisorHudBuilder.CriticalRed);
		}

		if (suit.HasWasteTankSlot) {
			_ui.WasteItem.Root.SetActive(true);
			if (suit.WasteTank.IsAlive() && suit.WasteTank.InternalAtmosphere != null) {
				float wasteKpa = suit.WasteTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat();
				float maxWaste = suit.WasteMaxPressure.ToFloat();
				float wasteRatio = maxWaste > 0.01f ? wasteKpa / maxWaste : 0f;
				Color wasteCol = wasteRatio > 0.90f
					? VisorHudBuilder.CriticalRed
					: wasteRatio > 0.65f
						? VisorHudBuilder.WarningOrange
						: nominalPrimary;
				_ui.WasteItem.SetText(FormatPressure(wasteKpa, wasteCol, unitSizePct: 78), wasteCol);
			} else {
				_ui.WasteItem.SetText("--", VisorHudBuilder.WarningOrange);
			}
		} else if (_ui.WasteItem.Root.activeSelf) {
			_ui.WasteItem.Root.SetActive(false);
		}
	}

	/// <summary>
	/// Updates the coolant canister temperature and low/empty filter warning indicators.
	/// </summary>
	private void UpdateSuitCoolantAndFilter(ISuit suit, bool hasCoolantSlot, SuitBase coolantSuit, bool isEmergencySuit) {
		if (hasCoolantSlot) {
			_ui.CoolantItem.Root.SetActive(true);
			GasCanister coolant = coolantSuit.CoolantTank;
			if (coolant.IsAlive() && !coolant.IsBroken && coolant.InternalAtmosphere != null
				&& coolant.InternalAtmosphere.TotalMoles.ToFloat() > 0.001f) {
				float coolC = coolant.InternalAtmosphere.Temperature.ToFloat() - 273.15f;
				Color coolCol = coolantSuit.IsCoolantCritical()
					? VisorHudBuilder.CriticalRed
					: coolantSuit.IsCoolantWarning()
						? VisorHudBuilder.WarningOrange
						: VisorHudBuilder.AmberSecondary;
				_ui.CoolantItem.SetText(FormatValueWithUnit($"{coolC:0}", "°C", coolCol, unitSizePct: 78, spaceBeforeUnit: false), coolCol);
			} else {
				_ui.CoolantItem.SetText("--", VisorHudBuilder.CriticalRed);
			}
		} else if (_ui.CoolantItem.Root.activeSelf) {
			_ui.CoolantItem.Root.SetActive(false);
		}

		bool showFilter = (!isEmergencySuit || suit.HasFilters) && (suit.EmptyFilter || suit.LowFilter);
		_ui.FilterItem.Root.SetActive(showFilter);
		if (showFilter) {
			_ui.FilterItem.SetText(
				suit.EmptyFilter ? "EMPTY" : "LOW",
				suit.EmptyFilter ? VisorHudBuilder.CriticalRed : VisorHudBuilder.WarningOrange
			);
		}
	}

	/// <summary>
	/// Updates the bottom-right external world pressure, temperature (calm amber while within the
	/// worn suit's operating envelope, shifting orange/red only near or past suit limits), the
	/// line-integrated <c>NOMINAL</c> / <c>EVA</c> / <c>DANGER</c> pill, and the mission clock.
	/// </summary>
	private void UpdateExternalTelemetry(Human human, ISuit suit, GasMask closedEvaHelmet) {
		if (IsColdBootCalibrating) {
			if (_ui.ExternalClock != null) {
				_ui.ExternalClock.text = "<size=84%><color=#FFA62EB4>SYNC</color></size>  --:--";
			}
			if (!_ui.ExternalTemp.gameObject.activeSelf) {
				_ui.ExternalTemp.gameObject.SetActive(true);
			}
			_ui.ExternalPressure.color = VisorHudBuilder.AmberSecondary;
			_ui.ExternalTemp.color = VisorHudBuilder.AmberSecondary;
			_ui.ExternalPressure.text = FormatValueWithUnit("---", "kPa", VisorHudBuilder.AmberSecondary, unitSizePct: 72);
			_ui.ExternalTemp.text = FormatValueWithUnit("---", "°C", VisorHudBuilder.AmberSecondary, unitSizePct: 74, spaceBeforeUnit: false);
			if (_ui.ExternalStatusLabel != null && _ui.ExternalStatusBg != null) {
				_ui.ExternalStatusLabel.text = "POST";
				_ui.ExternalStatusLabel.color = VisorHudBuilder.DarkInk;
				_ui.ExternalStatusBg.color = VisorHudBuilder.AmberDim;
				if (_ui.ExternalRuleLeft != null) _ui.ExternalRuleLeft.color = VisorHudBuilder.AmberDim;
			}
			return;
		}

		if (_ui.ExternalClock != null) {
			uint day = WorldManager.DaysPast + 1;
			float tod = Mathf.Repeat(OrbitalSimulation.TimeOfDay, 1f);
			int totalMinutes = Mathf.FloorToInt(tod * 1440f);
			int hours = (totalMinutes / 60) % 24;
			int minutes = totalMinutes % 60;
			_ui.ExternalClock.text = $"<size=84%><color=#FFA62EB4>DAY {day}</color></size>  {hours:00}:{minutes:00}";
		}

		bool robot = human.IsAlive() && human.SpeciesClass == SpeciesClass.Robot;
		bool zrilian = human.IsAlive() && human.SpeciesClass == SpeciesClass.Zrilian;
		bool sealedEva = robot || (suit != null && closedEvaHelmet != null);
		GetSuitEnvelope(suit, closedEvaHelmet, robot, out float warnP, out float critP, out float warnLowT, out float critLowT, out float warnHighT, out float critHighT);

		Atmosphere worldAtmos = human.IsAlive() ? human.WorldAtmosphere : null;
		bool isVacuum = worldAtmos == null || worldAtmos.PressureGassesAndLiquids.ToFloat() < 0.1f;

		int pSev = 0; // 0 = within spec, 1 = approaching limit, 2 = exceeding limit
		int tSev = 0;
		bool unsuitedSafe;

		if (isVacuum) {
			_ui.ExternalPressure.text = "<size=92%>VACUUM</size>";
			if (_ui.ExternalTemp.gameObject.activeSelf) {
				_ui.ExternalTemp.gameObject.SetActive(false);
			}

			// Vacuum is normal only when fully sealed in suit + EVA helmet (or Droid); exposed head/body is critical.
			pSev = sealedEva ? 0 : 2;
			_ui.ExternalPressure.color = pSev == 2 ? VisorHudBuilder.CriticalRed : VisorHudBuilder.AmberPrimary;
			unsuitedSafe = robot;
		} else {
			if (!_ui.ExternalTemp.gameObject.activeSelf) {
				_ui.ExternalTemp.gameObject.SetActive(true);
			}
			float kPa = worldAtmos.PressureGassesAndLiquids.ToFloat();
			float tempC = worldAtmos.Temperature.ToFloat() - 273.15f;

			if (!sealedEva) {
				float unsuitedCritLow = zrilian ? -20f : -10f;
				float unsuitedWarnLow = zrilian ? -8f : 5f;
				float unsuitedWarnHigh = zrilian ? 62f : 35f;
				float unsuitedCritHigh = zrilian ? 78f : 55f;
				pSev = (kPa < 20f || kPa > 220f) ? 2 : (kPa < 60f || kPa > 140f) ? 1 : 0;
				tSev = (tempC < unsuitedCritLow || tempC > unsuitedCritHigh) ? 2
					: (tempC < unsuitedWarnLow || tempC > unsuitedWarnHigh) ? 1 : 0;
			} else {
				pSev = kPa > critP ? 2 : kPa > warnP ? 1 : 0;
				tSev = (tempC < critLowT || tempC > critHighT) ? 2 : (tempC < warnLowT || tempC > warnHighT) ? 1 : 0;
			}

			Color pCol = SeverityToTextColor(pSev);
			Color tCol = SeverityToTextColor(tSev);
			_ui.ExternalPressure.color = pCol;
			_ui.ExternalTemp.color = tCol;
			_ui.ExternalPressure.text = FormatPressure(kPa, pCol, unitSizePct: 72);
			_ui.ExternalTemp.text = FormatValueWithUnit($"{tempC:0}", "°C", tCol, unitSizePct: 74, spaceBeforeUnit: false);
			unsuitedSafe = robot
				? (tempC >= -30f && tempC <= 65f)
				: zrilian
					? (kPa >= 60f && kPa <= 140f && tempC >= -12f && tempC <= 60f)
					: (kPa >= 60f && kPa <= 140f && tempC >= 5f && tempC <= 35f);
		}

		int suitSev = Mathf.Max(pSev, tSev);
		ApplyExternalStatusPill(suitSev, unsuitedSafe);
	}

	/// <summary>
	/// Returns external pressure (kPa) and temperature (°C) warning/critical limits bounded by the weaker
	/// of the worn suit and closed EVA helmet (supporting mixed suit/helmet combinations).
	/// </summary>
	private static void GetSuitEnvelope(
		ISuit suit,
		GasMask closedEvaHelmet,
		bool robot,
		out float warnPressureKpa,
		out float critPressureKpa,
		out float warnLowTempC,
		out float critLowTempC,
		out float warnHighTempC,
		out float critHighTempC
	) {
		if (robot) {
			warnPressureKpa = 400f;
			critPressureKpa = 600f;
			warnLowTempC = -40f;
			critLowTempC = -80f;
			warnHighTempC = 70f;
			critHighTempC = 110f;
			return;
		}

		int suitTier = suit is HARMSuit ? 2
			: (suit is HardSuit || suit is AdvancedSuit || suit is InsulatedSuit || suit is AdvancedACSuit) ? 1
			: 0;
		int helmetTier = closedEvaHelmet is HarmSuitHelmet ? 2
			: (closedEvaHelmet != null && closedEvaHelmet.PrefabHash == HardsuitHelmetHash) ? 1
			: 0;
		int effectiveTier = Mathf.Min(suitTier, helmetTier);

		switch (effectiveTier) {
		case 2:
			warnPressureKpa = 400f;
			critPressureKpa = 550f;
			warnLowTempC = -220f;
			critLowTempC = -255f;
			warnHighTempC = 480f;
			critHighTempC = 600f;
			break;
		case 1:
			warnPressureKpa = 260f;
			critPressureKpa = 360f;
			warnLowTempC = -180f;
			critLowTempC = -230f;
			warnHighTempC = 240f;
			critHighTempC = 320f;
			break;
		default:
			warnPressureKpa = 180f;
			critPressureKpa = 260f;
			warnLowTempC = -120f;
			critLowTempC = -160f;
			warnHighTempC = 110f;
			critHighTempC = 160f;
			break;
		}
	}

	/// <summary>
	/// Maps a suit-envelope severity (0 = within spec, 1 = approaching limit, 2 = exceeding limit)
	/// to its visor readout text colour.
	/// </summary>
	private static Color SeverityToTextColor(int severity) =>
		severity >= 2 ? VisorHudBuilder.CriticalRed
			: severity == 1 ? VisorHudBuilder.WarningOrange
				: VisorHudBuilder.AmberPrimary;

	/// <summary>
	/// Formats a pressure reading in kPa, switching automatically to MPa at 1000 kPa and above.
	/// </summary>
	private static string FormatPressure(float kPa, Color baseColor, int unitSizePct) =>
		kPa >= 1000f
			? FormatValueWithUnit($"{kPa * 0.001f:0.0}", "MPa", baseColor, unitSizePct)
			: FormatValueWithUnit($"{kPa:0}", "kPa", baseColor, unitSizePct);

	/// <summary>
	/// Formats a primary/secondary numeric readout with a smaller, softer unit suffix so hero numerals lead visually.
	/// </summary>
	private static string FormatValueWithUnit(
		string value,
		string unit,
		Color baseColor,
		int unitSizePct = 74,
		bool spaceBeforeUnit = true
	) {
		string hex = GetUnitHex(baseColor);
		string sep = spaceBeforeUnit ? " " : string.Empty;
		return $"{value}{sep}<size={unitSizePct}%><color=#{hex}>{unit}</color></size>";
	}

	/// <summary>
	/// Returns the cached RGBA hex string for softened unit labels matching the visor palette.
	/// </summary>
	private static string GetUnitHex(Color baseColor) {
		if (baseColor == VisorHudBuilder.AmberPrimary) return AmberPrimaryUnitHex;
		if (baseColor == VisorHudBuilder.AmberSecondary) return AmberSecondaryUnitHex;
		if (baseColor == VisorHudBuilder.WarningOrange) return WarningOrangeUnitHex;
		if (baseColor == VisorHudBuilder.CriticalRed) return CriticalRedUnitHex;
		if (baseColor == VisorHudBuilder.P1GreenPrimary) return P1GreenPrimaryUnitHex;
		return ToUnitHex(baseColor);
	}

	/// <summary>
	/// Formats a colour with 78% alpha into an RGBA HTML hex string for TMP rich-text unit tags.
	/// </summary>
	private static string ToUnitHex(Color baseColor) =>
		ColorUtility.ToHtmlStringRGBA(new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * 0.78f));

	/// <summary>
	/// Updates the flush solid <c>NOMINAL</c> / <c>EVA</c> / <c>DANGER</c> status tab and divider rule.
	/// </summary>
	private void ApplyExternalStatusPill(int suitSeverity, bool unsuitedSafe) {
		if (_ui.ExternalStatusLabel == null || _ui.ExternalStatusBg == null) return;

		string text;
		Color bg;
		Color fg;
		Color ruleCol;

		if (suitSeverity >= 2) {
			text = "DANGER";
			bg = VisorHudBuilder.CriticalRed;
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.CriticalRed;
		} else if (suitSeverity == 1) {
			text = "DANGER";
			bg = VisorHudBuilder.WarningOrange;
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.WarningOrange;
		} else if (!unsuitedSafe) {
			text = "EVA";
			bg = VisorHudBuilder.AmberPrimary;
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.AmberDim;
		} else {
			text = "NOMINAL";
			bg = UiTheme.Rgb(255, 172, 52, 0.72f);
			fg = VisorHudBuilder.DarkInk;
			ruleCol = VisorHudBuilder.AmberDim;
		}

		_ui.ExternalStatusLabel.text = text;
		_ui.ExternalStatusLabel.color = fg;
		_ui.ExternalStatusBg.color = bg;
		if (_ui.ExternalRuleLeft != null) _ui.ExternalRuleLeft.color = ruleCol;
	}
}
