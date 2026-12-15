// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using ProperHush.Services;

namespace ProperHush.Views.Controls;

public sealed class SmoothScrollViewer : ScrollViewer
{
	private const double StopThresholdDip = 0.25;
	private const double MaxFrameDeltaSeconds = 0.05;

	public static readonly DependencyProperty WheelScrollStepProperty =
		DependencyProperty.Register(
			nameof(WheelScrollStep),
			typeof(double),
			typeof(SmoothScrollViewer),
			new PropertyMetadata(48.0));

	public static readonly DependencyProperty SmoothingSpeedProperty =
		DependencyProperty.Register(
			nameof(SmoothingSpeed),
			typeof(double),
			typeof(SmoothScrollViewer),
			new PropertyMetadata(16.0));

	public static readonly DependencyProperty IsAnimationsEnabledProperty =
		DependencyProperty.Register(
			nameof(IsAnimationsEnabled),
			typeof(bool),
			typeof(SmoothScrollViewer),
			new PropertyMetadata(true, OnIsAnimationsEnabledChanged));

	private double _currentVerticalOffset;
	private double _targetVerticalOffset;
	private double _expectedVerticalOffset;
	private long _lastFrameTimestamp;
	private bool _isAnimating;
	private bool _pendingResetToTop;

	public double WheelScrollStep
	{
		get => (double)GetValue(WheelScrollStepProperty);
		set => SetValue(WheelScrollStepProperty, value);
	}

	public double SmoothingSpeed
	{
		get => (double)GetValue(SmoothingSpeedProperty);
		set => SetValue(SmoothingSpeedProperty, value);
	}

	public bool IsAnimationsEnabled
	{
		get => (bool)GetValue(IsAnimationsEnabledProperty);
		set => SetValue(IsAnimationsEnabledProperty, value);
	}

	public SmoothScrollViewer()
	{
		SetResourceReference(IsAnimationsEnabledProperty, WindowsVisualSettingsService.AreAnimationsEnabledResourceKey);
		Loaded += OnLoaded;
		IsVisibleChanged += OnIsVisibleChanged;
		Unloaded += OnUnloaded;
	}

	public void ResetToTop()
	{
		StopAnimation();
		_currentVerticalOffset = 0.0;
		_targetVerticalOffset = 0.0;
		_expectedVerticalOffset = 0.0;
		_pendingResetToTop = !IsLoaded || !IsVisible;
		ScrollToVerticalOffset(0.0);
	}

	public void SmoothBringIntoView(FrameworkElement targetElement)
	{
		if (ScrollableHeight <= 0)
		{
			return;
		}

		FrameworkElement viewport = GetTemplateChild("PART_ScrollContentPresenter") as FrameworkElement ?? this;
		if (!viewport.IsAncestorOf(targetElement))
		{
			return;
		}

		double viewportHeight = ViewportHeight > 0 ? ViewportHeight : viewport.ActualHeight;
		if (viewportHeight <= 0)
		{
			return;
		}

		Point topLeft = targetElement.TransformToAncestor(viewport).Transform(new Point(0, 0));
		double elementDocumentTop = VerticalOffset + topLeft.Y;
		double centeredOffset = elementDocumentTop - ((viewportHeight - targetElement.ActualHeight) / 2.0);
		SmoothScrollToVerticalOffset(centeredOffset);
	}

	public void SmoothScrollToVerticalOffset(double targetOffset)
	{
		_pendingResetToTop = false;
		if (ScrollableHeight <= 0)
		{
			return;
		}

		double clampedTarget = Math.Clamp(targetOffset, 0.0, ScrollableHeight);

		if (!IsAnimationsEnabled)
		{
			StopAnimation();
			_currentVerticalOffset = clampedTarget;
			_targetVerticalOffset = clampedTarget;
			_expectedVerticalOffset = clampedTarget;
			ScrollToVerticalOffset(clampedTarget);
			return;
		}

		if (!_isAnimating)
		{
			_currentVerticalOffset = VerticalOffset;
		}

		_targetVerticalOffset = clampedTarget;

		if (Math.Abs(_targetVerticalOffset - _currentVerticalOffset) <= StopThresholdDip)
		{
			_currentVerticalOffset = _targetVerticalOffset;
			_expectedVerticalOffset = _currentVerticalOffset;
			ScrollToVerticalOffset(_currentVerticalOffset);
			StopAnimation();
			return;
		}

		StartAnimation();
	}

	protected override void OnMouseWheel(MouseWheelEventArgs e)
	{
		if (e.Delta == 0 || ScrollableHeight <= 0)
		{
			base.OnMouseWheel(e);
			return;
		}

		_pendingResetToTop = false;
		double scrollDelta = -(e.Delta / (double)Mouse.MouseWheelDeltaForOneLine) * WheelScrollStep;
		if (!IsAnimationsEnabled)
		{
			StopAnimation();
			double clampedTarget = Math.Clamp(VerticalOffset + scrollDelta, 0.0, ScrollableHeight);
			_currentVerticalOffset = clampedTarget;
			_targetVerticalOffset = clampedTarget;
			_expectedVerticalOffset = clampedTarget;
			ScrollToVerticalOffset(clampedTarget);
			e.Handled = true;
			return;
		}

		if (!_isAnimating)
		{
			_currentVerticalOffset = VerticalOffset;
			_targetVerticalOffset = VerticalOffset;
		}
		else
		{
			double remaining = _targetVerticalOffset - _currentVerticalOffset;
			if ((remaining > 0 && scrollDelta < 0) || (remaining < 0 && scrollDelta > 0))
			{
				_targetVerticalOffset = _currentVerticalOffset;
			}
		}

		_targetVerticalOffset = Math.Clamp(_targetVerticalOffset + scrollDelta, 0.0, ScrollableHeight);
		e.Handled = true;

		if (Math.Abs(_targetVerticalOffset - _currentVerticalOffset) <= StopThresholdDip)
		{
			_currentVerticalOffset = _targetVerticalOffset;
			_expectedVerticalOffset = _currentVerticalOffset;
			ScrollToVerticalOffset(_currentVerticalOffset);
			StopAnimation();
			return;
		}

		StartAnimation();
	}

	protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
	{
		if (_isAnimating && IsDescendantOfScrollBar(e.OriginalSource as DependencyObject))
		{
			StopAnimation();
		}

		base.OnPreviewMouseDown(e);
	}

	protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		if (!e.Handled &&
			ScrollableHeight > 0 &&
			e.OriginalSource is DependencyObject source &&
			GetTemplateChild("PART_VerticalScrollBar") is ScrollBar verticalScrollBar &&
			verticalScrollBar.IsVisible &&
			verticalScrollBar.IsEnabled &&
			IsDescendantOf(source, verticalScrollBar) &&
			verticalScrollBar.Template?.FindName("PART_Track", verticalScrollBar) is Track track &&
			track.Thumb is Thumb thumb &&
			!thumb.IsDragging &&
			!IsDescendantOf(source, thumb))
		{
			RepeatButton? repeatButton = FindAncestor<RepeatButton>(source, verticalScrollBar);
			if (repeatButton is null ||
				ReferenceEquals(repeatButton, track.DecreaseRepeatButton) ||
				ReferenceEquals(repeatButton, track.IncreaseRepeatButton))
			{
				double targetOffset = track.ValueFromPoint(e.GetPosition(track));
				if (!double.IsNaN(targetOffset) && !double.IsInfinity(targetOffset))
				{
					e.Handled = true;
					StopAnimation();
					_pendingResetToTop = false;

					double clampedOffset = Math.Clamp(targetOffset, 0.0, ScrollableHeight);
					_currentVerticalOffset = clampedOffset;
					_targetVerticalOffset = clampedOffset;
					_expectedVerticalOffset = clampedOffset;
					ScrollToVerticalOffset(clampedOffset);
					UpdateLayout();

					MouseButtonEventArgs thumbMouseDown = new(e.MouseDevice, e.Timestamp, e.ChangedButton, e.StylusDevice)
					{
						RoutedEvent = MouseLeftButtonDownEvent,
						Source = thumb
					};
					thumb.RaiseEvent(thumbMouseDown);
					return;
				}
			}
		}

		base.OnPreviewMouseLeftButtonDown(e);
	}

	protected override void OnScrollChanged(ScrollChangedEventArgs e)
	{
		base.OnScrollChanged(e);

		if (!_isAnimating)
		{
			return;
		}

		if (e.VerticalChange != 0 && Math.Abs(e.VerticalOffset - _expectedVerticalOffset) > 1.0)
		{
			StopAnimation();
			return;
		}

		if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
		{
			_targetVerticalOffset = Math.Clamp(_targetVerticalOffset, 0.0, ScrollableHeight);
			_currentVerticalOffset = Math.Clamp(_currentVerticalOffset, 0.0, ScrollableHeight);
		}
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		ApplyPendingResetToTop();
	}

	private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		if (IsVisible)
		{
			ApplyPendingResetToTop();
		}
		else
		{
			StopAnimation();
		}
	}

	private void ApplyPendingResetToTop()
	{
		if (!_pendingResetToTop || !IsLoaded || !IsVisible)
		{
			return;
		}

		_pendingResetToTop = false;
		StopAnimation();
		_currentVerticalOffset = 0.0;
		_targetVerticalOffset = 0.0;
		_expectedVerticalOffset = 0.0;
		ScrollToVerticalOffset(0.0);
	}

	private static void OnIsAnimationsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		if (d is SmoothScrollViewer viewer && !(bool)e.NewValue && viewer._isAnimating)
		{
			double target = Math.Clamp(viewer._targetVerticalOffset, 0.0, viewer.ScrollableHeight);
			viewer.StopAnimation();
			viewer._currentVerticalOffset = target;
			viewer._expectedVerticalOffset = target;
			viewer.ScrollToVerticalOffset(target);
		}
	}

	private void OnUnloaded(object sender, RoutedEventArgs e)
	{
		StopAnimation();
	}

	private void StartAnimation()
	{
		if (_isAnimating)
		{
			return;
		}

		_isAnimating = true;
		_lastFrameTimestamp = Stopwatch.GetTimestamp();
		CompositionTarget.Rendering += OnRendering;
	}

	private void StopAnimation()
	{
		if (!_isAnimating)
		{
			return;
		}

		_isAnimating = false;
		CompositionTarget.Rendering -= OnRendering;
	}

	private void OnRendering(object? sender, EventArgs e)
	{
		if (!_isAnimating || !IsVisible || ScrollableHeight <= 0)
		{
			StopAnimation();
			return;
		}

		long now = Stopwatch.GetTimestamp();
		double dt = Math.Clamp(Stopwatch.GetElapsedTime(_lastFrameTimestamp, now).TotalSeconds, 0.0, MaxFrameDeltaSeconds);
		_lastFrameTimestamp = now;

		_targetVerticalOffset = Math.Clamp(_targetVerticalOffset, 0.0, ScrollableHeight);
		double remaining = _targetVerticalOffset - _currentVerticalOffset;

		if (Math.Abs(remaining) <= StopThresholdDip)
		{
			_currentVerticalOffset = _targetVerticalOffset;
			_expectedVerticalOffset = _currentVerticalOffset;
			ScrollToVerticalOffset(_currentVerticalOffset);
			StopAnimation();
			return;
		}

		double blend = 1.0 - Math.Exp(-SmoothingSpeed * dt);
		_currentVerticalOffset += remaining * blend;
		_expectedVerticalOffset = _currentVerticalOffset;
		ScrollToVerticalOffset(_currentVerticalOffset);
	}

	private static bool IsDescendantOfScrollBar(DependencyObject? source) =>
		FindAncestor<ScrollBar>(source, stopAt: null) is not null;

	private static bool IsDescendantOf(DependencyObject? source, DependencyObject ancestor)
	{
		DependencyObject? current = source;
		while (current is not null)
		{
			if (ReferenceEquals(current, ancestor))
			{
				return true;
			}

			current = GetParent(current);
		}

		return false;
	}

	private static T? FindAncestor<T>(DependencyObject? source, DependencyObject? stopAt)
		where T : DependencyObject
	{
		DependencyObject? current = source;
		while (current is not null)
		{
			if (current is T match)
			{
				return match;
			}

			if (ReferenceEquals(current, stopAt))
			{
				return null;
			}

			current = GetParent(current);
		}

		return null;
	}

	private static DependencyObject? GetParent(DependencyObject element) =>
		element is Visual or Visual3D
			? VisualTreeHelper.GetParent(element)
			: LogicalTreeHelper.GetParent(element);
}