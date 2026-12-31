// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Modals;

/// <summary>
/// Builds Page 1 (HUD presets &amp; interface toggles) of <see cref="DiegeticWelcomeModal"/>.
/// </summary>
internal static class WelcomeModalHudPageBuilder {
	/// <summary>
	/// Constructs Page 1 and populates the Page 1 widget references on <paramref name="ui"/>.
	/// </summary>
	public static void Build(
		Transform content,
		WelcomeModalUiRefs ui,
		WelcomeWizardSettings initial,
		WelcomeModalCallbacks cb
	) {
		ui.Page1Root = ModalBuilder.CreateSection(content, "Page1_Hud", spacing: 10f);

		GameObject cardsRow = ModalBuilder.CreateRow(ui.Page1Root.transform, "PresetCardsRow", 206f, 10f);
		AddCard(cardsRow.transform, ui, HudPreset.None, "None", "Vanilla HUD. Nothing hidden.", cb.OnPresetSelected);
		AddCard(cardsRow.transform, ui, HudPreset.Basic, "Basic", "Hides portrait and helper hints. Keeps vitals and world info.", cb.OnPresetSelected);
		AddCard(cardsRow.transform, ui, HudPreset.Normal, "Normal", "Hides portrait, hints, vitals, world info, and compass.", cb.OnPresetSelected);
		AddCard(cardsRow.transform, ui, HudPreset.Immersive, "Immersive", "Hides 2D HUD panels. Uses helmet visor HUD and suit alerts.", cb.OnPresetSelected);

		Transform togglesBox = WelcomeModalPrimitives.CreateRecessedBox(ui.Page1Root.transform, "TogglesBox", spacing: 6f, paddingY: 10);
		ui.ContextualToggle = WelcomeModalPrimitives.AddOptionToggle(togglesBox, "Auto-hide HUD (Alt to Unhide)", initial.ContextualHud, cb.OnContextualChanged);
		ui.InlineInputsToggle = WelcomeModalPrimitives.AddOptionToggle(togglesBox, "Type directly on Consoles", initial.InlineInputs, cb.OnInlineInputsChanged);
		ui.BlockStationpediaToggle = WelcomeModalPrimitives.AddOptionToggle(togglesBox, "In-world Stationpedia only (Disable F1)", initial.BlockStationpedia, cb.OnBlockStationpediaChanged);
	}

	private static void AddCard(
		Transform parent,
		WelcomeModalUiRefs ui,
		HudPreset preset,
		string title,
		string description,
		System.Action<HudPreset> onSelected
	) {
		WelcomePresetCard card = WelcomePresetCardBuilder.CreateCard(parent, preset, title, description, onSelected);
		ui.Resources.Track(card.PreviewTex);
		ui.Cards.Add(card);
	}
}
