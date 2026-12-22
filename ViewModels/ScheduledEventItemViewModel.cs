// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProperHush.Models;

namespace ProperHush.ViewModels;

public partial class ScheduledEventItemViewModel(
	ScheduledEvent model,
	bool use24HourClock,
	Action<Guid, bool> onToggleEnabled,
	Action<Guid> onDelete) : ObservableObject
{
	private bool _isEnabled = model.IsEnabled;
	private string _timeText = model.FormatTime(use24HourClock);

	public Guid Id { get; } = model.Id;

	public string TimeText
	{
		get => _timeText;
		private set => SetProperty(ref _timeText, value);
	}

	public string DaysText { get; } = model.Days.ToDisplayString();
	public bool NightModeEnabled { get; } = model.NightModeEnabled;
	public bool VoiceBoostEnabled { get; } = model.VoiceBoostEnabled;
	public int NightModeStrength { get; } = Math.Clamp(model.NightModeStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
	public int VoiceBoostStrength { get; } = Math.Clamp(model.VoiceBoostStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
	public string NightModeStateText => NightModeEnabled
		? string.Create(CultureInfo.InvariantCulture, $"{NightModeStrength}%")
		: "Off";
	public string VoiceBoostStateText => VoiceBoostEnabled
		? string.Create(CultureInfo.InvariantCulture, $"{VoiceBoostStrength}%")
		: "Off";

	[ObservableProperty]
	public partial bool IsDuplicateHighlighted { get; set; }

	public bool IsEnabled
	{
		get => _isEnabled;
		set
		{
			if (SetProperty(ref _isEnabled, value))
			{
				onToggleEnabled(Id, value);
			}
		}
	}

	public void SyncFromModel(ScheduledEvent updatedModel, bool use24HourClock)
	{
		TimeText = updatedModel.FormatTime(use24HourClock);
		if (_isEnabled != updatedModel.IsEnabled)
		{
			_isEnabled = updatedModel.IsEnabled;
			OnPropertyChanged(nameof(IsEnabled));
		}
	}

	[RelayCommand]
	private void Delete()
	{
		onDelete(Id);
	}
}