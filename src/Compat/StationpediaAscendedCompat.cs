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
