// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using Stationeers.PrefabKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Icon kind rendered by <see cref="DoorIconGraphic"/> inside door and airlock panels.
/// </summary>
internal enum DoorIconKind {
	/// <summary>MDI open padlock icon.</summary>
	Unlocked,

	/// <summary>MDI closed padlock icon.</summary>
	Locked,

	/// <summary>MDI cog icon for settings and permissions.</summary>
	Permissions,

	/// <summary>ISO 7010 W001 warning triangle.</summary>
	Override,

	/// <summary>ISO 7010 P001 prohibition symbol.</summary>
	Forbidden,

	/// <summary>ISO right directional arrow.</summary>
	ArrowIn,

	/// <summary>ISO left directional arrow.</summary>
	ArrowLeft
}

/// <summary>
/// Lazily loads and caches embedded ISO and MDI icon textures for <see cref="DoorIconGraphic"/>.
/// </summary>
internal static class DoorIsoIconTextures {
	private const string ResourcePrefix = "DelightfulDiegetics.Assets.Icons.";
	private static readonly Dictionary<string, Texture2D> Cache = new();

	/// <summary>Returns the embedded monochrome icon texture for <paramref name="kind"/>.</summary>
	public static Texture2D Get(DoorIconKind kind) {
		return kind switch {
			DoorIconKind.Unlocked => Load("Icon_MdiLockOpen.png"),
			DoorIconKind.Locked => Load("Icon_MdiLock.png"),
			DoorIconKind.Permissions => Load("Icon_MdiCog.png"),
			DoorIconKind.Override => Load("Icon_IsoW001.png"),
			DoorIconKind.Forbidden => Load("Icon_IsoP001.png"),
			DoorIconKind.ArrowIn => Load("Arrow_Right.png"),
			DoorIconKind.ArrowLeft => Load("Arrow_Left.png"),
			_ => null
		};
	}

	/// <summary>Destroys cached icon textures on prefab clear or shutdown.</summary>
	public static void Reset() {
		foreach (Texture2D tex in Cache.Values.Where(t => t != null)) {
			Object.Destroy(tex);
		}
		Cache.Clear();
	}

	private static Texture2D Load(string fileName) {
		if (Cache.TryGetValue(fileName, out Texture2D existing) && existing != null) {
			return existing;
		}
		byte[] bytes = EmbeddedAssetPack.ReadEmbeddedResource(typeof(DoorIsoIconTextures).Assembly, ResourcePrefix + fileName);
		if (bytes == null) {
			return null;
		}
		Texture2D tex = new(2, 2, TextureFormat.RGBA32, mipChain: true) {
			name = $"DD_DoorIcon_{fileName}",
			wrapMode = TextureWrapMode.Clamp,
			filterMode = FilterMode.Trilinear
		};
		if (!ImageConversion.LoadImage(tex, bytes, markNonReadable: true)) {
			Object.Destroy(tex);
			return null;
		}
		Cache[fileName] = tex;
		return tex;
	}
}

/// <summary>
/// Renders embedded monochrome ISO and MDI icon textures tinted by <see cref="Graphic.color"/>.
/// </summary>
internal sealed class DoorIconGraphic : MaskableGraphic {
	private DoorIconKind _kind;

	/// <summary>Active icon rendered by this graphic.</summary>
	public DoorIconKind Kind {
		get => _kind;
		set {
			if (_kind != value) {
				_kind = value;
				SetAllDirty();
			}
		}
	}

	/// <inheritdoc />
	public override Texture mainTexture {
		get {
			Texture2D tex = DoorIsoIconTextures.Get(_kind);
			return tex != null ? tex : s_WhiteTexture;
		}
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();
		Rect r = GetPixelAdjustedRect();
		float size = Mathf.Min(r.width, r.height);
		if (size < 4f) {
			return;
		}

		Vector2 c = r.center;
		float half = size * 0.5f;
		int start = vh.currentVertCount;
		UIVertex v = UIVertex.simpleVert;
		v.color = color;

		v.position = new Vector2(c.x - half, c.y - half); v.uv0 = new Vector2(0f, 0f); vh.AddVert(v);
		v.position = new Vector2(c.x - half, c.y + half); v.uv0 = new Vector2(0f, 1f); vh.AddVert(v);
		v.position = new Vector2(c.x + half, c.y + half); v.uv0 = new Vector2(1f, 1f); vh.AddVert(v);
		v.position = new Vector2(c.x + half, c.y - half); v.uv0 = new Vector2(1f, 0f); vh.AddVert(v);

		vh.AddTriangle(start, start + 1, start + 2);
		vh.AddTriangle(start, start + 2, start + 3);
	}
}

/// <summary>
/// Horizontal icon-row and icon-button factory for portrait door displays.
/// </summary>
internal static class DoorIconRowFactory {
	/// <summary>Creates the horizontal icon button row beneath the primary action pad.</summary>
	public static GameObject CreateIconRow(Transform parent, float height = 72f) {
		GameObject row = UiPrimitives.CreateChild(
			parent, "IconRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
		hlg.spacing = 8f;
		hlg.padding = new RectOffset(0, 0, 0, 0);
		hlg.childAlignment = TextAnchor.MiddleCenter;
		hlg.childControlWidth = true;
		hlg.childControlHeight = true;
		hlg.childForceExpandWidth = true;
		hlg.childForceExpandHeight = true;
		UiPrimitives.SetFixedHeight(row.GetComponent<LayoutElement>(), height, flexibleWidth: 1f);
		return row;
	}

	/// <summary>Creates a flat icon button carrying a <see cref="DoorIconGraphic"/>.</summary>
	public static (Button Button, DoorIconGraphic Icon) CreateIconButton(
		Transform parent,
		string name,
		DoorIconKind kind,
		Action onClick,
		ScreenVariant variant
	) {
		GameObject child = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));

		Image bg = UiPrimitives.ConfigureSlicedImage(child.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		Button btn = UiPrimitives.ConfigureButton(child.GetComponent<Button>(), bg, ScreenTheme.InteractiveColors(variant), onClick);
		ScreenAudio.Attach(child);
		ScreenLayoutBuilder.SetFlexibleLayout(child.GetComponent<LayoutElement>(), 1f, 1f);

		GameObject iconGo = UiPrimitives.CreateChild(child.transform, "Icon", typeof(RectTransform), typeof(DoorIconGraphic));
		RectTransform iconRt = iconGo.GetComponent<RectTransform>();
		UiPrimitives.StretchFull(iconRt);
		iconRt.offsetMin = new Vector2(14f, 14f);
		iconRt.offsetMax = new Vector2(-14f, -14f);

		DoorIconGraphic icon = iconGo.GetComponent<DoorIconGraphic>();
		icon.Kind = kind;
		icon.color = ScreenTheme.GetVariantColors(variant).text;
		icon.raycastTarget = false;
		return (btn, icon);
	}

	/// <summary>
	/// Creates a compact toolbar icon button (fixed or flexible width) carrying a centred <see cref="DoorIconGraphic"/>.
	/// </summary>
	public static (Button Button, DoorIconGraphic Icon) CreateCompactIconButton(
		Transform parent,
		string name,
		DoorIconKind kind,
		Action onClick,
		ScreenVariant variant,
		float width = 34f,
		float height = 32f,
		float iconPadding = 6f
	) {
		GameObject child = UiPrimitives.CreateChild(
			parent, name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));

		Image bg = UiPrimitives.ConfigureSlicedImage(child.GetComponent<Image>(), ScreenAssets.FlatFill, Color.white);
		Button btn = UiPrimitives.ConfigureButton(child.GetComponent<Button>(), bg, ScreenTheme.InteractiveColors(variant), onClick);
		ScreenAudio.Attach(child);
		UiPrimitives.SetFixedSize(child.GetComponent<LayoutElement>(), width, height);

		GameObject iconGo = UiPrimitives.CreateChild(child.transform, "Icon", typeof(RectTransform), typeof(DoorIconGraphic));
		RectTransform iconRt = iconGo.GetComponent<RectTransform>();
		UiPrimitives.StretchFull(iconRt);
		iconRt.offsetMin = new Vector2(iconPadding, iconPadding);
		iconRt.offsetMax = new Vector2(-iconPadding, -iconPadding);

		DoorIconGraphic icon = iconGo.GetComponent<DoorIconGraphic>();
		icon.Kind = kind;
		icon.color = ScreenTheme.GetVariantColors(variant).text;
		icon.raycastTarget = false;
		return (btn, icon);
	}

	/// <summary>Updates glyph, variant colour, and interactable tinting on a door panel icon button.</summary>
	public static void SetIconButtonState(
		Button btn,
		DoorIconGraphic icon,
		DoorIconKind kind,
		ScreenVariant variant,
		bool interactable
	) {
		if (btn == null || icon == null) {
			return;
		}
		btn.interactable = interactable;
		btn.colors = ScreenTheme.InteractiveColors(variant);
		icon.Kind = kind;
		Color baseCol = ScreenTheme.GetVariantColors(variant).text;
		icon.color = interactable ? baseCol : UiTheme.WithAlpha(baseCol, 0.40f);
	}
}
