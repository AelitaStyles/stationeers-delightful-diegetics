// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Tools;

/// <summary>
/// Thin adapter over <see cref="MonochromeLcdListView"/> displaying distance-sorted logic screw
/// candidates inside the handheld Labeller's monochrome green LCD canvas.
/// </summary>
internal sealed class LabellerScrewPickerView {
	private readonly MonochromeLcdListView _list = new(visibleRowCount: 3);

	/// <summary><c>true</c> when at least one filtered option is currently highlighted.</summary>
	public bool HasSelection => _list.HasSelection;

	/// <summary>Opens the picker inside <paramref name="surfaceRoot"/> with distance-sorted device options.</summary>
	public void Open(Transform surfaceRoot, string screwLabel, List<ScrewDeviceOption> options, Action<long> onRowConfirmed) {
		List<MonochromeLcdListItem> items = new(options?.Count ?? 0);
		if (options != null) {
			for (int i = 0; i < options.Count; i++) {
				ScrewDeviceOption opt = options[i];
				string dist = opt.IsClearOption ? string.Empty : LabellerScrewQuery.FormatDistance(opt.DistanceMetres);
				items.Add(new MonochromeLcdListItem(opt.ReferenceId, opt.DisplayName, dist, opt.PrefabName, opt.IsCurrent));
			}
		}
		_list.Open(surfaceRoot, screwLabel, items, onRowConfirmed);
	}

	/// <summary>Hides the picker without destroying its cached UI hierarchy.</summary>
	public void Hide() => _list.Hide();

	/// <summary>Returns the currently highlighted option's ReferenceId (<c>0</c> for clear), if any.</summary>
	public bool TryGetSelectedReferenceId(out long referenceId) => _list.TryGetSelectedId(out referenceId);

	/// <summary>Formats the status bar header with screw name and current list position.</summary>
	public string FormatHeader() => _list.FormatHeader();

	/// <summary>Polls mouse wheel, arrow keys, and live filter typing while the picker is open.</summary>
	public bool PollInput() => _list.PollInput();
}
