// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using ProperHush.Views;

namespace ProperHush.Services;

public sealed partial class WindowService(
	Func<MainWindow> mainWindowFactory,
	Func<TrayMenu> trayMenuFactory,
	Func<OptionWindow> optionWindowFactory,
	IEapoConfigService eapoConfigService) : IWindowService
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

	private MainWindow? _mainWindow;
	private TrayMenu? _trayMenuWindow;
	private OptionWindow? _optionWindow;
	private Guid _trayIconGuid;
	private CancellationTokenSource? _startupShowCts;
	private bool _isExiting;
	private bool _isMainModalDialogOpen;
	private int _transitionVersion;
	private long _lastMainDeactivatedTick;
	private long _lastTrayMenuDeactivatedTick;
	private PopupPlacement _lastMainPlacement;
	private PopupPlacement _lastTrayMenuPlacement;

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
			_transitionVersion++;
			_ = _trayMenuWindow.BeginSlideOutAsync(_lastTrayMenuPlacement);
		}

		if (_optionWindow is null)
		{
			_optionWindow = optionWindowFactory();
			_optionWindow.Closed += OnOptionWindowClosed;
		}
		else
		{
			_optionWindow.CancelCloseAndFadeIn();
		}

		if (!_optionWindow.IsVisible)
		{
			_optionWindow.Show();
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
		_isExiting = true;
		_transitionVersion++;
		CancelPendingStartupShow();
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
			_trayMenuWindow.AllowClose = true;
			_trayMenuWindow.Close();
		}

		if (_mainWindow is not null)
		{
			_mainWindow.Deactivated -= OnMainWindowDeactivated;
			_mainWindow.AllowClose = true;
			_mainWindow.Close();
		}

		Application.Current.Shutdown();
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
			_mainWindow.Deactivated += OnMainWindowDeactivated;
		}

		_lastMainPlacement = ShowPopupInternal(_mainWindow, anchorToCursor, overrideCursorPoint);
	}

	private void ShowTrayMenuInternal(bool anchorToCursor, POINT? overrideCursorPoint)
	{
		if (_trayMenuWindow is null)
		{
			_trayMenuWindow = trayMenuFactory();
			_trayMenuWindow.Deactivated += OnTrayMenuDeactivated;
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
			_lastMainDeactivatedTick = Environment.TickCount64;
			_ = _mainWindow.BeginSlideOutAsync(_lastMainPlacement);
		}
	}

	private void OnTrayMenuDeactivated(object? sender, EventArgs e)
	{
		if (_trayMenuWindow is not null && _trayMenuWindow.IsEffectivelyVisible && !_trayMenuWindow.AllowClose)
		{
			_lastTrayMenuDeactivatedTick = Environment.TickCount64;
			_ = _trayMenuWindow.BeginSlideOutAsync(_lastTrayMenuPlacement);
		}
	}

	private void OnOptionWindowClosed(object? sender, EventArgs e)
	{
		_optionWindow?.Closed -= OnOptionWindowClosed;
		_optionWindow = null;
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
		int winWidthPx = (int)Math.Round(widthDip * dpiScaleX);
		int winHeightPx = (int)Math.Round(heightDip * dpiScaleY);
		int adjustedMarginX = (int)Math.Round(clipInsetDip * dpiScaleX);
		int adjustedMarginY = (int)Math.Round(clipInsetDip * dpiScaleY);

		MONITORINFO monitorInfo = new() { cbSize = Marshal.SizeOf<MONITORINFO>() };
		if (!GetMonitorInfoW(monitor, ref monitorInfo))
		{
			Rect fallbackWorkArea = SystemParameters.WorkArea;
			int fbTargetX = (int)Math.Round((fallbackWorkArea.Right - widthDip + clipInsetDip) * dpiScaleX);
			int fbTargetY = (int)Math.Round((fallbackWorkArea.Bottom - heightDip + clipInsetDip) * dpiScaleY);
			return new PopupPlacement(TaskbarEdge.Bottom, fbTargetX, fbTargetY, dpiScaleX, dpiScaleY, clipInsetDip);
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

		return new PopupPlacement(edge, targetX, targetY, dpiScaleX, dpiScaleY, clipInsetDip);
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

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetCursorPos(out POINT lpPoint);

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