// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Tools;

/// <summary>Selector category captured while probing a device screw's <c>InteractWith</c>.</summary>
internal enum LabellerScrewKind {
	/// <summary>Logic-readable device target.</summary>
	Readable,

	/// <summary>Logic-writable device target.</summary>
	Writable,

	/// <summary>Logic-readable or logic-writable device target.</summary>
	Either,

	/// <summary>Audio input device target.</summary>
	Audio,

	/// <summary>Batch readable prefab-type target.</summary>
	ReadableType,

	/// <summary>Batch writable prefab-type target.</summary>
	WritableType
}

/// <summary>Metadata captured from a single <c>Logicable.GetNext*</c> call during a dry-run screw probe.</summary>
internal sealed class ScrewSelectorCapture {
	/// <summary>Logic unit owning the screw (excluded from its own candidate pool).</summary>
	public ILogicable Owner;

	/// <summary>Network device list supplied to the vanilla selector.</summary>
	public List<ILogicable> List;

	/// <summary>Required target CLR type.</summary>
	public Type TargetType;

	/// <summary>Selector category determining read/write/type filtering.</summary>
	public LabellerScrewKind Kind;

	/// <summary><c>true</c> when the vanilla selector natively accepts <c>null</c> to clear.</summary>
	public bool AllowNull;

	/// <summary>ReferenceId of the device currently assigned to the screw, or <c>0</c> if unset.</summary>
	public long CurrentReferenceId;

	/// <summary>Prefab hash currently assigned to a batch type screw, or <c>0</c> if unset.</summary>
	public int CurrentPrefabHash;

	/// <summary><c>true</c> when this screw selects a prefab type rather than a single device instance.</summary>
	public bool IsTypeSelector => Kind is LabellerScrewKind.ReadableType or LabellerScrewKind.WritableType;
}

/// <summary>
/// Runtime probe, routing, candidate discovery, and apply coordinator for setting logic device
/// screws with a powered handheld <see cref="Labeller"/>.
/// </summary>
internal static class LabellerScrewBridge {
	private enum Scope {
		None,
		Probe,
		Apply
	}

	private static Scope _scope;
	private static Slot _sourceSlot;
	private static ScrewSelectorCapture _capture;
	private static int _captureCount;
	private static ILogicable _selected;
	private static bool _processingSelection;
	private static long _selectionReferenceId;

	/// <summary><c>true</c> when the current server/local selection commit was accepted.</summary>
	internal static bool LastSelectionAccepted { get; private set; }

	/// <summary><c>true</c> while a screw probe or apply scope is currently executing.</summary>
	public static bool IsInScope => _scope != Scope.None;

	/// <summary><c>true</c> while executing a server/local screw selection commit.</summary>
	public static bool IsProcessingSelection => _processingSelection;

	/// <summary>Tool gate injected in place of <c>isinst Screwdriver</c> inside transpiled <c>InteractWith</c> methods.</summary>
	public static bool HasScrewdriverOrScopedLabeller(object occupant) {
		if (occupant is Screwdriver) {
			return true;
		}
		return _scope != Scope.None
			&& _sourceSlot != null
			&& ReferenceEquals(occupant, _sourceSlot.Get())
			&& occupant is Labeller;
	}

	/// <summary>Runs a dry-run <c>InteractWith</c> probe to capture the screw's candidate pool and type constraints.</summary>
	public static ScrewSelectorCapture Probe(Thing parent, Interactable interactable, Interaction interaction) {
		if (parent == null || interactable == null || interaction.SourceSlot == null) {
			return null;
		}
		Scope prevScope = _scope;
		Slot prevSlot = _sourceSlot;
		ScrewSelectorCapture prevCapture = _capture;
		int prevCount = _captureCount;
		try {
			_scope = Scope.Probe;
			_sourceSlot = interaction.SourceSlot;
			_capture = null;
			_captureCount = 0;
			parent.InteractWith(interactable, interaction, doAction: false);
			return _captureCount == 1 ? _capture : null;
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Labeller screw probe failed: {ex.Message}");
			return null;
		} finally {
			_scope = prevScope;
			_sourceSlot = prevSlot;
			_capture = prevCapture;
			_captureCount = prevCount;
		}
	}

	/// <summary>Executes <paramref name="action"/> with <paramref name="referenceId"/> bound as the active screw choice.</summary>
	public static bool ProcessSelection(long referenceId, Action action) {
		if (referenceId < 0 || _processingSelection) {
			return false;
		}
		_processingSelection = true;
		LastSelectionAccepted = false;
		_selectionReferenceId = referenceId;
		try {
			action();
			return LastSelectionAccepted;
		} finally {
			_selectionReferenceId = 0L;
			LastSelectionAccepted = false;
			_processingSelection = false;
		}
	}

	/// <summary>Applies the active <see cref="ProcessSelection"/> target (or clears when <c>0</c>) to the screw.</summary>
	public static bool ApplyPendingSelection(
		Thing parent,
		Interactable interactable,
		Interaction interaction,
		ScrewSelectorCapture capture,
		List<ILogicable> candidates,
		ref Thing.DelayedActionInstance result
	) {
		if (_selectionReferenceId == 0L) {
			return ApplyClear(parent, interactable, interaction, capture, ref result);
		}
		ILogicable chosen = FindByReferenceId(candidates, _selectionReferenceId);
		if (chosen == null) {
			result = result.Fail();
			return false;
		}
		return ApplyScopedChoice(parent, interactable, interaction, chosen, ref result);
	}

	/// <summary>Collects valid candidate devices for <paramref name="capture"/>.</summary>
	public static List<ILogicable> CollectCandidates(ScrewSelectorCapture capture) {
		List<ILogicable> list = new();
		if (capture == null || capture.List == null) {
			return list;
		}
		for (int i = 0; i < capture.List.Count; i++) {
			ILogicable item = capture.List[i];
			if (IsValidCandidate(item, capture)) {
				list.Add(item);
			}
		}
		return list;
	}

	/// <summary>Builds distance-sorted picker options from <paramref name="candidates"/> relative to <paramref name="origin"/>.</summary>
	public static List<ScrewDeviceOption> BuildPickerOptions(
		List<ILogicable> candidates,
		ScrewSelectorCapture capture,
		Vector3 origin,
		bool canClear
	) {
		List<ScrewDeviceOption> raw = new(candidates.Count);
		bool isType = capture != null && capture.IsTypeSelector;
		long currentRefId = capture != null ? capture.CurrentReferenceId : 0L;
		int currentHash = capture != null ? capture.CurrentPrefabHash : 0;

		for (int i = 0; i < candidates.Count; i++) {
			Thing thing = candidates[i].GetAsThing;
			if (thing.IsAlive()) {
				raw.Add(BuildOption(thing, isType, currentRefId, currentHash, origin));
			}
		}

		return LabellerScrewQuery.BuildSortedOptions(raw, deduplicateByPrefab: isType, canClear: canClear);
	}

	private static ScrewDeviceOption BuildOption(Thing thing, bool isType, long currentRefId, int currentHash, Vector3 origin) {
		string prefabDisplay = thing.SourcePrefab != null && !string.IsNullOrEmpty(thing.SourcePrefab.DisplayName)
			? thing.SourcePrefab.DisplayName
			: (thing.PrefabName ?? string.Empty);
		string label = isType || string.IsNullOrEmpty(thing.DisplayName) ? prefabDisplay : thing.DisplayName;
		float dist = Vector3.Distance(origin, thing.Position);
		bool isCurrent = isType
			? (currentHash != 0 && thing.PrefabHash == currentHash)
			: (currentRefId > 0L && thing.ReferenceId == currentRefId);

		return new ScrewDeviceOption(thing.ReferenceId, thing.PrefabHash, label, prefabDisplay, dist, isCurrent: isCurrent);
	}

	// --- Transpiler-routed Logicable.GetNext* entry points ---

	/// <summary>Transpiler replacement for <c>Logicable.GetNextReadable</c>.</summary>
	public static T Readable<T>(ILogicable owner, T current, List<ILogicable> list, bool forward, bool nullable = false) where T : ILogicable =>
		Route(owner, current, list, typeof(T), LabellerScrewKind.Readable, nullable, () => Logicable.GetNextReadable(owner, current, list, forward, nullable));

	/// <summary>Transpiler replacement for <c>Logicable.GetNextWritable</c>.</summary>
	public static T Writable<T>(ILogicable owner, T current, List<ILogicable> list, bool forward, bool nullable = false) where T : ILogicable =>
		Route(owner, current, list, typeof(T), LabellerScrewKind.Writable, nullable, () => Logicable.GetNextWritable(owner, current, list, forward, nullable));

	/// <summary>Transpiler replacement for <c>Logicable.GetNextReadOrWritable</c>.</summary>
	public static T Either<T>(ILogicable owner, T current, List<ILogicable> list, bool forward, bool nullable = false) where T : ILogicable =>
		Route(owner, current, list, typeof(T), LabellerScrewKind.Either, nullable, () => Logicable.GetNextReadOrWritable(owner, current, list, forward, nullable));

	/// <summary>Transpiler replacement for <c>Logicable.GetNextValidReadable</c>.</summary>
	public static T ValidReadable<T>(ILogicable owner, T current, List<ILogicable> list, bool forward, bool nullable = false) where T : ILogicable =>
		Route(owner, current, list, typeof(T), LabellerScrewKind.Readable, nullable, () => Logicable.GetNextValidReadable(owner, current, list, forward, nullable));

	/// <summary>Transpiler replacement for <c>Logicable.GetNextAudioInput</c>.</summary>
	public static T Audio<T>(ILogicable owner, T current, List<ILogicable> list, bool forward, bool nullable = false) where T : IAudioInput =>
		RouteAudio(owner, current, list, typeof(T), nullable, () => Logicable.GetNextAudioInput(owner, current, list, forward, nullable));

	/// <summary>Transpiler replacement for <c>Logicable.GetNextReadableType</c>.</summary>
	public static Device ReadableType(int currentHash, ILogicable current, List<ILogicable> list, bool forward) =>
		RouteType(currentHash, list, LabellerScrewKind.ReadableType, () => Logicable.GetNextReadableType(currentHash, current, list, forward));

	/// <summary>Transpiler replacement for <c>Logicable.GetNextWritableType</c>.</summary>
	public static Device WritableType(int currentHash, ILogicable current, List<ILogicable> list, bool forward) =>
		RouteType(currentHash, list, LabellerScrewKind.WritableType, () => Logicable.GetNextWritableType(currentHash, current, list, forward));

	private static T Route<T>(ILogicable owner, T current, List<ILogicable> list, Type type, LabellerScrewKind kind, bool nullable, Func<T> vanilla) where T : ILogicable {
		if (_scope == Scope.Probe) Capture(owner, list, type, kind, nullable, ResolveReferenceId(current), 0);
		if (_scope != Scope.Apply) return vanilla();
		return _selected is T typed ? typed : default;
	}

	private static T RouteAudio<T>(ILogicable owner, T current, List<ILogicable> list, Type type, bool nullable, Func<T> vanilla) where T : IAudioInput {
		if (_scope == Scope.Probe) Capture(owner, list, type, LabellerScrewKind.Audio, nullable, ResolveReferenceId(current), 0);
		if (_scope != Scope.Apply) return vanilla();
		return _selected is T typed ? typed : default;
	}

	private static Device RouteType(int currentHash, List<ILogicable> list, LabellerScrewKind kind, Func<Device> vanilla) {
		if (_scope == Scope.Probe) Capture(null, list, typeof(Device), kind, allowNull: false, 0L, currentHash);
		if (_scope != Scope.Apply) return vanilla();
		return _selected is Device dev ? Prefab.Find(dev.PrefabHash) as Device : null;
	}

	private static long ResolveReferenceId(object current) {
		Thing thing = current is ILogicable logicable ? logicable.GetAsThing : current as Thing;
		return thing.IsAlive() ? thing.ReferenceId : 0L;
	}

	private static void Capture(
		ILogicable owner,
		List<ILogicable> list,
		Type type,
		LabellerScrewKind kind,
		bool allowNull,
		long currentReferenceId,
		int currentPrefabHash
	) {
		_captureCount++;
		if (_captureCount == 1) {
			_capture = new ScrewSelectorCapture {
				Owner = owner,
				List = list,
				TargetType = type,
				Kind = kind,
				AllowNull = allowNull,
				CurrentReferenceId = currentReferenceId,
				CurrentPrefabHash = currentPrefabHash
			};
		}
	}

	private static bool ApplyScopedChoice(
		Thing parent,
		Interactable interactable,
		Interaction interaction,
		ILogicable chosen,
		ref Thing.DelayedActionInstance result
	) {
		Scope prevScope = _scope;
		Slot prevSlot = _sourceSlot;
		ILogicable prevSelected = _selected;
		try {
			_scope = Scope.Apply;
			_sourceSlot = interaction.SourceSlot;
			_selected = chosen;
			result = parent.InteractWith(interactable, interaction);
			LastSelectionAccepted = !result.IsDisabled;
			return false;
		} finally {
			_scope = prevScope;
			_sourceSlot = prevSlot;
			_selected = prevSelected;
		}
	}

	private static bool ApplyClear(
		Thing parent,
		Interactable interactable,
		Interaction interaction,
		ScrewSelectorCapture capture,
		ref Thing.DelayedActionInstance result
	) {
		if (!GameManager.RunSimulation) {
			result = result.Fail();
			return false;
		}
		if (capture != null && capture.AllowNull) {
			return ApplyScopedChoice(parent, interactable, interaction, chosen: null, ref result);
		}
		if (LabellerScrewClearer.TryClear(parent, interactable)) {
			LastSelectionAccepted = true;
			result = result.Succeed();
			return false;
		}
		result = result.Fail();
		return false;
	}

	private static bool IsValidCandidate(ILogicable item, ScrewSelectorCapture capture) {
		if (item == null || !item.GetAsThing.IsAlive() || item.GetAsThing.ReferenceId <= 0) {
			return false;
		}
		if (capture.Owner != null && Equals(item, capture.Owner)) {
			return false;
		}
		if (!capture.TargetType.IsInstanceOfType(item)) {
			return false;
		}
		return MatchesKind(item, capture.Kind);
	}

	private static bool MatchesKind(ILogicable device, LabellerScrewKind kind) => kind switch {
		LabellerScrewKind.Audio => device is IAudioInput && device.IsLogicReadable(),
		LabellerScrewKind.Readable or LabellerScrewKind.ReadableType => device.IsLogicReadable(),
		LabellerScrewKind.Writable or LabellerScrewKind.WritableType => device.IsLogicWritable(),
		_ => device.IsLogicReadable() || device.IsLogicWritable()
	};

	private static ILogicable FindByReferenceId(List<ILogicable> candidates, long referenceId) {
		for (int i = 0; i < candidates.Count; i++) {
			if (candidates[i].GetAsThing.IsAlive() && candidates[i].GetAsThing.ReferenceId == referenceId) {
				return candidates[i];
			}
		}
		return null;
	}
}
