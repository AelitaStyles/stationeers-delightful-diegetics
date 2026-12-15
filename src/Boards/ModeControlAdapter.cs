// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit adapter for vanilla <see cref="ModeControl"/> circuitboards.
/// </summary>
internal sealed class ModeControlAdapter : LinkedCircuitboardAdapter {
	/// <summary>Creates a UIKit adapter for the given <see cref="ModeControl"/> board.</summary>
	public ModeControlAdapter(ModeControl board) : base(board) { }

	/// <inheritdoc />
	protected override string DefaultTitle => "MODE CONTROL";

	/// <inheritdoc />
	protected override (string title, ScreenVariant variant) DescribePrimaryAction() {
		if (EffectiveBoard.IsLinkedMode) {
			return EffectiveBoard.IsLinkedActive
				? ("SET INACTIVE", ScreenVariant.Light)
				: ("SET ACTIVE", ScreenVariant.Neutral);
		}
		return ("TOGGLE MODE", ScreenVariant.Neutral);
	}

	/// <inheritdoc />
	protected override string DescribeDeviceSummary() {
		var devices = EffectiveBoard.LinkedDevices;
		if (devices == null || devices.Count == 0) {
			return string.Empty;
		}

		int total = 0;
		int online = 0;
		int active = 0;
		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			if (d == null) {
				continue;
			}
			total++;
			if (EffectiveBoard.IsDeviceConnected(d)) {
				online++;
				if (d.Mode != 0) {
					active++;
				}
			}
		}

		if (total == 0) {
			return string.Empty;
		}
		if (online < total) {
			return $"{active} / {online} active ({total - online} offline)";
		}
		return online == 1
			? (active == 1 ? "1 active" : "1 inactive")
			: $"{active} / {online} active";
	}

	/// <inheritdoc />
	protected override (string caption, string value, Color valueColor) DescribeWideHeadline() {
		var devices = EffectiveBoard.LinkedDevices;
		if (devices == null || devices.Count == 0) {
			return ("DEVICES", "-", ScreenTheme.TextMuted);
		}

		int online = 0;
		int active = 0;
		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			if (d != null && EffectiveBoard.IsDeviceConnected(d)) {
				online++;
				if (d.Mode != 0) {
					active++;
				}
			}
		}

		Color col = active > 0 ? ScreenTheme.VariantSuccess : ScreenTheme.TextMuted;
		return ("ACTIVE", $"{active} / {online}", col);
	}

	/// <inheritdoc />
	protected override (string text, Color color) DescribeLinkedDeviceState(Device device) =>
		device.Mode != 0
			? ("Active", ScreenTheme.VariantSuccess)
			: ("Inactive", ScreenTheme.TextMuted);
}
