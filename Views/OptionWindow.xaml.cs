// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Resources;
using System.Windows.Threading;
using ProperHush.Services;
using ProperHush.ViewModels;

namespace ProperHush.Views;

public partial class OptionWindow : Window
{
	private const string AppIconUri = "pack://application:,,,/Assets/ProperHush.ico";
	private const string HoverAppIconUri = "pack://application:,,,/Assets/ProperHushFace.ico";
	private const double ZoomOutScale = 1.06;
	private static readonly Duration OpenAnimationDuration = new(TimeSpan.FromMilliseconds(180));
	private static readonly Duration CloseAnimationDuration = new(TimeSpan.FromMilliseconds(150));
	private static readonly Duration IconFadeDuration = new(TimeSpan.FromMilliseconds(200));

	private readonly OptionViewModel _viewModel;
	private readonly IWindowsVisualSettingsService _visualSettingsService;
	private bool _isClosing;
	private int _animationGeneration;

	public bool AllowImmediateClose { get; set; }

	public OptionWindow(OptionViewModel viewModel, IWindowsVisualSettingsService visualSettingsService)
	{
		InitializeComponent();
		_viewModel = viewModel;
		_visualSettingsService = visualSettingsService;
		DataContext = viewModel;
		UpdateWindowShadow();
		if (!_visualSettingsService.IsAnimationsEnabled)
		{
			RootBorder.Opacity = 1.0;
			CardScaleTransform.ScaleX = 1.0;
			CardScaleTransform.ScaleY = 1.0;
		}

		_viewModel.CloseRequested += OnCloseRequested;
		_visualSettingsService.SettingsChanged += OnVisualSettingsChanged;
		Loaded += OnWindowLoaded;
		LoadHighResAppIcons();
	}

	public void CancelCloseAndFadeIn()
	{
		if (!_isClosing)
		{
			return;
		}

		BeginOpenAnimation();
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		if (!AllowImmediateClose)
		{
			if (!_visualSettingsService.IsAnimationsEnabled)
			{
				AllowImmediateClose = true;
				base.OnClosing(e);
				return;
			}

			e.Cancel = true;
			if (!_isClosing)
			{
				BeginCloseAnimation();
			}

			return;
		}

		base.OnClosing(e);
	}

	protected override void OnClosed(EventArgs e)
	{
		Loaded -= OnWindowLoaded;
		_viewModel.CloseRequested -= OnCloseRequested;
		_visualSettingsService.SettingsChanged -= OnVisualSettingsChanged;
		base.OnClosed(e);
	}

	private void OnWindowLoaded(object sender, RoutedEventArgs e)
	{
		if (!_visualSettingsService.IsAnimationsEnabled)
		{
			BeginOpenAnimation();
			return;
		}

		Dispatcher.BeginInvoke(DispatcherPriority.Loaded, BeginOpenAnimation);
	}

	private void OnVisualSettingsChanged(object? sender, EventArgs e)
	{
		UpdateWindowShadow();

		if (_visualSettingsService.IsAnimationsEnabled)
		{
			return;
		}

		_animationGeneration++;
		RootBorder.BeginAnimation(OpacityProperty, null);
		CardScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
		CardScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
		HoverAppIconImage.BeginAnimation(OpacityProperty, null);
		HoverAppIconImage.Opacity = HoverAppIconImage.Opacity >= 0.5 ? 1.0 : 0.0;

		if (_isClosing)
		{
			AllowImmediateClose = true;
			Close();
			return;
		}

		RootBorder.Opacity = 1.0;
		CardScaleTransform.ScaleX = 1.0;
		CardScaleTransform.ScaleY = 1.0;
	}

	private void UpdateWindowShadow()
	{
		RootBorder.Effect = _visualSettingsService.IsWindowShadowEnabled
			? WindowsVisualSettingsService.WindowDropShadowEffect
			: null;
	}

	private void OnCloseRequested(object? sender, EventArgs e)
	{
		Close();
	}

	private void OnTitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ChangedButton == MouseButton.Left && e.ClickCount == 1)
		{
			DragMove();
		}
	}

	private void OnMinimizeButtonClick(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	private void OnAppIconMouseEnter(object sender, MouseEventArgs e)
	{
		if (HoverAppIconImage.Source is null)
		{
			return;
		}

		AnimateIconCrossfade(showHoverIcon: true);
	}

	private void OnAppIconMouseLeave(object sender, MouseEventArgs e)
	{
		AnimateIconCrossfade(showHoverIcon: false);
	}

	private void AnimateIconCrossfade(bool showHoverIcon)
	{
		if (!_visualSettingsService.IsAnimationsEnabled)
		{
			HoverAppIconImage.BeginAnimation(OpacityProperty, null);
			HoverAppIconImage.Opacity = showHoverIcon ? 1.0 : 0.0;
			return;
		}

		DoubleAnimation hoverFade = new(showHoverIcon ? 1.0 : 0.0, IconFadeDuration)
		{
			EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
		};

		HoverAppIconImage.BeginAnimation(OpacityProperty, hoverFade, HandoffBehavior.SnapshotAndReplace);
	}

	private void BeginOpenAnimation()
	{
		int generation = ++_animationGeneration;
		_isClosing = false;
		IsHitTestVisible = true;

		if (!_visualSettingsService.IsAnimationsEnabled)
		{
			RootBorder.BeginAnimation(OpacityProperty, null);
			CardScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
			CardScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
			RootBorder.Opacity = 1.0;
			CardScaleTransform.ScaleX = 1.0;
			CardScaleTransform.ScaleY = 1.0;
			return;
		}

		double startOpacity = RootBorder.Opacity;
		double startScaleX = CardScaleTransform.ScaleX;
		double startScaleY = CardScaleTransform.ScaleY;
		CubicEase easeOut = new() { EasingMode = EasingMode.EaseOut };

		DoubleAnimation opacityAnimation = new(startOpacity, 1.0, OpenAnimationDuration)
		{
			EasingFunction = easeOut,
			FillBehavior = FillBehavior.Stop
		};
		DoubleAnimation scaleXAnimation = new(startScaleX, 1.0, OpenAnimationDuration)
		{
			EasingFunction = easeOut,
			FillBehavior = FillBehavior.Stop
		};
		DoubleAnimation scaleYAnimation = new(startScaleY, 1.0, OpenAnimationDuration)
		{
			EasingFunction = easeOut,
			FillBehavior = FillBehavior.Stop
		};

		opacityAnimation.Completed += (_, _) =>
		{
			if (generation != _animationGeneration)
			{
				return;
			}

			RootBorder.BeginAnimation(OpacityProperty, null);
			CardScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
			CardScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
			RootBorder.Opacity = 1.0;
			CardScaleTransform.ScaleX = 1.0;
			CardScaleTransform.ScaleY = 1.0;
		};

		RootBorder.Opacity = 1.0;
		CardScaleTransform.ScaleX = 1.0;
		CardScaleTransform.ScaleY = 1.0;

		RootBorder.BeginAnimation(OpacityProperty, opacityAnimation, HandoffBehavior.SnapshotAndReplace);
		CardScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleXAnimation, HandoffBehavior.SnapshotAndReplace);
		CardScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleYAnimation, HandoffBehavior.SnapshotAndReplace);
	}

	private void BeginCloseAnimation()
	{
		int generation = ++_animationGeneration;
		_isClosing = true;
		IsHitTestVisible = false;

		if (!_visualSettingsService.IsAnimationsEnabled)
		{
			RootBorder.BeginAnimation(OpacityProperty, null);
			CardScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
			CardScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
			AllowImmediateClose = true;
			Close();
			return;
		}

		double startOpacity = RootBorder.Opacity;
		double startScaleX = CardScaleTransform.ScaleX;
		double startScaleY = CardScaleTransform.ScaleY;
		CubicEase easeIn = new() { EasingMode = EasingMode.EaseIn };

		DoubleAnimation opacityAnimation = new(startOpacity, 0.0, CloseAnimationDuration)
		{
			EasingFunction = easeIn,
			FillBehavior = FillBehavior.HoldEnd
		};
		DoubleAnimation scaleXAnimation = new(startScaleX, ZoomOutScale, CloseAnimationDuration)
		{
			EasingFunction = easeIn,
			FillBehavior = FillBehavior.HoldEnd
		};
		DoubleAnimation scaleYAnimation = new(startScaleY, ZoomOutScale, CloseAnimationDuration)
		{
			EasingFunction = easeIn,
			FillBehavior = FillBehavior.HoldEnd
		};

		opacityAnimation.Completed += (_, _) =>
		{
			if (generation != _animationGeneration)
			{
				return;
			}

			AllowImmediateClose = true;
			Close();
		};

		RootBorder.BeginAnimation(OpacityProperty, opacityAnimation, HandoffBehavior.SnapshotAndReplace);
		CardScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleXAnimation, HandoffBehavior.SnapshotAndReplace);
		CardScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleYAnimation, HandoffBehavior.SnapshotAndReplace);
	}

	private void LoadHighResAppIcons()
	{
		BitmapFrame? defaultFrame = LoadHighestResolutionIconFrame(AppIconUri);
		if (defaultFrame is not null)
		{
			AppIconImage.Source = defaultFrame;
		}

		BitmapFrame? hoverFrame = LoadHighestResolutionIconFrame(HoverAppIconUri);
		if (hoverFrame is not null)
		{
			HoverAppIconImage.Source = hoverFrame;
		}
	}

	private static BitmapFrame? LoadHighestResolutionIconFrame(string iconUri)
	{
		try
		{
			StreamResourceInfo? resourceInfo = Application.GetResourceStream(new Uri(iconUri, UriKind.Absolute));
			if (resourceInfo is null)
			{
				return null;
			}

			using Stream stream = resourceInfo.Stream;
			IconBitmapDecoder decoder = new(
				stream,
				BitmapCreateOptions.PreservePixelFormat,
				BitmapCacheOption.OnLoad);

			return decoder.Frames
				.OrderByDescending(f => f.PixelWidth)
				.FirstOrDefault();
		}
		catch (Exception)
		{
			return null;
		}
	}
}