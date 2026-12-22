// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ProperHush.Views.Controls;

public sealed class RotaryKnob : FrameworkElement
{
	private const double StartAngleDegrees = -135.0;
	private const double SweepAngleDegrees = 270.0;
	private const double DragPixelsForFullRange = 120.0;

	private static readonly Brush DefaultAccentBrush = CreateFrozenBrush(Color.FromRgb(0xF7, 0xE3, 0x96));
	private static readonly Brush DefaultHoverAccentBrush = CreateFrozenBrush(Color.FromRgb(0xFF, 0xF7, 0xD6));
	private static readonly Brush DefaultInactiveAccentBrush = CreateFrozenBrush(Color.FromRgb(0x88, 0x90, 0x9C));
	private static readonly Brush DefaultTrackBrush = CreateFrozenBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
	private static readonly Brush DefaultKnobFillBrush = CreateFrozenBrush(Color.FromRgb(0x25, 0x25, 0x2D));
	private static readonly Brush DefaultKnobBorderBrush = CreateFrozenBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
	private static readonly Brush DefaultKnobHoverBorderBrush = CreateFrozenBrush(Color.FromArgb(0xAA, 0xF3, 0xF4, 0xF6));
	private static readonly Brush DefaultIndicatorBrush = CreateFrozenBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));

	public static readonly DependencyProperty ValueProperty =
		DependencyProperty.Register(
			nameof(Value),
			typeof(int),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(
				100,
				FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty MinimumProperty =
		DependencyProperty.Register(
			nameof(Minimum),
			typeof(int),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(25, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty MaximumProperty =
		DependencyProperty.Register(
			nameof(Maximum),
			typeof(int),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(125, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty StepProperty =
		DependencyProperty.Register(
			nameof(Step),
			typeof(int),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(5));

	public static readonly DependencyProperty DefaultValueProperty =
		DependencyProperty.Register(
			nameof(DefaultValue),
			typeof(int),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(100));

	public static readonly DependencyProperty IsActiveProperty =
		DependencyProperty.Register(
			nameof(IsActive),
			typeof(bool),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty AccentBrushProperty =
		DependencyProperty.Register(
			nameof(AccentBrush),
			typeof(Brush),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(DefaultAccentBrush, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty InactiveAccentBrushProperty =
		DependencyProperty.Register(
			nameof(InactiveAccentBrush),
			typeof(Brush),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(DefaultInactiveAccentBrush, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty TrackBrushProperty =
		DependencyProperty.Register(
			nameof(TrackBrush),
			typeof(Brush),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(DefaultTrackBrush, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty KnobFillBrushProperty =
		DependencyProperty.Register(
			nameof(KnobFillBrush),
			typeof(Brush),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(DefaultKnobFillBrush, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty KnobBorderBrushProperty =
		DependencyProperty.Register(
			nameof(KnobBorderBrush),
			typeof(Brush),
			typeof(RotaryKnob),
			new FrameworkPropertyMetadata(DefaultKnobBorderBrush, FrameworkPropertyMetadataOptions.AffectsRender));

	private bool _isDragging;
	private Point _dragStartPoint;
	private int _dragStartValue;

	public int Value
	{
		get => (int)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}

	public int Minimum
	{
		get => (int)GetValue(MinimumProperty);
		set => SetValue(MinimumProperty, value);
	}

	public int Maximum
	{
		get => (int)GetValue(MaximumProperty);
		set => SetValue(MaximumProperty, value);
	}

	public int Step
	{
		get => (int)GetValue(StepProperty);
		set => SetValue(StepProperty, value);
	}

	public int DefaultValue
	{
		get => (int)GetValue(DefaultValueProperty);
		set => SetValue(DefaultValueProperty, value);
	}

	public bool IsActive
	{
		get => (bool)GetValue(IsActiveProperty);
		set => SetValue(IsActiveProperty, value);
	}

	public Brush AccentBrush
	{
		get => (Brush)GetValue(AccentBrushProperty);
		set => SetValue(AccentBrushProperty, value);
	}

	public Brush InactiveAccentBrush
	{
		get => (Brush)GetValue(InactiveAccentBrushProperty);
		set => SetValue(InactiveAccentBrushProperty, value);
	}

	public Brush TrackBrush
	{
		get => (Brush)GetValue(TrackBrushProperty);
		set => SetValue(TrackBrushProperty, value);
	}

	public Brush KnobFillBrush
	{
		get => (Brush)GetValue(KnobFillBrushProperty);
		set => SetValue(KnobFillBrushProperty, value);
	}

	public Brush KnobBorderBrush
	{
		get => (Brush)GetValue(KnobBorderBrushProperty);
		set => SetValue(KnobBorderBrushProperty, value);
	}

	public RotaryKnob()
	{
		Focusable = false;
		Cursor = Cursors.Hand;
		SnapsToDevicePixels = false;
	}

	protected override void OnMouseEnter(MouseEventArgs e)
	{
		base.OnMouseEnter(e);
		InvalidateVisual();
	}

	protected override void OnMouseLeave(MouseEventArgs e)
	{
		base.OnMouseLeave(e);
		InvalidateVisual();
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonDown(e);
		if (!IsEnabled || !IsActive)
		{
			return;
		}

		e.Handled = true;

		if (e.ClickCount == 2)
		{
			SetSnappedValue(DefaultValue);
			return;
		}

		_isDragging = true;
		_dragStartPoint = e.GetPosition(this);
		_dragStartValue = Value;
		Cursor = Cursors.SizeNS;
		CaptureMouse();
		InvalidateVisual();
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		if (!_isDragging)
		{
			return;
		}

		e.Handled = true;
		Point currentPoint = e.GetPosition(this);
		double deltaY = _dragStartPoint.Y - currentPoint.Y;
		int range = Math.Max(1, Maximum - Minimum);
		double rawValue = _dragStartValue + ((deltaY / DragPixelsForFullRange) * range);
		SetSnappedValue(rawValue);
	}

	protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonUp(e);
		if (!IsEnabled || !IsActive)
		{
			return;
		}

		e.Handled = true;
		EndDrag();
	}

	protected override void OnLostMouseCapture(MouseEventArgs e)
	{
		base.OnLostMouseCapture(e);
		EndDrag();
	}

	protected override void OnMouseWheel(MouseWheelEventArgs e)
	{
		base.OnMouseWheel(e);
		if (!IsEnabled || !IsActive || e.Delta == 0)
		{
			return;
		}

		int step = Math.Max(1, Step);
		int delta = e.Delta > 0 ? step : -step;
		SetSnappedValue(Value + delta);
		e.Handled = true;
	}

	protected override void OnRender(DrawingContext drawingContext)
	{
		double width = ActualWidth;
		double height = ActualHeight;
		if (width <= 0 || height <= 0)
		{
			return;
		}

		// Transparent background ensures reliable hit-testing across the full control bounds.
		drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));

		double size = Math.Min(width, height);
		Point center = new(width / 2.0, height / 2.0);
		double arcThickness = Math.Max(1.8, size * 0.085);
		double arcRadius = (size / 2.0) - (arcThickness / 2.0) - 0.5;
		double bodyRadius = Math.Max(2.0, arcRadius - arcThickness - 1.1);

		int min = Minimum;
		int max = Math.Max(min + 1, Maximum);
		double normalized = Math.Clamp((Value - min) / (double)(max - min), 0.0, 1.0);
		double currentAngle = StartAngleDegrees + (SweepAngleDegrees * normalized);

		bool isHighlighted = IsActive && (_isDragging || IsMouseOver);
		Brush activeArcBrush = IsActive
			? (_isDragging ? DefaultHoverAccentBrush : AccentBrush)
			: InactiveAccentBrush;
		Brush rimBrush = isHighlighted ? DefaultKnobHoverBorderBrush : KnobBorderBrush;
		Brush indicatorBrush = IsActive
			? (_isDragging ? DefaultHoverAccentBrush : AccentBrush)
			: (isHighlighted ? DefaultIndicatorBrush : InactiveAccentBrush);

		Pen trackPen = CreateRoundPen(TrackBrush, arcThickness);
		StreamGeometry trackArc = CreateArcGeometry(center, arcRadius, StartAngleDegrees, StartAngleDegrees + SweepAngleDegrees);
		drawingContext.DrawGeometry(null, trackPen, trackArc);

		if (normalized > 0.001)
		{
			Pen activePen = CreateRoundPen(activeArcBrush, arcThickness);
			StreamGeometry activeArc = CreateArcGeometry(center, arcRadius, StartAngleDegrees, currentAngle);
			drawingContext.DrawGeometry(null, activePen, activeArc);
		}

		Pen rimPen = new(rimBrush, 1.0);
		rimPen.Freeze();
		drawingContext.DrawEllipse(KnobFillBrush, rimPen, center, bodyRadius, bodyRadius);

		Point indicatorStart = PointOnCircle(center, bodyRadius * 0.2, currentAngle);
		Point indicatorEnd = PointOnCircle(center, bodyRadius * 0.82, currentAngle);
		Pen indicatorPen = CreateRoundPen(indicatorBrush, Math.Max(1.5, size * 0.07));
		drawingContext.DrawLine(indicatorPen, indicatorStart, indicatorEnd);
	}

	private void EndDrag()
	{
		if (!_isDragging)
		{
			return;
		}

		_isDragging = false;
		Cursor = Cursors.Hand;
		if (IsMouseCaptured)
		{
			ReleaseMouseCapture();
		}

		InvalidateVisual();
	}

	private void SetSnappedValue(double rawValue)
	{
		int min = Minimum;
		int max = Math.Max(min, Maximum);
		int step = Math.Max(1, Step);
		double clamped = Math.Clamp(rawValue, min, max);
		int snappedOffset = (int)Math.Round((clamped - min) / step, MidpointRounding.AwayFromZero) * step;
		int nextValue = Math.Clamp(min + snappedOffset, min, max);

		if (nextValue != Value)
		{
			SetCurrentValue(ValueProperty, nextValue);
		}
	}

	private static StreamGeometry CreateArcGeometry(Point center, double radius, double startAngleDegrees, double endAngleDegrees)
	{
		Point startPoint = PointOnCircle(center, radius, startAngleDegrees);
		Point endPoint = PointOnCircle(center, radius, endAngleDegrees);
		bool isLargeArc = (endAngleDegrees - startAngleDegrees) > 180.0;

		StreamGeometry geometry = new();
		using (StreamGeometryContext context = geometry.Open())
		{
			context.BeginFigure(startPoint, isFilled: false, isClosed: false);
			context.ArcTo(
				endPoint,
				new Size(radius, radius),
				rotationAngle: 0.0,
				isLargeArc,
				SweepDirection.Clockwise,
				isStroked: true,
				isSmoothJoin: false);
		}

		geometry.Freeze();
		return geometry;
	}

	private static Point PointOnCircle(Point center, double radius, double angleDegrees)
	{
		double radians = angleDegrees * (Math.PI / 180.0);
		return new Point(
			center.X + (radius * Math.Sin(radians)),
			center.Y - (radius * Math.Cos(radians)));
	}

	private static Pen CreateRoundPen(Brush brush, double thickness)
	{
		Pen pen = new(brush, thickness)
		{
			StartLineCap = PenLineCap.Round,
			EndLineCap = PenLineCap.Round
		};
		pen.Freeze();
		return pen;
	}

	private static Brush CreateFrozenBrush(Color color)
	{
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
	}
}