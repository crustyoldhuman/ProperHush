// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
namespace ProperHush.Services;

public enum StartupRegistrationStatus
{
	Disabled,
	Enabled,
	DisabledByUser,
	DisabledByPolicy,
	EnabledByPolicy
}

public interface IStartupService
{
	bool IsPackaged { get; }
	bool WasLaunchedAtStartup(string[] args);
	Task<StartupRegistrationStatus> GetStatusAsync();
	Task<StartupRegistrationStatus> SyncWithSettingsAsync();
	Task<StartupRegistrationStatus> SetEnabledAsync(bool enabled);
}