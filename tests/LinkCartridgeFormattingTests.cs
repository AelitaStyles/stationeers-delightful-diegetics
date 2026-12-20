// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Cartridges;
using Xunit;

namespace DelightfulDiegetics.Tests;

/// <summary>Unit tests for <see cref="LinkCartridgeFormatting"/>.</summary>
public sealed class LinkCartridgeFormattingTests {
	[Fact]
	public void EvaluateState_HandlesStandbyPreviewPinnedAndRangeLimits() {
		Assert.Equal(LinkSignalState.Standby, LinkCartridgeFormatting.EvaluateState(hasTarget: false, isPinned: false, 1f, isPowered: true));
		Assert.Equal(LinkSignalState.Preview, LinkCartridgeFormatting.EvaluateState(hasTarget: true, isPinned: false, 3.5f, isPowered: true));
		Assert.Equal(LinkSignalState.Standby, LinkCartridgeFormatting.EvaluateState(hasTarget: true, isPinned: false, 6.0f, isPowered: true));
		Assert.Equal(LinkSignalState.Pinned, LinkCartridgeFormatting.EvaluateState(hasTarget: true, isPinned: true, 4.5f, isPowered: true));
		Assert.Equal(LinkSignalState.OutOfRange, LinkCartridgeFormatting.EvaluateState(hasTarget: true, isPinned: true, 5.5f, isPowered: true));
		Assert.Equal(LinkSignalState.Unpowered, LinkCartridgeFormatting.EvaluateState(hasTarget: true, isPinned: true, 4.0f, isPowered: false));
		Assert.Equal(LinkSignalState.Unsupported, LinkCartridgeFormatting.EvaluateState(hasTarget: true, isPinned: false, 2.0f, isPowered: true, isSupported: false));
	}

	[Fact]
	public void FormatHeaderStatus_FormatsCompactReadoutsForEachState() {
		Assert.Equal("2.4 m", LinkCartridgeFormatting.FormatHeaderStatus(LinkSignalState.Preview, 2.4f));
		Assert.Equal("8.5 m", LinkCartridgeFormatting.FormatHeaderStatus(LinkSignalState.Pinned, 8.5f));
		Assert.Equal("14.2 m", LinkCartridgeFormatting.FormatHeaderStatus(LinkSignalState.OutOfRange, 14.2f));
		Assert.Equal("OFFLINE", LinkCartridgeFormatting.FormatHeaderStatus(LinkSignalState.Unpowered, 2.0f));
		Assert.Equal("NO BOARD", LinkCartridgeFormatting.FormatHeaderStatus(LinkSignalState.Unsupported, 2.0f));
		Assert.Equal(string.Empty, LinkCartridgeFormatting.FormatHeaderStatus(LinkSignalState.Standby, -1f));
	}

	[Fact]
	public void FormatOverlay_ReturnsConciseTitlesAndDetails() {
		Assert.Equal("NO LINK", LinkCartridgeFormatting.FormatOverlayTitle(LinkSignalState.Standby));
		Assert.Equal("Aim at a device.", LinkCartridgeFormatting.FormatOverlayDetail(LinkSignalState.Standby, -1f));
		Assert.Equal("OUT OF RANGE", LinkCartridgeFormatting.FormatOverlayTitle(LinkSignalState.OutOfRange));
		Assert.Equal("6.2 m / 5 m", LinkCartridgeFormatting.FormatOverlayDetail(LinkSignalState.OutOfRange, 6.2f));
		Assert.Equal("OFFLINE", LinkCartridgeFormatting.FormatOverlayTitle(LinkSignalState.Unpowered));
		Assert.Equal(string.Empty, LinkCartridgeFormatting.FormatOverlayDetail(LinkSignalState.Unpowered, 2.0f));
	}
}
