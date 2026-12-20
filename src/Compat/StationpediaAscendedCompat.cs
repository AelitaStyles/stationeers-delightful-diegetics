// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using HarmonyLib;
using LaunchPadBooster.Utils;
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
	private static PropertyInfo _mechanicsPagesProp;

	private static MethodInfo _jsonGuideGetGuide;
	private static MethodInfo _jsonGuideToDeviceDescriptions;
	private static Action _jsonGuideRegisterPages;
	private static MethodInfo _jsonMechanicsGetMechanic;
	private static Action _jsonMechanicsRegisterPages;
	private static MethodInfo _survivalManualGetDescriptions;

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
		AscendedImageCache.Reset();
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
			IList list = ReadOrRegisterMechanicsPages();
			if (list == null || list.Count == 0) {
				return Array.Empty<string>();
			}
			return ExtractNonEmptyStrings(list);
		} catch (Exception ex) {
			LogErrorOnce("GetGameMechanicsPages", ex);
			return Array.Empty<string>();
		}
	}

	/// <summary>
	/// Ensures Stationpedia Ascended's JSON guides are registered even if the 2D F1 window has not been opened.
	/// </summary>
	public static void EnsureGuidesRegistered() {
		if (_guidesRegistered || !EnsureResolved() || _jsonGuideRegisterPages == null) {
			return;
		}
		try {
			_jsonGuideRegisterPages();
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
			return entry == null ? null : AscendedReflectionReader.BuildDeviceInfo(entry);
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

		string specific = AscendedReflectionReader.TryGetSpecificFieldDetail(deviceInfo, kind, name);
		if (!string.IsNullOrWhiteSpace(specific)) {
			return specific;
		}

		if (!EnsureResolved() || _genericDescriptionsProp == null) {
			return null;
		}

		try {
			object generic = _genericDescriptionsProp.GetValue(null);
			return generic == null ? null : AscendedReflectionReader.ResolveGenericFieldDetail(generic, kind, name);
		} catch (Exception ex) {
			LogErrorOnce("ResolveFieldDetail", ex);
			return null;
		}
	}

	/// <summary>
	/// Loads and caches a sprite from Stationpedia Ascended's <c>images/</c> folder.
	/// </summary>
	public static Sprite LoadImageSprite(string fileName) {
		if (!EnsureResolved()) {
			return null;
		}
		return AscendedImageCache.LoadImageSprite(fileName, LogErrorOnce);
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
		ResolveLoaderTypes();
		AscendedImageCache.ResolveImagesDirectory(modType.Assembly.Location, LogErrorOnce);

		DelightfulDiegeticsPlugin.Log?.LogInfo("Detected Stationpedia Ascended; enabling tablet reference integration.");
		return true;
	}

	/// <summary>Resolves Stationpedia Ascended's optional JSON guide, mechanics, and manual loader methods.</summary>
	private static void ResolveLoaderTypes() {
		if (SoftModCompat.TryFindType("StationpediaAscended.Data.GameMechanicsRegistry", out Type mechanicsRegistryType)) {
			_mechanicsPagesProp = AccessTools.Property(mechanicsRegistryType, "GameMechanicsPages");
		}
		if (SoftModCompat.TryFindType("StationpediaAscended.Data.JsonGuideLoader", out Type jsonGuideType)) {
			_jsonGuideGetGuide = AccessTools.Method(jsonGuideType, "GetGuide", new[] { typeof(string) });
			_jsonGuideToDeviceDescriptions = AccessTools.Method(jsonGuideType, "ToDeviceDescriptions");
			CompatUtils.TryMakeDelegate(jsonGuideType, "RegisterGuidePages", out _jsonGuideRegisterPages);
		}
		if (SoftModCompat.TryFindType("StationpediaAscended.Data.JsonMechanicsLoader", out Type jsonMechanicsType)) {
			_jsonMechanicsGetMechanic = AccessTools.Method(jsonMechanicsType, "GetMechanic", new[] { typeof(string) });
			CompatUtils.TryMakeDelegate(jsonMechanicsType, "RegisterMechanicsPages", out _jsonMechanicsRegisterPages);
		}
		if (SoftModCompat.TryFindType("StationpediaAscended.Data.SurvivalManualLoader", out Type survivalManualType)) {
			_survivalManualGetDescriptions = AccessTools.Method(survivalManualType, "GetSurvivalManualDescriptions");
		}
	}

	/// <summary>Reads mechanics pages, triggering registration first if the list is currently empty.</summary>
	private static IList ReadOrRegisterMechanicsPages() {
		IList list = _mechanicsPagesProp.GetValue(null) as IList;
		if ((list == null || list.Count == 0) && _jsonMechanicsRegisterPages != null) {
			_jsonMechanicsRegisterPages();
			list = _mechanicsPagesProp.GetValue(null) as IList;
		}
		return list;
	}

	/// <summary>Copies all non-empty string entries from a reflected list.</summary>
	private static List<string> ExtractNonEmptyStrings(IList list) {
		List<string> result = new(list.Count);
		for (int i = 0; i < list.Count; i++) {
			if (list[i] is string s && !string.IsNullOrEmpty(s)) {
				result.Add(s);
			}
		}
		return result;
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
		object fromDb = TryLookupDeviceDatabase(pageKey);
		if (fromDb != null) {
			return fromDb;
		}

		object fromGuide = TryInvokeGuideConverter(_jsonGuideGetGuide, pageKey);
		if (fromGuide != null) {
			return fromGuide;
		}

		object fromMechanic = TryInvokeGuideConverter(_jsonMechanicsGetMechanic, pageKey);
		if (fromMechanic != null) {
			return fromMechanic;
		}

		if (string.Equals(pageKey, "SurvivalManual", StringComparison.OrdinalIgnoreCase)) {
			return _survivalManualGetDescriptions?.Invoke(null, null);
		}
		return null;
	}

	/// <summary>Looks up a page key (with or without its <c>Thing</c> prefix) in the device database.</summary>
	private static object TryLookupDeviceDatabase(string pageKey) {
		if (_deviceDatabaseProp?.GetValue(null) is not IDictionary dict || dict.Count == 0) {
			return null;
		}
		object entry = AscendedReflectionReader.TryGetDictValue(dict, pageKey);
		if (entry == null && pageKey.StartsWith("Thing", StringComparison.Ordinal)) {
			entry = AscendedReflectionReader.TryGetDictValue(dict, pageKey.Substring(5));
		}
		return entry;
	}

	/// <summary>Invokes a single-argument JSON loader and converts any returned object to device descriptions.</summary>
	private static object TryInvokeGuideConverter(MethodInfo getter, string pageKey) {
		if (getter == null || _jsonGuideToDeviceDescriptions == null) {
			return null;
		}
		object raw = getter.Invoke(null, new object[] { pageKey });
		return raw == null ? null : _jsonGuideToDeviceDescriptions.Invoke(null, new[] { raw });
	}
}

/// <summary>
/// Loads and caches sprites from Stationpedia Ascended's bundled <c>images/</c> directory.
/// </summary>
internal static class AscendedImageCache {
	private static string _modImagesDir;
	private static readonly Dictionary<string, Sprite> _imageSpriteCache = new(StringComparer.OrdinalIgnoreCase);
	private static readonly List<Texture2D> _loadedTextures = new();

	/// <summary>Resolves the bundled <c>images/</c> folder alongside the Stationpedia Ascended assembly.</summary>
	public static void ResolveImagesDirectory(string assemblyLocation, Action<string, Exception> onError) {
		try {
			if (string.IsNullOrEmpty(assemblyLocation)) {
				return;
			}
			string dir = Path.GetDirectoryName(assemblyLocation);
			if (string.IsNullOrEmpty(dir)) {
				return;
			}
			string imagesDir = Path.Combine(dir, "images");
			if (Directory.Exists(imagesDir)) {
				_modImagesDir = imagesDir;
			}
		} catch (Exception ex) {
			onError?.Invoke("ResolveImagesDir", ex);
		}
	}

	/// <summary>Loads and caches a PNG sprite by filename from the bundled images folder.</summary>
	public static Sprite LoadImageSprite(string fileName, Action<string, Exception> onError) {
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(fileName) || string.IsNullOrEmpty(_modImagesDir)) {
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
			Sprite sprite = Stationeers.PrefabKit.PrefabTextureHelper.LoadPngSpriteFromFile(fullPath, cleanName);
			if (sprite != null && sprite.texture != null) {
				_loadedTextures.Add(sprite.texture);
			}
			_imageSpriteCache[cleanName] = sprite;
			return sprite;
		} catch (Exception ex) {
			onError?.Invoke($"LoadImageSprite:{cleanName}", ex);
			_imageSpriteCache[cleanName] = null;
			return null;
		}
	}

	/// <summary>Destroys cached sprites and textures on prefab clear or shutdown.</summary>
	public static void Reset() {
		foreach (Sprite sprite in _imageSpriteCache.Values.Where(s => s != null)) {
			Object.Destroy(sprite);
		}
		_imageSpriteCache.Clear();

		for (int i = 0; i < _loadedTextures.Count; i++) {
			if (_loadedTextures[i] != null) {
				Object.Destroy(_loadedTextures[i]);
			}
		}
		_loadedTextures.Clear();
	}
}

/// <summary>
/// Reflected field/property reader and model converter for Stationpedia Ascended records.
/// </summary>
internal static class AscendedReflectionReader {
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
