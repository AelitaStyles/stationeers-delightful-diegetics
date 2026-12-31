// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>CartridgeConfiguration</c> to register <c>CartridgeLink</c>
/// with a distinct cyan-tinted accent and an alpha-cropped 3D thumbnail.
/// </summary>
internal static class LinkCartridgePrefabBuilder {
	/// <summary>Internal prefab name for the Device Link Cartridge.</summary>
	public const string PrefabName = "CartridgeLink";

	/// <summary>Player-facing display name for the Device Link Cartridge.</summary>
	public const string DisplayName = "Cartridge (Link)";

	private static readonly ClonePrefabRegistrar<Cartridge> Registrar = new(
		sourceName: "CartridgeConfiguration",
		prefabName: PrefabName,
		displayName: DisplayName,
		description: "Mirrors a nearby printer, console, or analyser on a Tablet.",
		accentHue: 0.52f,
		thumbnailName: "CartridgeLink_Thumb"
	);

	/// <summary>Stable prefab hash for <c>CartridgeLink</c>.</summary>
	public static int PrefabHash => Registrar.PrefabHash;

	/// <summary>Returns <c>true</c> if <paramref name="cartridge"/> is an instance of <c>CartridgeLink</c>.</summary>
	public static bool IsLinkCartridge(Cartridge cartridge) =>
		cartridge != null && cartridge.PrefabHash == PrefabHash;

	/// <summary>Registers <c>CartridgeLink</c> once vanilla prefabs are available.</summary>
	public static void EnsureRegistered() => Registrar.Register();

	/// <summary>Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/>.</summary>
	public static void SyncThumbnail() => Registrar.SyncThumbnail();

	/// <summary>Clears cached thumbnail references on <see cref="Assets.Scripts.Objects.Prefab.Clear"/> or shutdown.</summary>
	public static void Reset() => Registrar.Reset();
}
