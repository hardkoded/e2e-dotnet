// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using CoreVideo = E2E.MobileExperimental.Core.Android.Video;

namespace E2E.MobileExperimental.Tests.Core.Video;

/// <summary>Upstream's tests in <c>android/video.rs</c>.</summary>
public sealed class VideoTests
{
    private static byte[] Word(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Atom(ReadOnlySpan<byte> name, byte[] body) =>
        [.. Word((uint)body.Length + 8), .. name, .. body];

    private static double? Duration(byte[] file)
    {
        using var stream = new MemoryStream(file);
        return CoreVideo.DurationMs(stream);
    }

    [Fact]
    public void A_recording_plays_only_with_its_index()
    {
        // Version 0: flags, created, modified, 1000 units per second, 2500 of them.
        var mvhd = Atom("mvhd"u8, [.. Word(0), .. Word(0), .. Word(0), .. Word(1000), .. Word(2500)]);
        var mdat = new byte[100];
        Array.Fill(mdat, (byte)7);
        byte[] cutOff = [.. Atom("ftyp"u8, [.. "isom"u8]), .. Atom("mdat"u8, mdat)];
        byte[] whole = [.. cutOff, .. Atom("moov"u8, mvhd)];
        Assert.Equal(2500.0, Duration(whole));
        Assert.Null(Duration(cutOff));
        // The recorder reserves the size of its data and fills it in at the end.
        byte[] growing = [.. Atom("ftyp"u8, [.. "isom"u8]), .. Word(900), .. "mdat"u8, .. mdat.AsSpan(0, 20)];
        Assert.Null(Duration(growing));
    }
}
