// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ProperHush.Models;
using ProperHush.Services;

namespace ProperHush.ViewModels;

public partial class OptionViewModel : ObservableObject
{
	private const string WindowsStartupSettingsUri = "ms-settings:startupapps";

	private readonly ISettingsService _settingsService;
	private readonly IStartupService _startupService;
	private readonly bool _isInitialized;
	private bool _isUpdatingStartWithWindows;
	private int _startupUpdateVersion;

	[ObservableProperty]
	public partial bool StartWithWindows { get; set; }

	[ObservableProperty]
	public partial bool CanToggleStartWithWindows { get; set; } = true;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(HasStartupStatusHint))]
	public partial string? StartupStatusHint { get; set; }

	[ObservableProperty]
	public partial bool IsStartupBlockedByUser { get; set; }

	[ObservableProperty]
	public partial bool ShowWindowOnOpen { get; set; }

	[ObservableProperty]
	public partial bool Use24HourClock { get; set; }

	[ObservableProperty]
	public partial bool ApplyMissedSchedules { get; set; }

	[ObservableProperty]
	public partial bool IsUpdateAvailable { get; set; }

	[ObservableProperty]
	public partial string? UpdateReleaseUrl { get; set; }

	public bool HasStartupStatusHint => !string.IsNullOrWhiteSpace(StartupStatusHint);

	public string AppVersionText { get; } = ResolveVersionText();

	public string TwitchUrl { get; } = "https://www.twitch.tv/crustyoldhuman";
	public string YouTubeUrl { get; } = "https://youtube.com/@crustyoldhuman";
	public string ProjectGitHubUrl { get; } = "https://github.com/crustyoldhuman/ProperHush";
	public string MicrosoftStoreUrl { get; } = "https://apps.microsoft.com/search/publisher?name=crustyoldhuman";
	public string GitHubUrl { get; } = "https://github.com/crustyoldhuman?tab=repositories&q=&type=&language=&sort=name";
	public string CoffeeUrl { get; } = "https://www.paypal.com/ncp/payment/Q8QU63UWEDDVQ";

	public event EventHandler? CloseRequested;

	public OptionViewModel(
		ISettingsService settingsService,
		IStartupService startupService,
		IUpdateService updateService)
	{
		_settingsService = settingsService;
		_startupService = startupService;

		StartWithWindows = _settingsService.CurrentSettings.StartWithWindows;
		ShowWindowOnOpen = _settingsService.CurrentSettings.ShowWindowOnOpen;
		Use24HourClock = _settingsService.CurrentSettings.Use24HourClock;
		ApplyMissedSchedules = _settingsService.CurrentSettings.ApplyMissedSchedules;
		IsUpdateAvailable = updateService.IsUpdateAvailable;
		UpdateReleaseUrl = updateService.ReleaseUrl;
		_isInitialized = true;

		WeakReferenceMessenger.Default.Register<UpdateAvailabilityChangedMessage>(
			this,
			static (recipient, message) =>
			{
				OptionViewModel vm = (OptionViewModel)recipient;
				vm.IsUpdateAvailable = message.IsUpdateAvailable;
				vm.UpdateReleaseUrl = message.ReleaseUrl;
			});

		_ = RefreshStartupStateAsync();
	}

	partial void OnStartWithWindowsChanged(bool value)
	{
		if (!_isInitialized || _isUpdatingStartWithWindows)
		{
			return;
		}

		_ = ApplyStartWithWindowsAsync(value);
	}

	private async Task RefreshStartupStateAsync()
	{
		int version = ++_startupUpdateVersion;
		StartupRegistrationStatus status = await _startupService.GetStatusAsync();
		if (version != _startupUpdateVersion)
		{
			return;
		}

		ApplyStartupStatus(status, persistToSettings: _startupService.IsPackaged);
	}

	private async Task ApplyStartWithWindowsAsync(bool requestedEnabled)
	{
		int version = ++_startupUpdateVersion;
		StartupRegistrationStatus status = await _startupService.SetEnabledAsync(requestedEnabled);
		if (version != _startupUpdateVersion)
		{
			return;
		}

		ApplyStartupStatus(status, persistToSettings: true);
	}

	private void ApplyStartupStatus(StartupRegistrationStatus status, bool persistToSettings)
	{
		bool effectiveEnabled = status is StartupRegistrationStatus.Enabled or StartupRegistrationStatus.EnabledByPolicy;

		_isUpdatingStartWithWindows = true;
		try
		{
			StartWithWindows = effectiveEnabled;
		}
		finally
		{
			_isUpdatingStartWithWindows = false;
		}

		CanToggleStartWithWindows = status is not (StartupRegistrationStatus.DisabledByPolicy or StartupRegistrationStatus.EnabledByPolicy);
		IsStartupBlockedByUser = status == StartupRegistrationStatus.DisabledByUser;
		StartupStatusHint = status switch
		{
			StartupRegistrationStatus.DisabledByUser => "Disabled in Windows Startup settings.",
			StartupRegistrationStatus.DisabledByPolicy => "Disabled by system policy.",
			StartupRegistrationStatus.EnabledByPolicy => "Enabled by system policy.",
			_ => null
		};

		if (persistToSettings)
		{
			AppSettings settings = _settingsService.CurrentSettings;
			if (settings.StartWithWindows != effectiveEnabled)
			{
				settings.StartWithWindows = effectiveEnabled;
				_settingsService.Save(settings);
			}
		}
	}

	partial void OnShowWindowOnOpenChanged(bool value)
	{
		if (!_isInitialized)
		{
			return;
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.ShowWindowOnOpen == value)
		{
			return;
		}

		settings.ShowWindowOnOpen = value;
		_settingsService.Save(settings);
	}

	partial void OnUse24HourClockChanged(bool value)
	{
		if (!_isInitialized)
		{
			return;
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.Use24HourClock == value)
		{
			return;
		}

		settings.Use24HourClock = value;
		_settingsService.Save(settings);
	}

	partial void OnApplyMissedSchedulesChanged(bool value)
	{
		if (!_isInitialized)
		{
			return;
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.ApplyMissedSchedules == value)
		{
			return;
		}

		settings.ApplyMissedSchedules = value;
		_settingsService.Save(settings);
	}

	[RelayCommand]
	private static void OpenWindowsStartupSettings()
	{
		try
		{
			Process.Start(new ProcessStartInfo(WindowsStartupSettingsUri)
			{
				UseShellExecute = true
			});
		}
		catch (Exception)
		{
		}
	}

	[RelayCommand]
	private void Close()
	{
		CloseRequested?.Invoke(this, EventArgs.Empty);
	}

	[RelayCommand]
	private static void OpenUrl(string? url)
	{
		if (string.IsNullOrWhiteSpace(url) ||
			!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
			(uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
		{
			return;
		}

		try
		{
			Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
			{
				UseShellExecute = true
			});
		}
		catch (Exception)
		{
		}
	}

	private static string ResolveVersionText()
	{
		Assembly assembly = typeof(OptionViewModel).Assembly;
		string? infoVersion = assembly
			.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
			.InformationalVersion;

		if (!string.IsNullOrWhiteSpace(infoVersion))
		{
			int plusIndex = infoVersion.IndexOf('+');
			string cleanVersion = (plusIndex >= 0 ? infoVersion[..plusIndex] : infoVersion).Trim();
			if (!string.IsNullOrWhiteSpace(cleanVersion))
			{
				return $"ProperHush v{cleanVersion}";
			}
		}

		Version? assemblyVersion = assembly.GetName().Version;
		if (assemblyVersion is not null)
		{
			return assemblyVersion.Build >= 0
				? $"ProperHush v{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}"
				: $"ProperHush v{assemblyVersion.Major}.{assemblyVersion.Minor}";
		}

		return "ProperHush";
	}
}