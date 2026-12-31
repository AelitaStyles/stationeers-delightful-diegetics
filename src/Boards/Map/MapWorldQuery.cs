// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using Trading;
using UI.Motherboard;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>Snapshot of one active trackable beacon for map marker and sidebar rendering.</summary>
internal readonly struct MapBeaconEntry {
	/// <summary>Unique reference ID of the beacon.</summary>
	public readonly long Id;
	/// <summary>Display name shown on the map and in the sidebar list.</summary>
	public readonly string Name;
	/// <summary>World position of the beacon.</summary>
	public readonly Vector3 Position;
	/// <summary>Colour used for the beacon marker.</summary>
	public readonly Color Color;

	/// <summary>Creates a snapshot of a beacon.</summary>
	public MapBeaconEntry(long id, string name, Vector3 position, Color color) {
		Id = id;
		Name = name;
		Position = position;
		Color = color;
	}
}

/// <summary>
/// World-state queries for <see cref="MapMotherboardAdapter"/>: fog coverage sampling,
/// sector region/deep-minable inspection, and active beacon discovery.
/// </summary>
internal static class MapWorldQuery {
	/// <summary>Computes revealed planetary fraction (<c>0..1</c>) from vanilla's 64x64 fog mask texture.</summary>
	public static float SampleCoverage01(Texture2D maskTex) {
		if (maskTex == null) {
			return 0f;
		}
		int revealed = 0;
		const int size = MapMotherboardPanel.MASK_TEX_SIZE;
		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				if (maskTex.GetPixel(x, y).a < 0.5f) {
					revealed++;
				}
			}
		}
		return revealed / (float)(size * size);
	}

	/// <summary>Returns <c>true</c> if the normalised map coordinate (<c>-1..+1</c>) has been scanned.</summary>
	public static bool IsSectorRevealed(MapMotherboardPanel panel, Vector2 pinNorm) {
		if (panel?._maskTexture == null) {
			return false;
		}
		int maskX = ToMaskCoord(pinNorm.x);
		int maskY = ToMaskCoord(pinNorm.y);
		return panel.ReadMask(maskX, maskY).a < 0.5f;
	}

	/// <summary>Queries geographic region name and deep-minable deposit summary at the given world XZ coordinate.</summary>
	public static void QuerySectorDetails(int worldX, int worldZ, StringBuilder sb, out string regionName, out string resourcesText) {
		regionName = ResolveRegionName(worldX, worldZ);

		sb.Clear();
		List<DeepMinablesGenerationData> deepData = WorldSetting.Current?.Data?.DeepMinablesData;
		if (deepData != null) {
			EvaluablePosition evalPos = new(worldX, 0f, worldZ);
			for (int i = 0; i < deepData.Count; i++) {
				if (deepData[i].Evaluate(evalPos)) {
					deepData[i].ReagentAction.ToolTip(sb, 0);
				}
			}
		}
		resourcesText = sb.Length > 0 ? sb.ToString().Trim() : "No deposits";
	}

	/// <summary>Looks up the named geographic region at a world XZ position, falling back to a generic label.</summary>
	private static string ResolveRegionName(int worldX, int worldZ) {
		GeographicRegionData geoData = WorldSetting.Current?.Data?.GeographicRegionData;
		if (geoData != null && RegionManager.TryGetRegionAtWorldPosition(geoData.RegionSet, new Vector3(worldX, 0f, worldZ), out var region)) {
			return region.Name;
		}
		return "Charted sector";
	}

	/// <summary>Collects all powered, alive beacons into <paramref name="dest"/> and builds a change-detection signature.</summary>
	public static string CollectActiveBeacons(List<MapBeaconEntry> dest, StringBuilder sigSb) {
		dest.Clear();
		sigSb.Clear();
		foreach (ITrackable trackable in ITrackable.Trackables) {
			if (TryCreateBeaconEntry(trackable, out MapBeaconEntry entry)) {
				dest.Add(entry);
				sigSb.Append(entry.Id).Append(':').Append(entry.Name).Append(';');
			}
		}
		return sigSb.ToString();
	}

	/// <summary>Builds a beacon entry from either a handheld or a fixed beacon, if the trackable is one.</summary>
	private static bool TryCreateBeaconEntry(ITrackable trackable, out MapBeaconEntry entry) {
		if (TryFromHandheldBeacon(trackable, out entry)) {
			return true;
		}
		return TryFromFixedBeacon(trackable, out entry);
	}

	/// <summary>Builds an entry from a powered, switched-on, unheld handheld beacon.</summary>
	private static bool TryFromHandheldBeacon(ITrackable trackable, out MapBeaconEntry entry) {
		if (trackable is Beacon { ParentSlot: null, OnOff: true, Powered: true } beacon && beacon.IsAlive()) {
			entry = new MapBeaconEntry(
				beacon.ReferenceId,
				beacon.DisplayName ?? "Beacon",
				beacon.Transform.position,
				beacon.CustomColor?.Color ?? ScreenTheme.VariantSuccess
			);
			return true;
		}
		entry = default;
		return false;
	}

	/// <summary>Builds an entry from a powered, switched-on fixed beacon.</summary>
	private static bool TryFromFixedBeacon(ITrackable trackable, out MapBeaconEntry entry) {
		if (trackable is FixedBeacon { OnOff: true, Powered: true } fixedBeacon && fixedBeacon.IsAlive()) {
			entry = new MapBeaconEntry(
				fixedBeacon.ReferenceId,
				fixedBeacon.DisplayName ?? "Beacon",
				fixedBeacon.Transform.position,
				fixedBeacon.CustomColor?.Color ?? ScreenTheme.VariantSuccess
			);
			return true;
		}
		entry = default;
		return false;
	}

	/// <summary>Converts a normalised map coordinate into a clamped index within the fog mask texture.</summary>
	private static int ToMaskCoord(float norm) =>
		Mathf.Clamp(Mathf.RoundToInt((norm * 0.5f + 0.5f) * MapMotherboardPanel.MASK_TEX_SIZE), 0, MapMotherboardPanel.MASK_TEX_SIZE - 1);
}

/// <summary>Coordinate projection and vanilla overlay toggle helpers for <see cref="MapMotherboardAdapter"/>.</summary>
internal static class MapBoardControlHelper {
	/// <summary>Returns the world position of the console housing <paramref name="board"/> if available.</summary>
	public static bool TryGetConsoleWorldPos(Assets.Scripts.Objects.Motherboards.MapMotherboard board, out Vector3 pos) {
		Thing hostThing = board?.ParentComputer?.AsThing();
		if (hostThing != null && hostThing.Transform != null) {
			pos = hostThing.Transform.position;
			return true;
		}
		pos = Vector3.zero;
		return false;
	}

	/// <summary>Converts a world XZ position to clamped normalised map coordinates (<c>-1..+1</c>).</summary>
	public static Vector2 WorldToNormalised(Vector3 worldPos) {
		float worldOffset = Mathf.Max(1f, VoxelConstants.Offset);
		return new Vector2(
			Mathf.Clamp(worldPos.x / worldOffset, -1f, 1f),
			Mathf.Clamp(worldPos.z / worldOffset, -1f, 1f)
		);
	}

	/// <summary>Converts normalised map coordinates (<c>-1..+1</c>) into rounded world XZ coordinates.</summary>
	public static (int WorldX, int WorldZ) NormalisedToWorldXZ(float normX, float normZ) {
		float halfWorld = VoxelConstants.Size * 0.5f;
		return (Mathf.RoundToInt(normX * halfWorld), Mathf.RoundToInt(normZ * halfWorld));
	}

	/// <summary>Toggles vanilla's deep minables overlay on <paramref name="board"/>.</summary>
	public static bool TryToggleDeepMinables(Assets.Scripts.Objects.Motherboards.MapMotherboard board) {
		MapMotherboardPanel panel = board?._panel;
		if (panel?.DeepMinablesToggle == null) {
			return false;
		}
		panel.DeepMinablesToggle.Set(!panel.DeepMinablesToggle.On);
		panel.ToggleDeepMinables();
		return true;
	}

	/// <summary>Sets vanilla's trackables overlay toggle on <paramref name="board"/>.</summary>
	public static bool TrySetTrackables(Assets.Scripts.Objects.Motherboards.MapMotherboard board, bool enabled) {
		MapMotherboardPanel panel = board?._panel;
		if (panel?.TrackablesToggle == null) {
			return false;
		}
		panel.TrackablesToggle.Set(enabled);
		panel.UpdateTrackables();
		return true;
	}

	/// <summary>Positions and styles a pooled beacon marker dot on the planetary map.</summary>
	public static void UpdateBeaconMarker(GameObject marker, MapBeaconEntry entry, float halfSide, float worldOffset, float invScale) {
		marker.SetActive(true);
		RectTransform rt = marker.GetComponent<RectTransform>();
		rt.anchoredPosition = new Vector2((entry.Position.x / worldOffset) * halfSide, (entry.Position.z / worldOffset) * halfSide);
		rt.localScale = Vector3.one * invScale;

		Image dot = marker.GetComponent<Image>();
		if (dot != null) {
			dot.color = entry.Color;
		}
		TextMeshProUGUI lbl = marker.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null && lbl.text != entry.Name) {
			lbl.text = entry.Name;
		}
	}

	/// <summary>Converts a pointer drag event into a local viewport pan delta.</summary>
	public static bool TryComputePanDelta(RectTransform viewport, PointerEventData eventData, out Vector2 delta) {
		delta = Vector2.zero;
		if (viewport == null) {
			return false;
		}
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position, cam, out Vector2 curr)
			&& RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position - eventData.delta, cam, out Vector2 prev)) {
			delta = curr - prev;
			return true;
		}
		return false;
	}

	/// <summary>Converts a pointer click on the planetary map into normalised (<c>-1..+1</c>) coordinates.</summary>
	public static bool TryClickToNormalised(RectTransform mapTransform, PointerEventData eventData, out float normX, out float normZ) {
		normX = 0f;
		normZ = 0f;
		if (mapTransform == null) {
			return false;
		}
		Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : CameraController.CurrentCamera;
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapTransform, eventData.position, cam, out Vector2 localPoint)) {
			return false;
		}
		Rect r = mapTransform.rect;
		if (r.width <= 1f || r.height <= 1f) {
			return false;
		}
		normX = Mathf.Clamp(localPoint.x / (r.width * 0.5f), -1f, 1f);
		normZ = Mathf.Clamp(localPoint.y / (r.height * 0.5f), -1f, 1f);
		return true;
	}
}
