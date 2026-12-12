// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ProperHush.Views;

namespace ProperHush.Services;

public sealed partial class WindowService(
	Func<MainWindow> mainWindowFactory,
	Func<TrayMenu> trayMenuFactory,
	Func<OptionWindow> optionWindowFactory,
	IEapoConfigService eapoConfigService) : IWindowService, IDisposable
{
	private const int DeactivateReopenSuppressMs = 350;
	private const int StartupTrayRectMaxAttempts = 6;
	private const int StartupTrayRectRetryDelayMs = 35;
	private const int ShadowMarginDip = 20;
	private const int TaskbarGapDip = 12;
	private const int SOk = 0;
	private const int MdtEffectiveDpi = 0;
	private const uint MonitorDefaultToPrimary = 1;
	private const uint MonitorDefaultToNearest = 2;
	private const uint AbmGetTaskbarPos = 0x00000005;
	private const uint AbeLeft = 0;
	private const uint AbeTop = 1;
	private const uint AbeRight = 2;
	private const uint AbeBottom = 3;
	private const uint WsPopup = 0x80000000;
	private const uint WsExToolWindow = 0x00000080;
	private const uint WsExNoActivate = 0x08000000;
	private const uint SwpNoSize = 0x0001;
	private const uint SwpNoZOrder = 0x0004;
	private const uint SwpNoActivate = 0x0010;
	private const int WhMouseLl = 14;
	private const int WmLButtonDown = 0x0201;
	private const int WmRButtonDown = 0x0204;
	private const int WmMButtonDown = 0x0207;
	private const int WmXButtonDown = 0x020B;

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate nint LowLevelMouseProc(int nCode, nint wParam, nint lParam);

	private MainWindow? _mainWindow;
	private TrayMenu? _trayMenuWindow;
	private OptionWindow? _optionWindow;
	private HwndSource? _popupOwnerSource;
	private Guid _trayIconGuid;
	private CancellationTokenSource? _startupShowCts;
	private bool _isExiting;
	private bool _isMainModalDialogOpen;
	private int _transitionVersion;
	private long _lastMainDeactivatedTick;
	private long _lastTrayMenuDeactivatedTick;
	private PopupPlacement _lastMainPlacement;
	private PopupPlacement _lastTrayMenuPlacement;
	private LowLevelMouseProc? _mouseHookProc;
	private nint _mouseHookProcPtr;
	private nint _mouseHookHandle;
	private ITrayPopupWindow? _inactiveMonitoredPopup;
	private nint _inactiveMonitoredHwnd;
	private PopupPlacement _inactiveMonitoredPlacement;
	private bool _inactiveDismissQueued;

	public void SetTrayIconGuid(Guid trayIconGuid)
	{
		_trayIconGuid = trayIconGuid;
	}

	public string? BrowseForFolder(string title, string? initialDirectory = null)
	{
		OpenFolderDialog dialog = new()
		{
			Title = title,
			Multiselect = false
		};

		if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
		{
			dialog.InitialDirectory = initialDirectory;
		}

		_isMainModalDialogOpen = true;
		StopInactiveDismissMonitor();
		try
		{
			bool? result = _mainWindow is not null && _mainWindow.IsVisible
				? dialog.ShowDialog(_mainWindow)
				: dialog.ShowDialog();

			return result == true ? dialog.FolderName : null;
		}
		finally
		{
			_isMainModalDialogOpen = false;
			if (_mainWindow is not null && _mainWindow.IsEffectivelyVisible && !_isExiting)
			{
				nint hwnd = new WindowInteropHelper(_mainWindow).Handle;
				if (hwnd != nint.Zero)
				{
					SetForegroundWindow(hwnd);
				}

				_mainWindow.Activate();
				UpdateInactiveDismissMonitor(_mainWindow, _lastMainPlacement);
			}
		}
	}

	public void ShowMainWindow()
	{
		CancelPendingStartupShow();

		if (TryGetVisibleTrayIconCenter(out _))
		{
			ShowMainWindowInternal(anchorToCursor: false, overrideCursorPoint: null);
			return;
		}

		_ = ShowMainWindowAfterTrayLayoutAsync();
	}

	public void ToggleMainWindow()
	{
		CancelPendingStartupShow();

		if (_mainWindow is not null && _mainWindow.IsEffectivelyVisible)
		{
			StopInactiveDismissMonitorIfTarget(_mainWindow);
			_transitionVersion++;
			_ = _mainWindow.BeginSlideOutAsync(_lastMainPlacement);
			return;
		}

		if (Environment.TickCount64 - _lastMainDeactivatedTick < DeactivateReopenSuppressMs)
		{
			return;
		}

		POINT? clickPoint = GetCursorPos(out POINT pt) ? pt : null;
		_ = ShowMainWindowAfterClosingTrayMenuAsync(clickPoint);
	}

	public void ToggleTrayMenu()
	{
		CancelPendingStartupShow();

		if (_trayMenuWindow is not null && _trayMenuWindow.IsEffectivelyVisible)
		{
			StopInactiveDismissMonitorIfTarget(_trayMenuWindow);
			_transitionVersion++;
			_ = _trayMenuWindow.BeginSlideOutAsync(_lastTrayMenuPlacement);
			return;
		}

		if (Environment.TickCount64 - _lastTrayMenuDeactivatedTick < DeactivateReopenSuppressMs)
		{
			return;
		}

		POINT? clickPoint = GetCursorPos(out POINT pt) ? pt : null;
		_ = ShowTrayMenuAfterClosingMainWindowAsync(clickPoint);
	}

	public void ShowOptionWindow()
	{
		CancelPendingStartupShow();

		if (_trayMenuWindow is not null && _trayMenuWindow.IsEffectivelyVisible)
		{
			StopInactiveDismissMonitorIfTarget(_trayMenuWindow);
			_transitionVersion++;
			_ = _trayMenuWindow.BeginSlideOutAsync(_lastTrayMenuPlacement);
		}

		bool isNewWindow = _optionWindow is null;
		nint targetMonitor = nint.Zero;
		if (isNewWindow)
		{
			targetMonitor = GetCursorPos(out POINT cursorPoint)
				? MonitorFromPoint(cursorPoint, MonitorDefaultToNearest)
				: MonitorFromWindow(nint.Zero, MonitorDefaultToPrimary);
			_optionWindow = optionWindowFactory();
			_optionWindow.Closed += OnOptionWindowClosed;
			PositionWindowCenteredOnMonitor(_optionWindow, targetMonitor);
		}
		else
		{
			_optionWindow!.CancelCloseAndFadeIn();
		}

		if (!_optionWindow.IsVisible)
		{
			_optionWindow.Show();
			if (isNewWindow)
			{
				_optionWindow.UpdateLayout();
				PositionWindowCenteredOnMonitor(_optionWindow, targetMonitor);
			}
		}

		if (_optionWindow.WindowState == WindowState.Minimized)
		{
			_optionWindow.WindowState = WindowState.Normal;
		}

		nint hwnd = new WindowInteropHelper(_optionWindow).Handle;
		if (hwnd != nint.Zero)
		{
			SetForegroundWindow(hwnd);
		}

		_optionWindow.Activate();
	}

	public void ExitApplication()
	{
		if (_isExiting)
		{
			return;
		}

		_isExiting = true;
		_transitionVersion++;
		CancelPendingStartupShow();
		StopInactiveDismissMonitor();
		eapoConfigService.DisableForShutdown();

		if (_optionWindow is not null)
		{
			_optionWindow.Closed -= OnOptionWindowClosed;
			_optionWindow.AllowImmediateClose = true;
			_optionWindow.Close();
			_optionWindow = null;
		}

		if (_trayMenuWindow is not null)
		{
			_trayMenuWindow.Deactivated -= OnTrayMenuDeactivated;
			_trayMenuWindow.Activated -= OnPopupActivated;
			_trayMenuWindow.IsVisibleChanged -= OnPopupIsVisibleChanged;
			_trayMenuWindow.DpiChanged -= OnTrayMenuDpiChanged;
			_trayMenuWindow.AllowClose = true;
			_trayMenuWindow.Close();
		}

		if (_mainWindow is not null)
		{
			_mainWindow.Deactivated -= OnMainWindowDeactivated;
			_mainWindow.Activated -= OnPopupActivated;
			_mainWindow.IsVisibleChanged -= OnPopupIsVisibleChanged;
			_mainWindow.DpiChanged -= OnMainWindowDpiChanged;
			_mainWindow.AllowClose = true;
			_mainWindow.Close();
		}

		Application.Current.Shutdown();
	}

	public void Dispose()
	{
		StopInactiveDismissMonitor();
		_popupOwnerSource?.Dispose();
		_popupOwnerSource = null;
	}

	private nint EnsurePopupOwnerHandle()
	{
		if (_popupOwnerSource is not null && !_popupOwnerSource.IsDisposed)
		{
			return _popupOwnerSource.Handle;
		}

		HwndSourceParameters parameters = new("ProperHushPopupOwner")
		{
			Width = 0,
			Height = 0,
			PositionX = 0,
			PositionY = 0,
			WindowStyle = unchecked((int)WsPopup),
			ExtendedWindowStyle = (int)(WsExToolWindow | WsExNoActivate)
		};

		_popupOwnerSource = new HwndSource(parameters);
		return _popupOwnerSource.Handle;
	}

	private async Task ShowMainWindowAfterTrayLayoutAsync()
	{
		CancellationTokenSource cts = new();
		_startupShowCts = cts;

		try
		{
			for (int attempt = 0; attempt < StartupTrayRectMaxAttempts; attempt++)
			{
				await Task.Delay(StartupTrayRectRetryDelayMs, cts.Token);
				if (TryGetVisibleTrayIconCenter(out _))
				{
					break;
				}
			}

			if (!cts.IsCancellationRequested && !_isExiting)
			{
				ShowMainWindowInternal(anchorToCursor: false, overrideCursorPoint: null);
			}
		}
		catch (OperationCanceledException)
		{
		}
		finally
		{
			if (ReferenceEquals(_startupShowCts, cts))
			{
				_startupShowCts = null;
			}

			cts.Dispose();
		}
	}

	private async Task ShowMainWindowAfterClosingTrayMenuAsync(POINT? clickPoint)
	{
		int version = ++_transitionVersion;

		if (_trayMenuWindow is not null)
		{
			if (_trayMenuWindow.IsEffectivelyVisible)
			{
				StopInactiveDismissMonitorIfTarget(_trayMenuWindow);
				await _trayMenuWindow.BeginSlideOutAsync(_lastTrayMenuPlacement);
			}
			else if (!_trayMenuWindow.ActiveSlideOutTask.IsCompleted)
			{
				await _trayMenuWindow.ActiveSlideOutTask;
			}
		}

		if (version != _transitionVersion || _isExiting)
		{
			return;
		}

		ShowMainWindowInternal(anchorToCursor: true, overrideCursorPoint: clickPoint);
	}

	private async Task ShowTrayMenuAfterClosingMainWindowAsync(POINT? clickPoint)
	{
		int version = ++_transitionVersion;

		if (_mainWindow is not null)
		{
			if (_mainWindow.IsEffectivelyVisible)
			{
				StopInactiveDismissMonitorIfTarget(_mainWindow);
				await _mainWindow.BeginSlideOutAsync(_lastMainPlacement);
			}
			else if (!_mainWindow.ActiveSlideOutTask.IsCompleted)
			{
				await _mainWindow.ActiveSlideOutTask;
			}
		}

		if (version != _transitionVersion || _isExiting)
		{
			return;
		}

		ShowTrayMenuInternal(anchorToCursor: true, overrideCursorPoint: clickPoint);
	}

	private void CancelPendingStartupShow()
	{
		CancellationTokenSource? cts = _startupShowCts;
		_startupShowCts = null;
		cts?.Cancel();
	}

	private void ShowMainWindowInternal(bool anchorToCursor, POINT? overrideCursorPoint)
	{
		if (_mainWindow is null)
		{
			_mainWindow = mainWindowFactory();
			new WindowInteropHelper(_mainWindow).Owner = EnsurePopupOwnerHandle();
			_mainWindow.Deactivated += OnMainWindowDeactivated;
			_mainWindow.Activated += OnPopupActivated;
			_mainWindow.IsVisibleChanged += OnPopupIsVisibleChanged;
			_mainWindow.DpiChanged += OnMainWindowDpiChanged;
		}

		_lastMainPlacement = ShowPopupInternal(_mainWindow, anchorToCursor, overrideCursorPoint);
	}

	private void ShowTrayMenuInternal(bool anchorToCursor, POINT? overrideCursorPoint)
	{
		if (_trayMenuWindow is null)
		{
			_trayMenuWindow = trayMenuFactory();
			new WindowInteropHelper(_trayMenuWindow).Owner = EnsurePopupOwnerHandle();
			_trayMenuWindow.Deactivated += OnTrayMenuDeactivated;
			_trayMenuWindow.Activated += OnPopupActivated;
			_trayMenuWindow.IsVisibleChanged += OnPopupIsVisibleChanged;
			_trayMenuWindow.DpiChanged += OnTrayMenuDpiChanged;
		}

		_lastTrayMenuPlacement = ShowPopupInternal(_trayMenuWindow, anchorToCursor, overrideCursorPoint);
	}

	private PopupPlacement ShowPopupInternal(ITrayPopupWindow popup, bool anchorToCursor, POINT? overrideCursorPoint)
	{
		Window window = popup.Window;
		bool wasHidden = !window.IsVisible;
		PopupPlacement placement = ComputePlacement(popup, anchorToCursor, overrideCursorPoint);

		if (wasHidden)
		{
			popup.PrepareSlideIn(placement);
			window.Show();
			window.InvalidateMeasure();
			window.UpdateLayout();
			placement = ComputePlacement(popup, anchorToCursor, overrideCursorPoint);
			popup.PrepareSlideIn(placement);
		}

		if (window.WindowState == WindowState.Minimized)
		{
			window.WindowState = WindowState.Normal;
		}

		nint hwnd = new WindowInteropHelper(window).Handle;
		if (hwnd != nint.Zero)
		{
			SetForegroundWindow(hwnd);
		}

		window.Activate();
		popup.BeginSlideIn(placement);
		UpdateInactiveDismissMonitor(popup, placement);

		return placement;
	}

	private void OnMainWindowDeactivated(object? sender, EventArgs e)
	{
		if (_isMainModalDialogOpen)
		{
			return;
		}

		if (_mainWindow is not null && _mainWindow.IsEffectivelyVisible && !_mainWindow.AllowClose)
		{
			StopInactiveDismissMonitorIfTarget(_mainWindow);
			_lastMainDeactivatedTick = Environment.TickCount64;
			_ = _mainWindow.BeginSlideOutAsync(_lastMainPlacement);
		}
	}

	private void OnTrayMenuDeactivated(object? sender, EventArgs e)
	{
		if (_trayMenuWindow is not null && _trayMenuWindow.IsEffectivelyVisible && !_trayMenuWindow.AllowClose)
		{
			StopInactiveDismissMonitorIfTarget(_trayMenuWindow);
			_lastTrayMenuDeactivatedTick = Environment.TickCount64;
			_ = _trayMenuWindow.BeginSlideOutAsync(_lastTrayMenuPlacement);
		}
	}

	private void OnPopupActivated(object? sender, EventArgs e)
	{
		if (_inactiveMonitoredPopup is not null && ReferenceEquals(sender, _inactiveMonitoredPopup.Window))
		{
			StopInactiveDismissMonitor();
		}
	}

	private void OnPopupIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		if (e.NewValue is false && _inactiveMonitoredPopup is not null && ReferenceEquals(sender, _inactiveMonitoredPopup.Window))
		{
			StopInactiveDismissMonitor();
		}
	}

	private void UpdateInactiveDismissMonitor(ITrayPopupWindow popup, PopupPlacement placement)
	{
		StopInactiveDismissMonitor();

		if (_isExiting || !popup.IsEffectivelyVisible)
		{
			return;
		}

		Window window = popup.Window;
		nint hwnd = new WindowInteropHelper(window).Handle;
		if (hwnd == nint.Zero || (window.IsActive && GetForegroundWindow() == hwnd))
		{
			return;
		}

		_mouseHookProc ??= OnLowLevelMouseProc;
		if (_mouseHookProcPtr == nint.Zero)
		{
			_mouseHookProcPtr = Marshal.GetFunctionPointerForDelegate(_mouseHookProc);
		}

		nint moduleHandle = GetModuleHandleW(nint.Zero);
		nint hookHandle = SetWindowsHookExW(WhMouseLl, _mouseHookProcPtr, moduleHandle, 0);
		if (hookHandle == nint.Zero)
		{
			return;
		}

		_mouseHookHandle = hookHandle;
		_inactiveMonitoredPopup = popup;
		_inactiveMonitoredHwnd = hwnd;
		_inactiveMonitoredPlacement = placement;
		_inactiveDismissQueued = false;
	}

	private void StopInactiveDismissMonitorIfTarget(ITrayPopupWindow popup)
	{
		if (ReferenceEquals(_inactiveMonitoredPopup, popup))
		{
			StopInactiveDismissMonitor();
		}
	}

	private void StopInactiveDismissMonitor()
	{
		nint hookHandle = _mouseHookHandle;
		_mouseHookHandle = nint.Zero;
		_inactiveMonitoredPopup = null;
		_inactiveMonitoredHwnd = nint.Zero;
		_inactiveDismissQueued = false;

		if (hookHandle != nint.Zero)
		{
			UnhookWindowsHookEx(hookHandle);
		}
	}

	private unsafe nint OnLowLevelMouseProc(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0 && !_inactiveDismissQueued && IsMouseDownMessage(wParam))
		{
			ITrayPopupWindow? popup = _inactiveMonitoredPopup;
			nint hwnd = _inactiveMonitoredHwnd;
			if (popup is not null && hwnd != nint.Zero && lParam != nint.Zero)
			{
				POINT clickPoint = ((MSLLHOOKSTRUCT*)lParam)->pt;
				if (!IsPointInsidePopupCard(hwnd, _inactiveMonitoredPlacement, clickPoint))
				{
					_inactiveDismissQueued = true;
					Application.Current?.Dispatcher.BeginInvoke(
						DispatcherPriority.Send,
						() => DismissInactivePopup(popup));
				}
			}
		}

		return CallNextHookEx(_mouseHookHandle, nCode, wParam, lParam);
	}

	private void DismissInactivePopup(ITrayPopupWindow popup)
	{
		StopInactiveDismissMonitor();

		if (_isExiting || !popup.IsEffectivelyVisible || popup.AllowClose)
		{
			return;
		}

		if (ReferenceEquals(popup, _mainWindow))
		{
			if (_isMainModalDialogOpen)
			{
				return;
			}

			_lastMainDeactivatedTick = Environment.TickCount64;
			_ = _mainWindow.BeginSlideOutAsync(_lastMainPlacement);
		}
		else if (ReferenceEquals(popup, _trayMenuWindow))
		{
			_lastTrayMenuDeactivatedTick = Environment.TickCount64;
			_ = _trayMenuWindow.BeginSlideOutAsync(_lastTrayMenuPlacement);
		}
	}

	private static bool IsMouseDownMessage(nint wParam)
	{
		int message = (int)wParam;
		return message is WmLButtonDown or WmRButtonDown or WmMButtonDown or WmXButtonDown;
	}

	private static bool IsPointInsidePopupCard(nint hwnd, PopupPlacement placement, POINT point)
	{
		if (!GetWindowRect(hwnd, out RECT rect))
		{
			return false;
		}

		int shadowInsetX = (int)Math.Round(ShadowMarginDip * placement.DpiScaleX);
		int shadowInsetY = (int)Math.Round(ShadowMarginDip * placement.DpiScaleY);
		int cardLeft = rect.Left + shadowInsetX;
		int cardTop = rect.Top + shadowInsetY;
		int cardRight = rect.Right - shadowInsetX;
		int cardBottom = rect.Bottom - shadowInsetY;

		return point.X >= cardLeft && point.X < cardRight &&
			   point.Y >= cardTop && point.Y < cardBottom;
	}

	private void OnMainWindowDpiChanged(object sender, DpiChangedEventArgs e)
	{
		if (_mainWindow is not null && _mainWindow.IsEffectivelyVisible && !_isExiting)
		{
			_mainWindow.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
			{
				if (_mainWindow is null || !_mainWindow.IsEffectivelyVisible || _isExiting)
				{
					return;
				}

				_mainWindow.UpdateLayout();
				_lastMainPlacement = ComputePlacement(_mainWindow, anchorToCursor: false, overrideCursorPoint: null);
				_mainWindow.UpdatePlacement(_lastMainPlacement);
				if (ReferenceEquals(_inactiveMonitoredPopup, _mainWindow))
				{
					_inactiveMonitoredPlacement = _lastMainPlacement;
				}
			});
		}
	}

	private void OnTrayMenuDpiChanged(object sender, DpiChangedEventArgs e)
	{
		if (_trayMenuWindow is not null && _trayMenuWindow.IsEffectivelyVisible && !_isExiting)
		{
			_trayMenuWindow.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
			{
				if (_trayMenuWindow is null || !_trayMenuWindow.IsEffectivelyVisible || _isExiting)
				{
					return;
				}

				_trayMenuWindow.InvalidateMeasure();
				_trayMenuWindow.UpdateLayout();
				_lastTrayMenuPlacement = ComputePlacement(_trayMenuWindow, anchorToCursor: false, overrideCursorPoint: null);
				_trayMenuWindow.UpdatePlacement(_lastTrayMenuPlacement);
				if (ReferenceEquals(_inactiveMonitoredPopup, _trayMenuWindow))
				{
					_inactiveMonitoredPlacement = _lastTrayMenuPlacement;
				}
			});
		}
	}

	private void OnOptionWindowClosed(object? sender, EventArgs e)
	{
		_optionWindow?.Closed -= OnOptionWindowClosed;
		_optionWindow = null;
	}

	private static void PositionWindowCenteredOnMonitor(Window window, nint monitor)
	{
		if (monitor == nint.Zero)
		{
			monitor = MonitorFromWindow(nint.Zero, MonitorDefaultToPrimary);
		}

		MONITORINFO monitorInfo = new() { cbSize = Marshal.SizeOf<MONITORINFO>() };
		if (!GetMonitorInfoW(monitor, ref monitorInfo))
		{
			return;
		}

		RECT work = monitorInfo.rcWork;
		WindowInteropHelper interopHelper = new(window);
		nint hwnd = interopHelper.Handle;
		if (hwnd == nint.Zero)
		{
			hwnd = interopHelper.EnsureHandle();
		}

		if (hwnd == nint.Zero)
		{
			return;
		}

		if (GetDpiForMonitor(monitor, MdtEffectiveDpi, out uint monitorDpiX, out _) == SOk && monitorDpiX > 0)
		{
			uint currentDpi = GetDpiForWindow(hwnd);
			if (currentDpi != 0 && currentDpi != monitorDpiX)
			{
				SetWindowPos(hwnd, nint.Zero, work.Left, work.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
			}
		}

		if (!GetWindowRect(hwnd, out RECT rect))
		{
			return;
		}

		int windowWidth = rect.Right - rect.Left;
		int windowHeight = rect.Bottom - rect.Top;
		int workWidth = work.Right - work.Left;
		int workHeight = work.Bottom - work.Top;
		int targetX = work.Left + Math.Max(0, (workWidth - windowWidth) / 2);
		int targetY = work.Top + Math.Max(0, (workHeight - windowHeight) / 2);

		SetWindowPos(hwnd, nint.Zero, targetX, targetY, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);

		if (GetWindowRect(hwnd, out RECT actualRect) &&
			(actualRect.Left != targetX || actualRect.Top != targetY))
		{
			int actualWidth = actualRect.Right - actualRect.Left;
			int actualHeight = actualRect.Bottom - actualRect.Top;
			int adjustedX = work.Left + Math.Max(0, (workWidth - actualWidth) / 2);
			int adjustedY = work.Top + Math.Max(0, (workHeight - actualHeight) / 2);
			SetWindowPos(hwnd, nint.Zero, adjustedX, adjustedY, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
		}
	}

	private PopupPlacement ComputePlacement(ITrayPopupWindow popup, bool anchorToCursor, POINT? overrideCursorPoint)
	{
		Window window = popup.Window;
		Size expectedSize = popup.GetExpectedSize();
		double widthDip = expectedSize.Width;
		double heightDip = expectedSize.Height;

		bool hasAnchor = TryGetVisibleTrayIconCenter(out POINT anchorPoint);
		if (!hasAnchor && anchorToCursor)
		{
			if (overrideCursorPoint.HasValue)
			{
				anchorPoint = overrideCursorPoint.Value;
				hasAnchor = true;
			}
			else
			{
				hasAnchor = GetCursorPos(out anchorPoint);
			}
		}

		nint monitor = hasAnchor
			? MonitorFromPoint(anchorPoint, MonitorDefaultToNearest)
			: MonitorFromWindow(nint.Zero, MonitorDefaultToPrimary);

		DpiScale fallbackDpi = VisualTreeHelper.GetDpi(window);
		double dpiScaleX = fallbackDpi.DpiScaleX;
		double dpiScaleY = fallbackDpi.DpiScaleY;
		if (monitor != nint.Zero && GetDpiForMonitor(monitor, MdtEffectiveDpi, out uint monitorDpiX, out uint monitorDpiY) == SOk &&
			monitorDpiX > 0 && monitorDpiY > 0)
		{
			dpiScaleX = monitorDpiX / 96.0;
			dpiScaleY = monitorDpiY / 96.0;
		}

		double clipInsetDip = Math.Max(0, ShadowMarginDip - TaskbarGapDip);
		int expectedWidthPx = (int)Math.Round(widthDip * dpiScaleX);
		int expectedHeightPx = (int)Math.Round(heightDip * dpiScaleY);
		int winWidthPx = expectedWidthPx;
		int winHeightPx = expectedHeightPx;
		nint hwnd = new WindowInteropHelper(window).Handle;
		if (window.IsVisible &&
			window.SizeToContent != SizeToContent.Manual &&
			hwnd != nint.Zero &&
			GetDpiForWindow(hwnd) == (uint)Math.Round(dpiScaleX * 96.0) &&
			GetWindowRect(hwnd, out RECT windowRect) &&
			windowRect.Right > windowRect.Left &&
			windowRect.Bottom > windowRect.Top)
		{
			int rectWidthPx = windowRect.Right - windowRect.Left;
			int rectHeightPx = windowRect.Bottom - windowRect.Top;
			if (Math.Abs(rectWidthPx - expectedWidthPx) <= 2 &&
				Math.Abs(rectHeightPx - expectedHeightPx) <= 2)
			{
				winWidthPx = rectWidthPx;
				winHeightPx = rectHeightPx;
			}
		}

		int adjustedMarginX = (int)Math.Round(clipInsetDip * dpiScaleX);
		int adjustedMarginY = (int)Math.Round(clipInsetDip * dpiScaleY);

		MONITORINFO monitorInfo = new() { cbSize = Marshal.SizeOf<MONITORINFO>() };
		if (!GetMonitorInfoW(monitor, ref monitorInfo))
		{
			Rect fallbackWorkArea = SystemParameters.WorkArea;
			int fbTargetX = (int)Math.Round((fallbackWorkArea.Right - widthDip + clipInsetDip) * dpiScaleX);
			int fbTargetY = (int)Math.Round((fallbackWorkArea.Bottom - heightDip + clipInsetDip) * dpiScaleY);
			return new PopupPlacement(TaskbarEdge.Bottom, fbTargetX, fbTargetY, winWidthPx, winHeightPx, 0, 0, dpiScaleX, dpiScaleY, clipInsetDip);
		}

		RECT work = monitorInfo.rcWork;
		RECT bounds = monitorInfo.rcMonitor;

		int targetX;
		int targetY;
		TaskbarEdge edge;

		if (!hasAnchor)
		{
			edge = ResolveTaskbarEdge(work, bounds, new POINT { X = work.Right, Y = work.Bottom });
			switch (edge)
			{
				case TaskbarEdge.Top:
					targetX = work.Right - winWidthPx + adjustedMarginX;
					targetY = work.Top - adjustedMarginY;
					break;
				case TaskbarEdge.Left:
					targetX = work.Left - adjustedMarginX;
					targetY = work.Bottom - winHeightPx + adjustedMarginY;
					break;
				default:
					targetX = work.Right - winWidthPx + adjustedMarginX;
					targetY = work.Bottom - winHeightPx + adjustedMarginY;
					break;
			}
		}
		else
		{
			edge = ResolveTaskbarEdge(work, bounds, anchorPoint);
			switch (edge)
			{
				case TaskbarEdge.Top:
					targetX = anchorPoint.X - (winWidthPx / 2);
					targetY = work.Top - adjustedMarginY;
					break;
				case TaskbarEdge.Right:
					targetX = work.Right - winWidthPx + adjustedMarginX;
					targetY = anchorPoint.Y - (winHeightPx / 2);
					break;
				case TaskbarEdge.Left:
					targetX = work.Left - adjustedMarginX;
					targetY = anchorPoint.Y - (winHeightPx / 2);
					break;
				default:
					targetX = anchorPoint.X - (winWidthPx / 2);
					targetY = work.Bottom - winHeightPx + adjustedMarginY;
					break;
			}
		}

		int minLeft = work.Left - adjustedMarginX;
		int maxLeft = Math.Max(minLeft, work.Right - winWidthPx + adjustedMarginX);
		int minTop = work.Top - adjustedMarginY;
		int maxTop = Math.Max(minTop, work.Bottom - winHeightPx + adjustedMarginY);
		targetX = Math.Clamp(targetX, minLeft, maxLeft);
		targetY = Math.Clamp(targetY, minTop, maxTop);

		return new PopupPlacement(edge, targetX, targetY, winWidthPx, winHeightPx, work.Left, work.Top, dpiScaleX, dpiScaleY, clipInsetDip);
	}

	private static TaskbarEdge ResolveTaskbarEdge(RECT work, RECT bounds, POINT anchorPoint)
	{
		if (work.Bottom < bounds.Bottom)
		{
			return TaskbarEdge.Bottom;
		}

		if (work.Top > bounds.Top)
		{
			return TaskbarEdge.Top;
		}

		if (work.Right < bounds.Right)
		{
			return TaskbarEdge.Right;
		}

		if (work.Left > bounds.Left)
		{
			return TaskbarEdge.Left;
		}

		APPBARDATA appBarData = new() { cbSize = (uint)Marshal.SizeOf<APPBARDATA>() };
		if (SHAppBarMessage(AbmGetTaskbarPos, ref appBarData) != 0)
		{
			RECT barRect = appBarData.rc;
			int barCenterX = (barRect.Left + barRect.Right) / 2;
			int barCenterY = (barRect.Top + barRect.Bottom) / 2;
			bool onSameMonitor = appBarData.uEdge switch
			{
				AbeLeft => barCenterY >= bounds.Top && barCenterY <= bounds.Bottom &&
						   barRect.Left <= bounds.Left + 2 && barRect.Right >= bounds.Left - 2 &&
						   barRect.Right < bounds.Right,
				AbeRight => barCenterY >= bounds.Top && barCenterY <= bounds.Bottom &&
							barRect.Right >= bounds.Right - 2 && barRect.Left <= bounds.Right + 2 &&
							barRect.Left > bounds.Left,
				AbeTop => barCenterX >= bounds.Left && barCenterX <= bounds.Right &&
						  barRect.Top <= bounds.Top + 2 && barRect.Bottom >= bounds.Top - 2 &&
						  barRect.Bottom < bounds.Bottom,
				AbeBottom => barCenterX >= bounds.Left && barCenterX <= bounds.Right &&
							 barRect.Bottom >= bounds.Bottom - 2 && barRect.Top <= bounds.Bottom + 2 &&
							 barRect.Top > bounds.Top,
				_ => false
			};
			if (onSameMonitor)
			{
				return appBarData.uEdge switch
				{
					AbeLeft => TaskbarEdge.Left,
					AbeTop => TaskbarEdge.Top,
					AbeRight => TaskbarEdge.Right,
					AbeBottom => TaskbarEdge.Bottom,
					_ => TaskbarEdge.Bottom
				};
			}
		}

		int distLeft = Math.Abs(anchorPoint.X - bounds.Left);
		int distRight = Math.Abs(bounds.Right - anchorPoint.X);
		int distTop = Math.Abs(anchorPoint.Y - bounds.Top);
		int distBottom = Math.Abs(bounds.Bottom - anchorPoint.Y);
		int minDist = Math.Min(Math.Min(distLeft, distRight), Math.Min(distTop, distBottom));

		if (minDist == distLeft)
		{
			return TaskbarEdge.Left;
		}

		if (minDist == distRight)
		{
			return TaskbarEdge.Right;
		}

		return minDist == distTop ? TaskbarEdge.Top : TaskbarEdge.Bottom;
	}

	private bool TryGetVisibleTrayIconCenter(out POINT center)
	{
		center = default;
		if (_trayIconGuid == Guid.Empty)
		{
			return false;
		}

		NOTIFYICONIDENTIFIER identifier = new()
		{
			cbSize = (uint)Marshal.SizeOf<NOTIFYICONIDENTIFIER>(),
			hWnd = nint.Zero,
			uID = 0,
			guidItem = Unsafe.BitCast<Guid, RAW_GUID>(_trayIconGuid)
		};

		int hr = Shell_NotifyIconGetRect(ref identifier, out RECT rect);
		if (hr != SOk || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
		{
			return false;
		}

		center = new POINT
		{
			X = (rect.Left + rect.Right) / 2,
			Y = (rect.Top + rect.Bottom) / 2
		};
		return true;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct POINT
	{
		public int X;
		public int Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct RECT
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MONITORINFO
	{
		public int cbSize;
		public RECT rcMonitor;
		public RECT rcWork;
		public uint dwFlags;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct APPBARDATA
	{
		public uint cbSize;
		public nint hWnd;
		public uint uCallbackMessage;
		public uint uEdge;
		public RECT rc;
		public nint lParam;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct RAW_GUID
	{
		public int A;
		public short B;
		public short C;
		public byte D;
		public byte E;
		public byte F;
		public byte G;
		public byte H;
		public byte I;
		public byte J;
		public byte K;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct NOTIFYICONIDENTIFIER
	{
		public uint cbSize;
		public nint hWnd;
		public uint uID;
		public RAW_GUID guidItem;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MSLLHOOKSTRUCT
	{
		public POINT pt;
		public uint mouseData;
		public uint flags;
		public uint time;
		public nuint dwExtraInfo;
	}

	[LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", SetLastError = true)]
	private static partial nint GetModuleHandleW(nint lpModuleName);

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetCursorPos(out POINT lpPoint);

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial nint GetForegroundWindow();

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetWindowRect(nint hWnd, out RECT lpRect);

	[LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
	private static partial nint SetWindowsHookExW(int idHook, nint lpfn, nint hMod, uint dwThreadId);

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool UnhookWindowsHookEx(nint hhk);

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial uint GetDpiForWindow(nint hwnd);

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

	[LibraryImport("user32.dll", SetLastError = false)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetForegroundWindow(nint hWnd);

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial nint MonitorFromPoint(POINT pt, uint dwFlags);

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial nint MonitorFromWindow(nint hwnd, uint dwFlags);

	[LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetMonitorInfoW(nint hMonitor, ref MONITORINFO lpmi);

	[LibraryImport("shell32.dll", SetLastError = false)]
	private static partial nuint SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

	[LibraryImport("shell32.dll", SetLastError = false)]
	private static partial int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out RECT iconLocation);

	[LibraryImport("shcore.dll", SetLastError = false)]
	private static partial int GetDpiForMonitor(nint hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}