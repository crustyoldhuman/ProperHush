// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using ProperHush.Services;
using ProperHush.ViewModels;

namespace ProperHush.Views;

public partial class MainWindow : Window, ITrayPopupWindow
{
	private static readonly TimeSpan ScrollHighlightDuration = TimeSpan.FromMilliseconds(150);

	public static readonly DependencyProperty IsScrollHighlightedProperty =
		DependencyProperty.RegisterAttached(
			"IsScrollHighlighted",
			typeof(bool),
			typeof(MainWindow),
			new PropertyMetadata(false));

	public static readonly DependencyProperty IsAnimationsEnabledProperty =
		DependencyProperty.Register(
			nameof(IsAnimationsEnabled),
			typeof(bool),
			typeof(MainWindow),
			new PropertyMetadata(true));

	private readonly MainViewModel _viewModel;
	private readonly IWindowsVisualSettingsService _visualSettingsService;
	private readonly TrayPopupController _popupController;
	private readonly DispatcherTimer _hourScrollHighlightTimer;
	private readonly DispatcherTimer _minuteScrollHighlightTimer;
	private Button? _activeHourHighlightButton;
	private Button? _activeMinuteHighlightButton;
	private bool _isClosed;

	public bool AllowClose { get; set; }

	public bool IsAnimationsEnabled
	{
		get => (bool)GetValue(IsAnimationsEnabledProperty);
		private set => SetValue(IsAnimationsEnabledProperty, value);
	}

	Window ITrayPopupWindow.Window => this;

	public bool IsEffectivelyVisible => _popupController.IsEffectivelyVisible;

	public Task ActiveSlideOutTask => _popupController.ActiveSlideOutTask;

	public MainWindow(MainViewModel viewModel, IWindowsVisualSettingsService visualSettingsService)
	{
		InitializeComponent();
		_viewModel = viewModel;
		_visualSettingsService = visualSettingsService;
		DataContext = viewModel;
		IsAnimationsEnabled = _visualSettingsService.IsAnimationsEnabled;
		UpdateWindowShadow();
		_viewModel.ScheduledEventFocusRequested += OnScheduledEventFocusRequested;
		_viewModel.PropertyChanged += OnViewModelPropertyChanged;
		_visualSettingsService.SettingsChanged += OnVisualSettingsChanged;
		_popupController = new TrayPopupController(this, SlideTransform, RootClipGrid, () => _visualSettingsService.IsAnimationsEnabled);
		_hourScrollHighlightTimer = new DispatcherTimer { Interval = ScrollHighlightDuration };
		_hourScrollHighlightTimer.Tick += (_, _) => ClearScrollHighlight(ref _activeHourHighlightButton, _hourScrollHighlightTimer);
		_minuteScrollHighlightTimer = new DispatcherTimer { Interval = ScrollHighlightDuration };
		_minuteScrollHighlightTimer.Tick += (_, _) => ClearScrollHighlight(ref _activeMinuteHighlightButton, _minuteScrollHighlightTimer);
		NightModeStrengthSlider.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnStrengthSliderPreviewMouseLeftButtonDown), handledEventsToo: true);
		VoiceBoostStrengthSlider.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnStrengthSliderPreviewMouseLeftButtonDown), handledEventsToo: true);
		IsVisibleChanged += OnWindowIsVisibleChanged;
	}

	public static bool GetIsScrollHighlighted(DependencyObject element) =>
		(bool)element.GetValue(IsScrollHighlightedProperty);

	public static void SetIsScrollHighlighted(DependencyObject element, bool value) =>
		element.SetValue(IsScrollHighlightedProperty, value);

	public Size GetExpectedSize() => _popupController.GetExpectedSize();

	public void PrepareSlideIn(PopupPlacement placement)
	{
		if (!IsVisible || _popupController.IsSlidingOut)
		{
			ResetViewStateForClose();
		}

		_popupController.PrepareSlideIn(placement);
	}

	public void BeginSlideIn(PopupPlacement placement)
	{
		if (_popupController.IsSlidingOut || WindowState == WindowState.Minimized)
		{
			ResetViewStateForClose();
		}

		_popupController.BeginSlideIn(placement);
	}

	public void UpdatePlacement(PopupPlacement placement) => _popupController.UpdatePlacement(placement);

	public Task BeginSlideOutAsync(PopupPlacement placement)
	{
		ResetKeyboardFocus();
		return _popupController.BeginSlideOutAsync(placement);
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_popupController.ApplyToolWindowStyle();
	}

	protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
	{
		base.OnDpiChanged(oldDpi, newDpi);
		RefreshDpiSensitiveVisuals();
	}

	protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
	{
		if ((HourTextBox.IsKeyboardFocusWithin || MinuteTextBox.IsKeyboardFocusWithin) &&
			(e.OriginalSource is not DependencyObject source ||
			 (!IsDescendantOf(source, HourTextBox) && !IsDescendantOf(source, MinuteTextBox))))
		{
			ResetKeyboardFocus();
		}

		base.OnPreviewMouseDown(e);
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		if (!AllowClose)
		{
			e.Cancel = true;
			_ = _popupController.BeginSlideOutAsync(_popupController.CurrentPlacement);
			return;
		}

		_isClosed = true;
		_viewModel.ScheduledEventFocusRequested -= OnScheduledEventFocusRequested;
		_viewModel.PropertyChanged -= OnViewModelPropertyChanged;
		_visualSettingsService.SettingsChanged -= OnVisualSettingsChanged;
		ClearAllScrollHighlights();
		NotifyWindowVisibility(false);
		_popupController.CompletePendingSlideOut();
		base.OnClosing(e);
	}

	private void RefreshDpiSensitiveVisuals()
	{
		if (_isClosed)
		{
			return;
		}

		RootBorder.Effect = null;
		NightModeButton.Effect = null;
		NightModeLabel.Effect = null;
		VoiceBoostButton.Effect = null;
		VoiceBoostLabel.Effect = null;
		ScheduleNightModeGlyph.Effect = null;
		ScheduleVoiceBoostGlyph.Effect = null;
		InvalidateMeasure();
		InvalidateArrange();

		Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
		{
			if (_isClosed)
			{
				return;
			}

			NightModeButton.ClearValue(EffectProperty);
			NightModeLabel.ClearValue(EffectProperty);
			VoiceBoostButton.ClearValue(EffectProperty);
			VoiceBoostLabel.ClearValue(EffectProperty);
			ScheduleNightModeGlyph.ClearValue(EffectProperty);
			ScheduleVoiceBoostGlyph.ClearValue(EffectProperty);
			UpdateWindowShadow();
			InvalidateVisual();
		});
	}

	private void OnVisualSettingsChanged(object? sender, EventArgs e)
	{
		IsAnimationsEnabled = _visualSettingsService.IsAnimationsEnabled;
		UpdateWindowShadow();
		_popupController.OnAnimationsSettingChanged();

		if (!_visualSettingsService.IsAnimationsEnabled)
		{
			UpdateScheduleToastVisual(_viewModel.IsScheduleToastVisible, animate: false);
		}
	}

	private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == nameof(MainViewModel.IsScheduleToastVisible))
		{
			UpdateScheduleToastVisual(_viewModel.IsScheduleToastVisible, animate: _visualSettingsService.IsAnimationsEnabled);
		}
	}

	private void UpdateWindowShadow()
	{
		RootBorder.Effect = _visualSettingsService.IsWindowShadowEnabled
			? WindowsVisualSettingsService.WindowDropShadowEffect
			: null;
	}

	private void UpdateScheduleToastVisual(bool isVisible, bool animate)
	{
		if (!animate)
		{
			ScheduleToastBorder.BeginAnimation(OpacityProperty, null);
			ScheduleToastTransform.BeginAnimation(TranslateTransform.YProperty, null);
			ScheduleToastBorder.Opacity = isVisible ? 1.0 : 0.0;
			ScheduleToastTransform.Y = isVisible ? 0.0 : 6.0;
			return;
		}

		if (isVisible)
		{
			DoubleAnimation opacityIn = new(1.0, TimeSpan.FromMilliseconds(150));
			DoubleAnimation slideIn = new(0.0, TimeSpan.FromMilliseconds(180))
			{
				EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
			};
			ScheduleToastBorder.BeginAnimation(OpacityProperty, opacityIn, HandoffBehavior.SnapshotAndReplace);
			ScheduleToastTransform.BeginAnimation(TranslateTransform.YProperty, slideIn, HandoffBehavior.SnapshotAndReplace);
		}
		else
		{
			DoubleAnimation opacityOut = new(0.0, TimeSpan.FromMilliseconds(220));
			DoubleAnimation slideOut = new(6.0, TimeSpan.FromMilliseconds(220))
			{
				EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
			};
			ScheduleToastBorder.BeginAnimation(OpacityProperty, opacityOut, HandoffBehavior.SnapshotAndReplace);
			ScheduleToastTransform.BeginAnimation(TranslateTransform.YProperty, slideOut, HandoffBehavior.SnapshotAndReplace);
		}
	}

	private void OnScheduledEventFocusRequested(object? sender, ScheduledEventItemViewModel item)
	{
		FrameworkElement? container = ScheduleEventsItemsControl.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;
		if (container is null)
		{
			ScheduleEventsItemsControl.UpdateLayout();
			container = ScheduleEventsItemsControl.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;
		}

		if (container is not null)
		{
			ScheduleScrollViewer.SmoothBringIntoView(container);
		}
	}

	private void OnWindowIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		NotifyWindowVisibility(IsVisible);
		if (!IsVisible)
		{
			ResetViewStateForClose();
		}
	}

	private void ResetViewStateForClose()
	{
		DeviceComboBox.IsDropDownOpen = false;
		ClearAllScrollHighlights();
		ResetKeyboardFocus();

		if (DataContext is MainViewModel viewModel && viewModel.ResetToControlsTabCommand.CanExecute(null))
		{
			viewModel.ResetToControlsTabCommand.Execute(null);
		}

		ScheduleScrollViewer.ResetToTop();
	}

	private void NotifyWindowVisibility(bool isVisible)
	{
		if (DataContext is MainViewModel viewModel && viewModel.SetWindowVisibleCommand.CanExecute(isVisible))
		{
			viewModel.SetWindowVisibleCommand.Execute(isVisible);
		}
	}

	private void ResetKeyboardFocus()
	{
		if (IsVisible)
		{
			if (IsKeyboardFocusWithin && !ReferenceEquals(Keyboard.FocusedElement, this))
			{
				Keyboard.Focus(this);
				FocusManager.SetFocusedElement(this, this);
			}
			else if (!IsKeyboardFocusWithin)
			{
				FocusManager.SetFocusedElement(this, null);
			}

			return;
		}

		if (IsKeyboardFocusWithin)
		{
			Keyboard.ClearFocus();
		}

		FocusManager.SetFocusedElement(this, null);
	}

	private void OnMainTabControlSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (ReferenceEquals(e.OriginalSource, sender))
		{
			ResetKeyboardFocus();
		}
	}

	private void OnTabZonePreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Delta == 0)
		{
			return;
		}

		if (DataContext is MainViewModel viewModel && viewModel.ToggleTabCommand.CanExecute(null))
		{
			viewModel.ToggleTabCommand.Execute(null);
			e.Handled = true;
		}
	}

	private void OnDeviceComboBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Delta == 0 || sender is not ComboBox comboBox || comboBox.IsDropDownOpen || comboBox.Items.Count <= 1)
		{
			return;
		}

		int nextIndex = Math.Clamp(comboBox.SelectedIndex + (e.Delta > 0 ? -1 : 1), 0, comboBox.Items.Count - 1);
		if (nextIndex != comboBox.SelectedIndex)
		{
			comboBox.SelectedIndex = nextIndex;
		}

		e.Handled = true;
	}

	private void OnNightModeZonePreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		AdjustStrengthSlider(NightModeStrengthSlider, e);
	}

	private void OnVoiceBoostZonePreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		AdjustStrengthSlider(VoiceBoostStrengthSlider, e);
	}

	private static void AdjustStrengthSlider(Slider slider, MouseWheelEventArgs e)
	{
		if (e.Delta == 0 || !slider.IsVisible || !slider.IsEnabled)
		{
			return;
		}

		double step = e.Delta > 0 ? slider.SmallChange : -slider.SmallChange;
		slider.Value = Math.Clamp(slider.Value + step, slider.Minimum, slider.Maximum);
		e.Handled = true;
	}

	private static void OnStrengthSliderPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (!e.Handled ||
			sender is not Slider slider ||
			!slider.IsMoveToPointEnabled ||
			!slider.IsVisible ||
			!slider.IsEnabled ||
			slider.Template?.FindName("PART_Track", slider) is not Track track ||
			track.Thumb is not Thumb thumb ||
			thumb.IsDragging ||
			thumb.IsMouseOver ||
			IsDescendantOf(e.OriginalSource as DependencyObject, thumb))
		{
			return;
		}

		slider.UpdateLayout();

		MouseButtonEventArgs thumbMouseDown = new(e.MouseDevice, e.Timestamp, e.ChangedButton, e.StylusDevice)
		{
			RoutedEvent = MouseLeftButtonDownEvent,
			Source = thumb
		};
		thumb.RaiseEvent(thumbMouseDown);
	}

	private void OnHourZonePreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Delta == 0 || DataContext is not MainViewModel viewModel)
		{
			return;
		}

		StepTimeField(
			e.Delta > 0,
			viewModel.IncrementHourCommand,
			viewModel.DecrementHourCommand,
			IncrementHourButton,
			DecrementHourButton,
			HourTextBox,
			ref _activeHourHighlightButton,
			_hourScrollHighlightTimer);
		e.Handled = true;
	}

	private void OnMinuteZonePreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Delta == 0 || DataContext is not MainViewModel viewModel)
		{
			return;
		}

		StepTimeField(
			e.Delta > 0,
			viewModel.IncrementMinuteCommand,
			viewModel.DecrementMinuteCommand,
			IncrementMinuteButton,
			DecrementMinuteButton,
			MinuteTextBox,
			ref _activeMinuteHighlightButton,
			_minuteScrollHighlightTimer);
		e.Handled = true;
	}

	private void OnNewEventNightModeStrengthPreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Delta == 0 || DataContext is not MainViewModel viewModel)
		{
			return;
		}

		int direction = e.Delta > 0 ? 1 : -1;
		if (viewModel.StepNewEventNightModeStrengthCommand.CanExecute(direction))
		{
			viewModel.StepNewEventNightModeStrengthCommand.Execute(direction);
			e.Handled = true;
		}
	}

	private void OnNewEventVoiceBoostStrengthPreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Delta == 0 || DataContext is not MainViewModel viewModel)
		{
			return;
		}

		int direction = e.Delta > 0 ? 1 : -1;
		if (viewModel.StepNewEventVoiceBoostStrengthCommand.CanExecute(direction))
		{
			viewModel.StepNewEventVoiceBoostStrengthCommand.Execute(direction);
			e.Handled = true;
		}
	}

	private void OnTimeTextBoxGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (sender is TextBox textBox && Mouse.LeftButton != MouseButtonState.Pressed)
		{
			textBox.CaretIndex = textBox.Text.Length;
			textBox.SelectionLength = 0;
		}
	}

	private void OnHourTextBoxLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (DataContext is MainViewModel viewModel && viewModel.NormalizeHourCommand.CanExecute(null))
		{
			viewModel.NormalizeHourCommand.Execute(null);
		}
	}

	private void OnMinuteTextBoxLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (DataContext is MainViewModel viewModel && viewModel.NormalizeMinuteCommand.CanExecute(null))
		{
			viewModel.NormalizeMinuteCommand.Execute(null);
		}
	}

	private void OnTimeTextBoxPreviewTextInput(object sender, TextCompositionEventArgs e)
	{
		e.Handled = true;

		if (sender is not TextBox textBox ||
			DataContext is not MainViewModel viewModel ||
			!IsDigitsOnly(e.Text))
		{
			return;
		}

		ApplyDigitsToTimeTextBox(textBox, viewModel, e.Text);
	}

	private void OnTimeTextBoxPasting(object sender, DataObjectPastingEventArgs e)
	{
		e.CancelCommand();

		if (sender is not TextBox textBox ||
			DataContext is not MainViewModel viewModel ||
			!e.DataObject.GetDataPresent(DataFormats.UnicodeText) ||
			e.DataObject.GetData(DataFormats.UnicodeText) is not string pastedText)
		{
			return;
		}

		string trimmed = pastedText.Trim();
		if (!IsDigitsOnly(trimmed))
		{
			return;
		}

		ApplyDigitsToTimeTextBox(textBox, viewModel, trimmed);
	}

	private void OnHourTextBoxPreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (HandleCommonTimeKeyDown(sender, e))
		{
			return;
		}

		if (DataContext is not MainViewModel viewModel)
		{
			return;
		}

		if (e.Key is Key.Up or Key.Down)
		{
			StepTimeField(
				e.Key == Key.Up,
				viewModel.IncrementHourCommand,
				viewModel.DecrementHourCommand,
				IncrementHourButton,
				DecrementHourButton,
				HourTextBox,
				ref _activeHourHighlightButton,
				_hourScrollHighlightTimer);
			e.Handled = true;
		}
		else if (e.Key == Key.Enter)
		{
			if (viewModel.NormalizeHourCommand.CanExecute(null))
			{
				viewModel.NormalizeHourCommand.Execute(null);
			}

			HourTextBox.CaretIndex = HourTextBox.Text.Length;
			HourTextBox.SelectionLength = 0;
			e.Handled = true;
		}
	}

	private void OnMinuteTextBoxPreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (HandleCommonTimeKeyDown(sender, e))
		{
			return;
		}

		if (DataContext is not MainViewModel viewModel)
		{
			return;
		}

		if (e.Key is Key.Up or Key.Down)
		{
			StepTimeField(
				e.Key == Key.Up,
				viewModel.IncrementMinuteCommand,
				viewModel.DecrementMinuteCommand,
				IncrementMinuteButton,
				DecrementMinuteButton,
				MinuteTextBox,
				ref _activeMinuteHighlightButton,
				_minuteScrollHighlightTimer);
			e.Handled = true;
		}
		else if (e.Key == Key.Enter)
		{
			if (viewModel.NormalizeMinuteCommand.CanExecute(null))
			{
				viewModel.NormalizeMinuteCommand.Execute(null);
			}

			MinuteTextBox.CaretIndex = MinuteTextBox.Text.Length;
			MinuteTextBox.SelectionLength = 0;
			e.Handled = true;
		}
	}

	private static bool HandleCommonTimeKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Space)
		{
			e.Handled = true;
			return true;
		}

		if (e.Key == Key.Back &&
			sender is TextBox textBox &&
			textBox.SelectionLength == 0 &&
			textBox.CaretIndex == 0 &&
			textBox.Text.Length > 0)
		{
			textBox.Text = textBox.Text[..^1];
			textBox.CaretIndex = textBox.Text.Length;
			e.Handled = true;
			return true;
		}

		return false;
	}

	private void ApplyDigitsToTimeTextBox(TextBox textBox, MainViewModel viewModel, string digits)
	{
		ICommand command = ReferenceEquals(textBox, HourTextBox)
			? viewModel.InputHourDigitCommand
			: viewModel.InputMinuteDigitCommand;

		int selectionStart = textBox.SelectionStart;
		int selectionLength = textBox.SelectionLength;

		foreach (char digit in digits)
		{
			TimeDigitInput input = new(digit, selectionStart, selectionLength);
			if (command.CanExecute(input))
			{
				command.Execute(input);
			}

			selectionStart = textBox.Text.Length;
			selectionLength = 0;
		}

		textBox.CaretIndex = textBox.Text.Length;
		textBox.SelectionLength = 0;
	}

	private static void StepTimeField(
		bool isIncreasing,
		ICommand incrementCommand,
		ICommand decrementCommand,
		Button incrementButton,
		Button decrementButton,
		TextBox textBox,
		ref Button? activeHighlightButton,
		DispatcherTimer highlightTimer)
	{
		ICommand command = isIncreasing ? incrementCommand : decrementCommand;
		if (command.CanExecute(null))
		{
			command.Execute(null);
			Button targetButton = isIncreasing ? incrementButton : decrementButton;
			TriggerScrollHighlight(targetButton, ref activeHighlightButton, highlightTimer);

			if (textBox.IsKeyboardFocusWithin)
			{
				textBox.CaretIndex = textBox.Text.Length;
				textBox.SelectionLength = 0;
			}
		}
	}

	private static bool IsDescendantOf(DependencyObject? source, DependencyObject ancestor)
	{
		DependencyObject? current = source;
		while (current is not null)
		{
			if (ReferenceEquals(current, ancestor))
			{
				return true;
			}

			current = current is Visual or Visual3D
				? VisualTreeHelper.GetParent(current)
				: LogicalTreeHelper.GetParent(current);
		}

		return false;
	}

	private static bool IsDigitsOnly(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}

		foreach (char ch in text)
		{
			if (ch is < '0' or > '9')
			{
				return false;
			}
		}

		return true;
	}

	private static void TriggerScrollHighlight(Button targetButton, ref Button? activeButton, DispatcherTimer timer)
	{
		if (activeButton is not null && !ReferenceEquals(activeButton, targetButton))
		{
			SetIsScrollHighlighted(activeButton, false);
		}

		activeButton = targetButton;
		SetIsScrollHighlighted(targetButton, true);
		timer.Stop();
		timer.Start();
	}

	private static void ClearScrollHighlight(ref Button? activeButton, DispatcherTimer timer)
	{
		timer.Stop();
		if (activeButton is not null)
		{
			SetIsScrollHighlighted(activeButton, false);
			activeButton = null;
		}
	}

	private void ClearAllScrollHighlights()
	{
		ClearScrollHighlight(ref _activeHourHighlightButton, _hourScrollHighlightTimer);
		ClearScrollHighlight(ref _activeMinuteHighlightButton, _minuteScrollHighlightTimer);
	}
}