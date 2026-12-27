// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Networking;
using DelightfulDiegetics.Tools;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Patches;

/// <summary>
/// Discovers vanilla <c>InteractWith</c> methods that invoke <c>Logicable.GetNext*</c> device
/// selectors and rewrites their tool check and selector calls for <see cref="LabellerScrewBridge"/>.
/// </summary>
internal static class LabellerScrewDiscovery {
	private static readonly MethodInfo ToolGate =
		AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.HasScrewdriverOrScopedLabeller));

	private static readonly Dictionary<string, MethodInfo> SelectorRouters = new(StringComparer.Ordinal) {
		["GetNextReadable"] = AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.Readable)),
		["GetNextWritable"] = AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.Writable)),
		["GetNextReadOrWritable"] = AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.Either)),
		["GetNextValidReadable"] = AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.ValidReadable)),
		["GetNextAudioInput"] = AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.Audio)),
		["GetNextReadableType"] = AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.ReadableType)),
		["GetNextWritableType"] = AccessTools.Method(typeof(LabellerScrewBridge), nameof(LabellerScrewBridge.WritableType))
	};

	internal static IEnumerable<MethodBase> FindTargetMethods() {
		List<MethodBase> targets = new();
		Type[] types = typeof(Thing).Assembly.GetTypes();
		for (int i = 0; i < types.Length; i++) {
			CollectTargetMethods(types[i], targets);
		}
		return targets;
	}

	internal static IEnumerable<CodeInstruction> RewriteInstructions(IEnumerable<CodeInstruction> instructions) {
		List<CodeInstruction> codes = new(instructions);
		for (int i = 0; i < codes.Count; i++) {
			CodeInstruction code = codes[i];
			if (IsScrewdriverBranchCheck(codes, i)) {
				code.opcode = OpCodes.Call;
				code.operand = ToolGate;
			} else if (TryResolveRouter(code, out MethodInfo routed)) {
				code.opcode = OpCodes.Call;
				code.operand = routed;
			}
			yield return code;
		}
	}

	private static bool IsScrewdriverBranchCheck(List<CodeInstruction> codes, int i) {
		CodeInstruction code = codes[i];
		if (code.opcode != OpCodes.Isinst || code.operand as Type != typeof(Screwdriver) || i + 1 >= codes.Count) {
			return false;
		}
		OpCode next = codes[i + 1].opcode;
		return next == OpCodes.Brfalse || next == OpCodes.Brfalse_S || next == OpCodes.Brtrue || next == OpCodes.Brtrue_S;
	}

	private static bool TryResolveRouter(CodeInstruction code, out MethodInfo routed) {
		routed = null;
		if ((code.opcode != OpCodes.Call && code.opcode != OpCodes.Callvirt)
			|| code.operand is not MethodInfo mi
			|| mi.DeclaringType != typeof(Logicable)
			|| !SelectorRouters.TryGetValue(mi.Name, out MethodInfo router)) {
			return false;
		}
		routed = mi.IsGenericMethod ? router.MakeGenericMethod(mi.GetGenericArguments()) : router;
		return true;
	}

	private static void CollectTargetMethods(Type type, List<MethodBase> targets) {
		if (!typeof(Thing).IsAssignableFrom(type)) return;
		MethodInfo[] methods = type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);
		for (int i = 0; i < methods.Length; i++) {
			if (IsSelectorInteractWith(methods[i])) {
				targets.Add(methods[i]);
			}
		}
	}

	internal static IEnumerable<MethodBase> FindHelperMethods() {
		List<MethodBase> helpers = new();
		Type[] types = typeof(Thing).Assembly.GetTypes();
		for (int i = 0; i < types.Length; i++) {
			CollectHelperMethods(types[i], helpers);
		}
		MethodInfo tryGetNext = AccessTools.Method(typeof(Logicable), "_TryGetNextLogicDevice");
		if (tryGetNext != null) {
			helpers.Add(tryGetNext);
		}
		return helpers;
	}

	private static void CollectHelperMethods(Type type, List<MethodBase> helpers) {
		if (!typeof(Thing).IsAssignableFrom(type)) return;
		List<MethodInfo> methods = AccessTools.GetDeclaredMethods(type);
		for (int i = 0; i < methods.Count; i++) {
			MethodInfo method = methods[i];
			if (!method.IsStatic && !method.IsAbstract && !method.ContainsGenericParameters
				&& !IsInteractWithSignature(method) && ContainsSelectorCall(method)) {
				helpers.Add(method);
			}
		}
	}

	private static bool IsInteractWithSignature(MethodInfo method) {
		if (method.Name != "InteractWith" || method.ReturnType != typeof(Thing.DelayedActionInstance)) {
			return false;
		}
		ParameterInfo[] p = method.GetParameters();
		return p.Length == 3
			&& p[0].ParameterType == typeof(Interactable)
			&& p[1].ParameterType == typeof(Interaction)
			&& p[2].ParameterType == typeof(bool);
	}

	private static bool IsSelectorInteractWith(MethodInfo method) =>
		!method.IsAbstract && IsInteractWithSignature(method) && ContainsSelectorCall(method);

	private static bool ContainsSelectorCall(MethodBase method) {
		try {
			foreach (KeyValuePair<OpCode, object> pair in PatchProcessor.ReadMethodBody(method)) {
				if ((pair.Key == OpCodes.Call || pair.Key == OpCodes.Callvirt)
					&& pair.Value is MethodInfo mi
					&& mi.DeclaringType == typeof(Logicable)
					&& (SelectorRouters.ContainsKey(mi.Name) || mi.Name == "_TryGetNextLogicDevice")) {
					return true;
				}
			}
		} catch (Exception ex) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Unable to inspect screw selector {method}: {ex.Message}");
		}
		return false;
	}
}

/// <summary>
/// Runtime interaction handler for Labeller screw hover prompts, Alt-clear, LCD picker opening,
/// and SP/MP selection commits. Yields automatically if <c>ImprovedLabeller</c> is installed.
/// </summary>
internal static class LabellerScrewHandler {
	private static readonly AssemblyProbe ImprovedLabellerProbe = new();
	private static bool _improvedLabellerPresent;

	internal static bool IsLocalPickerActive() =>
		!GameManager.IsBatchMode
		&& DiegeticsConfig.IsDiegeticLabellerScreenEnabled
		&& DiegeticsConfig.IsLabellerScrewPickerEnabled
		&& !IsImprovedLabellerPresent();

	internal static bool IsSupportedLabellerScrew(Interactable interactable, Interaction interaction) =>
		IsLabellerInteraction(interactable, interaction)
		&& LabellerScrewBridge.Probe(interactable.Parent, interactable, interaction) != null;

	internal static bool HandlePrefix(
		Thing instance,
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		ref Thing.DelayedActionInstance result
	) {
		if (LabellerScrewBridge.IsInScope || !IsLabellerInteraction(interactable, interaction)) {
			return true;
		}
		if (!LabellerScrewBridge.IsProcessingSelection && !IsLocalPickerActive()) {
			return true;
		}

		ScrewSelectorCapture capture = LabellerScrewBridge.Probe(instance, interactable, interaction);
		if (capture == null) {
			return true;
		}

		bool canClear = LabellerScrewClearer.CanClear(instance, interactable, capture.AllowNull);
		result = BuildPrompt(interactable, canClear);

		Labeller labeller = interaction.SourceSlot.Get<Labeller>();
		if (!ValidateLabellerPowered(labeller, ref result)) {
			return false;
		}
		if (!doAction) {
			result = result.Succeed();
			return false;
		}

		List<ILogicable> candidates = LabellerScrewBridge.CollectCandidates(capture);
		if (LabellerScrewBridge.IsProcessingSelection) {
			return LabellerScrewBridge.ApplyPendingSelection(instance, interactable, interaction, capture, candidates, ref result);
		}

		HandleLocalAction(labeller, interactable, interaction, capture, candidates, canClear);
		result = result.Succeed();
		return false;
	}

	private static bool IsImprovedLabellerPresent() {
		if (!_improvedLabellerPresent && ImprovedLabellerProbe.ShouldProbe()) {
			_improvedLabellerPresent = AccessTools.TypeByName("ImprovedLabeller") != null;
		}
		return _improvedLabellerPresent;
	}

	private static bool ValidateLabellerPowered(Labeller labeller, ref Thing.DelayedActionInstance result) {
		if (labeller == null || !labeller.OnOff) {
			result = result.Fail(GameStrings.DeviceNotOn);
			return false;
		}
		if (!labeller.IsOperable) {
			result = result.Fail(GameStrings.DeviceNoPower);
			return false;
		}
		return true;
	}

	private static void HandleLocalAction(
		Labeller labeller,
		Interactable interactable,
		Interaction interaction,
		ScrewSelectorCapture capture,
		List<ILogicable> candidates,
		bool canClear
	) {
		if (interaction.AltKey && canClear) {
			LabellerScrewCommitter.Commit(labeller, interactable, interaction, 0L);
			return;
		}

		Vector3 origin = ResolvePlayerOrigin(interaction, labeller);
		List<ScrewDeviceOption> options = LabellerScrewBridge.BuildPickerOptions(candidates, capture, origin, canClear);
		if (options.Count == 0) {
			return;
		}

		LabellerScreenController controller = LabellerScreenController.EnsureAttached(labeller);
		if (controller == null) {
			return;
		}

		string screwLabel = !string.IsNullOrEmpty(interactable.ContextualName) ? interactable.ContextualName : "DEVICE";
		controller.BeginSelectDevice(screwLabel, options, chosenId => LabellerScrewCommitter.Commit(labeller, interactable, interaction, chosenId));
	}

	private static Vector3 ResolvePlayerOrigin(Interaction interaction, Labeller labeller) {
		if (interaction.SourceThing != null) {
			return interaction.SourceThing.Position;
		}
		return Camera.main != null ? Camera.main.transform.position : labeller.Position;
	}

	private static bool IsLabellerInteraction(Interactable interactable, Interaction interaction) =>
		interactable != null
		&& interactable.Parent != null
		&& interaction.SourceThing != null
		&& interaction.DestinationThing != null
		&& interaction.SourceSlot != null
		&& Equals(interactable.Parent, interaction.DestinationThing)
		&& interaction.SourceSlot.Get() is Labeller;

	private static Thing.DelayedActionInstance BuildPrompt(Interactable interactable, bool canClear) {
		Thing.DelayedActionInstance result = new() {
			Duration = 0f,
			ActionMessage = interactable.ContextualName
		};
		result.AppendStateMessage("Set device");
		if (canClear) {
			result.ExtendedMessage = $"Hold <color=orange>{Localization.QuantityModifierKey}</color> to <color=red>clear</color>";
		}
		return result;
	}
}

/// <summary>Dispatches a chosen screw target (or clear) locally on host/SP or via <see cref="DiegeticsNetwork"/> on MP clients.</summary>
internal static class LabellerScrewCommitter {
	/// <summary>Commits <paramref name="referenceId"/> (<c>0</c> = clear) to <paramref name="interactable"/> and plays confirm audio.</summary>
	internal static void Commit(Labeller labeller, Interactable interactable, Interaction interaction, long referenceId) {
		if (interactable == null || !interactable.Parent.IsAlive() || !interaction.SourceThing.IsAlive()) {
			return;
		}
		bool ok;
		if (NetworkManager.IsClient) {
			ok = DiegeticsNetwork.SendLabellerScrewSelection(interactable, interaction, referenceId);
		} else if (GameManager.RunSimulation) {
			ok = LabellerScrewBridge.ProcessSelection(referenceId, () => OnServer.InteractWith(interactable, interaction));
		} else {
			return;
		}
		if (ok && labeller.IsAlive()) {
			labeller.PlaySound(Labeller.LabelConfirmHash);
		}
	}
}

/// <summary>
/// Harmony patch shell targeting vanilla logic screw <c>InteractWith</c> methods.
/// </summary>
[HarmonyPatch]
internal static class LabellerScrewPatches {
	[HarmonyTargetMethods]
	private static IEnumerable<MethodBase> TargetMethods() => LabellerScrewDiscovery.FindTargetMethods();

	[HarmonyPrefix]
	private static bool Prefix(
		Thing __instance,
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
#pragma warning disable Harmony003
		return LabellerScrewHandler.HandlePrefix(__instance, interactable, interaction, doAction, ref __result);
#pragma warning restore Harmony003
	}

	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
		LabellerScrewDiscovery.RewriteInstructions(instructions);
}

/// <summary>
/// Transpiles <c>Logicable._TryGetNextLogicDevice</c> (used by <c>CircuitHousing</c> <c>d0..d5</c>)
/// and any helper methods on <see cref="Thing"/> subclasses (such as <c>AudioSequencer.SetStepDevice</c>)
/// that invoke <c>Logicable.GetNext*</c> selectors.
/// </summary>
[HarmonyPatch]
internal static class LabellerScrewHelperPatches {
	[HarmonyTargetMethods]
	private static IEnumerable<MethodBase> TargetMethods() => LabellerScrewDiscovery.FindHelperMethods();

	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
		LabellerScrewDiscovery.RewriteInstructions(instructions);
}

/// <summary>
/// Intercepts client-side <see cref="NetworkClient.InteractWith"/> calls for Labeller screw clicks
/// so the local Labeller LCD picker opens instead of sending an un-intercepted screwdriver click.
/// </summary>
[HarmonyPatch]
internal static class LabellerScrewNetworkClientPatch {
	[HarmonyPatch(typeof(NetworkClient), nameof(NetworkClient.InteractWith))]
	[HarmonyPrefix]
	private static bool NetworkClientInteractWithPrefix(Interactable interactable, Interaction interaction) {
#pragma warning disable Harmony003
		if (!NetworkManager.IsClient
			|| !LabellerScrewHandler.IsLocalPickerActive()
			|| !LabellerScrewHandler.IsSupportedLabellerScrew(interactable, interaction)) {
			return true;
		}
		if (!interactable.Parent.PreventInteraction(out _, interactable, interaction)) {
			interactable.Parent.InteractWith(interactable, interaction);
		}
		return false;
#pragma warning restore Harmony003
	}
}
