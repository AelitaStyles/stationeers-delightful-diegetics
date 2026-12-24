// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Networks;
using Objects.Rockets;
using Stationeers.ModKit;

namespace DelightfulDiegetics.Boards;

/// <summary>
/// Abstracts rocket control operations shared between console <see cref="RocketMotherboard"/>
/// adapters and standalone <see cref="CrewModuleScreen"/> displays.
/// </summary>
internal interface IRocketControlBackend {
	/// <summary>Returns the currently active rocket avionics device, or <c>null</c> if none is connected.</summary>
	RocketAvionicsDevice GetSelectedAvionics();

	/// <summary>Returns the onboard device list for the currently active rocket, or <c>null</c> if unavailable.</summary>
	List<Device> GetConnectedDevices();

	/// <summary>Returns the currently selected onboard logicable device, or <c>null</c> if none is selected.</summary>
	ILogicable GetSelectedLogicable();

	/// <summary>Selects an onboard rocket device by <see cref="Thing.ReferenceId"/>.</summary>
	void SelectDevice(long deviceReferenceId);

	/// <summary>Attempts to read a cached logic value for the currently selected device (used by MP motherboard sync).</summary>
	bool TryGetCachedLogicValue(LogicType type, out double value);

	/// <summary>Writes <paramref name="newValue"/> to <paramref name="logicType"/> on the target rocket device.</summary>
	void SetLogicValue(float newValue, LogicType logicType, long deviceReferenceId);

	/// <summary>Returns <c>true</c> if <paramref name="device"/> is pinned to the top of the device list.</summary>
	bool IsDevicePinned(Device device);

	/// <summary>Toggles the pinned state of the device identified by <paramref name="deviceReferenceId"/>.</summary>
	void ToggleDevicePin(long deviceReferenceId);

	/// <summary>Returns <c>true</c> if <paramref name="logicType"/> on <paramref name="device"/> is pinned.</summary>
	bool IsLogicValuePinned(ILogicable device, LogicType logicType);

	/// <summary>Toggles the pinned state of <paramref name="logicType"/> on <paramref name="deviceReferenceId"/>.</summary>
	void ToggleLogicValuePin(long deviceReferenceId, LogicType logicType);

	/// <summary>Sets the automated engine shut-off autopilot flag on the active rocket.</summary>
	void SetAutoShutOff(bool newState);

	/// <summary>Sets the automated landing autopilot flag on the active rocket.</summary>
	void SetAutoLand(bool newState);

	/// <summary>Selects the atmospheric re-entry landing profile by zero-based dropdown index.</summary>
	void SetLandingProfile(int index);

	/// <summary>Abandons and destroys the currently active rocket.</summary>
	void AbandonRocket();

	/// <summary>Marks the owning WorldSpace screen dirty for immediate refresh.</summary>
	void NotifyDirty();
}

/// <summary>
/// <see cref="IRocketControlBackend"/> implementation backed by a console <see cref="RocketMotherboard"/>.
/// </summary>
internal sealed class RocketMotherboardBackend : IRocketControlBackend {
	private static readonly List<Device> EmptyDevices = new();

	private readonly RocketMotherboard _board;

	/// <summary>Creates a backend delegating to <paramref name="board"/>.</summary>
	public RocketMotherboardBackend(RocketMotherboard board) {
		_board = board;
	}

	/// <inheritdoc />
	public RocketAvionicsDevice GetSelectedAvionics() =>
		_board != null ? _board.SelectedRocket()?.Avionics : null;

	/// <inheritdoc />
	public List<Device> GetConnectedDevices() =>
		_board?.SelectedRocket()?.DownLink?.DataCableNetwork?.DeviceList ?? EmptyDevices;

	/// <inheritdoc />
	public ILogicable GetSelectedLogicable() =>
		_board != null ? _board.SelectedLogicable() : null;

	/// <inheritdoc />
	public void SelectDevice(long deviceReferenceId) {
		_board?.DeviceSelected(deviceReferenceId);
	}

	/// <inheritdoc />
	public bool TryGetCachedLogicValue(LogicType type, out double value) {
		if (_board != null && _board.SelectedDeviceLogicValues.TryGetValue((int)type, out value)) {
			return true;
		}
		value = 0.0;
		return false;
	}

	/// <inheritdoc />
	public void SetLogicValue(float newValue, LogicType logicType, long deviceReferenceId) {
		_board?.LogicValueChanged(newValue, logicType, deviceReferenceId);
	}

	/// <inheritdoc />
	public bool IsDevicePinned(Device device) =>
		_board != null && device != null && _board.IsDevicePinned(device);

	/// <inheritdoc />
	public void ToggleDevicePin(long deviceReferenceId) {
		_board?.ToggleDevicePinState(deviceReferenceId);
	}

	/// <inheritdoc />
	public bool IsLogicValuePinned(ILogicable device, LogicType logicType) =>
		_board != null && device != null && _board.IsLogicValuePinned(device, logicType);

	/// <inheritdoc />
	public void ToggleLogicValuePin(long deviceReferenceId, LogicType logicType) {
		_board?.ToggleLogicValuePinState(deviceReferenceId, logicType);
	}

	/// <inheritdoc />
	public void SetAutoShutOff(bool newState) {
		_board?.OnAutoShutOffToggled(newState);
	}

	/// <inheritdoc />
	public void SetAutoLand(bool newState) {
		_board?.OnAutoLandToggled(newState);
	}

	/// <inheritdoc />
	public void SetLandingProfile(int index) {
		_board?.OnLandingProfileSelected(index);
	}

	/// <inheritdoc />
	public void AbandonRocket() {
		_board?.AbandonRocket();
	}

	/// <inheritdoc />
	public void NotifyDirty() {
		ConsoleBoardHost.NotifyDirty(_board);
	}
}

/// <summary>
/// <see cref="IRocketControlBackend"/> implementation pulling telemetry and sending commands directly
/// from a standalone <see cref="CrewModuleScreen"/>'s <see cref="RocketNetwork"/>.
/// </summary>
internal sealed class CrewModuleRocketBackend : IRocketControlBackend {
	private static readonly List<Device> EmptyDevices = new();

	private readonly CrewModuleScreen _screen;
	private readonly Action _onDirty;
	private readonly HashSet<long> _pinnedDevices = new();
	private readonly HashSet<(long, LogicType)> _pinnedLogicValues = new();

	private long _selectedDeviceId;

	/// <summary>Creates a backend reading from <paramref name="screen"/>'s rocket network.</summary>
	public CrewModuleRocketBackend(CrewModuleScreen screen, Action onDirty) {
		_screen = screen;
		_onDirty = onDirty;
	}

	/// <inheritdoc />
	public RocketAvionicsDevice GetSelectedAvionics() =>
		FindRocketInternal<RocketAvionicsDevice>(_screen != null ? _screen.RocketNetwork : null);

	/// <inheritdoc />
	public List<Device> GetConnectedDevices() {
		if (_screen == null) return EmptyDevices;

		RocketDataDownLink downLink = FindRocketInternal<RocketDataDownLink>(_screen.RocketNetwork);
		if (downLink != null && downLink.DataCableNetwork != null) {
			return downLink.DataCableNetwork.DeviceList;
		}

		RocketAvionicsDevice avionics = GetSelectedAvionics();
		if (avionics != null && avionics.DataCableNetwork != null) {
			return avionics.DataCableNetwork.DeviceList;
		}

		return _screen.DataCableNetwork?.DeviceList ?? EmptyDevices;
	}

	/// <inheritdoc />
	public ILogicable GetSelectedLogicable() {
		if (_selectedDeviceId == 0) return null;
		List<Device> devices = GetConnectedDevices();
		if (devices == null) return null;
		for (int i = 0; i < devices.Count; i++) {
			Device device = devices[i];
			if (device != null && device.ReferenceId == _selectedDeviceId) {
				return device;
			}
		}
		return null;
	}

	/// <inheritdoc />
	public void SelectDevice(long deviceReferenceId) {
		_selectedDeviceId = deviceReferenceId;
	}

	/// <inheritdoc />
	public bool TryGetCachedLogicValue(LogicType type, out double value) {
		value = 0.0;
		return false;
	}

	/// <inheritdoc />
	public void SetLogicValue(float newValue, LogicType logicType, long deviceReferenceId) {
		if (NetworkManager.IsClient) {
			NetworkClient.SendToServer(new SetLogicValueMessage {
				DeviceReferenceId = deviceReferenceId,
				LogicType = logicType,
				LogicValue = newValue
			});
			return;
		}
		if (ThingLifetime.TryFindAlive(deviceReferenceId, out Device device)) {
			device.SetLogicValue(logicType, newValue);
		}
	}

	/// <inheritdoc />
	public bool IsDevicePinned(Device device) =>
		device != null && _pinnedDevices.Contains(device.ReferenceId);

	/// <inheritdoc />
	public void ToggleDevicePin(long deviceReferenceId) {
		if (!_pinnedDevices.Remove(deviceReferenceId)) {
			_pinnedDevices.Add(deviceReferenceId);
		}
	}

	/// <inheritdoc />
	public bool IsLogicValuePinned(ILogicable device, LogicType logicType) =>
		device != null && _pinnedLogicValues.Contains((device.ReferenceId, logicType));

	/// <inheritdoc />
	public void ToggleLogicValuePin(long deviceReferenceId, LogicType logicType) {
		var key = (deviceReferenceId, logicType);
		if (!_pinnedLogicValues.Remove(key)) {
			_pinnedLogicValues.Add(key);
		}
	}

	/// <inheritdoc />
	public void SetAutoShutOff(bool newState) {
		RocketAvionicsDevice avionics = GetSelectedAvionics();
		if (avionics == null || avionics.Rocket == null) return;
		if (NetworkManager.IsClient) {
			NetworkClient.SendToServer(new AutoShutOffRocketMessage {
				AvionicsId = avionics.ReferenceId,
				NewState = newState
			});
			return;
		}
		avionics.SetAutoShutOff(newState);
	}

	/// <inheritdoc />
	public void SetAutoLand(bool newState) {
		RocketAvionicsDevice avionics = GetSelectedAvionics();
		if (avionics == null || avionics.Rocket == null) return;
		if (NetworkManager.IsClient) {
			NetworkClient.SendToServer(new AutoLandRocketMessage {
				AvionicsId = avionics.ReferenceId,
				NewState = newState
			});
			return;
		}
		avionics.SetAutoLand(newState);
	}

	/// <inheritdoc />
	public void SetLandingProfile(int index) {
		RocketAvionicsDevice avionics = GetSelectedAvionics();
		if (avionics == null || avionics.Rocket == null) return;
		ReEntryProfile profile = (ReEntryProfile)(index + 1);
		if (NetworkManager.IsClient) {
			NetworkClient.SendToServer(new SetReEntryProfileMessage {
				AvionicsId = avionics.ReferenceId,
				ReEntryProfile = profile
			});
			return;
		}
		avionics.SetReEntryProfile(profile);
	}

	/// <inheritdoc />
	public void AbandonRocket() {
		RocketAvionicsDevice avionics = GetSelectedAvionics();
		if (avionics == null || avionics.Rocket == null) return;
		if (NetworkManager.IsClient) {
			NetworkClient.SendToServer(new AbandonRocketMessage {
				RocketId = avionics.Rocket.ReferenceId
			});
			return;
		}
		avionics.Rocket.AbandonRocket();
	}

	/// <inheritdoc />
	public void NotifyDirty() {
		_onDirty?.Invoke();
	}

	/// <summary>Finds the first live rocket internal component of type <typeparamref name="T"/> on <paramref name="network"/>.</summary>
	private static T FindRocketInternal<T>(RocketNetwork network) where T : class {
		List<IRocketInternals> internals = network?.Internals;
		if (internals == null) return null;
		for (int i = 0; i < internals.Count; i++) {
			if (internals[i] is T found && (found is not Thing thing || ThingLifetime.IsAlive(thing))) {
				return found;
			}
		}
		return null;
	}
}
