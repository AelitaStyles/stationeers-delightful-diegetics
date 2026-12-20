// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;
using UnityEngine;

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

	private const string SourceCartridgeName = "CartridgeConfiguration";
	private const float LinkAccentHue = 0.52f;

	/// <summary>Stable prefab hash for <c>CartridgeLink</c>.</summary>
	public static readonly int PrefabHash = Animator.StringToHash(PrefabName);
	private static Sprite _generatedThumbnail;

	/// <summary>
	/// Returns <c>true</c> if <paramref name="cartridge"/> is an instance of <c>CartridgeLink</c>.
	/// </summary>
	public static bool IsLinkCartridge(Cartridge cartridge) =>
		cartridge != null && cartridge.PrefabHash == PrefabHash;

	/// <summary>
	/// Registers <c>CartridgeLink</c> once vanilla prefabs are available.
	/// Safe to call repeatedly before or after <see cref="Assets.Scripts.UI.InputPrefabs.PopulateList"/>.
	/// </summary>
	public static void EnsureRegistered() {
		Cartridge existing = Prefab.Find<Cartridge>(PrefabName);
		if (existing != null) {
			PrefabCloneHelper.EnsureInputPrefabsEntry(existing, _generatedThumbnail);
			return;
		}

		PrefabLocalization.RegisterThing(
			PrefabHash,
			DisplayName,
			"Mirrors a nearby printer, console, or analyser on a Tablet."
		);

		PrefabCloneHelper.CloneAndRegister<Cartridge>(
			SourceCartridgeName,
			PrefabName,
			PrefabHash,
			DisplayName,
			targetAccentHue: LinkAccentHue,
			thumbnailName: "CartridgeLink_Thumb",
			out _generatedThumbnail
		);
	}

	/// <summary>
	/// Syncs the generated thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs.PrefabReferences"/> if already populated.
	/// </summary>
	public static void SyncThumbnail() {
		PrefabCloneHelper.SyncThumbnail(PrefabHash, _generatedThumbnail);
	}

	/// <summary>
	/// Clears cached thumbnail references on <see cref="Prefab.Clear"/> or plugin shutdown.
	/// </summary>
	public static void Reset() {
		_generatedThumbnail = null;
	}
}
