// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Api;
using DelightfulDiegetics.Prefabs;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// Maps supported vanilla utility <see cref="Cartridge"/> types to their
/// <see cref="CartridgeScreenAdapter"/> factories. Any third-party modded cartridge is untouched.
/// </summary>
internal static class CartridgeScreenRegistry {
	private static readonly Dictionary<Type, Func<Cartridge, CartridgeScreenAdapter>> VanillaFactories = new() {
		[typeof(AtmosAnalyser)] = c => new AtmosAnalyserAdapter((AtmosAnalyser)c),
		[typeof(NetworkAnalyser)] = c => new NetworkAnalyserAdapter((NetworkAnalyser)c),
		[typeof(ConfigCartridge)] = c => new ConfigCartridgeAdapter((ConfigCartridge)c),
		[typeof(DeepMinerCartridge)] = c => new DeepMinerCartridgeAdapter((DeepMinerCartridge)c),
		[typeof(Gps)] = c => new GpsAdapter((Gps)c),
		[typeof(Tracker)] = c => new TrackerAdapter((Tracker)c),
		[typeof(AccessController)] = c => new AccessControllerAdapter((AccessController)c),
		[typeof(OreScanner)] = c => new OreScannerAdapter((OreScanner)c)
	};

	/// <summary>
	/// Attempts to create a <see cref="CartridgeScreenAdapter"/> for <paramref name="cartridge"/>.
	/// Returns <c>null</c> for unsupported or third-party cartridges.
	/// </summary>
	public static CartridgeScreenAdapter TryCreateAdapter(Cartridge cartridge) {
		if (cartridge == null) {
			return null;
		}
		if (MedicalCartridgePrefabBuilder.IsMedicalCartridge(cartridge)) {
			return new MedicalCartridgeAdapter(cartridge);
		}
		if (LinkCartridgePrefabBuilder.IsLinkCartridge(cartridge)) {
			return new LinkCartridgeAdapter(cartridge);
		}
		Type cartridgeType = cartridge.GetType();
		if (cartridgeType.Assembly != typeof(Cartridge).Assembly) {
			return DiegeticEmbedApi.TryCreateCartridgeAdapter(cartridge);
		}
		return VanillaFactories.TryGetValue(cartridgeType, out var factory) ? factory(cartridge) : null;
	}
}
