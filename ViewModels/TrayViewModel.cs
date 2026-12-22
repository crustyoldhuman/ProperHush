// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProperHush.Models;
using ProperHush.Services;

namespace ProperHush.ViewModels;

public partial class TrayViewModel : ObservableObject
{
	private const int DoubleClickSuppressMs = 350;

	private readonly IEapoConfigService _eapoConfigService;
	private readonly IWindowService _windowService;
	private long _suppressLeftClicksUntilTick;
	private long _suppressRightClicksUntilTick;

	[ObservableProperty]
	public partial bool IsAnyModeActive { get; set; }

	[ObservableProperty]
	public partial string ToolTipText { get; set; }

	public TrayViewModel(IEapoConfigService eapoConfigService, IWindowService windowService)
	{
		_eapoConfigService = eapoConfigService;
		_windowService = windowService;
		_eapoConfigService.StateChanged += OnEapoStateChanged;

		SoundMode initialMode = _eapoConfigService.CurrentState.ActiveMode;
		IsAnyModeActive = initialMode != SoundMode.Off;
		ToolTipText = FormatToolTip(initialMode);
	}

	[RelayCommand]
	private void ToggleMainWindow()
	{
		long now = Environment.TickCount64;
		if (now < _suppressLeftClicksUntilTick)
		{
			return;
		}

		_suppressLeftClicksUntilTick = now + DoubleClickSuppressMs;
		_windowService.ToggleMainWindow();
	}

	[RelayCommand]
	private void ToggleTrayMenu()
	{
		long now = Environment.TickCount64;
		if (now < _suppressRightClicksUntilTick)
		{
			return;
		}

		_suppressRightClicksUntilTick = now + DoubleClickSuppressMs;
		_windowService.ToggleTrayMenu();
	}

	[RelayCommand]
	private void SwallowDoubleClick()
	{
		_suppressLeftClicksUntilTick = Environment.TickCount64 + DoubleClickSuppressMs;
	}

	[RelayCommand]
	private void ShowOptions()
	{
		_windowService.ShowOptionWindow();
	}

	[RelayCommand]
	private void ExitApplication()
	{
		_windowService.ExitApplication();
	}

	public void RefreshState()
	{
		SoundMode currentMode = _eapoConfigService.CurrentState.ActiveMode;
		IsAnyModeActive = currentMode != SoundMode.Off;
		ToolTipText = FormatToolTip(currentMode);
	}

	private void OnEapoStateChanged(object? sender, SoundModeState state)
	{
		RefreshState();
	}

	private static string FormatToolTip(SoundMode mode) => mode switch
	{
		SoundMode.NightMode | SoundMode.VoiceBoost => "ProperHush - Night Mode + Voice Boost",
		SoundMode.NightMode => "ProperHush - Night Mode",
		SoundMode.VoiceBoost => "ProperHush - Voice Boost",
		_ => "ProperHush - Off"
	};
}