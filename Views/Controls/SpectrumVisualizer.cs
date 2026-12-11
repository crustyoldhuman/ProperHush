// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Media;

namespace ProperHush.Views.Controls;

public sealed class SpectrumVisualizer : FrameworkElement
{
	private const double MinBarHeightDip = 2.0;
	private const double BarGapDip = 3.0;
	private const double CornerRadiusDip = 1.5;

	private static readonly Color DefaultBarColor = Color.FromRgb(0xF7, 0xE3, 0x96);
	private static readonly SolidColorBrush DefaultBarBrush = CreateBarBrush(DefaultBarColor);

	private SolidColorBrush _barBrush = DefaultBarBrush;

	public static readonly DependencyProperty LevelsProperty = DependencyProperty.Register(
		nameof(Levels),
		typeof(float[]),
		typeof(SpectrumVisualizer),
		new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty BarCountProperty = DependencyProperty.Register(
		nameof(BarCount),
		typeof(int),
		typeof(SpectrumVisualizer),
		new FrameworkPropertyMetadata(25, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty BarColorProperty = DependencyProperty.Register(
		nameof(BarColor),
		typeof(Color),
		typeof(SpectrumVisualizer),
		new FrameworkPropertyMetadata(DefaultBarColor, FrameworkPropertyMetadataOptions.AffectsRender, OnBarColorChanged));

	public float[]? Levels
	{
		get => (float[]?)GetValue(LevelsProperty);
		set => SetValue(LevelsProperty, value);
	}

	public int BarCount
	{
		get => (int)GetValue(BarCountProperty);
		set => SetValue(BarCountProperty, value);
	}

	public Color BarColor
	{
		get => (Color)GetValue(BarColorProperty);
		set => SetValue(BarColorProperty, value);
	}

	protected override void OnRender(DrawingContext drawingContext)
	{
		double width = ActualWidth;
		double height = ActualHeight;
		if (width <= 0 || height <= 0)
		{
			return;
		}

		float[]? levels = Levels;
		int count = levels is { Length: > 0 } ? levels.Length : Math.Max(1, BarCount);

		double gap = BarGapDip;
		double barWidth = (width - (gap * (count - 1))) / count;
		if (barWidth < 1.0)
		{
			gap = 1.0;
			barWidth = Math.Max(1.0, (width - (gap * (count - 1))) / count);
		}

		double step = barWidth + gap;
		double radius = Math.Min(CornerRadiusDip, barWidth * 0.5);
		SolidColorBrush barBrush = _barBrush;

		for (int i = 0; i < count; i++)
		{
			float level = levels is not null && i < levels.Length
				? Math.Clamp(levels[i], 0.0f, 1.0f)
				: 0.0f;

			double barHeight = Math.Max(MinBarHeightDip, level * height);
			double x = i * step;
			double y = height - barHeight;

			drawingContext.DrawRoundedRectangle(
				barBrush,
				null,
				new Rect(x, y, barWidth, barHeight),
				radius,
				radius);
		}
	}

	private static void OnBarColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		if (d is SpectrumVisualizer visualizer && e.NewValue is Color color)
		{
			visualizer._barBrush = color == DefaultBarColor
				? DefaultBarBrush
				: CreateBarBrush(color);
		}
	}

	private static SolidColorBrush CreateBarBrush(Color color)
	{
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
	}
}