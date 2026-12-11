// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ProperHush.Services;

namespace ProperHush.Views.Controls;

public sealed class AnimatedStackPanel : Panel
{
	private const double PositionEpsilon = 0.5;
	private const double EnterInitialScale = 0.96;
	private static readonly TimeSpan RepositionDuration = TimeSpan.FromMilliseconds(240);
	private static readonly TimeSpan EnterDelayWhenShifting = TimeSpan.FromMilliseconds(40);
	private static readonly TimeSpan EnterDuration = TimeSpan.FromMilliseconds(200);
	private static readonly CubicEase EaseOut = CreateFrozenEase();

	public static readonly DependencyProperty IsAnimationsEnabledProperty =
		DependencyProperty.Register(
			nameof(IsAnimationsEnabled),
			typeof(bool),
			typeof(AnimatedStackPanel),
			new PropertyMetadata(true, OnIsAnimationsEnabledChanged));

	private Dictionary<object, ItemLayoutState> _layoutStates = new(ReferenceEqualityComparer.Instance);
	private Dictionary<object, ItemLayoutState> _nextLayoutStates = new(ReferenceEqualityComparer.Instance);
	private readonly List<ChildArrangeInfo> _arrangeInfos = [];
	private bool _hasCompletedInitialArrange;

	public bool IsAnimationsEnabled
	{
		get => (bool)GetValue(IsAnimationsEnabledProperty);
		set => SetValue(IsAnimationsEnabledProperty, value);
	}

	public AnimatedStackPanel()
	{
		SetResourceReference(IsAnimationsEnabledProperty, WindowsVisualSettingsService.AreAnimationsEnabledResourceKey);
		IsVisibleChanged += OnIsVisibleChanged;
		Unloaded += OnUnloaded;
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		double totalHeight = 0.0;
		double maxWidth = 0.0;
		Size childAvailableSize = new(availableSize.Width, double.PositiveInfinity);

		UIElementCollection children = InternalChildren;
		for (int i = 0; i < children.Count; i++)
		{
			UIElement child = children[i];
			child.Measure(childAvailableSize);
			Size desired = child.DesiredSize;
			totalHeight += desired.Height;
			if (desired.Width > maxWidth)
			{
				maxWidth = desired.Width;
			}
		}

		return new Size(maxWidth, totalHeight);
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		UIElementCollection children = InternalChildren;
		_arrangeInfos.Clear();
		_nextLayoutStates.Clear();

		double currentTop = 0.0;
		bool anySiblingMoved = false;

		for (int i = 0; i < children.Count; i++)
		{
			UIElement child = children[i];
			double childHeight = child.DesiredSize.Height;
			child.Arrange(new Rect(0.0, currentTop, finalSize.Width, childHeight));

			object key = GetItemKey(child);
			bool hasPrevious = _layoutStates.TryGetValue(key, out ItemLayoutState previousState);
			bool moved = hasPrevious && Math.Abs(previousState.ArrangedTop - currentTop) > PositionEpsilon;
			if (moved)
			{
				anySiblingMoved = true;
			}

			_arrangeInfos.Add(new ChildArrangeInfo(child, currentTop, hasPrevious, moved, previousState));
			_nextLayoutStates[key] = new ItemLayoutState(currentTop, child);
			currentTop += childHeight;
		}

		if (!IsVisible || !_hasCompletedInitialArrange)
		{
			for (int i = 0; i < _arrangeInfos.Count; i++)
			{
				ResetChildVisualState(_arrangeInfos[i].Child);
			}

			SwapLayoutStates();
			if (IsVisible)
			{
				_hasCompletedInitialArrange = true;
			}

			return finalSize;
		}

		if (!IsAnimationsEnabled)
		{
			for (int i = 0; i < _arrangeInfos.Count; i++)
			{
				ResetChildVisualState(_arrangeInfos[i].Child);
			}

			SwapLayoutStates();
			return finalSize;
		}

		for (int i = 0; i < _arrangeInfos.Count; i++)
		{
			ChildArrangeInfo info = _arrangeInfos[i];
			if (info.HasPrevious)
			{
				SetZIndexIfChanged(info.Child, 1);
				if (info.Moved)
				{
					double previousVisualOffset = GetCurrentTranslateY(info.PreviousState.Element);
					double startOffset = (info.PreviousState.ArrangedTop + previousVisualOffset) - info.NewTop;
					AnimateReposition(info.Child, startOffset);
				}
			}
			else
			{
				SetZIndexIfChanged(info.Child, 0);
				AnimateEnter(info.Child, delayForShiftingSiblings: anySiblingMoved);
			}
		}

		SwapLayoutStates();
		return finalSize;
	}

	private static void OnIsAnimationsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		if (d is AnimatedStackPanel panel && !(bool)e.NewValue)
		{
			panel.ClearAllChildAnimations();
		}
	}

	private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		if (!IsVisible)
		{
			ResetTracking();
		}
	}

	private void OnUnloaded(object sender, RoutedEventArgs e)
	{
		ResetTracking();
	}

	private void SwapLayoutStates()
	{
		(_layoutStates, _nextLayoutStates) = (_nextLayoutStates, _layoutStates);
		_nextLayoutStates.Clear();
	}

	private void ResetTracking()
	{
		ClearAllChildAnimations();
		_layoutStates.Clear();
		_nextLayoutStates.Clear();
		_arrangeInfos.Clear();
		_hasCompletedInitialArrange = false;
	}

	private void ClearAllChildAnimations()
	{
		UIElementCollection children = InternalChildren;
		for (int i = 0; i < children.Count; i++)
		{
			ResetChildVisualState(children[i]);
		}
	}

	private static object GetItemKey(UIElement child)
	{
		if (child is ContentPresenter presenter && presenter.Content is not null)
		{
			return presenter.Content;
		}

		return child;
	}

	private static void AnimateReposition(UIElement child, double startOffset)
	{
		(_, TranslateTransform translate) = EnsureChildTransforms(child);
		translate.Y = 0.0;

		DoubleAnimation anim = new(startOffset, 0.0, RepositionDuration)
		{
			EasingFunction = EaseOut,
			FillBehavior = FillBehavior.Stop
		};
		anim.Freeze();
		translate.BeginAnimation(TranslateTransform.YProperty, anim, HandoffBehavior.SnapshotAndReplace);
	}

	private static void AnimateEnter(UIElement child, bool delayForShiftingSiblings)
	{
		(ScaleTransform scale, TranslateTransform translate) = EnsureChildTransforms(child);
		translate.BeginAnimation(TranslateTransform.YProperty, null);
		translate.Y = 0.0;

		child.Opacity = 1.0;
		scale.ScaleX = 1.0;
		scale.ScaleY = 1.0;

		if (delayForShiftingSiblings)
		{
			KeyTime holdEnd = KeyTime.FromTimeSpan(EnterDelayWhenShifting);
			KeyTime animEnd = KeyTime.FromTimeSpan(EnterDelayWhenShifting + EnterDuration);

			DoubleAnimationUsingKeyFrames opacityAnim = new() { FillBehavior = FillBehavior.Stop };
			opacityAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
			opacityAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, holdEnd));
			opacityAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, animEnd, EaseOut));
			opacityAnim.Freeze();
			child.BeginAnimation(OpacityProperty, opacityAnim, HandoffBehavior.SnapshotAndReplace);

			DoubleAnimationUsingKeyFrames scaleAnim = new() { FillBehavior = FillBehavior.Stop };
			scaleAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(EnterInitialScale, KeyTime.FromTimeSpan(TimeSpan.Zero)));
			scaleAnim.KeyFrames.Add(new LinearDoubleKeyFrame(EnterInitialScale, holdEnd));
			scaleAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, animEnd, EaseOut));
			scaleAnim.Freeze();
			scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim, HandoffBehavior.SnapshotAndReplace);
			scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim, HandoffBehavior.SnapshotAndReplace);
		}
		else
		{
			DoubleAnimation opacityAnim = new(0.0, 1.0, EnterDuration)
			{
				EasingFunction = EaseOut,
				FillBehavior = FillBehavior.Stop
			};
			opacityAnim.Freeze();
			child.BeginAnimation(OpacityProperty, opacityAnim, HandoffBehavior.SnapshotAndReplace);

			DoubleAnimation scaleAnim = new(EnterInitialScale, 1.0, EnterDuration)
			{
				EasingFunction = EaseOut,
				FillBehavior = FillBehavior.Stop
			};
			scaleAnim.Freeze();
			scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim, HandoffBehavior.SnapshotAndReplace);
			scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim, HandoffBehavior.SnapshotAndReplace);
		}
	}

	private static (ScaleTransform Scale, TranslateTransform Translate) EnsureChildTransforms(UIElement child)
	{
		if (child.RenderTransform is TransformGroup group &&
			group.Children.Count == 2 &&
			group.Children[0] is ScaleTransform existingScale &&
			group.Children[1] is TranslateTransform existingTranslate)
		{
			return (existingScale, existingTranslate);
		}

		ScaleTransform scale = new(1.0, 1.0);
		TranslateTransform translate = new(0.0, 0.0);
		TransformGroup newGroup = new();
		newGroup.Children.Add(scale);
		newGroup.Children.Add(translate);

		child.RenderTransformOrigin = new Point(0.5, 0.5);
		child.RenderTransform = newGroup;
		return (scale, translate);
	}

	private static double GetCurrentTranslateY(UIElement? child)
	{
		if (child?.RenderTransform is TransformGroup group &&
			group.Children.Count == 2 &&
			group.Children[1] is TranslateTransform translate)
		{
			return translate.Y;
		}

		return 0.0;
	}

	private static void ResetChildVisualState(UIElement child)
	{
		child.BeginAnimation(OpacityProperty, null);
		if (child.Opacity != 1.0)
		{
			child.Opacity = 1.0;
		}

		if (child.RenderTransform is TransformGroup group &&
			group.Children.Count == 2 &&
			group.Children[0] is ScaleTransform scale &&
			group.Children[1] is TranslateTransform translate)
		{
			scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
			scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
			translate.BeginAnimation(TranslateTransform.YProperty, null);
			scale.ScaleX = 1.0;
			scale.ScaleY = 1.0;
			translate.Y = 0.0;
		}
	}

	private static void SetZIndexIfChanged(UIElement child, int zIndex)
	{
		if (GetZIndex(child) != zIndex)
		{
			SetZIndex(child, zIndex);
		}
	}

	private static CubicEase CreateFrozenEase()
	{
		CubicEase ease = new() { EasingMode = EasingMode.EaseOut };
		ease.Freeze();
		return ease;
	}

	private readonly record struct ItemLayoutState(double ArrangedTop, UIElement Element);

	private readonly record struct ChildArrangeInfo(
		UIElement Child,
		double NewTop,
		bool HasPrevious,
		bool Moved,
		ItemLayoutState PreviousState);
}