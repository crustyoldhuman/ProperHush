// Copyright (C) 20// Copyright (C) 2026 Kevin Stanislawski
// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Resources;
using DrawingIcon = System.Drawing.Icon;
using DrawingPixelFormat = System.Drawing.Imaging.PixelFormat;

namespace ProperHush.Services;

public static partial class TrayIconLoader
{
	private const int SmCxSmIcon = 49;

	public static DrawingIcon LoadCrispTrayIcon(string packUri)
	{
		int targetSize = GetTrayIconPixelSize();
		StreamResourceInfo resourceInfo = Application.GetResourceStream(new Uri(packUri, UriKind.Absolute))
			?? throw new InvalidOperationException($"Tray icon resource not found: {packUri}");

		using Stream stream = resourceInfo.Stream;
		IconBitmapDecoder decoder = new(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);

		BitmapFrame sourceFrame = decoder.Frames
			.Where(f => f.PixelWidth == targetSize && f.PixelHeight == targetSize)
			.OrderByDescending(f => f.Format.BitsPerPixel)
			.FirstOrDefault()
			?? decoder.Frames
				.OrderByDescending(f => f.PixelWidth * f.PixelHeight)
				.ThenByDescending(f => f.Format.BitsPerPixel)
				.First();

		FormatConvertedBitmap pbgraFrame = new(sourceFrame, PixelFormats.Pbgra32, null, 0);
		pbgraFrame.Freeze();

		int srcWidth = pbgraFrame.PixelWidth;
		int srcHeight = pbgraFrame.PixelHeight;
		int stride = srcWidth * 4;
		byte[] pixels = new byte[stride * srcHeight];
		pbgraFrame.CopyPixels(pixels, stride, 0);

		Bitmap currentBitmap = CreateBitmapFromPixels(srcWidth, srcHeight, pixels, DrawingPixelFormat.Format32bppPArgb);
		try
		{
			if (srcWidth == targetSize && srcHeight == targetSize)
			{
				return CreateOwnedIcon(currentBitmap);
			}

			while (currentBitmap.Width > targetSize * 2 || currentBitmap.Height > targetSize * 2)
			{
				int nextWidth = Math.Max(targetSize, currentBitmap.Width / 2);
				int nextHeight = Math.Max(targetSize, currentBitmap.Height / 2);
				Bitmap nextBitmap = ResizePremultiplied(currentBitmap, nextWidth, nextHeight);
				currentBitmap.Dispose();
				currentBitmap = nextBitmap;
			}

			using Bitmap finalPremultiplied = ResizePremultiplied(currentBitmap, targetSize, targetSize);
			using Bitmap sharpenedArgb = UnpremultiplyAndSharpen(finalPremultiplied, sharpenAmount: 0.35f);
			return CreateOwnedIcon(sharpenedArgb);
		}
		finally
		{
			currentBitmap.Dispose();
		}
	}

	private static Bitmap CreateBitmapFromPixels(int width, int height, byte[] pixels, DrawingPixelFormat pixelFormat)
	{
		Bitmap bitmap = new(width, height, pixelFormat);
		int stride = width * 4;
		BitmapData bmpData = bitmap.LockBits(
			new Rectangle(0, 0, width, height),
			ImageLockMode.WriteOnly,
			pixelFormat);
		try
		{
			for (int y = 0; y < height; y++)
			{
				Marshal.Copy(pixels, y * stride, bmpData.Scan0 + (y * bmpData.Stride), stride);
			}
		}
		finally
		{
			bitmap.UnlockBits(bmpData);
		}

		return bitmap;
	}

	private static Bitmap ResizePremultiplied(Bitmap source, int width, int height)
	{
		Bitmap destination = new(width, height, DrawingPixelFormat.Format32bppPArgb);
		using Graphics graphics = Graphics.FromImage(destination);
		graphics.Clear(System.Drawing.Color.Transparent);
		graphics.CompositingMode = CompositingMode.SourceCopy;
		graphics.CompositingQuality = CompositingQuality.HighQuality;
		graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
		graphics.SmoothingMode = SmoothingMode.HighQuality;
		graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

		using ImageAttributes attributes = new();
		attributes.SetWrapMode(WrapMode.TileFlipXY);
		graphics.DrawImage(
			source,
			new Rectangle(0, 0, width, height),
			0,
			0,
			source.Width,
			source.Height,
			GraphicsUnit.Pixel,
			attributes);

		return destination;
	}

	private static Bitmap UnpremultiplyAndSharpen(Bitmap premultipliedSource, float sharpenAmount)
	{
		int width = premultipliedSource.Width;
		int height = premultipliedSource.Height;
		int stride = width * 4;
		byte[] src = new byte[stride * height];

		BitmapData srcData = premultipliedSource.LockBits(
			new Rectangle(0, 0, width, height),
			ImageLockMode.ReadOnly,
			DrawingPixelFormat.Format32bppPArgb);
		try
		{
			for (int y = 0; y < height; y++)
			{
				Marshal.Copy(srcData.Scan0 + (y * srcData.Stride), src, y * stride, stride);
			}
		}
		finally
		{
			premultipliedSource.UnlockBits(srcData);
		}

		byte[] unpremultiplied = new byte[src.Length];
		for (int i = 0; i < src.Length; i += 4)
		{
			byte a = src[i + 3];
			unpremultiplied[i + 3] = a;
			if (a == 0)
			{
				continue;
			}

			float invA = 255f / a;
			unpremultiplied[i] = (byte)Math.Clamp((int)MathF.Round(src[i] * invA), 0, 255);
			unpremultiplied[i + 1] = (byte)Math.Clamp((int)MathF.Round(src[i + 1] * invA), 0, 255);
			unpremultiplied[i + 2] = (byte)Math.Clamp((int)MathF.Round(src[i + 2] * invA), 0, 255);
		}

		byte[] dst = new byte[src.Length];
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				int idx = (y * stride) + (x * 4);
				byte a = unpremultiplied[idx + 3];
				dst[idx + 3] = a;
				if (a == 0)
				{
					continue;
				}

				float weightSum = 0f;
				float sumB = 0f;
				float sumG = 0f;
				float sumR = 0f;

				AccumulateNeighbor(unpremultiplied, width, height, stride, x - 1, y, ref sumB, ref sumG, ref sumR, ref weightSum);
				AccumulateNeighbor(unpremultiplied, width, height, stride, x + 1, y, ref sumB, ref sumG, ref sumR, ref weightSum);
				AccumulateNeighbor(unpremultiplied, width, height, stride, x, y - 1, ref sumB, ref sumG, ref sumR, ref weightSum);
				AccumulateNeighbor(unpremultiplied, width, height, stride, x, y + 1, ref sumB, ref sumG, ref sumR, ref weightSum);

				if (weightSum <= 0f)
				{
					dst[idx] = unpremultiplied[idx];
					dst[idx + 1] = unpremultiplied[idx + 1];
					dst[idx + 2] = unpremultiplied[idx + 2];
					continue;
				}

				float avgB = sumB / weightSum;
				float avgG = sumG / weightSum;
				float avgR = sumR / weightSum;

				dst[idx] = (byte)Math.Clamp((int)MathF.Round(unpremultiplied[idx] + (sharpenAmount * (unpremultiplied[idx] - avgB))), 0, 255);
				dst[idx + 1] = (byte)Math.Clamp((int)MathF.Round(unpremultiplied[idx + 1] + (sharpenAmount * (unpremultiplied[idx + 1] - avgG))), 0, 255);
				dst[idx + 2] = (byte)Math.Clamp((int)MathF.Round(unpremultiplied[idx + 2] + (sharpenAmount * (unpremultiplied[idx + 2] - avgR))), 0, 255);
			}
		}

		return CreateBitmapFromPixels(width, height, dst, DrawingPixelFormat.Format32bppArgb);
	}

	private static void AccumulateNeighbor(
		byte[] buffer,
		int width,
		int height,
		int stride,
		int x,
		int y,
		ref float sumB,
		ref float sumG,
		ref float sumR,
		ref float weightSum)
	{
		if (x < 0 || x >= width || y < 0 || y >= height)
		{
			return;
		}

		int idx = (y * stride) + (x * 4);
		byte a = buffer[idx + 3];
		if (a == 0)
		{
			return;
		}

		float weight = a / 255f;
		sumB += buffer[idx] * weight;
		sumG += buffer[idx + 1] * weight;
		sumR += buffer[idx + 2] * weight;
		weightSum += weight;
	}

	private static DrawingIcon CreateOwnedIcon(Bitmap bitmap)
	{
		nint hIcon = bitmap.GetHicon();
		try
		{
			using DrawingIcon tempIcon = DrawingIcon.FromHandle(hIcon);
			return (DrawingIcon)tempIcon.Clone();
		}
		finally
		{
			DestroyIcon(hIcon);
		}
	}

	private static int GetTrayIconPixelSize()
	{
		uint dpi = 96;
		nint taskbarHwnd = FindWindowW("Shell_TrayWnd", null);
		if (taskbarHwnd != nint.Zero)
		{
			uint taskbarDpi = GetDpiForWindow(taskbarHwnd);
			if (taskbarDpi >= 96)
			{
				dpi = taskbarDpi;
			}
		}
		else
		{
			uint systemDpi = GetDpiForSystem();
			if (systemDpi >= 96)
			{
				dpi = systemDpi;
			}
		}

		int size = GetSystemMetricsForDpi(SmCxSmIcon, dpi);
		return size > 0 ? size : 16;
	}

	[LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16, SetLastError = false)]
	private static partial nint FindWindowW(string lpClassName, string? lpWindowName);

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial uint GetDpiForWindow(nint hWnd);

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial uint GetDpiForSystem();

	[LibraryImport("user32.dll", SetLastError = false)]
	private static partial int GetSystemMetricsForDpi(int nIndex, uint dpi);

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool DestroyIcon(nint hIcon);
}