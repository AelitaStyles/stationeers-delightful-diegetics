// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// UIKit live and config adapter for vanilla <see cref="AirlockControl"/> circuitboards.
/// </summary>
internal sealed class AirlockControlAdapter : AirlockBoardAdapterBase {
	private readonly AirlockControl _airlock;

	/// <summary>Creates a UIKit adapter for the given <see cref="AirlockControl"/> board.</summary>
	public AirlockControlAdapter(AirlockControl board) : base(board) {
		_airlock = board;
	}

	/// <inheritdoc />
	protected override (string title, ScreenVariant variant, bool interactable, bool isTransit, string stateCaption) DescribeCycleAction(
		AirlockControlBase effective
	) {
		if (!effective.IsOperable) {
			string title = AreDoorsUnlocked(effective) ? "DOORS UNLOCKED" : "NOT SET UP";
			return (title, ScreenVariant.Neutral, false, false, string.Empty);
		}

		AirlockControl source = effective as AirlockControl ?? _airlock;
		return source.AirlockControlState switch {
			AirlockControlState.Pressurized => ("CYCLE TO EXTERIOR", ScreenVariant.Neutral, true, false, "INTERIOR"),
			AirlockControlState.Depressurized => ("CYCLE TO INTERIOR", ScreenVariant.Neutral, true, false, "EXTERIOR"),
			AirlockControlState.Pressurizing => ("CANCEL", ScreenVariant.Warning, true, true, "PRESSURISING"),
			AirlockControlState.Depressurizing => ("CANCEL", ScreenVariant.Warning, true, true, "DEPRESSURISING"),
			_ => ("NOT SET UP", ScreenVariant.Neutral, false, false, string.Empty)
		};
	}

	private static bool AreDoorsUnlocked(AirlockControlBase effective) =>
		effective.ExteriorAirlock != null
		&& effective.InteriorAirlock != null
		&& (!effective.ExteriorAirlock.IsLocked || !effective.InteriorAirlock.IsLocked)
		&& effective.GasSensors != null
		&& effective.GasSensors.Count > 0
		&& effective.PoweredVents != null
		&& effective.PoweredVents.Count > 0;

	/// <inheritdoc />
	protected override ConfigDeviceBadge DescribeVentConfigDevice(IPoweredVent vent, bool isLinked) {
		return new ConfigDeviceBadge("VENT", isLinked ? ScreenTheme.VariantSuccess : ScreenTheme.TextMuted);
	}
}
