// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Airlocks;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class LogicAirlockPolicyTests {
	[Theory]
	[InlineData(LogicAirlockState.Disabled, false)]
	[InlineData(LogicAirlockState.PressurizedInterior, false)]
	[InlineData(LogicAirlockState.PressurizedExterior, false)]
	[InlineData(LogicAirlockState.DepressurizingToExterior, true)]
	[InlineData(LogicAirlockState.PressurizingToExterior, true)]
	[InlineData(LogicAirlockState.DepressurizingToInterior, true)]
	[InlineData(LogicAirlockState.PressurizingToInterior, true)]
	public void LogicAirlock_IsInTransit_MatchesActivePhases(LogicAirlockState state, bool expected) {
		Assert.Equal(expected, LogicAirlockPolicy.IsInTransit(state));
	}

	[Theory]
	[InlineData(false, true, LogicAirlockState.PressurizedExterior)]
	[InlineData(true, false, LogicAirlockState.PressurizedInterior)]
	[InlineData(false, false, LogicAirlockState.PressurizedInterior)]
	[InlineData(true, true, LogicAirlockState.PressurizedInterior)]
	public void LogicAirlock_ResolveInitialStateFromDoors_MatchesDoorStates(
		bool interiorOpen,
		bool exteriorOpen,
		LogicAirlockState expected
	) {
		Assert.Equal(expected, LogicAirlockPolicy.ResolveInitialStateFromDoors(interiorOpen, exteriorOpen));
	}

	[Theory]
	[InlineData(LogicAirlockState.Disabled)]
	[InlineData(LogicAirlockState.PressurizedInterior)]
	[InlineData(LogicAirlockState.PressurizedExterior)]
	public void LogicAirlock_SafeCancel_IdleStates_AlwaysIgnoredEvenWhenInoperable(LogicAirlockState state) {
		Assert.Equal(
			AirlockSafeCancelAction.Ignore,
			LogicAirlockPolicy.ResolveSafeCancel(state, isOperable: false, isAdvancedVariant: true, interiorDoorOpen: false, exteriorDoorOpen: true)
		);
		Assert.Equal(
			AirlockSafeCancelAction.Ignore,
			LogicAirlockPolicy.ResolveSafeCancel(state, isOperable: true, isAdvancedVariant: false, interiorDoorOpen: false, exteriorDoorOpen: false)
		);
	}

	[Theory]
	[InlineData(LogicAirlockState.DepressurizingToExterior)]
	[InlineData(LogicAirlockState.PressurizingToExterior)]
	[InlineData(LogicAirlockState.DepressurizingToInterior)]
	[InlineData(LogicAirlockState.PressurizingToInterior)]
	public void LogicAirlock_SafeCancel_InTransitInoperable_DisablesWithoutOpeningDoors(LogicAirlockState state) {
		Assert.Equal(
			AirlockSafeCancelAction.DisableWithoutOpening,
			LogicAirlockPolicy.ResolveSafeCancel(state, isOperable: false, isAdvancedVariant: true, interiorDoorOpen: false, exteriorDoorOpen: false)
		);
	}

	[Fact]
	public void LogicAirlock_SafeCancel_PressurizingToInterior_OpensInteriorImmediatelyToAvoidDryTankTrap() {
		Assert.Equal(
			AirlockSafeCancelAction.OpenInteriorImmediately,
			LogicAirlockPolicy.ResolveSafeCancel(
				LogicAirlockState.PressurizingToInterior,
				isOperable: true,
				isAdvancedVariant: true,
				interiorDoorOpen: false,
				exteriorDoorOpen: false
			)
		);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void LogicAirlock_SafeCancel_DepressurizingToInterior_IgnoredSoExteriorGasFinishesEvacuating(bool isAdvanced) {
		Assert.Equal(
			AirlockSafeCancelAction.Ignore,
			LogicAirlockPolicy.ResolveSafeCancel(
				LogicAirlockState.DepressurizingToInterior,
				isOperable: true,
				isAdvancedVariant: isAdvanced,
				interiorDoorOpen: false,
				exteriorDoorOpen: false
			)
		);
	}

	[Fact]
	public void LogicAirlock_SafeCancel_DepressurizingToExterior_WhileInteriorStillOpenInWarningDelay_OpensImmediately() {
		Assert.Equal(
			AirlockSafeCancelAction.OpenInteriorImmediately,
			LogicAirlockPolicy.ResolveSafeCancel(
				LogicAirlockState.DepressurizingToExterior,
				isOperable: true,
				isAdvancedVariant: true,
				interiorDoorOpen: true,
				exteriorDoorOpen: false
			)
		);
	}

	[Fact]
	public void LogicAirlock_SafeCancel_DepressurizingToExterior_WithDoorsClosed_RepressurizesToInterior() {
		Assert.Equal(
			AirlockSafeCancelAction.RepressurizeToInterior,
			LogicAirlockPolicy.ResolveSafeCancel(
				LogicAirlockState.DepressurizingToExterior,
				isOperable: true,
				isAdvancedVariant: true,
				interiorDoorOpen: false,
				exteriorDoorOpen: false
			)
		);
	}

	[Fact]
	public void LogicAirlock_SafeCancel_AdvancedPressurizingToExterior_EvacuatesExteriorGasFirst() {
		Assert.Equal(
			AirlockSafeCancelAction.EvacuateExternalThenRepressurizeToInterior,
			LogicAirlockPolicy.ResolveSafeCancel(
				LogicAirlockState.PressurizingToExterior,
				isOperable: true,
				isAdvancedVariant: true,
				interiorDoorOpen: false,
				exteriorDoorOpen: false
			)
		);
	}

	[Fact]
	public void StandardBoard_SafeCancel_CoversAllTransitions() {
		Assert.Equal(
			AirlockSafeCancelAction.Ignore,
			LogicAirlockPolicy.ResolveStandardBoardSafeCancel(isDepressurizing: false, isPressurizing: false, isOperable: false)
		);
		Assert.Equal(
			AirlockSafeCancelAction.DisableWithoutOpening,
			LogicAirlockPolicy.ResolveStandardBoardSafeCancel(isDepressurizing: true, isPressurizing: false, isOperable: false)
		);
		Assert.Equal(
			AirlockSafeCancelAction.RepressurizeToInterior,
			LogicAirlockPolicy.ResolveStandardBoardSafeCancel(isDepressurizing: true, isPressurizing: false, isOperable: true)
		);
		Assert.Equal(
			AirlockSafeCancelAction.OpenInteriorImmediately,
			LogicAirlockPolicy.ResolveStandardBoardSafeCancel(isDepressurizing: false, isPressurizing: true, isOperable: true)
		);
		Assert.Equal(
			AirlockSafeCancelAction.OpenInteriorImmediately,
			LogicAirlockPolicy.ResolveStandardBoardSafeCancel(
				isDepressurizing: true, isPressurizing: false, isOperable: true, interiorDoorOpen: true, exteriorDoorOpen: false)
		);
		Assert.Equal(
			AirlockSafeCancelAction.RepressurizeToInterior,
			LogicAirlockPolicy.ResolveStandardBoardSafeCancel(
				isDepressurizing: true, isPressurizing: false, isOperable: true, interiorDoorOpen: true, exteriorDoorOpen: true)
		);
	}

	[Fact]
	public void AdvancedBoard_SafeCancel_NeverSkipsDepressurizingExternal() {
		Assert.Equal(
			AirlockSafeCancelAction.Ignore,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(false, false, false, false, isOperable: false)
		);
		Assert.Equal(
			AirlockSafeCancelAction.DisableWithoutOpening,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(false, true, false, false, isOperable: false)
		);
		Assert.Equal(
			AirlockSafeCancelAction.RepressurizeToInterior,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(true, false, false, false, isOperable: true)
		);
		Assert.Equal(
			AirlockSafeCancelAction.OpenInteriorImmediately,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(
				true, false, false, false, isOperable: true, interiorDoorOpen: true, exteriorDoorOpen: false)
		);
		Assert.Equal(
			AirlockSafeCancelAction.RepressurizeToInterior,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(
				true, false, false, false, isOperable: true, interiorDoorOpen: true, exteriorDoorOpen: true)
		);
		Assert.Equal(
			AirlockSafeCancelAction.Ignore,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(false, true, false, false, isOperable: true)
		);
		Assert.Equal(
			AirlockSafeCancelAction.OpenInteriorImmediately,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(false, false, true, false, isOperable: true)
		);
		Assert.Equal(
			AirlockSafeCancelAction.EvacuateExternalThenRepressurizeToInterior,
			LogicAirlockPolicy.ResolveAdvancedBoardSafeCancel(false, false, false, true, isOperable: true)
		);
	}
}
