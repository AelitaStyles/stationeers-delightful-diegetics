// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using LaunchPadBooster.Utils;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Soft-reflection compatibility bridge for the optional <c>Signage</c> mod.
/// Zero compile-time references or hard <c>BepInDependency</c>.
/// </summary>
internal static class SignageCompat {
	private sealed class SignageHandles {
		public Type SignControllerType;
		public Func<object, bool> CheckTwoSidedDoor;
		public PropertyInfo PicturePickerIsOpenProp;
		public PropertyInfo SignageAnyModalOpenProp;
		public MethodInfo DoorSideLabelsGetMethod;
		public PropertyInfo DoorStateBackProp;
		public PropertyInfo DoorStateFrontKindProp;
		public PropertyInfo DoorStateBackKindProp;
	}

	private static readonly SoftApiBridge<SignageHandles> Bridge = new(
		"Signage.Signs.SignController",
		BindHandles
	);
	private static float _lastPickerOpenTime = float.NegativeInfinity;

	/// <summary>
	/// Returns <c>true</c> when <paramref name="thing"/> is handled by one of Signage's own
	/// Labeller modals (any sign, label, decal, picture frame, or two-sided door).
	/// </summary>
	public static bool HandlesLabellerRename(Thing thing) {
		if (thing == null || !Bridge.TryGet(out SignageHandles handles)) {
			return false;
		}
		if (IsTwoSidedDoor(handles, thing)) {
			return true;
		}
		return thing is PictureFrame || thing.GetComponent(handles.SignControllerType) != null;
	}

	/// <summary>Returns whether <paramref name="thing"/> is a Signage two-sided door label target.</summary>
	private static bool IsTwoSidedDoor(SignageHandles handles, Thing thing) {
		if (handles.CheckTwoSidedDoor == null) {
			return false;
		}
		try {
			return handles.CheckTwoSidedDoor(thing);
		} catch {
			return false;
		}
	}

	/// <summary>
	/// Returns a short LCD status header (<c>"IMG LINK"</c> or <c>"SIGN LINK"</c>) while one of
	/// Signage's modals is open, or <c>null</c> when none is active.
	/// </summary>
	public static string GetActivePickerLink() {
		if (!Bridge.TryGet(out SignageHandles handles)) {
			return null;
		}
		if (ReadStaticBool(handles.PicturePickerIsOpenProp)) {
			_lastPickerOpenTime = Time.unscaledTime;
			return "IMG LINK";
		}
		if (ReadStaticBool(handles.SignageAnyModalOpenProp)) {
			_lastPickerOpenTime = Time.unscaledTime;
			return "SIGN LINK";
		}
		return null;
	}

	/// <summary>
	/// Returns <c>true</c> while any Signage picker modal is open or within a brief grace window after
	/// it closed, preventing a Confirm/Apply click from bleeding through into <c>Labeller.Rename</c>.
	/// </summary>
	public static bool IsPickerOpenOrRecentlyClosed(float graceSeconds = 0.25f) {
		if (!string.IsNullOrEmpty(GetActivePickerLink())) {
			return true;
		}
		return (Time.unscaledTime - _lastPickerOpenTime) < graceSeconds;
	}

	/// <summary>
	/// Queries Signage's per-side <c>DoorSideLabels</c> state for <paramref name="door"/>.
	/// Returns <c>true</c> when Signage is loaded and supplied a side state; sets <paramref name="isBlank"/>
	/// when that side is explicitly configured as blank.
	/// </summary>
	public static bool TryGetDoorSideLabel(Door door, bool isBackSide, out string label, out bool isBlank) {
		label = null;
		isBlank = false;
		if (door == null || !Bridge.TryGet(out SignageHandles handles) || handles.DoorSideLabelsGetMethod == null) {
			return false;
		}

		try {
			object state = handles.DoorSideLabelsGetMethod.Invoke(null, new object[] { door });
			if (state == null) {
				return false;
			}
			int kind = ReadEnumByte(isBackSide ? handles.DoorStateBackKindProp : handles.DoorStateFrontKindProp, state);
			if (kind == 2) {
				isBlank = true;
				label = string.Empty;
				return true;
			}
			if (isBackSide && handles.DoorStateBackProp?.GetValue(state) is string backText && !string.IsNullOrEmpty(backText)) {
				label = backText;
				return true;
			}
			label = door.DisplayName;
			return true;
		} catch {
			return false;
		}
	}

	/// <summary>Clears cached reflection handles on prefab reload or plugin shutdown.</summary>
	public static void Reset() {
		Bridge.Reset();
		_lastPickerOpenTime = float.NegativeInfinity;
	}

	private static SignageHandles BindHandles(Type signControllerType) {
		Assembly asm = signControllerType.Assembly;
		SignageHandles handles = new() { SignControllerType = signControllerType };

		Type doorLabelTextType = asm.GetType("Signage.Doors.DoorLabelText", throwOnError: false);
		if (doorLabelTextType != null) {
			CompatUtils.TryMakeDelegate(doorLabelTextType, "IsTwoSided", out handles.CheckTwoSidedDoor);
		}

		Type uiKitModalBase = asm.GetType("Stationeers.UiKit.ModalWindowBase", throwOnError: false);
		handles.SignageAnyModalOpenProp = uiKitModalBase != null ? AccessTools.Property(uiKitModalBase, "IsAnyModalOpen") : null;

		Type picturePickerType = asm.GetType("Signage.UI.PicturePickerUI", throwOnError: false);
		handles.PicturePickerIsOpenProp = picturePickerType != null ? AccessTools.Property(picturePickerType, "IsOpen") : null;

		Type sideLabelsType = asm.GetType("Signage.Doors.DoorSideLabels", throwOnError: false);
		handles.DoorSideLabelsGetMethod = sideLabelsType != null ? AccessTools.Method(sideLabelsType, "Get", new[] { typeof(Door) }) : null;

		Type stateType = asm.GetType("Signage.Doors.DoorLabelState", throwOnError: false);
		if (stateType != null) {
			handles.DoorStateBackProp = AccessTools.Property(stateType, "Back");
			handles.DoorStateFrontKindProp = AccessTools.Property(stateType, "FrontKind");
			handles.DoorStateBackKindProp = AccessTools.Property(stateType, "BackKind");
		}
		return handles;
	}

	/// <summary>Reads an enum property as an integer code, returning <c>0</c> on failure.</summary>
	private static int ReadEnumByte(PropertyInfo prop, object instance) {
		if (prop == null || instance == null) {
			return 0;
		}
		object val = prop.GetValue(instance);
		return val != null ? Convert.ToInt32(val) : 0;
	}

	/// <summary>Safely reads a static boolean property via reflection, returning <c>false</c> on failure.</summary>
	private static bool ReadStaticBool(PropertyInfo prop) {
		if (prop == null) {
			return false;
		}
		try {
			return prop.GetValue(null) is bool b && b;
		} catch {
			return false;
		}
	}
}
