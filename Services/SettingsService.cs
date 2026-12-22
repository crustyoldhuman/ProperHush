// Copyright // Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProperHush.Models;

namespace ProperHush.Services;

public sealed class SettingsService : ISettingsService
{
	private const string AppFolderName = "ProperHush";
	private const string SettingsFileName = "ProperHushSettings.json";
	private const SoundMode ValidSoundModeMask = SoundMode.NightMode | SoundMode.VoiceBoost;

	private static readonly JsonSerializerOptions SerializerOptions = new()
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true,
		Converters = { new JsonStringEnumConverter() }
	};

	private readonly Lock _syncLock = new();

	public string SettingsFilePath { get; }
	public AppSettings CurrentSettings { get; private set; }

	public event EventHandler<AppSettings>? SettingsChanged;

	public SettingsService()
	{
		string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string settingsDirectory = !string.IsNullOrWhiteSpace(localAppData)
			? Path.Combine(localAppData, AppFolderName)
			: AppContext.BaseDirectory;
		SettingsFilePath = Path.Combine(settingsDirectory, SettingsFileName);
		CurrentSettings = LoadOrCreateSettings();
	}

	public void Save(AppSettings settings)
	{
		lock (_syncLock)
		{
			NormalizeSettings(settings);
			CurrentSettings = settings;
			WriteSettingsFile(settings);
		}

		SettingsChanged?.Invoke(this, settings);
	}

	private AppSettings LoadOrCreateSettings()
	{
		lock (_syncLock)
		{
			if (!File.Exists(SettingsFilePath))
			{
				AppSettings? migrated = TryLoadLegacySettings();
				if (migrated is not null)
				{
					NormalizeSettings(migrated);
					WriteSettingsFile(migrated);
					return migrated;
				}

				AppSettings defaults = new();
				WriteSettingsFile(defaults);
				return defaults;
			}

			try
			{
				string json = File.ReadAllText(SettingsFilePath);
				AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
				if (loaded is not null)
				{
					NormalizeSettings(loaded);
					if (!HasJsonProperty(json, nameof(AppSettings.StartWithWindows)) ||
						!HasJsonProperty(json, nameof(AppSettings.ShowWindowOnOpen)) ||
						!HasJsonProperty(json, nameof(AppSettings.Use24HourClock)) ||
						!HasJsonProperty(json, nameof(AppSettings.ApplyMissedSchedules)) ||
						!HasJsonProperty(json, nameof(AppSettings.NewEventNightMode)) ||
						!HasJsonProperty(json, nameof(AppSettings.NewEventVoiceBoost)) ||
						!HasJsonProperty(json, nameof(AppSettings.NewEventNightModeStrength)) ||
						!HasJsonProperty(json, nameof(AppSettings.NewEventVoiceBoostStrength)) ||
						!HasJsonProperty(json, nameof(AppSettings.EapoInstallPath)) ||
						!HasJsonProperty(json, nameof(AppSettings.SelectedDeviceGuid)) ||
						!HasJsonProperty(json, nameof(AppSettings.SavedSoundMode)) ||
						!HasJsonProperty(json, nameof(AppSettings.NightModeStrength)) ||
						!HasJsonProperty(json, nameof(AppSettings.VoiceBoostStrength)))
					{
						WriteSettingsFile(loaded);
					}

					return loaded;
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
			{
				// Fall back to default settings if unreadable or corrupt.
			}

			return new AppSettings();
		}
	}

	private static void NormalizeSettings(AppSettings settings)
	{
		settings.EapoInstallPath = string.IsNullOrWhiteSpace(settings.EapoInstallPath)
			? null
			: settings.EapoInstallPath.Trim();
		settings.SelectedDeviceGuid = string.IsNullOrWhiteSpace(settings.SelectedDeviceGuid)
			? null
			: settings.SelectedDeviceGuid.Trim();
		settings.SavedSoundMode &= ValidSoundModeMask;
		settings.NightModeStrength = Math.Clamp(
			settings.NightModeStrength,
			AppSettings.MinModeStrength,
			AppSettings.MaxModeStrength);
		settings.VoiceBoostStrength = Math.Clamp(
			settings.VoiceBoostStrength,
			AppSettings.MinModeStrength,
			AppSettings.MaxModeStrength);
		settings.NewEventNightModeStrength = Math.Clamp(
			settings.NewEventNightModeStrength,
			AppSettings.MinModeStrength,
			AppSettings.MaxModeStrength);
		settings.NewEventVoiceBoostStrength = Math.Clamp(
			settings.NewEventVoiceBoostStrength,
			AppSettings.MinModeStrength,
			AppSettings.MaxModeStrength);
		settings.ScheduledEvents ??= [];
		for (int i = 0; i < settings.ScheduledEvents.Count; i++)
		{
			ScheduledEvent ev = settings.ScheduledEvents[i];
			int clampedNight = Math.Clamp(ev.NightModeStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
			int clampedVoice = Math.Clamp(ev.VoiceBoostStrength, AppSettings.MinModeStrength, AppSettings.MaxModeStrength);
			if (ev.NightModeStrength != clampedNight || ev.VoiceBoostStrength != clampedVoice)
			{
				settings.ScheduledEvents[i] = ev with
				{
					NightModeStrength = clampedNight,
					VoiceBoostStrength = clampedVoice
				};
			}
		}
	}

	private AppSettings? TryLoadLegacySettings()
	{
		string legacyPath = Path.Combine(AppContext.BaseDirectory, SettingsFileName);
		if (string.Equals(legacyPath, SettingsFilePath, StringComparison.OrdinalIgnoreCase) ||
			!File.Exists(legacyPath))
		{
			return null;
		}

		try
		{
			string json = File.ReadAllText(legacyPath);
			return JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
		{
			return null;
		}
	}

	private void WriteSettingsFile(AppSettings settings)
	{
		try
		{
			string? directory = Path.GetDirectoryName(SettingsFilePath);
			if (!string.IsNullOrWhiteSpace(directory))
			{
				Directory.CreateDirectory(directory);
			}

			string json = JsonSerializer.Serialize(settings, SerializerOptions);
			string tempPath = SettingsFilePath + ".tmp";
			File.WriteAllText(tempPath, json);
			File.Move(tempPath, SettingsFilePath, overwrite: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Ignore persistence failures so runtime controls continue operating.
		}
	}

	private static bool HasJsonProperty(string json, string propertyName)
	{
		using JsonDocument doc = JsonDocument.Parse(json);
		if (doc.RootElement.ValueKind != JsonValueKind.Object)
		{
			return false;
		}

		foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
		{
			if (prop.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}
}