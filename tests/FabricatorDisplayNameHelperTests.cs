// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Fabricators;
using Xunit;

namespace DelightfulDiegetics.Tests;

/// <summary>
/// Unit tests for <see cref="FabricatorDisplayNameHelper"/> missing-localisation fallback formatting.
/// </summary>
public sealed class FabricatorDisplayNameHelperTests {
	/// <summary>Verifies that already-localised names are returned untouched.</summary>
	[Fact]
	public void ResolveDisplayName_PreservesValidLocalisedName() {
		Assert.Equal("Kit (Autolathe)", FabricatorDisplayNameHelper.ResolveDisplayName("Kit (Autolathe)", "ItemKitAutolathe"));
	}

	/// <summary>Verifies that modded items returning a vanilla string-ID sentinel are humanised.</summary>
	[Theory]
	[InlineData("<N:EN:ItemKitLaunchSilo>", "ItemKitLaunchSilo", "Kit (Launch Silo)")]
	[InlineData("<N:EN:ItemKitLaunchSilo>", "", "Kit (Launch Silo)")]
	[InlineData("<N:DE:ItemPowerToolMk2>", "ItemPowerToolMk2", "Power Tool Mk 2")]
	[InlineData("<D:EN:StructurePipeValve>", "StructurePipeValve", "Pipe Valve")]
	[InlineData("N:EN:KitSolarPanel", "KitSolarPanel", "Kit (Solar Panel)")]
	public void ResolveDisplayName_HumanisesMissingLocalisationSentinels(string raw, string prefab, string expected) {
		Assert.Equal(expected, FabricatorDisplayNameHelper.ResolveDisplayName(raw, prefab));
	}
}
