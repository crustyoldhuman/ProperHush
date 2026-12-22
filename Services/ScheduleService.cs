// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Windows.Threading;
using Microsoft.Win32;
using ProperHush.Models;

namespace ProperHush.Services;

public sealed class ScheduleService : IScheduleService, IDisposable
{
	private readonly ISettingsService _settingsService;
	private readonly IEapoConfigService _eapoConfigService;
	private readonly List<ScheduledEvent> _events;
	private readonly DispatcherTimer _timer;

	private DateTime _lastEvaluatedMinute;
	private bool _isStarted;
	private bool _disposed;

	public IReadOnlyList<ScheduledEvent> Events => _events;

	public event EventHandler? EventsChanged;

	public ScheduleService(ISettingsService settingsService, IEapoConfigService eapoConfigService)
	{
		_settingsService = settingsService;
		_eapoConfigService = eapoConfigService;

		_events = [.. _settingsService.CurrentSettings.ScheduledEvents];
		SortEventsByNextOccurrence(DateTime.Now);

		_timer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromSeconds(1)
		};
		_timer.Tick += OnTimerTick;
	}

	public void Start()
	{
		if (_disposed || _isStarted)
		{
			return;
		}

		_isStarted = true;
		_lastEvaluatedMinute = TruncateToMinute(DateTime.Now);
		SystemEvents.PowerModeChanged += OnPowerModeChanged;
		SystemEvents.SessionSwitch += OnSessionSwitch;
		_timer.Start();
	}

	public bool TryRecoverMissedSchedules()
	{
		if (_disposed)
		{
			return false;
		}

		DateTime now = DateTime.Now;
		bool repairedAny = RepairUninitializedTimestamps(now);

		if (!_settingsService.CurrentSettings.ApplyMissedSchedules || _events.Count == 0)
		{
			if (repairedAny)
			{
				PersistEvents(updateSavedSoundMode: false);
			}

			return false;
		}

		DateTime mostRecentTargetTime = DateTime.MinValue;
		List<int> mostRecentEventIndices = [];

		for (int eventIndex = 0; eventIndex < _events.Count; eventIndex++)
		{
			ScheduledEvent ev = _events[eventIndex];
			if (!ev.IsEnabled || ev.Days == ScheduleDays.None)
			{
				continue;
			}

			DateTime? eventMostRecentTarget = FindMostRecentOccurrence(ev, now);
			if (eventMostRecentTarget is null)
			{
				continue;
			}

			DateTime targetTime = eventMostRecentTarget.Value;
			if (targetTime > mostRecentTargetTime)
			{
				mostRecentTargetTime = targetTime;
				mostRecentEventIndices.Clear();
				mostRecentEventIndices.Add(eventIndex);
			}
			else if (targetTime == mostRecentTargetTime)
			{
				mostRecentEventIndices.Add(eventIndex);
			}
		}

		if (mostRecentEventIndices.Count == 0)
		{
			if (repairedAny)
			{
				PersistEvents(updateSavedSoundMode: false);
			}

			return false;
		}

		bool recoveredAny = false;
		foreach (int index in mostRecentEventIndices)
		{
			ScheduledEvent ev = _events[index];
			if (ev.LastTriggered < mostRecentTargetTime &&
				TryApplyScheduledEvent(ev))
			{
				_events[index] = ev with { LastTriggered = now };
				recoveredAny = true;
			}
		}

		bool orderChanged = SortEventsByNextOccurrence(now);

		if (recoveredAny)
		{
			_lastEvaluatedMinute = TruncateToMinute(now);
			PersistEvents(updateSavedSoundMode: true);
			if (orderChanged)
			{
				EventsChanged?.Invoke(this, EventArgs.Empty);
			}

			return true;
		}

		if (repairedAny)
		{
			PersistEvents(updateSavedSoundMode: false);
		}

		if (orderChanged)
		{
			EventsChanged?.Invoke(this, EventArgs.Empty);
		}

		return false;
	}

	public bool TryAddEvent(ScheduledEvent scheduledEvent, out Guid conflictingEventId)
	{
		if (TryFindOverlappingSchedule(scheduledEvent, out conflictingEventId))
		{
			return false;
		}

		DateTime now = DateTime.Now;
		if (scheduledEvent.LastTriggered == DateTime.MinValue)
		{
			scheduledEvent = scheduledEvent with { LastTriggered = now };
		}

		_events.Add(scheduledEvent);
		SortEventsByNextOccurrence(now);

		PersistAndNotify();
		return true;
	}

	private bool TryFindOverlappingSchedule(ScheduledEvent candidate, out Guid conflictingEventId)
	{
		for (int i = 0; i < _events.Count; i++)
		{
			ScheduledEvent existing = _events[i];
			if (existing.Hour == candidate.Hour &&
				existing.Minute == candidate.Minute &&
				(existing.Days & candidate.Days) != ScheduleDays.None)
			{
				conflictingEventId = existing.Id;
				return true;
			}
		}

		conflictingEventId = Guid.Empty;
		return false;
	}

	public void RemoveEvent(Guid id)
	{
		int removed = _events.RemoveAll(ev => ev.Id == id);
		if (removed > 0)
		{
			PersistAndNotify();
		}
	}

	public void SetEventEnabled(Guid id, bool isEnabled)
	{
		int index = _events.FindIndex(ev => ev.Id == id);
		if (index < 0 || _events[index].IsEnabled == isEnabled)
		{
			return;
		}

		_events[index] = isEnabled
			? _events[index] with { IsEnabled = true, LastTriggered = DateTime.Now }
			: _events[index] with { IsEnabled = false };
		PersistAndNotify();
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		if (_isStarted)
		{
			SystemEvents.PowerModeChanged -= OnPowerModeChanged;
			SystemEvents.SessionSwitch -= OnSessionSwitch;
		}

		_timer.Stop();
		_timer.Tick -= OnTimerTick;
	}

	private void OnTimerTick(object? sender, EventArgs e)
	{
		DateTime now = DateTime.Now;
		DateTime currentMinute = TruncateToMinute(now);
		if (currentMinute == _lastEvaluatedMinute)
		{
			return;
		}

		TimeSpan elapsed = currentMinute - _lastEvaluatedMinute;
		_lastEvaluatedMinute = currentMinute;

		if (elapsed > TimeSpan.FromMinutes(1) && _settingsService.CurrentSettings.ApplyMissedSchedules)
		{
			TryRecoverMissedSchedules();
			return;
		}

		ScheduleDays currentDayFlag = ScheduleDaysExtensions.FromDayOfWeek(currentMinute.DayOfWeek);
		bool triggeredAny = false;

		for (int i = 0; i < _events.Count; i++)
		{
			ScheduledEvent ev = _events[i];
			if (ev.IsEnabled &&
				ev.Days.HasFlag(currentDayFlag) &&
				ev.Hour == currentMinute.Hour &&
				ev.Minute == currentMinute.Minute &&
				ev.LastTriggered < currentMinute &&
				TryApplyScheduledEvent(ev))
			{
				_events[i] = ev with { LastTriggered = currentMinute };
				triggeredAny = true;
			}
		}

		bool orderChanged = SortEventsByNextOccurrence(now);

		if (triggeredAny)
		{
			PersistEvents(updateSavedSoundMode: true);
		}

		if (orderChanged)
		{
			EventsChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
	{
		if (e.Mode == PowerModes.Resume)
		{
			QueueMissedScheduleRecovery();
		}
	}

	private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
	{
		if (e.Reason == SessionSwitchReason.SessionUnlock)
		{
			QueueMissedScheduleRecovery();
		}
	}

	private void QueueMissedScheduleRecovery()
	{
		if (_disposed)
		{
			return;
		}

		_ = _timer.Dispatcher.InvokeAsync(() =>
		{
			if (!_disposed)
			{
				TryRecoverMissedSchedules();
			}
		}, DispatcherPriority.Background);
	}

	private bool RepairUninitializedTimestamps(DateTime now)
	{
		bool repairedAny = false;
		for (int i = 0; i < _events.Count; i++)
		{
			if (_events[i].LastTriggered == DateTime.MinValue)
			{
				_events[i] = _events[i] with { LastTriggered = now };
				repairedAny = true;
			}
		}

		return repairedAny;
	}

	private static DateTime? FindMostRecentOccurrence(ScheduledEvent ev, DateTime now)
	{
		for (int daysAgo = 0; daysAgo <= 7; daysAgo++)
		{
			DateTime candidateDate = now.Date.AddDays(-daysAgo);
			ScheduleDays candidateDayFlag = ScheduleDaysExtensions.FromDayOfWeek(candidateDate.DayOfWeek);
			if (!ev.Days.HasFlag(candidateDayFlag))
			{
				continue;
			}

			DateTime targetTime = new(
				candidateDate.Year,
				candidateDate.Month,
				candidateDate.Day,
				ev.Hour,
				ev.Minute,
				0,
				now.Kind);

			if (targetTime <= now)
			{
				return targetTime;
			}
		}

		return null;
	}

	private void PersistEvents(bool updateSavedSoundMode)
	{
		AppSettings settings = _settingsService.CurrentSettings;
		settings.ScheduledEvents = [.. _events];
		if (updateSavedSoundMode)
		{
			settings.SavedSoundMode = _eapoConfigService.CurrentState.ActiveMode;
			settings.NightModeStrength = _eapoConfigService.NightModeStrength;
			settings.VoiceBoostStrength = _eapoConfigService.VoiceBoostStrength;
		}

		_settingsService.Save(settings);
	}

	private void PersistAndNotify()
	{
		PersistEvents(updateSavedSoundMode: false);
		EventsChanged?.Invoke(this, EventArgs.Empty);
	}

	private bool TryApplyScheduledEvent(ScheduledEvent scheduledEvent)
	{
		SoundMode targetMode = scheduledEvent.GetTargetSoundMode();
		int? targetNightStrength = scheduledEvent.NightModeEnabled ? scheduledEvent.NightModeStrength : null;
		int? targetVoiceStrength = scheduledEvent.VoiceBoostEnabled ? scheduledEvent.VoiceBoostStrength : null;

		_eapoConfigService.SetSoundMode(targetMode, targetNightStrength, targetVoiceStrength);
		SoundModeState state = _eapoConfigService.CurrentState;
		if (state.ActiveMode != targetMode)
		{
			return false;
		}

		if (state.HasError && !state.StatusMessage.StartsWith("ClipSoftly DLL not found", StringComparison.Ordinal))
		{
			return false;
		}

		return true;
	}

	private bool SortEventsByNextOccurrence(DateTime now)
	{
		if (_events.Count <= 1)
		{
			return false;
		}

		List<Guid> previousOrder = new(_events.Count);
		for (int i = 0; i < _events.Count; i++)
		{
			previousOrder.Add(_events[i].Id);
		}

		_events.Sort((a, b) => CompareEventsByNextOccurrence(a, b, now));

		for (int i = 0; i < _events.Count; i++)
		{
			if (_events[i].Id != previousOrder[i])
			{
				return true;
			}
		}

		return false;
	}

	private static int CompareEventsByNextOccurrence(ScheduledEvent a, ScheduledEvent b, DateTime now)
	{
		int nextCompare = a.GetNextOccurrence(now).CompareTo(b.GetNextOccurrence(now));
		if (nextCompare != 0)
		{
			return nextCompare;
		}

		int hourCompare = a.Hour.CompareTo(b.Hour);
		if (hourCompare != 0)
		{
			return hourCompare;
		}

		int minuteCompare = a.Minute.CompareTo(b.Minute);
		if (minuteCompare != 0)
		{
			return minuteCompare;
		}

		return a.Id.CompareTo(b.Id);
	}

	private static DateTime TruncateToMinute(DateTime timestamp)
	{
		return new DateTime(timestamp.Year, timestamp.Month, timestamp.Day, timestamp.Hour, timestamp.Minute, 0, timestamp.Kind);
	}
}