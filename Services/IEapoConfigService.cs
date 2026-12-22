// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using ProperHush.Models;

namespace ProperHush.Services;

public interface IEapoConfigService
{
	SoundModeState CurrentState { get; }
	string? EapoInstallPath { get; }
	IReadOnlyList<EapoDevice> AvailableDevices { get; }
	EapoDevice? SelectedDevice { get; }
	int NightModeStrength { get; }
	int VoiceBoostStrength { get; }
	event EventHandler<SoundModeState>? StateChanged;
	event EventHandler? DevicesChanged;
	void VerifyInstallation();
	void RefreshDevices();
	bool OpenDeviceConfigurator();
	bool TrySetInstallDirectory(string folderPath, out string? errorMessage);
	void SetSelectedDevice(EapoDevice? device);
	void SelectDeviceByGuid(string? deviceGuid);
	void SetSoundMode(SoundMode mode);
	void SetSoundMode(SoundMode mode, int? nightModeStrength, int? voiceBoostStrength);
	void SetModeStrengths(int nightModeStrength, int voiceBoostStrength);
	void DisableForShutdown();
}