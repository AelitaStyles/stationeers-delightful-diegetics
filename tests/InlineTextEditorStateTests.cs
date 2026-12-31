// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;
using Xunit;

using DelightfulDiegetics.UI;

namespace DelightfulDiegetics.Tests;

public sealed class InlineTextEditorStateTests {
	[Fact]
	public void InsertMoveBackspaceDeleteAndClipboard_WorkAsExpected() {
		InlineTextEditorState state = new() { MaxLength = 16 };
		Assert.True(state.InsertText("hello world"));
		Assert.Equal("hello world", state.Text);
		Assert.Equal(11, state.Caret);

		state.MoveLeft(ctrl: true);
		Assert.Equal(6, state.Caret);

		Assert.True(state.Delete(ctrl: true));
		Assert.Equal("hello ", state.Text);

		state.TriggerSelectAll();
		Assert.True(state.SelectAll);
		Assert.True(state.Paste("abc"));
		Assert.Equal("abc", state.Text);
		Assert.False(state.SelectAll);

		Assert.Equal("abc", state.CutAll());
		Assert.Equal(string.Empty, state.Text);
		Assert.Null(state.CutAll());
	}

	[Fact]
	public void ShouldFireRepeatableKey_RespectsInitialDelayAndStep() {
		InlineTextEditorState state = new();
		Assert.True(state.ShouldFireRepeatableKey(8, keyDown: true, keyHeld: true, unscaledTime: 1.0f));
		Assert.False(state.ShouldFireRepeatableKey(8, keyDown: false, keyHeld: true, unscaledTime: 1.2f));
		Assert.True(state.ShouldFireRepeatableKey(8, keyDown: false, keyHeld: true, unscaledTime: 1.4f));
		Assert.False(state.ShouldFireRepeatableKey(8, keyDown: false, keyHeld: true, unscaledTime: 1.42f));
		Assert.True(state.ShouldFireRepeatableKey(8, keyDown: false, keyHeld: true, unscaledTime: 1.46f));
	}
}
