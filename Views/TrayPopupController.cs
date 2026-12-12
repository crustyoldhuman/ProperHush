// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ProperHush.Views;

public enum TaskbarEdge
{
	Bottom,
	Top,
	Left,
	Right
}

public readonly record struct PopupPlacement(
	TaskbarEdge Edge,
	int TargetX,
	int TargetY,
	int TargetWidthPx,
	int TargetHeightPx,
	int MonitorWorkLeft,
	int MonitorWorkTop,
	double DpiScaleX,
	double DpiScaleY,
	double ClipInsetDip);

public interface ITrayPopupWindow
{
	Window Window { get; }
	bool AllowClose { get; set; }
	bool IsEffectivelyVisible { get; }
	Task ActiveSlideOutTask { get; }
	Size GetExpectedSize();
	void PrepareSlideIn(PopupPlacement placement);
	void BeginSlideIn(PopupPlacement placement);
	void UpdatePlacement(PopupPlacement placement);
	Task BeginSlideOutAsync(PopupPlacement placement);
}

internal sealed partial class TrayPopupController(
	Window window,
	TranslateTransform slideTransform,
	FrameworkElement rootElement,
	Func<bool> isAnimationsEnabled)
{
	private const int GwlExStyle = -20;
	private const nint WsExToolWindow = 0x00000080;
	private const nint WsExAppWindow = 0x00040000;
	private const uint SwpNoSize = 0x0001;
	private const uint SwpNoZOrder = 0x0004;
	private const uint SwpNoActivate = 0x0010;
	private const double SlidePixelsPerSecond = 1800.0;
	private const double MinSlideDurationMs = 110.0;
	private const double MaxSlideDurationMs = 200.0;

	private int _animationVersion;
	private bool _isSlidingOut;
	private bool _needsFirstFrameDefer;
	private TaskCompletionSource? _activeSlideOutTcs;

	public PopupPlacement CurrentPlacement { get; private set; }

	public bool IsSlidingOut => _isSlidingOut;

	public bool IsEffectivelyVisible => window.IsVisible && !_isSlidingOut && window.WindowState != WindowState.Minimized;

	public Task ActiveSlideOutTask => _activeSlideOutTcs?.Task ?? Task.CompletedTask;

	public void ApplyToolWindowStyle()
	{
		nint hwnd = new WindowInteropHelper(window).Handle;
		if (hwnd == nint.Zero)
		{
			return;
		}

		nint exStyle = GetWindowLongPtr(hwnd, GwlExStyle);
		exStyle &= ~(WsExToolWindow | WsExAppWindow);
		SetWindowLongPtr(hwnd, GwlExStyle, exStyle);
	}

	public Size GetExpectedSize()
	{
		if (window.SizeToContent == SizeToContent.Manual &&
			!double.IsNaN(window.Width) && !double.IsNaN(window.Height))
		{
			return new Size(window.Width, window.Height);
		}

		if (window.IsVisible && window.ActualWidth > 0 && window.ActualHeight > 0)
		{
			return new Size(window.ActualWidth, window.ActualHeight);
		}

		double availableWidth = double.IsNaN(window.Width) ? double.PositiveInfinity : window.Width;
		double availableHeight = double.IsNaN(window.Height) ? double.PositiveInfinity : window.Height;
		rootElement.Measure(new Size(availableWidth, availableHeight));
		Size desired = rootElement.DesiredSize;

		double finalWidth = !double.IsNaN(window.Width)
			? window.Width
			: Math.Ceiling(Math.Max(window.MinWidth, desired.Width));
		double finalHeight = !double.IsNaN(window.Height)
			? window.Height
			: Math.Ceiling(Math.Max(window.MinHeight, desired.Height));

		return new Size(finalWidth, finalHeight);
	}

	public void PrepareSlideIn(PopupPlacement placement)
	{
		_animationVersion++;
		_isSlidingOut = false;
		CurrentPlacement = placement;
		CompletePendingSlideOut();

		ClearAnimations();
		ApplyWindowPosition(placement);
		UpdateClip(placement);

		if (!isAnimationsEnabled())
		{
			_needsFirstFrameDefer = false;
			slideTransform.X = 0;
			slideTransform.Y = 0;
			return;
		}

		_needsFirstFrameDefer = true;
		(bool isHorizontal, double hiddenOffset) = GetHiddenSlideOffset(placement);
		slideTransform.X = isHorizontal ? hiddenOffset : 0;
		slideTransform.Y = isHorizontal ? 0 : hiddenOffset;
	}

	public void BeginSlideIn(PopupPlacement placement)
	{
		int version = ++_animationVersion;
		_isSlidingOut = false;
		bool deferToLoaded = _needsFirstFrameDefer;
		_needsFirstFrameDefer = false;
		CurrentPlacement = placement;
		CompletePendingSlideOut();

		ApplyWindowPosition(placement);
		UpdateClip(placement);

		if (!isAnimationsEnabled())
		{
			ClearAnimations();
			slideTransform.X = 0;
			slideTransform.Y = 0;
			return;
		}

		if (deferToLoaded)
		{
			window.Dispatcher.BeginInvoke(
				DispatcherPriority.Loaded,
				() => StartSlideInAnimation(version, placement));
			return;
		}

		StartSlideInAnimation(version, placement);
	}

	public Task BeginSlideOutAsync(PopupPlacement placement)
	{
		if (_isSlidingOut && _activeSlideOutTcs is not null)
		{
			return _activeSlideOutTcs.Task;
		}

		if (!window.IsVisible)
		{
			return Task.CompletedTask;
		}

		if (!isAnimationsEnabled())
		{
			_animationVersion++;
			_isSlidingOut = false;
			_needsFirstFrameDefer = false;
			CurrentPlacement = placement;
			ClearAnimations();
			slideTransform.X = 0;
			slideTransform.Y = 0;
			window.Hide();
			CompletePendingSlideOut();
			return Task.CompletedTask;
		}

		int version = ++_animationVersion;
		_isSlidingOut = true;
		_needsFirstFrameDefer = false;
		CurrentPlacement = placement;
		UpdateClip(placement);

		(bool isHorizontal, double hiddenOffset) = GetHiddenSlideOffset(placement);
		DependencyProperty axisProperty = isHorizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty;
		double currentOffset = isHorizontal ? slideTransform.X : slideTransform.Y;

		if (Math.Abs(currentOffset - hiddenOffset) < 0.5)
		{
			ClearAnimations();
			slideTransform.X = isHorizontal ? hiddenOffset : 0;
			slideTransform.Y = isHorizontal ? 0 : hiddenOffset;
			_isSlidingOut = false;
			window.Hide();
			return Task.CompletedTask;
		}

		TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_activeSlideOutTcs = tcs;

		ClearAnimations();
		slideTransform.X = isHorizontal ? hiddenOffset : 0;
		slideTransform.Y = isHorizontal ? 0 : hiddenOffset;

		TimeSpan duration = ComputeLinearDuration(currentOffset, hiddenOffset, Math.Abs(hiddenOffset));
		DoubleAnimation slideOut = new(currentOffset, hiddenOffset, new Duration(duration));

		slideOut.Completed += (_, _) =>
		{
			if (version == _animationVersion)
			{
				ClearAnimations();
				_isSlidingOut = false;
				window.Hide();
				if (ReferenceEquals(_activeSlideOutTcs, tcs))
				{
					_activeSlideOutTcs = null;
				}
			}

			tcs.TrySetResult();
		};

		slideTransform.BeginAnimation(axisProperty, slideOut);
		return tcs.Task;
	}

	public void OnAnimationsSettingChanged()
	{
		if (isAnimationsEnabled())
		{
			return;
		}

		if (_isSlidingOut)
		{
			_animationVersion++;
			_isSlidingOut = false;
			_needsFirstFrameDefer = false;
			ClearAnimations();
			slideTransform.X = 0;
			slideTransform.Y = 0;
			window.Hide();
			CompletePendingSlideOut();
			return;
		}

		if (window.IsVisible)
		{
			_animationVersion++;
			_needsFirstFrameDefer = false;
			ClearAnimations();
			slideTransform.X = 0;
			slideTransform.Y = 0;
		}
	}

	private void StartSlideInAnimation(int version, PopupPlacement placement)
	{
		if (version != _animationVersion || !window.IsVisible)
		{
			return;
		}

		UpdateClip(placement);

		if (!isAnimationsEnabled())
		{
			ClearAnimations();
			slideTransform.X = 0;
			slideTransform.Y = 0;
			return;
		}

		(bool isHorizontal, double hiddenOffset) = GetHiddenSlideOffset(placement);
		DependencyProperty axisProperty = isHorizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty;
		double currentOffset = isHorizontal ? slideTransform.X : slideTransform.Y;

		if (Math.Abs(currentOffset) < 0.5)
		{
			currentOffset = hiddenOffset;
		}

		ClearAnimations();
		slideTransform.X = 0;
		slideTransform.Y = 0;

		TimeSpan duration = ComputeLinearDuration(currentOffset, 0.0, Math.Abs(hiddenOffset));
		DoubleAnimation slideIn = new(currentOffset, 0.0, new Duration(duration));
		slideTransform.BeginAnimation(axisProperty, slideIn);
	}

	public void UpdatePlacement(PopupPlacement placement)
	{
		CurrentPlacement = placement;
		ApplyWindowPosition(placement);
		UpdateClip(placement);
	}

	public void CompletePendingSlideOut()
	{
		TaskCompletionSource? tcs = _activeSlideOutTcs;
		_activeSlideOutTcs = null;
		tcs?.TrySetResult();
	}

	private void ApplyWindowPosition(PopupPlacement placement)
	{
		WindowInteropHelper interopHelper = new(window);
		nint hwnd = interopHelper.Handle;
		if (hwnd == nint.Zero)
		{
			hwnd = interopHelper.EnsureHandle();
		}

		if (hwnd == nint.Zero)
		{
			window.Left = placement.TargetX / placement.DpiScaleX;
			window.Top = placement.TargetY / placement.DpiScaleY;
			return;
		}

		uint targetDpi = (uint)Math.Round(placement.DpiScaleX * 96.0);
		uint currentDpi = GetDpiForWindow(hwnd);
		if (currentDpi != 0 && targetDpi != 0 && currentDpi != targetDpi)
		{
			SetWindowPos(
				hwnd,
				nint.Zero,
				placement.MonitorWorkLeft,
				placement.MonitorWorkTop,
				0,
				0,
				SwpNoSize | SwpNoZOrder | SwpNoActivate);
		}

		bool needsSizeCorrection = placement.TargetWidthPx > 0 &&
			placement.TargetHeightPx > 0 &&
			GetWindowRect(hwnd, out RECT currentRect) &&
			(Math.Abs((currentRect.Right - currentRect.Left) - placement.TargetWidthPx) > 2 ||
			 Math.Abs((currentRect.Bottom - currentRect.Top) - placement.TargetHeightPx) > 2);

		SetWindowPos(
			hwnd,
			nint.Zero,
			placement.TargetX,
			placement.TargetY,
			needsSizeCorrection ? placement.TargetWidthPx : 0,
			needsSizeCorrection ? placement.TargetHeightPx : 0,
			(needsSizeCorrection ? 0u : SwpNoSize) | SwpNoZOrder | SwpNoActivate);

		if (GetWindowRect(hwnd, out RECT actualRect))
		{
			bool retryResize = placement.TargetWidthPx > 0 &&
				placement.TargetHeightPx > 0 &&
				(Math.Abs((actualRect.Right - actualRect.Left) - placement.TargetWidthPx) > 2 ||
				 Math.Abs((actualRect.Bottom - actualRect.Top) - placement.TargetHeightPx) > 2);

			if (actualRect.Left != placement.TargetX || actualRect.Top != placement.TargetY || retryResize)
			{
				SetWindowPos(
					hwnd,
					nint.Zero,
					placement.TargetX,
					placement.TargetY,
					retryResize ? placement.TargetWidthPx : 0,
					retryResize ? placement.TargetHeightPx : 0,
					(retryResize ? 0u : SwpNoSize) | SwpNoZOrder | SwpNoActivate);
			}
		}
	}

	private void ClearAnimations()
	{
		slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
		slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
	}

	private void UpdateClip(PopupPlacement placement)
	{
		Size size = GetExpectedSize();
		double inset = Math.Max(0.0, placement.ClipInsetDip);
		double width = Math.Max(0.0, size.Width);
		double height = Math.Max(0.0, size.Height);

		Rect clipRect = placement.Edge switch
		{
			TaskbarEdge.Left => new Rect(Math.Min(inset, width), 0, Math.Max(0.0, width - inset), height),
			TaskbarEdge.Right => new Rect(0, 0, Math.Max(0.0, width - inset), height),
			TaskbarEdge.Top => new Rect(0, Math.Min(inset, height), width, Math.Max(0.0, height - inset)),
			_ => new Rect(0, 0, width, Math.Max(0.0, height - inset))
		};

		RectangleGeometry clipGeometry = new(clipRect);
		clipGeometry.Freeze();
		rootElement.Clip = clipGeometry;
	}

	private (bool IsHorizontal, double HiddenOffset) GetHiddenSlideOffset(PopupPlacement placement)
	{
		Size size = GetExpectedSize();
		double inset = Math.Max(0.0, placement.ClipInsetDip);
		double horizontalDistance = Math.Max(1.0, size.Width - inset);
		double verticalDistance = Math.Max(1.0, size.Height - inset);

		return placement.Edge switch
		{
			TaskbarEdge.Left => (true, -horizontalDistance),
			TaskbarEdge.Right => (true, horizontalDistance),
			TaskbarEdge.Top => (false, -verticalDistance),
			_ => (false, verticalDistance)
		};
	}

	private static TimeSpan ComputeLinearDuration(double fromOffset, double toOffset, double totalDistance)
	{
		double fullDurationMs = Math.Clamp((totalDistance / SlidePixelsPerSecond) * 1000.0, MinSlideDurationMs, MaxSlideDurationMs);
		double remainingFraction = totalDistance > 0.5
			? Math.Clamp(Math.Abs(toOffset - fromOffset) / totalDistance, 0.0, 1.0)
			: 1.0;

		return TimeSpan.FromMilliseconds(Math.Max(16.0, fullDurationMs * remainingFraction));
	}

	private static nint GetWindowLongPtr(nint hWnd, int nIndex) =>
		nint.Size == 8 ? GetWindowLongPtrW(hWnd, nIndex) : GetWindowLongW(hWnd, nIndex);

	private static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong) =>
		nint.Size == 8 ? SetWindowLongPtrW(hWnd, nIndex, dwNewLong) : SetWindowLongW(hWnd, nIndex, (int)dwNewLong);

	[LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
	private static partial nint GetWindowLongPtrW(nint hWnd, int nIndex);

	[LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
	private static partial nint SetWindowLongPtrW(nint hWnd, int nIndex, nint dwNewLong);

	[LibraryImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
	private static partial int GetWindowLongW(nint hWnd, int nIndex);

	[LibraryImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
	private static partial int SetWindowLongW(nint hWnd, int nIndex, int dwNewLong);

	[StructLayout(LayoutKind.Sequential)]
	private struct RECT
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial uint GetDpiForWindow(nint hwnd);

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetWindowRect(nint hWnd, out RECT lpRect);

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
}