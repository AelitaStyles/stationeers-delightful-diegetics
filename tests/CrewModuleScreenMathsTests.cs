// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Boards;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class CrewModuleScreenMathsTests {
	[Fact]
	public void CrewModuleScreenMaths_ComputeSeatedLocalZ_SeatsFloatingCanvasOnly() {
		float meshFront = 0.050f;
		float seated = CrewModuleScreenMaths.ComputeSeatedLocalZ(0.060f, meshFront);
		Assert.Equal(meshFront + CrewModuleScreenMaths.SurfaceClearanceMetres, seated, precision: 5);

		float alreadyClose = 0.051f;
		Assert.Equal(alreadyClose, CrewModuleScreenMaths.ComputeSeatedLocalZ(alreadyClose, meshFront), precision: 5);
	}

	[Theory]
	[InlineData(0.44f, 1.0f, 0.44f)]
	[InlineData(0.44f, 2.0f, 0.22f)]
	[InlineData(0.30f, 0.5f, 0.60f)]
	[InlineData(0.44f, 0.0f, 0.44f)]
	[InlineData(0.44f, -1.0f, 0.44f)]
	public void CrewModuleScreenMaths_ComputeHoistedLocalDimension_ConvertsAxisScaleAndGuardsDegenerate(
		float worldSize,
		float axisScale,
		float expected
	) {
		Assert.Equal(expected, CrewModuleScreenMaths.ComputeHoistedLocalDimension(worldSize, axisScale), precision: 5);
	}

	[Theory]
	[InlineData(null, "ROCKET")]
	[InlineData("   ", "ROCKET")]
	[InlineData("  Hermes IV ", "HERMES IV")]
	public void CrewModuleScreenMaths_FormatHeaderTitle_NormalisesAndDefaults(string input, string expected) {
		Assert.Equal(expected, CrewModuleScreenMaths.FormatHeaderTitle(input));
	}

	[Theory]
	[InlineData(false, true, false, false, 10f, -1f)]
	[InlineData(true, false, false, false, 10f, 0f)]
	[InlineData(true, true, false, false, 15f, 15f)]
	[InlineData(true, true, false, false, 0f, CrewModuleScreenMaths.DefaultUsedPowerWatts)]
	[InlineData(true, true, true, false, 15f, 0f)]
	[InlineData(true, true, true, true, 15f, 15f)]
	public void CrewModuleScreenMaths_ComputeUsedPower_DrawsPowerWithoutOnOffSwitch(
		bool connected,
		bool completed,
		bool hasOnOff,
		bool onOff,
		float configuredWatts,
		float expectedWatts
	) {
		Assert.Equal(
			expectedWatts,
			CrewModuleScreenMaths.ComputeUsedPower(connected, completed, hasOnOff, onOff, configuredWatts),
			precision: 4
		);
	}

	[Theory]
	[InlineData(false, false, false, true, true, false)]
	[InlineData(true, false, false, true, false, false)]
	[InlineData(true, false, false, true, true, true)]
	[InlineData(true, true, false, true, true, false)]
	[InlineData(true, true, true, true, false, false)]
	[InlineData(true, true, true, true, true, true)]
	[InlineData(true, false, false, false, false, true)]
	public void CrewModuleScreenMaths_IsOperational_ChecksPowerIndependentlyOfOnOff(
		bool completed,
		bool hasOnOff,
		bool onOff,
		bool hasPower,
		bool powered,
		bool expected
	) {
		Assert.Equal(
			expected,
			CrewModuleScreenMaths.IsOperational(completed, hasOnOff, onOff, hasPower, powered)
		);
	}
}
