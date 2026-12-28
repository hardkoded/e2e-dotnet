// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.IO.Compression;
using SkiaSharp;

namespace E2E.MobileExperimental.Tests.Helpers;

/// <summary>Upstream's <c>DecodedPng</c>.</summary>
internal sealed record DecodedPng(int Width, int Height, int Channels, byte[] Pixels);

/// <summary>Upstream's <c>tests/helpers/png.ts</c>.</summary>
internal static class PngHelpers
{
    public static DecodedPng DecodePng(byte[] bytes)
    {
        using var codec = SKCodec.Create(new MemoryStream(bytes)) ?? throw new InvalidDataException("not a PNG");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        Assert.Equal(SKCodecResult.Success, codec.GetPixels(info, bitmap.GetPixels()));
        return new DecodedPng(info.Width, info.Height, 4, bitmap.Bytes);
    }

    public static byte[] RawPng(
        int width,
        int height,
        byte depth,
        byte colorType,
        IReadOnlyList<byte[]> rows,
        byte filter = 0
    )
    {
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = depth;
        header[9] = colorType;
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionMode.Compress, leaveOpen: true))
        {
            foreach (var row in rows)
            {
                zlib.WriteByte(filter);
                zlib.Write(row);
            }
        }

        return
        [
            137,
            80,
            78,
            71,
            13,
            10,
            26,
            10,
            .. Chunk("IHDR", header),
            .. Chunk("IDAT", compressed.ToArray()),
            .. Chunk("IEND", []),
        ];
    }

    /// <summary>Encodes with no filter, or with Paeth on every row when <paramref name="paeth"/>.</summary>
    public static byte[] EncodePng(DecodedPng image, bool paeth = false)
    {
        var channels = image.Channels;
        var stride = image.Width * channels;
        var rows = Enumerable
            .Range(0, image.Height)
            .Select(y =>
            {
                var row = image.Pixels.AsSpan(y * stride, stride).ToArray();
                if (!paeth)
                {
                    return row;
                }

                for (var x = 0; x < stride; x++)
                {
                    int left = x >= channels ? image.Pixels[(y * stride) + x - channels] : 0;
                    int up = y > 0 ? image.Pixels[((y - 1) * stride) + x] : 0;
                    int corner = x >= channels && y > 0 ? image.Pixels[((y - 1) * stride) + x - channels] : 0;
                    var guess = left + up - corner;
                    var (a, b, c) = (Math.Abs(guess - left), Math.Abs(guess - up), Math.Abs(guess - corner));
                    var predicted = a <= b && a <= c ? left : (b <= c ? up : corner);
                    row[x] = (byte)(row[x] - predicted);
                }

                return row;
            })
            .ToList();
        return RawPng(image.Width, image.Height, 8, channels == 4 ? (byte)6 : (byte)2, rows, paeth ? (byte)4 : (byte)0);
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[data.Length + 12];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        System.Text.Encoding.Latin1.GetBytes(type, chunk.AsSpan(4));
        data.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(data.Length + 8), Crc32(chunk.AsSpan(4, data.Length + 4)));
        return chunk;
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB88320;
            }
        }

        return ~crc;
    }
}
