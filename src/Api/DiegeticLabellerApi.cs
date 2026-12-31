// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Tools;

namespace DelightfulDiegetics.Api;

/// <summary>
/// Public cross-mod API allowing external mods (such as <c>AuthorisedPersonnel</c>) to open
/// Delightful Diegetics' handheld diegetic Labeller picker UI without a hard assembly dependency.
/// </summary>
public static class DiegeticLabellerApi {
	/// <summary>
	/// Opens the diegetic Labeller screw-picker list UI on <paramref name="labeller"/> with custom
	/// <paramref name="options"/> (<c>(Id, Label, IsSelected)</c>). Returns <c>false</c> when the
	/// diegetic Labeller screen is disabled or unavailable so callers can fall back to a modal.
	/// </summary>
	public static bool TryOpenOptionPicker(
		Labeller labeller,
		string title,
		IReadOnlyList<(long Id, string Label, bool IsSelected)> options,
		Action<long> onCommit
	) {
		if (GameManager.IsBatchMode
			|| !DiegeticsConfig.IsDiegeticLabellerScreenEnabled
			|| labeller == null
			|| options == null
			|| options.Count == 0) {
			return false;
		}

		LabellerScreenController controller = LabellerScreenController.EnsureAttached(labeller);
		if (controller == null) {
			return false;
		}

		List<ScrewDeviceOption> list = new(options.Count);
		for (int i = 0; i < options.Count; i++) {
			var (id, label, isSelected) = options[i];
			list.Add(new ScrewDeviceOption(id, 0, label ?? string.Empty, string.Empty, 0f, isClearOption: id == 0L, isCurrent: isSelected));
		}

		controller.BeginSelectDevice(title ?? "SELECT", list, onCommit);
		return true;
	}
}
