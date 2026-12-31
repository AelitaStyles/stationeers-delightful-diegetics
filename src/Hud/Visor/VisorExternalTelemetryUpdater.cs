// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Hud;

/// <summary>
/// Updates the bottom-right External world pressure, temperature, status pill, and mission clock
/// for <see cref="HelmetVisorHudController"/>.
/// </summary>
internal static class VisorExternalTelemetryUpdater {
	private static readonly int HardsuitHelmetHash = Animator.StringToHash("ItemHardsuitHelmet");

	/// <summary>Pressure and temperature warning/critical envelope thresholds for the worn suit.</summary>
	private readonly struct SuitEnvelope {
		public readonly float WarnPressureKpa;
		public readonly float CritPressureKpa;
		public readonly float WarnLowTempC;
		public readonly float CritLowTempC;
		public readonly float WarnHighTempC;
		public readonly float CritHighTempC;

		public SuitEnvelope(float warnP, float critP, float warnLowT, float critLowT, float warnHighT, float critHighT) {
			WarnPressureKpa = warnP;
			CritPressureKpa = critP;
			WarnLowTempC = warnLowT;
			CritLowTempC = critLowT;
			WarnHighTempC = warnHighT;
			CritHighTempC = critHighT;
		}
	}

	/// <summary>
	/// Updates the bottom-right external world pressure, temperature, status pill, and mission clock.
	/// </summary>
	public static void Update(
		VisorHudBuilder.HudElements ui,
		Human human,
		ISuit suit,
		GasMask closedEvaHelmet,
		bool isCalibrating
	) {
		if (isCalibrating) {
			RenderExternalColdBoot(ui);
			return;
		}

		UpdateMissionClock(ui);

		bool robot = human.IsAlive() && human.SpeciesClass == SpeciesClass.Robot;
		bool zrilian = human.IsAlive() && human.SpeciesClass == SpeciesClass.Zrilian;
		bool sealedEva = robot || (suit != null && closedEvaHelmet != null);
		Atmosphere worldAtmos = human.IsAlive() ? human.WorldAtmosphere : null;
		bool isVacuum = worldAtmos == null || worldAtmos.PressureGassesAndLiquids.ToFloat() < 0.1f;

		if (isVacuum) {
			RenderExternalVacuum(ui, robot, sealedEva);
			return;
		}

		RenderExternalAtmosphere(ui, worldAtmos, suit, closedEvaHelmet, robot, zrilian, sealedEva);
	}

	private static void RenderExternalColdBoot(VisorHudBuilder.HudElements ui) {
		if (ui.ExternalClock != null) {
			ui.ExternalClock.text = "<size=84%><color=#FFA62EB4>SYNC</color></size>  --:--";
		}
		if (!ui.ExternalTemp.gameObject.activeSelf) {
			ui.ExternalTemp.gameObject.SetActive(true);
		}
		ui.ExternalPressure.color = VisorHudBuilder.AmberSecondary;
		ui.ExternalTemp.color = VisorHudBuilder.AmberSecondary;
		ui.ExternalPressure.text = VisorFormatting.FormatValueWithUnit("---", "kPa", VisorHudBuilder.AmberSecondary, unitSizePct: 72);
		ui.ExternalTemp.text = VisorFormatting.FormatValueWithUnit("---", "°C", VisorHudBuilder.AmberSecondary, unitSizePct: 74, spaceBeforeUnit: false);
		if (ui.ExternalStatusLabel != null && ui.ExternalStatusBg != null) {
			ui.ExternalStatusLabel.text = "POST";
			ui.ExternalStatusLabel.color = VisorHudBuilder.DarkInk;
			ui.ExternalStatusBg.color = VisorHudBuilder.AmberDim;
			if (ui.ExternalRuleLeft != null) ui.ExternalRuleLeft.color = VisorHudBuilder.AmberDim;
		}
	}

	private static void UpdateMissionClock(VisorHudBuilder.HudElements ui) {
		if (ui.ExternalClock == null) return;
		uint day = WorldManager.DaysPast + 1;
		float tod = Mathf.Repeat(OrbitalSimulation.TimeOfDay, 1f);
		int totalMinutes = Mathf.FloorToInt(tod * 1440f);
		int hours = (totalMinutes / 60) % 24;
		int minutes = totalMinutes % 60;
		ui.ExternalClock.text = $"<size=84%><color=#FFA62EB4>DAY {day}</color></size>  {hours:00}:{minutes:00}";
	}

	private static void RenderExternalVacuum(VisorHudBuilder.HudElements ui, bool robot, bool sealedEva) {
		ui.ExternalPressure.text = "<size=92%>VACUUM</size>";
		if (ui.ExternalTemp.gameObject.activeSelf) {
			ui.ExternalTemp.gameObject.SetActive(false);
		}

		// Vacuum is normal only when fully sealed in suit + EVA helmet (or Droid); exposed head/body is critical.
		int pSev = sealedEva ? 0 : 2;
		ui.ExternalPressure.color = pSev == 2 ? VisorHudBuilder.CriticalRed : VisorHudBuilder.AmberPrimary;
		ApplyExternalStatusPill(ui, pSev, unsuitedSafe: robot);
	}

	private static void RenderExternalAtmosphere(
		VisorHudBuilder.HudElements ui,
		Atmosphere worldAtmos,
		ISuit suit,
		GasMask closedEvaHelmet,
		bool robot,
		bool zrilian,
		bool sealedEva
	) {
		if (!ui.ExternalTemp.gameObject.activeSelf) {
			ui.ExternalTemp.gameObject.SetActive(true);
		}
		float kPa = worldAtmos.PressureGassesAndLiquids.ToFloat();
		float tempC = worldAtmos.Temperature.ToFloat() - 273.15f;

		int pSev;
		int tSev;
		if (sealedEva) {
			SuitEnvelope env = GetSuitEnvelope(suit, closedEvaHelmet, robot);
			pSev = EvaluateHighSeverity(kPa, env.CritPressureKpa, env.WarnPressureKpa);
			tSev = EvaluateBandSeverity(tempC, env.CritLowTempC, env.CritHighTempC, env.WarnLowTempC, env.WarnHighTempC);
		} else {
			pSev = EvaluateBandSeverity(kPa, 20f, 220f, 60f, 140f);
			tSev = EvaluateUnsuitedTempSeverity(tempC, zrilian);
		}

		Color pCol = VisorFormatting.SeverityToTextColor(pSev);
		Color tCol = VisorFormatting.SeverityToTextColor(tSev);
		ui.ExternalPressure.color = pCol;
		ui.ExternalTemp.color = tCol;
		ui.ExternalPressure.text = VisorFormatting.FormatPressure(kPa, pCol, unitSizePct: 72);
		ui.ExternalTemp.text = VisorFormatting.FormatValueWithUnit($"{tempC:0}", "°C", tCol, unitSizePct: 74, spaceBeforeUnit: false);

		bool unsuitedSafe = IsUnsuitedEnvironmentSafe(kPa, tempC, robot, zrilian);
		ApplyExternalStatusPill(ui, Mathf.Max(pSev, tSev), unsuitedSafe);
	}

	private static int EvaluateHighSeverity(float value, float critAbove, float warnAbove) {
		if (value > critAbove) return 2;
		if (value > warnAbove) return 1;
		return 0;
	}

	private static int EvaluateBandSeverity(float value, float critLow, float critHigh, float warnLow, float warnHigh) {
		if (value < critLow || value > critHigh) return 2;
		if (value < warnLow || value > warnHigh) return 1;
		return 0;
	}

	private static int EvaluateUnsuitedTempSeverity(float tempC, bool zrilian) {
		float critLow = zrilian ? -20f : -10f;
		float warnLow = zrilian ? -8f : 5f;
		float warnHigh = zrilian ? 62f : 35f;
		float critHigh = zrilian ? 78f : 55f;
		return EvaluateBandSeverity(tempC, critLow, critHigh, warnLow, warnHigh);
	}

	private static bool IsUnsuitedEnvironmentSafe(float kPa, float tempC, bool robot, bool zrilian) {
		if (robot) return tempC >= -30f && tempC <= 65f;
		if (kPa < 60f || kPa > 140f) return false;
		return zrilian ? (tempC >= -12f && tempC <= 60f) : (tempC >= 5f && tempC <= 35f);
	}

	private static SuitEnvelope GetSuitEnvelope(ISuit suit, GasMask closedEvaHelmet, bool robot) {
		if (robot) return new SuitEnvelope(400f, 600f, -40f, -80f, 70f, 110f);

		int effectiveTier = Mathf.Min(GetSuitTier(suit), GetHelmetTier(closedEvaHelmet));
		return effectiveTier switch {
			2 => new SuitEnvelope(400f, 550f, -220f, -255f, 480f, 600f),
			1 => new SuitEnvelope(260f, 360f, -180f, -230f, 240f, 320f),
			_ => new SuitEnvelope(180f, 260f, -120f, -160f, 110f, 160f)
		};
	}

	private static int GetSuitTier(ISuit suit) {
		if (suit is HARMSuit) return 2;
		if (suit is HardSuit or AdvancedSuit or InsulatedSuit or AdvancedACSuit) return 1;
		return 0;
	}

	private static int GetHelmetTier(GasMask closedEvaHelmet) {
		if (closedEvaHelmet is HarmSuitHelmet) return 2;
		if (closedEvaHelmet != null && closedEvaHelmet.PrefabHash == HardsuitHelmetHash) return 1;
		return 0;
	}

	private static void ApplyExternalStatusPill(VisorHudBuilder.HudElements ui, int suitSeverity, bool unsuitedSafe) {
		if (ui.ExternalStatusLabel == null || ui.ExternalStatusBg == null) return;

		(string text, Color bg, Color ruleCol) = ResolveStatusPillStyle(suitSeverity, unsuitedSafe);
		ui.ExternalStatusLabel.text = text;
		ui.ExternalStatusLabel.color = VisorHudBuilder.DarkInk;
		ui.ExternalStatusBg.color = bg;
		if (ui.ExternalRuleLeft != null) ui.ExternalRuleLeft.color = ruleCol;
	}

	private static (string Text, Color Bg, Color RuleCol) ResolveStatusPillStyle(int suitSeverity, bool unsuitedSafe) {
		if (suitSeverity >= 2) return ("DANGER", VisorHudBuilder.CriticalRed, VisorHudBuilder.CriticalRed);
		if (suitSeverity == 1) return ("DANGER", VisorHudBuilder.WarningOrange, VisorHudBuilder.WarningOrange);
		if (!unsuitedSafe) return ("EVA", VisorHudBuilder.AmberPrimary, VisorHudBuilder.AmberDim);
		return ("NOMINAL", UiTheme.Rgb(255, 172, 52, 0.72f), VisorHudBuilder.AmberDim);
	}
}
