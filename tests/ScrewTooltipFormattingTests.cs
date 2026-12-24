// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using DelightfulDiegetics.Hud;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class ScrewTooltipFormattingTests {
	private static readonly string[] PipeLabels = { "Input", "Output", "Input 2", "Output 2" };
	[Fact]
	public void PrependCurrentSelection_PrependsAboveNextCycleLine() {
		string result = ScrewTooltipFormatting.PrependCurrentSelection(
			title: "Logic Reader",
			action: "Daylight Sensor",
			state: "Change setting to Gas Sensor"
		);

		Assert.Equal("Current: <b>Daylight Sensor</b>\nChange setting to Gas Sensor", result);
	}

	[Fact]
	public void PrependCurrentSelection_PreservesRichTextTags() {
		string result = ScrewTooltipFormatting.PrependCurrentSelection(
			title: "IC Housing",
			action: "<color=yellow>Sensor</color> Daylight Sensor",
			state: "Requires Screwdriver"
		);

		Assert.Equal("Current: <b><color=yellow>Sensor</color> Daylight Sensor</b>\nRequires Screwdriver", result);
	}

	[Fact]
	public void PrependCurrentSelection_ReturnsCurrentLineWhenStateEmpty() {
		string result = ScrewTooltipFormatting.PrependCurrentSelection(
			title: "Logic Reader",
			action: "Temperature",
			state: ""
		);

		Assert.Equal("Current: <b>Temperature</b>", result);
	}

	[Fact]
	public void PrependCurrentSelection_SkipsWhenActionBlankOrMatchesTitle() {
		Assert.Equal("Change setting to Gas Sensor", ScrewTooltipFormatting.PrependCurrentSelection("Logic Reader", "   ", "Change setting to Gas Sensor"));
		Assert.Equal("Change setting to Gas Sensor", ScrewTooltipFormatting.PrependCurrentSelection("Daylight Sensor", "Daylight Sensor", "Change setting to Gas Sensor"));
	}

	[Fact]
	public void PrependCurrentSelection_IsIdempotent() {
		string once = ScrewTooltipFormatting.PrependCurrentSelection("Logic Reader", "Daylight Sensor", "Change setting to Gas Sensor");
		string twice = ScrewTooltipFormatting.PrependCurrentSelection("Logic Reader", "Daylight Sensor", once);

		Assert.Equal(once, twice);
	}

	[Fact]
	public void StripTrailingMatchingLine_ClearsStandaloneConnectionLabel() {
		var sb = new StringBuilder("Input\r\n");
		ScrewTooltipFormatting.StripTrailingMatchingLine(sb, PipeLabels);

		Assert.Equal(string.Empty, sb.ToString());
	}

	[Fact]
	public void StripTrailingMatchingLine_PreservesEarlierPipeWarnings() {
		var sb = new StringBuilder("<color=red>Pipe is stressed</color>\nOutput 2\n");
		ScrewTooltipFormatting.StripTrailingMatchingLine(sb, PipeLabels);

		Assert.Equal("<color=red>Pipe is stressed</color>\n", sb.ToString());
	}

	[Fact]
	public void StripTrailingMatchingLine_LeavesNonMatchingWarningsUntouched() {
		var sb = new StringBuilder("<color=red>Pipe is stressed</color>\r\n");
		ScrewTooltipFormatting.StripTrailingMatchingLine(sb, PipeLabels);

		Assert.Equal("<color=red>Pipe is stressed</color>\r\n", sb.ToString());
	}
}
