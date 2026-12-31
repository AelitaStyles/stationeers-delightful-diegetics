// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Entities;
using DelightfulDiegetics.Cartridges;
using LaunchPadBooster.Utils;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Detects Mayday Medical and softly bridges its condition-based diagnostics API into
/// Delightful Diegetics' <c>CartridgeMedical</c> Injuries tab with zero hard dependency.
/// </summary>
internal static class MaydayMedicalCompat {
	private static readonly SoftTypeProbe Probe = new("MaydayMedical.MaydayMedicalPlugin");
	private static readonly SoftApiBridge<Func<Human, Action<string, float, byte>, bool>> ApiBridge = new(
		"MaydayMedical.Runtime.MaydayDiagnosticsApi",
		BindDiagnosticsApi
	);

	/// <summary>
	/// Whether Mayday Medical is loaded.
	/// </summary>
	public static bool IsInstalled() => Probe.IsPresent;

	/// <summary>
	/// Populates <paramref name="injuries"/> from Mayday Medical's live condition profile for
	/// <paramref name="human"/> when Mayday Medical is loaded. Returns <c>false</c> when
	/// Mayday Medical is absent or bypassed so callers fall back to vanilla damage channels.
	/// </summary>
	public static bool TryPopulateInjuries(
		Human human,
		List<MedicalInjuryEntry> injuries,
		out bool anyInjuries
	) {
		anyInjuries = false;
		if (!IsInstalled() || human == null || injuries == null) {
			return false;
		}
		if (!ApiBridge.TryGet(out Func<Human, Action<string, float, byte>, bool> populate)) {
			return false;
		}

		injuries.Clear();
		bool foundAny = false;
		Action<string, float, byte> emitter = (label, severity01, band) => {
			foundAny = true;
			MedicalSeverity sev = MapSeverity(band);
			injuries.Add(new MedicalInjuryEntry(label, severity01, MedicalFormatting.FormatPercent(severity01), sev));
		};

		try {
			if (populate(human, emitter)) {
				injuries.Sort((a, b) => b.Ratio.CompareTo(a.Ratio));
				anyInjuries = foundAny;
				return true;
			}
		} catch {
			return false;
		}

		return false;
	}

	/// <summary>
	/// Unsubscribes the assembly load probe and clears cached detection state on plugin shutdown.
	/// </summary>
	public static void Reset() {
		Probe.Dispose();
		ApiBridge.Dispose();
	}

	private static Func<Human, Action<string, float, byte>, bool> BindDiagnosticsApi(Type apiType) =>
		CompatUtils.TryMakeDelegate(apiType, "PopulatePortableConditions", out Func<Human, Action<string, float, byte>, bool> fn)
			? fn
			: null;

	/// <summary>Maps a Mayday Medical severity band code to <see cref="MedicalSeverity"/>.</summary>
	private static MedicalSeverity MapSeverity(byte band) {
		return band switch {
			1 => MedicalSeverity.Minor,
			2 => MedicalSeverity.Moderate,
			3 => MedicalSeverity.Severe,
			4 => MedicalSeverity.Critical,
			_ => MedicalSeverity.Nominal
		};
	}
}
