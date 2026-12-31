// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Shared recessed container and option-toggle primitives for <see cref="DiegeticWelcomeModal"/> pages.
/// </summary>
internal static class WelcomeModalPrimitives {
	/// <summary>Creates a recessed vertical container panel inside the setup wizard.</summary>
	public static Transform CreateRecessedBox(Transform parent, string name, float spacing, int paddingY) {
		GameObject box = UiPrimitives.CreateChild(
			parent,
			name,
			typeof(RectTransform),
			typeof(Image),
			typeof(VerticalLayoutGroup),
			typeof(LayoutElement)
		);
		UiPrimitives.ConfigureSlicedImage(box.GetComponent<Image>(), UiAssets.RecessedSurface, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureVerticalLayout(
			box.GetComponent<VerticalLayoutGroup>(),
			spacing: spacing,
			padding: new RectOffset(14, 14, paddingY, paddingY)
		);
		box.GetComponent<LayoutElement>().flexibleWidth = 1f;
		return box.transform;
	}

	/// <summary>Creates a wide labelled checkbox toggle inside <paramref name="parent"/>.</summary>
	public static Toggle AddOptionToggle(Transform parent, string label, bool initialValue, Action<bool> onChanged) {
		Toggle toggle = ButtonBuilder.CreateCheckbox(parent, label, onChanged);
		TextMeshProUGUI lbl = toggle.GetComponentInChildren<TextMeshProUGUI>();
		if (lbl != null) {
			lbl.rectTransform.sizeDelta = new Vector2(680f, 22f);
		}
		toggle.SetIsOnWithoutNotify(initialValue);
		return toggle;
	}
}
