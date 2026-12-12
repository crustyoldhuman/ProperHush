// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Messaging;

namespace ProperHush.Services;

public sealed class UpdateService : IUpdateService
{
	private const string LatestReleaseApiUrl = "https://api.github.com/repos/crustyoldhuman/ProperHush/releases/latest";
	private const string LatestReleaseWebUrl = "https://github.com/crustyoldhuman/ProperHush/releases/latest";
	private const string AllowedRepoPathPrefix = "/crustyoldhuman/ProperHush/";
	private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);
	private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

	private readonly IStartupService _startupService;
	private readonly Lock _stateLock = new();
	private readonly HttpClient _httpClient;
	private CancellationTokenSource? _loopCts;
	private bool _isStarted;
	private bool _isDisposed;
	private bool _isUpdateAvailable;
	private string? _latestVersionTag;
	private string? _releaseUrl;
	private string? _lastNotifiedTag;

	public bool IsUpdateCheckEnabled => !_startupService.IsPackaged;

	public bool IsUpdateAvailable
	{
		get
		{
			lock (_stateLock)
			{
				return _isUpdateAvailable;
			}
		}
	}

	public string? LatestVersionTag
	{
		get
		{
			lock (_stateLock)
			{
				return _latestVersionTag;
			}
		}
	}

	public string? ReleaseUrl
	{
		get
		{
			lock (_stateLock)
			{
				return _releaseUrl;
			}
		}
	}

	public event EventHandler? UpdateAvailabilityChanged;
	public event EventHandler<string>? UpdateNotificationRequested;

	public UpdateService(IStartupService startupService)
	{
		_startupService = startupService;
		SocketsHttpHandler handler = new()
		{
			PooledConnectionLifetime = TimeSpan.FromMinutes(2),
			AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
		};

		_httpClient = new HttpClient(handler)
		{
			Timeout = RequestTimeout
		};

		string currentVersion = GetCurrentVersionString();
		_httpClient.DefaultRequestHeaders.UserAgent.Clear();
		_httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ProperHush", currentVersion));
		_httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
		_httpClient.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
	}

	public void Start()
	{
		if (!IsUpdateCheckEnabled)
		{
			return;
		}

		CancellationToken token;
		lock (_stateLock)
		{
			if (_isDisposed || _isStarted)
			{
				return;
			}

			_isStarted = true;
			_loopCts = new CancellationTokenSource();
			token = _loopCts.Token;
		}

		_ = RunCheckLoopAsync(token);
	}

	public void Dispose()
	{
		CancellationTokenSource? cts;
		lock (_stateLock)
		{
			if (_isDisposed)
			{
				return;
			}

			_isDisposed = true;
			cts = _loopCts;
			_loopCts = null;
		}

		if (cts is not null)
		{
			try
			{
				cts.Cancel();
			}
			catch (ObjectDisposedException)
			{
			}

			cts.Dispose();
		}

		_httpClient.Dispose();
	}

	private async Task RunCheckLoopAsync(CancellationToken cancellationToken)
	{
		try
		{
			await CheckForUpdateAsync(cancellationToken).ConfigureAwait(false);

			using PeriodicTimer timer = new(CheckInterval);
			while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
			{
				await CheckForUpdateAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException)
		{
		}
	}

	private async Task CheckForUpdateAsync(CancellationToken cancellationToken)
	{
		if (!ParsedVersion.TryParse(GetCurrentVersionString(), out ParsedVersion currentVersion))
		{
			return;
		}

		ReleaseInfo? latestRelease = await FetchLatestReleaseAsync(cancellationToken).ConfigureAwait(false);
		if (latestRelease is null)
		{
			return;
		}

		if (!ParsedVersion.TryParse(latestRelease.TagName, out ParsedVersion remoteVersion) ||
			remoteVersion.CompareTo(currentVersion) <= 0)
		{
			return;
		}

		string validatedUrl = ValidateReleaseUrl(latestRelease.HtmlUrl);
		bool stateChanged;
		bool shouldNotify;

		lock (_stateLock)
		{
			if (_isDisposed)
			{
				return;
			}

			stateChanged = !_isUpdateAvailable ||
						   !string.Equals(_latestVersionTag, latestRelease.TagName, StringComparison.Ordinal) ||
						   !string.Equals(_releaseUrl, validatedUrl, StringComparison.Ordinal);

			_isUpdateAvailable = true;
			_latestVersionTag = latestRelease.TagName;
			_releaseUrl = validatedUrl;

			shouldNotify = !string.Equals(_lastNotifiedTag, latestRelease.TagName, StringComparison.OrdinalIgnoreCase);
			if (shouldNotify)
			{
				_lastNotifiedTag = latestRelease.TagName;
			}
		}

		if (!stateChanged && !shouldNotify)
		{
			return;
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher is not null && !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
		{
			await dispatcher.InvokeAsync(() => PublishUpdateOnUiThread(stateChanged, shouldNotify, latestRelease.TagName, validatedUrl));
		}
		else
		{
			PublishUpdateOnUiThread(stateChanged, shouldNotify, latestRelease.TagName, validatedUrl);
		}
	}

	private void PublishUpdateOnUiThread(bool stateChanged, bool shouldNotify, string versionTag, string releaseUrl)
	{
		if (_isDisposed)
		{
			return;
		}

		if (stateChanged)
		{
			UpdateAvailabilityChanged?.Invoke(this, EventArgs.Empty);
			WeakReferenceMessenger.Default.Send(new UpdateAvailabilityChangedMessage(true, releaseUrl));
		}

		if (shouldNotify)
		{
			UpdateNotificationRequested?.Invoke(this, versionTag);
		}
	}

	private async Task<ReleaseInfo?> FetchLatestReleaseAsync(CancellationToken cancellationToken)
	{
		try
		{
			using HttpResponseMessage response = await _httpClient
				.GetAsync(LatestReleaseApiUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
				.ConfigureAwait(false);

			if (response.IsSuccessStatusCode)
			{
				await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
				using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
				JsonElement root = doc.RootElement;

				if (root.TryGetProperty("draft", out JsonElement draftProp) && draftProp.ValueKind == JsonValueKind.True)
				{
					return null;
				}

				if (root.TryGetProperty("prerelease", out JsonElement prereleaseProp) && prereleaseProp.ValueKind == JsonValueKind.True)
				{
					return null;
				}

				string? tagName = root.TryGetProperty("tag_name", out JsonElement tagProp) && tagProp.ValueKind == JsonValueKind.String
					? tagProp.GetString()?.Trim()
					: null;

				if (string.IsNullOrWhiteSpace(tagName))
				{
					return null;
				}

				string? htmlUrl = root.TryGetProperty("html_url", out JsonElement urlProp) && urlProp.ValueKind == JsonValueKind.String
					? urlProp.GetString()?.Trim()
					: null;

				return new ReleaseInfo(tagName, htmlUrl);
			}

			if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
			{
				return await FetchLatestReleaseViaRedirectAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception)
		{
		}

		return null;
	}

	private static async Task<ReleaseInfo?> FetchLatestReleaseViaRedirectAsync(CancellationToken cancellationToken)
	{
		try
		{
			using SocketsHttpHandler handler = new()
			{
				AllowAutoRedirect = false
			};
			using HttpClient client = new(handler)
			{
				Timeout = RequestTimeout
			};
			client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ProperHush", GetCurrentVersionString()));

			using HttpRequestMessage request = new(HttpMethod.Head, LatestReleaseWebUrl);
			using HttpResponseMessage response = await client
				.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
				.ConfigureAwait(false);

			Uri? location = response.Headers.Location;
			if (location is null)
			{
				return null;
			}

			Uri resolvedUri = location.IsAbsoluteUri
				? location
				: new Uri(new Uri(LatestReleaseWebUrl), location);

			const string tagMarker = "/releases/tag/";
			string path = resolvedUri.AbsolutePath;
			int markerIndex = path.IndexOf(tagMarker, StringComparison.OrdinalIgnoreCase);
			if (markerIndex < 0)
			{
				return null;
			}

			string rawTag = Uri.UnescapeDataString(path[(markerIndex + tagMarker.Length)..]).Trim('/');
			return string.IsNullOrWhiteSpace(rawTag)
				? null
				: new ReleaseInfo(rawTag, resolvedUri.AbsoluteUri);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static string ValidateReleaseUrl(string? candidateUrl)
	{
		if (!string.IsNullOrWhiteSpace(candidateUrl) &&
			Uri.TryCreate(candidateUrl, UriKind.Absolute, out Uri? uri) &&
			uri.Scheme == Uri.UriSchemeHttps &&
			string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
			uri.AbsolutePath.StartsWith(AllowedRepoPathPrefix, StringComparison.OrdinalIgnoreCase))
		{
			return uri.AbsoluteUri;
		}

		return LatestReleaseWebUrl;
	}

	private static string GetCurrentVersionString()
	{
		Assembly assembly = typeof(UpdateService).Assembly;
		string? infoVersion = assembly
			.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
			.InformationalVersion;

		if (!string.IsNullOrWhiteSpace(infoVersion))
		{
			int plusIndex = infoVersion.IndexOf('+');
			string cleanVersion = (plusIndex >= 0 ? infoVersion[..plusIndex] : infoVersion).Trim();
			if (!string.IsNullOrWhiteSpace(cleanVersion))
			{
				return cleanVersion;
			}
		}

		Version? assemblyVersion = assembly.GetName().Version;
		if (assemblyVersion is not null)
		{
			return assemblyVersion.Build >= 0
				? $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}"
				: $"{assemblyVersion.Major}.{assemblyVersion.Minor}";
		}

		return "1.0.0";
	}

	private sealed record ReleaseInfo(string TagName, string? HtmlUrl);

	private readonly record struct ParsedVersion(int Major, int Minor, int Patch, int Revision, string? Prerelease)
		: IComparable<ParsedVersion>
	{
		public static bool TryParse(string? raw, out ParsedVersion version)
		{
			version = default;
			if (string.IsNullOrWhiteSpace(raw))
			{
				return false;
			}

			string trimmed = raw.Trim();
			if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
			{
				trimmed = trimmed[1..].Trim();
			}

			int plusIndex = trimmed.IndexOf('+');
			if (plusIndex >= 0)
			{
				trimmed = trimmed[..plusIndex];
			}

			string? prerelease = null;
			int dashIndex = trimmed.IndexOf('-');
			if (dashIndex >= 0)
			{
				prerelease = trimmed[(dashIndex + 1)..].Trim();
				trimmed = trimmed[..dashIndex];
			}

			string[] parts = trimmed.Split('.');
			if (parts.Length is < 2 or > 4)
			{
				return false;
			}

			Span<int> numbers = stackalloc int[4];
			for (int i = 0; i < parts.Length; i++)
			{
				if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int value))
				{
					return false;
				}

				numbers[i] = value;
			}

			version = new ParsedVersion(
				numbers[0],
				numbers[1],
				numbers[2],
				numbers[3],
				string.IsNullOrWhiteSpace(prerelease) ? null : prerelease);
			return true;
		}

		public int CompareTo(ParsedVersion other)
		{
			int majorCmp = Major.CompareTo(other.Major);
			if (majorCmp != 0) return majorCmp;

			int minorCmp = Minor.CompareTo(other.Minor);
			if (minorCmp != 0) return minorCmp;

			int patchCmp = Patch.CompareTo(other.Patch);
			if (patchCmp != 0) return patchCmp;

			int revCmp = Revision.CompareTo(other.Revision);
			if (revCmp != 0) return revCmp;

			bool thisIsStable = string.IsNullOrEmpty(Prerelease);
			bool otherIsStable = string.IsNullOrEmpty(other.Prerelease);
			if (thisIsStable && otherIsStable) return 0;
			if (thisIsStable) return 1;
			if (otherIsStable) return -1;

			string[] thisIds = Prerelease!.Split('.');
			string[] otherIds = other.Prerelease!.Split('.');
			int minLen = Math.Min(thisIds.Length, otherIds.Length);
			for (int i = 0; i < minLen; i++)
			{
				bool aNum = int.TryParse(thisIds[i], NumberStyles.None, CultureInfo.InvariantCulture, out int aVal);
				bool bNum = int.TryParse(otherIds[i], NumberStyles.None, CultureInfo.InvariantCulture, out int bVal);

				int cmp = (aNum, bNum) switch
				{
					(true, true) => aVal.CompareTo(bVal),
					(true, false) => -1,
					(false, true) => 1,
					_ => StringComparer.OrdinalIgnoreCase.Compare(thisIds[i], otherIds[i])
				};

				if (cmp != 0)
				{
					return cmp;
				}
			}

			return thisIds.Length.CompareTo(otherIds.Length);
		}
	}
}