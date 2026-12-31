// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit adapter for vanilla <see cref="PowerControl"/> circuitboards.
/// </summary>
internal sealed class PowerControlAdapter : LinkedCircuitboardAdapter {
	/// <summary>Creates a UIKit adapter for the given <see cref="PowerControl"/> board.</summary>
	public PowerControlAdapter(PowerControl board) : base(board) { }

	/// <inheritdoc />
	protected override string DefaultTitle => "POWER CONTROL";

	/// <inheritdoc />
	protected override (string title, ScreenVariant variant) DescribePrimaryAction() {
		if (EffectiveBoard.IsLinkedMode) {
			return EffectiveBoard.IsLinkedActive
				? ("POWER OFF", ScreenVariant.Light)
				: ("POWER ON", ScreenVariant.Neutral);
		}
		return ("TOGGLE POWER", ScreenVariant.Neutral);
	}

	/// <inheritdoc />
	protected override string DescribeDeviceSummary() {
		(int total, int online, int poweredOn) = CountDevices();
		if (total == 0) {
			return "No devices linked";
		}
		if (online < total) {
			return $"{poweredOn} / {online} on ({total - online} offline)";
		}
		if (online == 1) {
			return poweredOn == 1 ? "1 device on" : "1 device off";
		}
		return $"{poweredOn} / {online} devices on";
	}

	private (int Total, int Online, int PoweredOn) CountDevices() {
		var devices = EffectiveBoard.LinkedDevices;
		if (devices == null || devices.Count == 0) {
			return (0, 0, 0);
		}

		int total = 0;
		int online = 0;
		int poweredOn = 0;
		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			if (d == null) {
				continue;
			}
			total++;
			if (!EffectiveBoard.IsDeviceConnected(d)) {
				continue;
			}
			online++;
			if (d.OnOff) {
				poweredOn++;
			}
		}
		return (total, online, poweredOn);
	}

	/// <inheritdoc />
	protected override (string caption, string value, Color valueColor) DescribeWideHeadline() {
		var devices = EffectiveBoard.LinkedDevices;
		if (devices == null || devices.Count == 0) {
			return ("POWER", "-", ScreenTheme.TextMuted);
		}

		CableNetwork net = EffectiveBoard.ParentComputer?.DataCableNetwork;
		float totalWatts = 0f;
		int online = 0;
		int poweredOn = 0;

		for (int i = 0; i < devices.Count; i++) {
			Device d = devices[i];
			if (d == null || !EffectiveBoard.IsDeviceConnected(d)) {
				continue;
			}
			online++;
			if (d.OnOff) {
				poweredOn++;
				totalWatts += ReadDeviceWatts(d, net);
			}
		}

		if (totalWatts > 0.5f) {
			return ("TOTAL LOAD", ControlBoardFormatting.FormatPowerWatts(totalWatts), ScreenTheme.TextPrimary);
		}
		Color countCol = poweredOn > 0 ? ScreenTheme.VariantSuccess : ScreenTheme.TextMuted;
		return ("POWERED", $"{poweredOn} / {online}", countCol);
	}

	/// <inheritdoc />
	protected override (string text, Color color) DescribeLinkedDeviceState(Device device) {
		if (!device.OnOff) {
			return ("Off", ScreenTheme.TextMuted);
		}
		if (device.HasPowerState && !device.Powered) {
			return ("No Power", ScreenTheme.VariantWarning);
		}
		float watts = ReadDeviceWatts(device, EffectiveBoard.ParentComputer?.DataCableNetwork);
		if (watts > 0.5f) {
			return (ControlBoardFormatting.FormatPowerWatts(watts), ScreenTheme.VariantSuccess);
		}
		return ("On", ScreenTheme.VariantSuccess);
	}

	/// <summary>Reads a device's current power draw in watts from its power network, returning 0 if unavailable.</summary>
	private static float ReadDeviceWatts(Device device, CableNetwork fallbackNetwork) {
		if (device == null || !device.HasPowerState) {
			return 0f;
		}
		CableNetwork net = device.PowerCableNetwork ?? fallbackNetwork;
		if (net == null) {
			return 0f;
		}
		float watts = device.GetUsedPower(net);
		return float.IsNaN(watts) || float.IsInfinity(watts) || watts < 0f ? 0f : watts;
	}
}
