// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// UIKit screen adapter for vanilla <see cref="Tracker"/> Tablet Cartridges.
/// Uses a two-column landscape layout: circular bearing radar on the left, and a
/// Target / Beacons tabbed selector panel with clickable beacon picking on the right.
/// </summary>
internal sealed class TrackerAdapter : CartridgeScreenAdapter {
	private const int DialSize = 256;

	/// <summary>UI row widgets for a single trackable beacon selector button.</summary>
	private sealed class BeaconRow {
		public GameObject Root;
		public Button Button;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI StateLabel;
		public int Index;
		public bool IsBound;
		public bool BoundSelected;
	}

	private readonly Tracker _tracker;
	private readonly List<BeaconRow> _beaconPool = new();

	private TextMeshProUGUI _headerTitle;
	private TextMeshProUGUI _indexBadge;

	private Texture2D _dialTexture;
	private Texture2D _arrowTexture;
	private RawImage _arrowImage;
	private TextMeshProUGUI _distanceLabel;

	private Button _targetTab;
	private Button _beaconsTab;

	private GameObject _targetView;
	private TextMeshProUGUI _statusValue;
	private TextMeshProUGUI _coordsLabel;
	private TextMeshProUGUI _regionLabel;

	private GameObject _beaconsView;
	private RectTransform _beaconListContent;
	private TextMeshProUGUI _beaconsEmptyLabel;

	private bool _showBeaconsTab;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public TrackerAdapter(Tracker cartridge) : base(cartridge) {
		_tracker = cartridge;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.08f;

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(_headerTitle, _indexBadge, _) = CartridgeUiHelpers.CreateHeader(content, "TRACKER");

		// Two-column landscape body.
		GameObject bodyRow = ScreenBuilder.CreateRow(content, "TrackerBody", height: -1f, spacing: 8f);
		bodyRow.GetComponent<LayoutElement>().flexibleHeight = 1f;

		// Left column: 1:1 circular bearing radar + distance readout.
		GameObject radarCol = ScreenLayoutBuilder.CreateWell(
			bodyRow.transform, "RadarWell", verticalLayout: true, padding: 10, spacing: 6f);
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

		_dialTexture = BuildCompassDialTexture();
		GameObject dialGo = UiPrimitives.CreateChild(dialHolder.transform, "Dial", typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(dialGo.GetComponent<RectTransform>());
		RawImage dialImg = dialGo.GetComponent<RawImage>();
		dialImg.texture = _dialTexture;
		dialImg.raycastTarget = false;

		_arrowTexture = BuildArrowTexture();
		GameObject arrowGo = UiPrimitives.CreateChild(dialHolder.transform, "Arrow", typeof(RectTransform), typeof(RawImage));
		UiPrimitives.StretchFull(arrowGo.GetComponent<RectTransform>());
		_arrowImage = arrowGo.GetComponent<RawImage>();
		_arrowImage.texture = _arrowTexture;
		_arrowImage.raycastTarget = false;

		_distanceLabel = UiPrimitives.CreateLabel(radarCol.transform, "-", 22f, ScreenTheme.TextPrimary, FontStyles.Bold);
		_distanceLabel.alignment = TextAlignmentOptions.Center;
		_distanceLabel.enableWordWrapping = false;
		_distanceLabel.enableAutoSizing = true;
		_distanceLabel.fontSizeMin = 13f;
		_distanceLabel.fontSizeMax = 24f;
		_distanceLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_distanceLabel.gameObject.AddComponent<LayoutElement>(), 28f, flexibleWidth: 1f);

		// Right column: Target / Beacons tabs + active view.
		GameObject rightCol = UiPrimitives.CreateChild(
			bodyRow.transform, "RightCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(rightCol.GetComponent<VerticalLayoutGroup>(), spacing: 6f);
		LayoutElement rightLe = rightCol.GetComponent<LayoutElement>();
		rightLe.flexibleWidth = 1f;
		rightLe.flexibleHeight = 1f;

		GameObject tabRow = ScreenBuilder.CreateRow(rightCol.transform, "TrackerTabs", height: 22f, spacing: 4f);
		_targetTab = CartridgeUiHelpers.CreateCompactButton(tabRow.transform, "Target", () => SetTab(false));
		_beaconsTab = CartridgeUiHelpers.CreateCompactButton(tabRow.transform, "Beacons", () => SetTab(true));

		// Target view: Prev/Next selector + status + coordinates/region.
		_targetView = ScreenLayoutBuilder.CreateWell(
			rightCol.transform, "TargetWell", verticalLayout: true, padding: 10, spacing: 8f);

		GameObject cycleRow = ScreenBuilder.CreateRow(_targetView.transform, "CycleRow", height: 26f, spacing: 6f);
		CartridgeUiHelpers.CreateCompactButton(cycleRow.transform, "< Prev", () => _tracker?.OnTabletScrollDown(), height: 26f, fontSize: 11f);
		CartridgeUiHelpers.CreateCompactButton(cycleRow.transform, "Next >", () => _tracker?.OnTabletScrollUp(), height: 26f, fontSize: 11f);

		_statusValue = CartridgeUiHelpers.CreateStatCard(_targetView.transform, "Signal", "-", height: 40f);
		_coordsLabel = CartridgeUiHelpers.CreateStatCard(_targetView.transform, "Position", "0, 0, 0", height: 40f);
		_regionLabel = CartridgeUiHelpers.CreateStatCard(_targetView.transform, "Region", "None", height: 40f);

		// Beacons view: clickable list of all trackable beacons with step buttons.
		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			rightCol.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollView = scrollRect;
		_beaconListContent = listContent;
		_beaconsView = scrollRect.transform.parent.gameObject;

		_beaconsEmptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_beaconListContent, "No beacons", fontSize: 12f, height: 36f);
		_beaconsEmptyLabel.gameObject.SetActive(false);
		_beaconsView.SetActive(false);

		UpdateTabVisuals();
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_tracker == null) {
			return;
		}

		Vector3 pos = _tracker.Transform != null ? _tracker.Transform.position : _tracker.Position;
		_coordsLabel.text = $"{Mathf.RoundToInt(pos.x)}, {Mathf.RoundToInt(pos.y)}, {Mathf.RoundToInt(pos.z)}";

		_regionLabel.text = CartridgeUiHelpers.ResolveRegionName(pos, "None");

		var trackables = ITrackable.Trackables;
		int count = trackables != null ? trackables.Count : 0;
		Thing tracked = _tracker.CurrentlyTracked;

		if (_showBeaconsTab) {
			RefreshBeaconList(trackables, tracked);
		}

		if (count == 0 || tracked == null) {
			_headerTitle.text = "NO BEACONS";
			_indexBadge.gameObject.SetActive(false);
			_arrowImage.enabled = false;
			_distanceLabel.text = "-";
			_distanceLabel.color = ScreenTheme.TextMuted;
			_statusValue.text = "None";
			_statusValue.color = ScreenTheme.TextMuted;
			return;
		}

		_headerTitle.text = (tracked.TrackableName ?? tracked.DisplayName ?? "BEACON").ToUpperInvariant();
		int displayIndex = Mathf.Clamp(_tracker.CurrentIndex + 1, 1, count);
		_indexBadge.gameObject.SetActive(count > 1);
		_indexBadge.text = $"{displayIndex} / {count}";

		bool isSelf = InventoryManager.Instance != null && tracked == InventoryManager.ParentBrain;
		bool offline = !isSelf && tracked.HasPowerState && !tracked.Powered;
		if (isSelf || offline || _tracker.RootParent == null || tracked.RootParent == null) {
			_arrowImage.enabled = false;
			_distanceLabel.text = isSelf ? "SELF" : (offline ? "OFFLINE" : "?");
			_distanceLabel.color = ScreenTheme.TextMuted;
			_statusValue.text = isSelf ? "Local Suit" : (offline ? "Offline" : "Unknown");
			_statusValue.color = offline ? ScreenTheme.VariantWarning : ScreenTheme.TextMuted;
			return;
		}

		Vector3 selfPos = _tracker.RootParent.ThingTransformPosition;
		Vector3 targetPos = tracked.RootParent.ThingTransformPosition;
		float distance = Vector3.Distance(targetPos, selfPos);
		_distanceLabel.text = CartridgeFormatting.FormatDistanceMetres(distance);
		_distanceLabel.color = ScreenTheme.TextPrimary;
		_statusValue.text = "Locked";
		_statusValue.color = ScreenTheme.VariantSuccess;

		Vector3 delta = targetPos - selfPos;
		Vector3 forward = _tracker.RootParent is Entity entity
			? entity.EntityForward
			: (_tracker.RootParent.ThingTransform != null ? _tracker.RootParent.ThingTransform.forward : Vector3.forward);
		float targetAngle = Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg;
		float facingAngle = Mathf.Atan2(forward.z, forward.x) * Mathf.Rad2Deg;

		_arrowImage.enabled = true;
		_arrowImage.rectTransform.localRotation = Quaternion.AngleAxis(targetAngle - facingAngle, Vector3.forward);
	}

	/// <summary>Rebuilds the scrollable list of trackable beacons and highlights the active target.</summary>
	private void RefreshBeaconList(List<ITrackable> trackables, Thing activeTracked) {
		int count = trackables != null ? trackables.Count : 0;
		_beaconsEmptyLabel.gameObject.SetActive(count == 0);

		while (_beaconPool.Count < count) {
			_beaconPool.Add(CreateBeaconRow());
		}

		for (int i = 0; i < _beaconPool.Count; i++) {
			BeaconRow row = _beaconPool[i];
			if (i >= count || trackables[i] is not Thing thing) {
				row.Root.SetActive(false);
				continue;
			}
			row.Root.SetActive(true);
			row.Index = i;
			row.NameLabel.text = thing.TrackableName ?? thing.DisplayName ?? "Beacon";

			bool selected = thing == activeTracked;
			bool isSelf = InventoryManager.Instance != null && thing == InventoryManager.ParentBrain;
			bool offline = !isSelf && thing.HasPowerState && !thing.Powered;
			row.StateLabel.text = isSelf ? "SELF" : (offline ? "OFF" : "ON");
			if (!row.IsBound || row.BoundSelected != selected) {
				row.Button.colors = selected
					? ScreenTheme.InteractiveColors(ScreenVariant.Light)
					: ScreenTheme.RowColors;
				row.IsBound = true;
				row.BoundSelected = selected;
			}
			if (selected) {
				row.NameLabel.color = ScreenTheme.TextDark;
				row.StateLabel.color = isSelf ? UiTheme.Rgb(72, 76, 84) : (offline ? UiTheme.Rgb(165, 95, 0) : UiTheme.Rgb(18, 118, 28));
			} else {
				row.NameLabel.color = ScreenTheme.TextPrimary;
				row.StateLabel.color = isSelf ? ScreenTheme.TextMuted : (offline ? ScreenTheme.VariantWarning : ScreenTheme.VariantSuccess);
			}
		}
	}

	/// <summary>Creates a pooled beacon list row with selection highlight and distance readout.</summary>
	private BeaconRow CreateBeaconRow() {
		BeaconRow row = new();
		GameObject rowGo = UiPrimitives.CreateChild(
			_beaconListContent, "BeaconRow", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: true);
		Button btn = UiPrimitives.ConfigureButton(rowGo.GetComponent<Button>(), bg, ScreenTheme.InteractiveColors(ScreenVariant.Neutral), () => SelectBeacon(row.Index));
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

	/// <summary>Selects beacon <paramref name="index"/> as the tracker's active target and switches to Compass view.</summary>
	private void SelectBeacon(int index) {
		var trackables = ITrackable.Trackables;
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

	/// <summary>Switches between the Compass dial and Beacons list tabs.</summary>
	private void SetTab(bool showBeacons) {
		_showBeaconsTab = showBeacons;
		_targetView.SetActive(!showBeacons);
		_beaconsView.SetActive(showBeacons);
		UpdateTabVisuals();
		Refresh();
	}

	/// <summary>Updates the Compass/Beacons tab button highlights.</summary>
	private void UpdateTabVisuals() {
		CartridgeUiHelpers.SetSegmentedActive(_targetTab, !_showBeaconsTab);
		CartridgeUiHelpers.SetSegmentedActive(_beaconsTab, _showBeaconsTab);
	}

	/// <inheritdoc />
	public override void Dispose() {
		if (_dialTexture != null) {
			UnityEngine.Object.Destroy(_dialTexture);
			_dialTexture = null;
		}
		if (_arrowTexture != null) {
			UnityEngine.Object.Destroy(_arrowTexture);
			_arrowTexture = null;
		}
	}

	/// <summary>Procedurally renders the anti-aliased compass rose dial texture.</summary>
	private static Texture2D BuildCompassDialTexture() {
		Texture2D tex = new(DialSize, DialSize, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		Color32[] pixels = new Color32[DialSize * DialSize];
		PixelDrawing.Fill(pixels, new Color32(0, 0, 0, 0));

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
	private static Texture2D BuildArrowTexture() {
		Texture2D tex = new(DialSize, DialSize, TextureFormat.RGBA32, mipChain: false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
		Color32[] pixels = new Color32[DialSize * DialSize];
		PixelDrawing.Fill(pixels, new Color32(0, 0, 0, 0));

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
}
