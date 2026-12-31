// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit adapter for vanilla <see cref="DoorControl"/> circuitboards.
/// </summary>
internal sealed class DoorControlAdapter : LinkedCircuitboardAdapter {
	/// <summary>Creates a UIKit adapter for the given <see cref="DoorControl"/> board.</summary>
	public DoorControlAdapter(DoorControl board) : base(board) { }

	/// <inheritdoc />
	protected override string DefaultTitle => "DOOR CONTROL";

	/// <inheritdoc />
	protected override (string title, ScreenVariant variant) DescribePrimaryAction() {
		if (EffectiveBoard.IsLinkedMode) {
			return EffectiveBoard.IsLinkedActive
				? ("CLOSE DOORS", ScreenVariant.Light)
				: ("OPEN DOORS", ScreenVariant.Neutral);
		}
		return ("TOGGLE DOORS", ScreenVariant.Neutral);
	}

	/// <inheritdoc />
	protected override string DescribeDeviceSummary() {
		(int totalDoors, int onlineDoors, int openDoors) = CountDoors();
		if (totalDoors == 0) {
			return string.Empty;
		}
		if (onlineDoors < totalDoors) {
			return $"{openDoors} / {onlineDoors} open ({totalDoors - onlineDoors} offline)";
		}
		if (onlineDoors == 1) {
			return openDoors == 1 ? "1 door open" : "1 door closed";
		}
		return $"{openDoors} / {onlineDoors} doors open";
	}

	private (int Total, int Online, int Open) CountDoors() {
		var devices = EffectiveBoard.LinkedDevices;
		if (devices == null || devices.Count == 0) {
			return (0, 0, 0);
		}

		int totalDoors = 0;
		int onlineDoors = 0;
		int openDoors = 0;
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is not Door door) {
				continue;
			}
			totalDoors++;
			if (!EffectiveBoard.IsDeviceConnected(door)) {
				continue;
			}
			onlineDoors++;
			if (door.IsOpen) {
				openDoors++;
			}
		}
		return (totalDoors, onlineDoors, openDoors);
	}

	/// <inheritdoc />
	protected override (string caption, string value, Color valueColor) DescribeWideHeadline() {
		var devices = EffectiveBoard.LinkedDevices;
		if (devices == null || devices.Count == 0) {
			return ("DOORS", "-", ScreenTheme.TextMuted);
		}

		int onlineDoors = 0;
		int openDoors = 0;
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is Door door && EffectiveBoard.IsDeviceConnected(door)) {
				onlineDoors++;
				if (door.IsOpen) {
					openDoors++;
				}
			}
		}

		if (onlineDoors == 0) {
			return ("DOORS", "0 / 0", ScreenTheme.TextMuted);
		}
		Color col = openDoors > 0 ? ScreenTheme.VariantAccent : ScreenTheme.VariantSuccess;
		return ("OPEN", $"{openDoors} / {onlineDoors}", col);
	}

	/// <inheritdoc />
	protected override (string text, Color color) DescribeLinkedDeviceState(Device device) {
		if (device is Door door) {
			return door.IsOpen
				? ("Open", ScreenTheme.VariantAccent)
				: ("Closed", ScreenTheme.VariantSuccess);
		}
		return (device.OnOff ? "On" : "Off", ScreenTheme.TextMuted);
	}
}
