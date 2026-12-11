// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
namespace ProperHush.Services;

public interface IWindowService
{
	void SetTrayIconGuid(Guid trayIconGuid);
	void ShowMainWindow();
	void ToggleMainWindow();
	void ToggleTrayMenu();
	void ShowOptionWindow();
	string? BrowseForFolder(string title, string? initialDirectory = null);
	void ExitApplication();
}