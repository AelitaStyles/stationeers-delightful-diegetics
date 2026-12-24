// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Objects.Entities;
using DelightfulDiegetics.Cartridges;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Compat;

/// <summary>
/// Detects Mayday Medical and softly bridges its condition-based diagnostics API into
/// Delightful Diegetics' <c>CartridgeMedical</c> Injuries tab with zero hard dependency.
/// </summary>
internal static class MaydayMedicalCompat {
	private static readonly SoftTypeProbe Probe = new("MaydayMedical.MaydayMedicalPlugin");
	private static bool _apiProbed;
	private static MethodInfo _populateConditionsMethod;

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

		EnsureApiProbed();
		if (_populateConditionsMethod == null) {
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
			object handled = _populateConditionsMethod.Invoke(null, new object[] { human, emitter });
			if (handled is true) {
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
		_apiProbed = false;
		_populateConditionsMethod = null;
	}

	/// <summary>Lazily resolves Mayday Medical's portable diagnostics method once the assembly is loaded.</summary>
	private static void EnsureApiProbed() {
		if (_apiProbed) {
			return;
		}
		_apiProbed = true;

		if (SoftModCompat.TryFindType("MaydayMedical.Runtime.MaydayDiagnosticsApi", out Type apiType)) {
			_populateConditionsMethod = apiType.GetMethod(
				"PopulatePortableConditions",
				BindingFlags.Public | BindingFlags.Static
			);
		}
	}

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
