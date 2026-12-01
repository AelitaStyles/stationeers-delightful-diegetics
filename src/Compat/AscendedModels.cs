// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Categories of device metadata fields resolved via <see cref="StationpediaAscendedCompat"/>.
/// </summary>
internal enum AscendedFieldKind {
	Logic,
	Slot,
	Mode,
	Memory,
	Version,
	Connection,
	Property
}

/// <summary>
/// Deserialised device or guide documentation record read from Stationpedia Ascended.
/// </summary>
internal sealed class AscendedDeviceInfo {
	public string DisplayName;
	public string PageDescription;
	public string PageDescriptionPrepend;
	public string PageDescriptionAppend;
	public string PageImage;
	public bool GenerateToc;
	public string TocTitle;
	public List<AscendedOperationalDetail> OperationalDetails { get; } = new();
	public Dictionary<string, string> LogicDetails { get; } = new(StringComparer.OrdinalIgnoreCase);
	public Dictionary<string, string> SlotDetails { get; } = new(StringComparer.OrdinalIgnoreCase);
	public Dictionary<string, string> ModeDetails { get; } = new(StringComparer.OrdinalIgnoreCase);
	public Dictionary<string, string> MemoryDetails { get; } = new(StringComparer.OrdinalIgnoreCase);
	public Dictionary<string, string> VersionDetails { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Recursive operational detail section (optional description, lists, steps, table, image, and children).
/// </summary>
internal sealed class AscendedOperationalDetail {
	public string Title;
	public string Description;
	public bool Collapsible = true;
	public string TocId;
	public string ImageFile;
	public List<string> Items { get; } = new();
	public List<string> Steps { get; } = new();
	public List<List<string>> Table { get; } = new();
	public List<AscendedOperationalDetail> Children { get; } = new();
}
