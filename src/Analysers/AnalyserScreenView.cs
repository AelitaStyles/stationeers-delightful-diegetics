// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace DelightfulDiegetics.Analysers;

/// <summary>
/// Monochrome green LCD view mounted flush on a <see cref="CableAnalyser"/> (read-only) or
/// <see cref="PipeAnalysizer"/> (with an interactive unit-mode button) via <see cref="DeviceScreenHost"/>
/// and registered with Interactive Screen LOD (<see cref="ScreenLodBridge.ProfileSmallDevice"/>).
/// </summary>
internal sealed class AnalyserScreenView {
	private readonly DeviceScreenHost _host;
	private readonly MonochromeLcdBacklight _backlight;
	private readonly AnalyserScreenWidgets _widgets;
	private readonly bool _isCable;
	private readonly PipeAnalysizer _pipeOwner;
	private readonly List<PipeSpeciesSample> _sampleScratch = new(8);
	private readonly List<RankedPipeSpecies> _rankedScratch = new(8);

	private PipeDisplayMode _pipeMode;
	private int _pipePageIndex;
	private string _lastSignature = string.Empty;

	/// <summary><c>true</c> while the underlying <see cref="DeviceScreenHost"/> is alive.</summary>
	public bool IsValid => _host != null && _host.IsValid;

	/// <summary><c>true</c> when the screen is logically active.</summary>
	public bool IsDesiredActive => _host != null && _host.IsDesiredActive;

	/// <summary>
	/// Builds a monochrome LCD view parented under <paramref name="owner"/> and fitted to <paramref name="pose"/>.
	/// </summary>
	public AnalyserScreenView(Device owner, bool isCable, ScreenSurfacePose pose) {
		_isCable = isCable;
		_pipeOwner = isCable ? null : owner as PipeAnalysizer;
		_pipeMode = AnalyserScreenPresenter.ResolveInitialPipeMode(_pipeOwner);

		bool isPortrait = pose.IsValid && pose.HeightMeters > pose.WidthMeters * 1.02f;
		_host = MonochromeLcdBuilder.CreateHost(
			owner.transform,
			name: $"DD_AnalyserLcd_{owner.ReferenceId}",
			referenceHeight: 116f,
			dynamicPixelsPerUnit: 10f,
			scaleMode: ScreenScaleMode.FitReference,
			interactive: !isCable
		);

		if (_host == null || !_host.IsValid) {
			return;
		}

		_backlight = MonochromeLcdBacklight.TryAttach(
			owner.transform,
			AnalyserScreenGeometry.IsLikelyGreenScreenMaterial
		);
		_widgets = AnalyserScreenLayout.Build(
			_host.Content,
			isCable,
			isPortrait,
			isCable ? null : CyclePipeDisplayMode,
			isCable ? null : StepPipePage
		);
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
			aimGateRaycaster: !_isCable
		);
	}

	/// <summary>Shows or hides the LCD (delegating to Screen LOD when managed).</summary>
	public void SetActive(bool active) {
		_host?.SetActive(active);
	}

	/// <summary>Cycles the Pipe Analyser display mode (% -> kPa -> mol -> L) and immediately refreshes.</summary>
	public void CyclePipeDisplayMode() {
		if (_isCable || !IsValid) return;

		_pipeMode = AnalyserFormatting.NextPipeDisplayMode(_pipeMode);
		_lastSignature = string.Empty;
		if (AnalyserScreenPresenter.IsPipeAlive(_pipeOwner)) {
			UpdatePipe(_pipeOwner);
		}
	}

	/// <summary>Steps the Pipe Analyser species page by <paramref name="delta"/> and immediately refreshes.</summary>
	public void StepPipePage(int delta) {
		if (_isCable || !IsValid) return;

		_pipePageIndex = Math.Max(0, _pipePageIndex + delta);
		_lastSignature = string.Empty;
		if (AnalyserScreenPresenter.IsPipeAlive(_pipeOwner)) {
			UpdatePipe(_pipeOwner);
		}
	}

	/// <summary>Refreshes a gas or liquid <see cref="PipeAnalysizer"/> screen and notifies Screen LOD on change.</summary>
	public void UpdatePipe(PipeAnalysizer pipe) {
		if (!IsValid || pipe == null || _isCable) return;
		if (AnalyserScreenPresenter.TryApplyPipe(pipe, _pipeMode, ref _pipePageIndex, _sampleScratch, _rankedScratch, _backlight, _widgets, ref _lastSignature)) {
			_host.NotifyScreenLodDirty();
		}
	}

	/// <summary>Refreshes a <see cref="CableAnalyser"/> screen and notifies Screen LOD on change.</summary>
	public void UpdateCable(CableAnalyser cable) {
		if (!IsValid || cable == null || !_isCable) return;
		if (AnalyserScreenPresenter.TryApplyCable(cable, _backlight, _widgets, ref _lastSignature)) {
			_host.NotifyScreenLodDirty();
		}
	}

	/// <summary>Destroys the underlying <see cref="DeviceScreenHost"/>, restores the backlight material, and unregisters from Screen LOD.</summary>
	public void Destroy() {
		_backlight?.Dispose();
		_host?.Destroy();
	}
}

/// <summary>
/// Applies pipe and cable telemetry snapshots to <see cref="AnalyserScreenWidgets"/> on behalf of
/// <see cref="AnalyserScreenView"/>.
/// </summary>
internal static class AnalyserScreenPresenter {
	/// <summary>Selects the initial display mode for a gas or liquid pipe analyser.</summary>
	public static PipeDisplayMode ResolveInitialPipeMode(PipeAnalysizer pipeOwner) =>
		pipeOwner != null && pipeOwner.contentType == Pipe.ContentType.Liquid
			? PipeDisplayMode.LiquidVolume
			: PipeDisplayMode.Percent;

	/// <summary>Returns <c>true</c> while <paramref name="pipe"/> is alive.</summary>
	public static bool IsPipeAlive(PipeAnalysizer pipe) => ThingLifetime.IsAlive(pipe);

	/// <summary>Applies updated pipe telemetry if the change-detection signature changed.</summary>
	public static bool TryApplyPipe(
		PipeAnalysizer pipe,
		PipeDisplayMode mode,
		ref int pageIndex,
		List<PipeSpeciesSample> sampleScratch,
		List<RankedPipeSpecies> rankedScratch,
		MonochromeLcdBacklight backlight,
		AnalyserScreenWidgets widgets,
		ref string lastSignature
	) {
		PipeTelemetrySnapshot snap = AnalyserTelemetryReader.ReadPipe(pipe, mode, ref pageIndex, sampleScratch, rankedScratch);
		backlight?.SetLit(snap.IsPoweredOn);
		if (snap.Signature == lastSignature) return false;
		lastSignature = snap.Signature;

		if (!snap.IsPoweredOn) {
			widgets.HideAllSections();
		} else if (snap.Status != PipeAnalyserStatus.Normal) {
			widgets.ApplyPipeFault(snap);
		} else {
			widgets.ApplyPipeNormal(snap, rankedScratch);
		}
		return true;
	}

	/// <summary>Applies updated cable telemetry if the change-detection signature changed.</summary>
	public static bool TryApplyCable(
		CableAnalyser cable,
		MonochromeLcdBacklight backlight,
		AnalyserScreenWidgets widgets,
		ref string lastSignature
	) {
		CableTelemetrySnapshot snap = CableTelemetryReader.ReadCable(cable);
		backlight?.SetLit(snap.Status != CableAnalyserStatus.NoCable);
		if (snap.Signature == lastSignature) return false;
		lastSignature = snap.Signature;

		if (snap.Status == CableAnalyserStatus.NoCable) {
			widgets.HideAllSections();
		} else {
			widgets.ApplyCableNormal(snap);
		}
		return true;
	}
}
