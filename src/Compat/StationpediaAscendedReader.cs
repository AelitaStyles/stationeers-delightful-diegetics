// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Reflected field/property reader and model converter for Stationpedia Ascended records.
/// </summary>
internal static class StationpediaAscendedReader {
	private static FieldInfo _ddDisplayName;
	private static FieldInfo _ddPageDescription;
	private static FieldInfo _ddPageDescriptionPrepend;
	private static FieldInfo _ddPageDescriptionAppend;
	private static FieldInfo _ddPageImage;
	private static FieldInfo _ddOperationalDetails;
	private static FieldInfo _ddLogicDescriptions;
	private static FieldInfo _ddSlotDescriptions;
	private static FieldInfo _ddModeDescriptions;
	private static FieldInfo _ddMemoryDescriptions;
	private static FieldInfo _ddVersionDescriptions;
	private static PropertyInfo _ddGenerateToc;
	private static PropertyInfo _ddTocTitle;
	private static bool _ddMembersResolved;

	private static FieldInfo _odTitle;
	private static FieldInfo _odDescription;
	private static FieldInfo _odChildren;
	private static FieldInfo _odItems;
	private static FieldInfo _odSteps;
	private static PropertyInfo _odCollapsible;
	private static PropertyInfo _odTocId;
	private static PropertyInfo _odImageFile;
	private static PropertyInfo _odTable;
	private static FieldInfo _tableRowCells;
	private static bool _odMembersResolved;

	private static FieldInfo _gdLogic;
	private static FieldInfo _gdSlots;
	private static FieldInfo _gdSlotTypes;
	private static FieldInfo _gdModes;
	private static FieldInfo _gdVersions;
	private static FieldInfo _gdConnections;
	private static FieldInfo _gdMemory;
	private static FieldInfo _gdProperties;
	private static bool _gdMembersResolved;

	private static readonly Dictionary<(Type, string), FieldInfo> _fieldCache = new();

	/// <summary>Converts a reflected Stationpedia Ascended entry into an <see cref="AscendedDeviceInfo"/>.</summary>
	public static AscendedDeviceInfo BuildDeviceInfo(object entry) {
		EnsureDeviceDescriptionMembers(entry.GetType());

		AscendedDeviceInfo info = new() {
			DisplayName = ReadString(_ddDisplayName, entry),
			PageDescription = ReadString(_ddPageDescription, entry),
			PageDescriptionPrepend = ReadString(_ddPageDescriptionPrepend, entry),
			PageDescriptionAppend = ReadString(_ddPageDescriptionAppend, entry),
			PageImage = ReadString(_ddPageImage, entry),
			GenerateToc = ReadBool(_ddGenerateToc, entry, defaultValue: false),
			TocTitle = ReadString(_ddTocTitle, entry)
		};

		PopulateOperationalDetails(entry, info.OperationalDetails);
		PopulateFieldDescriptions(entry, info);
		return info;
	}

	/// <summary>Looks up a device-specific detail string for <paramref name="kind"/> and <paramref name="name"/>.</summary>
	public static string TryGetSpecificFieldDetail(AscendedDeviceInfo deviceInfo, AscendedFieldKind kind, string name) {
		if (deviceInfo == null) {
			return null;
		}
		Dictionary<string, string> specificDict = kind switch {
			AscendedFieldKind.Logic => deviceInfo.LogicDetails,
			AscendedFieldKind.Slot => deviceInfo.SlotDetails,
			AscendedFieldKind.Mode => deviceInfo.ModeDetails,
			AscendedFieldKind.Memory => deviceInfo.MemoryDetails,
			AscendedFieldKind.Version => deviceInfo.VersionDetails,
			_ => null
		};
		if (specificDict != null && specificDict.TryGetValue(name, out string specific)) {
			return specific;
		}
		return null;
	}

	/// <summary>Looks up a generic fallback detail string from Stationpedia Ascended's generic descriptions container.</summary>
	public static string ResolveGenericFieldDetail(object generic, AscendedFieldKind kind, string name) {
		EnsureGenericDescriptionMembers(generic.GetType());

		return kind switch {
			AscendedFieldKind.Logic => LookupGenericString(_gdLogic, generic, name),
			AscendedFieldKind.Slot => LookupGenericString(_gdSlots, generic, name)
				?? LookupGenericString(_gdSlotTypes, generic, name),
			AscendedFieldKind.Mode => LookupGenericString(_gdModes, generic, name),
			AscendedFieldKind.Version => LookupGenericString(_gdVersions, generic, name),
			AscendedFieldKind.Connection => LookupGenericString(_gdConnections, generic, name),
			AscendedFieldKind.Memory => FormatMemoryObject(LookupGenericValue(_gdMemory, generic, name)),
			AscendedFieldKind.Property => FormatPropertyObject(LookupGenericValue(_gdProperties, generic, name)),
			_ => null
		};
	}

	/// <summary>Looks up <paramref name="key"/> in <paramref name="dict"/>, falling back to a case-insensitive scan.</summary>
	public static object TryGetDictValue(IDictionary dict, string key) {
		if (dict == null || string.IsNullOrEmpty(key)) {
			return null;
		}
		if (dict.Contains(key)) {
			return dict[key];
		}
		foreach (DictionaryEntry entry in dict) {
			if (entry.Key is string k && string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) {
				return entry.Value;
			}
		}
		return null;
	}

	/// <summary>Populates operational detail nodes from the reflected entry.</summary>
	private static void PopulateOperationalDetails(object entry, List<AscendedOperationalDetail> target) {
		if (ReadValue(_ddOperationalDetails, entry) is not IList detailsList) {
			return;
		}
		for (int i = 0; i < detailsList.Count; i++) {
			AscendedOperationalDetail detail = ConvertOperationalDetail(detailsList[i]);
			if (detail != null) {
				target.Add(detail);
			}
		}
	}

	/// <summary>Populates device-specific logic, slot, mode, memory, and version descriptions.</summary>
	private static void PopulateFieldDescriptions(object entry, AscendedDeviceInfo info) {
		ExtractDescriptions(ReadValue(_ddLogicDescriptions, entry) as IDictionary, info.LogicDetails, FormatLogicObject);
		ExtractDescriptions(ReadValue(_ddSlotDescriptions, entry) as IDictionary, info.SlotDetails, FormatSlotObject);
		ExtractDescriptions(ReadValue(_ddModeDescriptions, entry) as IDictionary, info.ModeDetails, FormatModeObject);
		ExtractDescriptions(ReadValue(_ddMemoryDescriptions, entry) as IDictionary, info.MemoryDetails, FormatMemoryObject);
		ExtractDescriptions(ReadValue(_ddVersionDescriptions, entry) as IDictionary, info.VersionDetails, obj => GetFieldString(obj, "description"));
	}

	/// <summary>Recursively converts a reflected operational detail node into an <see cref="AscendedOperationalDetail"/>.</summary>
	private static AscendedOperationalDetail ConvertOperationalDetail(object raw) {
		if (raw == null) {
			return null;
		}
		EnsureOperationalDetailMembers(raw.GetType());

		AscendedOperationalDetail detail = new() {
			Title = ReadString(_odTitle, raw),
			Description = ReadString(_odDescription, raw),
			Collapsible = ReadBool(_odCollapsible, raw, defaultValue: true),
			TocId = ReadString(_odTocId, raw),
			ImageFile = ReadString(_odImageFile, raw)
		};

		CopyNonEmptyStrings(ReadValue(_odItems, raw) as IList, detail.Items);
		CopyNonEmptyStrings(ReadValue(_odSteps, raw) as IList, detail.Steps);
		CopyTableRows(ReadValue(_odTable, raw) as IList, detail.Table);
		CopyChildDetails(ReadValue(_odChildren, raw) as IList, detail.Children);
		return detail;
	}

	/// <summary>Copies reflected table rows into <paramref name="target"/>.</summary>
	private static void CopyTableRows(IList rows, List<List<string>> target) {
		if (rows == null) {
			return;
		}
		for (int i = 0; i < rows.Count; i++) {
			if (TryConvertTableRow(rows[i], out List<string> converted)) {
				target.Add(converted);
			}
		}
	}

	/// <summary>Converts a single reflected table row object into a list of cell strings.</summary>
	private static bool TryConvertTableRow(object rowObj, out List<string> rowCells) {
		rowCells = null;
		if (rowObj == null) {
			return false;
		}
		_tableRowCells ??= AccessTools.Field(rowObj.GetType(), "cells");
		if (ReadValue(_tableRowCells, rowObj) is not IList cells || cells.Count == 0) {
			return false;
		}
		rowCells = new List<string>(cells.Count);
		for (int c = 0; c < cells.Count; c++) {
			rowCells.Add(cells[c]?.ToString() ?? string.Empty);
		}
		return true;
	}

	/// <summary>Recursively converts reflected child detail entries into <paramref name="target"/>.</summary>
	private static void CopyChildDetails(IList children, List<AscendedOperationalDetail> target) {
		if (children == null) {
			return;
		}
		for (int i = 0; i < children.Count; i++) {
			AscendedOperationalDetail child = ConvertOperationalDetail(children[i]);
			if (child != null) {
				target.Add(child);
			}
		}
	}

	/// <summary>Caches reflected fields and properties for Stationpedia Ascended's device description type.</summary>
	private static void EnsureDeviceDescriptionMembers(Type t) {
		if (_ddMembersResolved) {
			return;
		}
		_ddDisplayName = AccessTools.Field(t, "displayName");
		_ddPageDescription = AccessTools.Field(t, "pageDescription");
		_ddPageDescriptionPrepend = AccessTools.Field(t, "pageDescriptionPrepend");
		_ddPageDescriptionAppend = AccessTools.Field(t, "pageDescriptionAppend");
		_ddPageImage = AccessTools.Field(t, "pageImage");
		_ddOperationalDetails = AccessTools.Field(t, "operationalDetails");
		_ddLogicDescriptions = AccessTools.Field(t, "logicDescriptions");
		_ddSlotDescriptions = AccessTools.Field(t, "slotDescriptions");
		_ddModeDescriptions = AccessTools.Field(t, "modeDescriptions");
		_ddMemoryDescriptions = AccessTools.Field(t, "memoryDescriptions");
		_ddVersionDescriptions = AccessTools.Field(t, "versionDescriptions");
		_ddGenerateToc = AccessTools.Property(t, "generateToc");
		_ddTocTitle = AccessTools.Property(t, "tocTitle");
		_ddMembersResolved = true;
	}

	/// <summary>Caches reflected fields and properties for Stationpedia Ascended's operational detail type.</summary>
	private static void EnsureOperationalDetailMembers(Type t) {
		if (_odMembersResolved) {
			return;
		}
		_odTitle = AccessTools.Field(t, "title");
		_odDescription = AccessTools.Field(t, "description");
		_odChildren = AccessTools.Field(t, "children");
		_odItems = AccessTools.Field(t, "items");
		_odSteps = AccessTools.Field(t, "steps");
		_odCollapsible = AccessTools.Property(t, "collapsible");
		_odTocId = AccessTools.Property(t, "tocId");
		_odImageFile = AccessTools.Property(t, "imageFile");
		_odTable = AccessTools.Property(t, "table");
		_odMembersResolved = true;
	}

	/// <summary>Caches reflected fields for Stationpedia Ascended's generic descriptions container.</summary>
	private static void EnsureGenericDescriptionMembers(Type t) {
		if (_gdMembersResolved) {
			return;
		}
		_gdLogic = AccessTools.Field(t, "logic");
		_gdSlots = AccessTools.Field(t, "slots");
		_gdSlotTypes = AccessTools.Field(t, "slotTypes");
		_gdModes = AccessTools.Field(t, "modes");
		_gdVersions = AccessTools.Field(t, "versions");
		_gdConnections = AccessTools.Field(t, "connections");
		_gdMemory = AccessTools.Field(t, "memory");
		_gdProperties = AccessTools.Field(t, "properties");
		_gdMembersResolved = true;
	}

	/// <summary>Reads a reflected field value if the field handle is non-null.</summary>
	private static object ReadValue(FieldInfo field, object target) => field?.GetValue(target);

	/// <summary>Reads a reflected property value if the property handle is non-null.</summary>
	private static object ReadValue(PropertyInfo prop, object target) => prop?.GetValue(target);

	/// <summary>Reads a string from a reflected field.</summary>
	private static string ReadString(FieldInfo field, object target) => ReadValue(field, target) as string;

	/// <summary>Reads a string from a reflected property.</summary>
	private static string ReadString(PropertyInfo prop, object target) => ReadValue(prop, target) as string;

	/// <summary>Reads a boolean from a reflected property, returning <paramref name="defaultValue"/> if absent.</summary>
	private static bool ReadBool(PropertyInfo prop, object target, bool defaultValue) {
		return ReadValue(prop, target) is bool value ? value : defaultValue;
	}

	/// <summary>Looks up a value in a reflected generic dictionary field.</summary>
	private static object LookupGenericValue(FieldInfo dictField, object generic, string name) {
		return TryGetDictValue(ReadValue(dictField, generic) as IDictionary, name);
	}

	/// <summary>Looks up a string in a reflected generic dictionary field.</summary>
	private static string LookupGenericString(FieldInfo dictField, object generic, string name) {
		return LookupGenericValue(dictField, generic, name) as string;
	}

	/// <summary>Copies all non-blank strings from <paramref name="source"/> into <paramref name="target"/>.</summary>
	private static void CopyNonEmptyStrings(IList source, List<string> target) {
		if (source == null) {
			return;
		}
		for (int i = 0; i < source.Count; i++) {
			if (source[i] is string s && !string.IsNullOrWhiteSpace(s)) {
				target.Add(s);
			}
		}
	}

	/// <summary>Formats each entry in <paramref name="dict"/> using <paramref name="formatter"/> and stores non-empty results.</summary>
	private static void ExtractDescriptions(IDictionary dict, Dictionary<string, string> target, Func<object, string> formatter) {
		if (dict == null) {
			return;
		}
		foreach (DictionaryEntry entry in dict) {
			if (entry.Key is not string key || entry.Value == null) {
				continue;
			}
			string formatted = formatter(entry.Value);
			if (!string.IsNullOrWhiteSpace(formatted)) {
				target[key] = formatted;
			}
		}
	}

	/// <summary>Formats a reflected logic-variable description object with its type and range.</summary>
	private static string FormatLogicObject(object obj) => FormatMeta(
		GetFieldString(obj, "description"),
		("Type", GetFieldString(obj, "dataType")),
		("Range", GetFieldString(obj, "range"))
	);

	/// <summary>Formats a reflected slot description object with its slot type.</summary>
	private static string FormatSlotObject(object obj) => FormatMeta(
		GetFieldString(obj, "description"),
		("Slot Type", GetFieldString(obj, "slotType"))
	);

	/// <summary>Formats a reflected mode description object with its numeric mode value.</summary>
	private static string FormatModeObject(object obj) => FormatMeta(
		GetFieldString(obj, "description"),
		("Value", GetFieldString(obj, "modeValue"))
	);

	/// <summary>Formats a reflected memory instruction object with its opcode, parameters, and byte layout.</summary>
	private static string FormatMemoryObject(object obj) => obj == null ? null : FormatMeta(
		GetFieldString(obj, "description"),
		("OpCode", GetFieldString(obj, "opCode")),
		("Params", GetFieldString(obj, "parameters")),
		("Layout", GetFieldString(obj, "byteLayout"))
	);

	/// <summary>Formats a reflected property description object with its type, threshold, and formula.</summary>
	private static string FormatPropertyObject(object obj) => obj == null ? null : FormatMeta(
		GetFieldString(obj, "description"),
		("Type", GetFieldString(obj, "type")),
		("Threshold", GetFieldString(obj, "threshold")),
		("Formula", GetFieldString(obj, "formula"))
	);

	/// <summary>Reads a string field from <paramref name="obj"/> using the cached reflection lookup.</summary>
	private static string GetFieldString(object obj, string fieldName) {
		if (obj == null) {
			return null;
		}
		(Type, string) key = (obj.GetType(), fieldName);
		if (!_fieldCache.TryGetValue(key, out FieldInfo field)) {
			field = AccessTools.Field(key.Item1, fieldName);
			_fieldCache[key] = field;
		}
		return field?.GetValue(obj) as string;
	}

	/// <summary>Joins a primary description with any non-empty labelled metadata lines.</summary>
	private static string FormatMeta(string description, params (string label, string value)[] extras) {
		List<string> parts = new();
		if (!string.IsNullOrWhiteSpace(description)) {
			parts.Add(description.Trim());
		}
		for (int i = 0; i < extras.Length; i++) {
			if (!string.IsNullOrWhiteSpace(extras[i].value)) {
				parts.Add($"{extras[i].label}: {extras[i].value.Trim()}");
			}
		}
		return parts.Count > 0 ? string.Join("\n", parts) : null;
	}
}
