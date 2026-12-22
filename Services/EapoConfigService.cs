// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using ProperHush.Models;

namespace ProperHush.Services;

public sealed partial class EapoConfigService : IEapoConfigService, IDisposable
{
	private const string EapoRegistrySubKey = @"SOFTWARE\EqualizerAPO";
	private const string EapoChildAposSubKey = @"SOFTWARE\EqualizerAPO\Child APOs";
	private const string WindowsUninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
	private const string MmDevicesRenderSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
	private const string FxPropertiesSubKeyName = "FxProperties";
	private const string PropertiesSubKeyName = "Properties";
	private const string EapoClsidCore = "EACD2258-FCAC-4FF4-B36D-419E924A6D79";
	private const string EapoConfigPathValueName = "ConfigPath";
	private const string EapoInstallPathValueName = "InstallPath";
	private const string DefaultEapoInstallDir = @"C:\Program Files\EqualizerAPO";
	private const string EapoConfigSubDirName = "config";
	private const string EapoDeviceSelectorExeName = "DeviceSelector.exe";
	private const string EapoConfiguratorExeName = "Configurator.exe";
	private const string EapoCoreDllName = "EqualizerAPO.dll";
	private const string EapoMissingStatusMessage = "Core Equalizer-APO installation not found!";
	private const string DeviceStateValueName = "DeviceState";
	private const string DeviceNameValueName = "DeviceName";
	private const string ConnectionNameValueName = "ConnectionName";
	private const string DeviceGuidValueName = "DeviceGuid";
	private const string PkeyDeviceDesc = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
	private const string PkeyDeviceFriendlyName = "{a45c254e-df1c-4efd-8020-67d146a850e0},14";
	private const string PkeyDeviceInterfaceFriendlyName = "{026e516e-b814-414b-83cd-856d6fef4822},2";
	private const string PkeyMmDevicesAdapterName = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
	private const string DefaultEapoConfigDir = @"C:\Program Files\EqualizerAPO\config";
	private const string RootConfigFileName = "config.txt";
	private const string ManagedConfigFileName = "ProperHush_Active.txt";
	private const string DefaultEapoPreampLine = "Preamp: -6 dB";
	private const string DefaultEapoExampleIncludeLine = "Include: example.txt";
	private const string DefaultEapoGraphicEqLine = "GraphicEQ: 25 0; 40 0; 63 0; 100 0; 160 0; 250 0; 400 0; 630 0; 1000 0; 1600 0; 2500 0; 4000 0; 6300 0; 10000 0; 16000 0";
	private const string EmbeddedPluginResourceName = "ProperHush.Plugins.ClipSoftly.dll";
	private const string ManagedPluginSubDirName = "ProperHush";
	private const string FallbackPluginSubDirectory = @"ProperHush\Plugins";
	private const string PluginDllFileName = "ClipSoftly.dll";
	private const string RenderEndpointPrefix = "{0.0.0.00000000}.";
	private const string CaptureEndpointPrefix = "{0.0.1.00000000}.";
	private const uint DeviceStateActive = 0x00000001;
	private const int DeviceStateNotPresent = 0x00000004;
	private const int EDataFlowRender = 0;
	private const int ERoleMultimedia = 1;
	private const uint ClsCtxAll = 23;
	private const uint StgmRead = 0;
	private const ushort VtUi4 = 19;
	private const ushort VtLpwstr = 31;
	private const ushort VtBlob = 65;
	private const ushort WaveFormatTagExtensible = 0xFFFE;
	private const uint SpeakerFrontLeft = 0x00000001;
	private const uint SpeakerFrontRight = 0x00000002;
	private const uint SpeakerFrontCenter = 0x00000004;
	private const uint SpeakerLowFrequency = 0x00000008;
	private const uint SpeakerBackLeft = 0x00000010;
	private const uint SpeakerBackRight = 0x00000020;
	private const uint SpeakerBackCenter = 0x00000100;
	private const uint SpeakerSideLeft = 0x00000200;
	private const uint SpeakerSideRight = 0x00000400;
	private const uint EapoMaskStereo = SpeakerFrontLeft | SpeakerFrontRight;
	private const uint EapoMaskQuad = SpeakerFrontLeft | SpeakerFrontRight | SpeakerBackLeft | SpeakerBackRight;
	private const uint EapoMaskSurround = SpeakerFrontLeft | SpeakerFrontRight | SpeakerFrontCenter | SpeakerBackCenter;
	private const uint EapoMask5Point1Back = SpeakerFrontLeft | SpeakerFrontRight | SpeakerFrontCenter | SpeakerLowFrequency | SpeakerBackLeft | SpeakerBackRight;
	private const uint EapoMask5Point1Side = SpeakerFrontLeft | SpeakerFrontRight | SpeakerFrontCenter | SpeakerLowFrequency | SpeakerSideLeft | SpeakerSideRight;
	private const uint EapoMask7Point1 = EapoMask5Point1Back | SpeakerSideLeft | SpeakerSideRight;

	private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
	private static readonly Guid IidIMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
	private static readonly Guid IidIAudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
	private static readonly PropertyKey DevPkeyDeviceDesc = new()
	{
		FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
		PropertyId = 2
	};
	private static readonly PropertyKey DevPkeyDeviceFriendlyName = new()
	{
		FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
		PropertyId = 14
	};
	private static readonly PropertyKey DevPkeyDeviceInterfaceFriendlyName = new()
	{
		FormatId = new Guid("026e516e-b814-414b-83cd-856d6fef4822"),
		PropertyId = 2
	};
	private static readonly PropertyKey DevPkeyAudioEngineDeviceFormat = new()
	{
		FormatId = new Guid("f19f064d-082c-4e27-bc73-6882a1bb8e4c"),
		PropertyId = 0
	};
	private static readonly PropertyKey DevPkeyAudioEndpointPhysicalSpeakers = new()
	{
		FormatId = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"),
		PropertyId = 3
	};
	private static readonly StrategyBasedComWrappers ComWrappers = new();

	private readonly ISettingsService _settingsService;
	private readonly Lock _syncLock = new();
	private string _pluginDllPath;
	private string? _eapoInstallPath;
	private string _managedConfigPath;
	private bool _isDirectoryAvailable;
	private List<EapoDevice> _availableDevices;
	private EapoDevice? _selectedDevice;
	private int _nightModeStrength = AppSettings.DefaultModeStrength;
	private int _voiceBoostStrength = AppSettings.DefaultModeStrength;
	private bool _isShuttingDown;
	private IMMDeviceEnumerator? _notificationEnumerator;
	private EndpointFormatNotificationClient? _notificationClient;
	private bool _isNotificationRegistered;
	private volatile SoundModeState _currentState;

	public SoundModeState CurrentState
	{
		get => _currentState;
		private set => _currentState = value;
	}

	public string? EapoInstallPath
	{
		get
		{
			lock (_syncLock)
			{
				return _eapoInstallPath;
			}
		}
	}

	public IReadOnlyList<EapoDevice> AvailableDevices
	{
		get
		{
			lock (_syncLock)
			{
				return _availableDevices;
			}
		}
	}

	public EapoDevice? SelectedDevice
	{
		get
		{
			lock (_syncLock)
			{
				return _selectedDevice;
			}
		}
	}

	public int NightModeStrength
	{
		get
		{
			lock (_syncLock)
			{
				return _nightModeStrength;
			}
		}
	}

	public int VoiceBoostStrength
	{
		get
		{
			lock (_syncLock)
			{
				return _voiceBoostStrength;
			}
		}
	}

	public event EventHandler<SoundModeState>? StateChanged;

	public event EventHandler? DevicesChanged;

	public EapoConfigService(ISettingsService settingsService)
	{
		_settingsService = settingsService;
		_pluginDllPath = GetFallbackPluginDllPath();

		(_availableDevices, _selectedDevice) = LoadRegisteredEapoDevices();

		(string? resolvedInstallDir, string? resolvedConfigDir) = TryResolveInstalledEapoLocations(
			_settingsService.CurrentSettings.EapoInstallPath);

		if (resolvedConfigDir is not null)
		{
			_eapoInstallPath = resolvedInstallDir;
			_isDirectoryAvailable = true;
			_managedConfigPath = Path.Combine(resolvedConfigDir, ManagedConfigFileName);
			_pluginDllPath = GetPreferredPluginDllPath(resolvedConfigDir);
			(string initStatus, bool hasError, bool isEapoMissing) = InitializeManagedConfig(resolvedConfigDir);
			_currentState = new SoundModeState(SoundMode.Off, _managedConfigPath, initStatus, hasError, _selectedDevice, isEapoMissing);
		}
		else
		{
			_isDirectoryAvailable = false;
			_managedConfigPath = Path.Combine(DefaultEapoConfigDir, ManagedConfigFileName);
			_currentState = new SoundModeState(
				SoundMode.Off,
				_managedConfigPath,
				EapoMissingStatusMessage,
				HasError: true,
				SelectedDevice: _selectedDevice,
				IsEapoMissing: true);
		}

		StartEndpointFormatMonitoring();
	}

	public void VerifyInstallation()
	{
		bool wasAvailable;
		string? currentInstallPath;
		string? currentConfigDir;
		string currentManagedPath;
		SoundMode currentMode;

		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				return;
			}

			wasAvailable = _isDirectoryAvailable;
			currentInstallPath = _eapoInstallPath;
			currentManagedPath = _managedConfigPath;
			currentConfigDir = Path.GetDirectoryName(_managedConfigPath);
			currentMode = CurrentState.ActiveMode;
		}

		if (wasAvailable && IsInstallationIntact(currentInstallPath, currentConfigDir))
		{
			bool needsRepair = !File.Exists(Path.Combine(currentConfigDir!, RootConfigFileName)) ||
							   (currentMode != SoundMode.Off && !File.Exists(currentManagedPath));
			if (!needsRepair)
			{
				return;
			}

			SoundModeState? repairedState = null;
			lock (_syncLock)
			{
				if (!_isShuttingDown && _isDirectoryAvailable)
				{
					repairedState = ApplySoundModeLocked(CurrentState.ActiveMode);
				}
			}

			if (repairedState is not null)
			{
				StateChanged?.Invoke(this, repairedState);
			}

			return;
		}

		(string? resolvedInstallDir, string? resolvedConfigDir) = TryResolveQuickInstalledEapoLocations(
			_settingsService.CurrentSettings.EapoInstallPath);

		if (resolvedConfigDir is null)
		{
			SoundModeState? missingState = null;
			lock (_syncLock)
			{
				if (_isShuttingDown)
				{
					return;
				}

				_isDirectoryAvailable = false;
				_eapoInstallPath = null;
				if (!CurrentState.IsEapoMissing || CurrentState.ActiveMode != SoundMode.Off || !CurrentState.HasError)
				{
					missingState = new SoundModeState(
						SoundMode.Off,
						_managedConfigPath,
						EapoMissingStatusMessage,
						HasError: true,
						SelectedDevice: _selectedDevice,
						IsEapoMissing: true);
					CurrentState = missingState;
				}
			}

			if (missingState is not null)
			{
				StateChanged?.Invoke(this, missingState);
			}

			return;
		}

		(List<EapoDevice> devices, EapoDevice? defaultSelected) = LoadRegisteredEapoDevices();
		SoundModeState? recoveredState = null;

		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				return;
			}

			_eapoInstallPath = resolvedInstallDir;
			_isDirectoryAvailable = true;
			_managedConfigPath = Path.Combine(resolvedConfigDir, ManagedConfigFileName);
			_pluginDllPath = GetPreferredPluginDllPath(resolvedConfigDir);
			_availableDevices = devices;

			EapoDevice? matchedSelected = null;
			if (_selectedDevice is not null)
			{
				matchedSelected = devices.FirstOrDefault(d =>
					string.Equals(d.DeviceGuid, _selectedDevice.DeviceGuid, StringComparison.OrdinalIgnoreCase));
			}

			string? savedDeviceGuid = _settingsService.CurrentSettings.SelectedDeviceGuid;
			if (matchedSelected is null && !string.IsNullOrWhiteSpace(savedDeviceGuid))
			{
				string normalizedSavedGuid = NormalizeGuid(savedDeviceGuid);
				matchedSelected = devices.FirstOrDefault(d =>
					string.Equals(d.DeviceGuid, normalizedSavedGuid, StringComparison.OrdinalIgnoreCase));
			}

			_selectedDevice = matchedSelected ?? defaultSelected;

			(string initStatus, bool initError, bool isEapoMissing) = InitializeManagedConfig(resolvedConfigDir);
			if (initError)
			{
				recoveredState = new SoundModeState(
					SoundMode.Off,
					_managedConfigPath,
					initStatus,
					HasError: true,
					SelectedDevice: _selectedDevice,
					IsEapoMissing: isEapoMissing);
				CurrentState = recoveredState;
			}
			else
			{
				SoundMode targetMode = _settingsService.CurrentSettings.SavedSoundMode;
				recoveredState = ApplySoundModeLocked(targetMode);
			}
		}

		DevicesChanged?.Invoke(this, EventArgs.Empty);
		if (recoveredState is not null)
		{
			StateChanged?.Invoke(this, recoveredState);
		}
	}

	public void RefreshDevices()
	{
		(List<EapoDevice> devices, EapoDevice? defaultSelected) = LoadRegisteredEapoDevices();
		SoundModeState? updatedState = null;

		lock (_syncLock)
		{
			if (_isDirectoryAvailable && !IsInstallationIntact(_eapoInstallPath, Path.GetDirectoryName(_managedConfigPath)))
			{
				_isDirectoryAvailable = false;
				_eapoInstallPath = null;
			}

			bool newlyDiscovered = false;
			if (!_isDirectoryAvailable)
			{
				(string? resolvedInstallDir, string? resolvedConfigDir) = TryResolveInstalledEapoLocations(
					_settingsService.CurrentSettings.EapoInstallPath);
				if (resolvedConfigDir is not null)
				{
					_eapoInstallPath = resolvedInstallDir;
					_isDirectoryAvailable = true;
					_managedConfigPath = Path.Combine(resolvedConfigDir, ManagedConfigFileName);
					_pluginDllPath = GetPreferredPluginDllPath(resolvedConfigDir);
					newlyDiscovered = true;
				}
			}

			_availableDevices = devices;

			EapoDevice? previousSelected = _selectedDevice;
			EapoDevice? nextSelected = null;
			if (previousSelected is not null)
			{
				nextSelected = devices.FirstOrDefault(d =>
					string.Equals(d.DeviceGuid, previousSelected.DeviceGuid, StringComparison.OrdinalIgnoreCase));
			}

			nextSelected ??= defaultSelected;
			_selectedDevice = nextSelected;

			if (!_isShuttingDown && !_isDirectoryAvailable)
			{
				if (!CurrentState.IsEapoMissing || CurrentState.ActiveMode != SoundMode.Off || !Equals(previousSelected, _selectedDevice))
				{
					updatedState = new SoundModeState(
						SoundMode.Off,
						_managedConfigPath,
						EapoMissingStatusMessage,
						HasError: true,
						SelectedDevice: _selectedDevice,
						IsEapoMissing: true);
					CurrentState = updatedState;
				}
			}
			else if (!_isShuttingDown && newlyDiscovered)
			{
				string resolvedConfigDir = Path.GetDirectoryName(_managedConfigPath)!;
				(string initStatus, bool initError, bool isEapoMissing) = InitializeManagedConfig(resolvedConfigDir);
				if (initError)
				{
					updatedState = new SoundModeState(
						SoundMode.Off,
						_managedConfigPath,
						initStatus,
						HasError: true,
						SelectedDevice: _selectedDevice,
						IsEapoMissing: isEapoMissing);
					CurrentState = updatedState;
				}
				else
				{
					SoundMode targetMode = _settingsService.CurrentSettings.SavedSoundMode;
					updatedState = ApplySoundModeLocked(targetMode);
				}
			}
			else if (!_isShuttingDown && (!Equals(previousSelected, _selectedDevice) || CurrentState.HasError))
			{
				if (CurrentState.ActiveMode == SoundMode.Off && !CurrentState.HasError)
				{
					updatedState = CurrentState with { SelectedDevice = _selectedDevice };
					CurrentState = updatedState;
				}
				else
				{
					updatedState = ApplySoundModeLocked(CurrentState.ActiveMode);
				}
			}
		}

		DevicesChanged?.Invoke(this, EventArgs.Empty);

		if (updatedState is not null)
		{
			StateChanged?.Invoke(this, updatedState);
		}
	}

	public bool OpenDeviceConfigurator()
	{
		string? knownInstallDir;
		lock (_syncLock)
		{
			knownInstallDir = _eapoInstallPath;
		}

		string? exePath = TryResolveEapoConfiguratorExePath(knownInstallDir);
		if (exePath is null)
		{
			VerifyInstallation();
			return false;
		}

		try
		{
			Process.Start(new ProcessStartInfo(exePath)
			{
				UseShellExecute = true,
				WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty
			});
			return true;
		}
		catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
		{
			return false;
		}
	}

	public bool TrySetInstallDirectory(string folderPath, out string? errorMessage)
	{
		errorMessage = null;
		if (string.IsNullOrWhiteSpace(folderPath))
		{
			errorMessage = "Please select a valid folder.";
			return false;
		}

		if (!TryNormalizeAndValidateInstallFolder(folderPath, out string installDir, out string configDir))
		{
			errorMessage = "Equalizer APO was not found in the selected folder.";
			return false;
		}

		(List<EapoDevice> devices, EapoDevice? defaultSelected) = LoadRegisteredEapoDevices();
		SoundModeState updatedState;

		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				return false;
			}

			try
			{
				Directory.CreateDirectory(configDir);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				errorMessage = $"Unable to access config folder: {ex.Message}";
				return false;
			}

			_eapoInstallPath = installDir;
			_isDirectoryAvailable = true;
			_managedConfigPath = Path.Combine(configDir, ManagedConfigFileName);
			_pluginDllPath = GetPreferredPluginDllPath(configDir);

			_availableDevices = devices;
			string? savedDeviceGuid = _settingsService.CurrentSettings.SelectedDeviceGuid;
			EapoDevice? matchedSelected = null;

			if (_selectedDevice is not null)
			{
				matchedSelected = devices.FirstOrDefault(d =>
					string.Equals(d.DeviceGuid, _selectedDevice.DeviceGuid, StringComparison.OrdinalIgnoreCase));
			}

			if (matchedSelected is null && !string.IsNullOrWhiteSpace(savedDeviceGuid))
			{
				string normalizedSavedGuid = NormalizeGuid(savedDeviceGuid);
				matchedSelected = devices.FirstOrDefault(d =>
					string.Equals(d.DeviceGuid, normalizedSavedGuid, StringComparison.OrdinalIgnoreCase));
			}

			_selectedDevice = matchedSelected ?? defaultSelected;

			(string initStatus, bool initError, bool isEapoMissing) = InitializeManagedConfig(configDir);
			if (initError)
			{
				updatedState = new SoundModeState(
					SoundMode.Off,
					_managedConfigPath,
					initStatus,
					HasError: true,
					SelectedDevice: _selectedDevice,
					IsEapoMissing: isEapoMissing);
				CurrentState = updatedState;
			}
			else
			{
				SoundMode targetMode = _settingsService.CurrentSettings.SavedSoundMode;
				updatedState = ApplySoundModeLocked(targetMode);
			}
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (!string.Equals(settings.EapoInstallPath, installDir, StringComparison.OrdinalIgnoreCase))
		{
			settings.EapoInstallPath = installDir;
			_settingsService.Save(settings);
		}

		DevicesChanged?.Invoke(this, EventArgs.Empty);
		StateChanged?.Invoke(this, updatedState);
		return true;
	}

	public void SetSelectedDevice(EapoDevice? device)
	{
		if (device is null)
		{
			return;
		}

		SelectDeviceByGuid(device.DeviceGuid);
	}

	public void SelectDeviceByGuid(string? deviceGuid)
	{
		if (string.IsNullOrWhiteSpace(deviceGuid))
		{
			return;
		}

		string normalizedGuid = NormalizeGuid(deviceGuid);
		bool shouldProbeLayout;

		lock (_syncLock)
		{
			EapoDevice? matched = _availableDevices.FirstOrDefault(d =>
				string.Equals(d.DeviceGuid, normalizedGuid, StringComparison.OrdinalIgnoreCase));

			if (matched is null || Equals(_selectedDevice, matched))
			{
				return;
			}

			shouldProbeLayout = matched.ChannelCount <= 0;
		}

		(int ChannelCount, uint ChannelMask) probedLayout = (0, 0);
		if (shouldProbeLayout)
		{
			IMMDeviceEnumerator? enumerator = CreateDeviceEnumerator();
			try
			{
				probedLayout = ReadEndpointChannelLayout(enumerator, normalizedGuid);
			}
			finally
			{
				ReleaseCom(ref enumerator);
			}
		}

		SoundModeState updatedState;
		bool deviceListUpdated = false;

		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				return;
			}

			EapoDevice? matched = _availableDevices.FirstOrDefault(d =>
				string.Equals(d.DeviceGuid, normalizedGuid, StringComparison.OrdinalIgnoreCase));

			if (matched is null || Equals(_selectedDevice, matched))
			{
				return;
			}

			if (probedLayout.ChannelCount > 0 &&
				(matched.ChannelCount != probedLayout.ChannelCount || matched.ChannelMask != probedLayout.ChannelMask))
			{
				matched = matched with
				{
					ChannelCount = probedLayout.ChannelCount,
					ChannelMask = probedLayout.ChannelMask
				};

				List<EapoDevice> updatedList = new(_availableDevices.Count);
				foreach (EapoDevice existing in _availableDevices)
				{
					updatedList.Add(string.Equals(existing.DeviceGuid, normalizedGuid, StringComparison.OrdinalIgnoreCase)
						? matched
						: existing);
				}

				_availableDevices = updatedList;
				deviceListUpdated = true;
			}

			_selectedDevice = matched;

			if (CurrentState.ActiveMode == SoundMode.Off)
			{
				updatedState = CurrentState with { SelectedDevice = _selectedDevice };
				CurrentState = updatedState;
			}
			else
			{
				updatedState = ApplySoundModeLocked(CurrentState.ActiveMode);
			}
		}

		if (deviceListUpdated)
		{
			DevicesChanged?.Invoke(this, EventArgs.Empty);
		}

		StateChanged?.Invoke(this, updatedState);
	}

	public void SetSoundMode(SoundMode mode)
	{
		SetSoundMode(mode, nightModeStrength: null, voiceBoostStrength: null);
	}

	public void SetSoundMode(SoundMode mode, int? nightModeStrength, int? voiceBoostStrength)
	{
		SoundModeState updatedState;

		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				return;
			}

			int previousNight = _nightModeStrength;
			int previousVoice = _voiceBoostStrength;

			if (nightModeStrength.HasValue)
			{
				_nightModeStrength = Math.Clamp(nightModeStrength.Value, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
			}

			if (voiceBoostStrength.HasValue)
			{
				_voiceBoostStrength = Math.Clamp(voiceBoostStrength.Value, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
			}

			updatedState = ApplySoundModeLocked(mode);

			if (updatedState.ActiveMode != mode ||
				(updatedState.HasError && !updatedState.StatusMessage.StartsWith("ClipSoftly DLL not found", StringComparison.Ordinal)))
			{
				_nightModeStrength = previousNight;
				_voiceBoostStrength = previousVoice;
			}
		}

		StateChanged?.Invoke(this, updatedState);
	}

	public void SetModeStrengths(int nightModeStrength, int voiceBoostStrength)
	{
		int clampedNight = Math.Clamp(nightModeStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
		int clampedVoice = Math.Clamp(voiceBoostStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
		SoundModeState? updatedState;

		lock (_syncLock)
		{
			bool changed = _nightModeStrength != clampedNight || _voiceBoostStrength != clampedVoice;
			_nightModeStrength = clampedNight;
			_voiceBoostStrength = clampedVoice;

			if (!changed || _isShuttingDown || CurrentState.ActiveMode == SoundMode.Off)
			{
				return;
			}

			updatedState = ApplySoundModeLocked(CurrentState.ActiveMode);
		}

		if (updatedState is not null)
		{
			StateChanged?.Invoke(this, updatedState);
		}
	}

	private SoundModeState ApplySoundModeLocked(SoundMode mode)
	{
		string? configDir = Path.GetDirectoryName(_managedConfigPath);
		if (!_isDirectoryAvailable || !IsInstallationIntact(_eapoInstallPath, configDir))
		{
			_isDirectoryAvailable = false;
			_eapoInstallPath = null;
			SoundModeState unavailableState = new(
				SoundMode.Off,
				_managedConfigPath,
				EapoMissingStatusMessage,
				HasError: true,
				SelectedDevice: _selectedDevice,
				IsEapoMissing: true);
			CurrentState = unavailableState;
			return unavailableState;
		}

		if (mode != SoundMode.Off && _selectedDevice is null && _availableDevices.Count == 0)
		{
			SoundModeState noDeviceState = new(SoundMode.Off, _managedConfigPath, "No playback devices registered in Equalizer APO", HasError: true, SelectedDevice: null);
			CurrentState = noDeviceState;
			return noDeviceState;
		}

		try
		{
			EnsureRootInclude(Path.Combine(configDir!, RootConfigFileName));

			if (mode.HasFlag(SoundMode.VoiceBoost) && !File.Exists(_pluginDllPath))
			{
				_ = EnsurePluginDeployed(configDir!);
			}

			File.WriteAllText(
				_managedConfigPath,
				BuildConfigContent(mode, _selectedDevice, _nightModeStrength, _voiceBoostStrength, _pluginDllPath));

			bool missingLimiter = mode.HasFlag(SoundMode.VoiceBoost) && !File.Exists(_pluginDllPath);
			string status = missingLimiter
				? $"ClipSoftly DLL not found ({_pluginDllPath}); EQ only"
				: mode switch
				{
					SoundMode.NightMode | SoundMode.VoiceBoost => "Night Mode + Voice Boost Active",
					SoundMode.NightMode => "Night Mode Active",
					SoundMode.VoiceBoost => "Voice Boost Active",
					_ => "Ready (Off)"
				};

			SoundModeState updatedState = new(mode, _managedConfigPath, status, HasError: missingLimiter, SelectedDevice: _selectedDevice);
			CurrentState = updatedState;
			return updatedState;
		}
		catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
		{
			_isDirectoryAvailable = false;
			_eapoInstallPath = null;
			SoundModeState missingState = new(
				SoundMode.Off,
				_managedConfigPath,
				EapoMissingStatusMessage,
				HasError: true,
				SelectedDevice: _selectedDevice,
				IsEapoMissing: true);
			CurrentState = missingState;
			return missingState;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			SoundModeState errorState = new(CurrentState.ActiveMode, _managedConfigPath, $"Write failed: {ex.Message}", HasError: true, SelectedDevice: _selectedDevice);
			CurrentState = errorState;
			return errorState;
		}
	}

	public void DisableForShutdown()
	{
		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				return;
			}

			_isShuttingDown = true;

			if (_isDirectoryAvailable)
			{
				try
				{
					File.WriteAllText(_managedConfigPath, BuildConfigContent(SoundMode.Off, _selectedDevice, _nightModeStrength, _voiceBoostStrength, _pluginDllPath));
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					// Suppress I/O failures during shutdown teardown.
				}
			}

			CurrentState = new SoundModeState(SoundMode.Off, _managedConfigPath, "Ready (Off)", SelectedDevice: _selectedDevice);
		}

		StopEndpointFormatMonitoring();
	}

	private void StartEndpointFormatMonitoring()
	{
		IMMDeviceEnumerator? enumerator = CreateDeviceEnumerator();
		if (enumerator is null)
		{
			return;
		}

		EndpointFormatNotificationClient client = new(
			DevPkeyAudioEngineDeviceFormat,
			DevPkeyAudioEndpointPhysicalSpeakers,
			DeviceStateActive,
			OnEndpointLayoutMayHaveChanged);

		if (enumerator.RegisterEndpointNotificationCallback(client) != 0)
		{
			ReleaseCom(ref enumerator);
			return;
		}

		bool unregisterImmediately = false;
		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				unregisterImmediately = true;
			}
			else
			{
				_notificationEnumerator = enumerator;
				_notificationClient = client;
				_isNotificationRegistered = true;
			}
		}

		if (unregisterImmediately)
		{
			try
			{
				enumerator.UnregisterEndpointNotificationCallback(client);
			}
			catch (Exception)
			{
			}

			ReleaseCom(ref enumerator);
		}
	}

	private void StopEndpointFormatMonitoring()
	{
		IMMDeviceEnumerator? enumerator;
		EndpointFormatNotificationClient? client;
		bool registered;

		lock (_syncLock)
		{
			enumerator = _notificationEnumerator;
			client = _notificationClient;
			registered = _isNotificationRegistered;
			_notificationEnumerator = null;
			_notificationClient = null;
			_isNotificationRegistered = false;
		}

		if (enumerator is not null)
		{
			if (client is not null && registered)
			{
				try
				{
					enumerator.UnregisterEndpointNotificationCallback(client);
				}
				catch (Exception)
				{
				}
			}

			ReleaseCom(ref enumerator);
		}
	}

	private void OnEndpointLayoutMayHaveChanged(string? endpointId)
	{
		if (string.IsNullOrWhiteSpace(endpointId))
		{
			return;
		}

		string normalizedGuid = NormalizeGuid(endpointId);
		lock (_syncLock)
		{
			if (_isShuttingDown ||
				!_availableDevices.Any(d =>
					string.Equals(d.DeviceGuid, normalizedGuid, StringComparison.OrdinalIgnoreCase)))
			{
				return;
			}
		}

		ThreadPool.QueueUserWorkItem(
			static state => state.Service.RefreshDeviceLayout(state.Guid),
			(Service: this, Guid: normalizedGuid),
			preferLocal: false);
	}

	private void RefreshDeviceLayout(string targetGuid)
	{
		IMMDeviceEnumerator? enumerator = CreateDeviceEnumerator();
		(int channelCount, uint channelMask) layout;
		try
		{
			layout = ReadEndpointChannelLayout(enumerator, targetGuid);
		}
		finally
		{
			ReleaseCom(ref enumerator);
		}

		if (layout.channelCount <= 0 && layout.channelMask == 0)
		{
			return;
		}

		SoundModeState? updatedState = null;

		lock (_syncLock)
		{
			if (_isShuttingDown)
			{
				return;
			}

			EapoDevice? existingDevice = _availableDevices.FirstOrDefault(d =>
				string.Equals(d.DeviceGuid, targetGuid, StringComparison.OrdinalIgnoreCase));

			if (existingDevice is null ||
				(existingDevice.ChannelCount == layout.channelCount &&
				 existingDevice.ChannelMask == layout.channelMask))
			{
				return;
			}

			EapoDevice updatedDevice = existingDevice with
			{
				ChannelCount = layout.channelCount,
				ChannelMask = layout.channelMask
			};

			List<EapoDevice> updatedList = new(_availableDevices.Count);
			foreach (EapoDevice existing in _availableDevices)
			{
				updatedList.Add(string.Equals(existing.DeviceGuid, targetGuid, StringComparison.OrdinalIgnoreCase)
					? updatedDevice
					: existing);
			}

			_availableDevices = updatedList;

			if (_selectedDevice is not null &&
				string.Equals(_selectedDevice.DeviceGuid, targetGuid, StringComparison.OrdinalIgnoreCase))
			{
				_selectedDevice = updatedDevice;

				if (CurrentState.ActiveMode == SoundMode.Off && !CurrentState.HasError)
				{
					updatedState = CurrentState with { SelectedDevice = _selectedDevice };
					CurrentState = updatedState;
				}
				else
				{
					updatedState = ApplySoundModeLocked(CurrentState.ActiveMode);
				}
			}
		}

		DevicesChanged?.Invoke(this, EventArgs.Empty);

		if (updatedState is not null)
		{
			StateChanged?.Invoke(this, _currentState);
		}
	}

	public void Dispose()
	{
		DisableForShutdown();
	}

	private static (string? InstallDir, string? ConfigDir) TryResolveInstalledEapoLocations(string? persistedInstallPath)
	{
		foreach (string candidate in EnumerateCandidateEapoDirectories(persistedInstallPath))
		{
			if (TryNormalizeAndValidateInstallFolder(candidate, out string installDir, out string configDir))
			{
				return (installDir, configDir);
			}
		}

		return (null, null);
	}

	private static (string? InstallDir, string? ConfigDir) TryResolveQuickInstalledEapoLocations(string? persistedInstallPath)
	{
		foreach (string candidate in EnumerateQuickCandidateEapoDirectories(persistedInstallPath))
		{
			if (TryNormalizeAndValidateInstallFolder(candidate, out string installDir, out string configDir))
			{
				return (installDir, configDir);
			}
		}

		return (null, null);
	}

	private static IEnumerable<string> EnumerateQuickCandidateEapoDirectories(string? persistedInstallPath)
	{
		HashSet<string> yielded = new(StringComparer.OrdinalIgnoreCase);

		static string NormalizeCandidate(string path) => path.Trim().Trim('"').TrimEnd('\\', '/');

		string defaultDir = NormalizeCandidate(DefaultEapoInstallDir);
		if (yielded.Add(defaultDir))
		{
			yield return defaultDir;
		}

		string programFilesDir = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		if (!string.IsNullOrWhiteSpace(programFilesDir))
		{
			string pfEapo = NormalizeCandidate(Path.Combine(programFilesDir, "EqualizerAPO"));
			if (yielded.Add(pfEapo))
			{
				yield return pfEapo;
			}
		}

		if (!string.IsNullOrWhiteSpace(persistedInstallPath))
		{
			string customDir = NormalizeCandidate(persistedInstallPath);
			if (yielded.Add(customDir))
			{
				yield return customDir;
			}
		}

		foreach (string regDir in EnumerateRegistryEapoDirectories())
		{
			string normalized = NormalizeCandidate(regDir);
			if (!string.IsNullOrWhiteSpace(normalized) && yielded.Add(normalized))
			{
				yield return normalized;
			}
		}
	}

	private static IEnumerable<string> EnumerateCandidateEapoDirectories(string? persistedInstallPath)
	{
		HashSet<string> yielded = new(StringComparer.OrdinalIgnoreCase);

		static string NormalizeCandidate(string path) => path.Trim().Trim('"').TrimEnd('\\', '/');

		// 1-3. Check default, persisted, and Equalizer APO registry locations first.
		foreach (string quickDir in EnumerateQuickCandidateEapoDirectories(persistedInstallPath))
		{
			if (yielded.Add(quickDir))
			{
				yield return quickDir;
			}
		}

		// 4. Check Windows Uninstall registry entries for custom installer paths.
		foreach (string uninstallDir in EnumerateUninstallRegistryEapoDirectories())
		{
			string normalized = NormalizeCandidate(uninstallDir);
			if (!string.IsNullOrWhiteSpace(normalized) && yielded.Add(normalized))
			{
				yield return normalized;
			}
		}

		// 5. Check common system, user-profile, package manager, and drive locations.
		foreach (string commonDir in EnumerateCommonEapoDirectories())
		{
			string normalized = NormalizeCandidate(commonDir);
			if (!string.IsNullOrWhiteSpace(normalized) && yielded.Add(normalized))
			{
				yield return normalized;
			}
		}
	}

	private static IEnumerable<string> EnumerateRegistryEapoDirectories()
	{
		foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
		{
			string? installPath = null;
			string? configPath = null;

			try
			{
				using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
				using RegistryKey? eapoKey = baseKey.OpenSubKey(EapoRegistrySubKey);
				if (eapoKey is not null)
				{
					installPath = eapoKey.GetValue(EapoInstallPathValueName) as string;
					configPath = eapoKey.GetValue(EapoConfigPathValueName) as string;
				}
			}
			catch (Exception)
			{
				// Continue scanning remaining locations.
			}

			if (!string.IsNullOrWhiteSpace(installPath))
			{
				yield return installPath;
			}

			if (!string.IsNullOrWhiteSpace(configPath))
			{
				yield return configPath;
			}
		}
	}

	private static IEnumerable<string> EnumerateUninstallRegistryEapoDirectories()
	{
		(RegistryHive Hive, RegistryView View)[] roots =
		[
			(RegistryHive.LocalMachine, RegistryView.Registry64),
			(RegistryHive.LocalMachine, RegistryView.Registry32),
			(RegistryHive.CurrentUser, RegistryView.Default)
		];

		foreach ((RegistryHive hive, RegistryView view) in roots)
		{
			List<string> discovered = [];
			try
			{
				using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
				using RegistryKey? uninstallKey = baseKey.OpenSubKey(WindowsUninstallSubKey);
				if (uninstallKey is null)
				{
					continue;
				}

				foreach (string subKeyName in uninstallKey.GetSubKeyNames())
				{
					using RegistryKey? appKey = uninstallKey.OpenSubKey(subKeyName);
					if (appKey is null)
					{
						continue;
					}

					string? displayName = appKey.GetValue("DisplayName") as string;
					if (string.IsNullOrWhiteSpace(displayName) ||
						(!displayName.Contains("Equalizer APO", StringComparison.OrdinalIgnoreCase) &&
						 !displayName.Contains("EqualizerAPO", StringComparison.OrdinalIgnoreCase)))
					{
						continue;
					}

					if (appKey.GetValue("InstallLocation") is string installLoc &&
						!string.IsNullOrWhiteSpace(installLoc))
					{
						discovered.Add(installLoc);
					}

					if (appKey.GetValue("UninstallString") is string uninstallStr &&
						!string.IsNullOrWhiteSpace(uninstallStr))
					{
						string cleanedExe = uninstallStr.Trim().Trim('"');
						int exeIndex = cleanedExe.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
						if (exeIndex > 0)
						{
							cleanedExe = cleanedExe[..(exeIndex + 4)];
						}

						string? parentDir = Path.GetDirectoryName(cleanedExe);
						if (!string.IsNullOrWhiteSpace(parentDir))
						{
							discovered.Add(parentDir);
						}
					}
				}
			}
			catch (Exception)
			{
				// Ignore registry access failures.
			}

			foreach (string dir in discovered)
			{
				yield return dir;
			}
		}
	}

	private static IEnumerable<string> EnumerateCommonEapoDirectories()
	{
		string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
		if (!string.IsNullOrWhiteSpace(programFilesX86))
		{
			yield return Path.Combine(programFilesX86, "EqualizerAPO");
		}

		string commonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		if (!string.IsNullOrWhiteSpace(commonAppData))
		{
			yield return Path.Combine(commonAppData, "EqualizerAPO");
			yield return Path.Combine(commonAppData, "scoop", "apps", "equalizerapo", "current");
		}

		string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		if (!string.IsNullOrWhiteSpace(localAppData))
		{
			yield return Path.Combine(localAppData, "EqualizerAPO");
			yield return Path.Combine(localAppData, "Programs", "EqualizerAPO");
		}

		string roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		if (!string.IsNullOrWhiteSpace(roamingAppData))
		{
			yield return Path.Combine(roamingAppData, "EqualizerAPO");
		}

		string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (!string.IsNullOrWhiteSpace(userProfile))
		{
			yield return Path.Combine(userProfile, "EqualizerAPO");
			yield return Path.Combine(userProfile, "Programs", "EqualizerAPO");
			yield return Path.Combine(userProfile, "Apps", "EqualizerAPO");
			yield return Path.Combine(userProfile, "Desktop", "EqualizerAPO");
			yield return Path.Combine(userProfile, "Downloads", "EqualizerAPO");
			yield return Path.Combine(userProfile, "scoop", "apps", "equalizerapo", "current");
		}

		string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
		if (!string.IsNullOrWhiteSpace(documents))
		{
			yield return Path.Combine(documents, "EqualizerAPO");
		}

		DriveInfo[] drives;
		try
		{
			drives = DriveInfo.GetDrives();
		}
		catch (Exception)
		{
			yield break;
		}

		foreach (DriveInfo drive in drives)
		{
			bool isReadyFixed = false;
			string root = string.Empty;
			try
			{
				isReadyFixed = drive.DriveType == DriveType.Fixed && drive.IsReady;
				root = drive.RootDirectory.FullName;
			}
			catch (Exception)
			{
				// Skip inaccessible drives.
			}

			if (!isReadyFixed || string.IsNullOrWhiteSpace(root))
			{
				continue;
			}

			yield return Path.Combine(root, "Program Files", "EqualizerAPO");
			yield return Path.Combine(root, "Program Files (x86)", "EqualizerAPO");
			yield return Path.Combine(root, "EqualizerAPO");
			yield return Path.Combine(root, "Programs", "EqualizerAPO");
			yield return Path.Combine(root, "Apps", "EqualizerAPO");
			yield return Path.Combine(root, "Audio", "EqualizerAPO");
			yield return Path.Combine(root, "Tools", "EqualizerAPO");
		}
	}

	private static bool TryNormalizeAndValidateInstallFolder(
		string candidatePath,
		out string installDir,
		out string configDir)
	{
		installDir = string.Empty;
		configDir = string.Empty;

		string trimmed = candidatePath.Trim().Trim('"').TrimEnd('\\', '/');
		if (string.IsNullOrWhiteSpace(trimmed))
		{
			return false;
		}

		string fullPath;
		try
		{
			fullPath = Path.GetFullPath(trimmed).TrimEnd('\\', '/');
		}
		catch (Exception)
		{
			return false;
		}

		if (!Directory.Exists(fullPath))
		{
			return false;
		}

		// Handle if the user selected the inner "config" subfolder directly.
		if (string.Equals(Path.GetFileName(fullPath), EapoConfigSubDirName, StringComparison.OrdinalIgnoreCase))
		{
			string? parentDir = Path.GetDirectoryName(fullPath);
			if (IsInstallationIntact(parentDir, fullPath))
			{
				installDir = parentDir!;
				configDir = fullPath;
				return true;
			}
		}

		string childConfigDir = Path.Combine(fullPath, EapoConfigSubDirName);
		if (IsInstallationIntact(fullPath, childConfigDir))
		{
			installDir = fullPath;
			configDir = childConfigDir;
			return true;
		}

		return false;
	}

	private static bool IsInstallationIntact(string? installDir, string? configDir)
	{
		if (string.IsNullOrWhiteSpace(installDir) ||
			string.IsNullOrWhiteSpace(configDir) ||
			!Directory.Exists(installDir) ||
			!Directory.Exists(configDir))
		{
			return false;
		}

		bool hasConfigurator =
			File.Exists(Path.Combine(installDir, EapoDeviceSelectorExeName)) ||
			File.Exists(Path.Combine(installDir, EapoConfiguratorExeName));

		if (!hasConfigurator)
		{
			return false;
		}

		string coreDllPath = Path.Combine(installDir, EapoCoreDllName);
		if (!File.Exists(coreDllPath))
		{
			return false;
		}

		return ArePeImportsSatisfied(coreDllPath, installDir);
	}

	private static unsafe bool ArePeImportsSatisfied(string dllPath, string installDir)
	{
		try
		{
			using FileStream stream = new(dllPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using PEReader peReader = new(stream);

			PEHeader? peHeader = peReader.PEHeaders.PEHeader;
			if (peHeader is null || !peReader.PEHeaders.IsDll)
			{
				return false;
			}

			if (Environment.Is64BitOperatingSystem && peHeader.Magic != PEMagic.PE32Plus)
			{
				return false;
			}

			DirectoryEntry importDir = peHeader.ImportTableDirectory;
			if (importDir.RelativeVirtualAddress == 0 || importDir.Size < 20)
			{
				return true;
			}

			PEMemoryBlock importBlock = peReader.GetSectionData(importDir.RelativeVirtualAddress);
			if (importBlock.Length < 20 || importBlock.Pointer == null)
			{
				return false;
			}

			ReadOnlySpan<byte> tableBytes = new(importBlock.Pointer, importBlock.Length);
			int offset = 0;
			int descriptorCount = 0;

			while (offset + 20 <= tableBytes.Length && descriptorCount < 256)
			{
				uint originalFirstThunk = BinaryPrimitives.ReadUInt32LittleEndian(tableBytes.Slice(offset, 4));
				uint timeDateStamp = BinaryPrimitives.ReadUInt32LittleEndian(tableBytes.Slice(offset + 4, 4));
				uint forwarderChain = BinaryPrimitives.ReadUInt32LittleEndian(tableBytes.Slice(offset + 8, 4));
				int nameRva = BinaryPrimitives.ReadInt32LittleEndian(tableBytes.Slice(offset + 12, 4));
				uint firstThunk = BinaryPrimitives.ReadUInt32LittleEndian(tableBytes.Slice(offset + 16, 4));
				offset += 20;
				descriptorCount++;

				if (originalFirstThunk == 0 && timeDateStamp == 0 && forwarderChain == 0 && nameRva == 0 && firstThunk == 0)
				{
					break;
				}

				if (nameRva <= 0)
				{
					return false;
				}

				string? importedDll = ReadNullTerminatedAscii(peReader, nameRva);
				if (string.IsNullOrWhiteSpace(importedDll) || !IsImportedDllAvailable(importedDll, installDir))
				{
					return false;
				}
			}

			return true;
		}
		catch (Exception ex) when (ex is BadImageFormatException or FileNotFoundException or DirectoryNotFoundException)
		{
			return false;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return File.Exists(dllPath);
		}
	}

	private static unsafe string? ReadNullTerminatedAscii(PEReader peReader, int rva)
	{
		PEMemoryBlock block = peReader.GetSectionData(rva);
		if (block.Length <= 0 || block.Pointer == null)
		{
			return null;
		}

		int maxLen = Math.Min(block.Length, 260);
		ReadOnlySpan<byte> span = new(block.Pointer, maxLen);
		int nullIndex = span.IndexOf((byte)0);
		if (nullIndex <= 0)
		{
			return null;
		}

		return Encoding.ASCII.GetString(span[..nullIndex]);
	}

	private static bool IsImportedDllAvailable(string dllName, string installDir)
	{
		if (dllName.StartsWith("api-ms-", StringComparison.OrdinalIgnoreCase) ||
			dllName.StartsWith("ext-ms-", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		string fileName = Path.GetFileName(dllName);
		if (string.IsNullOrEmpty(fileName))
		{
			return false;
		}

		if (File.Exists(Path.Combine(installDir, fileName)))
		{
			return true;
		}

		string systemDir = Environment.SystemDirectory;
		if (!string.IsNullOrEmpty(systemDir) && File.Exists(Path.Combine(systemDir, fileName)))
		{
			return true;
		}

		return SearchPathW(null, fileName, null, 0, nint.Zero, nint.Zero) > 0;
	}

	private static string? TryResolveEapoConfiguratorExePath(string? knownInstallDir)
	{
		List<string> candidateDirs = [];

		if (!string.IsNullOrWhiteSpace(knownInstallDir))
		{
			candidateDirs.Add(knownInstallDir.Trim());
		}

		foreach (string candidate in EnumerateCandidateEapoDirectories(knownInstallDir))
		{
			if (TryNormalizeAndValidateInstallFolder(candidate, out string installDir, out _))
			{
				candidateDirs.Add(installDir);
			}
			else
			{
				candidateDirs.Add(candidate);
			}
		}

		foreach (string dir in candidateDirs.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (!Directory.Exists(dir))
			{
				continue;
			}

			string deviceSelectorPath = Path.Combine(dir, EapoDeviceSelectorExeName);
			if (File.Exists(deviceSelectorPath))
			{
				return deviceSelectorPath;
			}

			string configuratorPath = Path.Combine(dir, EapoConfiguratorExeName);
			if (File.Exists(configuratorPath))
			{
				return configuratorPath;
			}
		}

		return null;
	}

	private static (List<EapoDevice> Devices, EapoDevice? DefaultSelected) LoadRegisteredEapoDevices()
	{
		List<EapoDevice> devices = [];
		HashSet<string> seenGuids = new(StringComparer.OrdinalIgnoreCase);
		IMMDeviceEnumerator? enumerator = CreateDeviceEnumerator();
		string? defaultRenderGuid = TryGetDefaultRenderDeviceGuid(enumerator);

		try
		{
			LoadFromMmDevicesRender(devices, seenGuids, enumerator);
			LoadFromChildAposFallback(devices, seenGuids, enumerator);
		}
		catch (Exception)
		{
			// Return any devices resolved prior to registry access failure.
		}
		finally
		{
			ReleaseCom(ref enumerator);
		}

		DisambiguateDuplicateDisplayNames(devices);
		devices.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase));

		EapoDevice? defaultSelected = null;
		if (!string.IsNullOrWhiteSpace(defaultRenderGuid))
		{
			defaultSelected = devices.FirstOrDefault(d =>
				string.Equals(d.DeviceGuid, defaultRenderGuid, StringComparison.OrdinalIgnoreCase));
		}

		defaultSelected ??= devices.FirstOrDefault();
		return (devices, defaultSelected);
	}

	private static void LoadFromMmDevicesRender(
		List<EapoDevice> devices,
		HashSet<string> seenGuids,
		IMMDeviceEnumerator? enumerator)
	{
		using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		using RegistryKey? renderKey = baseKey.OpenSubKey(MmDevicesRenderSubKey);
		if (renderKey is null)
		{
			return;
		}

		foreach (string subKeyName in renderKey.GetSubKeyNames())
		{
			if (string.IsNullOrWhiteSpace(subKeyName))
			{
				continue;
			}

			using RegistryKey? endpointKey = renderKey.OpenSubKey(subKeyName);
			if (endpointKey is null)
			{
				continue;
			}

			if (endpointKey.GetValue(DeviceStateValueName) is int deviceState &&
				(deviceState & DeviceStateNotPresent) != 0)
			{
				continue;
			}

			using RegistryKey? fxKey = endpointKey.OpenSubKey(FxPropertiesSubKeyName);
			if (fxKey is null || !HasEqualizerApoClsid(fxKey))
			{
				continue;
			}

			string normalizedGuid = NormalizeGuid(subKeyName);
			if (!seenGuids.Add(normalizedGuid))
			{
				continue;
			}

			(string deviceName, string connectionName) = ReadEndpointDisplayParts(endpointKey, enumerator, normalizedGuid);
			(int channelCount, uint channelMask) = ReadEndpointChannelLayout(enumerator, normalizedGuid);
			devices.Add(new EapoDevice(normalizedGuid, deviceName, connectionName, ChannelCount: channelCount, ChannelMask: channelMask));
		}
	}

	private static bool HasEqualizerApoClsid(RegistryKey fxKey)
	{
		foreach (string valueName in fxKey.GetValueNames())
		{
			object? rawValue = fxKey.GetValue(valueName);
			if (rawValue is string singleValue &&
				singleValue.Contains(EapoClsidCore, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}

			if (rawValue is string[] multiValue &&
				multiValue.Any(entry => entry.Contains(EapoClsidCore, StringComparison.OrdinalIgnoreCase)))
			{
				return true;
			}
		}

		return false;
	}

	private static (string DeviceName, string ConnectionName) ReadEndpointDisplayParts(
		RegistryKey endpointKey,
		IMMDeviceEnumerator? enumerator,
		string normalizedGuid)
	{
		string endpointDesc = string.Empty;
		string adapterName = string.Empty;
		string friendlyName = string.Empty;

		using (RegistryKey? propsKey = endpointKey.OpenSubKey(PropertiesSubKeyName))
		{
			if (propsKey is not null)
			{
				endpointDesc = (propsKey.GetValue(PkeyDeviceDesc) as string)?.Trim() ?? string.Empty;
				adapterName = (propsKey.GetValue(PkeyMmDevicesAdapterName) as string)?.Trim() ?? string.Empty;
				if (string.IsNullOrEmpty(adapterName))
				{
					adapterName = (propsKey.GetValue(PkeyDeviceInterfaceFriendlyName) as string)?.Trim() ?? string.Empty;
				}

				friendlyName = (propsKey.GetValue(PkeyDeviceFriendlyName) as string)?.Trim() ?? string.Empty;
			}
		}

		if (string.IsNullOrEmpty(adapterName) || string.IsNullOrEmpty(endpointDesc))
		{
			(string comAdapter, string comDesc, string comFriendly) = ReadComEndpointProperties(enumerator, normalizedGuid);
			if (string.IsNullOrEmpty(adapterName))
			{
				adapterName = comAdapter;
			}

			if (string.IsNullOrEmpty(endpointDesc))
			{
				endpointDesc = comDesc;
			}

			if (string.IsNullOrEmpty(friendlyName))
			{
				friendlyName = comFriendly;
			}
		}

		if (string.IsNullOrEmpty(adapterName) &&
			friendlyName.EndsWith(')') &&
			friendlyName.LastIndexOf(" (", StringComparison.Ordinal) is int parenIdx and > 0)
		{
			if (string.IsNullOrEmpty(endpointDesc))
			{
				endpointDesc = friendlyName[..parenIdx].Trim();
			}

			adapterName = friendlyName[(parenIdx + 2)..^1].Trim();
		}

		if (string.IsNullOrEmpty(adapterName) && string.IsNullOrEmpty(endpointDesc))
		{
			return !string.IsNullOrEmpty(friendlyName)
				? (friendlyName, string.Empty)
				: (normalizedGuid, string.Empty);
		}

		return (adapterName, endpointDesc);
	}

	private static (string AdapterName, string EndpointDesc, string FriendlyName) ReadComEndpointProperties(
		IMMDeviceEnumerator? enumerator,
		string normalizedGuid)
	{
		if (enumerator is null)
		{
			return (string.Empty, string.Empty, string.Empty);
		}

		IMMDevice? device = null;
		IPropertyStore? propertyStore = null;

		try
		{
			if (enumerator.GetDevice(RenderEndpointPrefix + normalizedGuid, out nint devicePtr) != 0)
			{
				return (string.Empty, string.Empty, string.Empty);
			}

			device = WrapComPointer<IMMDevice>(devicePtr);
			if (device is null || device.OpenPropertyStore(StgmRead, out nint storePtr) != 0)
			{
				return (string.Empty, string.Empty, string.Empty);
			}

			propertyStore = WrapComPointer<IPropertyStore>(storePtr);
			if (propertyStore is null)
			{
				return (string.Empty, string.Empty, string.Empty);
			}

			string adapter = ReadPropertyStoreString(propertyStore, in DevPkeyDeviceInterfaceFriendlyName);
			string desc = ReadPropertyStoreString(propertyStore, in DevPkeyDeviceDesc);
			string friendly = ReadPropertyStoreString(propertyStore, in DevPkeyDeviceFriendlyName);
			return (adapter, desc, friendly);
		}
		catch (Exception)
		{
			return (string.Empty, string.Empty, string.Empty);
		}
		finally
		{
			ReleaseCom(ref propertyStore);
			ReleaseCom(ref device);
		}
	}

	private static string ReadPropertyStoreString(IPropertyStore propertyStore, in PropertyKey key)
	{
		PropVariant variant = default;
		try
		{
			if (propertyStore.GetValue(in key, out variant) != 0 || variant.Vt != VtLpwstr || variant.PointerValue == nint.Zero)
			{
				return string.Empty;
			}

			return Marshal.PtrToStringUni(variant.PointerValue)?.Trim() ?? string.Empty;
		}
		finally
		{
			_ = PropVariantClear(ref variant);
		}
	}

	private static void DisambiguateDuplicateDisplayNames(List<EapoDevice> devices)
	{
		Dictionary<string, int> counts = new(StringComparer.OrdinalIgnoreCase);
		foreach (EapoDevice device in devices)
		{
			string name = device.DisplayName;
			counts[name] = counts.GetValueOrDefault(name) + 1;
		}

		for (int i = 0; i < devices.Count; i++)
		{
			EapoDevice device = devices[i];
			if (counts.GetValueOrDefault(device.DisplayName) > 1 &&
				!string.IsNullOrWhiteSpace(device.DeviceName) &&
				!string.IsNullOrWhiteSpace(device.ConnectionName) &&
				!string.Equals(device.DeviceName.Trim(), device.ConnectionName.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				devices[i] = device with
				{
					DisplayNameOverride = $"{device.DeviceName.Trim()} ({device.ConnectionName.Trim()})"
				};
			}
		}
	}

	private static void LoadFromChildAposFallback(
		List<EapoDevice> devices,
		HashSet<string> seenGuids,
		IMMDeviceEnumerator? enumerator)
	{
		foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
		{
			using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey? childAposKey = baseKey.OpenSubKey(EapoChildAposSubKey);
			if (childAposKey is null)
			{
				continue;
			}

			foreach (string subKeyName in childAposKey.GetSubKeyNames())
			{
				using RegistryKey? deviceKey = childAposKey.OpenSubKey(subKeyName);
				if (deviceKey is null)
				{
					continue;
				}

				string rawGuid = deviceKey.GetValue(DeviceGuidValueName) as string ?? subKeyName;
				if (string.IsNullOrWhiteSpace(rawGuid))
				{
					continue;
				}

				string normalizedGuid = NormalizeGuid(rawGuid);
				if (!seenGuids.Add(normalizedGuid))
				{
					continue;
				}

				if (IsCaptureEndpoint(enumerator, normalizedGuid))
				{
					continue;
				}

				string deviceName = (deviceKey.GetValue(DeviceNameValueName) as string)?.Trim() ?? string.Empty;
				string connectionName = (deviceKey.GetValue(ConnectionNameValueName) as string)?.Trim() ?? string.Empty;

				if (string.IsNullOrEmpty(deviceName) && string.IsNullOrEmpty(connectionName))
				{
					deviceName = normalizedGuid;
				}

				(int channelCount, uint channelMask) = ReadEndpointChannelLayout(enumerator, normalizedGuid);
				devices.Add(new EapoDevice(normalizedGuid, deviceName, connectionName, ChannelCount: channelCount, ChannelMask: channelMask));
			}
		}
	}

	private static (int ChannelCount, uint ChannelMask) ReadEndpointChannelLayout(
		IMMDeviceEnumerator? enumerator,
		string normalizedGuid)
	{
		if (enumerator is null)
		{
			return (0, 0);
		}

		IMMDevice? device = null;
		try
		{
			if (enumerator.GetDevice(RenderEndpointPrefix + normalizedGuid, out nint devicePtr) != 0)
			{
				return (0, 0);
			}

			device = WrapComPointer<IMMDevice>(devicePtr);
			if (device is null)
			{
				return (0, 0);
			}

			if (TryReadMixFormatLayout(device, out int mixChannels, out uint mixMask))
			{
				if (mixMask == 0 && TryReadPhysicalSpeakersMask(device, out uint physicalMask) &&
					BitOperations.PopCount(physicalMask) == mixChannels)
				{
					mixMask = physicalMask;
				}

				return (mixChannels, mixMask);
			}

			if (TryReadPropertyStoreLayout(device, out int propChannels, out uint propMask))
			{
				return (propChannels, propMask);
			}

			return (0, 0);
		}
		catch (Exception)
		{
			return (0, 0);
		}
		finally
		{
			ReleaseCom(ref device);
		}
	}

	private static unsafe bool TryReadMixFormatLayout(IMMDevice device, out int channelCount, out uint channelMask)
	{
		channelCount = 0;
		channelMask = 0;

		IAudioClient? audioClient = null;
		nint mixFormatPtr = nint.Zero;

		try
		{
			if (device.Activate(in IidIAudioClient, ClsCtxAll, nint.Zero, out nint audioClientPtr) != 0)
			{
				return false;
			}

			audioClient = WrapComPointer<IAudioClient>(audioClientPtr);
			if (audioClient is null || audioClient.GetMixFormat(out mixFormatPtr) != 0 || mixFormatPtr == nint.Zero)
			{
				return false;
			}

			return TryExtractWaveFormatLayout(mixFormatPtr, uint.MaxValue, out channelCount, out channelMask);
		}
		catch (Exception)
		{
			return false;
		}
		finally
		{
			if (mixFormatPtr != nint.Zero)
			{
				Marshal.FreeCoTaskMem(mixFormatPtr);
			}

			ReleaseCom(ref audioClient);
		}
	}

	private static unsafe bool TryReadPropertyStoreLayout(IMMDevice device, out int channelCount, out uint channelMask)
	{
		channelCount = 0;
		channelMask = 0;

		IPropertyStore? propertyStore = null;
		try
		{
			if (device.OpenPropertyStore(StgmRead, out nint storePtr) != 0)
			{
				return false;
			}

			propertyStore = WrapComPointer<IPropertyStore>(storePtr);
			if (propertyStore is null)
			{
				return false;
			}

			PropVariant formatVariant = default;
			try
			{
				if (propertyStore.GetValue(in DevPkeyAudioEngineDeviceFormat, out formatVariant) == 0 &&
					formatVariant.Vt == VtBlob &&
					formatVariant.ExtraValue != nint.Zero)
				{
					uint blobSize = unchecked((uint)formatVariant.PointerValue);
					TryExtractWaveFormatLayout(formatVariant.ExtraValue, blobSize, out channelCount, out channelMask);
				}
			}
			finally
			{
				_ = PropVariantClear(ref formatVariant);
			}

			if (channelMask == 0 && TryReadPropertyStoreUInt32(propertyStore, in DevPkeyAudioEndpointPhysicalSpeakers, out uint physicalMask) && physicalMask != 0)
			{
				int maskChannelCount = BitOperations.PopCount(physicalMask);
				if (channelCount <= 0)
				{
					channelCount = maskChannelCount;
					channelMask = physicalMask;
				}
				else if (maskChannelCount == channelCount)
				{
					channelMask = physicalMask;
				}
			}

			return channelCount > 0;
		}
		catch (Exception)
		{
			return false;
		}
		finally
		{
			ReleaseCom(ref propertyStore);
		}
	}

	private static bool TryReadPhysicalSpeakersMask(IMMDevice device, out uint physicalMask)
	{
		physicalMask = 0;

		IPropertyStore? propertyStore = null;
		try
		{
			if (device.OpenPropertyStore(StgmRead, out nint storePtr) != 0)
			{
				return false;
			}

			propertyStore = WrapComPointer<IPropertyStore>(storePtr);
			return propertyStore is not null &&
				   TryReadPropertyStoreUInt32(propertyStore, in DevPkeyAudioEndpointPhysicalSpeakers, out physicalMask) &&
				   physicalMask != 0;
		}
		catch (Exception)
		{
			return false;
		}
		finally
		{
			ReleaseCom(ref propertyStore);
		}
	}

	private static bool TryReadPropertyStoreUInt32(IPropertyStore propertyStore, in PropertyKey key, out uint value)
	{
		value = 0;
		PropVariant variant = default;
		try
		{
			if (propertyStore.GetValue(in key, out variant) != 0 || variant.Vt != VtUi4)
			{
				return false;
			}

			value = unchecked((uint)variant.PointerValue);
			return true;
		}
		finally
		{
			_ = PropVariantClear(ref variant);
		}
	}

	private static unsafe bool TryExtractWaveFormatLayout(
		nint formatPtr,
		uint availableBytes,
		out int channelCount,
		out uint channelMask)
	{
		channelCount = 0;
		channelMask = 0;

		if (formatPtr == nint.Zero || availableBytes < (uint)sizeof(WaveFormatEx))
		{
			return false;
		}

		WaveFormatEx* baseFmt = (WaveFormatEx*)formatPtr;
		if (baseFmt->Channels == 0)
		{
			return false;
		}

		channelCount = baseFmt->Channels;
		if (baseFmt->FormatTag == WaveFormatTagExtensible &&
			baseFmt->ExtraSize >= 22 &&
			availableBytes >= (uint)sizeof(WaveFormatExtensible))
		{
			WaveFormatExtensible* extFmt = (WaveFormatExtensible*)formatPtr;
			channelMask = extFmt->ChannelMask;
		}

		return true;
	}

	private static IMMDeviceEnumerator? CreateDeviceEnumerator()
	{
		try
		{
			if (CoCreateInstance(in ClsidMMDeviceEnumerator, nint.Zero, ClsCtxAll, in IidIMMDeviceEnumerator, out nint enumeratorPtr) != 0)
			{
				return null;
			}

			return WrapComPointer<IMMDeviceEnumerator>(enumeratorPtr);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static string? TryGetDefaultRenderDeviceGuid(IMMDeviceEnumerator? enumerator)
	{
		if (enumerator is null)
		{
			return null;
		}

		IMMDevice? device = null;
		nint idPtr = nint.Zero;

		try
		{
			if (enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleMultimedia, out nint devicePtr) != 0)
			{
				return null;
			}

			device = WrapComPointer<IMMDevice>(devicePtr);
			if (device is null || device.GetId(out idPtr) != 0 || idPtr == nint.Zero)
			{
				return null;
			}

			string? endpointId = Marshal.PtrToStringUni(idPtr);
			if (string.IsNullOrWhiteSpace(endpointId))
			{
				return null;
			}

			int lastDot = endpointId.LastIndexOf('.');
			string guidPart = lastDot >= 0 && lastDot + 1 < endpointId.Length
				? endpointId[(lastDot + 1)..]
				: endpointId;

			return NormalizeGuid(guidPart);
		}
		catch (Exception)
		{
			return null;
		}
		finally
		{
			if (idPtr != nint.Zero)
			{
				Marshal.FreeCoTaskMem(idPtr);
			}

			ReleaseCom(ref device);
		}
	}

	private static bool IsCaptureEndpoint(IMMDeviceEnumerator? enumerator, string normalizedGuid)
	{
		if (enumerator is null)
		{
			return false;
		}

		IMMDevice? captureDevice = null;
		try
		{
			if (enumerator.GetDevice(CaptureEndpointPrefix + normalizedGuid, out nint devicePtr) != 0)
			{
				return false;
			}

			captureDevice = WrapComPointer<IMMDevice>(devicePtr);
			return captureDevice is not null;
		}
		catch (Exception)
		{
			return false;
		}
		finally
		{
			ReleaseCom(ref captureDevice);
		}
	}

	private static string NormalizeGuid(string rawGuid)
	{
		string trimmed = rawGuid.Trim();
		int lastDot = trimmed.LastIndexOf('.');
		if (lastDot >= 0 && lastDot + 1 < trimmed.Length)
		{
			trimmed = trimmed[(lastDot + 1)..].Trim();
		}

		if (!trimmed.StartsWith('{'))
		{
			trimmed = "{" + trimmed;
		}

		if (!trimmed.EndsWith('}'))
		{
			trimmed += "}";
		}

		return trimmed;
	}

	private static T? WrapComPointer<T>(nint ptr) where T : class
	{
		if (ptr == nint.Zero)
		{
			return null;
		}

		try
		{
			return ComWrappers.GetOrCreateObjectForComInstance(ptr, CreateObjectFlags.UniqueInstance) as T;
		}
		finally
		{
			Marshal.Release(ptr);
		}
	}

	private static void ReleaseCom<T>(ref T? comObject) where T : class
	{
		if (comObject is ComObject managedComObject)
		{
			managedComObject.FinalRelease();
		}

		comObject = null;
	}

	[LibraryImport("ole32.dll")]
	private static partial int CoCreateInstance(
		in Guid rclsid,
		nint pUnkOuter,
		uint dwClsContext,
		in Guid riid,
		out nint ppv);

	[LibraryImport("ole32.dll")]
	private static partial int PropVariantClear(ref PropVariant pvar);

	[LibraryImport("kernel32.dll", EntryPoint = "SearchPathW", StringMarshalling = StringMarshalling.Utf16, SetLastError = false)]
	private static partial uint SearchPathW(
		string? lpPath,
		string lpFileName,
		string? lpExtension,
		uint nBufferLength,
		nint lpBuffer,
		nint lpFilePart);

	[StructLayout(LayoutKind.Sequential)]
	internal struct PropVariant
	{
		public ushort Vt;
		public ushort Reserved1;
		public ushort Reserved2;
		public ushort Reserved3;
		public nint PointerValue;
		public nint ExtraValue;
	}

	private static string GetPreferredPluginDllPath(string configDir)
	{
		return Path.Combine(configDir, ManagedPluginSubDirName, PluginDllFileName);
	}

	private static string GetFallbackPluginDllPath()
	{
		return Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
			FallbackPluginSubDirectory,
			PluginDllFileName);
	}

	private (string Status, bool HasError, bool IsEapoMissing) InitializeManagedConfig(string configDir)
	{
		try
		{
			if (!Directory.Exists(configDir))
			{
				_isDirectoryAvailable = false;
				return (EapoMissingStatusMessage, true, true);
			}

			(bool deployed, string? deployError) = EnsurePluginDeployed(configDir);

			if (!File.Exists(_managedConfigPath))
			{
				File.WriteAllText(_managedConfigPath, BuildConfigContent(SoundMode.Off, _selectedDevice, _nightModeStrength, _voiceBoostStrength, _pluginDllPath));
			}

			EnsureRootInclude(Path.Combine(configDir, RootConfigFileName));
			if (deployed && File.Exists(_pluginDllPath))
			{
				return ("Ready (Off)", false, false);
			}

			string detail = deployError is not null ? $": {deployError}" : string.Empty;
			return ($"ClipSoftly DLL not found ({_pluginDllPath}){detail}; EQ only", true, false);
		}
		catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
		{
			_isDirectoryAvailable = false;
			return (EapoMissingStatusMessage, true, true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return ($"Init error: {ex.Message}", true, false);
		}
	}

	private (bool Success, string? ErrorMessage) EnsurePluginDeployed(string configDir)
	{
		string preferredPath = GetPreferredPluginDllPath(configDir);
		string fallbackPath = GetFallbackPluginDllPath();

		using Stream? resourceStream = typeof(EapoConfigService).Assembly.GetManifestResourceStream(EmbeddedPluginResourceName);
		if (resourceStream is null)
		{
			if (File.Exists(preferredPath))
			{
				_pluginDllPath = preferredPath;
				return (true, null);
			}

			if (File.Exists(fallbackPath))
			{
				_pluginDllPath = fallbackPath;
				return (true, null);
			}

			_pluginDllPath = preferredPath;
			return (false, "Embedded ClipSoftly.dll resource not found");
		}

		byte[] expectedHash = SHA256.HashData(resourceStream);

		if (TryDeployPluginToPath(resourceStream, expectedHash, preferredPath, out string? preferredError))
		{
			_pluginDllPath = preferredPath;
			return (true, null);
		}

		if (TryDeployPluginToPath(resourceStream, expectedHash, fallbackPath, out string? fallbackError))
		{
			_pluginDllPath = fallbackPath;
			return (true, null);
		}

		_pluginDllPath = preferredPath;
		return (false, preferredError ?? fallbackError);
	}

	private static bool TryDeployPluginToPath(
		Stream resourceStream,
		byte[] expectedHash,
		string targetPath,
		out string? errorMessage)
	{
		errorMessage = null;

		try
		{
			if (File.Exists(targetPath))
			{
				using FileStream existingStream = File.OpenRead(targetPath);
				byte[] existingHash = SHA256.HashData(existingStream);
				if (existingHash.AsSpan().SequenceEqual(expectedHash))
				{
					return true;
				}
			}

			string pluginDir = Path.GetDirectoryName(targetPath)!;
			Directory.CreateDirectory(pluginDir);

			string tempPath = Path.Combine(pluginDir, $"ClipSoftly_{Guid.NewGuid():N}.tmp");
			try
			{
				resourceStream.Position = 0;
				using (FileStream tempStream = File.Create(tempPath))
				{
					resourceStream.CopyTo(tempStream);
				}

				File.Move(tempPath, targetPath, overwrite: true);
				return true;
			}
			finally
			{
				if (File.Exists(tempPath))
				{
					try
					{
						File.Delete(tempPath);
					}
					catch (IOException)
					{
					}
				}
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			if (File.Exists(targetPath))
			{
				return true;
			}

			errorMessage = ex.Message;
			return false;
		}
	}

	private static void EnsureRootInclude(string rootConfigPath)
	{
		string includeLine = $"Include: {ManagedConfigFileName}";

		if (!File.Exists(rootConfigPath))
		{
			File.WriteAllText(rootConfigPath, includeLine + "\r\n");
			return;
		}

		string existing = File.ReadAllText(rootConfigPath);
		string[] lines = existing.Split(["\r\n", "\n"], StringSplitOptions.None);

		bool alreadyIncluded = false;
		bool hasDefaultPreamp = false;
		bool hasDefaultExampleInclude = false;
		bool hasDefaultFlatGraphicEq = false;
		bool hasCustomDirectives = false;

		foreach (string line in lines)
		{
			string trimmed = line.Trim();
			if (trimmed.Length == 0 || trimmed.StartsWith('#'))
			{
				continue;
			}

			if (IsManagedIncludeLine(trimmed))
			{
				alreadyIncluded = true;
			}
			else if (IsDefaultEapoPreampLine(trimmed))
			{
				hasDefaultPreamp = true;
			}
			else if (IsDefaultEapoExampleIncludeLine(trimmed))
			{
				hasDefaultExampleInclude = true;
			}
			else if (IsDefaultEapoGraphicEqLine(trimmed))
			{
				hasDefaultFlatGraphicEq = true;
			}
			else
			{
				hasCustomDirectives = true;
			}
		}

		bool disableStockDefaults = !hasCustomDirectives &&
									hasDefaultPreamp &&
									(hasDefaultExampleInclude || hasDefaultFlatGraphicEq);

		if (disableStockDefaults)
		{
			List<string> updatedLines = new(lines.Length + 1);
			foreach (string line in lines)
			{
				string trimmed = line.Trim();
				if (IsDefaultEapoPreampLine(trimmed) ||
					IsDefaultEapoExampleIncludeLine(trimmed) ||
					IsDefaultEapoGraphicEqLine(trimmed))
				{
					updatedLines.Add($"# {trimmed}");
				}
				else
				{
					updatedLines.Add(line);
				}
			}

			if (!alreadyIncluded)
			{
				if (updatedLines.Count > 0 && updatedLines[^1].Length == 0)
				{
					updatedLines.Insert(updatedLines.Count - 1, includeLine);
				}
				else
				{
					updatedLines.Add(includeLine);
				}
			}

			string rewritten = string.Join("\r\n", updatedLines);
			if (!rewritten.EndsWith("\r\n", StringComparison.Ordinal))
			{
				rewritten += "\r\n";
			}

			File.WriteAllText(rootConfigPath, rewritten);
			return;
		}

		if (!alreadyIncluded)
		{
			string prefix = existing.Length > 0 && !existing.EndsWith('\n') ? "\r\n" : string.Empty;
			File.AppendAllText(rootConfigPath, $"{prefix}{includeLine}\r\n");
		}
	}

	private static bool IsManagedIncludeLine(string trimmedLine) =>
		trimmedLine.StartsWith("Include:", StringComparison.OrdinalIgnoreCase) &&
		trimmedLine.Contains(ManagedConfigFileName, StringComparison.OrdinalIgnoreCase);

	private static bool IsDefaultEapoPreampLine(string trimmedLine) =>
		string.Equals(trimmedLine, DefaultEapoPreampLine, StringComparison.OrdinalIgnoreCase);

	private static bool IsDefaultEapoExampleIncludeLine(string trimmedLine) =>
		string.Equals(trimmedLine, DefaultEapoExampleIncludeLine, StringComparison.OrdinalIgnoreCase);

	private static bool IsDefaultEapoGraphicEqLine(string trimmedLine) =>
		string.Equals(trimmedLine, DefaultEapoGraphicEqLine, StringComparison.OrdinalIgnoreCase);

	private static string BuildConfigContent(
		SoundMode mode,
		EapoDevice? selectedDevice,
		int nightModeStrength,
		int voiceBoostStrength,
		string pluginDllPath)
	{
		bool voiceBoost = mode.HasFlag(SoundMode.VoiceBoost);
		bool nightMode = mode.HasFlag(SoundMode.NightMode);

		if (!voiceBoost && !nightMode)
		{
			return "# ProperHush - Off\r\n";
		}

		string header = (nightMode, voiceBoost) switch
		{
			(true, true) => "# ProperHush - Night Mode + Voice Boost (Rapt Profile)\r\n",
			(true, false) => "# ProperHush - Night Mode (Rapt Profile)\r\n",
			_ => "# ProperHush - Voice Boost (Rapt Profile)\r\n"
		};

		bool hasSpecificDevice = selectedDevice is not null && !string.IsNullOrWhiteSpace(selectedDevice.EapoDevicePattern);
		string deviceDirective = hasSpecificDevice
			? $"Device: {selectedDevice!.EapoDevicePattern}\r\n"
			: "Device: all\r\n";

		string config = header + deviceDirective + "Channel: all\r\n";

		if (voiceBoost)
		{
			config += BuildVoiceBoostEqFilters(voiceBoostStrength);
		}

		if (nightMode)
		{
			config += BuildNightModeEqFilters(nightModeStrength);
		}

		if (voiceBoost && File.Exists(pluginDllPath))
		{
			config += BuildSafetyLimiterSection(pluginDllPath, selectedDevice);
		}

		if (hasSpecificDevice)
		{
			config += "Device: all\r\n";
		}

		return config;
	}

	private static string BuildNightModeEqFilters(int nightModeStrength)
	{
		// Rapt Night Mode: purely subtractive bass cut, zero compression/boost
		double scale = Math.Clamp(nightModeStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength) / 100.0;
		int hpFreq = (int)Math.Round(60.0 + (90.0 * scale));
		double lowShelfGain = Math.Round(-6.0 * scale, 1);

		return string.Create(
			CultureInfo.InvariantCulture,
			$"Filter: ON HPQ Fc {hpFreq} Hz Q 0.707\r\n" +
			$"Filter: ON HPQ Fc {hpFreq} Hz Q 0.707\r\n" +
			$"Filter: ON LS Fc 300 Hz Gain {lowShelfGain:0.#} dB\r\n");
	}

	private static string BuildVoiceBoostEqFilters(int voiceBoostStrength)
	{
		double scale = Math.Clamp(voiceBoostStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength) / 100.0;
		double gain1k = Math.Round(3.5 * scale, 1);
		double gain2_5k = Math.Round(7.0 * scale, 1);
		double gain6_5k = Math.Round(-2.0 * scale, 1);

		return string.Create(
			CultureInfo.InvariantCulture,
			$"Filter: ON HPQ Fc 120 Hz Q 0.7\r\n" +
			$"Filter: ON PK Fc 1000 Hz Gain {gain1k:0.#} dB Q 1.0\r\n" +
			$"Filter: ON PK Fc 2500 Hz Gain {gain2_5k:0.#} dB Q 0.9\r\n" +
			$"Filter: ON HS Fc 6500 Hz Gain {gain6_5k:0.#} dB\r\n");
	}

	private static string BuildSafetyLimiterSection(string pluginDllPath, EapoDevice? selectedDevice)
	{
		// Airwindows ClipSoftly VST2 (zero-parameter soft clipper at 0 dBFS preceded by -1.5 dB headroom trim)
		string safetyLimiter = $"VSTPlugin: Library \"{pluginDllPath}\"\r\n";
		List<string> channelGroups = ResolveLimiterChannelGroups(selectedDevice);
		string layoutLabel = selectedDevice?.SpeakerLayoutLabel ?? "Fallback 5.1/7.1";

		StringBuilder builder = new();
		builder.Append("\r\n");
		builder.Append("# Peak safety soft clipper (");
		builder.Append(layoutLabel);
		builder.Append(": -1.5 dB headroom into 0 dBFS stereo VST2)\r\n");
		builder.Append("Preamp: -1.5 dB\r\n");

		foreach (string channelGroup in channelGroups)
		{
			builder.Append("Channel: ");
			builder.Append(channelGroup);
			builder.Append("\r\n");
			builder.Append(safetyLimiter);
		}

		builder.Append("Channel: all\r\n");
		return builder.ToString();
	}

	private static List<string> ResolveLimiterChannelGroups(EapoDevice? selectedDevice)
	{
		if (selectedDevice is null || selectedDevice.ChannelCount <= 0)
		{
			return ["L R", "C", "LFE", "RL RR", "SL SR"];
		}

		int channelCount = selectedDevice.ChannelCount;
		uint channelMask = selectedDevice.ChannelMask;

		// Use named tokens only for Equalizer APO's 7 standard channel configurations.
		// Non-standard masks (e.g., 2.1, 5.0, 6.1, 7.1.4) require 1-based numeric channel indices.
		List<string>? standardGroups = (channelCount, channelMask) switch
		{
			(1, SpeakerFrontCenter) => ["C"],
			(2, EapoMaskStereo) or (2, 0) => ["L R"],
			(4, EapoMaskQuad) => ["L R", "RL RR"],
			(4, EapoMaskSurround) => ["L R", "C", "RC"],
			(6, EapoMask5Point1Back) => ["L R", "C", "LFE", "RL RR"],
			(6, EapoMask5Point1Side) => ["L R", "C", "LFE", "SL SR"],
			(8, EapoMask7Point1) => ["L R", "C", "LFE", "RL RR", "SL SR"],
			_ => null
		};

		if (standardGroups is not null)
		{
			return standardGroups;
		}

		if (channelMask == 0)
		{
			List<string> unmaskedGroups = new((channelCount + 1) / 2);
			for (int ch = 1; ch <= channelCount; ch += 2)
			{
				unmaskedGroups.Add(ch + 1 <= channelCount
					? string.Create(CultureInfo.InvariantCulture, $"{ch} {ch + 1}")
					: ch.ToString(CultureInfo.InvariantCulture));
			}

			return unmaskedGroups;
		}

		int? fl = null;
		int? fr = null;
		int? fc = null;
		int? lfe = null;
		int? bl = null;
		int? br = null;
		int? bc = null;
		int? sl = null;
		int? sr = null;
		List<int> extraChannels = [];

		int mappedChannels = 0;
		for (int bit = 0; bit < 32 && mappedChannels < channelCount; bit++)
		{
			uint flag = 1u << bit;
			if ((channelMask & flag) == 0)
			{
				continue;
			}

			mappedChannels++;
			switch (flag)
			{
				case SpeakerFrontLeft:
					fl = mappedChannels;
					break;
				case SpeakerFrontRight:
					fr = mappedChannels;
					break;
				case SpeakerFrontCenter:
					fc = mappedChannels;
					break;
				case SpeakerLowFrequency:
					lfe = mappedChannels;
					break;
				case SpeakerBackLeft:
					bl = mappedChannels;
					break;
				case SpeakerBackRight:
					br = mappedChannels;
					break;
				case SpeakerBackCenter:
					bc = mappedChannels;
					break;
				case SpeakerSideLeft:
					sl = mappedChannels;
					break;
				case SpeakerSideRight:
					sr = mappedChannels;
					break;
				default:
					extraChannels.Add(mappedChannels);
					break;
			}
		}

		for (int ch = mappedChannels + 1; ch <= channelCount; ch++)
		{
			extraChannels.Add(ch);
		}

		List<string> groups = [];
		AddNumericPairOrSingle(groups, fl, fr);
		AddNumericSingle(groups, fc);
		AddNumericSingle(groups, lfe);
		AddNumericPairOrSingle(groups, bl, br);
		AddNumericSingle(groups, bc);
		AddNumericPairOrSingle(groups, sl, sr);

		for (int i = 0; i < extraChannels.Count; i += 2)
		{
			groups.Add(i + 1 < extraChannels.Count
				? string.Create(CultureInfo.InvariantCulture, $"{extraChannels[i]} {extraChannels[i + 1]}")
				: extraChannels[i].ToString(CultureInfo.InvariantCulture));
		}

		return groups.Count > 0 ? groups : ["L R", "C", "LFE", "RL RR", "SL SR"];
	}

	private static void AddNumericSingle(List<string> groups, int? channel)
	{
		if (channel is int ch)
		{
			groups.Add(ch.ToString(CultureInfo.InvariantCulture));
		}
	}

	private static void AddNumericPairOrSingle(List<string> groups, int? first, int? second)
	{
		if (first is int ch1 && second is int ch2)
		{
			groups.Add(string.Create(CultureInfo.InvariantCulture, $"{ch1} {ch2}"));
		}
		else if (first is int single1)
		{
			groups.Add(single1.ToString(CultureInfo.InvariantCulture));
		}
		else if (second is int single2)
		{
			groups.Add(single2.ToString(CultureInfo.InvariantCulture));
		}
	}
}

[GeneratedComClass]
internal sealed partial class EndpointFormatNotificationClient(
	PropertyKey deviceFormatKey,
	PropertyKey physicalSpeakersKey,
	uint activeDeviceState,
	Action<string?> onDeviceLayoutChanged) : IMMNotificationClient
{
	public int OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState)
	{
		if (dwNewState == activeDeviceState)
		{
			onDeviceLayoutChanged(pwstrDeviceId);
		}

		return 0;
	}

	public int OnDeviceAdded(string pwstrDeviceId) => 0;

	public int OnDeviceRemoved(string pwstrDeviceId) => 0;

	public int OnDefaultDeviceChanged(int flow, int role, string? pwstrDefaultDeviceId) => 0;

	public int OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
	{
		if ((key.PropertyId == deviceFormatKey.PropertyId && key.FormatId == deviceFormatKey.FormatId) ||
			(key.PropertyId == physicalSpeakersKey.PropertyId && key.FormatId == physicalSpeakersKey.FormatId))
		{
			onDeviceLayoutChanged(pwstrDeviceId);
		}

		return 0;
	}
}