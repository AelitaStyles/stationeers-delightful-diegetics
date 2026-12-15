// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Cartridges;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Analysers;

/// <summary>
/// Read-only monochrome green LCD view mounted flush on a <see cref="CableAnalyser"/> or
/// <see cref="PipeAnalysizer"/> via <see cref="DeviceScreenHost"/> (<c>interactive: false</c>)
/// and registered with Interactive Screen LOD (<see cref="ScreenLodBridge.ProfileSmallDevice"/>).
/// </summary>
internal sealed class AnalyserScreenView {
	/// <summary>UI row widgets for a single gas/liquid species composition bar.</summary>
	private sealed class SpeciesRow {
		public GameObject Root;
		public Image IconImage;
		public RectTransform BarFill;
		public TextMeshProUGUI PercentLabel;
	}

	private static readonly (Chemistry.GasType Type, string Name)[] SingleGasTypes = BuildSingleGasTypes();

	private readonly DeviceScreenHost _host;
	private readonly MonochromeLcdBacklight _backlight;
	private readonly bool _isCable;
	private readonly bool _isPortrait;

	// Shared header & fault banner
	private readonly GameObject _headerRow;
	private readonly GameObject _pipeTempRow;
	private readonly GameObject _divider;
	private readonly TextMeshProUGUI _topLeftLabel;
	private readonly TextMeshProUGUI _topRightLabel;
	private readonly TextMeshProUGUI _pipeTempValue;
	private readonly TextMeshProUGUI _faultBanner;
	private readonly GameObject _bodyContainer;

	// Pipe Analyser rows (fixed top-3 dominant species)
	private readonly SpeciesRow[] _speciesRows;
	private readonly List<PipeSpeciesSample> _sampleScratch = new(8);
	private readonly List<RankedPipeSpecies> _rankedScratch = new(AnalyserFormatting.MaxDominantSpecies);

	// Cable Analyser widgets
	private readonly TextMeshProUGUI _cableRequiredValue;
	private readonly TextMeshProUGUI _cablePotentialValue;
	private readonly RectTransform _cableBarFill;
	private readonly TextMeshProUGUI _cablePercentLabel;

	private string _lastSignature = string.Empty;

	/// <summary><c>true</c> while the underlying <see cref="DeviceScreenHost"/> is alive.</summary>
	public bool IsValid => _host != null && _host.IsValid;

	/// <summary><c>true</c> when the screen is logically active.</summary>
	public bool IsDesiredActive => _host != null && _host.IsDesiredActive;

	/// <summary>
	/// Builds a read-only monochrome LCD view parented under <paramref name="owner"/> and fitted to <paramref name="pose"/>.
	/// </summary>
	public AnalyserScreenView(Device owner, bool isCable, ScreenSurfacePose pose) {
		_isCable = isCable;
		_isPortrait = pose.IsValid && pose.HeightMeters > pose.WidthMeters * 1.02f;
		_host = MonochromeLcdBuilder.CreateHost(
			owner.transform,
			name: $"DD_AnalyserLcd_{owner.ReferenceId}",
			referenceHeight: 116f,
			dynamicPixelsPerUnit: 10f,
			scaleMode: ScreenScaleMode.FitReference,
			interactive: false
		);

		if (_host == null || !_host.IsValid) {
			return;
		}

		_backlight = MonochromeLcdBacklight.TryAttach(
			owner.transform,
			AnalyserScreenGeometry.IsLikelyGreenScreenMaterial
		);

		RectOffset rootPad = _isPortrait
			? (isCable ? new RectOffset(6, 6, 5, 5) : new RectOffset(5, 5, 4, 4))
			: (isCable ? new RectOffset(4, 4, 3, 3) : new RectOffset(5, 5, 2, 2));
		float rootSpacing = isCable
			? (_isPortrait ? 4f : 2f)
			: (_isPortrait ? 2f : 1f);
		GameObject root = MonochromeLcdBuilder.CreateSurface(
			_host.Content, "MonochromeLcd", padding: rootPad, spacing: rootSpacing);

		// Top summary row (Hero wattage on Cable; Hero pressure on Pipe)
		float heroHeight = isCable ? 32f : (_isPortrait ? 24f : 20f);
		float heroMaxFont = isCable ? (_isPortrait ? 29f : 28f) : (_isPortrait ? 23f : 21f);
		_headerRow = ScreenBuilder.CreateRow(root.transform, "SummaryRow", height: heroHeight, spacing: 5f);
		_topLeftLabel = MonochromeLcdBuilder.CreateLabel(
			_headerRow.transform, "-", heroMaxFont, autoSize: true, minFontSize: 14f);
		SetFlexibleWidth(_topLeftLabel.gameObject);

		if (isCable) {
			if (_isPortrait) {
				// On narrow portrait Cable Analysers, place OVERLOAD on its own compact line so wattage keeps full width.
				_topRightLabel = MonochromeLcdBuilder.CreateLabel(root.transform, string.Empty, 13f);
				LayoutElement overLe = _topRightLabel.gameObject.AddComponent<LayoutElement>();
				overLe.preferredHeight = 14f;
				overLe.flexibleWidth = 1f;
				_topRightLabel.gameObject.SetActive(false);
			} else {
				_topRightLabel = MonochromeLcdBuilder.CreateLabel(
					_headerRow.transform, string.Empty, 16f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 10f);
				SetFixedWidth(_topRightLabel.gameObject, 54f);
			}
		} else {
			// Consistent 2-line header on both Portrait and Landscape Pipe Analysers:
			// Hero pressure above, muted TEMP caption + right-aligned temperature below.
			float tempRowHeight = _isPortrait ? 15f : 12f;
			float tempCapSize = _isPortrait ? 12f : 11f;
			float tempValSize = _isPortrait ? 15f : 13f;
			_pipeTempRow = ScreenBuilder.CreateRow(root.transform, "TempRow", height: tempRowHeight, spacing: 4f);
			TextMeshProUGUI tempCap = MonochromeLcdBuilder.CreateLabel(
				_pipeTempRow.transform, "TEMP", tempCapSize, muted: true);
			SetFixedWidth(tempCap.gameObject, _isPortrait ? 34f : 36f);

			_pipeTempValue = MonochromeLcdBuilder.CreateLabel(
				_pipeTempRow.transform, "-", tempValSize, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 10f);
			SetFlexibleWidth(_pipeTempValue.gameObject);
		}

		// Thin monochrome divider line
		_divider = MonochromeLcdBuilder.CreateDivider(
			root.transform, "Divider", height: isCable || _isPortrait ? 2f : 1.5f);

		// Centred status banner (shown alone on OFF/NO POWER/VACUUM/NO CABLE)
		_faultBanner = MonochromeLcdBuilder.CreateLabel(
			root.transform, string.Empty, 28f, alignment: TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
		LayoutElement faultLe = _faultBanner.gameObject.AddComponent<LayoutElement>();
		faultLe.flexibleWidth = 1f;
		faultLe.flexibleHeight = 1f;
		_faultBanner.gameObject.SetActive(false);

		// Main telemetry body
		_bodyContainer = UiPrimitives.CreateChild(
			root.transform, "Body", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		VerticalLayoutGroup bodyVlg = _bodyContainer.GetComponent<VerticalLayoutGroup>();
		float bodySpacing = isCable
			? (_isPortrait ? 5f : 2f)
			: (_isPortrait ? 4f : 2f);
		RectOffset bodyPad = isCable && _isPortrait
			? new RectOffset(0, 0, 2, 0)
			: (!isCable && !_isPortrait ? new RectOffset(0, 0, 2, 0) : new RectOffset(0, 0, 0, 0));
		UiPrimitives.ConfigureVerticalLayout(
			bodyVlg,
			spacing: bodySpacing,
			padding: bodyPad,
			alignment: TextAnchor.UpperLeft
		);
		if (!isCable || _isPortrait) {
			bodyVlg.childForceExpandHeight = true;
		}
		LayoutElement bodyLe = _bodyContainer.GetComponent<LayoutElement>();
		bodyLe.flexibleWidth = 1f;
		bodyLe.flexibleHeight = 1f;

		if (isCable) {
			_speciesRows = Array.Empty<SpeciesRow>();
			(_cableRequiredValue, _cablePotentialValue, _cableBarFill, _cablePercentLabel) =
				_isPortrait ? BuildCableBodyPortrait(_bodyContainer.transform) : BuildCableBodyLandscape(_bodyContainer.transform);
		} else {
			_speciesRows = _isPortrait
				? BuildPipeSpeciesRowsPortrait(_bodyContainer.transform)
				: BuildPipeSpeciesRowsLandscape(_bodyContainer.transform);
		}

		ApplyPose(pose);
	}

	/// <summary>Positions and scales the canvas flush on <paramref name="pose"/>.</summary>
	public void ApplyPose(ScreenSurfacePose pose) {
		_host?.ApplyPose(pose, minAspect: 0.45f, maxAspect: 2.6f);
	}

	/// <summary>Registers this LCD with Interactive Screen LOD as an event-driven small-device screen.</summary>
	public void RegisterWithScreenLod(Device owner, Func<bool> canRender) {
		_host?.RegisterWithScreenLod(
			owner,
			profileKind: ScreenLodBridge.ProfileSmallDevice,
			eventDriven: true,
			canRender: canRender,
			isPinnedLive: null,
			aimGateRaycaster: false
		);
	}

	/// <summary>Shows or hides the LCD (delegating to Screen LOD when managed).</summary>
	public void SetActive(bool active) {
		_host?.SetActive(active);
	}

	/// <summary>Refreshes a gas or liquid <see cref="PipeAnalysizer"/> screen and notifies Screen LOD on change.</summary>
	public void UpdatePipe(PipeAnalysizer pipe) {
		if (!IsValid || pipe == null || _isCable) return;

		Atmosphere atmos = pipe.NetworkAtmosphere;
		double totalMoles = atmos != null ? atmos.TotalMoles.ToDouble() : 0.0;
		PipeAnalyserStatus status = AnalyserFormatting.ClassifyPipeStatus(
			pipe.OnOff,
			pipe.Powered,
			pipe.Error == 1,
			pipe.PipeBurst,
			pipe.PipeIgnited,
			pipe.HasReadableAtmosphere && atmos != null,
			totalMoles
		);

		bool isPoweredOn = status is not (PipeAnalyserStatus.Off or PipeAnalyserStatus.NoPower);
		_backlight?.SetLit(isPoweredOn);

		if (!isPoweredOn) {
			const string sigBlank = "P|BLANK";
			if (sigBlank == _lastSignature) return;
			_lastSignature = sigBlank;

			_headerRow.SetActive(false);
			_pipeTempRow?.SetActive(false);
			_divider.SetActive(false);
			_bodyContainer.SetActive(false);
			_faultBanner.gameObject.SetActive(false);
			_host.NotifyScreenLodDirty();
			return;
		}

		if (status != PipeAnalyserStatus.Normal) {
			string statusText = AnalyserFormatting.GetPipeStatusLabel(status);
			bool isUrgent = status is PipeAnalyserStatus.Burst or PipeAnalyserStatus.Ignited;
			bool showHeader = isUrgent && atmos != null;
			bool flashOn = !isUrgent || ((int)(Time.unscaledTime * 2f) & 1) == 0;
			string topLeft = showHeader
				? AnalyserFormatting.FormatPipePressure(atmos.PressureGassesAndLiquids.ToDouble())
				: string.Empty;
			string topRight = showHeader
				? UnitFormatting.FormatCelsiusFromKelvin(atmos.Temperature.ToDouble())
				: string.Empty;

			string sig = $"P|{(byte)status}|{topLeft}|{topRight}|{(flashOn ? 1 : 0)}";
			if (sig == _lastSignature) return;
			_lastSignature = sig;

			_headerRow.SetActive(showHeader);
			_pipeTempRow?.SetActive(showHeader);
			_divider.SetActive(showHeader);
			_topLeftLabel.text = topLeft;
			if (_pipeTempValue != null) {
				_pipeTempValue.text = topRight;
			}
			_bodyContainer.SetActive(false);
			_faultBanner.gameObject.SetActive(true);
			_faultBanner.text = statusText;
			_faultBanner.enabled = flashOn;
			_host.NotifyScreenLodDirty();
			return;
		}

		string pressureText = AnalyserFormatting.FormatPipePressure(atmos.PressureGassesAndLiquids.ToDouble());
		string tempText = UnitFormatting.FormatCelsiusFromKelvin(atmos.Temperature.ToDouble());

		_sampleScratch.Clear();
		for (int i = 0; i < SingleGasTypes.Length; i++) {
			var (gasType, gasName) = SingleGasTypes[i];
			float ratio = atmos.GetGasTypeRatio(gasType);
			if (ratio > 0.0001f) {
				_sampleScratch.Add(new PipeSpeciesSample(gasName, ratio * totalMoles));
			}
		}
		AnalyserFormatting.RankTopSpecies(_sampleScratch, totalMoles, _rankedScratch);

		string sigNormal = BuildPipeSignature(pressureText, tempText, _rankedScratch);
		if (sigNormal == _lastSignature) return;
		_lastSignature = sigNormal;

		_headerRow.SetActive(true);
		_pipeTempRow?.SetActive(true);
		_divider.SetActive(true);
		_topLeftLabel.text = pressureText;
		if (_pipeTempValue != null) {
			_pipeTempValue.text = tempText;
		}
		_faultBanner.gameObject.SetActive(false);
		_bodyContainer.SetActive(true);

		for (int i = 0; i < _speciesRows.Length; i++) {
			SpeciesRow row = _speciesRows[i];
			if (i < _rankedScratch.Count) {
				RankedPipeSpecies sp = _rankedScratch[i];
				row.Root.SetActive(true);
				Sprite icon = OreElementIcons.GetGasSprite(sp.Name);
				row.IconImage.sprite = icon;
				row.IconImage.enabled = icon != null;
				row.PercentLabel.text = sp.PercentText;
				row.BarFill.anchorMax = new Vector2(Mathf.Clamp01(sp.Share), 1f);
			} else {
				row.Root.SetActive(false);
			}
		}

		_host.NotifyScreenLodDirty();
	}

	/// <summary>Refreshes a <see cref="CableAnalyser"/> screen and notifies Screen LOD on change.</summary>
	public void UpdateCable(CableAnalyser cable) {
		if (!IsValid || cable == null || !_isCable) return;

		bool hasNetwork = cable.CableNetwork != null;
		float actual = hasNetwork ? cable.CurrentLoad : 0f;
		float required = hasNetwork ? cable.RequiredLoad : 0f;
		float potential = hasNetwork ? cable.PotentialLoad : 0f;

		CableAnalyserStatus status = AnalyserFormatting.ClassifyCableStatus(hasNetwork, actual, required, potential);
		_backlight?.SetLit(status != CableAnalyserStatus.NoCable);
		if (status == CableAnalyserStatus.NoCable) {
			const string sigOff = "C|NOCABLE";
			if (sigOff == _lastSignature) return;
			_lastSignature = sigOff;

			_headerRow.SetActive(false);
			_topRightLabel?.gameObject.SetActive(false);
			_divider.SetActive(false);
			_bodyContainer.SetActive(false);
			_faultBanner.gameObject.SetActive(false);
			_host.NotifyScreenLodDirty();
			return;
		}

		string actualText = UnitFormatting.FormatPowerWatts(actual);
		string reqText = UnitFormatting.FormatPowerWatts(required);
		string potText = UnitFormatting.FormatPowerWatts(potential);
		float ratio = AnalyserFormatting.ComputeCableLoadRatio(actual, required, potential);
		int barStep = Mathf.RoundToInt(ratio * 100f);
		string pctText = $"{barStep.ToString(CultureInfo.InvariantCulture)}%";

		string sig = $"C|{(byte)status}|{actualText}|{reqText}|{potText}|{barStep}";
		if (sig == _lastSignature) return;
		_lastSignature = sig;

		bool isOverload = status == CableAnalyserStatus.Overload;
		_headerRow.SetActive(true);
		_divider.SetActive(true);
		_topLeftLabel.text = actualText;
		_topRightLabel.gameObject.SetActive(isOverload);
		_topRightLabel.text = isOverload ? "OVERLOAD" : string.Empty;
		_faultBanner.gameObject.SetActive(false);
		_bodyContainer.SetActive(true);

		_cableRequiredValue.text = reqText;
		_cablePotentialValue.text = potText;
		_cableBarFill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
		_cablePercentLabel.text = pctText;

		_host.NotifyScreenLodDirty();
	}

	/// <summary>Destroys the underlying <see cref="DeviceScreenHost"/>, restores the backlight material, and unregisters from Screen LOD.</summary>
	public void Destroy() {
		_backlight?.Dispose();
		_host?.Destroy();
	}

	/// <summary>Builds the horizontal 3-row gas species breakdown for landscape pipe analyser faces.</summary>
	private static SpeciesRow[] BuildPipeSpeciesRowsLandscape(Transform parent) {
		SpeciesRow[] rows = new SpeciesRow[AnalyserFormatting.MaxDominantSpecies];
		for (int i = 0; i < rows.Length; i++) {
			GameObject rowGo = ScreenBuilder.CreateRow(parent, $"SpeciesRow{i}", height: 23f, spacing: 5f);
			rowGo.GetComponent<LayoutElement>().flexibleHeight = 1f;

			Image iconImg = MonochromeLcdBuilder.CreateIcon(rowGo.transform, "ElementIcon", null, size: 23f);
			RectTransform fillRt = MonochromeLcdBuilder.CreateBar(rowGo.transform, "BarTrack", height: 11f);

			TextMeshProUGUI pctLbl = MonochromeLcdBuilder.CreateLabel(
				rowGo.transform, string.Empty, 16f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 11f);
			SetFixedWidth(pctLbl.gameObject, 38f);

			rowGo.SetActive(false);
			rows[i] = new SpeciesRow {
				Root = rowGo,
				IconImage = iconImg,
				BarFill = fillRt,
				PercentLabel = pctLbl
			};
		}
		return rows;
	}

	/// <summary>Builds the compact vertical 3-row gas species breakdown for portrait pipe analyser faces.</summary>
	private static SpeciesRow[] BuildPipeSpeciesRowsPortrait(Transform parent) {
		SpeciesRow[] rows = new SpeciesRow[AnalyserFormatting.MaxDominantSpecies];
		for (int i = 0; i < rows.Length; i++) {
			GameObject rowGo = ScreenBuilder.CreateRow(parent, $"SpeciesRow{i}", height: 29f, spacing: 5f);
			rowGo.GetComponent<LayoutElement>().flexibleHeight = 1f;

			Image iconImg = MonochromeLcdBuilder.CreateIcon(rowGo.transform, "ElementIcon", null, size: 29f);

			GameObject rightCol = UiPrimitives.CreateChild(
				rowGo.transform, "BarStack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
			UiPrimitives.ConfigureVerticalLayout(
				rightCol.GetComponent<VerticalLayoutGroup>(),
				spacing: 1f,
				padding: new RectOffset(0, 0, 0, 0),
				alignment: TextAnchor.MiddleLeft
			);
			SetFlexibleWidth(rightCol);

			TextMeshProUGUI pctLbl = MonochromeLcdBuilder.CreateLabel(
				rightCol.transform, string.Empty, 14f, alignment: TextAlignmentOptions.MidlineRight);
			LayoutElement pctLe = pctLbl.gameObject.AddComponent<LayoutElement>();
			pctLe.preferredHeight = 14f;
			pctLe.flexibleWidth = 1f;

			RectTransform fillRt = MonochromeLcdBuilder.CreateBar(rightCol.transform, "BarTrack", height: 9f);

			rowGo.SetActive(false);
			rows[i] = new SpeciesRow {
				Root = rowGo,
				IconImage = iconImg,
				BarFill = fillRt,
				PercentLabel = pctLbl
			};
		}
		return rows;
	}

	private static (
		TextMeshProUGUI Required,
		TextMeshProUGUI Potential,
		RectTransform BarFill,
		TextMeshProUGUI PercentLabel
	) BuildCableBodyLandscape(Transform parent) {
		TextMeshProUGUI req = CreateCableMetricRowLandscape(parent, "REQ");
		TextMeshProUGUI pot = CreateCableMetricRowLandscape(parent, "POT");

		GameObject barRow = ScreenBuilder.CreateRow(parent, "LoadBarRow", height: 20f, spacing: 5f);
		RectTransform fillRt = MonochromeLcdBuilder.CreateBar(barRow.transform, "Track", height: 12f);

		TextMeshProUGUI pctLbl = MonochromeLcdBuilder.CreateLabel(
			barRow.transform, "0%", 18f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 12f);
		SetFixedWidth(pctLbl.gameObject, 40f);

		return (req, pot, fillRt, pctLbl);
	}

	private static (
		TextMeshProUGUI Required,
		TextMeshProUGUI Potential,
		RectTransform BarFill,
		TextMeshProUGUI PercentLabel
	) BuildCableBodyPortrait(Transform parent) {
		TextMeshProUGUI req = CreateCableMetricBlockPortrait(parent, "REQ");
		TextMeshProUGUI pot = CreateCableMetricBlockPortrait(parent, "POT");

		GameObject barBlock = UiPrimitives.CreateChild(
			parent, "LoadBarBlock", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			barBlock.GetComponent<VerticalLayoutGroup>(),
			spacing: 3f,
			padding: new RectOffset(0, 0, 0, 0),
			alignment: TextAnchor.LowerLeft
		);
		LayoutElement blockLe = barBlock.GetComponent<LayoutElement>();
		blockLe.flexibleWidth = 1f;
		blockLe.flexibleHeight = 1f;

		TextMeshProUGUI pctLbl = MonochromeLcdBuilder.CreateLabel(
			barBlock.transform, "0%", 16f, alignment: TextAlignmentOptions.MidlineRight);
		LayoutElement pctLe = pctLbl.gameObject.AddComponent<LayoutElement>();
		pctLe.preferredHeight = 17f;
		pctLe.flexibleWidth = 1f;

		RectTransform fillRt = MonochromeLcdBuilder.CreateBar(barBlock.transform, "Track", height: 13f);

		return (req, pot, fillRt, pctLbl);
	}

	/// <summary>Creates a single-line caption + value metric row for landscape cable analysers.</summary>
	private static TextMeshProUGUI CreateCableMetricRowLandscape(Transform parent, string caption) {
		GameObject row = ScreenBuilder.CreateRow(parent, $"Metric_{caption}", height: 24f, spacing: 4f);
		row.GetComponent<LayoutElement>().flexibleHeight = 1f;

		TextMeshProUGUI capLbl = MonochromeLcdBuilder.CreateLabel(row.transform, caption, 18f, muted: true);
		SetFixedWidth(capLbl.gameObject, 38f);

		TextMeshProUGUI valLbl = MonochromeLcdBuilder.CreateLabel(
			row.transform, "0 W", 21f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 13f);
		SetFlexibleWidth(valLbl.gameObject);
		return valLbl;
	}

	/// <summary>Creates a stacked caption/value metric block for portrait cable analysers.</summary>
	private static TextMeshProUGUI CreateCableMetricBlockPortrait(Transform parent, string caption) {
		GameObject block = UiPrimitives.CreateChild(
			parent, $"Metric_{caption}", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(
			block.GetComponent<VerticalLayoutGroup>(),
			spacing: 2f,
			padding: new RectOffset(0, 0, 0, 0),
			alignment: TextAnchor.MiddleLeft
		);
		LayoutElement blockLe = block.GetComponent<LayoutElement>();
		blockLe.flexibleWidth = 1f;
		blockLe.flexibleHeight = 1f;

		TextMeshProUGUI capLbl = MonochromeLcdBuilder.CreateLabel(block.transform, caption, 12.5f, muted: true);
		LayoutElement capLe = capLbl.gameObject.AddComponent<LayoutElement>();
		capLe.preferredHeight = 14f;
		capLe.flexibleWidth = 1f;

		TextMeshProUGUI valLbl = MonochromeLcdBuilder.CreateLabel(
			block.transform, "0 W", 20f, autoSize: true, minFontSize: 13f);
		LayoutElement valLe = valLbl.gameObject.AddComponent<LayoutElement>();
		valLe.preferredHeight = 22f;
		valLe.flexibleWidth = 1f;
		return valLbl;
	}

	/// <summary>Locks <paramref name="go"/> to a fixed pixel width in its layout group.</summary>
	private static void SetFixedWidth(GameObject go, float width) {
		LayoutElement le = go.AddComponent<LayoutElement>();
		le.minWidth = width;
		le.preferredWidth = width;
		le.flexibleWidth = 0f;
	}

	/// <summary>Configures <paramref name="go"/> to expand across remaining horizontal layout space.</summary>
	private static void SetFlexibleWidth(GameObject go) {
		LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
		le.preferredWidth = 0f;
		le.flexibleWidth = 1f;
	}

	/// <summary>Builds a change-detection signature for the current pipe pressure, temperature, and top species.</summary>
	private static string BuildPipeSignature(string pressure, string temp, List<RankedPipeSpecies> ranked) {
		string s0 = ranked.Count > 0 ? $"{ranked[0].Name}:{ranked[0].PercentText}" : string.Empty;
		string s1 = ranked.Count > 1 ? $"{ranked[1].Name}:{ranked[1].PercentText}" : string.Empty;
		string s2 = ranked.Count > 2 ? $"{ranked[2].Name}:{ranked[2].PercentText}" : string.Empty;
		return $"P|N|{pressure}|{temp}|{s0}|{s1}|{s2}";
	}

	/// <summary>Precomputes single-bit <see cref="Chemistry.GasType"/> flags paired with their short chemical labels.</summary>
	private static (Chemistry.GasType Type, string Name)[] BuildSingleGasTypes() {
		Array all = Enum.GetValues(typeof(Chemistry.GasType));
		List<(Chemistry.GasType, string)> singles = new(all.Length);
		for (int i = 0; i < all.Length; i++) {
			Chemistry.GasType g = (Chemistry.GasType)all.GetValue(i);
			int bits = (int)g;
			if (bits > 0 && (bits & (bits - 1)) == 0) {
				singles.Add((g, g.ToString()));
			}
		}
		return singles.ToArray();
	}
}
