// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProperHush.Models;
using ProperHush.Services;

namespace ProperHush.ViewModels;

public readonly record struct TimeDigitInput(char Digit, int SelectionStart, int SelectionLength);

public partial class MainViewModel : ObservableObject, IDisposable
{
	private const string EapoWebsiteUrl = "https://equalizerapo.com/download";
	private const string DuplicateScheduleToastMessage = "That time is already scheduled.";
	private static readonly TimeSpan ScheduleToastDuration = TimeSpan.FromMilliseconds(2500);
	private static readonly TimeSpan DuplicateHighlightDuration = TimeSpan.FromMilliseconds(900);

	private readonly IEapoConfigService _eapoConfigService;
	private readonly ISettingsService _settingsService;
	private readonly IScheduleService _scheduleService;
	private readonly IAudioVisualizerService _audioVisualizerService;
	private readonly IWindowService _windowService;
	private readonly IUpdateService _updateService;
	private readonly bool _isInitialized;
	private CancellationTokenSource? _scheduleToastCts;
	private CancellationTokenSource? _duplicateHighlightCts;
	private ScheduledEventItemViewModel? _highlightedEvent;
	private bool _suppressScheduleRefresh;
	private bool _suppressDeviceSync;
	private bool _isWindowVisible;

	public event EventHandler<ScheduledEventItemViewModel>? ScheduledEventFocusRequested;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(DeviceComboBoxToolTip))]
	public partial EapoDevice? SelectedDevice { get; set; }

	[ObservableProperty]
	public partial SoundMode ActiveMode { get; set; }

	[ObservableProperty]
	public partial bool IsNightModeActive { get; set; }

	[ObservableProperty]
	public partial bool IsVoiceBoostActive { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(NightModeStrengthToolTip))]
	public partial int NightModeStrength { get; set; } = AppSettings.DefaultModeStrength;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(VoiceBoostStrengthToolTip))]
	public partial int VoiceBoostStrength { get; set; } = AppSettings.DefaultModeStrength;

	[ObservableProperty]
	public partial string StatusText { get; set; }

	[ObservableProperty]
	public partial string ConfigFilePath { get; set; }

	[ObservableProperty]
	public partial bool HasError { get; set; }

	[ObservableProperty]
	public partial bool IsEapoMissing { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(HasBrowseError))]
	public partial string? BrowseErrorText { get; set; }

	public bool HasBrowseError => !string.IsNullOrWhiteSpace(BrowseErrorText);

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsUpdateBannerVisible))]
	public partial bool IsUpdateAvailable { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsUpdateBannerVisible))]
	public partial bool IsUpdateBannerDismissed { get; set; }

	[ObservableProperty]
	public partial string? UpdateReleaseUrl { get; set; }

	public bool IsUpdateBannerVisible => IsUpdateAvailable && !IsUpdateBannerDismissed;

	[ObservableProperty]
	public partial int SelectedTabIndex { get; set; }

	[ObservableProperty]
	public partial float[] SpectrumLevels { get; set; }

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool IsSundaySelected { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool IsMondaySelected { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool IsTuesdaySelected { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool IsWednesdaySelected { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool IsThursdaySelected { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool IsFridaySelected { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool IsSaturdaySelected { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial string HourText { get; set; } = "10";

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial string MinuteText { get; set; } = "00";

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(MeridiemText))]
	public partial bool IsPm { get; set; } = true;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(AddScheduledEventCommand))]
	public partial bool Use24HourClock { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(NewEventNightModeToolTip))]
	[NotifyCanExecuteChangedFor(nameof(StepNewEventNightModeStrengthCommand))]
	public partial bool NewEventNightMode { get; set; } = true;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(NewEventVoiceBoostToolTip))]
	[NotifyCanExecuteChangedFor(nameof(StepNewEventVoiceBoostStrengthCommand))]
	public partial bool NewEventVoiceBoost { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(NewEventNightModeStrengthText))]
	[NotifyPropertyChangedFor(nameof(NewEventNightModeToolTip))]
	[NotifyPropertyChangedFor(nameof(NewEventNightModeStrengthToolTip))]
	public partial int NewEventNightModeStrength { get; set; } = AppSettings.DefaultModeStrength;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(NewEventVoiceBoostStrengthText))]
	[NotifyPropertyChangedFor(nameof(NewEventVoiceBoostToolTip))]
	[NotifyPropertyChangedFor(nameof(NewEventVoiceBoostStrengthToolTip))]
	public partial int NewEventVoiceBoostStrength { get; set; } = AppSettings.DefaultModeStrength;

	[ObservableProperty]
	public partial string? ScheduleToastMessage { get; set; }

	[ObservableProperty]
	public partial bool IsScheduleToastVisible { get; set; }

	public string DeviceComboBoxToolTip => SelectedDevice is not null
		? $"Select output device for audio filters\nActive: {SelectedDevice.FullDisplayName}"
		: "Select output device for audio filters";

	public string NightModeStrengthToolTip => $"Night Mode Strength: {NightModeStrength}%";

	public string VoiceBoostStrengthToolTip => $"Voice Boost Strength: {VoiceBoostStrength}%";

	public string MeridiemText => IsPm ? "PM" : "AM";

	public string NewEventNightModeStrengthText => string.Create(CultureInfo.InvariantCulture, $"{NewEventNightModeStrength}%");

	public string NewEventVoiceBoostStrengthText => string.Create(CultureInfo.InvariantCulture, $"{NewEventVoiceBoostStrength}%");

	public string NewEventNightModeToolTip => NewEventNightMode
		? $"Night Mode: On ({NewEventNightModeStrength}%) — click to toggle"
		: $"Night Mode: Off ({NewEventNightModeStrength}%) — click to toggle";

	public string NewEventVoiceBoostToolTip => NewEventVoiceBoost
		? $"Voice Boost: On ({NewEventVoiceBoostStrength}%) — click to toggle"
		: $"Voice Boost: Off ({NewEventVoiceBoostStrength}%) — click to toggle";

	public string NewEventNightModeStrengthToolTip => $"Night Mode strength: {NewEventNightModeStrength}% (drag knob or scroll)";

	public string NewEventVoiceBoostStrengthToolTip => $"Voice Boost strength: {NewEventVoiceBoostStrength}% (drag knob or scroll)";

	public IReadOnlyList<EapoDevice> AvailableDevices => _eapoConfigService.AvailableDevices;

	public bool HasAvailableDevices => AvailableDevices.Count > 0;

	public ObservableCollection<ScheduledEventItemViewModel> ScheduledEvents { get; } = [];

	public bool HasScheduledEvents => ScheduledEvents.Count > 0;

	public MainViewModel(
		IEapoConfigService eapoConfigService,
		ISettingsService settingsService,
		IScheduleService scheduleService,
		IAudioVisualizerService audioVisualizerService,
		IWindowService windowService,
		IUpdateService updateService)
	{
		_eapoConfigService = eapoConfigService;
		_settingsService = settingsService;
		_scheduleService = scheduleService;
		_audioVisualizerService = audioVisualizerService;
		_windowService = windowService;
		_updateService = updateService;
		_eapoConfigService.StateChanged += OnEapoStateChanged;
		_eapoConfigService.DevicesChanged += OnEapoDevicesChanged;
		_settingsService.SettingsChanged += OnSettingsChanged;
		_scheduleService.EventsChanged += OnScheduleEventsChanged;
		_audioVisualizerService.LevelsUpdated += OnVisualizerLevelsUpdated;
		_updateService.UpdateAvailabilityChanged += OnUpdateAvailabilityChanged;

		IsUpdateAvailable = _updateService.IsUpdateAvailable;
		UpdateReleaseUrl = _updateService.ReleaseUrl;

		SoundModeState initial = _eapoConfigService.CurrentState;
		SelectedDevice = _eapoConfigService.SelectedDevice;
		ActiveMode = initial.ActiveMode;
		IsNightModeActive = initial.ActiveMode.HasFlag(SoundMode.NightMode);
		IsVoiceBoostActive = initial.ActiveMode.HasFlag(SoundMode.VoiceBoost);
		NightModeStrength = Math.Clamp(
			_settingsService.CurrentSettings.NightModeStrength,
			AppSettings.MinModeStrength,
			AppSettings.MaxModeStrength);
		VoiceBoostStrength = Math.Clamp(
			_settingsService.CurrentSettings.VoiceBoostStrength,
			AppSettings.MinModeStrength,
			AppSettings.MaxModeStrength);
		StatusText = initial.StatusMessage;
		ConfigFilePath = initial.ConfigFilePath;
		HasError = initial.HasError;
		IsEapoMissing = initial.IsEapoMissing;
		SpectrumLevels = new float[_audioVisualizerService.BarCount];

		Use24HourClock = _settingsService.CurrentSettings.Use24HourClock;
		if (Use24HourClock)
		{
			HourText = "22";
		}

		NewEventNightMode = _settingsService.CurrentSettings.NewEventNightMode;
		NewEventVoiceBoost = _settingsService.CurrentSettings.NewEventVoiceBoost;
		NewEventNightModeStrength = SnapModeStrength(_settingsService.CurrentSettings.NewEventNightModeStrength);
		NewEventVoiceBoostStrength = SnapModeStrength(_settingsService.CurrentSettings.NewEventVoiceBoostStrength);

		RefreshScheduledEvents();
		_isInitialized = true;
	}

	public void Dispose()
	{
		CancelScheduleToastTimer();
		ClearDuplicateHighlight();
		_eapoConfigService.StateChanged -= OnEapoStateChanged;
		_eapoConfigService.DevicesChanged -= OnEapoDevicesChanged;
		_settingsService.SettingsChanged -= OnSettingsChanged;
		_scheduleService.EventsChanged -= OnScheduleEventsChanged;
		_audioVisualizerService.LevelsUpdated -= OnVisualizerLevelsUpdated;
		_updateService.UpdateAvailabilityChanged -= OnUpdateAvailabilityChanged;
		_audioVisualizerService.Stop();
		GC.SuppressFinalize(this);
	}

	partial void OnSelectedDeviceChanged(EapoDevice? value)
	{
		if (!_isInitialized || _suppressDeviceSync)
		{
			return;
		}

		_eapoConfigService.SetSelectedDevice(value);

		AppSettings settings = _settingsService.CurrentSettings;
		string? nextGuid = value?.DeviceGuid;
		if (!string.Equals(settings.SelectedDeviceGuid, nextGuid, StringComparison.OrdinalIgnoreCase))
		{
			settings.SelectedDeviceGuid = nextGuid;
			_settingsService.Save(settings);
		}
	}

	partial void OnSelectedTabIndexChanged(int value)
	{
		if (value != 1)
		{
			DismissScheduleToast();
			ClearDuplicateHighlight();
		}

		UpdateVisualizerState();
	}

	partial void OnNightModeStrengthChanged(int value)
	{
		if (!_isInitialized)
		{
			return;
		}

		int clamped = Math.Clamp(value, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
		if (value != clamped)
		{
			NightModeStrength = clamped;
			return;
		}

		_eapoConfigService.SetModeStrengths(clamped, VoiceBoostStrength);

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.NightModeStrength != clamped)
		{
			settings.NightModeStrength = clamped;
			_settingsService.Save(settings);
		}
	}

	partial void OnVoiceBoostStrengthChanged(int value)
	{
		if (!_isInitialized)
		{
			return;
		}

		int clamped = Math.Clamp(value, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
		if (value != clamped)
		{
			VoiceBoostStrength = clamped;
			return;
		}

		_eapoConfigService.SetModeStrengths(NightModeStrength, clamped);

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.VoiceBoostStrength != clamped)
		{
			settings.VoiceBoostStrength = clamped;
			_settingsService.Save(settings);
		}
	}

	partial void OnNewEventNightModeChanged(bool value)
	{
		if (!_isInitialized)
		{
			return;
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.NewEventNightMode == value)
		{
			return;
		}

		settings.NewEventNightMode = value;
		_settingsService.Save(settings);
	}

	partial void OnNewEventVoiceBoostChanged(bool value)
	{
		if (!_isInitialized)
		{
			return;
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.NewEventVoiceBoost == value)
		{
			return;
		}

		settings.NewEventVoiceBoost = value;
		_settingsService.Save(settings);
	}

	partial void OnNewEventNightModeStrengthChanged(int value)
	{
		if (!_isInitialized)
		{
			return;
		}

		int snapped = SnapModeStrength(value);
		if (value != snapped)
		{
			NewEventNightModeStrength = snapped;
			return;
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.NewEventNightModeStrength == snapped)
		{
			return;
		}

		settings.NewEventNightModeStrength = snapped;
		_settingsService.Save(settings);
	}

	partial void OnNewEventVoiceBoostStrengthChanged(int value)
	{
		if (!_isInitialized)
		{
			return;
		}

		int snapped = SnapModeStrength(value);
		if (value != snapped)
		{
			NewEventVoiceBoostStrength = snapped;
			return;
		}

		AppSettings settings = _settingsService.CurrentSettings;
		if (settings.NewEventVoiceBoostStrength == snapped)
		{
			return;
		}

		settings.NewEventVoiceBoostStrength = snapped;
		_settingsService.Save(settings);
	}

	[RelayCommand]
	private void ToggleNightMode()
	{
		ApplyAndSaveUserSoundMode(ActiveMode ^ SoundMode.NightMode);
	}

	[RelayCommand]
	private void ToggleVoiceBoost()
	{
		ApplyAndSaveUserSoundMode(ActiveMode ^ SoundMode.VoiceBoost);
	}

	[RelayCommand]
	private void OpenEapoDeviceConfig()
	{
		_eapoConfigService.OpenDeviceConfigurator();
	}

	[RelayCommand]
	private void RefreshDevices()
	{
		_eapoConfigService.RefreshDevices();
	}

	[RelayCommand]
	private void BrowseEapoFolder()
	{
		string? selectedFolder = _windowService.BrowseForFolder(
			"Select Equalizer APO Installation Folder",
			_eapoConfigService.EapoInstallPath);

		if (string.IsNullOrWhiteSpace(selectedFolder))
		{
			return;
		}

		if (_eapoConfigService.TrySetInstallDirectory(selectedFolder, out string? errorMessage))
		{
			BrowseErrorText = null;
		}
		else
		{
			BrowseErrorText = errorMessage;
		}
	}

	[RelayCommand]
	private static void OpenEapoWebsite()
	{
		OpenExternalUrl(EapoWebsiteUrl);
	}

	[RelayCommand]
	private void OpenUpdateRelease()
	{
		OpenExternalUrl(UpdateReleaseUrl);
	}

	[RelayCommand]
	private void DismissUpdateBanner()
	{
		IsUpdateBannerDismissed = true;
	}

	private static void OpenExternalUrl(string? url)
	{
		if (string.IsNullOrWhiteSpace(url) ||
			!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
			(uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
		{
			return;
		}

		try
		{
			Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
		{
			// Ignore shell launch errors if no default browser is configured.
		}
	}

	private void ApplyAndSaveUserSoundMode(SoundMode nextMode)
	{
		_eapoConfigService.SetSoundMode(nextMode);
		AppSettings settings = _settingsService.CurrentSettings;
		settings.SavedSoundMode = _eapoConfigService.CurrentState.ActiveMode;
		_settingsService.Save(settings);
	}

	[RelayCommand]
	private void ToggleTab()
	{
		SelectedTabIndex = SelectedTabIndex == 0 ? 1 : 0;
	}

	[RelayCommand]
	private void ResetToControlsTab()
	{
		DismissScheduleToast();
		ClearDuplicateHighlight();
		SelectedTabIndex = 0;
	}

	[RelayCommand]
	private void SetWindowVisible(bool isVisible)
	{
		_isWindowVisible = isVisible;
		if (isVisible)
		{
			_eapoConfigService.VerifyInstallation();
		}
		else
		{
			ResetToControlsTab();
		}

		UpdateVisualizerState();
	}

	[RelayCommand]
	private void IncrementHour()
	{
		if (Use24HourClock)
		{
			int hour24 = TryParseHour(out int parsed24) ? parsed24 : 23;
			hour24 = hour24 >= 23 ? 0 : hour24 + 1;
			HourText = hour24.ToString("D2", CultureInfo.InvariantCulture);
			return;
		}

		int hour12 = TryParseHour(out int parsed12) ? parsed12 : 12;
		hour12 = hour12 >= 12 ? 1 : hour12 + 1;
		HourText = hour12.ToString(CultureInfo.InvariantCulture);
	}

	[RelayCommand]
	private void DecrementHour()
	{
		if (Use24HourClock)
		{
			int hour24 = TryParseHour(out int parsed24) ? parsed24 : 0;
			hour24 = hour24 <= 0 ? 23 : hour24 - 1;
			HourText = hour24.ToString("D2", CultureInfo.InvariantCulture);
			return;
		}

		int hour12 = TryParseHour(out int parsed12) ? parsed12 : 1;
		hour12 = hour12 <= 1 ? 12 : hour12 - 1;
		HourText = hour12.ToString(CultureInfo.InvariantCulture);
	}

	[RelayCommand]
	private void IncrementMinute()
	{
		int minute = TryParseMinute(out int parsed) ? parsed : 0;
		minute = minute >= 59 ? 0 : minute + 1;
		MinuteText = minute.ToString("D2", CultureInfo.InvariantCulture);
	}

	[RelayCommand]
	private void DecrementMinute()
	{
		int minute = TryParseMinute(out int parsed) ? parsed : 0;
		minute = minute <= 0 ? 59 : minute - 1;
		MinuteText = minute.ToString("D2", CultureInfo.InvariantCulture);
	}

	[RelayCommand]
	private void NormalizeHour()
	{
		if (int.TryParse(HourText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
		{
			if (Use24HourClock)
			{
				int clamped24 = Math.Clamp(parsed, 0, 23);
				HourText = clamped24.ToString("D2", CultureInfo.InvariantCulture);
			}
			else
			{
				int clamped12 = parsed == 0 ? 12 : Math.Clamp(parsed, 1, 12);
				HourText = clamped12.ToString(CultureInfo.InvariantCulture);
			}

			return;
		}

		HourText = Use24HourClock ? "00" : "12";
	}

	[RelayCommand]
	private void NormalizeMinute()
	{
		if (int.TryParse(MinuteText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
		{
			int clamped = Math.Clamp(parsed, 0, 59);
			MinuteText = clamped.ToString("D2", CultureInfo.InvariantCulture);
			return;
		}

		MinuteText = "00";
	}

	[RelayCommand]
	private void InputHourDigit(TimeDigitInput input)
	{
		int minHour = Use24HourClock ? 0 : 1;
		int maxHour = Use24HourClock ? 23 : 12;
		HourText = ApplyDigitToTimeField(HourText, input, minHour, maxHour);
	}

	[RelayCommand]
	private void InputMinuteDigit(TimeDigitInput input)
	{
		MinuteText = ApplyDigitToTimeField(MinuteText, input, minValue: 0, maxValue: 59);
	}

	private static string ApplyDigitToTimeField(
		string? currentText,
		TimeDigitInput input,
		int minValue,
		int maxValue)
	{
		string text = currentText ?? string.Empty;
		if (input.Digit is < '0' or > '9')
		{
			return text;
		}

		string baseText;
		if (input.SelectionLength > 0 &&
			input.SelectionStart >= 0 &&
			input.SelectionStart <= text.Length)
		{
			int clampedLength = Math.Min(input.SelectionLength, text.Length - input.SelectionStart);
			baseText = text.Remove(input.SelectionStart, clampedLength);
		}
		else
		{
			baseText = text;
		}

		if (baseText.Length == 1 && baseText[0] is >= '0' and <= '9')
		{
			int combined = ((baseText[0] - '0') * 10) + (input.Digit - '0');
			if (combined >= minValue && combined <= maxValue)
			{
				return string.Create(CultureInfo.InvariantCulture, $"{baseText[0]}{input.Digit}");
			}
		}

		return input.Digit.ToString();
	}
	[RelayCommand]
	private void ToggleMeridiem()
	{
		IsPm = !IsPm;
	}

	[RelayCommand(CanExecute = nameof(NewEventNightMode))]
	private void StepNewEventNightModeStrength(int direction)
	{
		if (direction == 0)
		{
			return;
		}

		int delta = direction > 0 ? AppSettings.ModeStrengthStep : -AppSettings.ModeStrengthStep;
		NewEventNightModeStrength = SnapModeStrength(NewEventNightModeStrength + delta);
	}

	[RelayCommand(CanExecute = nameof(NewEventVoiceBoost))]
	private void StepNewEventVoiceBoostStrength(int direction)
	{
		if (direction == 0)
		{
			return;
		}

		int delta = direction > 0 ? AppSettings.ModeStrengthStep : -AppSettings.ModeStrengthStep;
		NewEventVoiceBoostStrength = SnapModeStrength(NewEventVoiceBoostStrength + delta);
	}

	private static int SnapModeStrength(int value)
	{
		int clamped = Math.Clamp(value, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
		int offset = clamped - AppSettings.MinModeStrength;
		int snappedOffset = (int)Math.Round(offset / (double)AppSettings.ModeStrengthStep, MidpointRounding.AwayFromZero) * AppSettings.ModeStrengthStep;
		return Math.Clamp(AppSettings.MinModeStrength + snappedOffset, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
	}

	[RelayCommand(CanExecute = nameof(CanAddScheduledEvent))]
	private void AddScheduledEvent()
	{
		if (!TryParseHour(out int parsedHour) || !TryParseMinute(out int minute))
		{
			return;
		}

		ScheduleDays days = GetSelectedDays();
		if (days == ScheduleDays.None)
		{
			return;
		}

		int hour24;
		if (Use24HourClock)
		{
			hour24 = parsedHour;
			HourText = hour24.ToString("D2", CultureInfo.InvariantCulture);
		}
		else
		{
			hour24 = (parsedHour % 12) + (IsPm ? 12 : 0);
			HourText = parsedHour.ToString(CultureInfo.InvariantCulture);
		}

		MinuteText = minute.ToString("D2", CultureInfo.InvariantCulture);

		ScheduledEvent newEvent = new()
		{
			Days = days,
			Hour = hour24,
			Minute = minute,
			NightModeEnabled = NewEventNightMode,
			VoiceBoostEnabled = NewEventVoiceBoost,
			NightModeStrength = NewEventNightModeStrength,
			VoiceBoostStrength = NewEventVoiceBoostStrength,
			IsEnabled = true
		};

		if (_scheduleService.TryAddEvent(newEvent, out Guid conflictingEventId))
		{
			DismissScheduleToast();
			ClearDuplicateHighlight();
		}
		else
		{
			ShowScheduleToast(DuplicateScheduleToastMessage);
			HighlightDuplicateEvent(conflictingEventId);
		}
	}

	private void HighlightDuplicateEvent(Guid conflictingEventId)
	{
		ClearDuplicateHighlight();

		ScheduledEventItemViewModel? target = null;
		for (int i = 0; i < ScheduledEvents.Count; i++)
		{
			if (ScheduledEvents[i].Id == conflictingEventId)
			{
				target = ScheduledEvents[i];
				break;
			}
		}

		if (target is null)
		{
			return;
		}

		CancellationTokenSource cts = new();
		_duplicateHighlightCts = cts;
		_highlightedEvent = target;
		target.IsDuplicateHighlighted = true;
		ScheduledEventFocusRequested?.Invoke(this, target);
		_ = AutoClearDuplicateHighlightAsync(target, cts);
	}

	private async Task AutoClearDuplicateHighlightAsync(ScheduledEventItemViewModel item, CancellationTokenSource cts)
	{
		try
		{
			await Task.Delay(DuplicateHighlightDuration, cts.Token);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		if (ReferenceEquals(_duplicateHighlightCts, cts))
		{
			item.IsDuplicateHighlighted = false;
			if (ReferenceEquals(_highlightedEvent, item))
			{
				_highlightedEvent = null;
			}

			_duplicateHighlightCts = null;
			cts.Dispose();
		}
	}

	private void ClearDuplicateHighlight()
	{
		if (_duplicateHighlightCts is not null)
		{
			_duplicateHighlightCts.Cancel();
			_duplicateHighlightCts.Dispose();
			_duplicateHighlightCts = null;
		}

		_highlightedEvent?.IsDuplicateHighlighted = false;
		_highlightedEvent = null;
	}

	private void ShowScheduleToast(string message)
	{
		CancelScheduleToastTimer();
		CancellationTokenSource cts = new();
		_scheduleToastCts = cts;

		ScheduleToastMessage = message;
		IsScheduleToastVisible = true;
		_ = AutoDismissScheduleToastAsync(cts);
	}

	private async Task AutoDismissScheduleToastAsync(CancellationTokenSource cts)
	{
		try
		{
			await Task.Delay(ScheduleToastDuration, cts.Token);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		if (ReferenceEquals(_scheduleToastCts, cts))
		{
			IsScheduleToastVisible = false;
			_scheduleToastCts = null;
			cts.Dispose();
		}
	}

	private void DismissScheduleToast()
	{
		CancelScheduleToastTimer();
		IsScheduleToastVisible = false;
	}

	private void CancelScheduleToastTimer()
	{
		if (_scheduleToastCts is not null)
		{
			_scheduleToastCts.Cancel();
			_scheduleToastCts.Dispose();
			_scheduleToastCts = null;
		}
	}

	private bool CanAddScheduledEvent()
	{
		return GetSelectedDays() != ScheduleDays.None &&
			   TryParseHour(out _) &&
			   TryParseMinute(out _);
	}

	private ScheduleDays GetSelectedDays()
	{
		ScheduleDays days = ScheduleDays.None;
		if (IsSundaySelected) days |= ScheduleDays.Sunday;
		if (IsMondaySelected) days |= ScheduleDays.Monday;
		if (IsTuesdaySelected) days |= ScheduleDays.Tuesday;
		if (IsWednesdaySelected) days |= ScheduleDays.Wednesday;
		if (IsThursdaySelected) days |= ScheduleDays.Thursday;
		if (IsFridaySelected) days |= ScheduleDays.Friday;
		if (IsSaturdaySelected) days |= ScheduleDays.Saturday;
		return days;
	}

	private bool TryParseHour(out int hour)
	{
		if (!int.TryParse(HourText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hour))
		{
			return false;
		}

		return Use24HourClock ? hour is >= 0 and <= 23 : hour is >= 1 and <= 12;
	}

	private bool TryParseMinute(out int minute)
	{
		return int.TryParse(MinuteText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minute) &&
			   minute is >= 0 and <= 59;
	}

	private void OnSettingsChanged(object? sender, AppSettings settings)
	{
		int clampedNight = Math.Clamp(settings.NightModeStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
		if (NightModeStrength != clampedNight)
		{
			NightModeStrength = clampedNight;
		}

		int clampedVoice = Math.Clamp(settings.VoiceBoostStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
		if (VoiceBoostStrength != clampedVoice)
		{
			VoiceBoostStrength = clampedVoice;
		}

		int snappedNewNight = SnapModeStrength(settings.NewEventNightModeStrength);
		if (NewEventNightModeStrength != snappedNewNight)
		{
			NewEventNightModeStrength = snappedNewNight;
		}

		int snappedNewVoice = SnapModeStrength(settings.NewEventVoiceBoostStrength);
		if (NewEventVoiceBoostStrength != snappedNewVoice)
		{
			NewEventVoiceBoostStrength = snappedNewVoice;
		}

		if (!string.IsNullOrWhiteSpace(settings.SelectedDeviceGuid) &&
			!string.Equals(SelectedDevice?.DeviceGuid, settings.SelectedDeviceGuid, StringComparison.OrdinalIgnoreCase))
		{
			_eapoConfigService.SelectDeviceByGuid(settings.SelectedDeviceGuid);
		}

		if (Use24HourClock == settings.Use24HourClock)
		{
			return;
		}

		ApplyClockFormatChange(settings.Use24HourClock);
	}

	private void ApplyClockFormatChange(bool use24HourClock)
	{
		if (use24HourClock)
		{
			bool hadValid12 = int.TryParse(HourText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hour12) &&
							  hour12 is >= 1 and <= 12;
			Use24HourClock = true;
			if (hadValid12)
			{
				int hour24 = (hour12 % 12) + (IsPm ? 12 : 0);
				HourText = hour24.ToString("D2", CultureInfo.InvariantCulture);
			}
		}
		else
		{
			bool hadValid24 = int.TryParse(HourText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hour24) &&
							  hour24 is >= 0 and <= 23;
			Use24HourClock = false;
			if (hadValid24)
			{
				IsPm = hour24 >= 12;
				int hour12 = hour24 % 12;
				if (hour12 == 0)
				{
					hour12 = 12;
				}

				HourText = hour12.ToString(CultureInfo.InvariantCulture);
			}
		}

		RefreshScheduledEvents();
	}

	private void OnScheduleEventsChanged(object? sender, EventArgs e)
	{
		if (_suppressScheduleRefresh)
		{
			return;
		}

		RefreshScheduledEvents();
	}

	private void RefreshScheduledEvents()
	{
		ClearDuplicateHighlight();

		IReadOnlyList<ScheduledEvent> targetEvents = _scheduleService.Events;
		HashSet<Guid> targetIds = new(targetEvents.Count);
		for (int i = 0; i < targetEvents.Count; i++)
		{
			targetIds.Add(targetEvents[i].Id);
		}

		for (int i = ScheduledEvents.Count - 1; i >= 0; i--)
		{
			if (!targetIds.Contains(ScheduledEvents[i].Id))
			{
				ScheduledEvents.RemoveAt(i);
			}
		}

		for (int targetIndex = 0; targetIndex < targetEvents.Count; targetIndex++)
		{
			ScheduledEvent ev = targetEvents[targetIndex];
			int existingIndex = -1;
			for (int i = targetIndex; i < ScheduledEvents.Count; i++)
			{
				if (ScheduledEvents[i].Id == ev.Id)
				{
					existingIndex = i;
					break;
				}
			}

			if (existingIndex >= 0)
			{
				ScheduledEvents[existingIndex].SyncFromModel(ev, Use24HourClock);
				if (existingIndex != targetIndex)
				{
					ScheduledEvents.Move(existingIndex, targetIndex);
				}
			}
			else
			{
				ScheduledEvents.Insert(
					targetIndex,
					new ScheduledEventItemViewModel(ev, Use24HourClock, OnEventToggleEnabled, OnEventDelete));
			}
		}

		OnPropertyChanged(nameof(HasScheduledEvents));
	}

	private void OnEventToggleEnabled(Guid id, bool isEnabled)
	{
		_suppressScheduleRefresh = true;
		try
		{
			_scheduleService.SetEventEnabled(id, isEnabled);
		}
		finally
		{
			_suppressScheduleRefresh = false;
		}
	}

	private void OnEventDelete(Guid id)
	{
		_scheduleService.RemoveEvent(id);
	}

	private void UpdateVisualizerState()
	{
		if (_isWindowVisible && SelectedTabIndex == 0)
		{
			_audioVisualizerService.Start();
		}
		else
		{
			_audioVisualizerService.Stop();
		}
	}

	private void OnVisualizerLevelsUpdated(float[] levels)
	{
		SpectrumLevels = levels;
	}

	private void OnUpdateAvailabilityChanged(object? sender, EventArgs e)
	{
		IsUpdateAvailable = _updateService.IsUpdateAvailable;
		UpdateReleaseUrl = _updateService.ReleaseUrl;
	}

	private void OnEapoDevicesChanged(object? sender, EventArgs e)
	{
		OnPropertyChanged(nameof(AvailableDevices));
		OnPropertyChanged(nameof(HasAvailableDevices));

		EapoDevice? currentServiceDevice = _eapoConfigService.SelectedDevice;
		if (!Equals(SelectedDevice, currentServiceDevice))
		{
			_suppressDeviceSync = true;
			try
			{
				SelectedDevice = currentServiceDevice;
			}
			finally
			{
				_suppressDeviceSync = false;
			}

			AppSettings settings = _settingsService.CurrentSettings;
			string? nextGuid = currentServiceDevice?.DeviceGuid;
			if (!string.Equals(settings.SelectedDeviceGuid, nextGuid, StringComparison.OrdinalIgnoreCase))
			{
				settings.SelectedDeviceGuid = nextGuid;
				_settingsService.Save(settings);
			}
		}
	}

	private void OnEapoStateChanged(object? sender, SoundModeState state)
	{
		if (!Equals(SelectedDevice, state.SelectedDevice))
		{
			_suppressDeviceSync = true;
			try
			{
				SelectedDevice = state.SelectedDevice;
			}
			finally
			{
				_suppressDeviceSync = false;
			}
		}

		ActiveMode = state.ActiveMode;
		IsNightModeActive = state.ActiveMode.HasFlag(SoundMode.NightMode);
		IsVoiceBoostActive = state.ActiveMode.HasFlag(SoundMode.VoiceBoost);
		StatusText = state.StatusMessage;
		ConfigFilePath = state.ConfigFilePath;
		HasError = state.HasError;
		IsEapoMissing = state.IsEapoMissing;
		if (!state.IsEapoMissing)
		{
			BrowseErrorText = null;
		}
	}
}