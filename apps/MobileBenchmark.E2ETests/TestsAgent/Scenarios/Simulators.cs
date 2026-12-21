// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace MobileBenchmark.E2ETests.TestsAgent.Scenarios;

/// <summary>
/// The iOS simulator helpers of upstream's <c>tests-agent/scenarios.e2e.ts</c>: <c>receiptCaptureTime</c>, <c>datedReceipt</c>,
/// <c>bootedSimulators</c>, <c>setSimulatorLocale</c>, <c>seedReceiptPhoto</c> and <c>readMarker</c>.
/// </summary>
internal static class Simulators
{
    private static readonly HashSet<string> Localized = [];
    private static readonly object Gate = new();

    /// <summary>Upstream's <c>receiptCaptureTime</c>: the seeded photo's capture time, in the current year.</summary>
    public static string ReceiptCaptureTime() =>
        string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now.Year}:10:15 10:27:00");

    /// <summary>
    /// Upstream's <c>datedReceipt</c>: <c>icon.png</c> with an <c>eXIf</c> chunk holding <c>DateTimeOriginal</c>: a big-endian TIFF header,
    /// IFD0 pointing at an Exif IFD, and the Exif IFD's one entry, the 20-byte date string.
    /// </summary>
    public static byte[] DatedReceipt(string time)
    {
        var png = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Assets", "icon.png"));
        var exif = new byte[64];
        Encoding.Latin1.GetBytes("MM").CopyTo(exif, 0);
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32BigEndian(exif.AsSpan(4), 8);
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(10), 0x8769);
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(12), 4);
        BinaryPrimitives.WriteUInt32BigEndian(exif.AsSpan(14), 1);
        BinaryPrimitives.WriteUInt32BigEndian(exif.AsSpan(18), 26);
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(28), 0x9003);
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(30), 2);
        BinaryPrimitives.WriteUInt32BigEndian(exif.AsSpan(32), 20);
        BinaryPrimitives.WriteUInt32BigEndian(exif.AsSpan(36), 44);
        Encoding.Latin1.GetBytes(time).CopyTo(exif, 44);
        var type = Encoding.Latin1.GetBytes("eXIf");
        var chunk = new byte[12 + exif.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(0), (uint)exif.Length);
        type.CopyTo(chunk, 4);
        exif.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + exif.Length), Crc32([.. type, .. exif]));
        // IHDR is always first: 8 bytes of signature, then its 25-byte chunk.
        return [.. png.AsSpan(0, 33), .. chunk, .. png.AsSpan(33)];
    }

    /// <summary>
    /// Upstream's <c>setSimulatorLocale</c>: puts every booted simulator on the <c>en_US</c> locale, in English, with the 12-hour clock,
    /// whatever region the host Mac is set to. Each simulator is set once per process.
    /// </summary>
    public static void SetSimulatorLocale()
    {
        lock (Gate)
        {
            foreach (var (udid, _) in BootedSimulators())
            {
                if (Localized.Contains(udid))
                {
                    continue;
                }

                Run("xcrun", "simctl", "spawn", udid, "defaults", "write", "-g", "AppleLocale", "en_US");
                Run("xcrun", "simctl", "spawn", udid, "defaults", "write", "-g", "AppleLanguages", "-array", "en");
                Run(
                    "xcrun",
                    "simctl",
                    "spawn",
                    udid,
                    "defaults",
                    "write",
                    "-g",
                    "AppleICUForce24HourTime",
                    "-bool",
                    "NO"
                );
                Localized.Add(udid);
            }
        }
    }

    /// <summary>
    /// Upstream's <c>seedReceiptPhoto</c>: the photo the picker scenario expects in the library, added once to every booted simulator.
    /// A marker in the simulator's own <c>Media</c> directory keeps a rerun from adding a copy; it holds the capture time, so a new year
    /// adds a photo under this year's name.
    /// </summary>
    public static void SeedReceiptPhoto()
    {
        var time = ReceiptCaptureTime();
        var pending = BootedSimulators()
            .Select(device => (device, marker: Path.Combine(device.DataPath, "Media", "e2e-mobile-benchmark-receipt")))
            .Where(item => ReadMarker(item.marker) != time)
            .ToList();
        if (pending.Count == 0)
        {
            return;
        }

        var dir = Directory.CreateTempSubdirectory("e2e-receipt-");
        try
        {
            var photo = Path.Combine(dir.FullName, "icon.png");
            File.WriteAllBytes(photo, DatedReceipt(time));
            foreach (var (device, marker) in pending)
            {
                Run("xcrun", "simctl", "addmedia", device.Udid, photo);
                Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
                File.WriteAllText(marker, time);
            }
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    /// <summary>Upstream's <c>readMarker</c>: the capture time a simulator was seeded with, or null before the first seed.</summary>
    private static string? ReadMarker(string marker)
    {
        try
        {
            return File.ReadAllText(marker);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Upstream's <c>bootedSimulators</c>: every booted iOS simulator, with the directory that holds its data.</summary>
    private static List<(string Udid, string DataPath)> BootedSimulators()
    {
        using var json = JsonDocument.Parse(Run("xcrun", "simctl", "list", "devices", "booted", "-j"));
        var result = new List<(string, string)>();
        foreach (var runtime in json.RootElement.GetProperty("devices").EnumerateObject())
        {
            foreach (var device in runtime.Value.EnumerateArray())
            {
                if (device.GetProperty("state").GetString() == "Booted")
                {
                    result.Add((device.GetProperty("udid").GetString()!, device.GetProperty("dataPath").GetString()!));
                }
            }
        }

        return result;
    }

    private static string Run(string file, params string[] args)
    {
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"{file} did not start.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{file} {string.Join(' ', args)} did not finish in 60 seconds.");
        }

        if (!Task.WaitAll([stdout, stderr], TimeSpan.FromSeconds(10)))
        {
            throw new TimeoutException($"{file} {string.Join(' ', args)} left its output open.");
        }

        return process.ExitCode == 0
            ? stdout.Result
            : throw new InvalidOperationException($"{file} {string.Join(' ', args)} failed: {stderr.Result}");
    }

    /// <summary>Node's <c>zlib.crc32</c>.</summary>
    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
