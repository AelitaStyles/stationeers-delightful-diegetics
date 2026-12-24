// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using DelightfulDiegetics.Boards.Ic10;
using Stationeers.Compiler;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Manages the editor's budget evaluation, chip error jump button, compiled output preview,
/// pin legend strip, active file header, and status toast.
/// </summary>
internal sealed class ProgrammableChipStatusController {
	/// <summary>Callbacks into the parent adapter.</summary>
	private readonly EditorViewCallbacks _callbacks;
	/// <summary>Strip showing the housing pin legend.</summary>
	private readonly GameObject _pinLegendBar;
	/// <summary>Label inside the pin legend strip.</summary>
	private readonly TextMeshProUGUI _pinLegendLabel;
	/// <summary>Root of the compiled output preview.</summary>
	private readonly GameObject _outputPreviewRoot;
	/// <summary>Label showing the compiled output text.</summary>
	private readonly TextMeshProUGUI _outputPreviewLabel;
	/// <summary>Label showing the active file name.</summary>
	private readonly TextMeshProUGUI _activeFileLabel;
	/// <summary>Label showing the line and byte budget.</summary>
	private readonly TextMeshProUGUI _budgetLabel;
	/// <summary>Button that jumps to the current chip error.</summary>
	private readonly Button _errorJumpBtn;
	/// <summary>Label for the temporary status message.</summary>
	private readonly TextMeshProUGUI _statusMessageLabel;
	/// <summary>Reports the error line to highlight in the gutter, or -1 to clear it.</summary>
	private readonly Action<int> _onErrorLineChanged;

	/// <summary>Whether the pin legend strip is enabled.</summary>
	private bool _showPinLegend;
	/// <summary>Signature of the last evaluated buffer, used to skip unchanged recalculations.</summary>
	private string _lastBudgetSig = string.Empty;
	/// <summary>Text of the current status message.</summary>
	private string _statusMessage = string.Empty;
	/// <summary>Unscaled time at which the status message disappears.</summary>
	private float _statusMessageExpireTime;
	/// <summary>Source map from the latest successful compile.</summary>
	private Ic10SourceMap _lastCompiledMap;
	/// <summary>Source location of the chip error most recently reported.</summary>
	private Ic10SourceLocation? _lastErrorLocation;
	/// <summary>Raw compiled line of the chip error most recently reported, or -1.</summary>
	private int _lastRawErrorLine = -1;

	/// <summary>Whether the pin legend strip is enabled.</summary>
	public bool IsPinLegendShown => _showPinLegend;

	/// <summary>Creates the controller around the editor's labels and callbacks.</summary>
	public ProgrammableChipStatusController(
		EditorViewCallbacks callbacks,
		GameObject pinLegendBar,
		TextMeshProUGUI pinLegendLabel,
		GameObject outputPreviewRoot,
		TextMeshProUGUI outputPreviewLabel,
		TextMeshProUGUI activeFileLabel,
		TextMeshProUGUI budgetLabel,
		Button errorJumpBtn,
		TextMeshProUGUI statusMessageLabel,
		Action<int> onErrorLineChanged
	) {
		_callbacks = callbacks;
		_pinLegendBar = pinLegendBar;
		_pinLegendLabel = pinLegendLabel;
		_outputPreviewRoot = outputPreviewRoot;
		_outputPreviewLabel = outputPreviewLabel;
		_activeFileLabel = activeFileLabel;
		_budgetLabel = budgetLabel;
		_errorJumpBtn = errorJumpBtn;
		_statusMessageLabel = statusMessageLabel;
		_onErrorLineChanged = onErrorLineChanged;
	}

	/// <summary>Forces the budget to be recalculated on the next refresh.</summary>
	public void InvalidateBudget() => _lastBudgetSig = string.Empty;

	/// <summary>Stores the source map from the latest compile.</summary>
	public void SetLastCompiledMap(Ic10SourceMap map) => _lastCompiledMap = map;

	/// <summary>Shows or hides the compiled output preview.</summary>
	public void SetPreviewVisible(bool visible) {
		if (_outputPreviewRoot != null) {
			_outputPreviewRoot.SetActive(visible);
		}
	}

	/// <summary>Sets the font size of the compiled output preview.</summary>
	public void SetPreviewFontSize(int size) {
		if (_outputPreviewLabel != null) {
			_outputPreviewLabel.fontSize = size;
		}
	}

	/// <summary>Toggles the pin legend strip and refreshes it.</summary>
	public void TogglePinLegend() {
		_showPinLegend = !_showPinLegend;
		RefreshPinLegend();
	}

	/// <summary>Shows a status message for the given number of seconds.</summary>
	public void SetStatusMessage(string message, float durationSeconds) {
		_statusMessage = message ?? string.Empty;
		_statusMessageExpireTime = Time.unscaledTime + durationSeconds;
		RefreshStatusToast();
	}

	/// <summary>Refreshes every live display element.</summary>
	public void RefreshLive(
		string bufferValue,
		string bufferName,
		string scriptDirName,
		string savedSnapshot,
		bool minifyOnExport,
		bool previewCompiledOutput
	) {
		RefreshBudgetAndErrors(bufferValue, bufferName, minifyOnExport, previewCompiledOutput);
		RefreshActiveFileHeader(bufferValue, bufferName, scriptDirName, savedSnapshot);
		RefreshPinLegend();
		RefreshStatusToast();
	}

	/// <summary>Compiles the buffer and shows the result in the preview.</summary>
	public void RefreshCompiledOutputPreview(string bufferValue, string bufferName, bool minifyOnExport) {
		if (_outputPreviewLabel == null) {
			return;
		}
		Ic10CompileResult compiled = ProgrammableChipRuntimeHelper.CompileBuffer(
			bufferValue, bufferName, minifyOnExport, aggressive: true, _callbacks.GetSelectedChip(), _callbacks.GetCachedScripts());
		_outputPreviewLabel.text = ProgrammableChipRuntimeHelper.BuildCompiledOutputMarkup(compiled);
	}

	/// <summary>Works out which source line the current chip error points to.</summary>
	public bool TryResolveErrorJump(string currentBufferName, out int targetLine) {
		if (_lastErrorLocation != null) {
			return TryJumpToSourceLocation(_lastErrorLocation.Value, currentBufferName, out targetLine);
		}
		if (_lastRawErrorLine >= 0) {
			_onErrorLineChanged(_lastRawErrorLine);
			targetLine = _lastRawErrorLine + 1;
			return true;
		}
		targetLine = 0;
		return false;
	}

	/// <summary>Works out which source line a user-typed compiled line number refers to.</summary>
	public bool TryResolveManualLine(string text, string currentBufferName, out int targetLine) {
		if (!int.TryParse((text ?? string.Empty).Trim(), out int rawLine) || rawLine < 0) {
			targetLine = 0;
			return false;
		}
		if (ProgrammableChipRuntimeHelper.TryResolveLine(_callbacks.GetSelectedChip(), _lastCompiledMap, rawLine, out Ic10SourceLocation loc)) {
			SetStatusMessage($"L{rawLine} -> {loc}", 4f);
			return TryJumpToSourceLocation(loc, currentBufferName, out targetLine);
		}
		targetLine = rawLine + 1;
		return true;
	}

	/// <summary>Resolves a source location to a line in the open buffer, or explains that another file must be opened.</summary>
	private bool TryJumpToSourceLocation(Ic10SourceLocation loc, string currentBufferName, out int targetLine) {
		if (!string.Equals(loc.File, currentBufferName, StringComparison.OrdinalIgnoreCase)) {
			SetStatusMessage($"Error in {loc} (File -> Open)", 4f);
			targetLine = 0;
			return false;
		}
		_onErrorLineChanged(loc.Line - 1);
		targetLine = loc.Line;
		return true;
	}

	/// <summary>Re-evaluates the budget when the buffer has changed and updates the error indicator.</summary>
	private void RefreshBudgetAndErrors(string src, string bufferName, bool minifyOnExport, bool previewCompiledOutput) {
		if (_budgetLabel == null) {
			return;
		}
		ProgrammableChip selectedChip = _callbacks.GetSelectedChip();
		int chipHash = selectedChip != null ? selectedChip.PrefabHash : 0;
		string sig = $"{src.Length}:{src.GetHashCode()}:{(minifyOnExport ? 1 : 0)}:{chipHash}";

		if (sig != _lastBudgetSig) {
			_lastBudgetSig = sig;
			ApplyBudgetSnapshot(src, bufferName, selectedChip, minifyOnExport, previewCompiledOutput);
		}

		RefreshChipErrorIndicator(selectedChip, bufferName);
	}

	/// <summary>Evaluates the budget and applies the results to the labels, toast and preview.</summary>
	private void ApplyBudgetSnapshot(
		string src,
		string bufferName,
		ProgrammableChip selectedChip,
		bool minifyOnExport,
		bool previewCompiledOutput
	) {
		EditorBudgetSnapshot snap = ProgrammableChipRuntimeHelper.EvaluateBudget(
			src, bufferName, minifyOnExport, selectedChip, _callbacks.GetCachedScripts());

		_budgetLabel.text = snap.BudgetText;
		_budgetLabel.color = snap.BudgetColor;
		if (snap.CompileSuccess) {
			_lastCompiledMap = snap.SourceMap;
			if (snap.SyntaxErrorLine >= 0) {
				_onErrorLineChanged(snap.SyntaxErrorLine);
			}
		}
		if (!string.IsNullOrEmpty(snap.StatusToast)) {
			SetStatusMessage(snap.StatusToast, snap.StatusToastDuration);
		}
		if (previewCompiledOutput) {
			RefreshCompiledOutputPreview(src, bufferName, minifyOnExport);
		}
	}

	/// <summary>Shows or hides the error jump button and gutter highlight for the chip's current error.</summary>
	private void RefreshChipErrorIndicator(ProgrammableChip chip, string bufferName) {
		if (_errorJumpBtn == null) {
			return;
		}
		ChipErrorInfo info = ProgrammableChipRuntimeHelper.EvaluateChipError(chip);
		if (!info.HasError) {
			_errorJumpBtn.gameObject.SetActive(false);
			_onErrorLineChanged(-1);
			return;
		}

		_lastRawErrorLine = info.RawLine;
		_lastErrorLocation = info.Location;
		if (info.Location.HasValue) {
			int newHighlight = string.Equals(info.Location.Value.File, bufferName, StringComparison.OrdinalIgnoreCase)
				? info.Location.Value.Line - 1
				: -1;
			_onErrorLineChanged(newHighlight);
		}

		ScreenButtonBuilder.SetLabel(_errorJumpBtn, info.Label);
		_errorJumpBtn.gameObject.SetActive(true);
	}

	/// <summary>Updates the active file name, adding a marker when there are unsaved changes.</summary>
	private void RefreshActiveFileHeader(string bufferValue, string bufferName, string scriptDirName, string savedSnapshot) {
		if (_activeFileLabel == null) {
			return;
		}
		bool dirty = !string.IsNullOrEmpty(scriptDirName) && !string.Equals(bufferValue, savedSnapshot, StringComparison.Ordinal);
		string display = string.IsNullOrEmpty(bufferName) ? "Buffer" : bufferName;
		int slash = display.LastIndexOf('/');
		if (slash >= 0 && slash + 1 < display.Length) {
			display = display.Substring(slash + 1);
		}
		string label = dirty ? display + " *" : display;
		if (_activeFileLabel.text != label) {
			_activeFileLabel.text = label;
		}
	}

	/// <summary>Shows or hides the pin legend and keeps its text current.</summary>
	private void RefreshPinLegend() {
		if (_pinLegendBar == null) {
			return;
		}
		CircuitHousing housing = _callbacks.GetSelectedHolder() as CircuitHousing;
		bool showBar = housing != null && _showPinLegend;
		if (_pinLegendBar.activeSelf != showBar) {
			_pinLegendBar.SetActive(showBar);
		}
		if (!showBar || _pinLegendLabel == null) {
			return;
		}

		string text = ProgrammableChipHolderHelper.FormatPinLegend(housing);
		if (_pinLegendLabel.text != text) {
			_pinLegendLabel.text = text;
		}
	}

	/// <summary>Shows the status message until it expires.</summary>
	private void RefreshStatusToast() {
		if (_statusMessageLabel == null) {
			return;
		}
		string visible = Time.unscaledTime <= _statusMessageExpireTime ? _statusMessage : string.Empty;
		if (_statusMessageLabel.text != visible) {
			_statusMessageLabel.text = visible;
		}
	}
}
