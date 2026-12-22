// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using DelightfulDiegetics.Airlocks;
using Stationeers.PrefabKit;
using UnityEngine;

namespace DelightfulDiegetics.Prefabs;

/// <summary>
/// Builds and registers <c>ItemKitAirlockController</c> (Kit (Airlock Controller)) along with its
/// Standard and Advanced headless screw-terminal variants in both split (Power + Data) and
/// compact (joined Power &amp; Data) port layouts using <see cref="LogicUnitPrefabBuilder"/>.
/// </summary>
internal static class AirlockControllerKitPrefabBuilder {
	/// <summary>Prefab name of the build kit.</summary>
	public const string KitPrefabName = "ItemKitAirlockController";

	/// <summary>Prefab name of the standard headless airlock controller (separate Power + Data).</summary>
	public const string StandardPrefabName = "StructureLogicAirlockController";

	/// <summary>Prefab name of the compact standard headless airlock controller (joined Power &amp; Data).</summary>
	public const string StandardCompactPrefabName = "StructureLogicAirlockControllerCompact";

	/// <summary>Prefab name of the advanced dual-vent headless airlock controller (separate Power + Data).</summary>
	public const string AdvancedPrefabName = "StructureLogicAdvancedAirlockController";

	/// <summary>Prefab name of the compact advanced headless airlock controller (joined Power &amp; Data).</summary>
	public const string AdvancedCompactPrefabName = "StructureLogicAdvancedAirlockControllerCompact";

	private static bool _registered;
	private static MultiConstructor _kitPrefab;

	/// <summary>Ensures the kit and all four controller variants are built and registered.</summary>
	public static void EnsureRegistered() {
		if (_registered) {
			return;
		}

		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>("ItemKitLogicProcessor");
		if (sourceKit == null || Prefab.Find<Structure>("StructureLogicReader") == null) {
			return;
		}

		Structure[] variants = BuildAllVariants();
		if (variants.Length == 0) {
			return;
		}

		_kitPrefab = PrefabRegistryHelper.CloneKit(sourceKit, KitPrefabName, "Kit (Airlock Controller)");
		if (_kitPrefab == null) {
			return;
		}

		_kitPrefab.Constructables ??= new List<Structure>();
		_kitPrefab.Constructables.Clear();
		_kitPrefab.Constructables.AddRange(variants);

		PrefabLocalization.RegisterThing(
			_kitPrefab.PrefabHash,
			"Kit (Airlock Controller)",
			"Constructs a Standard or Advanced Airlock Controller in separate or joined cable layouts."
		);

		Sprite thumb = sourceKit.Thumbnail;
		if (thumb != null) {
			_kitPrefab.Thumbnail = thumb;
			_kitPrefab.Thumbnails = new[] { thumb };
		}
		PrefabRegistryHelper.RegisterCraftableDynamicThing(_kitPrefab, MachineTier.TierOne, thumb);

		_registered = true;
		DelightfulDiegeticsPlugin.Log?.LogInfo("[AirlockKit] Registered ItemKitAirlockController with Standard and Advanced (Split + Compact) logic units.");
	}

	/// <summary>Copies the rendered kit thumbnail onto <see cref="Assets.Scripts.UI.InputPrefabs"/>.</summary>
	public static void SyncThumbnail() {
		if (_kitPrefab != null) {
			PrefabRegistryHelper.SyncInputPrefabsThumbnail(_kitPrefab);
		}
	}

	/// <summary>Resets registration state on prefab teardown.</summary>
	public static void Reset() {
		_registered = false;
		_kitPrefab = null;
	}

	private static Structure[] BuildAllVariants() {
		LogicAirlockController stdSplit = BuildStandardController(
			StandardPrefabName, "Airlock Controller", LogicConnectionMode.SplitPowerAndData);
		LogicAirlockController stdCompact = BuildStandardController(
			StandardCompactPrefabName, "Airlock Controller (Compact)", LogicConnectionMode.JoinedPowerAndData);
		LogicAdvancedAirlockController advSplit = BuildAdvancedController(
			AdvancedPrefabName, "Advanced Airlock Controller", LogicConnectionMode.SplitPowerAndData);
		LogicAdvancedAirlockController advCompact = BuildAdvancedController(
			AdvancedCompactPrefabName, "Advanced Airlock Controller (Compact)", LogicConnectionMode.JoinedPowerAndData);

		if (stdSplit == null || stdCompact == null || advSplit == null || advCompact == null) {
			return System.Array.Empty<Structure>();
		}
		return new Structure[] { stdSplit, stdCompact, advSplit, advCompact };
	}

	private static LogicAirlockController BuildStandardController(
		string prefabName,
		string displayName,
		LogicConnectionMode connectionMode
	) {
		// On a +Z logic housing, +X is visual left and -X is visual right; the power switch occupies top-left (+0.137, +0.147).
		LogicUnitSpec spec = new() {
			PrefabName = prefabName,
			DisplayName = displayName,
			Description = "Controls an airlock directly from its door displays. Configure via screw terminals.",
			FaceplateTitle = "AIRLOCK",
			ConnectionMode = connectionMode,
			Screws = new[] {
				// Top edge (right of power switch)
				new LogicScrewSpec(InteractableType.Button1, "Interior Door", "D1", new Vector2(0.015f, 0.148f), screwScale: 0.82f),
				new LogicScrewSpec(InteractableType.Button2, "Exterior Door", "D2", new Vector2(-0.142f, 0.148f), screwScale: 0.82f),
				// Bottom edge (left to right)
				new LogicScrewSpec(InteractableType.Button3, "Active Vent", "VNT", new Vector2(0.144f, -0.148f), screwScale: 0.80f),
				new LogicScrewSpec(InteractableType.Button4, "Gas Sensor", "SNS", new Vector2(0.048f, -0.148f), screwScale: 0.80f),
				new LogicScrewSpec(InteractableType.Button5, "Warning Light", "LGT", new Vector2(-0.048f, -0.148f), screwScale: 0.80f),
				new LogicScrewSpec(InteractableType.Button6, "Warning Speaker", "SPK", new Vector2(-0.144f, -0.148f), screwScale: 0.80f)
			}
		};
		return LogicUnitPrefabBuilder.Build<LogicAirlockController>(spec);
	}

	private static LogicAdvancedAirlockController BuildAdvancedController(
		string prefabName,
		string displayName,
		LogicConnectionMode connectionMode
	) {
		LogicUnitSpec spec = new() {
			PrefabName = prefabName,
			DisplayName = displayName,
			Description = "Controls a dual-vent airlock with independent interior and exterior target pressures.",
			FaceplateTitle = "ADV\nAIRLOCK",
			ConnectionMode = connectionMode,
			Screws = new[] {
				// Top edge (right of power switch)
				new LogicScrewSpec(InteractableType.Button1, "Interior Door", "D1", new Vector2(0.048f, 0.148f), screwScale: 0.78f),
				new LogicScrewSpec(InteractableType.Button2, "Exterior Door", "D2", new Vector2(-0.048f, 0.148f), screwScale: 0.78f),
				new LogicScrewSpec(InteractableType.Button5, "Gas Sensor", "SNS", new Vector2(-0.144f, 0.148f), screwScale: 0.78f),
				// Left and right edges flanking the centred title
				new LogicScrewSpec(InteractableType.Button3, "Interior Vent", "V1", new Vector2(0.148f, 0.012f), screwScale: 0.78f),
				new LogicScrewSpec(InteractableType.Button4, "Exterior Vent", "V2", new Vector2(-0.148f, 0.012f), screwScale: 0.78f),
				// Bottom edge (left to right)
				new LogicScrewSpec(InteractableType.Button6, "Warning Light", "LGT", new Vector2(0.138f, -0.148f), screwScale: 0.78f),
				new LogicScrewSpec(InteractableType.Button7, "Interior Pressure", "P1", new Vector2(0.000f, -0.148f), screwScale: 0.78f),
				new LogicScrewSpec(InteractableType.Button8, "Exterior Pressure", "P2", new Vector2(-0.138f, -0.148f), screwScale: 0.78f)
			}
		};
		return LogicUnitPrefabBuilder.Build<LogicAdvancedAirlockController>(spec);
	}
}
