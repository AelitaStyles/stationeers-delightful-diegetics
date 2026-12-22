// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Assets.Scripts.UI;
using DelightfulDiegetics.Boards;
using DelightfulDiegetics.Doors;
using DelightfulDiegetics.Networking.Messages;
using Stationeers.PrefabKit;
using Stationeers.UiKit;
using UnityEngine;

namespace DelightfulDiegetics.Airlocks;

/// <summary>
/// Operational state for a headless <see cref="LogicAirlockControllerBase"/>.
/// </summary>
public enum LogicAirlockState : byte {
	/// <summary>Unconfigured, unpowered, or missing required linked devices.</summary>
	Disabled = 0,

	/// <summary>Chamber is pressurised for the interior side.</summary>
	PressurizedInterior = 1,

	/// <summary>Chamber is pressurised (or evacuated) for the exterior side.</summary>
	PressurizedExterior = 2,

	/// <summary>Evacuating chamber gas before cycling to the exterior.</summary>
	DepressurizingToExterior = 3,

	/// <summary>Pressurising chamber to the exterior target pressure.</summary>
	PressurizingToExterior = 4,

	/// <summary>Evacuating chamber gas before cycling to the interior.</summary>
	DepressurizingToInterior = 5,

	/// <summary>Pressurising chamber to the interior target pressure.</summary>
	PressurizingToInterior = 6
}

/// <summary>
/// Shared base class for headless screw-terminal Airlock Controllers (<see cref="LogicAirlockController"/>
/// and <see cref="LogicAdvancedAirlockController"/>) built from <c>ItemKitAirlockController</c>.
/// </summary>
public abstract class LogicAirlockControllerBase : LogicUnitBase, IDiegeticAirlockController {
	/// <summary>Unused <see cref="Thing.NetworkUpdateFlags"/> bit syncing linked device IDs and target pressures in live multiplayer.</summary>
	private const ushort LinksNetworkFlag = 1024;

	private readonly LogicAirlockLinks _saved = new();

	private Door _interiorDoor;
	private Door _exteriorDoor;
	private Device _primaryVentDevice;
	private Device _secondaryVentDevice;
	private GasSensor _sensor;
	private WallLight _warningLight;
	private Speaker _speaker;
	private LogicAirlockState _airlockState = LogicAirlockState.Disabled;

	/// <summary>Target pressure (kPa) for the interior side (defaults to 101.325 kPa).</summary>
	protected double TargetInteriorKpa = 101.325;

	/// <summary>Target pressure (kPa) for the exterior side (0 kPa for standard vacuum airlock).</summary>
	protected double TargetExteriorKpa;

	/// <summary>Whether this variant uses a second vent for pressurising to the exterior atmosphere.</summary>
	protected abstract bool IsAdvancedMode { get; }

	/// <summary>Exposes <see cref="IsAdvancedMode"/> to internal airlock helpers.</summary>
	internal bool IsAdvancedVariant => IsAdvancedMode;

	/// <summary>Exposes <see cref="TargetInteriorKpa"/> to internal airlock helpers.</summary>
	internal double InteriorTargetPressureKpa => TargetInteriorKpa;

	/// <summary>Exposes <see cref="TargetExteriorKpa"/> to internal airlock helpers.</summary>
	internal double ExteriorTargetPressureKpa => TargetExteriorKpa;

	/// <inheritdoc />
	public long ControllerId => ReferenceId;

	/// <inheritdoc />
	public Thing ControllerThing => this;

	/// <inheritdoc />
	public Door InteriorDoor => _interiorDoor;

	/// <inheritdoc />
	public Door ExteriorDoor => _exteriorDoor;

	/// <summary>Primary (or interior) active vent linked to this controller.</summary>
	public IPoweredVent PrimaryVent => _primaryVentDevice as IPoweredVent;

	/// <summary>Secondary (exterior) active vent used by <see cref="LogicAdvancedAirlockController"/>.</summary>
	public IPoweredVent SecondaryVent => _secondaryVentDevice as IPoweredVent;

	/// <summary>Linked chamber <see cref="GasSensor"/>.</summary>
	public GasSensor ChamberSensor => _sensor;

	/// <summary>Optional linked warning <see cref="WallLight"/>.</summary>
	public WallLight WarningLight => _warningLight;

	/// <summary>Optional linked warning <see cref="Speaker"/>.</summary>
	public Speaker WarningSpeaker => _speaker;

	/// <summary>Current airlock state machine phase.</summary>
	public LogicAirlockState AirlockState => _airlockState;

	/// <inheritdoc />
	public bool IsControllerPowered => OnOff && Powered;

	/// <inheritdoc />
	public override bool IsOperable => LogicAirlockCoordinator.IsOperable(this);

	/// <inheritdoc />
	public bool IsInTransit => _airlockState is LogicAirlockState.DepressurizingToExterior
		or LogicAirlockState.PressurizingToExterior
		or LogicAirlockState.DepressurizingToInterior
		or LogicAirlockState.PressurizingToInterior;

	/// <inheritdoc />
	public bool CanStartCycle => IsOperable && !IsInTransit;

	/// <inheritdoc />
	public string StateCaption {
		get {
			if (!IsOperable) {
				return "NOT SET UP";
			}
			return _airlockState switch {
				LogicAirlockState.PressurizedInterior => "INTERIOR",
				LogicAirlockState.PressurizedExterior => "EXTERIOR",
				LogicAirlockState.DepressurizingToExterior or LogicAirlockState.DepressurizingToInterior => "DEPRESSURISING",
				LogicAirlockState.PressurizingToExterior or LogicAirlockState.PressurizingToInterior => "PRESSURISING",
				_ => "READY"
			};
		}
	}

	/// <inheritdoc />
	public string CycleActionLabel {
		get {
			if (!IsOperable) {
				return "NOT\nSET UP";
			}
			return _airlockState switch {
				LogicAirlockState.PressurizedInterior => "CYCLE TO\nEXTERIOR",
				LogicAirlockState.PressurizedExterior => "CYCLE TO\nINTERIOR",
				LogicAirlockState.DepressurizingToExterior or LogicAirlockState.PressurizingToExterior
					or LogicAirlockState.DepressurizingToInterior or LogicAirlockState.PressurizingToInterior => "CANCEL",
				_ => "CYCLE TO\nEXTERIOR"
			};
		}
	}

	/// <inheritdoc />
	public ScreenVariant CycleActionVariant {
		get {
			if (!IsOperable) {
				return ScreenVariant.Neutral;
			}
			return IsInTransit ? ScreenVariant.Warning : ScreenVariant.Light;
		}
	}

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
	}

	/// <inheritdoc />
	public override void OnDeregistered() {
		LogicAirlockCoordinator.OnControllerDeregistered(this);
		base.OnDeregistered();
	}

	/// <inheritdoc />
	public override void OnPowerTick() {
		base.OnPowerTick();
		LogicAirlockLinkHelper.EnqueueInitIfSimulation(ReferenceId);
	}

	/// <inheritdoc />
	public override void OnInteractableUpdated(Interactable interactable) {
		base.OnInteractableUpdated(interactable);
		LogicAirlockLinkHelper.OnInteractableUpdated(this, interactable);
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = base.SerializeSave();
		LogicAirlockPersistence.WriteSave(ReferenceId, data, LogicAirlockPersistence.Capture(this));
		return data;
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData savedData) {
		base.DeserializeSave(savedData);
		if (LogicAirlockPersistence.TryReadSave(ReferenceId, savedData, _saved)) {
			_airlockState = _saved.State;
			TargetInteriorKpa = _saved.TargetInteriorKpa;
			TargetExteriorKpa = _saved.TargetExteriorKpa;
		}
	}

	/// <inheritdoc />
	public override void OnFinishedLoad() {
		base.OnFinishedLoad();
		LogicAirlockPersistence.ApplyLinks(this, _saved);
		LogicAirlockLinkHelper.EnqueueInitIfSimulation(ReferenceId);
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		LogicAirlockPersistence.WriteNetwork(writer, LogicAirlockPersistence.Capture(this));
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		LogicAirlockPersistence.ReadNetwork(reader, _saved);
		ApplySavedSnapshot();
	}

	/// <inheritdoc />
	public override void BuildUpdate(RocketBinaryWriter writer, ushort networkUpdateType) {
		base.BuildUpdate(writer, networkUpdateType);
		if (IsNetworkUpdateRequired(LinksNetworkFlag, networkUpdateType)) {
			LogicAirlockPersistence.WriteNetwork(writer, LogicAirlockPersistence.Capture(this));
		}
	}

	/// <inheritdoc />
	public override void ProcessUpdate(RocketBinaryReader reader, ushort networkUpdateType) {
		base.ProcessUpdate(reader, networkUpdateType);
		if (IsNetworkUpdateRequired(LinksNetworkFlag, networkUpdateType)) {
			LogicAirlockPersistence.ReadNetwork(reader, _saved);
			ApplySavedSnapshot();
		}
	}

	/// <inheritdoc />
	public override PassiveTooltip GetPassiveTooltip(Collider hitCollider) {
		PassiveTooltip tooltip = base.GetPassiveTooltip(hitCollider);
		LogicAirlockLinkHelper.ApplyExtendedTooltip(this, hitCollider, tooltip);
		return tooltip;
	}

	/// <inheritdoc />
	AirlockChamberSnapshot IDiegeticAirlockController.SampleChamber() => SampleChamber();

	/// <summary>Samples chamber pressure, temperature, gauge fill, and crew hazard text.</summary>
	internal AirlockChamberSnapshot SampleChamber() => LogicAirlockCoordinator.SampleChamber(this);

	/// <inheritdoc />
	public void TriggerCycle(bool fromExterior) =>
		LogicAirlockCoordinator.DispatchCommand(this, LogicAirlockCommand.Cycle, fromExterior);

	/// <inheritdoc />
	public void TriggerSafeCancel() => LogicAirlockCoordinator.DispatchCommand(this, LogicAirlockCommand.SafeCancel);

	/// <inheritdoc />
	public void TriggerEmergencyOverride() => LogicAirlockCoordinator.DispatchCommand(this, LogicAirlockCommand.EmergencyOverride);

	/// <summary>Flags linked devices and target pressures for live multiplayer replication on the next server tick.</summary>
	internal void MarkLinksDirty() {
		if (NetworkManager.IsServer) {
			NetworkUpdateFlags |= LinksNetworkFlag;
		}
	}

	/// <summary>Executes a server-validated cycle, cancel, or emergency override command.</summary>
	internal void ExecuteServerCommand(LogicAirlockCommand command) =>
		LogicAirlockCoordinator.ExecuteServerCommand(this, command);

	/// <summary>Applies an authoritative state update received on a multiplayer client and refreshes door displays.</summary>
	internal void ApplyReplicatedState(LogicAirlockState state) {
		ApplyStateLocal(state);
		LogicAirlockCoordinator.NotifyDoorDisplays(this);
	}

	/// <summary>Updates the local airlock state and mirrors it into <see cref="LogicUnitBase.Setting"/>.</summary>
	internal void ApplyStateLocal(LogicAirlockState state) {
		_airlockState = state;
		Setting = (double)state;
	}

	/// <summary>Updates airlock state on the server and broadcasts to clients.</summary>
	internal void SetStateServer(LogicAirlockState state) => LogicAirlockCoordinator.SetStateServer(this, state);

	/// <summary>Stops vents, clears warnings, opens the destination door, and records the terminal state.</summary>
	internal void FinishOpenDoorServer(bool openInterior, LogicAirlockState endState) =>
		LogicAirlockCoordinator.FinishOpenDoorServer(this, openInterior, endState);

	/// <summary>Toggles optional warning lights and speakers on the server.</summary>
	internal void SetWarningsServer(bool active) => LogicAirlockCoordinator.SetWarningsServer(this, active);

	/// <summary>Switches off both linked vents on the server if still alive.</summary>
	internal void StopAllVentsServer() => LogicAirlockCoordinator.StopAllVents(this);

	/// <summary>Marks both linked doors dirty so their WorldSpace displays refresh immediately.</summary>
	internal void NotifyDoorDisplays() => LogicAirlockCoordinator.NotifyDoorDisplays(this);

	/// <summary>Cycles a screwdriver-selectable device slot across matching devices on the connected cable networks.</summary>
	protected DelayedActionInstance HandleDeviceScrew<TDevice>(
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		TDevice current,
		Action<TDevice> assign,
		bool allowClear,
		Func<TDevice, bool> filter = null
	) where TDevice : Device =>
		LogicAirlockLinkHelper.HandleDeviceScrew(this, interactable, interaction, doAction, current, assign, allowClear, filter);

	/// <summary>Assigns the interior airlock door and updates door-to-controller lookup bindings.</summary>
	protected void SetInteriorDoor(Door door) => LogicAirlockCoordinator.RebindDoor(this, ref _interiorDoor, door);

	/// <summary>Assigns the exterior airlock door and updates door-to-controller lookup bindings.</summary>
	protected void SetExteriorDoor(Door door) => LogicAirlockCoordinator.RebindDoor(this, ref _exteriorDoor, door);

	/// <summary>Assigns the primary (or interior) active vent.</summary>
	protected void SetPrimaryVent(Device vent) => _primaryVentDevice = vent;

	/// <summary>Assigns the secondary (exterior) active vent.</summary>
	protected void SetSecondaryVent(Device vent) => _secondaryVentDevice = vent;

	/// <summary>Assigns the chamber gas sensor.</summary>
	protected void SetSensor(GasSensor sensor) => _sensor = sensor;

	/// <summary>Assigns the optional warning light.</summary>
	protected void SetWarningLight(WallLight light) => _warningLight = light;

	/// <summary>Assigns the optional warning speaker.</summary>
	protected void SetWarningSpeaker(Speaker speaker) => _speaker = speaker;

	/// <summary>Assigns all resolved linked devices from persistence or network updates and refreshes door displays.</summary>
	internal void ApplyResolvedLinks(
		Door interiorDoor,
		Door exteriorDoor,
		Device primaryVent,
		Device secondaryVent,
		GasSensor sensor,
		WallLight light,
		Speaker speaker
	) {
		SetInteriorDoor(interiorDoor);
		SetExteriorDoor(exteriorDoor);
		_primaryVentDevice = primaryVent;
		_secondaryVentDevice = secondaryVent;
		_sensor = sensor;
		_warningLight = light;
		_speaker = speaker;
		NotifyDoorDisplays();
	}

	/// <summary>Applies deserialised state, target pressures, and linked device references from <see cref="_saved"/>.</summary>
	private void ApplySavedSnapshot() {
		ApplyStateLocal(_saved.State);
		TargetInteriorKpa = _saved.TargetInteriorKpa;
		TargetExteriorKpa = _saved.TargetExteriorKpa;
		LogicAirlockPersistence.ApplyLinks(this, _saved);
	}
}
