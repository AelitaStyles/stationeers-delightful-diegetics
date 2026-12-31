// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using DelightfulDiegetics.Doors;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class DoorPermissionsTests {
	[Fact]
	public void DoorPermissions_Default_AllowsBothSidesAndIsPublic() {
		DoorPermissionSettings perms = DoorPermissionSettings.Default;
		Assert.True(perms.IsDefault);
		Assert.True(perms.CanLockFromSide(0));
		Assert.True(perms.CanLockFromSide(1));
		Assert.Equal(DoorLockClearance.Public, perms.LockClearance);
	}

	[Theory]
	[InlineData(true, true, DoorLockClearance.Public)]
	[InlineData(true, false, DoorLockClearance.Public)]
	[InlineData(false, true, DoorLockClearance.AuthorizedUsers)]
	[InlineData(false, false, DoorLockClearance.AdminOnly)]
	public void DoorPermissions_PackAndUnpack_RoundTrips(bool sideA, bool sideB, DoorLockClearance clearance) {
		DoorPermissionSettings original = new(sideA, sideB, clearance);
		byte packed = original.PackByte();
		DoorPermissionSettings restored = DoorPermissionSettings.UnpackByte(packed);
		Assert.Equal(original, restored);
	}

	[Fact]
	public void DoorPermissions_SideLockEnabled_SupportsOneSidedLock() {
		DoorPermissionSettings perms = DoorPermissionSettings.Default.WithSideLockEnabled(1, false);
		Assert.False(perms.IsDefault);
		Assert.True(perms.CanLockFromSide(0));
		Assert.False(perms.CanLockFromSide(1));

		DoorPermissionSettings bothOff = perms.WithSideLockEnabled(0, false);
		Assert.False(bothOff.CanLockFromSide(0));
		Assert.False(bothOff.CanLockFromSide(1));
	}

	[Fact]
	public void DoorPermissions_ClearanceCyclesThroughAllThreeLevels() {
		DoorPermissionSettings p = DoorPermissionSettings.Default;
		p = p.WithNextClearance();
		Assert.Equal(DoorLockClearance.AuthorizedUsers, p.LockClearance);
		p = p.WithNextClearance();
		Assert.Equal(DoorLockClearance.AdminOnly, p.LockClearance);
		p = p.WithNextClearance();
		Assert.Equal(DoorLockClearance.Public, p.LockClearance);
	}

	[Theory]
	[InlineData(AirlockLockMode.Open, false, false, false)]
	[InlineData(AirlockLockMode.Restricted, false, false, false)]
	[InlineData(AirlockLockMode.OutOfService, true, true, true)]
	[InlineData(AirlockLockMode.InteriorOnly, false, true, false)]
	[InlineData(AirlockLockMode.ExteriorOnly, true, false, false)]
	public void AirlockPermissions_BlocksExpectedSides(
		AirlockLockMode mode,
		bool blockInteriorDoor,
		bool blockExteriorDoor,
		bool blockConsole
	) {
		AirlockPermissionSettings perms = new(mode, DoorLockClearance.Public);
		Assert.Equal(blockInteriorDoor, perms.IsCycleBlockedFromDoor(isExteriorDoor: false));
		Assert.Equal(blockExteriorDoor, perms.IsCycleBlockedFromDoor(isExteriorDoor: true));
		Assert.Equal(blockConsole, perms.IsCycleBlockedFromConsole());
	}

	[Theory]
	[InlineData(AirlockLockMode.Open, DoorLockClearance.Public)]
	[InlineData(AirlockLockMode.Restricted, DoorLockClearance.AdminOnly)]
	[InlineData(AirlockLockMode.Restricted, DoorLockClearance.AuthorizedUsers)]
	[InlineData(AirlockLockMode.OutOfService, DoorLockClearance.AdminOnly)]
	[InlineData(AirlockLockMode.InteriorOnly, DoorLockClearance.AuthorizedUsers)]
	[InlineData(AirlockLockMode.ExteriorOnly, DoorLockClearance.Public)]
	public void AirlockPermissions_PackAndUnpack_RoundTrips(AirlockLockMode mode, DoorLockClearance clearance) {
		AirlockPermissionSettings original = new(mode, clearance);
		byte packed = original.PackByte();
		AirlockPermissionSettings restored = AirlockPermissionSettings.UnpackByte(packed);
		Assert.Equal(original, restored);
	}

	[Fact]
	public void UnpackByte_OutOfRangeClearanceBits_FallsBackToPublic() {
		DoorPermissionSettings door = DoorPermissionSettings.UnpackByte(0b0000_1111);
		Assert.True(door.AllowLockSideA);
		Assert.True(door.AllowLockSideB);
		Assert.Equal(DoorLockClearance.Public, door.LockClearance);

		AirlockPermissionSettings airlock = AirlockPermissionSettings.UnpackByte(0b0000_1101);
		Assert.Equal(AirlockLockMode.OutOfService, airlock.LockMode);
		Assert.Equal(DoorLockClearance.Public, airlock.LockClearance);
	}

	[Fact]
	public void DoorPermissions_AirlockChamberSide_SetsAndRoundTrips() {
		DoorPermissionSettings def = DoorPermissionSettings.Default;
		Assert.True(def.IsInsideAirlockChamber(0));
		Assert.False(def.IsInsideAirlockChamber(1));

		DoorPermissionSettings flipped = def.WithAirlockChamberSide(1);
		Assert.False(flipped.IsDefault);
		Assert.False(flipped.IsInsideAirlockChamber(0));
		Assert.True(flipped.IsInsideAirlockChamber(1));

		DoorPermissionSettings restored = DoorPermissionSettings.UnpackByte(flipped.PackByte());
		Assert.Equal(flipped, restored);
		Assert.True(restored.IsInsideAirlockChamber(1));
	}

	[Fact]
	public void DoorPermissions_AccessMode_StepsAndRoundTrips() {
		DoorPermissionSettings def = DoorPermissionSettings.Default;
		Assert.Equal(DoorAccessMode.Normal, def.AccessMode);

		DoorPermissionSettings restricted = def.WithAccessModeStep(1);
		Assert.False(restricted.IsDefault);
		Assert.Equal(DoorAccessMode.Restricted, restricted.AccessMode);

		DoorPermissionSettings restored = DoorPermissionSettings.UnpackByte(restricted.PackByte());
		Assert.Equal(restricted, restored);
		Assert.Equal(DoorAccessMode.Restricted, restored.AccessMode);

		DoorPermissionSettings backToNormal = restricted.WithAccessModeStep(-1);
		Assert.Equal(DoorAccessMode.Normal, backToNormal.AccessMode);
		Assert.True(backToNormal.IsDefault);
	}

	[Fact]
	public void AirlockPermissions_LockModeStep_CyclesThroughAllFiveModes() {
		AirlockPermissionSettings p = AirlockPermissionSettings.Default;
		p = p.WithLockModeStep(1);
		Assert.Equal(AirlockLockMode.Restricted, p.LockMode);
		p = p.WithLockModeStep(1);
		Assert.Equal(AirlockLockMode.InteriorOnly, p.LockMode);
		p = p.WithLockModeStep(1);
		Assert.Equal(AirlockLockMode.ExteriorOnly, p.LockMode);
		p = p.WithLockModeStep(1);
		Assert.Equal(AirlockLockMode.OutOfService, p.LockMode);
		p = p.WithLockModeStep(1);
		Assert.Equal(AirlockLockMode.Open, p.LockMode);
	}

	[Fact]
	public void Formatting_ProducesExpectedCompactLabels() {
		Assert.Equal("PUBLIC", DoorPermissionsFormatting.FormatClearance(DoorLockClearance.Public));
		Assert.Equal("USERS", DoorPermissionsFormatting.FormatClearance(DoorLockClearance.AuthorizedUsers));
		Assert.Equal("ADMIN", DoorPermissionsFormatting.FormatClearance(DoorLockClearance.AdminOnly));

		Assert.Equal("NORMAL", DoorPermissionsFormatting.FormatDoorAccessMode(DoorAccessMode.Normal));
		Assert.Equal("RESTRICTED", DoorPermissionsFormatting.FormatDoorAccessMode(DoorAccessMode.Restricted));

		Assert.Equal("NORMAL", DoorPermissionsFormatting.FormatAirlockLockMode(AirlockLockMode.Open));
		Assert.Equal("RESTRICTED", DoorPermissionsFormatting.FormatAirlockLockMode(AirlockLockMode.Restricted));
		Assert.Equal("OUT OF SERVICE", DoorPermissionsFormatting.FormatAirlockLockMode(AirlockLockMode.OutOfService));
		Assert.Equal("EXIT ONLY", DoorPermissionsFormatting.FormatAirlockLockMode(AirlockLockMode.InteriorOnly));
		Assert.Equal("ENTRY ONLY", DoorPermissionsFormatting.FormatAirlockLockMode(AirlockLockMode.ExteriorOnly));

		Assert.Equal("OFF", DoorPermissionsFormatting.FormatAutoClose(DoorAutoCloseDelay.Off));
		Assert.Equal("3S", DoorPermissionsFormatting.FormatAutoClose(DoorAutoCloseDelay.Seconds3));
		Assert.Equal("5S", DoorPermissionsFormatting.FormatAutoClose(DoorAutoCloseDelay.Seconds5));
		Assert.Equal("10S", DoorPermissionsFormatting.FormatAutoClose(DoorAutoCloseDelay.Seconds10));

		Assert.Equal(0f, DoorPermissionsFormatting.GetAutoCloseSeconds(DoorAutoCloseDelay.Off));
		Assert.Equal(3f, DoorPermissionsFormatting.GetAutoCloseSeconds(DoorAutoCloseDelay.Seconds3));
		Assert.Equal(5f, DoorPermissionsFormatting.GetAutoCloseSeconds(DoorAutoCloseDelay.Seconds5));
		Assert.Equal(10f, DoorPermissionsFormatting.GetAutoCloseSeconds(DoorAutoCloseDelay.Seconds10));
	}

	[Fact]
	public void DoorPermissions_AutoClose_StepsAndRoundTripsWithAllOtherFlags() {
		DoorPermissionSettings p = new(
			allowLockSideA: false,
			allowLockSideB: true,
			DoorLockClearance.AdminOnly,
			airlockChamberIsSideB: true,
			DoorAccessMode.Restricted,
			DoorAutoCloseDelay.Off
		);

		p = p.WithAutoCloseStep(1);
		Assert.Equal(DoorAutoCloseDelay.Seconds3, p.AutoClose);
		Assert.Equal(p, DoorPermissionSettings.UnpackByte(p.PackByte()));

		p = p.WithAutoCloseStep(1);
		Assert.Equal(DoorAutoCloseDelay.Seconds5, p.AutoClose);
		Assert.Equal(p, DoorPermissionSettings.UnpackByte(p.PackByte()));

		p = p.WithAutoCloseStep(1);
		Assert.Equal(DoorAutoCloseDelay.Seconds10, p.AutoClose);
		Assert.Equal(p, DoorPermissionSettings.UnpackByte(p.PackByte()));

		p = p.WithAutoCloseStep(1);
		Assert.Equal(DoorAutoCloseDelay.Off, p.AutoClose);
		Assert.Equal(p, DoorPermissionSettings.UnpackByte(p.PackByte()));

		Assert.False(DoorPermissionSettings.Default.WithAutoCloseStep(1).IsDefault);
	}
}
