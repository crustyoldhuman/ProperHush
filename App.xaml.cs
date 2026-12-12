// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;
using System.Configuration;
using System.Data;
using System.Windows;
using System.Windows.Threading;
using H.NotifyIcon;
using DrawingIcon = System.Drawing.Icon;
using Microsoft.Extensions.DependencyInjection;
using ProperHush.Services;
using ProperHush.ViewModels;
using ProperHush.Views;

namespace ProperHush
{
	/// <summary>
	/// Interaction logic for App.xaml
	/// </summary>
	public partial class App : Application
	{
		private const string ActiveIconUri = "pack://application:,,,/Assets/ProperHush.ico";
		private const string InactiveIconUri = "pack://application:,,,/Assets/ProperHushOff.ico";
		public const string SingleInstanceMutexName = @"Local\ProperHush_SingleInstance";
		private const string ShowWindowEventName = @"Local\ProperHush_ShowWindow";

		private Mutex? _singleInstanceMutex;
		private bool _ownsSingleInstanceMutex;
		private EventWaitHandle? _showWindowEvent;
		private RegisteredWaitHandle? _showWindowWaitHandle;
		private ServiceProvider? _serviceProvider;
		private IEapoConfigService? _eapoConfigService;
		private IUpdateService? _updateService;
		private IWindowService? _windowService;
		private TaskbarIcon? _trayIcon;
		private TrayViewModel? _trayViewModel;
		private DrawingIcon? _activeTrayIconTemplate;
		private DrawingIcon? _inactiveTrayIconTemplate;
		private DrawingIcon? _currentTrayIcon;

		protected override void OnStartup(StartupEventArgs e)
		{
			base.OnStartup(e);

			bool launchedAtStartup = StartupService.IsStartupLaunch(e.Args);

			_singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
			if (!createdNew)
			{
				_singleInstanceMutex.Dispose();
				_singleInstanceMutex = null;

				if (!launchedAtStartup)
				{
					SignalExistingInstance();
				}

				Shutdown();
				return;
			}

			_ownsSingleInstanceMutex = true;
			RegisterShowWindowListener();

			ServiceCollection services = new();
			ConfigureServices(services);
			_serviceProvider = services.BuildServiceProvider();

			IWindowsVisualSettingsService visualSettingsService = _serviceProvider.GetRequiredService<IWindowsVisualSettingsService>();
			visualSettingsService.StartListening();

			ISettingsService settingsService = _serviceProvider.GetRequiredService<ISettingsService>();
			_eapoConfigService = _serviceProvider.GetRequiredService<IEapoConfigService>();

			AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
			AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
			DispatcherUnhandledException += OnDispatcherUnhandledException;

			_eapoConfigService.SetModeStrengths(
				settingsService.CurrentSettings.NightModeStrength,
				settingsService.CurrentSettings.VoiceBoostStrength);

			if (!string.IsNullOrWhiteSpace(settingsService.CurrentSettings.SelectedDeviceGuid))
			{
				_eapoConfigService.SelectDeviceByGuid(settingsService.CurrentSettings.SelectedDeviceGuid);
			}

			IScheduleService scheduleService = _serviceProvider.GetRequiredService<IScheduleService>();
			if (!scheduleService.TryRecoverMissedSchedules())
			{
				_eapoConfigService.SetSoundMode(settingsService.CurrentSettings.SavedSoundMode);
			}

			_activeTrayIconTemplate = TrayIconLoader.LoadCrispTrayIcon(ActiveIconUri);
			_inactiveTrayIconTemplate = TrayIconLoader.LoadCrispTrayIcon(InactiveIconUri);

			_trayViewModel = _serviceProvider.GetRequiredService<TrayViewModel>();
			_trayViewModel.PropertyChanged += OnTrayViewModelPropertyChanged;

			_trayIcon = (TaskbarIcon)FindResource("TrayIcon");
			_trayIcon.DataContext = _trayViewModel;
			_trayIcon.TrayBalloonTipClicked += OnTrayBalloonTipClicked;

			UpdateTrayIcon(_trayViewModel.IsAnyModeActive);
			_trayIcon.ForceCreate(enablesEfficiencyMode: false);

			IStartupService startupService = _serviceProvider.GetRequiredService<IStartupService>();
			_ = startupService.SyncWithSettingsAsync();

			scheduleService.Start();

			_windowService = _serviceProvider.GetRequiredService<IWindowService>();
			_windowService.SetTrayIconGuid(_trayIcon.TrayIcon.Id);
			if (!launchedAtStartup && settingsService.CurrentSettings.ShowWindowOnOpen)
			{
				_windowService.ShowMainWindow();
			}

			_updateService = _serviceProvider.GetRequiredService<IUpdateService>();
			_updateService.UpdateNotificationRequested += OnUpdateNotificationRequested;
			_updateService.Start();
		}

		protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
		{
			_eapoConfigService?.DisableForShutdown();
			base.OnSessionEnding(e);
		}

		protected override void OnExit(ExitEventArgs e)
		{
			_eapoConfigService?.DisableForShutdown();
			DispatcherUnhandledException -= OnDispatcherUnhandledException;
			_trayViewModel?.PropertyChanged -= OnTrayViewModelPropertyChanged;
			_updateService?.UpdateNotificationRequested -= OnUpdateNotificationRequested;
			_trayIcon?.TrayBalloonTipClicked -= OnTrayBalloonTipClicked;

			_showWindowWaitHandle?.Unregister(null);
			_showWindowWaitHandle = null;
			_showWindowEvent?.Dispose();
			_showWindowEvent = null;

			_trayIcon?.Dispose();
			_currentTrayIcon?.Dispose();
			_activeTrayIconTemplate?.Dispose();
			_inactiveTrayIconTemplate?.Dispose();
			_serviceProvider?.Dispose();

			if (_ownsSingleInstanceMutex && _singleInstanceMutex is not null)
			{
				try
				{
					_singleInstanceMutex.ReleaseMutex();
				}
				catch (ApplicationException)
				{
				}
			}

			_singleInstanceMutex?.Dispose();
			_singleInstanceMutex = null;
			_ownsSingleInstanceMutex = false;
			base.OnExit(e);
		}

		private void RegisterShowWindowListener()
		{
			try
			{
				_showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
				_showWindowWaitHandle = ThreadPool.RegisterWaitForSingleObject(
					_showWindowEvent,
					(_, timedOut) =>
					{
						if (!timedOut)
						{
							Dispatcher.BeginInvoke(() => _windowService?.ShowMainWindow());
						}
					},
					state: null,
					millisecondsTimeOutInterval: Timeout.Infinite,
					executeOnlyOnce: false);
			}
			catch (Exception)
			{
			}
		}

		private static void SignalExistingInstance()
		{
			try
			{
				if (EventWaitHandle.TryOpenExisting(ShowWindowEventName, out EventWaitHandle? showEvent))
				{
					using (showEvent)
					{
						showEvent.Set();
					}
				}
			}
			catch (Exception)
			{
			}
		}

		private void OnProcessExit(object? sender, EventArgs e)
		{
			_eapoConfigService?.DisableForShutdown();
		}

		private void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
		{
			_eapoConfigService?.DisableForShutdown();
		}

		private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
		{
			_eapoConfigService?.DisableForShutdown();
		}

		private void OnTrayViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(TrayViewModel.IsAnyModeActive) && _trayViewModel is not null)
			{
				UpdateTrayIcon(_trayViewModel.IsAnyModeActive);
			}
		}

		private void OnUpdateNotificationRequested(object? sender, string latestVersionTag)
		{
			_trayIcon?.ShowNotification("Update Available!", "Click to open ProperHush.");
		}

		private void OnTrayBalloonTipClicked(object sender, RoutedEventArgs e)
		{
			_windowService?.ShowMainWindow();
		}

		private void UpdateTrayIcon(bool isAnyModeActive)
		{
			if (_trayIcon is null)
			{
				return;
			}

			DrawingIcon? template = isAnyModeActive ? _activeTrayIconTemplate : _inactiveTrayIconTemplate;
			if (template is null)
			{
				return;
			}

			DrawingIcon nextIcon = (DrawingIcon)template.Clone();
			DrawingIcon? previousIcon = _currentTrayIcon;
			_currentTrayIcon = nextIcon;
			_trayIcon.Icon = nextIcon;
			previousIcon?.Dispose();
		}

		private static void ConfigureServices(IServiceCollection services)
		{
			services.AddSingleton<IWindowsVisualSettingsService, WindowsVisualSettingsService>();
			services.AddSingleton<ISettingsService, SettingsService>();
			services.AddSingleton<IStartupService, StartupService>();
			services.AddSingleton<IUpdateService, UpdateService>();
			services.AddSingleton<IEapoConfigService, EapoConfigService>();
			services.AddSingleton<IScheduleService, ScheduleService>();
			services.AddSingleton<IAudioVisualizerService, AudioVisualizerService>();
			services.AddSingleton<MainViewModel>();
			services.AddSingleton<MainWindow>();
			services.AddSingleton<Func<MainWindow>>(sp => () => sp.GetRequiredService<MainWindow>());
			services.AddSingleton<TrayMenu>();
			services.AddSingleton<Func<TrayMenu>>(sp => () => sp.GetRequiredService<TrayMenu>());
			services.AddTransient<OptionViewModel>();
			services.AddTransient<OptionWindow>();
			services.AddSingleton<Func<OptionWindow>>(sp => () => sp.GetRequiredService<OptionWindow>());
			services.AddSingleton<IWindowService, WindowService>();
			services.AddSingleton<TrayViewModel>();
		}
	}

}
