// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Assets.Scripts;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Soft-reflection compatibility bridge for Stationpedia Ascended (<c>com.florpydorp.stationpediaascended</c>).
/// Reads enhanced device descriptions, operational details, tables, inline field descriptions,
/// game mechanics pages, and bundled images without any compile-time reference or hard dependency.
/// </summary>
internal static class StationpediaAscendedCompat {
	private static Type _modType;
	private static PropertyInfo _deviceDatabaseProp;
	private static PropertyInfo _genericDescriptionsProp;

	private static Type _mechanicsRegistryType;
	private static PropertyInfo _mechanicsPagesProp;

	private static MethodInfo _jsonGuideGetGuide;
	private static MethodInfo _jsonGuideToDeviceDescriptions;
	private static MethodInfo _jsonGuideRegisterPages;
	private static MethodInfo _jsonMechanicsGetMechanic;
	private static MethodInfo _jsonMechanicsRegisterPages;
	private static MethodInfo _survivalManualGetDescriptions;

	private static string _modImagesDir;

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
	private static readonly Dictionary<string, Sprite> _imageSpriteCache = new(StringComparer.OrdinalIgnoreCase);
	private static readonly List<Texture2D> _loadedTextures = new();
	private static readonly HashSet<string> _loggedErrors = new(StringComparer.Ordinal);
	private static readonly AssemblyProbe _assemblyProbe = new();
	private static bool _guidesRegistered;

	/// <summary>
	/// Returns <c>true</c> once Stationpedia Ascended's assembly is loaded.
	/// Never caches <c>false</c> permanently so BepInEx load order cannot break detection.
	/// </summary>
	public static bool IsInstalled => EnsureResolved();

	/// <summary>
	/// Destroys cached image sprites and textures on <see cref="Assets.Scripts.Objects.Prefab.Clear"/>.
	/// </summary>
	public static void Reset() {
		foreach (Sprite sprite in _imageSpriteCache.Values) {
			if (sprite != null) {
				Object.Destroy(sprite);
			}
		}
		_imageSpriteCache.Clear();

		for (int i = 0; i < _loadedTextures.Count; i++) {
			if (_loadedTextures[i] != null) {
				Object.Destroy(_loadedTextures[i]);
			}
		}
		_loadedTextures.Clear();
		_loggedErrors.Clear();
		_guidesRegistered = false;
	}

	/// <summary>
	/// Returns the list of Stationpedia Ascended Game Mechanics page keys, or empty if unavailable.
	/// </summary>
	public static IReadOnlyList<string> GetGameMechanicsPages() {
		if (!EnsureResolved() || _mechanicsPagesProp == null) {
			return Array.Empty<string>();
		}

		try {
			IList list = _mechanicsPagesProp.GetValue(null) as IList;
			if ((list == null || list.Count == 0) && _jsonMechanicsRegisterPages != null) {
				_jsonMechanicsRegisterPages.Invoke(null, null);
				list = _mechanicsPagesProp.GetValue(null) as IList;
			}
			if (list != null && list.Count > 0) {
				List<string> result = new(list.Count);
				for (int i = 0; i < list.Count; i++) {
					if (list[i] is string s && !string.IsNullOrEmpty(s)) {
						result.Add(s);
					}
				}
				return result;
			}
		} catch (Exception ex) {
			LogErrorOnce("GetGameMechanicsPages", ex);
		}
		return Array.Empty<string>();
	}

	/// <summary>
	/// Ensures Stationpedia Ascended's JSON guides are registered even if the 2D F1 window has not been opened.
	/// </summary>
	public static void EnsureGuidesRegistered() {
		if (_guidesRegistered || !EnsureResolved() || _jsonGuideRegisterPages == null) return;
		try {
			_jsonGuideRegisterPages.Invoke(null, null);
			_guidesRegistered = true;
		} catch (Exception ex) {
			LogErrorOnce("EnsureGuidesRegistered", ex);
		}
	}

	/// <summary>
	/// Looks up Stationpedia Ascended's documentation entry for <paramref name="pageKey"/> across
	/// its device database, JSON guides, game mechanics, and survival manual loaders.
	/// </summary>
	public static AscendedDeviceInfo GetDeviceInfo(string pageKey) {
		if (string.IsNullOrEmpty(pageKey) || !EnsureResolved()) {
			return null;
		}

		try {
			object entry = ResolveRawEntry(pageKey);
			if (entry == null) {
				return null;
			}

			EnsureDeviceDescriptionMembers(entry.GetType());

			AscendedDeviceInfo info = new() {
				DisplayName = _ddDisplayName?.GetValue(entry) as string,
				PageDescription = _ddPageDescription?.GetValue(entry) as string,
				PageDescriptionPrepend = _ddPageDescriptionPrepend?.GetValue(entry) as string,
				PageDescriptionAppend = _ddPageDescriptionAppend?.GetValue(entry) as string,
				PageImage = _ddPageImage?.GetValue(entry) as string,
				GenerateToc = _ddGenerateToc?.GetValue(entry) is bool genToc && genToc,
				TocTitle = _ddTocTitle?.GetValue(entry) as string
			};

			if (_ddOperationalDetails?.GetValue(entry) is IList detailsList) {
				for (int i = 0; i < detailsList.Count; i++) {
					AscendedOperationalDetail detail = ConvertOperationalDetail(detailsList[i]);
					if (detail != null) {
						info.OperationalDetails.Add(detail);
					}
				}
			}

			ExtractDescriptions(_ddLogicDescriptions?.GetValue(entry) as IDictionary, info.LogicDetails, FormatLogicObject);
			ExtractDescriptions(_ddSlotDescriptions?.GetValue(entry) as IDictionary, info.SlotDetails, FormatSlotObject);
			ExtractDescriptions(_ddModeDescriptions?.GetValue(entry) as IDictionary, info.ModeDetails, FormatModeObject);
			ExtractDescriptions(_ddMemoryDescriptions?.GetValue(entry) as IDictionary, info.MemoryDetails, FormatMemoryObject);
			ExtractDescriptions(_ddVersionDescriptions?.GetValue(entry) as IDictionary, info.VersionDetails, obj => GetFieldString(obj, "description"));

			return info;
		} catch (Exception ex) {
			LogErrorOnce("GetDeviceInfo", ex);
			return null;
		}
	}

	/// <summary>
	/// Resolves a readable detail block for a logic variable, slot, mode, connection, memory opcode,
	/// version, or property, preferring device-specific entries over generic fallbacks.
	/// </summary>
	public static string ResolveFieldDetail(AscendedDeviceInfo deviceInfo, AscendedFieldKind kind, string name) {
		if (string.IsNullOrEmpty(name)) {
			return null;
		}

		if (deviceInfo != null) {
			Dictionary<string, string> specificDict = kind switch {
				AscendedFieldKind.Logic => deviceInfo.LogicDetails,
				AscendedFieldKind.Slot => deviceInfo.SlotDetails,
				AscendedFieldKind.Mode => deviceInfo.ModeDetails,
				AscendedFieldKind.Memory => deviceInfo.MemoryDetails,
				AscendedFieldKind.Version => deviceInfo.VersionDetails,
				_ => null
			};
			if (specificDict != null && specificDict.TryGetValue(name, out string specific) && !string.IsNullOrWhiteSpace(specific)) {
				return specific;
			}
		}

		if (!EnsureResolved() || _genericDescriptionsProp == null) {
			return null;
		}

		try {
			object generic = _genericDescriptionsProp.GetValue(null);
			if (generic == null) {
				return null;
			}
			EnsureGenericDescriptionMembers(generic.GetType());

			return kind switch {
				AscendedFieldKind.Logic => TryGetDictValue(_gdLogic?.GetValue(generic) as IDictionary, name) as string,
				AscendedFieldKind.Slot => TryGetDictValue(_gdSlots?.GetValue(generic) as IDictionary, name) as string
					?? TryGetDictValue(_gdSlotTypes?.GetValue(generic) as IDictionary, name) as string,
				AscendedFieldKind.Mode => TryGetDictValue(_gdModes?.GetValue(generic) as IDictionary, name) as string,
				AscendedFieldKind.Version => TryGetDictValue(_gdVersions?.GetValue(generic) as IDictionary, name) as string,
				AscendedFieldKind.Connection => TryGetDictValue(_gdConnections?.GetValue(generic) as IDictionary, name) as string,
				AscendedFieldKind.Memory => FormatMemoryObject(TryGetDictValue(_gdMemory?.GetValue(generic) as IDictionary, name)),
				AscendedFieldKind.Property => FormatPropertyObject(TryGetDictValue(_gdProperties?.GetValue(generic) as IDictionary, name)),
				_ => null
			};
		} catch (Exception ex) {
			LogErrorOnce("ResolveFieldDetail", ex);
			return null;
		}
	}

	/// <summary>
	/// Loads and caches a sprite from Stationpedia Ascended's <c>images/</c> folder.
	/// </summary>
	public static Sprite LoadImageSprite(string fileName) {
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(fileName) || !EnsureResolved() || string.IsNullOrEmpty(_modImagesDir)) {
			return null;
		}

		string cleanName = Path.GetFileName(fileName.Trim());
		if (string.IsNullOrEmpty(cleanName)) {
			return null;
		}

		if (_imageSpriteCache.TryGetValue(cleanName, out Sprite cached)) {
			return cached;
		}

		string fullPath = Path.Combine(_modImagesDir, cleanName);
		if (!File.Exists(fullPath)) {
			_imageSpriteCache[cleanName] = null;
			return null;
		}

		try {
			byte[] bytes = File.ReadAllBytes(fullPath);
			Texture2D tex = new(2, 2, TextureFormat.RGBA32, false);
			if (!ImageConversion.LoadImage(tex, bytes, markNonReadable: true)) {
				Object.Destroy(tex);
				_imageSpriteCache[cleanName] = null;
				return null;
			}

			tex.wrapMode = TextureWrapMode.Clamp;
			_loadedTextures.Add(tex);
			Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
			_imageSpriteCache[cleanName] = sprite;
			return sprite;
		} catch (Exception ex) {
			LogErrorOnce($"LoadImageSprite:{cleanName}", ex);
			_imageSpriteCache[cleanName] = null;
			return null;
		}
	}

	/// <summary>
	/// Lazily locates Stationpedia Ascended's types, members, and bundled images directory via reflection.
	/// </summary>
	private static bool EnsureResolved() {
		if (_modType != null) {
			return true;
		}
		if (!_assemblyProbe.ShouldProbe()) {
			return false;
		}

		if (!SoftModCompat.TryFindType("StationpediaAscended.StationpediaAscendedMod", out Type modType)) {
			return false;
		}

		_modType = modType;
		_deviceDatabaseProp = AccessTools.Property(modType, "DeviceDatabase");
		_genericDescriptionsProp = AccessTools.Property(modType, "GenericDescriptions");

		_mechanicsRegistryType = AccessTools.TypeByName("StationpediaAscended.Data.GameMechanicsRegistry");
		if (_mechanicsRegistryType != null) {
			_mechanicsPagesProp = AccessTools.Property(_mechanicsRegistryType, "GameMechanicsPages");
		}

		Type jsonGuideType = AccessTools.TypeByName("StationpediaAscended.Data.JsonGuideLoader");
		if (jsonGuideType != null) {
			_jsonGuideGetGuide = AccessTools.Method(jsonGuideType, "GetGuide", new[] { typeof(string) });
			_jsonGuideToDeviceDescriptions = AccessTools.Method(jsonGuideType, "ToDeviceDescriptions");
			_jsonGuideRegisterPages = AccessTools.Method(jsonGuideType, "RegisterGuidePages");
		}

		Type jsonMechanicsType = AccessTools.TypeByName("StationpediaAscended.Data.JsonMechanicsLoader");
		if (jsonMechanicsType != null) {
			_jsonMechanicsGetMechanic = AccessTools.Method(jsonMechanicsType, "GetMechanic", new[] { typeof(string) });
			_jsonMechanicsRegisterPages = AccessTools.Method(jsonMechanicsType, "RegisterMechanicsPages");
		}

		Type survivalManualType = AccessTools.TypeByName("StationpediaAscended.Data.SurvivalManualLoader");
		if (survivalManualType != null) {
			_survivalManualGetDescriptions = AccessTools.Method(survivalManualType, "GetSurvivalManualDescriptions");
		}

		try {
			string location = modType.Assembly.Location;
			if (!string.IsNullOrEmpty(location)) {
				string dir = Path.GetDirectoryName(location);
				if (!string.IsNullOrEmpty(dir)) {
					string imagesDir = Path.Combine(dir, "images");
					if (Directory.Exists(imagesDir)) {
						_modImagesDir = imagesDir;
					}
				}
			}
		} catch (Exception ex) {
			LogErrorOnce("ResolveImagesDir", ex);
		}

		DelightfulDiegeticsPlugin.Log?.LogInfo("Detected Stationpedia Ascended; enabling tablet reference integration.");
		return true;
	}

	/// <summary>
	/// Logs a compatibility warning once per context key to avoid spamming the log.
	/// </summary>
	private static void LogErrorOnce(string context, Exception ex) {
		if (_loggedErrors.Add(context)) {
			DelightfulDiegeticsPlugin.Log?.LogWarning($"Stationpedia Ascended compat error in {context}: {ex.Message}");
		}
	}

	/// <summary>
	/// Finds the raw Stationpedia Ascended record for <paramref name="pageKey"/> across all loaders.
	/// </summary>
	private static object ResolveRawEntry(string pageKey) {
		if (_deviceDatabaseProp?.GetValue(null) is IDictionary dict && dict.Count > 0) {
			object entry = TryGetDictValue(dict, pageKey);
			if (entry == null && pageKey.StartsWith("Thing", StringComparison.Ordinal)) {
				entry = TryGetDictValue(dict, pageKey.Substring(5));
			}
			if (entry != null) return entry;
		}

		if (_jsonGuideGetGuide != null && _jsonGuideToDeviceDescriptions != null) {
			object guide = _jsonGuideGetGuide.Invoke(null, new object[] { pageKey });
			if (guide != null) {
				return _jsonGuideToDeviceDescriptions.Invoke(null, new[] { guide });
			}
		}

		if (_jsonMechanicsGetMechanic != null && _jsonGuideToDeviceDescriptions != null) {
			object mechanic = _jsonMechanicsGetMechanic.Invoke(null, new object[] { pageKey });
			if (mechanic != null) {
				return _jsonGuideToDeviceDescriptions.Invoke(null, new[] { mechanic });
			}
		}

		if (string.Equals(pageKey, "SurvivalManual", StringComparison.OrdinalIgnoreCase) && _survivalManualGetDescriptions != null) {
			return _survivalManualGetDescriptions.Invoke(null, null);
		}

		return null;
	}

	/// <summary>
	/// Caches reflected fields and properties for Stationpedia Ascended's device description type.
	/// </summary>
	private static void EnsureDeviceDescriptionMembers(Type t) {
		if (_ddMembersResolved) return;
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

	/// <summary>
	/// Caches reflected fields and properties for Stationpedia Ascended's operational detail type.
	/// </summary>
	private static void EnsureOperationalDetailMembers(Type t) {
		if (_odMembersResolved) return;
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

	/// <summary>
	/// Caches reflected fields for Stationpedia Ascended's generic descriptions container.
	/// </summary>
	private static void EnsureGenericDescriptionMembers(Type t) {
		if (_gdMembersResolved) return;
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

	/// <summary>
	/// Recursively converts a reflected operational detail node into an <see cref="AscendedOperationalDetail"/>.
	/// </summary>
	private static AscendedOperationalDetail ConvertOperationalDetail(object raw) {
		if (raw == null) return null;
		EnsureOperationalDetailMembers(raw.GetType());

		AscendedOperationalDetail detail = new() {
			Title = _odTitle?.GetValue(raw) as string,
			Description = _odDescription?.GetValue(raw) as string,
			Collapsible = _odCollapsible?.GetValue(raw) is not bool col || col,
			TocId = _odTocId?.GetValue(raw) as string,
			ImageFile = _odImageFile?.GetValue(raw) as string
		};

		CopyNonEmptyStrings(_odItems?.GetValue(raw) as IList, detail.Items);
		CopyNonEmptyStrings(_odSteps?.GetValue(raw) as IList, detail.Steps);

		if (_odTable?.GetValue(raw) is IList rows) {
			for (int i = 0; i < rows.Count; i++) {
				object rowObj = rows[i];
				if (rowObj == null) continue;
				_tableRowCells ??= AccessTools.Field(rowObj.GetType(), "cells");
				if (_tableRowCells?.GetValue(rowObj) is IList cells && cells.Count > 0) {
					List<string> rowCells = new(cells.Count);
					for (int c = 0; c < cells.Count; c++) {
						rowCells.Add(cells[c]?.ToString() ?? string.Empty);
					}
					detail.Table.Add(rowCells);
				}
			}
		}

		if (_odChildren?.GetValue(raw) is IList children) {
			for (int i = 0; i < children.Count; i++) {
				AscendedOperationalDetail child = ConvertOperationalDetail(children[i]);
				if (child != null) {
					detail.Children.Add(child);
				}
			}
		}

		return detail;
	}

	/// <summary>
	/// Copies all non-blank strings from <paramref name="source"/> into <paramref name="target"/>.
	/// </summary>
	private static void CopyNonEmptyStrings(IList source, List<string> target) {
		if (source == null) return;
		for (int i = 0; i < source.Count; i++) {
			if (source[i] is string s && !string.IsNullOrWhiteSpace(s)) {
				target.Add(s);
			}
		}
	}

	/// <summary>
	/// Formats each entry in <paramref name="dict"/> using <paramref name="formatter"/> and stores non-empty results.
	/// </summary>
	private static void ExtractDescriptions(IDictionary dict, Dictionary<string, string> target, Func<object, string> formatter) {
		if (dict == null) return;
		foreach (DictionaryEntry entry in dict) {
			if (entry.Key is not string key || entry.Value == null) continue;
			string formatted = formatter(entry.Value);
			if (!string.IsNullOrWhiteSpace(formatted)) {
				target[key] = formatted;
			}
		}
	}

	/// <summary>
	/// Formats a reflected logic-variable description object with its type and range.
	/// </summary>
	private static string FormatLogicObject(object obj) => FormatMeta(
		GetFieldString(obj, "description"),
		("Type", GetFieldString(obj, "dataType")),
		("Range", GetFieldString(obj, "range"))
	);

	/// <summary>
	/// Formats a reflected slot description object with its slot type.
	/// </summary>
	private static string FormatSlotObject(object obj) => FormatMeta(
		GetFieldString(obj, "description"),
		("Slot Type", GetFieldString(obj, "slotType"))
	);

	/// <summary>
	/// Formats a reflected mode description object with its numeric mode value.
	/// </summary>
	private static string FormatModeObject(object obj) => FormatMeta(
		GetFieldString(obj, "description"),
		("Value", GetFieldString(obj, "modeValue"))
	);

	/// <summary>
	/// Formats a reflected memory instruction object with its opcode, parameters, and byte layout.
	/// </summary>
	private static string FormatMemoryObject(object obj) => obj == null ? null : FormatMeta(
		GetFieldString(obj, "description"),
		("OpCode", GetFieldString(obj, "opCode")),
		("Params", GetFieldString(obj, "parameters")),
		("Layout", GetFieldString(obj, "byteLayout"))
	);

	/// <summary>
	/// Formats a reflected property description object with its type, threshold, and formula.
	/// </summary>
	private static string FormatPropertyObject(object obj) => obj == null ? null : FormatMeta(
		GetFieldString(obj, "description"),
		("Type", GetFieldString(obj, "type")),
		("Threshold", GetFieldString(obj, "threshold")),
		("Formula", GetFieldString(obj, "formula"))
	);

	/// <summary>
	/// Reads a string field from <paramref name="obj"/> using the cached reflection lookup.
	/// </summary>
	private static string GetFieldString(object obj, string fieldName) {
		if (obj == null) return null;
		(Type, string) key = (obj.GetType(), fieldName);
		if (!_fieldCache.TryGetValue(key, out FieldInfo field)) {
			field = AccessTools.Field(key.Item1, fieldName);
			_fieldCache[key] = field;
		}
		return field?.GetValue(obj) as string;
	}

	/// <summary>
	/// Looks up <paramref name="key"/> in <paramref name="dict"/>, falling back to a case-insensitive scan.
	/// </summary>
	private static object TryGetDictValue(IDictionary dict, string key) {
		if (dict == null || string.IsNullOrEmpty(key)) return null;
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

	/// <summary>
	/// Joins a primary description with any non-empty labelled metadata lines.
	/// </summary>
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
