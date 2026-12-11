// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
namespace ProperHush.Models;

[Flags]
public enum SoundMode
{
	Off = 0,
	NightMode = 1,
	VoiceBoost = 2
}

public sealed record SoundModeState(
	SoundMode ActiveMode,
	string ConfigFilePath,
	string StatusMessage,
	bool HasError = false,
	EapoDevice? SelectedDevice = null,
	bool IsEapoMissing = false);