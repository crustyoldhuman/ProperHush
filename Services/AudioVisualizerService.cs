// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Windows;
using System.Windows.Threading;

namespace ProperHush.Services;

public sealed partial class AudioVisualizerService : IAudioVisualizerService
{
	public const int DefaultBarCount = 25;

	private const int FftSize = 4096;
	private const int PollIntervalMs = 16;
	private const int RenderIntervalMs = 33;
	private const int DeviceRetryDelayMs = 250;
	private const long BufferDuration100Ns = 1_000_000; // 100 ms
	private const float MinFreqHz = 35.0f;
	private const float MaxFreqHz = 14000.0f;
	private const float MinDecibels = -72.0f;
	private const float MaxDecibels = -18.0f;
	private const float AttackSmoothing = 0.58f;
	private const float ReleaseSmoothing = 0.26f;
	private const float SilenceClampThreshold = 0.002f;

	private const int EDataFlowRender = 0;
	private const int ERoleMultimedia = 1;
	private const uint ClsCtxAll = 23;
	private const int AudClntShareModeShared = 0;
	private const uint AudClntStreamFlagsLoopback = 0x00020000;
	private const uint AudClntBufferFlagsSilent = 0x00000002;
	private const int AudClntEDeviceInvalidated = unchecked((int)0x88890004);
	private const ushort WaveFormatTagPcm = 1;
	private const ushort WaveFormatTagIeeeFloat = 3;
	private const ushort WaveFormatTagExtensible = 0xFFFE;

	private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
	private static readonly Guid IidIMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
	private static readonly Guid IidIAudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
	private static readonly Guid IidIAudioCaptureClient = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
	private static readonly Guid KsDataFormatSubTypePcm = new("00000001-0000-0010-8000-00AA00389B71");
	private static readonly Guid KsDataFormatSubTypeIeeeFloat = new("00000003-0000-0010-8000-00AA00389B71");
	private static readonly StrategyBasedComWrappers ComWrappers = new();

	private readonly Dispatcher _dispatcher;
	private readonly Lock _stateLock = new();
	private readonly Lock _levelsLock = new();
	private readonly float[] _hannWindow = new float[FftSize];
	private readonly float[] _ringBuffer = new float[FftSize];
	private readonly float[] _fftReal = new float[FftSize];
	private readonly float[] _fftImag = new float[FftSize];
	private readonly float[] _smoothedBars = new float[DefaultBarCount];
	private readonly float[] _latestLevels = new float[DefaultBarCount];
	private readonly float[] _uiBufferA = new float[DefaultBarCount];
	private readonly float[] _uiBufferB = new float[DefaultBarCount];

	private CancellationTokenSource? _captureCts;
	private Thread? _captureThread;
	private int _ringWriteIndex;
	private int _uiDispatchPending;
	private bool _useBufferA;
	private bool _isDisposed;
	private volatile bool _isRunning;
	private volatile bool _deviceChanged;

	public int BarCount => DefaultBarCount;

	public event Action<float[]>? LevelsUpdated;

	public AudioVisualizerService()
	{
		_dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

		for (int i = 0; i < FftSize; i++)
		{
			_hannWindow[i] = 0.5f * (1.0f - MathF.Cos((2.0f * MathF.PI * i) / (FftSize - 1)));
		}
	}

	public void Start()
	{
		lock (_stateLock)
		{
			if (_isDisposed || _isRunning)
			{
				return;
			}

			_isRunning = true;
			_deviceChanged = false;
			_captureCts = new CancellationTokenSource();
			CancellationToken token = _captureCts.Token;

			_captureThread = new Thread(() => CaptureLoop(token))
			{
				IsBackground = true,
				Name = "ProperHush.AudioVisualizer",
				Priority = ThreadPriority.BelowNormal
			};
			_captureThread.SetApartmentState(ApartmentState.MTA);
			_captureThread.Start();
		}
	}

	public void Stop()
	{
		Thread? threadToJoin;
		CancellationTokenSource? ctsToDispose;

		lock (_stateLock)
		{
			if (!_isRunning)
			{
				return;
			}

			_isRunning = false;
			ctsToDispose = _captureCts;
			_captureCts = null;
			threadToJoin = _captureThread;
			_captureThread = null;
		}

		ctsToDispose?.Cancel();
		threadToJoin?.Join(500);
		ctsToDispose?.Dispose();

		ClearPublishedLevels();
	}

	public void Dispose()
	{
		if (_isDisposed)
		{
			return;
		}

		_isDisposed = true;
		Stop();
	}

	private void CaptureLoop(CancellationToken ct)
	{
		IMMDeviceEnumerator? enumerator = null;
		NotificationClient? notificationClient = null;
		bool registeredCallback = false;

		try
		{
			if (CoCreateInstance(in ClsidMMDeviceEnumerator, nint.Zero, ClsCtxAll, in IidIMMDeviceEnumerator, out nint enumeratorPtr) != 0)
			{
				return;
			}

			enumerator = WrapComPointer<IMMDeviceEnumerator>(enumeratorPtr);
			if (enumerator is null)
			{
				return;
			}

			notificationClient = new NotificationClient(() => _deviceChanged = true);
			registeredCallback = enumerator.RegisterEndpointNotificationCallback(notificationClient) == 0;

			while (!ct.IsCancellationRequested)
			{
				_deviceChanged = false;
				RunSessionOnDefaultDevice(enumerator, ct);

				if (!ct.IsCancellationRequested && !_deviceChanged)
				{
					ct.WaitHandle.WaitOne(DeviceRetryDelayMs);
				}
			}
		}
		catch (Exception)
		{
			ClearPublishedLevels();
		}
		finally
		{
			if (enumerator is not null && notificationClient is not null && registeredCallback)
			{
				try
				{
					enumerator.UnregisterEndpointNotificationCallback(notificationClient);
				}
				catch (Exception)
				{
				}
			}

			ReleaseCom(ref enumerator);
		}
	}

	private void RunSessionOnDefaultDevice(IMMDeviceEnumerator enumerator, CancellationToken ct)
	{
		IMMDevice? device = null;
		IAudioClient? audioClient = null;
		IAudioCaptureClient? captureClient = null;
		nint mixFormatPtr = nint.Zero;
		bool started = false;

		try
		{
			if (enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleMultimedia, out nint devicePtr) != 0)
			{
				ClearPublishedLevels();
				return;
			}

			device = WrapComPointer<IMMDevice>(devicePtr);
			if (device is null)
			{
				ClearPublishedLevels();
				return;
			}

			if (device.Activate(in IidIAudioClient, ClsCtxAll, nint.Zero, out nint audioClientPtr) != 0)
			{
				return;
			}

			audioClient = WrapComPointer<IAudioClient>(audioClientPtr);
			if (audioClient is null)
			{
				return;
			}

			if (audioClient.GetMixFormat(out mixFormatPtr) != 0 || mixFormatPtr == nint.Zero)
			{
				return;
			}

			if (!TryParseAudioFormat(mixFormatPtr, out CaptureFormat format))
			{
				return;
			}

			int initHr = audioClient.Initialize(
				AudClntShareModeShared,
				AudClntStreamFlagsLoopback,
				BufferDuration100Ns,
				0,
				mixFormatPtr,
				nint.Zero);

			if (initHr != 0)
			{
				return;
			}

			if (audioClient.GetService(in IidIAudioCaptureClient, out nint captureClientPtr) != 0)
			{
				return;
			}

			captureClient = WrapComPointer<IAudioCaptureClient>(captureClientPtr);
			if (captureClient is null)
			{
				return;
			}

			if (audioClient.Start() != 0)
			{
				return;
			}

			started = true;
			Array.Clear(_ringBuffer);
			Array.Clear(_smoothedBars);
			_ringWriteIndex = 0;

			int silentAdvanceFrames = Math.Max(1, (format.SampleRate * PollIntervalMs) / 1000);
			long renderIntervalTicks = (Stopwatch.Frequency * RenderIntervalMs) / 1000;
			long lastRenderTick = Stopwatch.GetTimestamp();
			bool hasActiveSignal = false;
			bool isIdleSilent = true;

			while (!ct.IsCancellationRequested && !_deviceChanged)
			{
				if (ct.WaitHandle.WaitOne(PollIntervalMs))
				{
					break;
				}

				bool receivedPacket = false;
				bool packetHasNonSilentAudio = false;

				while (!ct.IsCancellationRequested && !_deviceChanged)
				{
					int hr = captureClient.GetNextPacketSize(out uint packetFrames);
					if (hr == AudClntEDeviceInvalidated)
					{
						_deviceChanged = true;
						break;
					}

					if (hr != 0 || packetFrames == 0)
					{
						break;
					}

					hr = captureClient.GetBuffer(
						out nint dataPtr,
						out uint framesAvailable,
						out uint flags,
						out _,
						out _);

					if (hr == AudClntEDeviceInvalidated)
					{
						_deviceChanged = true;
						break;
					}

					if (hr != 0)
					{
						break;
					}

					try
					{
						receivedPacket = true;
						bool isSilentBuffer = (flags & AudClntBufferFlagsSilent) != 0 || dataPtr == nint.Zero;
						if (isSilentBuffer)
						{
							WriteSilenceToRingBuffer((int)framesAvailable);
						}
						else if (WriteFramesToRingBuffer(dataPtr, (int)framesAvailable, format))
						{
							packetHasNonSilentAudio = true;
						}
					}
					finally
					{
						captureClient.ReleaseBuffer(framesAvailable);
					}
				}

				if (packetHasNonSilentAudio)
				{
					hasActiveSignal = true;
					isIdleSilent = false;
				}
				else if (!receivedPacket && !isIdleSilent)
				{
					WriteSilenceToRingBuffer(silentAdvanceFrames);
				}

				long nowTick = Stopwatch.GetTimestamp();
				if (nowTick - lastRenderTick < renderIntervalTicks)
				{
					continue;
				}

				lastRenderTick = nowTick;

				if (isIdleSilent && !hasActiveSignal)
				{
					continue;
				}

				bool anyBarVisible = ComputeSpectrumFrame(format.SampleRate);
				PublishSmoothedLevels();

				if (!anyBarVisible && !packetHasNonSilentAudio)
				{
					hasActiveSignal = false;
					isIdleSilent = true;
				}
			}
		}
		finally
		{
			if (mixFormatPtr != nint.Zero)
			{
				Marshal.FreeCoTaskMem(mixFormatPtr);
			}

			if (started && audioClient is not null)
			{
				try
				{
					audioClient.Stop();
				}
				catch (Exception)
				{
				}
			}

			ReleaseCom(ref captureClient);
			ReleaseCom(ref audioClient);
			ReleaseCom(ref device);
		}
	}

	private unsafe bool WriteFramesToRingBuffer(nint dataPtr, int frameCount, CaptureFormat format)
	{
		int channels = format.Channels;
		float invChannels = channels == 1 ? (1.0f / 3.0f) : (1.0f / Math.Max(channels, 6));
		int writeIdx = _ringWriteIndex;
		float peakAbs = 0.0f;

		switch (format.Encoding)
		{
			case SampleEncoding.Float32:
				{
					float* samples = (float*)dataPtr;
					for (int frame = 0; frame < frameCount; frame++)
					{
						int baseIdx = frame * channels;
						float sum = 0.0f;
						for (int ch = 0; ch < channels; ch++)
						{
							sum += samples[baseIdx + ch];
						}

						float mono = sum * invChannels;
						_ringBuffer[writeIdx] = mono;
						writeIdx = (writeIdx + 1) & (FftSize - 1);

						float abs = MathF.Abs(mono);
						if (abs > peakAbs)
						{
							peakAbs = abs;
						}
					}

					break;
				}
			case SampleEncoding.Pcm16:
				{
					short* samples = (short*)dataPtr;
					for (int frame = 0; frame < frameCount; frame++)
					{
						int baseIdx = frame * channels;
						float sum = 0.0f;
						for (int ch = 0; ch < channels; ch++)
						{
							sum += samples[baseIdx + ch] * (1.0f / 32768.0f);
						}

						float mono = sum * invChannels;
						_ringBuffer[writeIdx] = mono;
						writeIdx = (writeIdx + 1) & (FftSize - 1);

						float abs = MathF.Abs(mono);
						if (abs > peakAbs)
						{
							peakAbs = abs;
						}
					}

					break;
				}
			case SampleEncoding.Pcm24:
				{
					byte* bytes = (byte*)dataPtr;
					int blockAlign = format.BlockAlign;
					for (int frame = 0; frame < frameCount; frame++)
					{
						int frameOffset = frame * blockAlign;
						float sum = 0.0f;
						for (int ch = 0; ch < channels; ch++)
						{
							int sampleOffset = frameOffset + (ch * 3);
							int raw = bytes[sampleOffset] |
									  (bytes[sampleOffset + 1] << 8) |
									  ((sbyte)bytes[sampleOffset + 2] << 16);
							sum += raw * (1.0f / 8388608.0f);
						}

						float mono = sum * invChannels;
						_ringBuffer[writeIdx] = mono;
						writeIdx = (writeIdx + 1) & (FftSize - 1);

						float abs = MathF.Abs(mono);
						if (abs > peakAbs)
						{
							peakAbs = abs;
						}
					}

					break;
				}
			case SampleEncoding.Pcm32:
				{
					int* samples = (int*)dataPtr;
					for (int frame = 0; frame < frameCount; frame++)
					{
						int baseIdx = frame * channels;
						float sum = 0.0f;
						for (int ch = 0; ch < channels; ch++)
						{
							sum += samples[baseIdx + ch] * (1.0f / 2147483648.0f);
						}

						float mono = sum * invChannels;
						_ringBuffer[writeIdx] = mono;
						writeIdx = (writeIdx + 1) & (FftSize - 1);

						float abs = MathF.Abs(mono);
						if (abs > peakAbs)
						{
							peakAbs = abs;
						}
					}

					break;
				}
		}

		_ringWriteIndex = writeIdx;
		return peakAbs > 1e-5f;
	}

	private void WriteSilenceToRingBuffer(int frameCount)
	{
		if (frameCount >= FftSize)
		{
			Array.Clear(_ringBuffer);
			_ringWriteIndex = 0;
			return;
		}

		int writeIdx = _ringWriteIndex;
		for (int i = 0; i < frameCount; i++)
		{
			_ringBuffer[writeIdx] = 0.0f;
			writeIdx = (writeIdx + 1) & (FftSize - 1);
		}

		_ringWriteIndex = writeIdx;
	}

	private bool ComputeSpectrumFrame(int sampleRate)
	{
		int readIdx = _ringWriteIndex;
		for (int i = 0; i < FftSize; i++)
		{
			_fftReal[i] = _ringBuffer[readIdx] * _hannWindow[i];
			_fftImag[i] = 0.0f;
			readIdx = (readIdx + 1) & (FftSize - 1);
		}

		ComputeFft(_fftReal, _fftImag);

		int halfBins = FftSize / 2;
		float nyquist = sampleRate * 0.5f;
		float maxFreq = MathF.Min(MaxFreqHz, nyquist * 0.95f);
		float freqRatio = maxFreq / MinFreqHz;
		float fftScale = 4.0f / FftSize;
		float dbRange = MaxDecibels - MinDecibels;
		bool anyBarVisible = false;

		for (int i = 0; i < DefaultBarCount; i++)
		{
			float fLow = MinFreqHz * MathF.Pow(freqRatio, i / (float)DefaultBarCount);
			float fHigh = MinFreqHz * MathF.Pow(freqRatio, (i + 1) / (float)DefaultBarCount);

			float binLowF = (fLow * FftSize) / sampleRate;
			float binHighF = (fHigh * FftSize) / sampleRate;

			float bandMagnitude;
			if (binHighF - binLowF < 1.0f)
			{
				float centerBin = Math.Clamp((binLowF + binHighF) * 0.5f, 1.0f, halfBins - 2);
				int b0 = (int)centerBin;
				float frac = centerBin - b0;
				float m0 = GetBinMagnitude(b0, fftScale);
				float m1 = GetBinMagnitude(b0 + 1, fftScale);
				bandMagnitude = m0 + ((m1 - m0) * frac);
			}
			else
			{
				int startBin = Math.Clamp((int)MathF.Floor(binLowF), 1, halfBins - 1);
				int endBin = Math.Clamp((int)MathF.Ceiling(binHighF), startBin + 1, halfBins);
				float sumSq = 0.0f;
				float peak = 0.0f;
				int count = 0;

				for (int b = startBin; b < endBin; b++)
				{
					float mag = GetBinMagnitude(b, fftScale);
					sumSq += mag * mag;
					if (mag > peak)
					{
						peak = mag;
					}

					count++;
				}

				float rms = count > 0 ? MathF.Sqrt(sumSq / count) : 0.0f;
				bandMagnitude = (rms * 0.5f) + (peak * 0.5f);
			}

			float db = 20.0f * MathF.Log10(bandMagnitude + 1e-10f);
			float normalized = Math.Clamp((db - MinDecibels) / dbRange, 0.0f, 1.0f);
			float eqTilt = 0.90f + ((i / (float)(DefaultBarCount - 1)) * 0.55f);
			float target = Math.Clamp(MathF.Pow(normalized, 1.35f) * eqTilt, 0.0f, 1.0f);

			float current = _smoothedBars[i];
			float alpha = target > current ? AttackSmoothing : ReleaseSmoothing;
			float next = current + ((target - current) * alpha);

			if (next < SilenceClampThreshold)
			{
				next = 0.0f;
			}
			else
			{
				anyBarVisible = true;
			}

			_smoothedBars[i] = next;
		}

		return anyBarVisible;
	}

	private float GetBinMagnitude(int bin, float invFftSize)
	{
		float re = _fftReal[bin];
		float im = _fftImag[bin];
		return MathF.Sqrt((re * re) + (im * im)) * invFftSize;
	}

	private static void ComputeFft(float[] real, float[] imag)
	{
		int n = real.Length;
		int j = 0;

		for (int i = 1; i < n; i++)
		{
			int bit = n >> 1;
			while ((j & bit) != 0)
			{
				j ^= bit;
				bit >>= 1;
			}

			j ^= bit;

			if (i < j)
			{
				(real[i], real[j]) = (real[j], real[i]);
				(imag[i], imag[j]) = (imag[j], imag[i]);
			}
		}

		for (int len = 2; len <= n; len <<= 1)
		{
			int halfLen = len >> 1;
			double angle = (-2.0 * Math.PI) / len;
			double wStepReal = Math.Cos(angle);
			double wStepImag = Math.Sin(angle);

			for (int i = 0; i < n; i += len)
			{
				double wReal = 1.0;
				double wImag = 0.0;

				for (int k = 0; k < halfLen; k++)
				{
					int evenIdx = i + k;
					int oddIdx = evenIdx + halfLen;

					double oddReal = real[oddIdx];
					double oddImag = imag[oddIdx];

					double tReal = (wReal * oddReal) - (wImag * oddImag);
					double tImag = (wReal * oddImag) + (wImag * oddReal);

					double evenReal = real[evenIdx];
					double evenImag = imag[evenIdx];

					real[evenIdx] = (float)(evenReal + tReal);
					imag[evenIdx] = (float)(evenImag + tImag);
					real[oddIdx] = (float)(evenReal - tReal);
					imag[oddIdx] = (float)(evenImag - tImag);

					double nextWReal = (wReal * wStepReal) - (wImag * wStepImag);
					wImag = (wReal * wStepImag) + (wImag * wStepReal);
					wReal = nextWReal;
				}
			}
		}
	}

	private void PublishSmoothedLevels()
	{
		lock (_levelsLock)
		{
			Array.Copy(_smoothedBars, _latestLevels, DefaultBarCount);
		}

		ScheduleUiDispatch();
	}

	private void ClearPublishedLevels()
	{
		Array.Clear(_smoothedBars);
		lock (_levelsLock)
		{
			Array.Clear(_latestLevels);
		}

		ScheduleUiDispatch();
	}

	private void ScheduleUiDispatch()
	{
		if (_isDisposed || _dispatcher.HasShutdownStarted)
		{
			return;
		}

		if (Interlocked.Exchange(ref _uiDispatchPending, 1) == 0)
		{
			_dispatcher.BeginInvoke(DispatcherPriority.Render, DispatchLevelsOnUiThread);
		}
	}

	private void DispatchLevelsOnUiThread()
	{
		Interlocked.Exchange(ref _uiDispatchPending, 0);

		if (_isDisposed)
		{
			return;
		}

		float[] targetBuffer = _useBufferA ? _uiBufferA : _uiBufferB;
		_useBufferA = !_useBufferA;

		lock (_levelsLock)
		{
			Array.Copy(_latestLevels, targetBuffer, DefaultBarCount);
		}

		LevelsUpdated?.Invoke(targetBuffer);
	}

	private static unsafe bool TryParseAudioFormat(nint formatPtr, out CaptureFormat format)
	{
		format = default;
		WaveFormatEx* baseFmt = (WaveFormatEx*)formatPtr;

		if (baseFmt->Channels == 0 || baseFmt->SamplesPerSec == 0)
		{
			return false;
		}

		SampleEncoding encoding;
		if (baseFmt->FormatTag == WaveFormatTagExtensible && baseFmt->ExtraSize >= 22)
		{
			WaveFormatExtensible* extFmt = (WaveFormatExtensible*)formatPtr;
			if (extFmt->SubFormat == KsDataFormatSubTypeIeeeFloat && baseFmt->BitsPerSample == 32)
			{
				encoding = SampleEncoding.Float32;
			}
			else if (extFmt->SubFormat == KsDataFormatSubTypePcm)
			{
				encoding = baseFmt->BitsPerSample switch
				{
					16 => SampleEncoding.Pcm16,
					24 => SampleEncoding.Pcm24,
					32 => SampleEncoding.Pcm32,
					_ => SampleEncoding.Unsupported
				};
			}
			else
			{
				encoding = SampleEncoding.Unsupported;
			}
		}
		else if (baseFmt->FormatTag == WaveFormatTagIeeeFloat && baseFmt->BitsPerSample == 32)
		{
			encoding = SampleEncoding.Float32;
		}
		else if (baseFmt->FormatTag == WaveFormatTagPcm)
		{
			encoding = baseFmt->BitsPerSample switch
			{
				16 => SampleEncoding.Pcm16,
				24 => SampleEncoding.Pcm24,
				32 => SampleEncoding.Pcm32,
				_ => SampleEncoding.Unsupported
			};
		}
		else
		{
			encoding = SampleEncoding.Unsupported;
		}

		if (encoding == SampleEncoding.Unsupported)
		{
			return false;
		}

		format = new CaptureFormat(
			(int)baseFmt->SamplesPerSec,
			baseFmt->Channels,
			baseFmt->BlockAlign,
			encoding);
		return true;
	}

	private static T? WrapComPointer<T>(nint ptr) where T : class
	{
		if (ptr == nint.Zero)
		{
			return null;
		}

		try
		{
			return ComWrappers.GetOrCreateObjectForComInstance(ptr, CreateObjectFlags.UniqueInstance) as T;
		}
		finally
		{
			Marshal.Release(ptr);
		}
	}

	private static void ReleaseCom<T>(ref T? comObject) where T : class
	{
		if (comObject is ComObject managedComObject)
		{
			managedComObject.FinalRelease();
		}

		comObject = null;
	}

	[LibraryImport("ole32.dll")]
	private static partial int CoCreateInstance(
		in Guid rclsid,
		nint pUnkOuter,
		uint dwClsContext,
		in Guid riid,
		out nint ppv);

	private enum SampleEncoding
	{
		Unsupported,
		Float32,
		Pcm16,
		Pcm24,
		Pcm32
	}

	private readonly record struct CaptureFormat(
		int SampleRate,
		int Channels,
		int BlockAlign,
		SampleEncoding Encoding);

}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct WaveFormatEx
{
	public ushort FormatTag;
	public ushort Channels;
	public uint SamplesPerSec;
	public uint AvgBytesPerSec;
	public ushort BlockAlign;
	public ushort BitsPerSample;
	public ushort ExtraSize;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct WaveFormatExtensible
{
	public WaveFormatEx Format;
	public ushort ValidBitsPerSample;
	public uint ChannelMask;
	public Guid SubFormat;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
	public Guid FormatId;
	public uint PropertyId;
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal partial interface IMMDeviceEnumerator
{
	[PreserveSig]
	int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out nint ppDevices);

	[PreserveSig]
	int GetDefaultAudioEndpoint(int dataFlow, int role, out nint ppEndpoint);

	[PreserveSig]
	int GetDevice(string pwstrId, out nint ppDevice);

	[PreserveSig]
	int RegisterEndpointNotificationCallback(IMMNotificationClient pClient);

	[PreserveSig]
	int UnregisterEndpointNotificationCallback(IMMNotificationClient pClient);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
internal partial interface IMMNotificationClient
{
	[PreserveSig]
	int OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState);

	[PreserveSig]
	int OnDeviceAdded(string pwstrDeviceId);

	[PreserveSig]
	int OnDeviceRemoved(string pwstrDeviceId);

	[PreserveSig]
	int OnDefaultDeviceChanged(int flow, int role, string? pwstrDefaultDeviceId);

	[PreserveSig]
	int OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key);
}

[GeneratedComInterface]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal partial interface IMMDevice
{
	[PreserveSig]
	int Activate(in Guid iid, uint dwClsCtx, nint pActivationParams, out nint ppInterface);

	[PreserveSig]
	int OpenPropertyStore(uint stgmAccess, out nint ppProperties);

	[PreserveSig]
	int GetId(out nint ppstrId);

	[PreserveSig]
	int GetState(out uint pdwState);
}

[GeneratedComInterface]
[Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
internal partial interface IPropertyStore
{
	[PreserveSig]
	int GetCount(out uint cProps);

	[PreserveSig]
	int GetAt(uint iProp, out PropertyKey pkey);

	[PreserveSig]
	int GetValue(in PropertyKey key, out EapoConfigService.PropVariant pv);

	[PreserveSig]
	int SetValue(in PropertyKey key, in EapoConfigService.PropVariant propvar);

	[PreserveSig]
	int Commit();
}

[GeneratedComInterface]
[Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
internal partial interface IAudioClient
{
	[PreserveSig]
	int Initialize(int shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, nint pFormat, nint audioSessionGuid);

	[PreserveSig]
	int GetBufferSize(out uint pNumBufferFrames);

	[PreserveSig]
	int GetStreamLatency(out long phnsLatency);

	[PreserveSig]
	int GetCurrentPadding(out uint pNumPaddingFrames);

	[PreserveSig]
	int IsFormatSupported(int shareMode, nint pFormat, out nint ppClosestMatch);

	[PreserveSig]
	int GetMixFormat(out nint ppDeviceFormat);

	[PreserveSig]
	int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);

	[PreserveSig]
	int Start();

	[PreserveSig]
	int Stop();

	[PreserveSig]
	int Reset();

	[PreserveSig]
	int SetEventHandle(nint eventHandle);

	[PreserveSig]
	int GetService(in Guid riid, out nint ppv);
}

[GeneratedComInterface]
[Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
internal partial interface IAudioCaptureClient
{
	[PreserveSig]
	int GetBuffer(out nint ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);

	[PreserveSig]
	int ReleaseBuffer(uint numFramesRead);

	[PreserveSig]
	int GetNextPacketSize(out uint pNumFramesInNextPacket);
}

[GeneratedComClass]
internal sealed partial class NotificationClient(Action onDefaultRenderDeviceChanged) : IMMNotificationClient
{
	private const int EDataFlowRender = 0;
	private const int ERoleMultimedia = 1;

	public int OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState) => 0;

	public int OnDeviceAdded(string pwstrDeviceId) => 0;

	public int OnDeviceRemoved(string pwstrDeviceId) => 0;

	public int OnDefaultDeviceChanged(int flow, int role, string? pwstrDefaultDeviceId)
	{
		if (flow == EDataFlowRender && role == ERoleMultimedia)
		{
			onDefaultRenderDeviceChanged();
		}

		return 0;
	}

	public int OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) => 0;
}