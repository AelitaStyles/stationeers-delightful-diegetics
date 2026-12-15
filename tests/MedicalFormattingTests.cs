// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using DelightfulDiegetics.Cartridges;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class MedicalFormattingTests {
	[Fact]
	public void PopulateInjuryEntries_ReturnsFalseWhenUninjured() {
		var entries = new List<MedicalInjuryEntry>();

		bool any = MedicalFormatting.PopulateInjuryEntries(0f, 0f, 0f, 0f, 0f, 0f, entries);

		Assert.False(any);
		Assert.Equal(6, entries.Count);
		Assert.All(entries, e => Assert.Equal(MedicalSeverity.Nominal, e.Severity));
	}

	[Fact]
	public void PopulateInjuryEntries_OrdersChannelsAndClassifiesSeverity() {
		var entries = new List<MedicalInjuryEntry>();

		bool any = MedicalFormatting.PopulateInjuryEntries(10f, 30f, 55f, 85f, 0f, 2f, entries);

		Assert.True(any);
		Assert.Equal("Brute", entries[0].Label);
		Assert.Equal(MedicalSeverity.Minor, entries[0].Severity);
		Assert.Equal("Burn", entries[1].Label);
		Assert.Equal(MedicalSeverity.Moderate, entries[1].Severity);
		Assert.Equal("Oxygen", entries[2].Label);
		Assert.Equal(MedicalSeverity.Severe, entries[2].Severity);
		Assert.Equal("Toxic", entries[3].Label);
		Assert.Equal(MedicalSeverity.Critical, entries[3].Severity);
		Assert.Equal("Radiation", entries[4].Label);
		Assert.Equal(MedicalSeverity.Nominal, entries[4].Severity);
		Assert.Equal("Stun", entries[5].Label);
		Assert.Equal(MedicalSeverity.Minor, entries[5].Severity);
	}

	[Fact]
	public void FormatPercent_ClampsAndHandlesNaN() {
		Assert.Equal("0%", MedicalFormatting.FormatPercent(-0.2f));
		Assert.Equal("75%", MedicalFormatting.FormatPercent(0.75f));
		Assert.Equal("100%", MedicalFormatting.FormatPercent(1.5f));
		Assert.Equal("-", MedicalFormatting.FormatPercent(float.NaN));
	}

	[Fact]
	public void FormatPercentUnclamped_AllowsHygieneOver100Percent() {
		Assert.Equal("0%", MedicalFormatting.FormatPercentUnclamped(-0.1f));
		Assert.Equal("100%", MedicalFormatting.FormatPercentUnclamped(1.0f));
		Assert.Equal("150%", MedicalFormatting.FormatPercentUnclamped(1.5f));
		Assert.Equal("200%", MedicalFormatting.FormatPercentUnclamped(3.0f));
		Assert.Equal("-", MedicalFormatting.FormatPercentUnclamped(float.NaN));
	}

	[Fact]
	public void PopulateInjuryEntries_IncludesOrganDamageChannelWhenProvided() {
		var entries = new List<MedicalInjuryEntry>();

		bool any = MedicalFormatting.PopulateInjuryEntries(0f, 0f, 0f, 0f, 0f, 0f, entries, organDamage: 13f, organLabel: "Lungs");

		Assert.True(any);
		Assert.Equal(7, entries.Count);
		Assert.Equal("Lungs", entries[6].Label);
		Assert.Equal("13%", entries[6].PercentText);
		Assert.Equal(MedicalSeverity.Minor, entries[6].Severity);
	}

	[Fact]
	public void FormatHeartRateBpm_AndDroidBusHz_HandleNormalAndDeadStates() {
		Assert.Equal("72 BPM", MedicalFormatting.FormatHeartRateBpm(71.8f));
		Assert.Equal("0 BPM", MedicalFormatting.FormatHeartRateBpm(0f));
		Assert.Equal("60.0 Hz", MedicalFormatting.FormatDroidBusHz(1f, isDead: false));
		Assert.Equal("55.0 Hz", MedicalFormatting.FormatDroidBusHz(0.5f, isDead: false));
		Assert.Equal("0 Hz", MedicalFormatting.FormatDroidBusHz(1f, isDead: true));
	}

	[Fact]
	public void ClassifyVitalRatio_FollowsDescendingThresholds() {
		Assert.Equal(MedicalSeverity.Nominal, MedicalFormatting.ClassifyVitalRatio(0.95f));
		Assert.Equal(MedicalSeverity.Minor, MedicalFormatting.ClassifyVitalRatio(0.55f));
		Assert.Equal(MedicalSeverity.Moderate, MedicalFormatting.ClassifyVitalRatio(0.30f));
		Assert.Equal(MedicalSeverity.Severe, MedicalFormatting.ClassifyVitalRatio(0.15f));
		Assert.Equal(MedicalSeverity.Critical, MedicalFormatting.ClassifyVitalRatio(0.05f));
	}
}
