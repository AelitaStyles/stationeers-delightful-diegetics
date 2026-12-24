// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Hud;
using System;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class CommsTextFormatterTests {
	[Theory]
	[InlineData(null, "")]
	[InlineData("", "")]
	[InlineData("Hello station", "Hello station")]
	[InlineData("Hi </noparse><color=red>pwned", "Hi <color=red>pwned")]
	[InlineData("Case </NOPARSE> and </NoParse> tags", "Case  and  tags")]
	[InlineData("Nested </no</noparse>parse> breakout", "Nested  breakout")]
	[InlineData("Double </no</no</noparse>parse>parse> breakout", "Double  breakout")]
	public void StripNoParseCloseTags_RemovesDirectMixedCaseAndNestedBreakouts(string input, string expected) {
		string result = CommsTextFormatter.StripNoParseCloseTags(input);
		Assert.Equal(expected, result);
		Assert.DoesNotContain("</noparse>", result, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void FormatSubtitleLine_SanitisesSenderAndMessage_AndTruncatesAt180Chars() {
		string longMsg = new string('a', 190);
		string formatted = CommsTextFormatter.FormatSubtitleLine("  Aelita</noparse>  ", longMsg, isLocal: true);

		Assert.Contains("<color=#D8DFE8CC><noparse>Aelita</noparse>:</color>", formatted);
		Assert.Contains($"<noparse>{new string('a', 177)}...</noparse>", formatted);
	}

	[Fact]
	public void FormatSubtitleLine_BlankOrTagOnlySender_FallsBackToSpeaker() {
		string blank = CommsTextFormatter.FormatSubtitleLine("   ", "test", isLocal: false);
		string tagOnly = CommsTextFormatter.FormatSubtitleLine("</noparse>", "test", isLocal: false);

		Assert.Contains("<color=#F6B46AFF><noparse>Speaker</noparse>:</color>", blank);
		Assert.Contains("<color=#F6B46AFF><noparse>Speaker</noparse>:</color>", tagOnly);
	}

	[Fact]
	public void FormatVisorCommsLine_UppercasesSender_SanitisesTags_AndTruncatesAt140Chars() {
		string longMsg = "Alert </NOPARSE>" + new string('x', 150);
		string formatted = CommsTextFormatter.FormatVisorCommsLine("aelita</NoParse>", longMsg, isLocal: false);

		Assert.Contains("<color=#FFB63EFF><noparse>AELITA</noparse></color>", formatted);
		string expectedPayload = ("Alert " + new string('x', 150)).Substring(0, 137) + "...";
		Assert.Contains($"<noparse>{expectedPayload}</noparse>", formatted);
	}

	[Fact]
	public void FormatVisorCommsLine_BlankOrTagOnlySender_FallsBackToComms() {
		string blank = CommsTextFormatter.FormatVisorCommsLine(null, "ping", isLocal: true);
		string tagOnly = CommsTextFormatter.FormatVisorCommsLine("  </noparse>  ", "ping", isLocal: true);

		Assert.Contains("<color=#FFAE36CC><noparse>COMMS</noparse></color>", blank);
		Assert.Contains("<color=#FFAE36CC><noparse>COMMS</noparse></color>", tagOnly);
	}

	[Fact]
	public void FormatComposeLine_ClampsCaretAndSanitisesNoParseBreakouts() {
		string visor = CommsTextFormatter.FormatComposeLine("Hi </noparse>there", caretPos: 3, showCaret: true, visorStyle: true);
		Assert.Contains("TX &gt;", visor);
		Assert.Contains("<noparse>Hi </noparse><color=#FFB63EFF>▌</color><noparse>there</noparse>", visor);
		Assert.DoesNotContain("</noparse>there", visor, StringComparison.OrdinalIgnoreCase);

		string subHidden = CommsTextFormatter.FormatComposeLine("hello", caretPos: 99, showCaret: false, visorStyle: false);
		Assert.Contains("SAY &gt;", subHidden);
		Assert.Contains("<noparse>hello</noparse><color=#F6B46A00>▌</color><noparse></noparse>", subHidden);
	}
}
