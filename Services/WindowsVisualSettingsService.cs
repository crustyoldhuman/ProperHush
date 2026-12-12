// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ProperHush.Services;

public sealed partial class WindowsVisualSettingsService : IWindowsVisualSettingsService
{
	public const string AreAnimationsEnabledResourceKey = "AreAnimationsEnabled";
	public const string PopupAnimationModeResourceKey = "PopupAnimationMode";
	public const string WindowOuterBorderBrushResourceKey = "WindowOuterBorderBrush";
	public const string SelectedTabBrushResourceKey = "SelectedTabBrush";
	public const string UnselectedTabBrushResourceKey = "UnselectedTabBrush";
	public const string UnselectedTabHoverBrushResourceKey = "UnselectedTabHoverBrush";
	public const string DevicePopupSurfaceBrushResourceKey = "DevicePopupSurfaceBrush";
	public const string DevicePopupBorderBrushResourceKey = "DevicePopupBorderBrush";
	public const string ErrorBannerBackgroundBrushResourceKey = "ErrorBannerBackgroundBrush";
	public const string UpdateBannerBackgroundBrushResourceKey = "UpdateBannerBackgroundBrush";
	public const string ScheduleToastBackgroundBrushResourceKey = "ScheduleToastBackgroundBrush";
	public const string TrayMenuSurfaceBrushResourceKey = "TrayMenuSurfaceBrush";
	public const string OptionWindowSurfaceBrushResourceKey = "OptionWindowSurfaceBrush";

	private const string PersonalizeRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize";
	private const string EnableTransparencyValueName = "EnableTransparency";

	private const uint SpiGetDropShadow = 0x1024;
	private const uint SpiGetClientAreaAnimation = 0x1042;
	private const int WmSettingChange = 0x001A;
	private const int WmThemeChanged = 0x031A;
	private const int WmDwmColorizationColorChanged = 0x0320;
	private const uint WsPopup = 0x80000000;
	private const uint WsExToolWindow = 0x00000080;
	private const uint WsExNoActivate = 0x08000000;

	public static DropShadowEffect WindowDropShadowEffect { get; } = CreateFrozenWindowShadow();

	private static readonly SolidColorBrush TransparentWindowOuterBorderBrush = CreateFrozenBrush(0xE6, 0x10, 0x10, 0x14);
	private static readonly SolidColorBrush OpaqueWindowOuterBorderBrush = CreateFrozenBrush(0xFF, 0x10, 0x10, 0x14);
	private static readonly SolidColorBrush TransparentSelectedTabBrush = CreateFrozenBrush(0xF2, 0x20, 0x20, 0x20);
	private static readonly SolidColorBrush OpaqueSelectedTabBrush = CreateFrozenBrush(0xFF, 0x20, 0x20, 0x20);
	private static readonly SolidColorBrush TransparentUnselectedTabBrush = CreateFrozenBrush(0xF2, 0x38, 0x38, 0x3E);
	private static readonly SolidColorBrush OpaqueUnselectedTabBrush = CreateFrozenBrush(0xFF, 0x38, 0x38, 0x3E);
	private static readonly SolidColorBrush TransparentUnselectedTabHoverBrush = CreateFrozenBrush(0xF2, 0x46, 0x46, 0x4E);
	private static readonly SolidColorBrush OpaqueUnselectedTabHoverBrush = CreateFrozenBrush(0xFF, 0x46, 0x46, 0x4E);
	private static readonly SolidColorBrush TransparentDevicePopupSurfaceBrush = CreateFrozenBrush(0xF2, 0x28, 0x28, 0x2E);
	private static readonly SolidColorBrush OpaqueDevicePopupSurfaceBrush = CreateFrozenBrush(0xFF, 0x28, 0x28, 0x2E);
	private static readonly SolidColorBrush TransparentDevicePopupBorderBrush = CreateFrozenBrush(0xCC, 0x10, 0x10, 0x14);
	private static readonly SolidColorBrush OpaqueDevicePopupBorderBrush = CreateFrozenBrush(0xFF, 0x10, 0x10, 0x14);
	private static readonly SolidColorBrush TransparentErrorBannerBackgroundBrush = CreateFrozenBrush(0xCC, 0x3B, 0x18, 0x1A);
	private static readonly SolidColorBrush OpaqueErrorBannerBackgroundBrush = CreateFrozenBrush(0xFF, 0x3B, 0x18, 0x1A);
	private static readonly SolidColorBrush TransparentUpdateBannerBackgroundBrush = CreateFrozenBrush(0xD9, 0x16, 0x16, 0x1B);
	private static readonly SolidColorBrush OpaqueUpdateBannerBackgroundBrush = CreateFrozenBrush(0xFF, 0x16, 0x16, 0x1B);
	private static readonly SolidColorBrush TransparentScheduleToastBackgroundBrush = CreateFrozenBrush(0xF2, 0x3B, 0x18, 0x1A);
	private static readonly SolidColorBrush OpaqueScheduleToastBackgroundBrush = CreateFrozenBrush(0xFF, 0x3B, 0x18, 0x1A);
	private static readonly SolidColorBrush TransparentTrayMenuSurfaceBrush = CreateFrozenBrush(0xDC, 0x20, 0x20, 0x20);
	private static readonly SolidColorBrush OpaqueTrayMenuSurfaceBrush = CreateFrozenBrush(0xFF, 0x20, 0x20, 0x20);
	private static readonly SolidColorBrush TransparentOptionWindowSurfaceBrush = CreateFrozenBrush(0xF2, 0x20, 0x20, 0x20);
	private static readonly SolidColorBrush OpaqueOptionWindowSurfaceBrush = CreateFrozenBrush(0xFF, 0x20, 0x20, 0x20);

	private Dispatcher? _dispatcher;
	private HwndSource? _messageWindow;
	private bool _isListening;
	private bool _isDisposed;
	private int _refreshQueued;

	public bool IsTransparencyEnabled { get; private set; } = true;

	public bool IsAnimationsEnabled { get; private set; } = true;

	public bool IsWindowShadowEnabled { get; private set; } = true;

	public event PropertyChangedEventHandler? PropertyChanged;

	public event EventHandler? SettingsChanged;

	public void StartListening()
	{
		if (_isListening || _isDisposed)
		{
			return;
		}

		_isListening = true;
		_dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

		CreateMessageWindow();
		SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
		SystemParameters.StaticPropertyChanged += OnSystemParametersStaticPropertyChanged;

		RefreshInternal(forceApplyResources: true);
	}

	public void Refresh()
	{
		if (_isDisposed)
		{
			return;
		}

		if (_dispatcher is not null && !_dispatcher.CheckAccess())
		{
			QueueRefresh();
			return;
		}

		RefreshInternal(forceApplyResources: false);
	}

	public void Dispose()
	{
		if (_isDisposed)
		{
			return;
		}

		_isDisposed = true;
		if (_isListening)
		{
			SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
			SystemParameters.StaticPropertyChanged -= OnSystemParametersStaticPropertyChanged;
			_isListening = false;
		}

		HwndSource? messageWindow = _messageWindow;
		_messageWindow = null;
		if (messageWindow is not null)
		{
			if (_dispatcher is not null && !_dispatcher.CheckAccess())
			{
				_dispatcher.BeginInvoke(() =>
				{
					messageWindow.RemoveHook(WndProc);
					messageWindow.Dispose();
				});
			}
			else
			{
				messageWindow.RemoveHook(WndProc);
				messageWindow.Dispose();
			}
		}
	}

	private void CreateMessageWindow()
	{
		HwndSourceParameters parameters = new("ProperHushVisualSettingsListener")
		{
			Width = 0,
			Height = 0,
			PositionX = 0,
			PositionY = 0,
			WindowStyle = unchecked((int)WsPopup),
			ExtendedWindowStyle = unchecked((int)(WsExToolWindow | WsExNoActivate)),
			ParentWindow = nint.Zero
		};

		_messageWindow = new HwndSource(parameters);
		_messageWindow.AddHook(WndProc);
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg is WmSettingChange or WmThemeChanged or WmDwmColorizationColorChanged)
		{
			QueueRefresh();
		}

		return nint.Zero;
	}

	private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
	{
		QueueRefresh();
	}

	private void OnSystemParametersStaticPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(SystemParameters.ClientAreaAnimation) or nameof(SystemParameters.DropShadow))
		{
			QueueRefresh();
		}
	}

	private void QueueRefresh()
	{
		if (_isDisposed || _dispatcher is null)
		{
			return;
		}

		if (Interlocked.Exchange(ref _refreshQueued, 1) != 0)
		{
			return;
		}

		_dispatcher.BeginInvoke(DispatcherPriority.Normal, ExecuteQueuedRefresh);
	}

	private void ExecuteQueuedRefresh()
	{
		Interlocked.Exchange(ref _refreshQueued, 0);
		if (_isDisposed)
		{
			return;
		}

		RefreshInternal(forceApplyResources: false);
	}

	private void RefreshInternal(bool forceApplyResources)
	{
		bool transparencyEnabled = ReadTransparencyEnabled();
		bool animationsEnabled = ReadAnimationsEnabled();
		bool windowShadowEnabled = ReadWindowShadowEnabled();

		bool transparencyChanged = transparencyEnabled != IsTransparencyEnabled;
		bool animationsChanged = animationsEnabled != IsAnimationsEnabled;
		bool shadowChanged = windowShadowEnabled != IsWindowShadowEnabled;

		IsTransparencyEnabled = transparencyEnabled;
		IsAnimationsEnabled = animationsEnabled;
		IsWindowShadowEnabled = windowShadowEnabled;

		if (forceApplyResources || transparencyChanged || animationsChanged)
		{
			ApplyApplicationResources(
				applyTransparency: forceApplyResources || transparencyChanged,
				applyAnimations: forceApplyResources || animationsChanged);
		}

		if (transparencyChanged)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTransparencyEnabled)));
		}

		if (animationsChanged)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAnimationsEnabled)));
		}

		if (shadowChanged)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsWindowShadowEnabled)));
		}

		if (transparencyChanged || animationsChanged || shadowChanged)
		{
			SettingsChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private void ApplyApplicationResources(bool applyTransparency, bool applyAnimations)
	{
		ResourceDictionary? resources = Application.Current?.Resources;
		if (resources is null)
		{
			return;
		}

		if (applyTransparency)
		{
			bool transparent = IsTransparencyEnabled;
			resources[WindowOuterBorderBrushResourceKey] = transparent ? TransparentWindowOuterBorderBrush : OpaqueWindowOuterBorderBrush;
			resources[SelectedTabBrushResourceKey] = transparent ? TransparentSelectedTabBrush : OpaqueSelectedTabBrush;
			resources[UnselectedTabBrushResourceKey] = transparent ? TransparentUnselectedTabBrush : OpaqueUnselectedTabBrush;
			resources[UnselectedTabHoverBrushResourceKey] = transparent ? TransparentUnselectedTabHoverBrush : OpaqueUnselectedTabHoverBrush;
			resources[DevicePopupSurfaceBrushResourceKey] = transparent ? TransparentDevicePopupSurfaceBrush : OpaqueDevicePopupSurfaceBrush;
			resources[DevicePopupBorderBrushResourceKey] = transparent ? TransparentDevicePopupBorderBrush : OpaqueDevicePopupBorderBrush;
			resources[ErrorBannerBackgroundBrushResourceKey] = transparent ? TransparentErrorBannerBackgroundBrush : OpaqueErrorBannerBackgroundBrush;
			resources[UpdateBannerBackgroundBrushResourceKey] = transparent ? TransparentUpdateBannerBackgroundBrush : OpaqueUpdateBannerBackgroundBrush;
			resources[ScheduleToastBackgroundBrushResourceKey] = transparent ? TransparentScheduleToastBackgroundBrush : OpaqueScheduleToastBackgroundBrush;
			resources[TrayMenuSurfaceBrushResourceKey] = transparent ? TransparentTrayMenuSurfaceBrush : OpaqueTrayMenuSurfaceBrush;
			resources[OptionWindowSurfaceBrushResourceKey] = transparent ? TransparentOptionWindowSurfaceBrush : OpaqueOptionWindowSurfaceBrush;
		}

		if (applyAnimations)
		{
			resources[AreAnimationsEnabledResourceKey] = IsAnimationsEnabled;
			resources[PopupAnimationModeResourceKey] = IsAnimationsEnabled ? PopupAnimation.Fade : PopupAnimation.None;
		}
	}

	private static bool ReadTransparencyEnabled()
	{
		try
		{
			using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath, writable: false);
			if (key?.GetValue(EnableTransparencyValueName) is int value)
			{
				return value != 0;
			}
		}
		catch (Exception)
		{
		}

		return true;
	}

	private static bool ReadAnimationsEnabled()
	{
		if (SystemParametersInfoW(SpiGetClientAreaAnimation, 0, out int enabled, 0))
		{
			return enabled != 0;
		}

		return SystemParameters.ClientAreaAnimation;
	}

	private static bool ReadWindowShadowEnabled()
	{
		if (SystemParametersInfoW(SpiGetDropShadow, 0, out int enabled, 0))
		{
			return enabled != 0;
		}

		return SystemParameters.DropShadow;
	}

	private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
	{
		SolidColorBrush brush = new(Color.FromArgb(a, r, g, b));
		brush.Freeze();
		return brush;
	}

	private static DropShadowEffect CreateFrozenWindowShadow()
	{
		DropShadowEffect effect = new()
		{
			BlurRadius = 20,
			ShadowDepth = 0,
			Opacity = 0.55,
			Color = Colors.Black
		};
		effect.Freeze();
		return effect;
	}

	[LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SystemParametersInfoW(uint uiAction, uint uiParam, out int pvParam, uint fWinIni);
}