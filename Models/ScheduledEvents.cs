// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json.Serialization;

namespace ProperHush.Models;

[Flags]
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScheduleDays
{
	None = 0,
	Sunday = 1 << 0,
	Monday = 1 << 1,
	Tuesday = 1 << 2,
	Wednesday = 1 << 3,
	Thursday = 1 << 4,
	Friday = 1 << 5,
	Saturday = 1 << 6
}

public static class ScheduleDaysExtensions
{
	public const ScheduleDays AllDays =
		ScheduleDays.Sunday |
		ScheduleDays.Monday |
		ScheduleDays.Tuesday |
		ScheduleDays.Wednesday |
		ScheduleDays.Thursday |
		ScheduleDays.Friday |
		ScheduleDays.Saturday;

	public const ScheduleDays Weekdays =
		ScheduleDays.Monday |
		ScheduleDays.Tuesday |
		ScheduleDays.Wednesday |
		ScheduleDays.Thursday |
		ScheduleDays.Friday;

	public const ScheduleDays Weekends =
		ScheduleDays.Sunday |
		ScheduleDays.Saturday;

	public static ScheduleDays FromDayOfWeek(DayOfWeek dayOfWeek)
	{
		return (ScheduleDays)(1 << (int)dayOfWeek);
	}

	public static string ToDisplayString(this ScheduleDays days)
	{
		if (days == AllDays)
		{
			return "Every day";
		}

		if (days == Weekdays)
		{
			return "Weekdays";
		}

		if (days == Weekends)
		{
			return "Weekends";
		}

		List<string> labels = new(7);
		if (days.HasFlag(ScheduleDays.Sunday)) labels.Add("Sun");
		if (days.HasFlag(ScheduleDays.Monday)) labels.Add("Mon");
		if (days.HasFlag(ScheduleDays.Tuesday)) labels.Add("Tue");
		if (days.HasFlag(ScheduleDays.Wednesday)) labels.Add("Wed");
		if (days.HasFlag(ScheduleDays.Thursday)) labels.Add("Thu");
		if (days.HasFlag(ScheduleDays.Friday)) labels.Add("Fri");
		if (days.HasFlag(ScheduleDays.Saturday)) labels.Add("Sat");

		return labels.Count > 0 ? string.Join(", ", labels) : "No days";
	}
}

public sealed record ScheduledEvent
{
	public Guid Id { get; init; } = Guid.NewGuid();
	public ScheduleDays Days { get; init; }
	public int Hour { get; init; }
	public int Minute { get; init; }
	public bool NightModeEnabled { get; init; }
	public bool VoiceBoostEnabled { get; init; }
	public int NightModeStrength { get; init; } = AppSettings.DefaultModeStrength;
	public int VoiceBoostStrength { get; init; } = AppSettings.DefaultModeStrength;
	public bool IsEnabled { get; init; } = true;
	public DateTime LastTriggered { get; init; } = DateTime.MinValue;

	public SoundMode GetTargetSoundMode()
	{
		SoundMode mode = SoundMode.Off;
		if (NightModeEnabled)
		{
			mode |= SoundMode.NightMode;
		}

		if (VoiceBoostEnabled)
		{
			mode |= SoundMode.VoiceBoost;
		}

		return mode;
	}

	public string FormatTime(bool use24HourClock = false)
	{
		if (use24HourClock)
		{
			return string.Create(CultureInfo.InvariantCulture, $"{Hour:D2}:{Minute:D2}");
		}

		int hour12 = Hour % 12;
		if (hour12 == 0)
		{
			hour12 = 12;
		}

		string meridiem = Hour >= 12 ? "PM" : "AM";
		return string.Create(CultureInfo.InvariantCulture, $"{hour12}:{Minute:D2} {meridiem}");
	}

	public DateTime GetNextOccurrence(DateTime now)
	{
		if (Days == ScheduleDays.None)
		{
			return DateTime.MaxValue;
		}

		for (int daysAhead = 0; daysAhead <= 7; daysAhead++)
		{
			DateTime candidateDate = now.Date.AddDays(daysAhead);
			ScheduleDays candidateDayFlag = ScheduleDaysExtensions.FromDayOfWeek(candidateDate.DayOfWeek);
			if (!Days.HasFlag(candidateDayFlag))
			{
				continue;
			}

			DateTime targetTime = new(
				candidateDate.Year,
				candidateDate.Month,
				candidateDate.Day,
				Hour,
				Minute,
				0,
				now.Kind);

			if (targetTime > now)
			{
				return targetTime;
			}
		}

		return DateTime.MaxValue;
	}
}