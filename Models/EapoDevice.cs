// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
namespace ProperHush.Models;

public sealed record EapoDevice(
	string DeviceGuid,
	string DeviceName,
	string ConnectionName,
	string? DisplayNameOverride = null,
	int ChannelCount = 0,
	uint ChannelMask = 0)
{
	private const uint SpeakerLowFrequency = 0x00000008;

	private static readonly HashSet<string> GenericEndpointNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"Headphones",
		"Headset",
		"Headset Earphone",
		"Earphones",
		"Speakers",
		"Speaker",
		"Line Out",
		"Digital Output",
		"Digital Audio (S/PDIF)",
		"Digital Audio (HDMI)",
		"Output"
	};

	public string DisplayName
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(DisplayNameOverride))
			{
				return DisplayNameOverride.Trim();
			}

			string trimmedDevice = DeviceName?.Trim() ?? string.Empty;
			string trimmedConnection = ConnectionName?.Trim() ?? string.Empty;
			bool hasDevice = trimmedDevice.Length > 0;
			bool hasConnection = trimmedConnection.Length > 0;

			if (hasConnection && (!hasDevice || !GenericEndpointNames.Contains(trimmedConnection)))
			{
				return trimmedConnection;
			}

			if (hasDevice)
			{
				return trimmedDevice;
			}

			if (hasConnection)
			{
				return trimmedConnection;
			}

			return DeviceGuid;
		}
	}

	public string FullDisplayName
	{
		get
		{
			string trimmedDevice = DeviceName?.Trim() ?? string.Empty;
			string trimmedConnection = ConnectionName?.Trim() ?? string.Empty;

			if (trimmedConnection.Length > 0 &&
				trimmedDevice.Length > 0 &&
				!string.Equals(trimmedConnection, trimmedDevice, StringComparison.OrdinalIgnoreCase))
			{
				return $"{trimmedConnection} ({trimmedDevice})";
			}

			return DisplayName;
		}
	}

	public string EapoDevicePattern =>
		!string.IsNullOrWhiteSpace(DeviceGuid) ? DeviceGuid.Trim() : DeviceName.Trim();

	public string SpeakerLayoutLabel => ChannelCount switch
	{
		<= 0 => "Fallback 5.1/7.1",
		1 => "Mono",
		2 => "Stereo",
		3 when (ChannelMask & SpeakerLowFrequency) != 0 => "2.1",
		4 when (ChannelMask & SpeakerLowFrequency) == 0 => "Quad",
		6 when (ChannelMask & SpeakerLowFrequency) != 0 => "5.1",
		7 when (ChannelMask & SpeakerLowFrequency) != 0 => "6.1",
		8 when (ChannelMask & SpeakerLowFrequency) != 0 => "7.1",
		_ => $"{ChannelCount}-channel"
	};
}