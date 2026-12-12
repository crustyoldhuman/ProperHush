// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;
using System.Windows;
using ProperHush.Services;
using ProperHush.ViewModels;

namespace ProperHush.Views;

public partial class TrayMenu : Window, ITrayPopupWindow
{
	private readonly IWindowsVisualSettingsService _visualSettingsService;
	private readonly TrayPopupController _popupController;

	public bool AllowClose { get; set; }

	Window ITrayPopupWindow.Window => this;

	public bool IsEffectivelyVisible => _popupController.IsEffectivelyVisible;

	public Task ActiveSlideOutTask => _popupController.ActiveSlideOutTask;

	public TrayMenu(TrayViewModel viewModel, IWindowsVisualSettingsService visualSettingsService)
	{
		InitializeComponent();
		_visualSettingsService = visualSettingsService;
		DataContext = viewModel;
		UpdateWindowShadow();
		_visualSettingsService.SettingsChanged += OnVisualSettingsChanged;
		_popupController = new TrayPopupController(this, SlideTransform, RootClipGrid, () => _visualSettingsService.IsAnimationsEnabled);
	}

	public Size GetExpectedSize() => _popupController.GetExpectedSize();

	public void PrepareSlideIn(PopupPlacement placement) => _popupController.PrepareSlideIn(placement);

	public void BeginSlideIn(PopupPlacement placement) => _popupController.BeginSlideIn(placement);

	public void UpdatePlacement(PopupPlacement placement) => _popupController.UpdatePlacement(placement);

	public Task BeginSlideOutAsync(PopupPlacement placement) => _popupController.BeginSlideOutAsync(placement);

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_popupController.ApplyToolWindowStyle();
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		if (!AllowClose)
		{
			e.Cancel = true;
			_ = _popupController.BeginSlideOutAsync(_popupController.CurrentPlacement);
			return;
		}

		_visualSettingsService.SettingsChanged -= OnVisualSettingsChanged;
		_popupController.CompletePendingSlideOut();
		base.OnClosing(e);
	}

	private void OnVisualSettingsChanged(object? sender, EventArgs e)
	{
		UpdateWindowShadow();
		_popupController.OnAnimationsSettingChanged();
	}

	private void UpdateWindowShadow()
	{
		RootBorder.Effect = _visualSettingsService.IsWindowShadowEnabled
			? WindowsVisualSettingsService.WindowDropShadowEffect
			: null;
	}
}