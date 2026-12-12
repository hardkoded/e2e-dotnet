// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.IO.Compression;

namespace BidiTestbed.E2ETests.Fixtures;

/// <summary>An RGBA image. Upstream's <c>Rgba</c> in <c>visual.e2e.ts</c>.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Data">Four bytes a pixel, row by row.</param>
public sealed record Rgba(int Width, int Height, byte[] Data)
{
    /// <summary>The color at a point, clamped into the image. Upstream's <c>rgbAt</c>.</summary>
    public (byte R, byte G, byte B) RgbAt(double x, double y)
    {
        var px = Math.Min(Width - 1, Math.Max(0, (int)Math.Floor(x + 0.5)));
        var py = Math.Min(Height - 1, Math.Max(0, (int)Math.Floor(y + 0.5)));
        var offset = (py * Width + px) * 4;
        return (Data[offset], Data[offset + 1], Data[offset + 2]);
    }
}

/// <summary>
/// Reads the pixels of a PNG the browser wrote: 8 bits a channel, RGB or RGBA, not interlaced. .NET-only: upstream's <c>readPng</c> decodes with
/// <c>@swc/anyfiles-image</c>, which has no counterpart in the .NET base class library.
/// </summary>
public static class PngPixels
{
    /// <summary>Upstream's <c>readPng</c>.</summary>
    public static Rgba Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (bytes.Length < 8 || !bytes.AsSpan(0, 8).SequenceEqual(signature))
        {
            throw new InvalidOperationException($"{path} is not an RGB or RGBA PNG");
        }

        int width = 0,
            height = 0,
            channels = 0;
        using var compressed = new MemoryStream();
        var offset = 8;
        while (offset + 8 <= bytes.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset, 4));
            var type = System.Text.Encoding.ASCII.GetString(bytes, offset + 4, 4);
            var data = bytes.AsSpan(offset + 8, length);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data[..4]);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..8]);
                var depth = data[8];
                var colorType = data[9];
                var interlace = data[12];
                channels = colorType switch
                {
                    2 => 3,
                    6 => 4,
                    _ => 0,
                };
                if (depth != 8 || channels == 0 || interlace != 0)
                {
                    throw new InvalidOperationException($"{path} is not an RGB or RGBA PNG");
                }
            }
            else if (type == "IDAT")
            {
                compressed.Write(data);
            }

            offset += 12 + length;
        }

        compressed.Position = 0;
        using var inflated = new ZLibStream(compressed, CompressionMode.Decompress);
        var stride = width * channels;
        var raw = new byte[(stride + 1) * height];
        inflated.ReadExactly(raw);
        var pixels = new byte[width * height * 4];
        var previous = new byte[stride];
        var line = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var filter = raw[y * (stride + 1)];
            raw.AsSpan(y * (stride + 1) + 1, stride).CopyTo(line);
            for (var i = 0; i < stride; i++)
            {
                var left = i >= channels ? line[i - channels] : 0;
                var up = previous[i];
                var upLeft = i >= channels ? previous[i - channels] : 0;
                line[i] = (byte)(
                    line[i]
                    + filter switch
                    {
                        1 => left,
                        2 => up,
                        3 => (left + up) / 2,
                        4 => Paeth(left, up, upLeft),
                        _ => 0,
                    }
                );
            }

            for (var x = 0; x < width; x++)
            {
                var target = (y * width + x) * 4;
                pixels[target] = line[x * channels];
                pixels[target + 1] = line[x * channels + 1];
                pixels[target + 2] = line[x * channels + 2];
                pixels[target + 3] = channels == 4 ? line[x * channels + 3] : (byte)255;
            }

            (previous, line) = (line, previous);
        }

        return new Rgba(width, height, pixels);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a
            : pb <= pc ? b
            : c;
    }
}
