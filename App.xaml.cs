// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;
using System.Configuration;
using System.Data;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
#if WINDOWS10_0_19041_0_OR_GREATER
using Windows.ApplicationModel;
#endif
using H.NotifyIcon;
using DrawingIcon = System.Drawing.Icon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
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
		private const string LifecycleWindowName = "ProperHush_LifecycleWindow";
		private const uint AsfwAny = uint.MaxValue;
		private const uint WsPopup = 0x80000000;
		private const uint WsExNoActivate = 0x08000000;
		private const int WmClose = 0x0010;
		private const int WmQueryEndSession = 0x0011;
		private const int WmEndSession = 0x0016;
		private const string TaskbarCreatedMessageName = "TaskbarCreated";
		private const string TaskbarWindowClassName = "Shell_TrayWnd";
		private const uint InvalidFileAttributes = uint.MaxValue;
		private const int ErrorFileNotFound = 2;
		private const int ErrorPathNotFound = 3;
		private static readonly TimeSpan PackagedUninstallCheckInterval = TimeSpan.FromSeconds(2);
		private static readonly TimeSpan TrayWakeSettleDelay = TimeSpan.FromSeconds(2);
		private static readonly TimeSpan[] TraySyncRetryDelays =
		[
			TimeSpan.FromSeconds(1),
			TimeSpan.FromSeconds(3),
			TimeSpan.FromSeconds(10),
			TimeSpan.FromSeconds(30)
		];

		private Mutex? _singleInstanceMutex;
		private bool _ownsSingleInstanceMutex;
		private EventWaitHandle? _showWindowEvent;
		private RegisteredWaitHandle? _showWindowWaitHandle;
		private HwndSource? _lifecycleWindowSource;
		private uint _taskbarCreatedMessage;
		private DispatcherTimer? _packagedUninstallWatchTimer;
		private string? _packagedProcessPath;
#if WINDOWS10_0_19041_0_OR_GREATER
		private PackageCatalog? _packageCatalog;
		private string? _currentPackageFullName;
#endif
		private int _exitRequested;
		private ServiceProvider? _serviceProvider;
		private IEapoConfigService? _eapoConfigService;
		private IUpdateService? _updateService;
		private IWindowService? _windowService;
		private TaskbarIcon? _trayIcon;
		private TrayViewModel? _trayViewModel;
		private DrawingIcon? _activeTrayIconTemplate;
		private DrawingIcon? _inactiveTrayIconTemplate;
		private DrawingIcon? _currentTrayIcon;
		private DispatcherTimer? _traySyncRetryTimer;
		private DispatcherTimer? _trayWakeSettleTimer;
		private int _traySyncRetryAttempt;
		private bool _trayIconNeedsSync;
		private bool _trayToolTipNeedsSync;
		private bool _isExiting;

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
			RegisterLifecycleWindow();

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

			_traySyncRetryTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
			_traySyncRetryTimer.Tick += OnTraySyncRetryTimerTick;
			_trayWakeSettleTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
			{
				Interval = TrayWakeSettleDelay
			};
			_trayWakeSettleTimer.Tick += OnTrayWakeSettleTimerTick;
			SystemEvents.PowerModeChanged += OnPowerModeChanged;
			SystemEvents.SessionSwitch += OnSessionSwitch;

			SyncTrayVisuals(syncIcon: true, syncToolTip: true, resetBackoff: true);

			IStartupService startupService = _serviceProvider.GetRequiredService<IStartupService>();
			if (startupService.IsPackaged)
			{
				RegisterPackagedUninstallMonitoring();
			}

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
			_isExiting = true;
			_eapoConfigService?.DisableForShutdown();
			DispatcherUnhandledException -= OnDispatcherUnhandledException;

			if (_packagedUninstallWatchTimer is not null)
			{
				_packagedUninstallWatchTimer.Stop();
				_packagedUninstallWatchTimer.Tick -= OnPackagedUninstallWatchTimerTick;
				_packagedUninstallWatchTimer = null;
			}

#if WINDOWS10_0_19041_0_OR_GREATER
			if (_packageCatalog is not null)
			{
				_packageCatalog.PackageUninstalling -= OnPackageUninstalling;
				_packageCatalog.PackageUpdating -= OnPackageUpdating;
				_packageCatalog = null;
			}
#endif

			if (_lifecycleWindowSource is not null)
			{
				_lifecycleWindowSource.RemoveHook(LifecycleWndProc);
				_lifecycleWindowSource.Dispose();
				_lifecycleWindowSource = null;
			}

			if (_traySyncRetryTimer is not null)
			{
				SystemEvents.PowerModeChanged -= OnPowerModeChanged;
				SystemEvents.SessionSwitch -= OnSessionSwitch;
				_traySyncRetryTimer.Stop();
				_traySyncRetryTimer.Tick -= OnTraySyncRetryTimerTick;
				_traySyncRetryTimer = null;
			}

			if (_trayWakeSettleTimer is not null)
			{
				_trayWakeSettleTimer.Stop();
				_trayWakeSettleTimer.Tick -= OnTrayWakeSettleTimerTick;
				_trayWakeSettleTimer = null;
			}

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

		private void RegisterLifecycleWindow()
		{
			try
			{
				_taskbarCreatedMessage = RegisterWindowMessageW(TaskbarCreatedMessageName);

				HwndSourceParameters parameters = new(LifecycleWindowName)
				{
					Width = 0,
					Height = 0,
					PositionX = 0,
					PositionY = 0,
					WindowStyle = unchecked((int)WsPopup),
					ExtendedWindowStyle = (int)WsExNoActivate
				};

				_lifecycleWindowSource = new HwndSource(parameters);
				_lifecycleWindowSource.AddHook(LifecycleWndProc);
			}
			catch (Exception)
			{
			}
		}

		private nint LifecycleWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
		{
			if (_taskbarCreatedMessage != 0 && unchecked((uint)msg) == _taskbarCreatedMessage)
			{
				QueueFullTraySync(scheduleSettleSync: true);
				return nint.Zero;
			}

			switch (msg)
			{
				case WmQueryEndSession:
					handled = true;
					return 1;

				case WmEndSession:
					if (wParam != nint.Zero)
					{
						handled = true;
						RequestGracefulExit();
					}

					return nint.Zero;

				case WmClose:
					handled = true;
					RequestGracefulExit();
					return nint.Zero;

				default:
					return nint.Zero;
			}
		}

		private void RegisterPackagedUninstallMonitoring()
		{
#if WINDOWS10_0_19041_0_OR_GREATER
			try
			{
				_currentPackageFullName = Package.Current.Id.FullName;
				_packageCatalog = PackageCatalog.OpenForCurrentPackage();
				_packageCatalog.PackageUninstalling += OnPackageUninstalling;
				_packageCatalog.PackageUpdating += OnPackageUpdating;
			}
			catch (Exception)
			{
			}
#endif

			string? processPath = Environment.ProcessPath;
			if (!string.IsNullOrWhiteSpace(processPath) &&
				GetFileAttributesW(processPath) != InvalidFileAttributes)
			{
				_packagedProcessPath = processPath;
				_packagedUninstallWatchTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
				{
					Interval = PackagedUninstallCheckInterval
				};
				_packagedUninstallWatchTimer.Tick += OnPackagedUninstallWatchTimerTick;
				_packagedUninstallWatchTimer.Start();
			}
		}

#if WINDOWS10_0_19041_0_OR_GREATER
		private void OnPackageUninstalling(PackageCatalog sender, PackageUninstallingEventArgs args)
		{
			if (string.Equals(args.Package.Id.FullName, _currentPackageFullName, StringComparison.OrdinalIgnoreCase))
			{
				RequestGracefulExit();
			}
		}

		private void OnPackageUpdating(PackageCatalog sender, PackageUpdatingEventArgs args)
		{
			if (string.Equals(args.SourcePackage.Id.FullName, _currentPackageFullName, StringComparison.OrdinalIgnoreCase))
			{
				RequestGracefulExit();
			}
		}
#endif

		private void OnPackagedUninstallWatchTimerTick(object? sender, EventArgs e)
		{
			if (_isExiting || string.IsNullOrWhiteSpace(_packagedProcessPath))
			{
				return;
			}

			if (GetFileAttributesW(_packagedProcessPath) == InvalidFileAttributes)
			{
				int error = Marshal.GetLastPInvokeError();
				if (error is ErrorFileNotFound or ErrorPathNotFound)
				{
					RequestGracefulExit();
				}
			}
		}

		private void RequestGracefulExit()
		{
			if (_isExiting || Interlocked.Exchange(ref _exitRequested, 1) != 0)
			{
				return;
			}

			_eapoConfigService?.DisableForShutdown();

			if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
			{
				return;
			}

			_ = Dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
			{
				if (_isExiting)
				{
					return;
				}

				if (_windowService is not null)
				{
					_windowService.ExitApplication();
				}
				else
				{
					Shutdown();
				}
			});
		}

		private static void SignalExistingInstance()
		{
			try
			{
				AllowSetForegroundWindow(AsfwAny);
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
			bool syncIcon = e.PropertyName == nameof(TrayViewModel.IsAnyModeActive);
			bool syncToolTip = e.PropertyName == nameof(TrayViewModel.ToolTipText);
			if (!syncIcon && !syncToolTip)
			{
				return;
			}

			if (!Dispatcher.CheckAccess())
			{
				_ = Dispatcher.BeginInvoke(() => SyncTrayVisuals(syncIcon, syncToolTip, resetBackoff: true));
				return;
			}

			SyncTrayVisuals(syncIcon, syncToolTip, resetBackoff: true);
		}

		private void OnUpdateNotificationRequested(object? sender, string latestVersionTag)
		{
			if (_isExiting || _trayIcon is null)
			{
				return;
			}

			try
			{
				_trayIcon.ShowNotification("Update Available!", "Click to open ProperHush.");
			}
			catch (Exception)
			{
			}
		}

		private void OnTrayBalloonTipClicked(object sender, RoutedEventArgs e)
		{
			_windowService?.ShowMainWindow();
		}

		private void SyncTrayVisuals(bool syncIcon, bool syncToolTip, bool resetBackoff)
		{
			if (_isExiting || _trayIcon is null || _trayViewModel is null)
			{
				return;
			}

			if (syncIcon)
			{
				_trayIconNeedsSync = true;
			}

			if (syncToolTip)
			{
				_trayToolTipNeedsSync = true;
			}

			if (resetBackoff)
			{
				_traySyncRetryAttempt = 0;
			}

			if (!IsTaskbarShellAvailable())
			{
				ScheduleTraySyncRetry();
				return;
			}

			bool anyFailed = false;

			if (_trayIconNeedsSync)
			{
				if (TryUpdateTrayIcon(_trayViewModel.IsAnyModeActive))
				{
					_trayIconNeedsSync = false;
				}
				else
				{
					anyFailed = true;
				}
			}

			if (_trayToolTipNeedsSync)
			{
				if (TryUpdateTrayToolTip(_trayViewModel.ToolTipText))
				{
					_trayToolTipNeedsSync = false;
				}
				else
				{
					_trayIconNeedsSync = true;
					anyFailed = true;
				}
			}

			if (!_trayIcon.IsCreated)
			{
				try
				{
					_trayIcon.ForceCreate(enablesEfficiencyMode: false);
				}
				catch (Exception)
				{
					_trayIconNeedsSync = true;
					_trayToolTipNeedsSync = true;
					anyFailed = true;
				}
			}

			if (anyFailed)
			{
				ScheduleTraySyncRetry();
			}
			else
			{
				ResetTraySyncRetry();
			}
		}

		private bool TryUpdateTrayIcon(bool isAnyModeActive)
		{
			if (_trayIcon is null)
			{
				return true;
			}

			DrawingIcon? template = isAnyModeActive ? _activeTrayIconTemplate : _inactiveTrayIconTemplate;
			if (template is null)
			{
				return true;
			}

			DrawingIcon nextIcon = (DrawingIcon)template.Clone();
			try
			{
				_trayIcon.Icon = nextIcon;
				DrawingIcon? previousIcon = _currentTrayIcon;
				_currentTrayIcon = nextIcon;
				previousIcon?.Dispose();
				return true;
			}
			catch (Exception)
			{
				if (ReferenceEquals(_trayIcon.Icon, nextIcon))
				{
					DrawingIcon? previousIcon = _currentTrayIcon;
					_currentTrayIcon = nextIcon;
					previousIcon?.Dispose();
				}
				else
				{
					nextIcon.Dispose();
				}

				return false;
			}
		}

		private bool TryUpdateTrayToolTip(string? toolTipText)
		{
			if (_trayIcon is null)
			{
				return true;
			}

			string targetText = toolTipText ?? string.Empty;
			try
			{
				if (string.Equals(_trayIcon.ToolTipText, targetText, StringComparison.Ordinal))
				{
					_trayIcon.ClearValue(TaskbarIcon.ToolTipTextProperty);
				}

				_trayIcon.ToolTipText = targetText;
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}

		private void ScheduleTraySyncRetry()
		{
			if (_isExiting || _traySyncRetryTimer is null || _traySyncRetryAttempt >= TraySyncRetryDelays.Length)
			{
				return;
			}

			_traySyncRetryTimer.Stop();
			_traySyncRetryTimer.Interval = TraySyncRetryDelays[_traySyncRetryAttempt++];
			_traySyncRetryTimer.Start();
		}

		private void ResetTraySyncRetry()
		{
			_traySyncRetryAttempt = 0;
			_traySyncRetryTimer?.Stop();
		}

		private void OnTraySyncRetryTimerTick(object? sender, EventArgs e)
		{
			_traySyncRetryTimer?.Stop();
			if (_isExiting || (!_trayIconNeedsSync && !_trayToolTipNeedsSync))
			{
				return;
			}

			SyncTrayVisuals(syncIcon: false, syncToolTip: false, resetBackoff: false);
		}

		private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
		{
			if (e.Mode == PowerModes.Resume)
			{
				QueueFullTraySync(scheduleSettleSync: true);
			}
		}

		private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
		{
			if (e.Reason == SessionSwitchReason.SessionUnlock)
			{
				QueueFullTraySync(scheduleSettleSync: true);
			}
		}

		private void OnTrayWakeSettleTimerTick(object? sender, EventArgs e)
		{
			_trayWakeSettleTimer?.Stop();
			if (_isExiting)
			{
				return;
			}

			_trayViewModel?.RefreshState();
			SyncTrayVisuals(syncIcon: true, syncToolTip: true, resetBackoff: true);
		}

		private void QueueFullTraySync(bool scheduleSettleSync = false)
		{
			if (_isExiting)
			{
				return;
			}

			_ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
			{
				if (_isExiting)
				{
					return;
				}

				_trayViewModel?.RefreshState();
				SyncTrayVisuals(syncIcon: true, syncToolTip: true, resetBackoff: true);

				if (scheduleSettleSync && _trayWakeSettleTimer is not null)
				{
					_trayWakeSettleTimer.Stop();
					_trayWakeSettleTimer.Start();
				}
			});
		}

		private static bool IsTaskbarShellAvailable() =>
			FindWindowW(TaskbarWindowClassName, null) != nint.Zero;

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

		[LibraryImport("user32.dll", SetLastError = false)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static partial bool AllowSetForegroundWindow(uint dwProcessId);

		[LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16, SetLastError = false)]
		private static partial nint FindWindowW(string lpClassName, string? lpWindowName);

		[LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
		private static partial uint RegisterWindowMessageW(string lpString);

		[LibraryImport("kernel32.dll", EntryPoint = "GetFileAttributesW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
		private static partial uint GetFileAttributesW(string lpFileName);
	}

}