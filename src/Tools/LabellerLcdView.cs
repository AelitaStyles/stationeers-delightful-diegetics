// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Cartridges;
using DelightfulDiegetics.Compat;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Resolves idle header, primary, and secondary readout strings for the handheld Labeller LCD
/// from active Signage picker links or the player's currently aimed <see cref="Thing"/>.
/// </summary>
internal static class LabellerIdleFormatter {
	/// <summary>Resolved idle text snapshot for the monochrome Labeller LCD.</summary>
	public readonly struct IdleSnapshot {
		public readonly string Header;
		public readonly string Primary;
		public readonly string Secondary;
		public readonly bool Muted;

		/// <summary>Initialises an idle display snapshot.</summary>
		public IdleSnapshot(string header, string primary, string secondary, bool muted) {
			Header = header;
			Primary = primary;
			Secondary = secondary;
			Muted = muted;
		}
	}

	/// <summary>Computes the idle LCD text snapshot for <paramref name="labeller"/>.</summary>
	public static IdleSnapshot Resolve(Labeller labeller, bool isHeldLocally, ref Thing linkedTarget) {
		if (isHeldLocally && TryResolveSignageLink(linkedTarget, out IdleSnapshot linkSnapshot)) {
			return linkSnapshot;
		}
		linkedTarget = null;

		Thing hovered = GetHoveredThing(isHeldLocally);
		if (hovered.IsAlive() && hovered != labeller) {
			return BuildHoveredSnapshot(hovered);
		}

		return new IdleSnapshot(
			header: string.Empty,
			primary: isHeldLocally ? "NO TARGET" : string.Empty,
			secondary: null,
			muted: true
		);
	}

	/// <summary>Returns the active Signage picker link readout when a Signage picker modal is open.</summary>
	private static bool TryResolveSignageLink(Thing linkedTarget, out IdleSnapshot snapshot) {
		string activeLink = SignageCompat.GetActivePickerLink();
		if (string.IsNullOrEmpty(activeLink)) {
			snapshot = default;
			return false;
		}

		Thing linked = linkedTarget.IsAlive() ? linkedTarget : GetHoveredThing(isHeldLocally: true);
		string targetName = ResolveThingDisplayName(linked);
		snapshot = new IdleSnapshot(
			header: activeLink,
			primary: !string.IsNullOrEmpty(targetName) ? targetName : "CONNECTED",
			secondary: null,
			muted: false
		);
		return true;
	}

	/// <summary>Builds the idle snapshot for the currently hovered world object.</summary>
	private static IdleSnapshot BuildHoveredSnapshot(Thing hovered) {
		string prefabName = hovered.SourcePrefab != null && !string.IsNullOrEmpty(hovered.SourcePrefab.DisplayName)
			? hovered.SourcePrefab.DisplayName
			: hovered.PrefabName;
		string displayName = !string.IsNullOrEmpty(hovered.DisplayName) ? hovered.DisplayName : prefabName;

		bool hasCustomName = !string.IsNullOrEmpty(prefabName)
			&& !string.Equals(displayName, prefabName, StringComparison.OrdinalIgnoreCase);
		string header = hasCustomName ? prefabName.ToUpperInvariant() : string.Empty;

		string secondary = null;
		if (hovered is ISetable setable && setable.CanLogicRead(LogicType.Setting)) {
			double val = setable.GetLogicValue(LogicType.Setting);
			secondary = $"SET  {CartridgeFormatting.FormatLogicValue(val)}";
		}

		return new IdleSnapshot(header, displayName ?? string.Empty, secondary, muted: false);
	}

	/// <summary>Returns the currently aimed cursor thing when held locally, or <c>null</c>.</summary>
	private static Thing GetHoveredThing(bool isHeldLocally) =>
		isHeldLocally && CursorManager.Instance != null ? CursorManager.CursorThing : null;

	/// <summary>Returns the best non-empty display name for <paramref name="thing"/>, or empty if destroyed.</summary>
	private static string ResolveThingDisplayName(Thing thing) {
		if (!thing.IsAlive()) {
			return string.Empty;
		}
		if (!string.IsNullOrEmpty(thing.DisplayName)) {
			return thing.DisplayName;
		}
		if (thing.SourcePrefab != null && !string.IsNullOrEmpty(thing.SourcePrefab.DisplayName)) {
			return thing.SourcePrefab.DisplayName;
		}
		return thing.PrefabName ?? string.Empty;
	}
}

/// <summary>Built widget references for <see cref="LabellerLcdView"/>.</summary>
internal readonly struct LabellerLcdWidgets {
	public readonly Canvas Canvas;
	public readonly GraphicRaycaster Raycaster;
	public readonly Transform ScreenTransform;
	public readonly Transform SurfaceRoot;
	public readonly TextMeshProUGUI HeaderLabel;
	public readonly TextMeshProUGUI BatteryLabel;
	public readonly Image[] BatterySegments;
	public readonly GameObject IdleBodyRoot;
	public readonly TextMeshProUGUI IdlePrimaryLabel;
	public readonly TextMeshProUGUI IdleSecondaryLabel;

	/// <summary>Initialises LCD canvas widget references.</summary>
	public LabellerLcdWidgets(
		Canvas canvas,
		GraphicRaycaster raycaster,
		Transform screenTransform,
		Transform surfaceRoot,
		TextMeshProUGUI headerLabel,
		TextMeshProUGUI batteryLabel,
		Image[] batterySegments,
		GameObject idleBodyRoot,
		TextMeshProUGUI idlePrimaryLabel,
		TextMeshProUGUI idleSecondaryLabel
	) {
		Canvas = canvas;
		Raycaster = raycaster;
		ScreenTransform = screenTransform;
		SurfaceRoot = surfaceRoot;
		HeaderLabel = headerLabel;
		BatteryLabel = batteryLabel;
		BatterySegments = batterySegments;
		IdleBodyRoot = idleBodyRoot;
		IdlePrimaryLabel = idlePrimaryLabel;
		IdleSecondaryLabel = idleSecondaryLabel;
	}
}

/// <summary>Builds the WorldSpace monochrome LCD canvas and layout hierarchy on <c>ItemLabeller</c>.</summary>
internal static class LabellerLcdCanvasBuilder {
	// Exact local geometry of ItemLabeller Mesh SubMesh 2 (ColorGreen):
	// centre = (0.01583, 0.16075, 0), outward normal = (0.940, 0.341, 0) (~19.93 deg upward tilt),
	// full submesh = 0.130m wide (Z) x 0.058m tall; inset to clear the 1.6cm rounded corners.
	private static readonly Vector3 LcdLocalPos = new(0.0164f, 0.1610f, 0f);
	private static readonly Vector3 LcdForward = new(-0.940f, -0.341f, 0f);
	private static readonly Vector3 LcdUp = new(-0.341f, 0.940f, 0f);
	private static readonly Vector2 LcdSizeMetres = new(0.118f, 0.048f);

	/// <summary>Local rotation aligning canvases flush with the Labeller's tilted LCD face.</summary>
	public static Quaternion PanelRotation => Quaternion.LookRotation(LcdForward, LcdUp);

	/// <summary>Mounts the WorldSpace monochrome LCD canvas flush with the Labeller's green screen face.</summary>
	public static LabellerLcdWidgets Build(Transform bodyTransform) {
		GameObject canvasGo = new("DD_LabellerLcd");
		canvasGo.transform.SetParent(bodyTransform, worldPositionStays: false);
		canvasGo.transform.localPosition = LcdLocalPos;
		canvasGo.transform.localRotation = PanelRotation;

		const float refWidth = 320f;
		float refHeight = Mathf.Round(refWidth * (LcdSizeMetres.y / LcdSizeMetres.x));
		float worldScale = LcdSizeMetres.x / refWidth;
		canvasGo.transform.localScale = new Vector3(worldScale, worldScale, worldScale);

		Canvas canvas = canvasGo.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.WorldSpace;
		canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;

		GraphicRaycaster raycaster = canvasGo.AddComponent<GraphicRaycaster>();
		raycaster.enabled = false;

		CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
		scaler.dynamicPixelsPerUnit = 10f;

		RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();
		canvasRect.sizeDelta = new Vector2(refWidth, refHeight);

		Transform surfaceRoot = MonochromeLcdBuilder.CreateSurface(
			canvasGo.transform, "LcdSurface", spacing: 2f, padding: new RectOffset(10, 10, 6, 6)).transform;

		BuildStatusHeaderBar(surfaceRoot, out TextMeshProUGUI headerLabel, out TextMeshProUGUI batteryLabel, out Image[] batterySegments);
		BuildIdleBody(surfaceRoot, out GameObject idleBodyRoot, out TextMeshProUGUI idlePrimaryLabel, out TextMeshProUGUI idleSecondaryLabel);

		return new LabellerLcdWidgets(
			canvas,
			raycaster,
			canvasGo.transform,
			surfaceRoot,
			headerLabel,
			batteryLabel,
			batterySegments,
			idleBodyRoot,
			idlePrimaryLabel,
			idleSecondaryLabel
		);
	}

	/// <summary>Builds the top monochrome header bar with mode/prefab label and 4-segment battery glyph.</summary>
	private static void BuildStatusHeaderBar(
		Transform parent,
		out TextMeshProUGUI headerLabel,
		out TextMeshProUGUI batteryLabel,
		out Image[] batterySegments
	) {
		GameObject barGo = UiPrimitives.CreateChild(
			parent, "StatusHeader", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureHorizontalLayout(
			barGo.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(barGo.GetComponent<LayoutElement>(), 24f, flexibleWidth: 1f);

		headerLabel = MonochromeLcdBuilder.CreateLabel(barGo.transform, string.Empty, 18f);
		LayoutElement headerLe = headerLabel.gameObject.AddComponent<LayoutElement>();
		headerLe.flexibleWidth = 1f;
		headerLe.preferredHeight = 24f;

		batteryLabel = MonochromeLcdBuilder.CreateLabel(
			barGo.transform, "100%", 18f, alignment: TextAlignmentOptions.MidlineRight);
		LayoutElement batTextLe = batteryLabel.gameObject.AddComponent<LayoutElement>();
		batTextLe.preferredHeight = 24f;

		(_, batterySegments) = MonochromeLcdBuilder.CreateSegmentedBattery(barGo.transform);
	}

	/// <summary>Builds the idle LCD body showing the currently aimed target or external Signage link.</summary>
	private static void BuildIdleBody(
		Transform parent,
		out GameObject idleBodyRoot,
		out TextMeshProUGUI idlePrimaryLabel,
		out TextMeshProUGUI idleSecondaryLabel
	) {
		idleBodyRoot = UiPrimitives.CreateChild(
			parent, "IdleBody", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		VerticalLayoutGroup vlg = idleBodyRoot.GetComponent<VerticalLayoutGroup>();
		UiPrimitives.ConfigureVerticalLayout(
			vlg, spacing: 2f, padding: new RectOffset(0, 0, 0, 0), alignment: TextAnchor.MiddleLeft
		);
		LayoutElement bodyLe = idleBodyRoot.GetComponent<LayoutElement>();
		bodyLe.flexibleWidth = 1f;
		bodyLe.flexibleHeight = 1f;

		idlePrimaryLabel = MonochromeLcdBuilder.CreateLabel(
			idleBodyRoot.transform, "NO TARGET", 32f, autoSize: true, minFontSize: 20f);
		LayoutElement priLe = idlePrimaryLabel.gameObject.AddComponent<LayoutElement>();
		priLe.flexibleWidth = 1f;

		idleSecondaryLabel = MonochromeLcdBuilder.CreateLabel(
			idleBodyRoot.transform, string.Empty, 17f, muted: true);
		LayoutElement secLe = idleSecondaryLabel.gameObject.AddComponent<LayoutElement>();
		secLe.flexibleWidth = 1f;
		idleSecondaryLabel.gameObject.SetActive(false);
	}
}

/// <summary>
/// Manages updates to the WorldSpace monochrome green LCD canvas mounted flush on <c>ItemLabeller</c>'s
/// tilted screen face (status header, segmented battery glyph, and idle target readout).
/// </summary>
internal sealed class LabellerLcdView {
	private LabellerLcdWidgets _widgets;
	private readonly LabellerScrewPickerView _screwPicker = new();

	/// <summary>Local rotation aligning canvases flush with the Labeller's tilted LCD face.</summary>
	public static Quaternion PanelRotation => LabellerLcdCanvasBuilder.PanelRotation;

	/// <summary>Current header string for the monochrome screw picker.</summary>
	public string ScrewPickerHeader => _screwPicker.FormatHeader();

	/// <summary>Opens the monochrome screw picker inside the LCD body.</summary>
	public void OpenScrewPicker(string screwLabel, List<ScrewDeviceOption> options, Action<long> onRowConfirmed) =>
		_screwPicker.Open(_widgets.SurfaceRoot, screwLabel, options, onRowConfirmed);

	/// <summary>Hides the monochrome screw picker.</summary>
	public void HideScrewPicker() => _screwPicker.Hide();

	/// <summary>Returns the currently highlighted screw device ReferenceId (<c>0</c> = clear), if any.</summary>
	public bool TryGetSelectedScrewDevice(out long referenceId) => _screwPicker.TryGetSelectedReferenceId(out referenceId);

	/// <summary>Polls screw picker navigation/filter input and updates the status header if changed.</summary>
	public void TickScrewPicker() {
		if (_screwPicker.PollInput()) {
			SetHeaderText(_screwPicker.FormatHeader());
		}
	}

	/// <summary>WorldSpace LCD canvas transform used for arm-IK aiming and thumb relaxation.</summary>
	public Transform ScreenTransform => _widgets.ScreenTransform;

	/// <summary>Root layout transform inside the LCD canvas for mounting the inline input field.</summary>
	public Transform SurfaceRoot => _widgets.SurfaceRoot;

	/// <summary>Canvas GameObject for registering with <see cref="ScreenLodBridge"/>.</summary>
	public GameObject CanvasGameObject => _widgets.Canvas != null ? _widgets.Canvas.gameObject : null;

	/// <summary><c>true</c> when the LCD canvas has been initialised and has a header label.</summary>
	public bool IsReady => _widgets.HeaderLabel != null;

	/// <summary><c>true</c> when the live canvas is active in the scene hierarchy.</summary>
	public bool IsLiveCanvasActive => _widgets.Canvas == null || _widgets.Canvas.gameObject.activeInHierarchy;

	/// <summary>Mounts the WorldSpace monochrome LCD canvas flush with the Labeller's green screen face.</summary>
	public void Build(Transform bodyTransform) {
		_widgets = LabellerLcdCanvasBuilder.Build(bodyTransform);
	}

	/// <summary>Binds the LCD canvas to the active rendering camera for world-space pointer raycasts.</summary>
	public void BindWorldCamera() {
		HandheldInspectIk.BindWorldCamera(_widgets.Canvas);
	}

	/// <summary>Updates canvas visibility or notifies ScreenLOD when power/config state changes.</summary>
	public void SetCanvasVisible(Thing owner, bool showScreen) {
		if (_widgets.Canvas == null) {
			return;
		}
		if (ScreenLodBridge.IsActive) {
			ScreenLodBridge.NotifyDirty(owner);
		} else {
			_widgets.Canvas.gameObject.SetActive(showScreen);
		}
	}

	/// <summary>Enables or disables the LCD canvas raycaster.</summary>
	public void SetRaycasterEnabled(bool enabled) {
		if (_widgets.Raycaster != null) {
			_widgets.Raycaster.enabled = enabled;
		}
	}

	/// <summary>Sets the top monochrome status header text.</summary>
	public void SetHeaderText(string text) {
		if (_widgets.HeaderLabel != null) {
			_widgets.HeaderLabel.text = text;
		}
	}

	/// <summary>Shows or hides the idle target readout body.</summary>
	public void SetIdleBodyActive(bool active) {
		if (_widgets.IdleBodyRoot != null) {
			_widgets.IdleBodyRoot.SetActive(active);
		}
	}

	/// <summary>Updates the header battery percentage and 4-segment LCD battery glyph.</summary>
	public void RefreshBatteryReadout(float? powerRatio) {
		if (_widgets.BatteryLabel == null) {
			return;
		}

		if (!powerRatio.HasValue) {
			_widgets.BatteryLabel.text = "---";
			MonochromeLcdBuilder.UpdateSegmentedBattery(_widgets.BatterySegments, 0f, hasBattery: false);
			return;
		}

		float ratio = Mathf.Clamp01(powerRatio.Value);
		int pct = Mathf.RoundToInt(ratio * 100f);
		_widgets.BatteryLabel.text = $"{pct}%";
		MonochromeLcdBuilder.UpdateSegmentedBattery(_widgets.BatterySegments, ratio, hasBattery: true);
	}

	/// <summary>Resolves and applies the idle LCD target readout for <paramref name="labeller"/>.</summary>
	public void RefreshIdleContent(Labeller labeller, bool isHeldLocally, ref Thing linkedTarget) {
		LabellerIdleFormatter.IdleSnapshot snapshot = LabellerIdleFormatter.Resolve(labeller, isHeldLocally, ref linkedTarget);
		if (_widgets.IdlePrimaryLabel == null || _widgets.IdleSecondaryLabel == null || _widgets.HeaderLabel == null) {
			return;
		}

		_widgets.HeaderLabel.text = snapshot.Header;
		_widgets.IdlePrimaryLabel.color = snapshot.Muted ? ScreenTheme.LcdInkMuted : ScreenTheme.LcdInk;
		_widgets.IdlePrimaryLabel.text = snapshot.Primary;

		bool hasSecondary = !string.IsNullOrEmpty(snapshot.Secondary);
		if (hasSecondary) {
			_widgets.IdleSecondaryLabel.text = snapshot.Secondary;
		}
		_widgets.IdleSecondaryLabel.gameObject.SetActive(hasSecondary);
	}
}
