// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Objects.Electrical;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Clears device screw assignments on vanilla logic units whose <c>Logicable.GetNext*</c>
/// selectors do not accept <c>null</c> directly.
/// </summary>
internal static class LabellerScrewClearer {
	/// <summary>Returns <c>true</c> when <paramref name="parent"/>'s <paramref name="interactable"/> screw can be cleared.</summary>
	public static bool CanClear(Thing parent, Interactable interactable, bool allowNull) {
		if (allowNull) {
			return true;
		}
		if (parent == null || interactable == null) {
			return false;
		}
		int btn = ButtonIndex(interactable.Action);
		return CanClearLogicUnit(parent, btn)
			|| CanClearSingleButtonZeroUnit(parent, btn)
			|| LabellerScrewAudioClearer.CanClear(parent, interactable);
	}

	/// <summary>Attempts to clear the screw assignment on <paramref name="parent"/>.</summary>
	public static bool TryClear(Thing parent, Interactable interactable) {
		if (parent == null || interactable == null) {
			return false;
		}
		int btn = ButtonIndex(interactable.Action);
		return TryClearReaderOrWriter(parent, btn)
			|| TryClearProcessor(parent, btn)
			|| TryClearSlotOrReagent(parent, btn)
			|| LabellerScrewAudioClearer.TryClear(parent, interactable, btn);
	}

	private static bool CanClearLogicUnit(Thing parent, int btn) => parent switch {
		LogicWriter or LogicBatchWriter => btn == 0 || btn == 2,
		LogicBatchReader => btn == 2,
		LogicSelect => btn is 0 or 1 or 2,
		LogicUnitProcessor => btn is 0 or 1,
		_ => false
	};

	private static bool CanClearSingleButtonZeroUnit(Thing parent, int btn) =>
		btn == 0
		&& parent is LogicReader or LogicWriterSwitch or LogicSlotReader or LogicBatchSlotReader
			or ReagentReader or LogicMirror or LogicTransmitter or RocketDataUpLink;

	private static bool TryClearReaderOrWriter(Thing parent, int btn) {
		if (parent is LogicReader reader && btn == 0) {
			reader.CurrentDevice = null;
			reader.LogicType = LogicType.None;
			reader.Setting = 0.0;
			return true;
		}
		if (parent is LogicWriter writer) {
			return ClearLogicWriter(writer, btn);
		}
		if (parent is LogicWriterSwitch writerSwitch && btn == 0) {
			writerSwitch.CurrentOutput = null;
			writerSwitch.LogicType = LogicType.None;
			writerSwitch._lastSetting = 0.0;
			return true;
		}
		if (parent is LogicBatchWriter batchWriter) {
			return ClearBatchWriter(batchWriter, btn);
		}
		if (parent is LogicBatchReader batchReader && btn == 2) {
			batchReader.CurrentPrefabHash = 0;
			batchReader.LogicType = LogicType.None;
			batchReader.Setting = 0.0;
			return true;
		}
		return false;
	}

	private static bool ClearLogicWriter(LogicWriter writer, int btn) {
		if (btn == 0) {
			writer.CurrentOutput = null;
			writer.LogicType = LogicType.None;
			writer._lastSetting = 0.0;
			return true;
		}
		if (btn == 2) {
			writer.Input1 = null;
			writer._lastSetting = 0.0;
			return true;
		}
		return false;
	}

	private static bool ClearBatchWriter(LogicBatchWriter writer, int btn) {
		if (btn == 0) {
			writer.CurrentPrefabHash = 0;
			writer.LogicType = LogicType.None;
			writer._lastSetting = 0.0;
			return true;
		}
		if (btn == 2) {
			writer.Input1 = null;
			writer._lastSetting = 0.0;
			return true;
		}
		return false;
	}

	private static bool TryClearProcessor(Thing parent, int btn) {
		if (parent is LogicSelect select && btn == 2) {
			select.Input3 = null;
			select.Setting = 0.0;
			return true;
		}
		if (parent is LogicUnitProcessor proc && (btn == 0 || btn == 1)) {
			if (btn == 0) proc.Input1 = null;
			else proc.Input2 = null;
			proc.Setting = 0.0;
			return true;
		}
		return false;
	}

	private static bool TryClearSlotOrReagent(Thing parent, int btn) {
		if (btn != 0) return false;
		if (parent is LogicSlotReader slotReader) {
			slotReader.CurrentDevice = null;
			slotReader.LogicSlotType = LogicSlotType.None;
			slotReader.SlotIndex = -1;
			slotReader.Setting = 0.0;
			return true;
		}
		if (parent is LogicBatchSlotReader batchSlot) {
			batchSlot.CurrentPrefabHash = 0;
			batchSlot.LogicSlotType = LogicSlotType.None;
			batchSlot.SlotIndex = -1;
			batchSlot.Setting = 0.0;
			return true;
		}
		if (parent is ReagentReader reagent) {
			reagent.CurrentDevice = null;
			reagent.LogicReagentMode = LogicReagentMode.Contents;
			reagent.Setting = 0.0;
			return true;
		}
		return false;
	}

	/// <summary>Maps <c>Button1..Button8</c> to zero-based indices <c>0..7</c>, or <c>-1</c> otherwise.</summary>
	internal static int ButtonIndex(InteractableType action) => action switch {
		InteractableType.Button1 => 0,
		InteractableType.Button2 => 1,
		InteractableType.Button3 => 2,
		InteractableType.Button4 => 3,
		InteractableType.Button5 => 4,
		InteractableType.Button6 => 5,
		InteractableType.Button7 => 6,
		InteractableType.Button8 => 7,
		_ => -1
	};
}

/// <summary>Clears device screws on transmitters, mirrors, rocket uplinks, and audio logic units.</summary>
internal static class LabellerScrewAudioClearer {
	// Krafs.Publicizer exposes both StepUnit.OnPlayStepManual's event and backing field (CS0229),
	// so unsubscribe through the event's remove accessor with an exact MethodInfo binding.
	private static readonly MethodInfo RemovePlayStepManual = AccessTools.Method(
		typeof(AudioSequencer).GetField(nameof(AudioSequencer.StepUnits))?.FieldType.GetElementType(),
		"remove_OnPlayStepManual"
	);

	private static readonly MethodInfo AudioSequencerPlayStep =
		AccessTools.Method(typeof(AudioSequencer), nameof(AudioSequencer.PlayStep), new[] { typeof(StepData) });

	/// <summary>Returns <c>true</c> when <paramref name="parent"/> is an audio unit whose <paramref name="interactable"/> screw can be cleared.</summary>
	internal static bool CanClear(Thing parent, Interactable interactable) {
		if (parent is LfoVolume) {
			return interactable.Action == InteractableType.Button7;
		}
		if (parent is AudioSequencer seq) {
			int btn = LabellerScrewClearer.ButtonIndex(interactable.Action);
			return interactable.Action == InteractableType.Button17
				|| (btn >= 0 && seq.StepUnits != null && btn < seq.StepUnits.Length);
		}
		return false;
	}

	/// <summary>Attempts to clear a transmitter, mirror, uplink, or audio device screw.</summary>
	internal static bool TryClear(Thing parent, Interactable interactable, int btn) {
		if (parent is LogicMirror mirror && btn == 0) {
			mirror.CurrentDevice = null;
			mirror.CheckOperable();
			return true;
		}
		if (parent is LogicTransmitter transmitter && btn == 0) {
			transmitter.CurrentDevice = null;
			transmitter.Setting = 0.0;
			return true;
		}
		if (parent is RocketDataUpLink uplink && btn == 0) {
			uplink.ConnectedDataNetTransmitter = null;
			return true;
		}
		if (parent is LfoVolume lfo && interactable.Action == InteractableType.Button7) {
			lfo.AudioOutput = null;
			return true;
		}
		if (parent is AudioSequencer seq) {
			return ClearAudioSequencer(seq, interactable, btn);
		}
		return false;
	}

	private static bool ClearAudioSequencer(AudioSequencer seq, Interactable interactable, int btn) {
		if (interactable.Action == InteractableType.Button17) {
			seq.AudioOutput = null;
			return true;
		}
		if (btn < 0 || seq.StepUnits == null || btn >= seq.StepUnits.Length) {
			return false;
		}
		if (seq.StepUnits[btn] != null && RemovePlayStepManual != null && AudioSequencerPlayStep != null) {
			Type handlerType = RemovePlayStepManual.GetParameters()[0].ParameterType;
			Delegate handler = Delegate.CreateDelegate(handlerType, seq, AudioSequencerPlayStep);
			RemovePlayStepManual.Invoke(seq.StepUnits[btn], new object[] { handler });
		}
		seq.StepUnits[btn] = null;
		if (NetworkManager.IsServer) {
			seq.NetworkUpdateFlags |= 8192;
			seq._stepUnitUpdateFlags |= (byte)(1 << btn);
		}
		return true;
	}
}
