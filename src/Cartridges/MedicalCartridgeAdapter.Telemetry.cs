// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using Stationeers.ModKit;
using Stationeers.SensoryKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Runtime refresh, target entity resolution, snapshot capture/rendering, and severity styling
/// for <see cref="MedicalCartridgeAdapter"/>.
/// </summary>
internal sealed partial class MedicalCartridgeAdapter {
	/// <inheritdoc />
	public override void Refresh() {
		float now = Time.unscaledTime;
		float dt = Mathf.Clamp(now - _lastTickTime, 0f, 0.1f);
		_lastTickTime = now;

		if (!_held) {
			if (now >= _nextTelemetrySampleTime) {
				_nextTelemetrySampleTime = now + TelemetrySampleIntervalSeconds;
				CaptureSnapshot();
				RenderSnapshot();
			}

			if (_ecgGraphic != null && !_showInjuriesTab && !WorldManager.IsGamePaused) {
				_ecgGraphic.Tick(dt, _liveBpm, _liveFlatline, _liveWaveMode);
			}
		}
	}

	/// <inheritdoc />
	public override bool HandleScroll(Vector2 scrollDelta) {
		if (Mathf.Abs(scrollDelta.y) < 0.01f) {
			return false;
		}
		SetTab(injuries: !_showInjuriesTab);
		return true;
	}

	/// <summary>Samples the target entity's vitals, ECG parameters, and injury breakdown into the cached snapshot.</summary>
	private void CaptureSnapshot() {
		Entity target = ResolveTargetEntity(out bool isSelf);
		if (!ThingLifetime.IsAlive(target)) {
			_snapHasTarget = false;
			_snapTargetLabel = "NO SIGNAL";
			_snapStateText = "OFFLINE";
			_snapStateSeverity = MedicalSeverity.Critical;
			_snapAnyInjuries = false;
			_snapTotalTraumaRatio = 0f;
			_snapVitals.Clear();
			_snapInjuries.Clear();
			_liveBpm = 0f;
			_liveFlatline = true;
			_liveEcgColor = ScreenTheme.VariantDanger;
			return;
		}

		_snapHasTarget = true;
		Human human = target as Human;
		bool isDroid = human != null && human.SpeciesClass == SpeciesClass.Robot;
		bool isZrilian = human != null && human.SpeciesClass == SpeciesClass.Zrilian;

		string name = !string.IsNullOrEmpty(target.DisplayName) ? target.DisplayName : "ENTITY";
		_snapTargetLabel = isSelf ? "SELF" : name.ToUpperInvariant();

		bool isDead = target.State == EntityState.Dead;
		bool isUnconscious = target.State == EntityState.Unconscious;
		_snapStateText = isDead ? "DEAD" : isUnconscious ? "UNCONSCIOUS" : string.Empty;
		_snapStateSeverity = isDead
			? MedicalSeverity.Critical
			: isUnconscious
				? MedicalSeverity.Severe
				: MedicalSeverity.Nominal;

		EntityDamageState dmg = target.DamageState as EntityDamageState;
		float traumaRatio = human != null
			? PlayerStateHelper.GetPeakOrganDamageRatio(human)
			: (dmg != null ? Mathf.Clamp01(dmg.TotalRatio) : 0f);
		float healthRatio = Mathf.Clamp01(1f - traumaRatio);
		MedicalSeverity healthSev = MedicalFormatting.ClassifyVitalRatio(healthRatio);
		_snapTotalTraumaRatio = traumaRatio;
		_snapHealthRatio = healthRatio;
		_snapHealthValue = MedicalFormatting.FormatPercent(healthRatio);
		_snapHealthBarColor = GetBarColor(healthSev);
		_snapHealthTextColor = GetSeverityColor(healthSev);

		_snapVitals.Clear();
		if (isDroid) {
			float batteryRatio = PlayerStateHelper.GetPrimaryPowerRatio(human);
			bool hasPower = PlayerStateHelper.HasPoweredSuit(human);
			float busHz = isDead || batteryRatio <= 0.001f ? 0f : 50f + batteryRatio * 10f;
			MedicalSeverity batSev = MedicalFormatting.ClassifyVitalRatio(batteryRatio);

			_liveWaveMode = EcgWaveformGraphic.WaveformMode.Robot;
			_liveFlatline = isDead || !hasPower;
			_liveBpm = _liveFlatline ? 0f : busHz * 1.4f;
			_liveEcgColor = _liveFlatline ? ScreenTheme.VariantDanger : GetEcgColor(batSev);

			_snapLeadText = "BUS CLK";
			_snapHrCaption = "BUS";
			_snapHrUnit = "Hz";
			_snapHrValue = busHz <= 0.5f ? "0" : busHz.ToString("0.0", CultureInfo.InvariantCulture);
			_snapHrColor = _liveFlatline ? ScreenTheme.VariantDanger : GetSeverityColor(batSev);
			_snapHealthCaption = "INTEGRITY";

			_snapVitals.Add(new VitalGaugeSnapshot(
				OreElementIcons.GetNamedSprite("Icon_Battery.png"),
				"BATTERY", batteryRatio, MedicalFormatting.FormatPercent(batteryRatio),
				GetBarColor(batSev)));
			_snapVitals.Add(new VitalGaugeSnapshot(
				OreElementIcons.GetNamedSprite("Icon_LogicChip.png"),
				"POWER", hasPower ? 1f : 0f, hasPower ? "ONLINE" : "EMPTY",
				hasPower ? NominalBarColor : ScreenTheme.VariantDanger));
		} else {
			float bpm = ResolveOrganicBpm(human, target, isSelf, isDead, dmg);
			float oxyRatio = ResolveOxygenRatio(target);
			float nutRatio = Mathf.Clamp01(target.NutritionRatio);
			float hydRatio = Mathf.Clamp01(target.HydrationRatio);
			float hygRatio = Mathf.Max(0f, target.HygieneRatio);
			float moodRatio = Mathf.Clamp01(target.MoodRatio);

			_liveWaveMode = isZrilian ? EcgWaveformGraphic.WaveformMode.Zrilian : EcgWaveformGraphic.WaveformMode.Human;
			_liveFlatline = isDead || bpm <= 0.5f;
			_liveBpm = _liveFlatline ? 0f : bpm;

			MedicalSeverity hrSev = _liveFlatline
				? MedicalSeverity.Critical
				: bpm > 135f
					? MedicalSeverity.Severe
					: bpm > 105f
						? MedicalSeverity.Moderate
						: MedicalSeverity.Nominal;
			_liveEcgColor = GetEcgColor(hrSev);

			_snapLeadText = isZrilian ? "ECG II - Z" : "ECG II";
			_snapHrCaption = "HR";
			_snapHrUnit = "BPM";
			_snapHrValue = _liveFlatline ? "0" : Mathf.RoundToInt(bpm).ToString(CultureInfo.InvariantCulture);
			_snapHrColor = GetSeverityColor(hrSev);
			_snapHealthCaption = "HEALTH";

			_snapVitals.Add(new VitalGaugeSnapshot(
				OreElementIcons.GetNamedSprite(isZrilian ? "Icon_ChemCH4.png" : "Icon_ChemO2.png"),
				isZrilian ? "SpCH4" : "SpO2", oxyRatio, MedicalFormatting.FormatPercent(oxyRatio),
				GetBarColor(MedicalFormatting.ClassifyVitalRatio(oxyRatio))));
			_snapVitals.Add(new VitalGaugeSnapshot(
				OreElementIcons.GetNamedSprite("Icon_Food.png"),
				"NUTRITION", nutRatio, MedicalFormatting.FormatPercent(nutRatio),
				GetBarColor(MedicalFormatting.ClassifyVitalRatio(nutRatio))));
			_snapVitals.Add(new VitalGaugeSnapshot(
				OreElementIcons.GetNamedSprite("Icon_WaterBottle.png"),
				"HYDRATION", hydRatio, MedicalFormatting.FormatPercent(hydRatio),
				GetBarColor(MedicalFormatting.ClassifyVitalRatio(hydRatio))));
			_snapVitals.Add(new VitalGaugeSnapshot(
				OreElementIcons.GetNamedSprite("Icon_Hygiene.png"),
				"HYGIENE", Mathf.Clamp01(hygRatio), MedicalFormatting.FormatPercentUnclamped(hygRatio),
				GetBarColor(MedicalFormatting.ClassifyVitalRatio(hygRatio))));
			_snapVitals.Add(new VitalGaugeSnapshot(
				MedicalMonitorIcons.GetMoodFace(moodRatio),
				"MOOD", moodRatio, MedicalFormatting.FormatPercent(moodRatio),
				GetBarColor(MedicalFormatting.ClassifyVitalRatio(moodRatio))));
		}

		float brute = dmg != null ? dmg.Brute : 0f;
		float burn = dmg != null ? dmg.Burn : 0f;
		float oxygen = dmg != null ? dmg.Oxygen : 0f;
		float toxic = dmg != null ? dmg.Toxic : 0f;
		float radiation = dmg != null ? dmg.Radiation : 0f;
		float stun = dmg != null ? dmg.Stun : 0f;

		float organDamage = 0f;
		string organLabel = null;
		if (human != null) {
			if (isDroid) {
				organLabel = "Battery";
				organDamage = PlayerStateHelper.GetDroidBatteryDamageRatio(human) * 100f;
			} else if (human.OrganLungs.IsAlive() && human.OrganLungs.DamageState != null) {
				organLabel = "Lungs";
				organDamage = Mathf.Clamp01(human.OrganLungs.DamageState.TotalRatio) * 100f;
			}
		}

		_snapAnyInjuries = MedicalFormatting.PopulateInjuryEntries(
			brute, burn, oxygen, toxic, radiation, stun, _snapInjuries, organDamage, organLabel);
	}

	/// <summary>Applies the cached snapshot to whichever tab (Vitals or Injuries) is currently visible.</summary>
	private void RenderSnapshot() {
		_targetBadge.text = _snapTargetLabel;
		bool showState = !string.IsNullOrEmpty(_snapStateText);
		_stateBadge.gameObject.SetActive(showState);
		if (showState) {
			_stateBadge.text = _snapStateText;
			_stateBadge.color = GetSeverityColor(_snapStateSeverity);
		}

		if (!_showInjuriesTab) {
			_ecgLeadLabel.text = _snapLeadText;
			_ecgLeadLabel.color = ScreenTheme.TextMuted;
			_ecgGraphic.color = _snapHasTarget ? _liveEcgColor : ScreenTheme.VariantDanger;

			_hrCaptionLabel.text = _snapHrCaption;
			_hrUnitLabel.text = _snapHrUnit;
			_hrValueLabel.text = _snapHasTarget ? _snapHrValue : "-";
			_hrValueLabel.color = _snapHasTarget ? _snapHrColor : ScreenTheme.TextMuted;

			_healthCaptionLabel.text = _snapHealthCaption;
			_healthValueLabel.text = _snapHasTarget ? _snapHealthValue : "-";
			_healthValueLabel.color = _snapHasTarget ? _snapHealthTextColor : ScreenTheme.TextMuted;
			_healthBarFill.anchorMax = new Vector2(_snapHasTarget ? _snapHealthRatio : 0f, 1f);
			_healthBarImage.color = _snapHasTarget ? _snapHealthBarColor : ScreenTheme.TextMuted;

			for (int i = 0; i < _vitalRows.Length; i++) {
				GaugeRow row = _vitalRows[i];
				if (!_snapHasTarget || i >= _snapVitals.Count) {
					row.Root.SetActive(false);
					continue;
				}
				VitalGaugeSnapshot v = _snapVitals[i];
				row.Root.SetActive(true);
				bool isNominal = v.AccentColor == NominalBarColor;
				Color textCol = isNominal ? ScreenTheme.TextPrimary : v.AccentColor;
				Color iconCol = isNominal ? ScreenTheme.TextMuted : v.AccentColor;
				bool hasIcon = v.Icon != null;
				row.IconImage.gameObject.SetActive(hasIcon);
				if (hasIcon) {
					row.IconImage.sprite = v.Icon;
					row.IconImage.color = iconCol;
				}
				row.CaptionLabel.text = v.Caption;
				row.BarFill.anchorMax = new Vector2(Mathf.Clamp01(v.Ratio), 1f);
				row.BarImage.color = v.AccentColor;
				row.ValueLabel.text = v.ValueText;
				row.ValueLabel.color = textCol;
			}
			return;
		}

		MedicalSeverity traumaSev = MedicalFormatting.ClassifyInjuryRatio(_snapTotalTraumaRatio);
		Color traumaBarCol = _snapHasTarget ? GetBarColor(traumaSev) : ScreenTheme.TextMuted;
		Color traumaTextCol = _snapHasTarget ? GetSeverityColor(traumaSev) : ScreenTheme.TextMuted;
		_traumaValueLabel.text = _snapHasTarget ? MedicalFormatting.FormatPercent(_snapTotalTraumaRatio) : "-";
		_traumaValueLabel.color = traumaTextCol;
		_traumaBarFill.anchorMax = new Vector2(_snapHasTarget ? _snapTotalTraumaRatio : 0f, 1f);
		_traumaBarImage.color = traumaBarCol;

		bool showEmpty = !_snapHasTarget || !_snapAnyInjuries;
		_noInjuriesLabel.gameObject.SetActive(showEmpty);
		if (showEmpty) {
			_noInjuriesLabel.text = _snapHasTarget ? "No injuries" : "No signal";
			_noInjuriesLabel.color = ScreenTheme.TextMuted;
		}

		for (int i = 0; i < _injuryRows.Length; i++) {
			GaugeRow row = _injuryRows[i];
			if (!_snapAnyInjuries || i >= _snapInjuries.Count || _snapInjuries[i].Severity == MedicalSeverity.Nominal) {
				row.Root.SetActive(false);
				continue;
			}
			MedicalInjuryEntry entry = _snapInjuries[i];
			row.Root.SetActive(true);
			Color barCol = GetSeverityColor(entry.Severity);
			Sprite injIcon = entry.Label == "Toxic"
				? OreElementIcons.GetNamedSprite("Icon_BareToxic.png")
				: entry.Label == "Oxygen"
					? OreElementIcons.GetNamedSprite("Icon_ChemO2.png")
					: null;
			row.IconImage.gameObject.SetActive(injIcon != null);
			if (injIcon != null) {
				row.IconImage.sprite = injIcon;
				row.IconImage.color = barCol;
			}
			row.CaptionLabel.text = entry.Label.ToUpperInvariant();
			row.ValueLabel.text = entry.PercentText;
			row.BarFill.anchorMax = new Vector2(Mathf.Clamp01(entry.Ratio), 1f);
			row.BarImage.color = barCol;
			row.ValueLabel.color = barCol;
		}
	}

	/// <summary>Toggles snapshot freeze so the player can inspect a patient's readings after looking away.</summary>
	private void ToggleHold() {
		_held = !_held;
		CartridgeUiHelpers.SetHoldState(_holdButton, _held);
		if (!_held) {
			_nextTelemetrySampleTime = 0f;
			CaptureSnapshot();
			RenderSnapshot();
		}
	}

	/// <summary>Switches between the Vitals and Injuries tabs and redraws from the cached snapshot.</summary>
	private void SetTab(bool injuries) {
		_showInjuriesTab = injuries;
		_vitalsContainer.SetActive(!injuries);
		_injuriesContainer.SetActive(injuries);
		CartridgeUiHelpers.SetSegmentedActive(_vitalsTabButton, !injuries);
		CartridgeUiHelpers.SetSegmentedActive(_injuriesTabButton, injuries);
		RenderSnapshot();
	}

	/// <summary>Returns clamped oxygen quality, falling back to oxygen damage when breathing simulation is disabled.</summary>
	private static float ResolveOxygenRatio(Entity target) {
		if (!float.IsNaN(target.OxygenQuality) && !float.IsInfinity(target.OxygenQuality)) {
			return Mathf.Clamp01(target.OxygenQuality);
		}
		// When breathing simulation is disabled (BreathingRate == 0 causes 0/0 NaN), fall back to oxygen damage.
		return target.DamageState is EntityDamageState dmg
			? Mathf.Clamp01(1f - dmg.Oxygen / 100f)
			: 1f;
	}

	/// <summary>Resolves the scanned entity under the cursor or camera ray within range, defaulting to the holder.</summary>
	private Entity ResolveTargetEntity(out bool isSelf) {
		Human holder = Cartridge?.Tablet?.RootParentHuman;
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
		Thing cursorThing = CursorManager.CursorThing;
		if (cursorThing is Entity aimed && ThingLifetime.IsAlive(aimed) && !ReferenceEquals(aimed, localHuman)) {
			if (cam == null || (aimed.transform.position - cam.transform.position).sqrMagnitude <= TargetScanRangeMeters * TargetScanRangeMeters) {
				isSelf = false;
				return aimed;
			}
		}

		if (cam != null) {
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
			if (nearestEntity != null) {
				isSelf = false;
				return nearestEntity;
			}
		}

		isSelf = true;
		return localHuman;
	}

	/// <summary>Computes live organic BPM from SensoryKit (self) or <see cref="CardiacBpmModel"/> (scanned patient).</summary>
	private static float ResolveOrganicBpm(Human human, Entity target, bool isSelf, bool isDead, EntityDamageState dmg) {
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

	/// <summary>Maps clinical <paramref name="severity"/> to danger, warning, or <paramref name="nominalColor"/>.</summary>
	private static Color ResolveSeverityColor(MedicalSeverity severity, Color nominalColor) => severity switch {
		MedicalSeverity.Critical or MedicalSeverity.Severe => ScreenTheme.VariantDanger,
		MedicalSeverity.Moderate or MedicalSeverity.Minor => ScreenTheme.VariantWarning,
		_ => nominalColor
	};

	/// <summary>Returns the gauge bar colour for <paramref name="severity"/>.</summary>
	private static Color GetBarColor(MedicalSeverity severity) => ResolveSeverityColor(severity, NominalBarColor);
	/// <summary>Returns the oscilloscope trace colour for <paramref name="severity"/>.</summary>
	private static Color GetEcgColor(MedicalSeverity severity) => ResolveSeverityColor(severity, ScreenTheme.VariantSuccess);
	/// <summary>Returns the text colour for <paramref name="severity"/>.</summary>
	private static Color GetSeverityColor(MedicalSeverity severity) => ResolveSeverityColor(severity, ScreenTheme.TextPrimary);
}
