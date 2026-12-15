// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.UiKit;
using TerrainSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>
/// UIKit screen adapter for vanilla <see cref="Gps"/> Tablet Cartridges.
/// Features a full-width high-visibility X/Y/Z coordinate strip across the top, paired with a
/// live vector bearing compass and session waypoint logger underneath.
/// </summary>
internal sealed class GpsAdapter : CartridgeScreenAdapter {
	/// <summary>Session-local saved GPS coordinate waypoint.</summary>
	private sealed class Waypoint {
		public string Label;
		public Vector3Int Coords;
	}

	/// <summary>UI row widgets for a single saved waypoint button.</summary>
	private sealed class WaypointRow {
		public GameObject Root;
		public Button Button;
		public TextMeshProUGUI NameLabel;
		public TextMeshProUGUI CoordsLabel;
		public int Index;
		public bool IsBound;
		public bool BoundSelected;
	}

	/// <summary>
	/// 2D vector bearing compass dial for navigating back to a logged static GPS waypoint.
	/// </summary>
	private sealed class GpsBearingGraphic : MaskableGraphic {
		private static readonly Color RingColor = new(0.55f, 0.58f, 0.64f, 0.48f);
		private static readonly Color MajorTickColor = new(0.76f, 0.80f, 0.86f, 0.80f);
		private static readonly Color MinorTickColor = new(0.58f, 0.62f, 0.68f, 0.45f);
		private static readonly Color CenterDotColor = new(0.62f, 0.66f, 0.72f, 0.65f);
		private static readonly Color ArrowColor = ScreenTheme.VariantAccent;

		private bool _hasBearing;
		private bool _atTarget;
		private float _clockwiseAngleRad;

		/// <summary>Updates the displayed bearing arrow state, redrawing only when changed.</summary>
		public void SetState(bool hasBearing, bool atTarget, float clockwiseAngleDeg) {
			float rad = clockwiseAngleDeg * Mathf.Deg2Rad;
			if (_hasBearing == hasBearing && _atTarget == atTarget && Mathf.Abs(rad - _clockwiseAngleRad) < 0.005f) {
				return;
			}
			_hasBearing = hasBearing;
			_atTarget = atTarget;
			_clockwiseAngleRad = rad;
			SetVerticesDirty();
		}

		/// <inheritdoc />
		protected override void OnPopulateMesh(VertexHelper vh) {
			vh.Clear();
			Rect rect = rectTransform.rect;
			float dim = Mathf.Min(rect.width, rect.height);
			if (dim <= 12f) {
				return;
			}

			Vector2 center = rect.center;
			float r = dim * 0.44f;
			float thin = Mathf.Max(1.3f, dim * 0.016f);
			float bold = Mathf.Max(2.2f, dim * 0.026f);

			VectorMeshHelpers.AddRing(vh, center, r, thin, RingColor, segments: 48);

			// Eight 45-degree ticks around the dial, with 12 o'clock (ahead) slightly emphasised.
			for (int i = 0; i < 8; i++) {
				float a = i * (Mathf.PI * 0.25f);
				bool isForward = i == 0;
				bool isMajor = (i % 2) == 0;
				float inner = r - (isMajor ? r * 0.16f : r * 0.10f);
				float outer = r + (isForward ? r * 0.10f : 0f);
				VectorMeshHelpers.AddLine(vh, VectorMeshHelpers.CirclePoint(center, a, inner), VectorMeshHelpers.CirclePoint(center, a, outer), isForward ? bold : thin, isMajor ? MajorTickColor : MinorTickColor);
			}

			if (!_hasBearing) {
				VectorMeshHelpers.AddDisc(vh, center, r * 0.08f, CenterDotColor);
				return;
			}

			if (_atTarget) {
				VectorMeshHelpers.AddDisc(vh, center, r * 0.16f, ArrowColor);
				return;
			}

			Vector2 dir = new(Mathf.Sin(_clockwiseAngleRad), Mathf.Cos(_clockwiseAngleRad));
			Vector2 right = new(dir.y, -dir.x);

			Vector2 tip = center + dir * (r * 0.72f);
			Vector2 tail = center - dir * (r * 0.34f);
			Vector2 wingBase = center + dir * (r * 0.30f);
			float wingSpan = r * 0.28f;

			VectorMeshHelpers.AddLine(vh, tail, center + dir * (r * 0.48f), bold * 1.15f, ArrowColor);
			VectorMeshHelpers.AddTriangle(vh, tip, wingBase - right * wingSpan, wingBase + right * wingSpan, ArrowColor);
		}
	}

	private static readonly Color SelectedCoordsColor = UiTheme.Rgb(58, 62, 70);
	private static readonly List<Waypoint> SessionWaypoints = new();
	private static int NextWaypointNumber = 1;

	private readonly Gps _gps;
	private readonly List<WaypointRow> _rowPool = new();

	private TextMeshProUGUI _regionBadge;
	private TextMeshProUGUI _xValue;
	private TextMeshProUGUI _yValue;
	private TextMeshProUGUI _zValue;

	private GpsBearingGraphic _compass;
	private TextMeshProUGUI _distanceLabel;
	private TextMeshProUGUI _targetNameLabel;

	private Button _deleteButton;
	private RectTransform _listContent;
	private TextMeshProUGUI _emptyLabel;

	private int _selectedIndex = -1;

	/// <summary>Creates a UIKit adapter for <paramref name="cartridge"/>.</summary>
	public GpsAdapter(Gps cartridge) : base(cartridge) {
		_gps = cartridge;
	}

	/// <summary>Clears session waypoints on world teardown.</summary>
	public static void ClearSessionWaypoints() {
		SessionWaypoints.Clear();
		NextWaypointNumber = 1;
	}

	/// <inheritdoc />
	public override float RefreshInterval => 0.10f;

	/// <inheritdoc />
	public override void BuildScreen(RectTransform content) {
		(_, _regionBadge, _) = CartridgeUiHelpers.CreateHeader(content, "GPS");
		(_xValue, _yValue, _zValue) = CartridgeUiHelpers.CreateHeroCoordsWell(content);

		// Lower landscape split: bearing compass on the left, waypoint log on the right.
		GameObject lowerRow = ScreenBuilder.CreateRow(content, "WaypointSection", height: -1f, spacing: 8f);
		lowerRow.GetComponent<LayoutElement>().flexibleHeight = 1f;

		GameObject compassWell = ScreenLayoutBuilder.CreateWell(
			lowerRow.transform, "BearingWell", verticalLayout: true, padding: 8, spacing: 3f);
		LayoutElement compassLe = compassWell.GetComponent<LayoutElement>();
		compassLe.flexibleWidth = 0f;
		compassLe.minWidth = 122f;
		compassLe.preferredWidth = 122f;
		compassLe.flexibleHeight = 1f;
		VerticalLayoutGroup compassVlg = compassWell.GetComponent<VerticalLayoutGroup>();
		compassVlg.childForceExpandWidth = false;
		compassVlg.childForceExpandHeight = false;
		compassVlg.childAlignment = TextAnchor.MiddleCenter;

		_targetNameLabel = UiPrimitives.CreateLabel(compassWell.transform, "WAYPOINT", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		_targetNameLabel.alignment = TextAlignmentOptions.Center;
		_targetNameLabel.enableWordWrapping = false;
		_targetNameLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_targetNameLabel.gameObject.AddComponent<LayoutElement>(), 14f, flexibleWidth: 1f);

		GameObject dialGo = UiPrimitives.CreateChild(
			compassWell.transform, "Dial", typeof(RectTransform), typeof(GpsBearingGraphic), typeof(LayoutElement));
		_compass = dialGo.GetComponent<GpsBearingGraphic>();
		_compass.raycastTarget = false;
		UiPrimitives.SetFixedSize(dialGo.GetComponent<LayoutElement>(), 88f, 88f);

		_distanceLabel = UiPrimitives.CreateLabel(compassWell.transform, "-", 16f, ScreenTheme.TextMuted, FontStyles.Bold);
		_distanceLabel.alignment = TextAlignmentOptions.Center;
		_distanceLabel.enableWordWrapping = false;
		_distanceLabel.enableAutoSizing = true;
		_distanceLabel.fontSizeMin = 11f;
		_distanceLabel.fontSizeMax = 17f;
		_distanceLabel.raycastTarget = false;
		UiPrimitives.SetFixedHeight(_distanceLabel.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		// Right column: compact toolbar + waypoint scroll list.
		GameObject rightCol = UiPrimitives.CreateChild(
			lowerRow.transform, "LogCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(rightCol.GetComponent<VerticalLayoutGroup>(), spacing: 5f);
		LayoutElement rightLe = rightCol.GetComponent<LayoutElement>();
		rightLe.flexibleWidth = 1f;
		rightLe.flexibleHeight = 1f;

		GameObject toolbar = ScreenBuilder.CreateRow(rightCol.transform, "WpToolbar", height: 24f, spacing: 5f);
		CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "+ Mark Position", OnMarkHere, height: 24f, fontSize: 11f, variant: ScreenVariant.Neutral);
		_deleteButton = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "Delete", OnDeleteSelected, width: 58f, height: 24f, fontSize: 10.5f, variant: ScreenVariant.Neutral);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			rightCol.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScrollView = scrollRect;
		_listContent = listContent;

		_emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(_listContent, "No waypoints", fontSize: 12f, height: 96f);
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_gps == null) {
			return;
		}

		Vector3 pos = _gps.GetLocation();
		_xValue.text = Mathf.RoundToInt(pos.x).ToString();
		_yValue.text = Mathf.RoundToInt(pos.y).ToString();
		_zValue.text = Mathf.RoundToInt(pos.z).ToString();

		string regionName = CartridgeUiHelpers.ResolveRegionName(pos);
		bool showRegion = !string.IsNullOrEmpty(regionName) && !string.Equals(regionName, "None", StringComparison.OrdinalIgnoreCase);
		_regionBadge.gameObject.SetActive(showRegion);
		if (showRegion) {
			_regionBadge.text = regionName;
		}

		if (_selectedIndex >= SessionWaypoints.Count) {
			_selectedIndex = SessionWaypoints.Count - 1;
		}

		RefreshWaypointList();
		RefreshBearing(pos);
	}

	/// <summary>Rebuilds the saved waypoint list rows and highlights the selected target.</summary>
	private void RefreshWaypointList() {
		bool isEmpty = SessionWaypoints.Count == 0;
		_emptyLabel.gameObject.SetActive(isEmpty);
		_deleteButton.interactable = _selectedIndex >= 0 && _selectedIndex < SessionWaypoints.Count;

		while (_rowPool.Count < SessionWaypoints.Count) {
			_rowPool.Add(CreateWaypointRow());
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			WaypointRow row = _rowPool[i];
			if (i >= SessionWaypoints.Count) {
				row.Root.SetActive(false);
				continue;
			}
			Waypoint wp = SessionWaypoints[i];
			bool selected = i == _selectedIndex;

			row.Root.SetActive(true);
			row.Index = i;
			row.NameLabel.text = wp.Label;
			row.CoordsLabel.text = $"{wp.Coords.x}, {wp.Coords.y}, {wp.Coords.z}";

			if (!row.IsBound || row.BoundSelected != selected) {
				row.Button.colors = selected
					? ScreenTheme.InteractiveColors(ScreenVariant.Light)
					: ScreenTheme.RowColors;
				row.IsBound = true;
				row.BoundSelected = selected;
			}
			row.NameLabel.color = selected ? ScreenTheme.TextDark : ScreenTheme.TextPrimary;
			row.CoordsLabel.color = selected ? SelectedCoordsColor : ScreenTheme.TextMuted;
		}
	}

	/// <summary>Updates distance and compass bearing towards the selected waypoint from <paramref name="currentPos"/>.</summary>
	private void RefreshBearing(Vector3 currentPos) {
		if (_selectedIndex < 0 || _selectedIndex >= SessionWaypoints.Count) {
			_targetNameLabel.text = "NO TARGET";
			_targetNameLabel.color = ScreenTheme.TextMuted;
			_distanceLabel.text = "-";
			_distanceLabel.color = ScreenTheme.TextMuted;
			_compass?.SetState(hasBearing: false, atTarget: false, clockwiseAngleDeg: 0f);
			return;
		}

		Waypoint wp = SessionWaypoints[_selectedIndex];
		Vector3 target = new(wp.Coords.x, wp.Coords.y, wp.Coords.z);
		float dist = Vector3.Distance(currentPos, target);
		Vector3 delta = target - currentPos;
		float flatDist = new Vector2(delta.x, delta.z).magnitude;
		bool atTarget = flatDist < 1.5f;

		_targetNameLabel.text = wp.Label;
		_targetNameLabel.color = ScreenTheme.TextPrimary;
		_distanceLabel.text = atTarget ? "HERE" : CartridgeFormatting.FormatDistanceMetres(dist);
		_distanceLabel.color = ScreenTheme.TextPrimary;

		if (atTarget) {
			_compass?.SetState(hasBearing: true, atTarget: true, clockwiseAngleDeg: 0f);
			return;
		}

		Vector3 forward = _gps.RootParent is Entity entity
			? entity.EntityForward
			: (_gps.RootParent != null && _gps.RootParent.ThingTransform != null ? _gps.RootParent.ThingTransform.forward : Vector3.forward);
		float targetAngle = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
		float facingAngle = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
		float clockwiseDeg = Mathf.DeltaAngle(facingAngle, targetAngle);
		_compass?.SetState(hasBearing: true, atTarget: false, clockwiseAngleDeg: clockwiseDeg);
	}

	/// <summary>Opens a prompt to save the player's current coordinates as a named GPS waypoint.</summary>
	private void OnMarkHere() {
		if (_gps == null) {
			return;
		}
		Vector3 pos = _gps.GetLocation();
		Vector3Int rounded = new(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y), Mathf.RoundToInt(pos.z));
		SessionWaypoints.Add(new Waypoint {
			Label = $"WP {NextWaypointNumber++}",
			Coords = rounded
		});
		_selectedIndex = SessionWaypoints.Count - 1;
		Refresh();
	}

	/// <summary>Deletes the currently selected GPS waypoint from the cartridge.</summary>
	private void OnDeleteSelected() {
		if (_selectedIndex < 0 || _selectedIndex >= SessionWaypoints.Count) {
			return;
		}
		SessionWaypoints.RemoveAt(_selectedIndex);
		if (_selectedIndex >= SessionWaypoints.Count) {
			_selectedIndex = SessionWaypoints.Count - 1;
		}
		Refresh();
	}

	/// <summary>Creates a pooled waypoint selection row widget.</summary>
	private WaypointRow CreateWaypointRow() {
		WaypointRow row = new();
		GameObject rowGo = UiPrimitives.CreateChild(
			_listContent, "WaypointRow", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: true);
		Button btn = UiPrimitives.ConfigureButton(rowGo.GetComponent<Button>(), bg, ScreenTheme.RowColors, () => {
			_selectedIndex = _selectedIndex == row.Index ? -1 : row.Index;
			Refresh();
		});
		ScreenAudio.Attach(rowGo);
		UiPrimitives.ConfigureHorizontalLayout(
			rowGo.GetComponent<HorizontalLayoutGroup>(), spacing: 4f, padding: new RectOffset(8, 8, 2, 2), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(rowGo.GetComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 11.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.raycastTarget = false;
		LayoutElement nameLe = nameLbl.gameObject.AddComponent<LayoutElement>();
		nameLe.minWidth = 44f;
		nameLe.preferredHeight = 20f;

		TextMeshProUGUI coordsLbl = UiPrimitives.CreateLabel(rowGo.transform, string.Empty, 11f, ScreenTheme.TextMuted);
		coordsLbl.alignment = TextAlignmentOptions.MidlineRight;
		coordsLbl.enableWordWrapping = false;
		coordsLbl.overflowMode = TextOverflowModes.Ellipsis;
		coordsLbl.raycastTarget = false;
		LayoutElement coordsLe = coordsLbl.gameObject.AddComponent<LayoutElement>();
		coordsLe.flexibleWidth = 1f;
		coordsLe.preferredHeight = 20f;

		row.Root = rowGo;
		row.Button = btn;
		row.NameLabel = nameLbl;
		row.CoordsLabel = coordsLbl;
		return row;
	}
}
