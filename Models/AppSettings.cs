// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
namespace ProperHush.Models;

public sealed class AppSettings
{
	public const int MinModeStrength = 25;
	public const int MaxModeStrength = 125;
	public const int DefaultModeStrength = 100;
	public const int ModeStrengthStep = 5;

	public int Version { get; set; } = 1;
	public bool StartWithWindows { get; set; } = true;
	public bool ShowWindowOnOpen { get; set; } = true;
	public bool Use24HourClock { get; set; }
	public bool ApplyMissedSchedules { get; set; } = true;
	public bool NewEventNightMode { get; set; } = true;
	public bool NewEventVoiceBoost { get; set; }
	public int NewEventNightModeStrength { get; set; } = DefaultModeStrength;
	public int NewEventVoiceBoostStrength { get; set; } = DefaultModeStrength;
	public string? EapoInstallPath { get; set; }
	public string? SelectedDeviceGuid { get; set; }
	public SoundMode SavedSoundMode { get; set; } = SoundMode.Off;
	public int NightModeStrength { get; set; } = DefaultModeStrength;
	public int VoiceBoostStrength { get; set; } = DefaultModeStrength;
	public List<ScheduledEvent> ScheduledEvents { get; set; } = [];
}