// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using DelightfulDiegetics.Boards.Ic10;
using Xunit;

namespace DelightfulDiegetics.Tests;

public sealed class Ic10EditorTests {
	[Fact]
	public void VirtualFileSystem_BrowsesFoldersEmptyVirtualFoldersAndBreadcrumbs() {
		List<Ic10ScriptEntry> scripts = new() {
			MakeEntry("dir1", "Solar Tracker"),
			MakeEntry("dir2", "Atmos/Room Safety"),
			MakeEntry("dir3", "Atmos/Cooling/Chiller")
		};
		HashSet<string> vFolders = new(StringComparer.OrdinalIgnoreCase);
		Assert.True(Ic10VirtualFileSystem.TryCreateFolder(vFolders, "Atmos", "Ventilation", out string created, out _));
		Assert.Equal("Atmos/Ventilation", created);

		var root = Ic10VirtualFileSystem.Browse(scripts, vFolders, string.Empty, string.Empty);
		Assert.Single(root.Folders);
		Assert.Equal("Atmos", root.Folders[0].Name);
		Assert.Equal(2, root.Folders[0].ScriptCount);
		Assert.Single(root.Scripts);
		Assert.Equal("Solar Tracker", root.Scripts[0].DisplayName);

		var atmos = Ic10VirtualFileSystem.Browse(scripts, vFolders, "Atmos", string.Empty);
		Assert.Equal(2, atmos.Folders.Count);
		Assert.Equal("Cooling", atmos.Folders[0].Name);
		Assert.Equal(1, atmos.Folders[0].ScriptCount);
		Assert.Equal("Ventilation", atmos.Folders[1].Name);
		Assert.Equal(0, atmos.Folders[1].ScriptCount);
		Assert.Single(atmos.Scripts);
		Assert.Equal("Room Safety", atmos.Scripts[0].DisplayName);

		var crumbs = Ic10VirtualFileSystem.GetBreadcrumbs("Atmos/Cooling");
		Assert.Equal(3, crumbs.Count);
		Assert.Equal(("scripts", ""), crumbs[0]);
		Assert.Equal(("Atmos", "Atmos"), crumbs[1]);
		Assert.Equal(("Cooling", "Atmos/Cooling"), crumbs[2]);
	}

	[Fact]
	public void VirtualFileSystem_ResolvesSaveAndRenameTargetsWithConflictDetection() {
		Ic10ScriptEntry solar = MakeEntry("dir1", "Solar Tracker");
		Ic10ScriptEntry room = MakeEntry("dir2", "Atmos/Room Safety");
		Ic10ScriptEntry alerts = MakeEntry("dir3", "Atmos/Ops Alerts");
		List<Ic10ScriptEntry> scripts = new() { solar, room, alerts };

		// Save As inside Atmos: detects conflict on existing script, clean on new script.
		Assert.True(Ic10VirtualFileSystem.ResolveSavePath("Atmos", "Ops Alerts", scripts, out string saveHitTitle, out Ic10ScriptEntry hit, out _));
		Assert.Equal("Atmos/Ops Alerts", saveHitTitle);
		Assert.Same(alerts, hit);

		Assert.True(Ic10VirtualFileSystem.ResolveSavePath("Atmos", "Filtration", scripts, out string saveNewTitle, out Ic10ScriptEntry miss, out _));
		Assert.Equal("Atmos/Filtration", saveNewTitle);
		Assert.Null(miss);

		// Rename plain name keeps current folder; slash moves folder; duplicate rejected.
		Assert.True(Ic10VirtualFileSystem.ResolveRenamePath(room, "Airlock Safety", scripts, out string keptFolderTitle, out _));
		Assert.Equal("Atmos/Airlock Safety", keptFolderTitle);

		Assert.True(Ic10VirtualFileSystem.ResolveRenamePath(room, "Safety/Room Safety", scripts, out string movedTitle, out _));
		Assert.Equal("Safety/Room Safety", movedTitle);

		Assert.False(Ic10VirtualFileSystem.ResolveRenamePath(room, "Ops Alerts", scripts, out _, out string dupErr));
		Assert.Contains("already exists", dupErr);
	}

	private static Ic10ScriptEntry MakeEntry(string dir, string fullTitle) {
		Ic10VirtualFileSystem.SplitVirtualPath(fullTitle, out string folder, out string name);
		return new Ic10ScriptEntry {
			DirectoryName = dir,
			FullTitle = fullTitle,
			FolderPath = folder,
			DisplayName = name,
			Instructions = "yield",
			LineCount = 1
		};
	}
}
