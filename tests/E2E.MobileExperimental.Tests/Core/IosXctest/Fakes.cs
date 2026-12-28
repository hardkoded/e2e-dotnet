// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Core.IosXctest;

/// <summary>What the tests of <c>ios_xctest</c> share.</summary>
internal static class Fakes
{
    public static CoreCall Call(string label, int milliseconds) =>
        new(label, TimeSpan.FromMilliseconds(milliseconds), new CancelToken());

    /// <summary>Upstream's <c>protocol::reply_frame</c>.</summary>
    public static byte[] ReplyFrame(bool ok, string json, ReadOnlySpan<byte> blob = default)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var frame = new byte[13 + body.Length + blob.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)body.Length);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), (uint)blob.Length);
        frame[8] = ok ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(9), 7);
        body.CopyTo(frame, 13);
        blob.CopyTo(frame.AsSpan(13 + body.Length));
        return frame;
    }

    public static DriverFailure Fails(Action step) => Assert.Throws<DriverFailureException>(step).Failure;

    public static DriverFailure Fails<T>(Func<T> step) =>
        Assert.Throws<DriverFailureException>(() => _ = step()).Failure;
}

/// <summary>Upstream's <c>#[cfg(target_os = "macos")]</c> on a test.</summary>
internal sealed class FactMacAttribute : FactAttribute
{
    public FactMacAttribute()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip = "Upstream runs it on macOS only.";
        }
    }
}
