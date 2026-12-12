// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only

namespace ProperHush.Services;

public sealed record UpdateAvailabilityChangedMessage(bool IsUpdateAvailable, string? ReleaseUrl);

public interface IUpdateService : IDisposable
{
	bool IsUpdateCheckEnabled { get; }
	bool IsUpdateAvailable { get; }
	string? LatestVersionTag { get; }
	string? ReleaseUrl { get; }

	event EventHandler? UpdateAvailabilityChanged;
	event EventHandler<string>? UpdateNotificationRequested;

	void Start();
}