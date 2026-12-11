// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
namespace ProperHush.Services;

public interface IAudioVisualizerService : IDisposable
{
	int BarCount { get; }
	event Action<float[]>? LevelsUpdated;
	void Start();
	void Stop();
}