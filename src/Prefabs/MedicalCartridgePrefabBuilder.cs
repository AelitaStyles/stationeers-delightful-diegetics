// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;
using UnityEngine;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Clones vanilla <c>CartridgeConfiguration</c> to register <c>CartridgeMedical</c>
/// with the default circuitboard texture and an alpha-cropped 3D thumbnail.
/// </summary>
internal static class MedicalCartridgePrefabBuilder {
	/// <summary>Internal prefab name for the Medical Cartridge.</summary>
	public const string PrefabName = "CartridgeMedical";

	/// <summary>Player-facing display name for the Medical Cartridge.</summary>
	public const string DisplayName = "Cartridge (Medical)";

	private const string SourceCartridgeName = "CartridgeConfiguration";

	/// <summary>Stable prefab hash for <c>CartridgeMedical</c>.</summary>
	public static readonly int PrefabHash = Animator.StringToHash(PrefabName);
	private static Sprite _generatedThumbnail;

	/// <summary>
	/// Returns <c>true</c> if <paramref name="cartridge"/> is an instance of <c>CartridgeMedical</c>.
	/// </summary>
	public static bool IsMedicalCartridge(Cartridge cartridge) =>
		cartridge != null && cartridge.PrefabHash == PrefabHash;

	/// <summary>
	/// Registers <c>CartridgeMedical</c> once vanilla prefabs are available.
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
			"Displays vital signs and injuries for yourself or a nearby Stationeer on a Tablet."
		);

		PrefabCloneHelper.CloneAndRegister<Cartridge>(
			SourceCartridgeName,
			PrefabName,
			PrefabHash,
			DisplayName,
			targetAccentHue: null,
			thumbnailName: "CartridgeMedical_Thumb",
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
