// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.UI;
using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Session-local saved GPS coordinate waypoint.</summary>
internal sealed class GpsWaypoint {
	public string Label;
	public Vector3Int Coords;
}

/// <summary>
/// UIKit screen adapter for vanilla <see cref="Gps"/> Tablet Cartridges.
/// Features a full-width high-visibility X/Y/Z coordinate strip across the top, paired with a
/// live vector bearing compass and session waypoint logger underneath.
/// </summary>
internal sealed class GpsAdapter : CartridgeScreenAdapter {
	private static readonly List<GpsWaypoint> SessionWaypoints = new();
	private static int NextWaypointNumber = 1;

	private readonly Gps _gps;
	private GpsView _view;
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
		_view = new GpsView(
			content,
			onMarkHere: OnMarkHere,
			onDeleteSelected: OnDeleteSelected,
			onSelectWaypoint: OnSelectWaypoint
		);
		ScrollView = _view.ScrollRect;
	}

	/// <inheritdoc />
	public override void Refresh() {
		if (_gps == null || _view == null) {
			return;
		}

		Vector3 pos = _gps.GetLocation();
		string regionName = CartridgeUiHelpers.ResolveRegionName(pos);
		_view.SetPositionAndRegion(pos, regionName);

		if (_selectedIndex >= SessionWaypoints.Count) {
			_selectedIndex = SessionWaypoints.Count - 1;
		}

		_view.RenderWaypointList(SessionWaypoints, _selectedIndex);
		RefreshBearing(pos);
	}

	/// <summary>Updates distance and compass bearing towards the selected waypoint from <paramref name="currentPos"/>.</summary>
	private void RefreshBearing(Vector3 currentPos) {
		if (_selectedIndex < 0 || _selectedIndex >= SessionWaypoints.Count) {
			_view.ShowNoTarget();
			return;
		}

		GpsWaypoint wp = SessionWaypoints[_selectedIndex];
		Vector3 target = new(wp.Coords.x, wp.Coords.y, wp.Coords.z);
		float dist = Vector3.Distance(currentPos, target);
		Vector3 delta = target - currentPos;
		bool atTarget = new Vector2(delta.x, delta.z).magnitude < 1.5f;

		if (atTarget) {
			_view.ShowBearing(wp.Label, "HERE", atTarget: true, clockwiseDeg: 0f);
			return;
		}

		Vector3 forward = ResolveForwardDirection(_gps);
		float targetAngle = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
		float facingAngle = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
		float clockwiseDeg = Mathf.DeltaAngle(facingAngle, targetAngle);
		_view.ShowBearing(wp.Label, CartridgeFormatting.FormatDistanceMetres(dist), atTarget: false, clockwiseDeg);
	}

	private static Vector3 ResolveForwardDirection(Gps gps) {
		if (gps.RootParent is Entity entity) {
			return entity.EntityForward;
		}
		if (gps.RootParent != null && gps.RootParent.ThingTransform != null) {
			return gps.RootParent.ThingTransform.forward;
		}
		return Vector3.forward;
	}

	private static int AddSessionWaypoint(Vector3Int coords) {
		SessionWaypoints.Add(new GpsWaypoint {
			Label = $"WP {NextWaypointNumber++}",
			Coords = coords
		});
		return SessionWaypoints.Count - 1;
	}

	private void OnMarkHere() {
		if (_gps == null) {
			return;
		}
		Vector3 pos = _gps.GetLocation();
		Vector3Int rounded = new(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y), Mathf.RoundToInt(pos.z));
		_selectedIndex = AddSessionWaypoint(rounded);
		Refresh();
	}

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

	private void OnSelectWaypoint(int index) {
		_selectedIndex = _selectedIndex == index ? -1 : index;
		Refresh();
	}
}

/// <summary>2D vector bearing compass dial for navigating back to a logged static GPS waypoint.</summary>
internal sealed class GpsBearingGraphic : MaskableGraphic {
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
		DrawTicks(vh, center, r, thin, bold);
		DrawIndicator(vh, center, r, bold);
	}

	private static void DrawTicks(VertexHelper vh, Vector2 center, float r, float thin, float bold) {
		for (int i = 0; i < 8; i++) {
			float a = i * (Mathf.PI * 0.25f);
			bool isForward = i == 0;
			bool isMajor = (i % 2) == 0;
			float inner = r - (isMajor ? r * 0.16f : r * 0.10f);
			float outer = r + (isForward ? r * 0.10f : 0f);
			VectorMeshHelpers.AddLine(
				vh,
				VectorMeshHelpers.CirclePoint(center, a, inner),
				VectorMeshHelpers.CirclePoint(center, a, outer),
				isForward ? bold : thin,
				isMajor ? MajorTickColor : MinorTickColor
			);
		}
	}

	private void DrawIndicator(VertexHelper vh, Vector2 center, float r, float bold) {
		if (!_hasBearing) {
			VectorMeshHelpers.AddDisc(vh, center, r * 0.08f, CenterDotColor);
			return;
		}
		if (_atTarget) {
			VectorMeshHelpers.AddDisc(vh, center, r * 0.16f, ArrowColor);
			return;
		}

		Vector2 dir = new(Mathf.Sin(_clockwiseAngleRad), Mathf.Cos(_clockwiseAngleRad));
		float perpX = dir.y;
		float perpY = -dir.x;
		Vector2 right = new(perpX, perpY);

		Vector2 tip = center + dir * (r * 0.72f);
		Vector2 tail = center - dir * (r * 0.34f);
		Vector2 wingBase = center + dir * (r * 0.30f);
		float wingSpan = r * 0.28f;

		VectorMeshHelpers.AddLine(vh, tail, center + dir * (r * 0.48f), bold * 1.15f, ArrowColor);
		VectorMeshHelpers.AddTriangle(vh, tip, wingBase - right * wingSpan, wingBase + right * wingSpan, ArrowColor);
	}
}

/// <summary>Pooled UI row widgets for a single saved GPS waypoint button.</summary>
internal sealed class GpsWaypointRow {
	private static readonly Color SelectedCoordsColor = UiTheme.Rgb(58, 62, 70);

	public GameObject Root;
	public Button Button;
	public TextMeshProUGUI NameLabel;
	public TextMeshProUGUI CoordsLabel;
	public int Index;
	public bool IsBound;
	public bool BoundSelected;

	/// <summary>Creates a new pooled waypoint row under <paramref name="parent"/>.</summary>
	public static GpsWaypointRow Create(Transform parent, Action<int> onSelect) {
		GpsWaypointRow row = new();
		GameObject rowGo = UiPrimitives.CreateChild(
			parent, "WaypointRow", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		Image bg = UiPrimitives.ConfigureSlicedImage(rowGo.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white, raycastTarget: true);
		Button btn = UiPrimitives.ConfigureButton(rowGo.GetComponent<Button>(), bg, ScreenTheme.RowColors, () => onSelect(row.Index));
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

	/// <summary>Binds this row to <paramref name="waypoint"/> at <paramref name="index"/>.</summary>
	public void Bind(GpsWaypoint waypoint, int index, bool selected) {
		Root.SetActive(true);
		Index = index;
		NameLabel.text = waypoint.Label;
		CoordsLabel.text = $"{waypoint.Coords.x}, {waypoint.Coords.y}, {waypoint.Coords.z}";

		if (!IsBound || BoundSelected != selected) {
			Button.colors = selected
				? ScreenTheme.InteractiveColors(ScreenVariant.Light)
				: ScreenTheme.RowColors;
			IsBound = true;
			BoundSelected = selected;
		}
		NameLabel.color = selected ? ScreenTheme.TextDark : ScreenTheme.TextPrimary;
		CoordsLabel.color = selected ? SelectedCoordsColor : ScreenTheme.TextMuted;
	}
}

/// <summary>Builds static compass and waypoint column widgets for <see cref="GpsView"/>.</summary>
internal static class GpsLayout {
	/// <summary>Builds the left bearing compass column.</summary>
	public static (TextMeshProUGUI TargetName, GpsBearingGraphic Compass, TextMeshProUGUI Distance) BuildCompassColumn(Transform parent) {
		GameObject compassWell = ScreenLayoutBuilder.CreateWell(
			parent, "BearingWell", verticalLayout: true, padding: 8, spacing: 3f);
		LayoutElement compassLe = compassWell.GetComponent<LayoutElement>();
		compassLe.flexibleWidth = 0f;
		compassLe.minWidth = 122f;
		compassLe.preferredWidth = 122f;
		compassLe.flexibleHeight = 1f;
		VerticalLayoutGroup compassVlg = compassWell.GetComponent<VerticalLayoutGroup>();
		compassVlg.childForceExpandWidth = false;
		compassVlg.childForceExpandHeight = false;
		compassVlg.childAlignment = TextAnchor.MiddleCenter;

		TextMeshProUGUI targetName = UiPrimitives.CreateLabel(compassWell.transform, "WAYPOINT", 10f, ScreenTheme.TextMuted, FontStyles.Bold);
		targetName.alignment = TextAlignmentOptions.Center;
		targetName.enableWordWrapping = false;
		targetName.raycastTarget = false;
		UiPrimitives.SetFixedHeight(targetName.gameObject.AddComponent<LayoutElement>(), 14f, flexibleWidth: 1f);

		GameObject dialGo = UiPrimitives.CreateChild(
			compassWell.transform, "Dial", typeof(RectTransform), typeof(GpsBearingGraphic), typeof(LayoutElement));
		GpsBearingGraphic compass = dialGo.GetComponent<GpsBearingGraphic>();
		compass.raycastTarget = false;
		UiPrimitives.SetFixedSize(dialGo.GetComponent<LayoutElement>(), 88f, 88f);

		TextMeshProUGUI distance = UiPrimitives.CreateLabel(compassWell.transform, "-", 16f, ScreenTheme.TextMuted, FontStyles.Bold);
		distance.alignment = TextAlignmentOptions.Center;
		distance.enableWordWrapping = false;
		distance.enableAutoSizing = true;
		distance.fontSizeMin = 11f;
		distance.fontSizeMax = 17f;
		distance.raycastTarget = false;
		UiPrimitives.SetFixedHeight(distance.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		return (targetName, compass, distance);
	}

	/// <summary>Builds the right waypoint toolbar and scroll list column.</summary>
	public static (Button DeleteBtn, ScrollRect Scroll, RectTransform ListContent, TextMeshProUGUI EmptyLabel) BuildWaypointColumn(
		Transform parent,
		Action onMarkHere,
		Action onDeleteSelected
	) {
		GameObject rightCol = UiPrimitives.CreateChild(
			parent, "LogCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(rightCol.GetComponent<VerticalLayoutGroup>(), spacing: 5f);
		LayoutElement rightLe = rightCol.GetComponent<LayoutElement>();
		rightLe.flexibleWidth = 1f;
		rightLe.flexibleHeight = 1f;

		GameObject toolbar = ScreenBuilder.CreateRow(rightCol.transform, "WpToolbar", height: 24f, spacing: 5f);
		CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "+ Mark Position", onMarkHere, height: 24f, fontSize: 11f, variant: ScreenVariant.Neutral);
		Button deleteBtn = CartridgeUiHelpers.CreateCompactButton(toolbar.transform, "Delete", onDeleteSelected, width: 58f, height: 24f, fontSize: 10.5f, variant: ScreenVariant.Neutral);

		var (scrollRect, listContent, _, _) = ScreenListBuilder.Create(
			rightCol.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		TextMeshProUGUI emptyLabel = ScreenLayoutBuilder.CreateFooterLabel(listContent, "No waypoints", fontSize: 12f, height: 96f);

		return (deleteBtn, scrollRect, listContent, emptyLabel);
	}
}

/// <summary>UIKit view hierarchy for <see cref="GpsAdapter"/>.</summary>
internal sealed class GpsView {
	private readonly List<GpsWaypointRow> _rowPool = new();
	private readonly Action<int> _onSelectWaypoint;
	private readonly TextMeshProUGUI _regionBadge;
	private readonly TextMeshProUGUI _xValue;
	private readonly TextMeshProUGUI _yValue;
	private readonly TextMeshProUGUI _zValue;
	private readonly GpsBearingGraphic _compass;
	private readonly TextMeshProUGUI _distanceLabel;
	private readonly TextMeshProUGUI _targetNameLabel;
	private readonly Button _deleteButton;
	private readonly RectTransform _listContent;
	private readonly TextMeshProUGUI _emptyLabel;

	/// <summary>Scroll view for the saved waypoint list.</summary>
	public ScrollRect ScrollRect { get; }

	/// <summary>Builds the GPS tablet screen inside <paramref name="content"/>.</summary>
	public GpsView(
		RectTransform content,
		Action onMarkHere,
		Action onDeleteSelected,
		Action<int> onSelectWaypoint
	) {
		_onSelectWaypoint = onSelectWaypoint;
		(_, _regionBadge, _) = CartridgeUiHelpers.CreateHeader(content, "GPS");
		(_xValue, _yValue, _zValue) = CartridgeUiHelpers.CreateHeroCoordsWell(content);

		GameObject lowerRow = ScreenBuilder.CreateRow(content, "WaypointSection", height: -1f, spacing: 8f);
		lowerRow.GetComponent<LayoutElement>().flexibleHeight = 1f;

		(_targetNameLabel, _compass, _distanceLabel) = GpsLayout.BuildCompassColumn(lowerRow.transform);
		(_deleteButton, ScrollRect, _listContent, _emptyLabel) = GpsLayout.BuildWaypointColumn(lowerRow.transform, onMarkHere, onDeleteSelected);
	}

	/// <summary>Updates the X/Y/Z hero coordinate strip and region badge.</summary>
	public void SetPositionAndRegion(Vector3 pos, string regionName) {
		_xValue.text = Mathf.RoundToInt(pos.x).ToString();
		_yValue.text = Mathf.RoundToInt(pos.y).ToString();
		_zValue.text = Mathf.RoundToInt(pos.z).ToString();

		bool showRegion = !string.IsNullOrEmpty(regionName) && !string.Equals(regionName, "None", StringComparison.OrdinalIgnoreCase);
		_regionBadge.gameObject.SetActive(showRegion);
		if (showRegion) {
			_regionBadge.text = regionName;
		}
	}

	/// <summary>Refreshes the pooled waypoint list and delete button state.</summary>
	public void RenderWaypointList(List<GpsWaypoint> waypoints, int selectedIndex) {
		_emptyLabel.gameObject.SetActive(waypoints.Count == 0);
		_deleteButton.interactable = selectedIndex >= 0 && selectedIndex < waypoints.Count;

		while (_rowPool.Count < waypoints.Count) {
			_rowPool.Add(GpsWaypointRow.Create(_listContent, _onSelectWaypoint));
		}

		for (int i = 0; i < _rowPool.Count; i++) {
			if (i >= waypoints.Count) {
				_rowPool[i].Root.SetActive(false);
			} else {
				_rowPool[i].Bind(waypoints[i], i, i == selectedIndex);
			}
		}
	}

	/// <summary>Displays the idle compass state when no waypoint is selected.</summary>
	public void ShowNoTarget() {
		_targetNameLabel.text = "NO TARGET";
		_targetNameLabel.color = ScreenTheme.TextMuted;
		_distanceLabel.text = "-";
		_distanceLabel.color = ScreenTheme.TextMuted;
		_compass?.SetState(hasBearing: false, atTarget: false, clockwiseAngleDeg: 0f);
	}

	/// <summary>Displays active bearing, distance, and compass arrow toward a waypoint.</summary>
	public void ShowBearing(string label, string distanceText, bool atTarget, float clockwiseDeg) {
		_targetNameLabel.text = label;
		_targetNameLabel.color = ScreenTheme.TextPrimary;
		_distanceLabel.text = distanceText;
		_distanceLabel.color = ScreenTheme.TextPrimary;
		_compass?.SetState(hasBearing: true, atTarget: atTarget, clockwiseAngleDeg: clockwiseDeg);
	}
}
