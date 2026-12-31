// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Render-ready status snapshot for one trackable beacon row.</summary>
internal readonly struct TrackerBeaconItem {
	public readonly int Index;
	public readonly string Name;
	public readonly bool Selected;
	public readonly bool IsSelf;
	public readonly bool Offline;

	public TrackerBeaconItem(int index, string name, bool selected, bool isSelf, bool offline) {
		Index = index;
		Name = name;
		Selected = selected;
		IsSelf = isSelf;
		Offline = offline;
	}
}

/// <summary>
/// UIKit screen adapter for vanilla <see cref="Tracker"/> Tablet Cartridges.
/// Uses a two-column landscape layout: circular bearing radar on the left, and a
/// Target / Beacons tabbed selector panel with clickable beacon picking on the right.
/// </summary>
internal sealed class TrackerAdapter : CartridgeScreenAdapter {
	private readonly Tracker _tracker;
	private readonly List<TrackerBeaconItem> _beaconItems = new();

	private TrackerView _view;
	private bool _showBeaconsTab;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public TrackerAdapter(Tracker cartridge) : base(cartridge) {
		_tracker = cartridge;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.08f;

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		_view = new TrackerView(
			content,
			onSelectTab: SetTab,
			onPrev: () => _tracker?.OnTabletScrollDown(),
			onNext: () => _tracker?.OnTabletScrollUp(),
			onSelectBeacon: SelectBeacon
		);
		ScrollView = _view.ScrollRect;
		_view.UpdateTabVisuals(_showBeaconsTab);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_tracker == null || _view == null) {
			return;
		}

		Vector3 pos = _tracker.Transform != null ? _tracker.Transform.position : _tracker.Position;
		_view.SetPositionAndRegion(pos, CartridgeUiHelpers.ResolveRegionName(pos, "None"));

		List<ITrackable> trackables = ITrackable.Trackables;
		int count = trackables != null ? trackables.Count : 0;
		Thing tracked = _tracker.CurrentlyTracked;

		if (_showBeaconsTab) {
			BuildBeaconItems(trackables, tracked, _beaconItems);
			_view.RenderBeaconList(_beaconItems);
		}

		if (count == 0 || tracked == null) {
			_view.ShowNoBeacons();
			return;
		}

		RefreshTrackedTarget(tracked, count);
	}

	/// <inheritdoc />
	public override void Cleanup() {
		_view?.Cleanup();
	}

	private void RefreshTrackedTarget(Thing tracked, int count) {
		string title = (tracked.TrackableName ?? tracked.DisplayName ?? "BEACON").ToUpperInvariant();
		int displayIndex = Mathf.Clamp(_tracker.CurrentIndex + 1, 1, count);
		_view.SetHeader(title, displayIndex, count);

		bool isSelf = IsLocalPlayerBeacon(tracked);
		bool offline = !isSelf && tracked.HasPowerState && !tracked.Powered;
		if (isSelf || offline || _tracker.RootParent == null || tracked.RootParent == null) {
			_view.ShowInactiveTarget(isSelf, offline);
			return;
		}

		Vector3 selfPos = _tracker.RootParent.ThingTransformPosition;
		Vector3 targetPos = tracked.RootParent.ThingTransformPosition;
		float distance = Vector3.Distance(targetPos, selfPos);
		Vector3 delta = targetPos - selfPos;
		Vector3 forward = ResolveForwardDirection(_tracker.RootParent);
		float targetAngle = Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg;
		float facingAngle = Mathf.Atan2(forward.z, forward.x) * Mathf.Rad2Deg;

		_view.ShowLockedTarget(CartridgeFormatting.FormatDistanceMetres(distance), targetAngle - facingAngle);
	}

	private static void BuildBeaconItems(List<ITrackable> trackables, Thing activeTracked, List<TrackerBeaconItem> output) {
		output.Clear();
		if (trackables == null) {
			return;
		}

		for (int i = 0; i < trackables.Count; i++) {
			if (trackables[i] is not Thing thing) {
				continue;
			}
			bool isSelf = IsLocalPlayerBeacon(thing);
			bool offline = !isSelf && thing.HasPowerState && !thing.Powered;
			output.Add(new TrackerBeaconItem(
				i,
				thing.TrackableName ?? thing.DisplayName ?? "Beacon",
				thing == activeTracked,
				isSelf,
				offline
			));
		}
	}

	private static bool IsLocalPlayerBeacon(Thing thing) =>
		InventoryManager.Instance != null && thing == InventoryManager.ParentBrain;

	private static Vector3 ResolveForwardDirection(Thing rootParent) {
		if (rootParent is Entity entity) {
			return entity.EntityForward;
		}
		return rootParent.ThingTransform != null ? rootParent.ThingTransform.forward : Vector3.forward;
	}

	private void SelectBeacon(int index) {
		List<ITrackable> trackables = ITrackable.Trackables;
		if (_tracker == null || trackables == null || index < 0 || index >= trackables.Count) {
			return;
		}
		_tracker.CurrentIndex = index;
		_tracker.Redraw();
		if (_tracker.Tablet != null && _tracker.Tablet.OnOff && _tracker.Tablet.Powered) {
			_tracker.Tablet.PlaySound(Tablet.ScrollUpHash);
		}
		Refresh();
	}

	private void SetTab(bool showBeacons) {
		_showBeaconsTab = showBeacons;
		_view.UpdateTabVisuals(_showBeaconsTab);
		Refresh();
	}
}

/// <summary>Procedural compass dial and needle textures for <see cref="TrackerView"/>.</summary>
internal static class TrackerRadarTextures {
	private const int DialSize = 256;

	/// <summary>Procedurally renders the anti-aliased compass rose dial texture.</summary>
	public static Texture2D BuildCompassDial() {
		Texture2D tex = CreateBlankTexture(out Color32[] pixels);
		float cx = (DialSize - 1) * 0.5f;
		float cy = (DialSize - 1) * 0.5f;
		float outerR = DialSize * 0.45f;
		Color32 ringColor = UiTheme.Rgb(94, 104, 120);
		Color32 tickColor = UiTheme.Rgb(130, 142, 160);

		const int segments = 72;
		for (int i = 0; i < segments; i++) {
			float a0 = (i / (float)segments) * Mathf.PI * 2f;
			float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
			PixelDrawing.DrawThickLine(
				pixels, DialSize, DialSize,
				new Vector2(cx + Mathf.Cos(a0) * outerR, cy + Mathf.Sin(a0) * outerR),
				new Vector2(cx + Mathf.Cos(a1) * outerR, cy + Mathf.Sin(a1) * outerR),
				3.0f, ringColor
			);
		}

		for (int i = 0; i < 4; i++) {
			float a = i * Mathf.PI * 0.5f;
			float innerR = outerR - 16f;
			PixelDrawing.DrawThickLine(
				pixels, DialSize, DialSize,
				new Vector2(cx + Mathf.Cos(a) * innerR, cy + Mathf.Sin(a) * innerR),
				new Vector2(cx + Mathf.Cos(a) * outerR, cy + Mathf.Sin(a) * outerR),
				3.6f, tickColor
			);
		}

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}

	/// <summary>Procedurally renders the anti-aliased directional needle arrow texture.</summary>
	public static Texture2D BuildArrow() {
		Texture2D tex = CreateBlankTexture(out Color32[] pixels);
		float cx = (DialSize - 1) * 0.5f;
		float cy = (DialSize - 1) * 0.5f;
		Color32 arrowColor = ScreenTheme.VariantWarning;

		float tipY = cy + DialSize * 0.34f;
		float tailY = cy - DialSize * 0.18f;
		float wingY = cy + DialSize * 0.14f;
		float wingX = DialSize * 0.15f;

		PixelDrawing.DrawThickLine(pixels, DialSize, DialSize, new Vector2(cx, tailY), new Vector2(cx, tipY), 6.4f, arrowColor);
		PixelDrawing.DrawThickLine(pixels, DialSize, DialSize, new Vector2(cx, tipY), new Vector2(cx - wingX, wingY), 6.0f, arrowColor);
		PixelDrawing.DrawThickLine(pixels, DialSize, DialSize, new Vector2(cx, tipY), new Vector2(cx + wingX, wingY), 6.0f, arrowColor);

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}

	private static Texture2D CreateBlankTexture(out Color32[] pixels) {
		Texture2D tex = new(DialSize, DialSize, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		pixels = new Color32[DialSize * DialSize];
		PixelDrawing.Fill(pixels, new Color32(0, 0, 0, 0));
		return tex;
	}
}

/// <summary>Pooled UI row widgets for a single trackable beacon selector button.</summary>
internal sealed class TrackerBeaconRow {
	public GameObject Root;
	public Button Button;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI StateLabel;
	public int Index;
	public bool IsBound;
	public bool BoundSelected;

	/// <summary>Creates a new pooled beacon list row under <paramref name="parent"/>.</summary>
	public static TrackerBeaconRow Create(Transform parent, Action<int> onSelect) {
		TrackerBeaconRow row = new();
		GameObject rowGo = UiPrimitives.CreateChild(
			parent, "BeaconRow", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: true);
		Button btn = UiPrimitives.ConfigureButton(
			rowGo.GetComponent<Button>(), bg, ScreenTheme.InteractiveColors(ScreenVariant.Neutral), () => onSelect(row.Index));
		ScreenAudio.Attach(rowGo);
		UiPrimitives.ConfigureHorizontalLayout(
			rowGo.GetComponent<HorizontalLayoutGroup>(), spacing: 4f, padding: new RectOffset(6, 6, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 24f, flexibleWidth: 1f);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 11f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.flexibleWidth = 1f;
		nameLe.preferredHeight = 20f;

		TextMeshProUGUI stateLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		stateLbl.alignment = TextAlignmentOptions.MidlineRight;
		stateLbl.enableWordWrapping = false;
		stateLbl.raycastTarget = false;
		stateLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

		row.Root = rowGo;
		row.Button = btn;
		row.NameLabel = nameLbl;
		row.StateLabel = stateLbl;
		return row;
	}

	/// <summary>Binds this row to <paramref name="item"/>.</summary>
	public void Bind(TrackerBeaconItem item) {
		Root.SetActive(true);
		Index = item.Index;
		NameLabel.text = item.Name;
		StateLabel.text = FormatStateLabel(item.IsSelf, item.Offline);

		if (!IsBound || BoundSelected != item.Selected) {
			Button.colors = item.Selected
				? ScreenTheme.InteractiveColors(ScreenVariant.Light)
				: ScreenTheme.RowColors;
			IsBound = true;
			BoundSelected = item.Selected;
		}

		NameLabel.color = item.Selected ? ScreenTheme.TextDark : ScreenTheme.TextPrimary;
		StateLabel.color = ResolveStateColor(item.Selected, item.IsSelf, item.Offline);
	}

	private static string FormatStateLabel(bool isSelf, bool offline) {
		if (isSelf) return "SELF";
		return offline ? "OFF" : "ON";
	}

	private static Color ResolveStateColor(bool selected, bool isSelf, bool offline) {
		if (selected) {
			if (isSelf) return UiTheme.Rgb(72, 76, 84);
			return offline ? UiTheme.Rgb(165, 95, 0) : UiTheme.Rgb(18, 118, 28);
		}
		if (isSelf) return ScreenTheme.TextMuted;
		return offline ? ScreenTheme.VariantWarning : ScreenTheme.VariantSuccess;
	}
}

/// <summary>Builds static radar column and target panel widgets for <see cref="TrackerView"/>.</summary>
internal static class TrackerLayout {
	/// <summary>Builds the left circular bearing radar column.</summary>
	public static (Texture2D DialTex, Texture2D ArrowTex, RawImage ArrowImg, TextMeshProUGUI DistanceLbl) BuildRadarColumn(Transform parent) {
		GameObject radarCol = ScreenLayoutBuilder.CreateWell(
			parent, "RadarWell", verticalLayout: true, padding: 10, spacing: 6f);
		LayoutElement radarLe = radarCol.GetComponent<LayoutElement>();
		radarLe.flexibleWidth = 0f;
		radarLe.minWidth = 148f;
		radarLe.preferredWidth = 148f;
		radarLe.flexibleHeight = 1f;
		VerticalLayoutGroup radarLayout = radarCol.GetComponent<VerticalLayoutGroup>();
		radarLayout.childForceExpandWidth = false;
		radarLayout.childForceExpandHeight = false;
		radarLayout.childAlignment = TextAnchor.MiddleCenter;

		GameObject dialHolder = UiPrimitives.CreateChild(
			radarCol.transform, "DialHolder", typeof(RectTransform), typeof(LayoutElement));
		UiPrimitives.SetFixedSize(dialHolder.GetComponent<LayoutElement>(), 122f, 122f);

		Texture2D dialTex = TrackerRadarTextures.BuildCompassDial();
		GameObject dialGo = UiPrimitives.CreateChild(dialHolder.transform, "Dial", typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(dialGo.GetComponent<RectTransform>());
		RawImage dialImg = dialGo.GetComponent<RawImage>();
		dialImg.texture = dialTex;
		dialImg.raycastTarget = false;

		Texture2D arrowTex = TrackerRadarTextures.BuildArrow();
		GameObject arrowGo = UiPrimitives.CreateChild(dialHolder.transform, "Arrow", typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(arrowGo.GetComponent<RectTransform>());
		RawImage arrowImg = arrowGo.GetComponent<RawImage>();
		arrowImg.texture = arrowTex;
		arrowImg.raycastTarget = false;

		TextMeshProUGUI distanceLbl = UiPrimitives.CreateLabel(radarCol.transform, "-", 22f, ScreenTheme.TextPrimary, FontStyles.Bold);
		distanceLbl.alignment = TextAlignmentOptions.Center;
		distanceLbl.enableWordWrapping = false;
		distanceLbl.enableAutoSizing = true;
		distanceLbl.fontSizeMin = 13f;
		distanceLbl.fontSizeMax = 24f;
		distanceLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(distanceLbl.gameObject.AddComponent<LayoutElement>(), 28f, flexibleWidth: 1f);

		return (dialTex, arrowTex, arrowImg, distanceLbl);
	}

	/// <summary>Builds the right column container with Target/Beacons tabs and the Target detail panel.</summary>
	public static (
		Button TargetTab,
		Button BeaconsTab,
		GameObject TargetView,
		TextMeshProUGUI Status,
		TextMeshProUGUI Coords,
		TextMeshProUGUI Region,
		Transform RightCol
	) BuildRightPanelChrome(Transform bodyRow, Action<bool> onSelectTab, Action onPrev, Action onNext) {
		GameObject rightCol = UiPrimitives.CreateChild(
			bodyRow, "RightCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(rightCol.GetComponent<VerticalLayoutGroup>(), spacing: 6f);
		LayoutElement rightLe = rightCol.GetComponent<LayoutElement>();
		rightLe.flexibleWidth = 1f;
		rightLe.flexibleHeight = 1f;

		GameObject tabRow = ScreenBuilder.CreateRow(rightCol.transform, "TrackerTabs", height: 22f, spacing: 4f);
		Button targetTab = CartridgeUiHelpers.CreateCompactButton(tabRow.transform, "Target", () => onSelectTab(false));
		Button beaconsTab = CartridgeUiHelpers.CreateCompactButton(tabRow.transform, "Beacons", () => onSelectTab(true));

		GameObject targetView = ScreenLayoutBuilder.CreateWell(
			rightCol.transform, "TargetWell", verticalLayout: true, padding: 10, spacing: 8f);
		GameObject cycleRow = ScreenBuilder.CreateRow(targetView.transform, "CycleRow", height: 26f, spacing: 6f);
		CartridgeUiHelpers.CreateCompactButton(cycleRow.transform, "< Prev", onPrev, height: 26f, fontSize: 11f);
		CartridgeUiHelpers.CreateCompactButton(cycleRow.transform, "Next >", onNext, height: 26f, fontSize: 11f);

		TextMeshProUGUI status = CartridgeUiHelpers.CreateStatCard(targetView.transform, "Signal", "-", height: 40f);
		TextMeshProUGUI coords = CartridgeUiHelpers.CreateStatCard(targetView.transform, "Position", "0, 0, 0", height: 40f);
		TextMeshProUGUI region = CartridgeUiHelpers.CreateStatCard(targetView.transform, "Region", "None", height: 40f);
		return (targetTab, beaconsTab, targetView, status, coords, region, rightCol.transform);
	}
}

/// <summary>UIKit view hierarchy for <see cref="TrackerAdapter"/>.</summary>
internal sealed class TrackerView {
	private readonly List<TrackerBeaconRow> _beaconPool = new();
	private readonly Action<int> _onSelectBeacon;
	private readonly TextMeshProUGUI _headerTitle;
	private readonly TextMeshProUGUI _indexBadge;
	private Texture2D _dialTexture;
	private Texture2D _arrowTexture;
	private readonly RawImage _arrowImage;
	private readonly TextMeshProUGUI _distanceLabel;
	private readonly Button _targetTab;
	private readonly Button _beaconsTab;
	private readonly GameObject _targetView;
	private readonly TextMeshProUGUI _statusValue;
	private readonly TextMeshProUGUI _coordsLabel;
	private readonly TextMeshProUGUI _regionLabel;
	private readonly GameObject _beaconsView;
	private readonly RectTransform _beaconListContent;
	private readonly TextMeshProUGUI _beaconsEmptyLabel;

	/// <summary>Scroll view for the beacons list tab.</summary>
	public ScrollRect ScrollRect { get; }

	/// <summary>Builds the Tracker screen inside <paramref name="content"/>.</summary>
	public TrackerView(
		RectTransform content,
		Action<bool> onSelectTab,
		Action onPrev,
		Action onNext,
		Action<int> onSelectBeacon
	) {
		_onSelectBeacon = onSelectBeacon;
		(_headerTitle, _indexBadge, _) = CartridgeUiHelpers.CreateHeader(content, "TRACKER");

		GameObject bodyRow = ScreenBuilder.CreateRow(content, "TrackerBody", height: -1f, spacing: 8f);
		bodyRow.GetComponent<LayoutElement>().flexibleHeight = 1f;

		(_dialTexture, _arrowTexture, _arrowImage, _distanceLabel) = TrackerLayout.BuildRadarColumn(bodyRow.transform);
		(_targetTab, _beaconsTab, _targetView, _statusValue, _coordsLabel, _regionLabel, Transform rightCol) =
			TrackerLayout.BuildRightPanelChrome(bodyRow.transform, onSelectTab, onPrev, onNext);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			rightCol, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollRect = scrollRect;
		_beaconListContent = listContent;
		_beaconsView = scrollRect.transform.parent.gameObject;
		_beaconsEmptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_beaconListContent, "No beacons", fontSize: 12f, height: 36f);
		_beaconsEmptyLabel.gameObject.SetActive(false);
		_beaconsView.SetActive(false);
	}

	/// <summary>Switches visible tab panel and updates segmented button highlights.</summary>
	public void UpdateTabVisuals(bool showBeacons) {
		_targetView.SetActive(!showBeacons);
		_beaconsView.SetActive(showBeacons);
		CartridgeUiHelpers.SetSegmentedActive(_targetTab, !showBeacons);
		CartridgeUiHelpers.SetSegmentedActive(_beaconsTab, showBeacons);
	}

	/// <summary>Updates the local position and region stat cards.</summary>
	public void SetPositionAndRegion(Vector3 pos, string regionName) {
		_coordsLabel.text = $"{Mathf.RoundToInt(pos.x)}, {Mathf.RoundToInt(pos.y)}, {Mathf.RoundToInt(pos.z)}";
		_regionLabel.text = regionName;
	}

	/// <summary>Displays the header title and index badge for the active beacon.</summary>
	public void SetHeader(string title, int displayIndex, int totalCount) {
		_headerTitle.text = title;
		_indexBadge.gameObject.SetActive(totalCount > 1);
		_indexBadge.text = $"{displayIndex} / {totalCount}";
	}

	/// <summary>Displays the empty state when no trackable beacons exist.</summary>
	public void ShowNoBeacons() {
		_headerTitle.text = "NO BEACONS";
		_indexBadge.gameObject.SetActive(false);
		_arrowImage.enabled = false;
		_distanceLabel.text = "-";
		_distanceLabel.color = ScreenTheme.TextMuted;
		_statusValue.text = "None";
		_statusValue.color = ScreenTheme.TextMuted;
	}

	/// <summary>Displays an inactive/self/offline beacon status.</summary>
	public void ShowInactiveTarget(bool isSelf, bool offline) {
		_arrowImage.enabled = false;
		_distanceLabel.text = FormatInactiveDistance(isSelf, offline);
		_distanceLabel.color = ScreenTheme.TextMuted;
		_statusValue.text = FormatInactiveStatus(isSelf, offline);
		_statusValue.color = offline ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
	}

	/// <summary>Displays active locked distance and compass needle rotation.</summary>
	public void ShowLockedTarget(string distanceText, float angleDeg) {
		_distanceLabel.text = distanceText;
		_distanceLabel.color = ScreenTheme.TextPrimary;
		_statusValue.text = "Locked";
		_statusValue.color = ScreenTheme.VariantSuccess;
		_arrowImage.enabled = true;
		_arrowImage.rectTransform.localRotation = Quaternion.AngleAxis(angleDeg, Vector3.forward);
	}

	/// <summary>Refreshes the scrollable beacon list rows.</summary>
	public void RenderBeaconList(List<TrackerBeaconItem> items) {
		_beaconsEmptyLabel.gameObject.SetActive(items.Count == 0);
		while (_beaconPool.Count < items.Count) {
			_beaconPool.Add(TrackerBeaconRow.Create(_beaconListContent, _onSelectBeacon));
		}

		for (int i = 0; i < _beaconPool.Count; i++) {
			if (i >= items.Count) {
				_beaconPool[i].Root.SetActive(false);
			} else {
				_beaconPool[i].Bind(items[i]);
			}
		}
	}

	/// <summary>Destroys procedurally generated compass dial and arrow textures.</summary>
	public void Cleanup() {
		if (_dialTexture != null) {
			UnityEngine.Object.Destroy(_dialTexture);
			_dialTexture = null;
		}
		if (_arrowTexture != null) {
			UnityEngine.Object.Destroy(_arrowTexture);
			_arrowTexture = null;
		}
	}

	private static string FormatInactiveDistance(bool isSelf, bool offline) {
		if (isSelf) return "SELF";
		return offline ? "OFFLINE" : "?";
	}

	private static string FormatInactiveStatus(bool isSelf, bool offline) {
		if (isSelf) return "Local Suit";
		return offline ? "Offline" : "Unknown";
	}
}
