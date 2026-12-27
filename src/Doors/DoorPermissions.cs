// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;

namespace DelightfulDiegetics.Doors;

/// <summary>
/// Who is permitted to toggle the lock button on a diegetic door or airlock display
/// when an admin-capable security mod (such as Authorised Personnel) is active.
/// </summary>
public enum DoorLockClearance : byte {
	/// <summary>Anyone can toggle the lock button (default).</summary>
	Public = 0,

	/// <summary>Only authorised users (or admins) can toggle the lock button.</summary>
	AuthorizedUsers = 1,

	/// <summary>Only admins can toggle the lock button.</summary>
	AdminOnly = 2
}

/// <summary>
/// Operational access mode for a standalone diegetic door display.
/// </summary>
public enum DoorAccessMode : byte {
	/// <summary>Anyone can open or close the door; lock clearance governs locking and unlocking.</summary>
	Normal = 0,

	/// <summary>Anyone can close the door; only authorised users and admins can open it.</summary>
	Restricted = 1
}

/// <summary>
/// Optional automatic close delay for a standalone diegetic door.
/// </summary>
public enum DoorAutoCloseDelay : byte {
	/// <summary>Door stays open until closed manually (default).</summary>
	Off = 0,

	/// <summary>Door closes automatically 3 seconds after opening.</summary>
	Seconds3 = 1,

	/// <summary>Door closes automatically 5 seconds after opening.</summary>
	Seconds5 = 2,

	/// <summary>Door closes automatically 10 seconds after opening.</summary>
	Seconds10 = 3
}

/// <summary>
/// Per-door diegetic display permissions: which sides allow locking, access mode, clearance, and auto-close delay.
/// </summary>
public readonly struct DoorPermissionSettings : IEquatable<DoorPermissionSettings> {
	/// <summary>Default permissions: both sides can lock, public clearance, Side A facing airlock chamber, normal mode, auto-close off.</summary>
	public static readonly DoorPermissionSettings Default = new(
		allowLockSideA: true,
		allowLockSideB: true,
		DoorLockClearance.Public,
		airlockChamberIsSideB: false,
		DoorAccessMode.Normal,
		DoorAutoCloseDelay.Off
	);

	/// <summary>Whether the lock button is enabled on Side A (<c>+Z</c> face in door local space).</summary>
	public readonly bool AllowLockSideA;

	/// <summary>Whether the lock button is enabled on Side B (<c>-Z</c> face in door local space).</summary>
	public readonly bool AllowLockSideB;

	/// <summary>Minimum clearance required to toggle the lock button when Authorised Personnel is active.</summary>
	public readonly DoorLockClearance LockClearance;

	/// <summary>When <c>true</c>, Side B (<c>-Z</c>) faces inside the airlock chamber; otherwise Side A (<c>+Z</c>) does.</summary>
	public readonly bool AirlockChamberIsSideB;

	/// <summary>Operational access mode (<see cref="DoorAccessMode.Normal"/> or <see cref="DoorAccessMode.Restricted"/>).</summary>
	public readonly DoorAccessMode AccessMode;

	/// <summary>Optional automatic close delay for standalone doors.</summary>
	public readonly DoorAutoCloseDelay AutoClose;

	/// <summary>Creates a door permission configuration with Side A facing any airlock chamber and normal access mode.</summary>
	public DoorPermissionSettings(bool allowLockSideA, bool allowLockSideB, DoorLockClearance lockClearance)
		: this(allowLockSideA, allowLockSideB, lockClearance, airlockChamberIsSideB: false, DoorAccessMode.Normal, DoorAutoCloseDelay.Off) { }

	/// <summary>Creates a door permission configuration including which side faces inside an airlock chamber.</summary>
	public DoorPermissionSettings(
		bool allowLockSideA,
		bool allowLockSideB,
		DoorLockClearance lockClearance,
		bool airlockChamberIsSideB
	) : this(allowLockSideA, allowLockSideB, lockClearance, airlockChamberIsSideB, DoorAccessMode.Normal, DoorAutoCloseDelay.Off) { }

	/// <summary>Creates a door permission configuration with explicit chamber side, access mode, and auto-close delay.</summary>
	public DoorPermissionSettings(
		bool allowLockSideA,
		bool allowLockSideB,
		DoorLockClearance lockClearance,
		bool airlockChamberIsSideB,
		DoorAccessMode accessMode,
		DoorAutoCloseDelay autoClose = DoorAutoCloseDelay.Off
	) {
		AllowLockSideA = allowLockSideA;
		AllowLockSideB = allowLockSideB;
		LockClearance = lockClearance <= DoorLockClearance.AdminOnly ? lockClearance : DoorLockClearance.Public;
		AirlockChamberIsSideB = airlockChamberIsSideB;
		AccessMode = accessMode <= DoorAccessMode.Restricted ? accessMode : DoorAccessMode.Normal;
		AutoClose = autoClose <= DoorAutoCloseDelay.Seconds10 ? autoClose : DoorAutoCloseDelay.Off;
	}

	/// <summary><c>true</c> when all fields match <see cref="Default"/>.</summary>
	public bool IsDefault =>
		AllowLockSideA
		&& AllowLockSideB
		&& LockClearance == DoorLockClearance.Public
		&& !AirlockChamberIsSideB
		&& AccessMode == DoorAccessMode.Normal
		&& AutoClose == DoorAutoCloseDelay.Off;

	/// <summary>Returns whether locking is enabled on <paramref name="sideIndex"/> (<c>0</c> = Side A, <c>1</c> = Side B).</summary>
	public bool CanLockFromSide(int sideIndex) => sideIndex == 0 ? AllowLockSideA : AllowLockSideB;

	/// <summary>Returns whether <paramref name="sideIndex"/> is configured as the side facing inside the airlock chamber.</summary>
	public bool IsInsideAirlockChamber(int sideIndex) => sideIndex == (AirlockChamberIsSideB ? 1 : 0);

	/// <summary>Returns a copy with the specified side's lock enablement toggled.</summary>
	public DoorPermissionSettings WithSideToggled(int sideIndex) {
		return sideIndex == 0
			? new DoorPermissionSettings(!AllowLockSideA, AllowLockSideB, LockClearance, AirlockChamberIsSideB, AccessMode, AutoClose)
			: new DoorPermissionSettings(AllowLockSideA, !AllowLockSideB, LockClearance, AirlockChamberIsSideB, AccessMode, AutoClose);
	}

	/// <summary>Returns a copy with the specified side's lock enablement set explicitly.</summary>
	public DoorPermissionSettings WithSideLockEnabled(int sideIndex, bool enabled) {
		return sideIndex == 0
			? new DoorPermissionSettings(enabled, AllowLockSideB, LockClearance, AirlockChamberIsSideB, AccessMode, AutoClose)
			: new DoorPermissionSettings(AllowLockSideA, enabled, LockClearance, AirlockChamberIsSideB, AccessMode, AutoClose);
	}

	/// <summary>Returns a copy with <see cref="AirlockChamberIsSideB"/> set so <paramref name="sideIndex"/> faces inside.</summary>
	public DoorPermissionSettings WithAirlockChamberSide(int sideIndex) =>
		new(AllowLockSideA, AllowLockSideB, LockClearance, sideIndex != 0, AccessMode, AutoClose);

	/// <summary>Returns a copy with <see cref="AirlockChamberIsSideB"/> flipped between Side A and Side B.</summary>
	public DoorPermissionSettings WithAirlockChamberSideToggled() =>
		new(AllowLockSideA, AllowLockSideB, LockClearance, !AirlockChamberIsSideB, AccessMode, AutoClose);

	/// <summary>Returns a copy with <see cref="AccessMode"/> stepped by <paramref name="delta"/>.</summary>
	public DoorPermissionSettings WithAccessModeStep(int delta) {
		int next = (((int)AccessMode + delta) % 2 + 2) % 2;
		return new DoorPermissionSettings(AllowLockSideA, AllowLockSideB, LockClearance, AirlockChamberIsSideB, (DoorAccessMode)next, AutoClose);
	}

	/// <summary>Returns a copy with <see cref="AutoClose"/> stepped by <paramref name="delta"/>.</summary>
	public DoorPermissionSettings WithAutoCloseStep(int delta) {
		int next = (((int)AutoClose + delta) % 4 + 4) % 4;
		return new DoorPermissionSettings(AllowLockSideA, AllowLockSideB, LockClearance, AirlockChamberIsSideB, AccessMode, (DoorAutoCloseDelay)next);
	}

	/// <summary>Returns a copy with <see cref="LockClearance"/> stepped by <paramref name="delta"/>.</summary>
	public DoorPermissionSettings WithClearanceStep(int delta) {
		int next = (((int)LockClearance + delta) % 3 + 3) % 3;
		return new DoorPermissionSettings(AllowLockSideA, AllowLockSideB, (DoorLockClearance)next, AirlockChamberIsSideB, AccessMode, AutoClose);
	}

	/// <summary>Returns a copy with <see cref="LockClearance"/> advanced to the next level.</summary>
	public DoorPermissionSettings WithNextClearance() => WithClearanceStep(1);

	/// <summary>Packs all settings into a single byte for persistence and multiplayer sync.</summary>
	public byte PackByte() {
		int bits = (AllowLockSideA ? 1 : 0)
			| (AllowLockSideB ? 2 : 0)
			| (((int)LockClearance & 0x3) << 2)
			| (AirlockChamberIsSideB ? 16 : 0)
			| (AccessMode == DoorAccessMode.Restricted ? 32 : 0)
			| (((int)AutoClose & 0x3) << 6);
		return (byte)bits;
	}

	/// <summary>Restores settings from a packed byte.</summary>
	public static DoorPermissionSettings UnpackByte(byte packed) {
		bool sideA = (packed & 1) != 0;
		bool sideB = (packed & 2) != 0;
		int clearanceRaw = (packed >> 2) & 0x3;
		DoorLockClearance clearance = clearanceRaw <= (int)DoorLockClearance.AdminOnly
			? (DoorLockClearance)clearanceRaw
			: DoorLockClearance.Public;
		bool chamberSideB = (packed & 16) != 0;
		DoorAccessMode mode = (packed & 32) != 0 ? DoorAccessMode.Restricted : DoorAccessMode.Normal;
		DoorAutoCloseDelay autoClose = (DoorAutoCloseDelay)((packed >> 6) & 0x3);
		return new DoorPermissionSettings(sideA, sideB, clearance, chamberSideB, mode, autoClose);
	}

	/// <inheritdoc />
	public bool Equals(DoorPermissionSettings other) =>
		AllowLockSideA == other.AllowLockSideA
		&& AllowLockSideB == other.AllowLockSideB
		&& LockClearance == other.LockClearance
		&& AirlockChamberIsSideB == other.AirlockChamberIsSideB
		&& AccessMode == other.AccessMode
		&& AutoClose == other.AutoClose;

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is DoorPermissionSettings other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() => PackByte();

	/// <summary>Equality operator.</summary>
	public static bool operator ==(DoorPermissionSettings left, DoorPermissionSettings right) => left.Equals(right);

	/// <summary>Inequality operator.</summary>
	public static bool operator !=(DoorPermissionSettings left, DoorPermissionSettings right) => !left.Equals(right);
}

/// <summary>
/// Operational lock mode for an airlock controller (console or headless logic unit).
/// </summary>
public enum AirlockLockMode : byte {
	/// <summary>Normal operation from both interior and exterior (anyone can cycle).</summary>
	Open = 0,

	/// <summary>Airlock is locked out of service on both sides.</summary>
	OutOfService = 1,

	/// <summary>Exterior side is locked; anyone can cycle from the interior (exit only).</summary>
	InteriorOnly = 2,

	/// <summary>Interior side is locked; anyone can cycle from the exterior (entry only).</summary>
	ExteriorOnly = 3,

	/// <summary>Restricted operation: only authorised users and admins can cycle the airlock.</summary>
	Restricted = 4
}

/// <summary>
/// Per-airlock diegetic display permissions: operational lock mode and lock button clearance.
/// </summary>
public readonly struct AirlockPermissionSettings : IEquatable<AirlockPermissionSettings> {
	private static readonly AirlockLockMode[] ModeStepOrder = {
		AirlockLockMode.Open,
		AirlockLockMode.Restricted,
		AirlockLockMode.InteriorOnly,
		AirlockLockMode.ExteriorOnly,
		AirlockLockMode.OutOfService
	};

	/// <summary>Default permissions: normal operation, public lock clearance.</summary>
	public static readonly AirlockPermissionSettings Default = new(AirlockLockMode.Open, DoorLockClearance.Public);

	/// <summary>Active lock mode (normal, restricted, one-sided, or out of service).</summary>
	public readonly AirlockLockMode LockMode;

	/// <summary>Minimum clearance required to toggle the airlock lock state when Authorised Personnel is active.</summary>
	public readonly DoorLockClearance LockClearance;

	/// <summary>Creates an airlock permission configuration.</summary>
	public AirlockPermissionSettings(AirlockLockMode lockMode, DoorLockClearance lockClearance) {
		LockMode = lockMode <= AirlockLockMode.Restricted ? lockMode : AirlockLockMode.Open;
		LockClearance = lockClearance <= DoorLockClearance.AdminOnly ? lockClearance : DoorLockClearance.Public;
	}

	/// <summary><c>true</c> when all fields match <see cref="Default"/>.</summary>
	public bool IsDefault => LockMode == AirlockLockMode.Open && LockClearance == DoorLockClearance.Public;

	/// <summary>Returns whether cycling is blocked when initiated from the specified door side.</summary>
	public bool IsCycleBlockedFromDoor(bool isExteriorDoor) {
		return LockMode switch {
			AirlockLockMode.OutOfService => true,
			AirlockLockMode.InteriorOnly => isExteriorDoor,
			AirlockLockMode.ExteriorOnly => !isExteriorDoor,
			_ => false
		};
	}

	/// <summary>Returns whether cycling is blocked when initiated from an interior airlock console (always blocked when Out of Service).</summary>
	public bool IsCycleBlockedFromConsole() => LockMode == AirlockLockMode.OutOfService;

	/// <summary>Returns a copy with <see cref="LockMode"/> stepped by <paramref name="delta"/> in display order.</summary>
	public AirlockPermissionSettings WithLockModeStep(int delta) {
		int index = Array.IndexOf(ModeStepOrder, LockMode);
		if (index < 0) {
			index = 0;
		}
		int len = ModeStepOrder.Length;
		int next = ((index + delta) % len + len) % len;
		return new AirlockPermissionSettings(ModeStepOrder[next], LockClearance);
	}

	/// <summary>Returns a copy with <see cref="LockMode"/> explicitly set.</summary>
	public AirlockPermissionSettings WithLockMode(AirlockLockMode mode) => new(mode, LockClearance);

	/// <summary>Returns a copy with <see cref="LockClearance"/> stepped by <paramref name="delta"/>.</summary>
	public AirlockPermissionSettings WithClearanceStep(int delta) {
		int next = (((int)LockClearance + delta) % 3 + 3) % 3;
		return new AirlockPermissionSettings(LockMode, (DoorLockClearance)next);
	}

	/// <summary>Returns a copy with <see cref="LockClearance"/> advanced to the next level.</summary>
	public AirlockPermissionSettings WithNextClearance() => WithClearanceStep(1);

	/// <summary>Packs all settings into a single byte for persistence and multiplayer sync.</summary>
	public byte PackByte() {
		int mode = (int)LockMode;
		int bits = (mode & 0x3)
			| (((int)LockClearance & 0x3) << 2)
			| ((mode & 0x4) << 2);
		return (byte)bits;
	}

	/// <summary>Restores settings from a packed byte.</summary>
	public static AirlockPermissionSettings UnpackByte(byte packed) {
		int modeRaw = (packed & 0x3) | ((packed >> 2) & 0x4);
		int clearanceRaw = (packed >> 2) & 0x3;
		AirlockLockMode mode = modeRaw <= (int)AirlockLockMode.Restricted
			? (AirlockLockMode)modeRaw
			: AirlockLockMode.Open;
		DoorLockClearance clearance = clearanceRaw <= (int)DoorLockClearance.AdminOnly
			? (DoorLockClearance)clearanceRaw
			: DoorLockClearance.Public;
		return new AirlockPermissionSettings(mode, clearance);
	}

	/// <inheritdoc />
	public bool Equals(AirlockPermissionSettings other) =>
		LockMode == other.LockMode && LockClearance == other.LockClearance;

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is AirlockPermissionSettings other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() => PackByte();

	/// <summary>Equality operator.</summary>
	public static bool operator ==(AirlockPermissionSettings left, AirlockPermissionSettings right) => left.Equals(right);

	/// <summary>Inequality operator.</summary>
	public static bool operator !=(AirlockPermissionSettings left, AirlockPermissionSettings right) => !left.Equals(right);
}

/// <summary>
/// Compact UI label formatting for door and airlock permission settings.
/// </summary>
public static class DoorPermissionsFormatting {
	/// <summary>Formats a <see cref="DoorLockClearance"/> value for compact buttons.</summary>
	public static string FormatClearance(DoorLockClearance clearance) {
		return clearance switch {
			DoorLockClearance.AuthorizedUsers => "USERS",
			DoorLockClearance.AdminOnly => "ADMIN",
			_ => "PUBLIC"
		};
	}

	/// <summary>Formats a <see cref="DoorAccessMode"/> value for door settings displays.</summary>
	public static string FormatDoorAccessMode(DoorAccessMode mode) =>
		mode == DoorAccessMode.Restricted ? "RESTRICTED" : "NORMAL";

	/// <summary>Formats a <see cref="DoorAutoCloseDelay"/> value for door settings displays.</summary>
	public static string FormatAutoClose(DoorAutoCloseDelay delay) => delay switch {
		DoorAutoCloseDelay.Seconds3 => "3S",
		DoorAutoCloseDelay.Seconds5 => "5S",
		DoorAutoCloseDelay.Seconds10 => "10S",
		_ => "OFF"
	};

	/// <summary>Returns the auto-close timeout in seconds for <paramref name="delay"/>, or <c>0</c> when disabled.</summary>
	public static float GetAutoCloseSeconds(DoorAutoCloseDelay delay) => delay switch {
		DoorAutoCloseDelay.Seconds3 => 3f,
		DoorAutoCloseDelay.Seconds5 => 5f,
		DoorAutoCloseDelay.Seconds10 => 10f,
		_ => 0f
	};

	/// <summary>Formats an <see cref="AirlockLockMode"/> value for airlock displays.</summary>
	public static string FormatAirlockLockMode(AirlockLockMode mode) {
		return mode switch {
			AirlockLockMode.OutOfService => "OUT OF SERVICE",
			AirlockLockMode.InteriorOnly => "EXIT ONLY",
			AirlockLockMode.ExteriorOnly => "ENTRY ONLY",
			AirlockLockMode.Restricted => "RESTRICTED",
			_ => "NORMAL"
		};
	}

	/// <summary>Formats a short badge label for a narrow 1:3 door display when an airlock is restricted.</summary>
	public static string FormatDoorAirlockBlockLabel(AirlockLockMode mode) {
		return mode switch {
			AirlockLockMode.OutOfService => "OUT OF\nSERVICE",
			AirlockLockMode.InteriorOnly => "EXIT\nONLY",
			AirlockLockMode.ExteriorOnly => "ENTRY\nONLY",
			_ => "LOCKED"
		};
	}
}
