// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Security;
using Microsoft.Win32;
#if WINDOWS10_0_19041_0_OR_GREATER
using System.Runtime.InteropServices;
using ProperHush.Models;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
#endif

namespace ProperHush.Services;

public sealed partial class StartupService(ISettingsService settingsService) : IStartupService
{
	private const string RunRegistrySubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
	private const string AppValueName = "ProperHush";
#if WINDOWS10_0_19041_0_OR_GREATER
	private const int ErrorSuccess = 0;
	private const int ErrorInsufficientBuffer = 122;
#endif

	public const string StartupArgument = "--startup";
	public const string StartupTaskId = "ProperHushStartupTask";

#if WINDOWS10_0_19041_0_OR_GREATER
	private static readonly bool IsRunningPackaged = DetectPackageIdentity();

	public bool IsPackaged => IsRunningPackaged;
#else
	public bool IsPackaged => false;
#endif

	public bool WasLaunchedAtStartup(string[] args) => IsStartupLaunch(args);

	public static bool IsStartupLaunch(string[] args)
	{
		if (args.Any(arg => string.Equals(arg, StartupArgument, StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}

#if WINDOWS10_0_19041_0_OR_GREATER
		if (!IsRunningPackaged)
		{
			return false;
		}

		try
		{
			IActivatedEventArgs? activatedArgs = AppInstance.GetActivatedEventArgs();
			return activatedArgs?.Kind == ActivationKind.StartupTask;
		}
		catch (Exception)
		{
			return false;
		}
#else
		return false;
#endif
	}

	public Task<StartupRegistrationStatus> GetStatusAsync()
	{
#if WINDOWS10_0_19041_0_OR_GREATER
		if (IsRunningPackaged)
		{
			return GetPackagedStatusAsync();
		}
#endif

		return Task.FromResult(GetRegistryStatus());
	}

	public Task<StartupRegistrationStatus> SyncWithSettingsAsync()
	{
#if WINDOWS10_0_19041_0_OR_GREATER
		if (IsRunningPackaged)
		{
			return SyncPackagedWithSettingsAsync();
		}
#endif

		bool shouldStartWithWindows = settingsService.CurrentSettings.StartWithWindows;
		return Task.FromResult(ApplyRegistryStartup(shouldStartWithWindows));
	}

	public Task<StartupRegistrationStatus> SetEnabledAsync(bool enabled)
	{
#if WINDOWS10_0_19041_0_OR_GREATER
		if (IsRunningPackaged)
		{
			return SetPackagedEnabledAsync(enabled);
		}
#endif

		return Task.FromResult(ApplyRegistryStartup(enabled));
	}

#if WINDOWS10_0_19041_0_OR_GREATER
	private async Task<StartupRegistrationStatus> GetPackagedStatusAsync()
	{
		try
		{
			StartupTask task = await StartupTask.GetAsync(StartupTaskId);
			return MapStartupTaskState(task.State);
		}
		catch (Exception)
		{
			return settingsService.CurrentSettings.StartWithWindows
				? StartupRegistrationStatus.Enabled
				: StartupRegistrationStatus.Disabled;
		}
	}

	private async Task<StartupRegistrationStatus> SyncPackagedWithSettingsAsync()
	{
		try
		{
			StartupTask task = await StartupTask.GetAsync(StartupTaskId);
			StartupTaskState state = task.State;

			if (state == StartupTaskState.Disabled && settingsService.CurrentSettings.StartWithWindows)
			{
				state = await task.RequestEnableAsync();
			}

			StartupRegistrationStatus status = MapStartupTaskState(state);
			PersistEffectiveSetting(status);
			return status;
		}
		catch (Exception)
		{
			return settingsService.CurrentSettings.StartWithWindows
				? StartupRegistrationStatus.Enabled
				: StartupRegistrationStatus.Disabled;
		}
	}

	private async Task<StartupRegistrationStatus> SetPackagedEnabledAsync(bool enabled)
	{
		try
		{
			StartupTask task = await StartupTask.GetAsync(StartupTaskId);
			StartupTaskState state = task.State;

			if (enabled)
			{
				if (state == StartupTaskState.Disabled)
				{
					state = await task.RequestEnableAsync();
				}
			}
			else
			{
				if (state == StartupTaskState.Enabled)
				{
					task.Disable();
					state = task.State;
				}
			}

			StartupRegistrationStatus status = MapStartupTaskState(state);
			PersistEffectiveSetting(status);
			return status;
		}
		catch (Exception)
		{
			return settingsService.CurrentSettings.StartWithWindows
				? StartupRegistrationStatus.Enabled
				: StartupRegistrationStatus.Disabled;
		}
	}
#endif

	private StartupRegistrationStatus GetRegistryStatus()
	{
		if (IsDotNetHostProcess())
		{
			return settingsService.CurrentSettings.StartWithWindows
				? StartupRegistrationStatus.Enabled
				: StartupRegistrationStatus.Disabled;
		}

		try
		{
			using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunRegistrySubKey, writable: false);
			string? existingCommand = runKey?.GetValue(AppValueName) as string;
			return !string.IsNullOrWhiteSpace(existingCommand)
				? StartupRegistrationStatus.Enabled
				: StartupRegistrationStatus.Disabled;
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
		{
			return settingsService.CurrentSettings.StartWithWindows
				? StartupRegistrationStatus.Enabled
				: StartupRegistrationStatus.Disabled;
		}
	}

	private static StartupRegistrationStatus ApplyRegistryStartup(bool shouldStartWithWindows)
	{
		try
		{
			if (shouldStartWithWindows)
			{
				string? exePath = Environment.ProcessPath;
				if (string.IsNullOrWhiteSpace(exePath) || IsDotNetHostProcess())
				{
					return StartupRegistrationStatus.Enabled;
				}

				string expectedCommand = $"\"{exePath}\" {StartupArgument}";
				using RegistryKey? runKey = Registry.CurrentUser.CreateSubKey(RunRegistrySubKey, writable: true);
				if (runKey is null)
				{
					return StartupRegistrationStatus.Disabled;
				}

				string? existingCommand = runKey.GetValue(AppValueName) as string;
				if (!string.Equals(existingCommand, expectedCommand, StringComparison.Ordinal))
				{
					runKey.SetValue(AppValueName, expectedCommand, RegistryValueKind.String);
				}

				return StartupRegistrationStatus.Enabled;
			}
			else
			{
				using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunRegistrySubKey, writable: true);
				runKey?.DeleteValue(AppValueName, throwOnMissingValue: false);
				return StartupRegistrationStatus.Disabled;
			}
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
		{
			return shouldStartWithWindows
				? StartupRegistrationStatus.Enabled
				: StartupRegistrationStatus.Disabled;
		}
	}

	private static bool IsDotNetHostProcess()
	{
		string? exePath = Environment.ProcessPath;
		return !string.IsNullOrWhiteSpace(exePath) &&
			   string.Equals(Path.GetFileName(exePath), "dotnet.exe", StringComparison.OrdinalIgnoreCase);
	}

#if WINDOWS10_0_19041_0_OR_GREATER
	private void PersistEffectiveSetting(StartupRegistrationStatus status)
	{
		bool effectiveEnabled = status is StartupRegistrationStatus.Enabled or StartupRegistrationStatus.EnabledByPolicy;
		AppSettings settings = settingsService.CurrentSettings;
		if (settings.StartWithWindows != effectiveEnabled)
		{
			settings.StartWithWindows = effectiveEnabled;
			settingsService.Save(settings);
		}
	}

	private static StartupRegistrationStatus MapStartupTaskState(StartupTaskState state) => state switch
	{
		StartupTaskState.Enabled => StartupRegistrationStatus.Enabled,
		StartupTaskState.DisabledByUser => StartupRegistrationStatus.DisabledByUser,
		StartupTaskState.DisabledByPolicy => StartupRegistrationStatus.DisabledByPolicy,
		StartupTaskState.EnabledByPolicy => StartupRegistrationStatus.EnabledByPolicy,
		_ => StartupRegistrationStatus.Disabled
	};

	private static bool DetectPackageIdentity()
	{
		try
		{
			uint length = 0;
			int result = GetCurrentPackageFullName(ref length, nint.Zero);
			return result == ErrorInsufficientBuffer || result == ErrorSuccess;
		}
		catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
		{
			return false;
		}
	}

	[LibraryImport("kernel32.dll", EntryPoint = "GetCurrentPackageFullName")]
	private static partial int GetCurrentPackageFullName(ref uint packageFullNameLength, nint packageFullName);
#endif
}