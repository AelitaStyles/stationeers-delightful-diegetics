// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace DelightfulDiegetics.Cartridges;

/// <summary>Link Cartridge connection state.</summary>
public enum LinkSignalState : byte {
	/// <summary>No target aimed or pinned.</summary>
	Standby,
	/// <summary>Aimed target within preview range.</summary>
	Preview,
	/// <summary>Pinned target within link range.</summary>
	Pinned,
	/// <summary>Pinned target beyond link range.</summary>
	OutOfRange,
	/// <summary>Target unpowered or incomplete.</summary>
	Unpowered,
	/// <summary>Console has no supported board.</summary>
	Unsupported
}

/// <summary>Range evaluation and status formatting for <c>CartridgeLink</c>.</summary>
internal static class LinkCartridgeFormatting {
	/// <summary>Aim preview range in metres.</summary>
	public const float PreviewRangeMeters = 5.0f;

	/// <summary>Maximum pinned range in metres.</summary>
	public const float MaxPinnedRangeMeters = 5.0f;

	/// <summary>Resolves <see cref="LinkSignalState"/> from target, pin, range, power, and board support.</summary>
	public static LinkSignalState EvaluateState(
		bool hasTarget,
		bool isPinned,
		float distanceMeters,
		bool isPowered,
		bool isSupported = true
	) {
		if (!hasTarget) return LinkSignalState.Standby;
		if (IsBeyondRange(distanceMeters, isPinned ? MaxPinnedRangeMeters : PreviewRangeMeters)) {
			return isPinned ? LinkSignalState.OutOfRange : LinkSignalState.Standby;
		}
		if (!isPowered) return LinkSignalState.Unpowered;
		if (!isSupported) return LinkSignalState.Unsupported;
		return isPinned ? LinkSignalState.Pinned : LinkSignalState.Preview;
	}

	private static bool IsBeyondRange(float distanceMeters, float maxRange) =>
		float.IsNaN(distanceMeters) || distanceMeters > maxRange;

	/// <summary>Formats distance in metres (e.g. <c>2.4 m</c>).</summary>
	public static string FormatDistance(float distanceMeters) {
		if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || distanceMeters < 0f) {
			return "-- m";
		}
		return $"{distanceMeters.ToString("0.0", CultureInfo.InvariantCulture)} m";
	}

	/// <summary>Formats the header range/fault readout.</summary>
	public static string FormatHeaderStatus(LinkSignalState state, float distanceMeters) => state switch {
		LinkSignalState.Preview or LinkSignalState.Pinned or LinkSignalState.OutOfRange => FormatDistance(distanceMeters),
		LinkSignalState.Unpowered => "OFFLINE",
		LinkSignalState.Unsupported => "NO BOARD",
		_ => string.Empty
	};

	/// <summary>Formats the standby or fault headline.</summary>
	public static string FormatOverlayTitle(LinkSignalState state) => state switch {
		LinkSignalState.OutOfRange => "OUT OF RANGE",
		LinkSignalState.Unpowered => "OFFLINE",
		LinkSignalState.Unsupported => "UNSUPPORTED",
		_ => "NO LINK"
	};

	/// <summary>Formats the optional secondary line beneath the headline.</summary>
	public static string FormatOverlayDetail(LinkSignalState state, float distanceMeters) => state switch {
		LinkSignalState.OutOfRange => $"{FormatDistance(distanceMeters)} / {MaxPinnedRangeMeters.ToString("0", CultureInfo.InvariantCulture)} m",
		LinkSignalState.Standby => "Aim at a device.",
		_ => string.Empty
	};
}
