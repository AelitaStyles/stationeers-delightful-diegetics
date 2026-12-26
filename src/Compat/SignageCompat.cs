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
/// Classification of a <see cref="Thing"/> targeted by the handheld Labeller when the optional
/// <c>Signage</c> mod is installed.
/// </summary>
internal enum SignageLabellerTarget {
	/// <summary>Not a Signage object; use standard Labeller rename flow.</summary>
	None,

	/// <summary>Signage icon, flag, station, strip, or picture sign/frame; yield to Signage's picker UI.</summary>
	CustomPicker,

	/// <summary>Plain 1x1 or 1x2 Signage text sign; supports 128-character multi-line editing on the Labeller LCD.</summary>
	PlainTextSign
}

/// <summary>
/// Soft-reflection compatibility bridge for the optional <c>Signage</c> mod.
/// Zero compile-time references or hard <c>BepInDependency</c>.
/// </summary>
internal static class SignageCompat {
	private static readonly AssemblyProbe _assemblyProbe = new();
	private static Type _signControllerType;
	private static Func<object, bool> _isTwoSidedDoor;
	private static PropertyInfo _isPictureSignProp;
	private static PropertyInfo _isIconSignProp;
	private static PropertyInfo _isFlagSignProp;
	private static PropertyInfo _isStationSignProp;
	private static PropertyInfo _isStripLabelProp;
	private static PropertyInfo _isDecalProp;
	private static float _lastPickerOpenTime = float.NegativeInfinity;

	private static FieldInfo _picturePickerInstanceField;
	private static FieldInfo _picturePickerRootField;
	private static FieldInfo _signPickerInstanceField;
	private static FieldInfo _signPickerRootField;
	private static FieldInfo _doorLabelInstanceField;
	private static FieldInfo _doorLabelRootField;

	private static MethodInfo _doorSideLabelsGetMethod;
	private static PropertyInfo _doorStateBackProp;
	private static PropertyInfo _doorStateFrontKindProp;
	private static PropertyInfo _doorStateBackKindProp;

	/// <summary>
	/// Classifies <paramref name="thing"/> so the diegetic Labeller yields to Signage's custom visual
	/// pickers while supporting inline monochrome LCD editing on plain Signage text signs.
	/// </summary>
	public static SignageLabellerTarget ClassifyTarget(Thing thing) {
		if (thing == null) {
			return SignageLabellerTarget.None;
		}

		EnsureResolved();
		if (IsTwoSidedDoor(thing)) {
			return SignageLabellerTarget.CustomPicker;
		}
		if (_signControllerType == null) {
			return SignageLabellerTarget.None;
		}
		if (thing is PictureFrame) {
			return SignageLabellerTarget.CustomPicker;
		}

		Component sign = thing.GetComponent(_signControllerType);
		if (sign == null) {
			return SignageLabellerTarget.None;
		}

		return IsCustomPickerSign(sign)
			? SignageLabellerTarget.CustomPicker
			: SignageLabellerTarget.PlainTextSign;
	}

	/// <summary>Returns whether <paramref name="thing"/> is a Signage two-sided door label target.</summary>
	private static bool IsTwoSidedDoor(Thing thing) {
		if (_isTwoSidedDoor == null) {
			return false;
		}
		try {
			return _isTwoSidedDoor(thing);
		} catch {
			return false;
		}
	}

	/// <summary>Returns whether <paramref name="sign"/> uses one of Signage's custom visual pickers.</summary>
	private static bool IsCustomPickerSign(Component sign) {
		return ReadBool(_isPictureSignProp, sign)
			|| ReadBool(_isIconSignProp, sign)
			|| ReadBool(_isFlagSignProp, sign)
			|| ReadBool(_isStationSignProp, sign)
			|| ReadBool(_isStripLabelProp, sign)
			|| ReadBool(_isDecalProp, sign);
	}

	/// <summary>
	/// Returns a short LCD status header (<c>"IMG LINK"</c> or <c>"SIGN LINK"</c>) while one of
	/// Signage's modal pickers is open, or <c>null</c> when none is active.
	/// </summary>
	public static string GetActivePickerLink() {
		EnsureResolved();
		if (IsModalOpen(_picturePickerInstanceField, _picturePickerRootField)) {
			_lastPickerOpenTime = Time.unscaledTime;
			return "IMG LINK";
		}
		if (IsModalOpen(_signPickerInstanceField, _signPickerRootField)
			|| IsModalOpen(_doorLabelInstanceField, _doorLabelRootField)) {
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
		if (door == null) {
			return false;
		}

		EnsureResolved();
		if (_doorSideLabelsGetMethod == null) {
			return false;
		}

		try {
			object state = _doorSideLabelsGetMethod.Invoke(null, new object[] { door });
			if (state == null) {
				return false;
			}
			int kind = ReadEnumByte(isBackSide ? _doorStateBackKindProp : _doorStateFrontKindProp, state);
			if (kind == 2) {
				isBlank = true;
				label = string.Empty;
				return true;
			}
			if (isBackSide && _doorStateBackProp?.GetValue(state) is string backText && !string.IsNullOrEmpty(backText)) {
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
		_assemblyProbe.Reset();
		_signControllerType = null;
		_isTwoSidedDoor = null;
		_isPictureSignProp = null;
		_isIconSignProp = null;
		_isFlagSignProp = null;
		_isStationSignProp = null;
		_isStripLabelProp = null;
		_isDecalProp = null;
		_lastPickerOpenTime = float.NegativeInfinity;
		_picturePickerInstanceField = null;
		_picturePickerRootField = null;
		_signPickerInstanceField = null;
		_signPickerRootField = null;
		_doorLabelInstanceField = null;
		_doorLabelRootField = null;
		_doorSideLabelsGetMethod = null;
		_doorStateBackProp = null;
		_doorStateFrontKindProp = null;
		_doorStateBackKindProp = null;
	}

	/// <summary>Lazily resolves Signage reflection handles once the Signage assembly is loaded.</summary>
	private static void EnsureResolved() {
		if (_signControllerType != null || !_assemblyProbe.ShouldProbe()) {
			return;
		}

		SoftModCompat.TryFindType("Signage.Signs.SignController", out _signControllerType);
		if (SoftModCompat.TryFindType("Signage.Doors.DoorLabelText", out Type doorLabelTextType)) {
			CompatUtils.TryMakeDelegate(doorLabelTextType, "IsTwoSided", out _isTwoSidedDoor);
		}

		if (_signControllerType != null) {
			_isPictureSignProp = AccessTools.Property(_signControllerType, "IsPictureSign");
			_isIconSignProp = AccessTools.Property(_signControllerType, "IsIconSign");
			_isFlagSignProp = AccessTools.Property(_signControllerType, "IsFlagSign");
			_isStationSignProp = AccessTools.Property(_signControllerType, "IsStationSign");
			_isStripLabelProp = AccessTools.Property(_signControllerType, "IsStripLabel");
			_isDecalProp = AccessTools.Property(_signControllerType, "IsDecal");
		}

		ResolveModalFields("Signage.UI.PicturePickerUI", out _picturePickerInstanceField, out _picturePickerRootField);
		ResolveModalFields("Signage.UI.SignPickerUI", out _signPickerInstanceField, out _signPickerRootField);
		ResolveModalFields("Signage.UI.DoorLabelUI", out _doorLabelInstanceField, out _doorLabelRootField);
		ResolveDoorSideLabels();
	}

	/// <summary>Resolves Signage's <c>DoorSideLabels.Get(Door)</c> method and <c>DoorLabelState</c> properties.</summary>
	private static void ResolveDoorSideLabels() {
		if (!SoftModCompat.TryFindType("Signage.Doors.DoorSideLabels", out Type sideLabelsType)) {
			return;
		}
		_doorSideLabelsGetMethod = AccessTools.Method(sideLabelsType, "Get", new[] { typeof(Door) });
		if (SoftModCompat.TryFindType("Signage.Doors.DoorLabelState", out Type stateType)) {
			_doorStateBackProp = AccessTools.Property(stateType, "Back");
			_doorStateFrontKindProp = AccessTools.Property(stateType, "FrontKind");
			_doorStateBackKindProp = AccessTools.Property(stateType, "BackKind");
		}
	}

	/// <summary>Reads an enum property as an integer code, returning <c>0</c> on failure.</summary>
	private static int ReadEnumByte(PropertyInfo prop, object instance) {
		if (prop == null || instance == null) {
			return 0;
		}
		object val = prop.GetValue(instance);
		return val != null ? Convert.ToInt32(val) : 0;
	}

	/// <summary>Resolves <c>_instance</c> and <c>_modalRoot</c> fields on a Signage picker modal type.</summary>
	private static void ResolveModalFields(string typeName, out FieldInfo instanceField, out FieldInfo rootField) {
		if (!SoftModCompat.TryFindType(typeName, out Type type)) {
			instanceField = null;
			rootField = null;
			return;
		}
		instanceField = AccessTools.Field(type, "_instance");
		rootField = AccessTools.Field(type, "_modalRoot");
	}

	/// <summary>Returns <c>true</c> if the reflected Signage modal's root GameObject is currently active.</summary>
	private static bool IsModalOpen(FieldInfo instanceField, FieldInfo rootField) {
		if (instanceField == null || rootField == null) {
			return false;
		}
		try {
			object instance = instanceField.GetValue(null);
			if (instance == null) {
				return false;
			}
			return rootField.GetValue(instance) is GameObject root && root != null && root.activeSelf;
		} catch {
			return false;
		}
	}

	/// <summary>Safely reads a boolean property via reflection, returning <c>false</c> on failure.</summary>
	private static bool ReadBool(PropertyInfo prop, object instance) {
		if (prop == null || instance == null) {
			return false;
		}
		try {
			return prop.GetValue(instance) is bool b && b;
		} catch {
			return false;
		}
	}
}
