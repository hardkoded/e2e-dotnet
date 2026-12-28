// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E.MobileExperimental.Core.Android;

/// <summary>
/// The server that runs on the device, built by <c>AndroidServer/build.ts</c> and kept in this library, so a machine that only
/// drives devices needs no Android SDK. Upstream's <c>android/artifacts.rs</c>.
/// </summary>
internal static class Artifacts
{
    public const string Package = "dev.e2e.android";
    public const string MainClass = "dev.e2e.android.AppProcessMain";
    public const string Instrumentation = "dev.e2e.android/.EngineInstrumentation";

    private static readonly byte[] DexBytes = Prebuilt("e2e-android.dex");
    private static readonly byte[] ApkBytes = Prebuilt("e2e-android.apk");
    private static readonly string SourceStamp = Encoding
        .UTF8.GetString(Prebuilt("sources.txt"))
        .Trim(' ', '\t', '\n', '\f', '\r');

    /// <summary>Runs under <c>app_process</c>, with nothing installed.</summary>
    public static ReadOnlyMemory<byte> Dex => DexBytes;

    /// <summary>The same code for <c>am instrument</c>.</summary>
    public static ReadOnlyMemory<byte> Apk => ApkBytes;

    /// <summary>The hash of the sources both were built from.</summary>
    public static string Stamp() => SourceStamp;

    /// <summary>The version code <c>build.ts</c> gave the APK: the low 30 bits of the stamp, plus one.</summary>
    public static uint VersionCode()
    {
        ulong.TryParse(Stamp(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var stamp);
        return (uint)(stamp & 0x3fff_ffff) + 1;
    }

    /// <summary>Named after its content, so a session never starts a server of another version.</summary>
    public static string DexPath() => $"/data/local/tmp/e2e-android-{Stamp()}.dex";

    // .NET-only: Rust's `include_bytes!` and `include_str!`.
    private static byte[] Prebuilt(string name)
    {
        var resource = $"E2E.MobileExperimental.AndroidServer.{name}";
        using var stream = typeof(Artifacts).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"{resource} is not embedded in the assembly");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
