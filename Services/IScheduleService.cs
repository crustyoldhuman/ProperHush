// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using ProperHush.Models;

namespace ProperHush.Services;

public interface IScheduleService
{
	IReadOnlyList<ScheduledEvent> Events { get; }
	event EventHandler? EventsChanged;
	void Start();
	bool TryRecoverMissedSchedules();
	bool TryAddEvent(ScheduledEvent scheduledEvent, out Guid conflictingEventId);
	void RemoveEvent(Guid id);
	void SetEventEnabled(Guid id, bool isEnabled);
}