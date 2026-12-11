// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using ProperHush.Models;

namespace ProperHush.Services;

public interface ISettingsService
{
	string SettingsFilePath { get; }
	AppSettings CurrentSettings { get; }
	event EventHandler<AppSettings>? SettingsChanged;
	void Save(AppSettings settings);
}