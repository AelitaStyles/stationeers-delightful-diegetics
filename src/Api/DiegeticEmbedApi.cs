// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Boards.Ic10;
using DelightfulDiegetics.Compat;
using Stationeers.Compiler;
using DelightfulDiegetics.Cartridges;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using DelightfulDiegetics.StationpediaUI;

namespace DelightfulDiegetics.Api;

/// <summary>
/// UIKit-type-free callback contract for external <see cref="Motherboard"/> screens hosted inside
/// Delightful Diegetics' <see cref="ConsoleBoardHost"/> (avoids source-linked UIKit type collisions across assemblies).
/// </summary>
public interface IDiegeticBoardCallbacks : IDisposable {
	/// <summary>Virtual reference size for the live screen.</summary>
	float LiveReferenceSize { get; }

	/// <summary>Minimum interval in seconds between periodic live refreshes.</summary>
	float RefreshInterval { get; }

	/// <summary>Builds the UI hierarchy inside <paramref name="content"/>.</summary>
	void BuildLiveScreen(RectTransform content);

	/// <summary>Refreshes the live screen on the main thread.</summary>
	void RefreshLive();

	/// <summary>Notifies the screen when its virtual viewport dimensions change.</summary>
	void OnViewportResized(Vector2 virtualSize);

	/// <summary>Called when the host console is deactivated or powered off.</summary>
	void OnDeactivated();
}

/// <summary>
/// UIKit-type-free callback contract for external <see cref="Cartridge"/> screens hosted inside
/// Delightful Diegetics' <see cref="CartridgeScreenHost"/>.
/// </summary>
public interface IDiegeticCartridgeCallbacks {
	/// <summary>Virtual reference size for the tablet screen.</summary>
	float ReferenceSize { get; }

	/// <summary>Minimum interval in seconds between periodic refreshes.</summary>
	float RefreshInterval { get; }

	/// <summary>Builds the UI hierarchy inside <paramref name="content"/>.</summary>
	void BuildScreen(RectTransform content);

	/// <summary>Refreshes the screen on the main thread.</summary>
	void Refresh();

	/// <summary>Handles mouse-wheel scroll deltas forwarded from the tablet.</summary>
	bool HandleScroll(Vector2 scrollDelta);

	/// <summary>Releases any runtime resources owned by this screen.</summary>
	void Cleanup();
}

/// <summary>
/// Public integration facade allowing hard-dependent companion mods (such as Bureaucracy)
/// to host custom motherboard and cartridge screens inside Delightful Diegetics and embed
/// Stationpedia or the diegetic IC10 editor.
/// </summary>
public static class DiegeticEmbedApi {
	private static readonly Dictionary<Type, Func<Motherboard, IDiegeticBoardCallbacks>> BoardFactories = new();
	private static readonly Dictionary<Type, Func<Cartridge, IDiegeticCartridgeCallbacks>> CartridgeFactories = new();

	/// <summary>Registers an external <see cref="Motherboard"/> screen factory.</summary>
	public static void RegisterBoardFactory(Type boardType, Func<Motherboard, IDiegeticBoardCallbacks> factory) {
		if (boardType != null && factory != null) {
			BoardFactories[boardType] = factory;
		}
	}

	/// <summary>Unregisters a previously registered external <see cref="Motherboard"/> screen factory.</summary>
	public static void UnregisterBoardFactory(Type boardType) {
		if (boardType != null) {
			BoardFactories.Remove(boardType);
		}
	}

	/// <summary>Registers an external <see cref="Cartridge"/> screen factory.</summary>
	public static void RegisterCartridgeFactory(Type cartridgeType, Func<Cartridge, IDiegeticCartridgeCallbacks> factory) {
		if (cartridgeType != null && factory != null) {
			CartridgeFactories[cartridgeType] = factory;
		}
	}

	/// <summary>Unregisters a previously registered external <see cref="Cartridge"/> screen factory.</summary>
	public static void UnregisterCartridgeFactory(Type cartridgeType) {
		if (cartridgeType != null) {
			CartridgeFactories.Remove(cartridgeType);
		}
	}

	/// <summary>Notifies Delightful Diegetics that <paramref name="board"/> needs a live screen refresh.</summary>
	public static void NotifyBoardDirty(Motherboard board) {
		if (board != null) {
			ConsoleBoardHost.NotifyDirty(board);
		}
	}

	/// <summary>Embeds the in-world Stationpedia browser inside <paramref name="parent"/> with no kiosk idle timeout.</summary>
	public static DiegeticStationpediaEmbed CreateStationpediaEmbed(
		RectTransform parent,
		Func<bool> focusValidator,
		Action onInteraction = null
	) {
		ScreenViewportScaler scaler = parent != null ? parent.GetComponentInParent<ScreenViewportScaler>() : null;
		TabletStationpediaUi ui = new(
			parent,
			scaler,
			focusValidator: focusValidator,
			onInteraction: onInteraction,
			onReturnIdle: null
		);
		return new DiegeticStationpediaEmbed(ui);
	}

	/// <summary>Highlights IC10 source code into safe TextMeshPro rich text for preview panes.</summary>
	public static string HighlightIc10(string source) =>
		Ic10SyntaxHighlighter.Highlight(source ?? string.Empty, allowLongStrings: Vt10Compat.IsInstalled);

	/// <summary>Embeds the diegetic IC10 code editor and local scripts library inside <paramref name="parent"/>.</summary>
	public static DiegeticIc10EditorEmbed CreateIc10EditorEmbed(
		Motherboard owner,
		RectTransform parent,
		DiegeticIc10HostCallbacks callbacks
	) {
		return new DiegeticIc10EditorEmbed(owner, parent, callbacks ?? new DiegeticIc10HostCallbacks());
	}

	/// <summary>Resolves a registered external board adapter, if any.</summary>
	internal static ConsoleBoardAdapter TryCreateBoardAdapter(Motherboard board) {
		if (board == null || !BoardFactories.TryGetValue(board.GetType(), out var factory)) {
			return null;
		}
		IDiegeticBoardCallbacks cb = factory(board);
		return cb != null ? new ExternalBoardAdapterBridge(board, cb) : null;
	}

	/// <summary>Resolves a registered external cartridge adapter, if any.</summary>
	internal static CartridgeScreenAdapter TryCreateCartridgeAdapter(Cartridge cartridge) {
		if (cartridge == null || !CartridgeFactories.TryGetValue(cartridge.GetType(), out var factory)) {
			return null;
		}
		IDiegeticCartridgeCallbacks cb = factory(cartridge);
		return cb != null ? new ExternalCartridgeAdapterBridge(cartridge, cb) : null;
	}

	/// <summary>Adapts external <see cref="IDiegeticBoardCallbacks"/> into an internal <see cref="ConsoleBoardAdapter"/>.</summary>
	private sealed class ExternalBoardAdapterBridge : ConsoleBoardAdapter {
		private readonly IDiegeticBoardCallbacks _cb;

		/// <summary>Creates a board bridge wrapping <paramref name="cb"/> for <paramref name="board"/>.</summary>
		public ExternalBoardAdapterBridge(Motherboard board, IDiegeticBoardCallbacks cb) : base(board) {
			_cb = cb;
		}

		/// <inheritdoc />
		public override ScreenStyle LiveScreenStyle => ScreenStyle.Terminal;

		/// <inheritdoc />
		public override float LiveReferenceSize => _cb.LiveReferenceSize;

		/// <inheritdoc />
		public override bool HasConfigScreen => false;

		/// <inheritdoc />
		public override float RefreshInterval => _cb.RefreshInterval;

		/// <inheritdoc />
		public override void BuildLiveScreen(RectTransform content) => _cb.BuildLiveScreen(content);

		/// <inheritdoc />
		public override void RefreshLive() => _cb.RefreshLive();

		/// <inheritdoc />
		protected override void OnViewportResized(Vector2 virtualSize, ScreenAspectLayout layout) => _cb.OnViewportResized(virtualSize);

		/// <inheritdoc />
		public override void OnDeactivated() => _cb.OnDeactivated();

		/// <inheritdoc />
		protected override void Dispose(bool disposing) {
			if (disposing) _cb.Dispose();
		}
	}

	/// <summary>Adapts external <see cref="IDiegeticCartridgeCallbacks"/> into an internal <see cref="CartridgeScreenAdapter"/>.</summary>
	private sealed class ExternalCartridgeAdapterBridge : CartridgeScreenAdapter {
		private readonly IDiegeticCartridgeCallbacks _cb;

		/// <summary>Creates a cartridge bridge wrapping <paramref name="cb"/> for <paramref name="cartridge"/>.</summary>
		public ExternalCartridgeAdapterBridge(Cartridge cartridge, IDiegeticCartridgeCallbacks cb) : base(cartridge) {
			_cb = cb;
		}

		/// <inheritdoc />
		public override ScreenStyle Style => ScreenStyle.Terminal;

		/// <inheritdoc />
		public override float ReferenceSize => _cb.ReferenceSize;

		/// <inheritdoc />
		public override float RefreshInterval => _cb.RefreshInterval;

		/// <inheritdoc />
		public override void BuildScreen(RectTransform content) => _cb.BuildScreen(content);

		/// <inheritdoc />
		public override void Refresh() => _cb.Refresh();

		/// <inheritdoc />
		public override bool HandleScroll(Vector2 scrollDelta) => _cb.HandleScroll(scrollDelta);

		/// <inheritdoc />
		public override void Cleanup() => _cb.Cleanup();
	}
}

/// <summary>Handle to an embedded <see cref="TabletStationpediaUi"/> instance.</summary>
public sealed class DiegeticStationpediaEmbed {
	private readonly TabletStationpediaUi _ui;

	internal DiegeticStationpediaEmbed(TabletStationpediaUi ui) {
		_ui = ui;
	}

	/// <summary>Whether the Stationpedia search field currently holds keyboard focus.</summary>
	public bool IsSearchFocused => _ui != null && _ui.IsSearchFocused;

	/// <summary>Forwards viewport resize events to the embedded Stationpedia layout.</summary>
	public void OnViewportResized(Vector2 virtualSize) => _ui?.OnViewportResized(virtualSize);

	/// <summary>Navigates back to the Stationpedia home index.</summary>
	public void NavigateHome() => _ui?.ResetToHome();

	/// <summary>Blurs the search input field when the host view is hidden.</summary>
	public void BlurSearch() => _ui?.BlurSearch();
}

/// <summary>Host callbacks for an embedded <see cref="DiegeticIc10EditorEmbed"/> instance.</summary>
public sealed class DiegeticIc10HostCallbacks {
	/// <summary>Invoked when the user chooses File &gt; New.</summary>
	public Action OnNew { get; set; }
	/// <summary>Invoked when the user chooses File &gt; Save (quick-save to active VFS or library target).</summary>
	public Action OnQuickSave { get; set; }
	/// <summary>Invoked when the user clicks File &gt; Open or Save As and wants the host to handle VFS browsing.</summary>
	public Action<bool> OnRequestVfsDialog { get; set; }
	/// <summary>Invoked after the buffer text is committed or modified.</summary>
	public Action<string> OnBufferChanged { get; set; }
	/// <summary>Returns the currently selected <see cref="ICircuitHolder"/> target for chip import/export.</summary>
	public Func<ICircuitHolder> GetSelectedHolder { get; set; }
	/// <summary>Returns the currently selected <see cref="ProgrammableChip"/> target for chip import/export.</summary>
	public Func<ProgrammableChip> GetSelectedChip { get; set; }
	/// <summary>Returns the display name of the current buffer.</summary>
	public Func<string> GetBufferName { get; set; }
}

/// <summary>Handle to an embedded diegetic IC10 editor, local scripts library, and optimising compiler.</summary>
public sealed class DiegeticIc10EditorEmbed {
	private readonly Motherboard _owner;
	private readonly DiegeticIc10HostCallbacks _host;
	private readonly ProgrammableChipEditorView _editor;
	private readonly ProgrammableChipFilesDialogue _libraryDialog;
	private bool _showingLibrary;
	private string _libraryDirName;
	private string _savedSnapshot = string.Empty;

	internal DiegeticIc10EditorEmbed(Motherboard owner, RectTransform parent, DiegeticIc10HostCallbacks host) {
		_owner = owner;
		_host = host;
		_editor = new ProgrammableChipEditorView(owner, parent, BuildEditorCallbacks());
		_libraryDialog = new ProgrammableChipFilesDialogue(parent, BuildLibraryCallbacks());
	}

	/// <summary>Current IC10 source text in the editor buffer.</summary>
	public string BufferValue => _editor != null ? _editor.BufferValue : string.Empty;

	/// <summary>Whether the code editor input currently has keyboard focus.</summary>
	public bool IsCodeFocused => _editor != null && _editor.IsCodeFocused;

	/// <summary>Replaces the editor buffer text and marks it clean against <paramref name="savedSnapshot"/>.</summary>
	public void SetBufferCode(string code, string savedSnapshot = null) {
		if (SetBufferCodeInternal(code, savedSnapshot)) {
			SetStatusMessage("Truncated at 128 KB editor limit", 5f);
		}
	}

	private bool SetBufferCodeInternal(string code, string savedSnapshot) {
		string text = code ?? string.Empty;
		bool truncated = _editor != null && _editor.SetBufferCode(text);
		string loaded = _editor != null ? _editor.BufferValue : text;
		_savedSnapshot = savedSnapshot ?? (truncated ? text : loaded);
		return truncated;
	}

	/// <summary>Displays a transient status toast in the editor status bar.</summary>
	public void SetStatusMessage(string message, float durationSeconds = 2.5f) =>
		_editor?.SetStatusMessage(message, durationSeconds);

	/// <summary>Opens Delightful Diegetics' built-in local <c>scripts/</c> library dialogue for import or export.</summary>
	public void OpenLocalLibrary(bool saveAs) {
		_showingLibrary = true;
		_editor?.CloseMenuAndBlur();
		_editor?.SetActive(false);
		_libraryDialog?.SetActive(true);
		_libraryDialog?.EnterMode(saveAs ? Ic10FileDialogueMode.SaveAs : Ic10FileDialogueMode.Open);
	}

	/// <summary>Imports source code from the currently selected <see cref="ProgrammableChip"/>.</summary>
	public void ImportFromSelectedChip() {
		ProgrammableChip chip = _host.GetSelectedChip?.Invoke();
		if (chip == null) {
			SetStatusMessage("No IC10 chip selected", 2.5f);
			return;
		}
		string code = chip.SourceCode.ToString() ?? string.Empty;
		SetBufferCode(code);
		_host.OnBufferChanged?.Invoke(code);
		SetStatusMessage("Imported from chip", 2.5f);
	}

	/// <summary>Compiles (with <c>#include</c> and optional minify) and flashes the currently selected chip.</summary>
	public void ExportToSelectedChip() {
		ICircuitHolder holder = _host.GetSelectedHolder?.Invoke();
		if (holder == null) {
			SetStatusMessage("No target IC chip", 3f);
			return;
		}
		string bufferName = _host.GetBufferName?.Invoke() ?? "Buffer";
		string toast = ProgrammableChipRuntimeHelper.ExportToHolder(
			holder,
			_host.GetSelectedChip?.Invoke(),
			BufferValue,
			bufferName,
			_editor != null && _editor.MinifyOnExport,
			_libraryDialog.EnsureScriptCacheLoaded(),
			out Ic10SourceMap map
		);
		if (map != null) {
			_editor?.SetLastCompiledMap(map);
		}
		SetStatusMessage(toast, 3.5f);
		ConsoleBoardHost.NotifyDirty(_owner);
	}

	/// <summary>Refreshes the editor status bar or active local library dialogue.</summary>
	public void RefreshLive() {
		if (_showingLibrary) {
			_libraryDialog?.Refresh();
			return;
		}
		string bufferName = _host.GetBufferName?.Invoke() ?? "Buffer";
		_editor?.RefreshLive(bufferName, _libraryDirName, _savedSnapshot);
	}

	/// <summary>Blurs inputs and closes popups when switching away from the Code Editor app.</summary>
	public void OnDeactivated() {
		_editor?.CloseMenuAndBlur();
		_libraryDialog?.BlurInputs();
	}

	private EditorViewCallbacks BuildEditorCallbacks() => new() {
		OnNew = HandleNew,
		OnOpenFiles = OnMenuOpenFiles,
		OnQuickSave = HandleQuickSave,
		OnImport = ImportFromSelectedChip,
		OnExport = ExportToSelectedChip,
		OnBufferCommitted = HandleBufferCommitted,
		GetSelectedHolder = ResolveSelectedHolder,
		GetSelectedChip = ResolveSelectedChip,
		GetCachedScripts = () => _libraryDialog.EnsureScriptCacheLoaded(),
		GetBufferName = ResolveBufferName
	};

	private FilesDialogueCallbacks BuildLibraryCallbacks() => new() {
		GetBufferCode = () => BufferValue,
		GetBufferName = ResolveBufferName,
		GetScriptDirName = () => _libraryDirName,
		OnScriptOpened = OnLibraryScriptOpened,
		OnScriptSaved = OnLibraryScriptSaved,
		OnActiveScriptRenamed = (_, _) => { },
		OnActiveScriptDeleted = OnLibraryScriptDeleted,
		OnClosed = CloseLibraryDialog
	};

	private void HandleNew() => _host.OnNew?.Invoke();
	private void HandleQuickSave() => _host.OnQuickSave?.Invoke();
	private void HandleBufferCommitted() => _host.OnBufferChanged?.Invoke(BufferValue);
	private ICircuitHolder ResolveSelectedHolder() => _host.GetSelectedHolder?.Invoke();
	private ProgrammableChip ResolveSelectedChip() => _host.GetSelectedChip?.Invoke();
	private string ResolveBufferName() => _host.GetBufferName?.Invoke() ?? "Buffer";

	private void OnLibraryScriptDeleted(string dir) {
		if (string.Equals(_libraryDirName, dir, StringComparison.OrdinalIgnoreCase)) {
			_libraryDirName = null;
		}
	}

	private void OnMenuOpenFiles(Ic10FileDialogueMode mode) {
		if (mode == Ic10FileDialogueMode.Backups) {
			_showingLibrary = true;
			_editor?.CloseMenuAndBlur();
			_editor?.SetActive(false);
			_libraryDialog?.SetActive(true);
			_libraryDialog?.EnterMode(Ic10FileDialogueMode.Backups);
			return;
		}
		if (_host.OnRequestVfsDialog != null) {
			_host.OnRequestVfsDialog(mode == Ic10FileDialogueMode.SaveAs);
			return;
		}
		OpenLocalLibrary(mode == Ic10FileDialogueMode.SaveAs);
	}

	private void OnLibraryScriptOpened(string code, string fullTitle, string dirName, bool fromBackup) {
		_libraryDirName = dirName;
		bool truncated = SetBufferCodeInternal(code, savedSnapshot: null);
		_host.OnBufferChanged?.Invoke(BufferValue);
		CloseLibraryDialog();
		string status = fromBackup ? $"Restored {fullTitle}" : $"Imported {fullTitle}";
		if (truncated) {
			status += " (truncated at 128 KB)";
		}
		SetStatusMessage(status, truncated ? 5f : 2.5f);
	}

	private void OnLibraryScriptSaved(string fullTitle, string dirName, string code, string leafName) {
		_libraryDirName = dirName;
		_savedSnapshot = code;
		CloseLibraryDialog();
		SetStatusMessage($"Exported {leafName}", 2.5f);
	}

	private void CloseLibraryDialog() {
		_libraryDialog?.BlurInputs();
		_showingLibrary = false;
		_libraryDialog?.SetActive(false);
		_editor?.SetActive(true);
		_editor?.InvalidateBudget();
		_editor?.RefreshLineNumbers();
		ConsoleBoardHost.NotifyDirty(_owner);
	}
}
