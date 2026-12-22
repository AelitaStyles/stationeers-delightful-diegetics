// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using DelightfulDiegetics.Doors;

namespace DelightfulDiegetics.Api;

/// <summary>
/// Optional cross-mod access and administration hook allowing security mods (such as <c>AuthorisedPersonnel</c>)
/// to enforce Admin vs User clearance on Delightful Diegetics door and airlock displays without a hard
/// assembly dependency.
/// </summary>
public static class DiegeticAccessApi {
	private static Func<Thing, bool> _hasLock;
	private static Func<Thing, Thing, bool> _canOperate;
	private static Func<Thing, Thing, bool> _canAdminister;
	private static Func<Thing, (string AdminMask, string UserMask)> _getMasks;
	private static Func<Thing, Thing, string, string, string> _trySetMasks;
	private static Func<Thing, bool, string> _getHeldCardMask;
	private static Func<Thing, string> _describeAccessSummary;

	/// <summary><c>true</c> when an external access mod (such as Authorised Personnel) has registered an admin provider.</summary>
	public static bool HasAdminSystem => _canAdminister != null;

	/// <summary><c>true</c> when an external access mod has registered diegetic mask read/write callbacks.</summary>
	public static bool HasMaskEditor => _getMasks != null && _trySetMasks != null;

	/// <summary>
	/// Registers access-control callbacks from an external security mod.
	/// Passing <c>null</c> for all delegates clears the active provider.
	/// </summary>
	public static void RegisterCallbacks(
		Func<Thing, bool> hasLock,
		Func<Thing, Thing, bool> canOperate,
		Func<Thing, Thing, bool> canAdminister
	) {
		_hasLock = hasLock;
		_canOperate = canOperate;
		_canAdminister = canAdminister;
	}

	/// <summary>
	/// Registers diegetic Admin/User mask read, write, held-card fill, and summary callbacks from an external security mod.
	/// </summary>
	public static void RegisterMaskEditorCallbacks(
		Func<Thing, (string AdminMask, string UserMask)> getMasks,
		Func<Thing, Thing, string, string, string> trySetMasks,
		Func<Thing, bool, string> getHeldCardMask,
		Func<Thing, string> describeAccessSummary = null
	) {
		_getMasks = getMasks;
		_trySetMasks = trySetMasks;
		_getHeldCardMask = getHeldCardMask;
		_describeAccessSummary = describeAccessSummary;
	}

	/// <summary>Clears any registered external access callbacks (called on mod unload).</summary>
	public static void ClearCallbacks() {
		_hasLock = null;
		_canOperate = null;
		_canAdminister = null;
		_getMasks = null;
		_trySetMasks = null;
		_getHeldCardMask = null;
		_describeAccessSummary = null;
	}

	/// <summary>Reads the current Admin and User access masks configured on <paramref name="target"/>.</summary>
	public static (string AdminMask, string UserMask) GetAccessMasks(Thing target) {
		Thing resolved = ResolveAccessTarget(target);
		if (resolved == null || _getMasks == null) {
			return (string.Empty, string.Empty);
		}
		return _getMasks(resolved);
	}

	/// <summary>Validates and applies updated Admin/User masks on <paramref name="target"/>; returns <c>false</c> with <paramref name="error"/> on failure.</summary>
	public static bool TrySetAccessMasks(Thing target, Thing actor, string adminMask, string userMask, out string error) {
		Thing resolved = ResolveAccessTarget(target);
		if (resolved == null || _trySetMasks == null) {
			error = "UNAVAILABLE";
			return false;
		}
		error = _trySetMasks(resolved, actor, adminMask ?? string.Empty, userMask ?? string.Empty);
		return string.IsNullOrEmpty(error);
	}

	/// <summary>Reads a mask string from the actor's held or uniform MkII card (<paramref name="issuerWildcard"/> for <c>XX-****</c>).</summary>
	public static string GetHeldCardMask(Thing actor, bool issuerWildcard) =>
		actor != null && _getHeldCardMask != null ? _getHeldCardMask(actor, issuerWildcard) : null;

	/// <summary>Returns a short summary string from the external security mod for <paramref name="target"/>, or <c>null</c>.</summary>
	public static string DescribeAccessSummary(Thing target) {
		Thing resolved = ResolveAccessTarget(target);
		if (resolved == null || _describeAccessSummary == null) {
			return null;
		}
		return _describeAccessSummary(resolved);
	}

	/// <summary>Returns whether <paramref name="target"/> currently has an external admin-capable lock configured.</summary>
	public static bool HasAdminLock(Thing target) {
		Thing resolved = ResolveAccessTarget(target);
		if (resolved == null || _hasLock == null) {
			return false;
		}
		return _hasLock(resolved);
	}

	/// <summary>
	/// Returns whether <paramref name="actor"/> is authorised to operate <paramref name="target"/>,
	/// respecting both external MkII locks and vanilla colour-card access locks.
	/// </summary>
	public static bool CanOperate(Thing target, Thing actor) {
		Thing resolved = ResolveAccessTarget(target);
		if (resolved == null) {
			return false;
		}
		if (_canOperate != null && HasAdminLock(resolved)) {
			return _canOperate(resolved, actor);
		}
		return resolved.IsAuthorized(actor);
	}

	/// <summary>
	/// Returns whether <paramref name="actor"/> has Admin clearance to edit permissions on <paramref name="target"/>.
	/// In vanilla (no external provider registered), returns <c>true</c>.
	/// </summary>
	public static bool CanAdminister(Thing target, Thing actor) {
		Thing resolved = ResolveAccessTarget(target);
		if (resolved == null) {
			return false;
		}
		if (_canAdminister != null) {
			return _canAdminister(resolved, actor);
		}
		return true;
	}

	/// <summary>
	/// Returns whether <paramref name="actor"/> is permitted to toggle the lock button on <paramref name="target"/>
	/// under <paramref name="clearance"/>.
	/// </summary>
	public static bool CanUseLock(Thing target, Thing actor, DoorLockClearance clearance) {
		Thing resolved = ResolveAccessTarget(target);
		if (resolved == null) {
			return false;
		}
		return clearance switch {
			DoorLockClearance.Public => true,
			DoorLockClearance.AuthorizedUsers => CanOperate(resolved, actor),
			DoorLockClearance.AdminOnly => CanAdminister(resolved, actor),
			_ => true
		};
	}

	/// <summary>
	/// Resolves the physical lockable <see cref="Thing"/> for <paramref name="target"/>.
	/// Unwraps mounted <see cref="Motherboard"/> circuitboards to their host <see cref="Assets.Scripts.Objects.Electrical.Console"/>.
	/// </summary>
	private static Thing ResolveAccessTarget(Thing target) {
		if (target is Motherboard mb && mb.ParentComputer != null) {
			return mb.ParentComputer.AsThing() ?? target;
		}
		return target;
	}
}
