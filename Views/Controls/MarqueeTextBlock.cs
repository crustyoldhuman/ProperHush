// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ProperHush.Services;

namespace ProperHush.Views.Controls;

public sealed class MarqueeTextBlock : FrameworkElement
{
	private const double ScrollPixelsPerSecond = 28.0;
	private const double MinTravelSeconds = 1.2;
	private const double MaxTravelSeconds = 4.5;
	private static readonly TimeSpan EndpointPauseDuration = TimeSpan.FromSeconds(1.2);

	public static readonly DependencyProperty TextProperty =
		DependencyProperty.Register(
			nameof(Text),
			typeof(string),
			typeof(MarqueeTextBlock),
			new FrameworkPropertyMetadata(
				string.Empty,
				FrameworkPropertyMetadataOptions.AffectsMeasure,
				OnTextChanged));

	public static readonly DependencyProperty IsAnimationsEnabledProperty =
		DependencyProperty.Register(
			nameof(IsAnimationsEnabled),
			typeof(bool),
			typeof(MarqueeTextBlock),
			new FrameworkPropertyMetadata(
				true,
				FrameworkPropertyMetadataOptions.AffectsArrange,
				OnIsAnimationsEnabledChanged));

	private readonly TextBlock _textBlock = new();
	private readonly TranslateTransform _translateTransform = new();
	private double _lastViewportWidth;
	private double _animatedOverflow;
	private bool _isAnimating;

	public string Text
	{
		get => (string)GetValue(TextProperty);
		set => SetValue(TextProperty, value);
	}

	public bool IsAnimationsEnabled
	{
		get => (bool)GetValue(IsAnimationsEnabledProperty);
		set => SetValue(IsAnimationsEnabledProperty, value);
	}

	protected override int VisualChildrenCount => 1;

	public MarqueeTextBlock()
	{
		ClipToBounds = true;
		_textBlock.TextWrapping = TextWrapping.NoWrap;
		_textBlock.RenderTransform = _translateTransform;
		AddVisualChild(_textBlock);
		SetResourceReference(IsAnimationsEnabledProperty, WindowsVisualSettingsService.AreAnimationsEnabledResourceKey);
		IsVisibleChanged += OnIsVisibleChanged;
	}

	protected override Visual GetVisualChild(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNotEqual(index, 0);
		return _textBlock;
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		_textBlock.Measure(new Size(double.PositiveInfinity, availableSize.Height));
		Size desired = _textBlock.DesiredSize;
		double width = double.IsInfinity(availableSize.Width)
			? desired.Width
			: Math.Min(availableSize.Width, desired.Width);

		return new Size(width, desired.Height);
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		bool animationsEnabled = IsAnimationsEnabled;
		_textBlock.TextTrimming = animationsEnabled ? TextTrimming.None : TextTrimming.CharacterEllipsis;
		double textWidth = animationsEnabled
			? Math.Max(finalSize.Width, _textBlock.DesiredSize.Width)
			: finalSize.Width;
		_textBlock.Arrange(new Rect(0, 0, textWidth, finalSize.Height));
		_lastViewportWidth = finalSize.Width;
		UpdateMarqueeState();
		return finalSize;
	}

	private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		if (d is MarqueeTextBlock marquee)
		{
			marquee._textBlock.Text = e.NewValue as string ?? string.Empty;
			marquee.StopMarquee();
			marquee.InvalidateMeasure();
		}
	}

	private static void OnIsAnimationsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		if (d is MarqueeTextBlock marquee)
		{
			bool animationsEnabled = (bool)e.NewValue;
			marquee._textBlock.TextTrimming = animationsEnabled ? TextTrimming.None : TextTrimming.CharacterEllipsis;
			if (!animationsEnabled)
			{
				marquee.StopMarquee();
			}

			marquee.InvalidateArrange();
		}
	}

	private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		if (!IsVisible)
		{
			StopMarquee();
		}
		else
		{
			UpdateMarqueeState();
		}
	}

	private void UpdateMarqueeState()
	{
		if (!IsAnimationsEnabled || !IsVisible || _lastViewportWidth <= 0)
		{
			StopMarquee();
			return;
		}

		double overflow = Math.Max(0.0, _textBlock.DesiredSize.Width - _lastViewportWidth);
		if (overflow <= 0.5)
		{
			StopMarquee();
			return;
		}

		if (_isAnimating && Math.Abs(overflow - _animatedOverflow) <= 0.5)
		{
			return;
		}

		_animatedOverflow = overflow;
		_isAnimating = true;

		double travelSeconds = Math.Clamp(overflow / ScrollPixelsPerSecond, MinTravelSeconds, MaxTravelSeconds);
		TimeSpan travelDuration = TimeSpan.FromSeconds(travelSeconds);
		TimeSpan t1 = EndpointPauseDuration;
		TimeSpan t2 = t1 + travelDuration;
		TimeSpan t3 = t2 + EndpointPauseDuration;
		TimeSpan t4 = t3 + travelDuration;

		SineEase ease = new() { EasingMode = EasingMode.EaseInOut };
		ease.Freeze();

		DoubleAnimationUsingKeyFrames animation = new()
		{
			Duration = new Duration(t4),
			RepeatBehavior = RepeatBehavior.Forever
		};
		Timeline.SetDesiredFrameRate(animation, 60);

		animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
		animation.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(t1)));
		animation.KeyFrames.Add(new EasingDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(t2), ease));
		animation.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(t3)));
		animation.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(t4), ease));

		_translateTransform.BeginAnimation(TranslateTransform.XProperty, animation);
	}

	private void StopMarquee()
	{
		if (!_isAnimating && _animatedOverflow <= 0)
		{
			return;
		}

		_isAnimating = false;
		_animatedOverflow = 0;
		_translateTransform.BeginAnimation(TranslateTransform.XProperty, null);
		_translateTransform.X = 0;
	}
}