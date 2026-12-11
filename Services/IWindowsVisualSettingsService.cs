// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-onlyy
using System.ComponentModel;

namespace ProperHush.Services;

public interface IWindowsVisualSettingsService : INotifyPropertyChanged, IDisposable
{
	bool IsTransparencyEnabled { get; }
	bool IsAnimationsEnabled { get; }
	bool IsWindowShadowEnabled { get; }

	event EventHandler? SettingsChanged;

	void StartListening();
	void Refresh();
}