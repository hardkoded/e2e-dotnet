// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.EnginePool;

/// <summary>.NET-only: keeps the environment variables the ported tests touch isolated from the rest of the run.</summary>
internal sealed class PoolEnvironment : IDisposable
{
    private readonly string? _ci;
    private readonly string? _device;

    public PoolEnvironment()
    {
        _ci = Environment.GetEnvironmentVariable("CI");
        _device = Environment.GetEnvironmentVariable("E2E_DEVICE");
        Environment.SetEnvironmentVariable("CI", "");
        Environment.SetEnvironmentVariable("E2E_DEVICE", null);
    }

    public void Ci(string? value) => Environment.SetEnvironmentVariable("CI", value);

    public void Device(string? value) => Environment.SetEnvironmentVariable("E2E_DEVICE", value);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("CI", _ci);
        Environment.SetEnvironmentVariable("E2E_DEVICE", _device);
    }
}

/// <summary>Upstream's <c>notices()</c>: the lines a prepare or start event reports.</summary>
internal sealed class Notices
{
    private readonly Lock _gate = new();
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_gate)
            {
                return [.. _lines];
            }
        }
    }

    public void OnEvent(EngineEvent.Notice notice)
    {
        lock (_gate)
        {
            _lines.Add(notice.Message);
        }
    }
}

/// <summary>.NET-only helpers shared by the ported <c>engine-pool.test.ts</c> classes.</summary>
internal static class EnginePoolHelpers
{
    public const string HeldUdid = "6F1C7E2A-8D4B-4F3A-9C1E-2B7D5A9E0F13";

    public static DeviceInfo E17 { get; } = IosDevice("iPhone 17e", id: "U-17E");

    public static DeviceInfo P17 { get; } = IosDevice("iPhone 17 Pro", id: "U-17P");

    public static DeviceInfo IosDevice(
        string name,
        string? id = null,
        DeviceKind? kind = null,
        bool booted = true,
        string? osVersion = null
    ) =>
        FakeDriver.DeviceInfoOf(
            Platform.Ios,
            id: id ?? name,
            name: name,
            kind: kind,
            booted: booted,
            osVersion: osVersion
        );

    public static DeviceInfo AndroidDevice(
        string name,
        string? id = null,
        DeviceKind? kind = null,
        bool booted = true,
        string? osVersion = null,
        DeviceBackend? backend = null
    ) =>
        FakeDriver.DeviceInfoOf(
            Platform.Android,
            id: id ?? name,
            name: name,
            kind: kind,
            booted: booted,
            backend: backend,
            osVersion: osVersion
        );

    /// <summary>Upstream's <c>driven()</c>: the device ids a prepare bound.</summary>
    public static List<string> Driven(IReadOnlyList<MobileResource>? resources) =>
        [.. (resources ?? []).Select(resource => resource.Binding.DeviceId)];

    public static async Task WaitFor(Func<bool> condition, string because, int timeoutMs = 10_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                throw new TimeoutException(because);
            }

            await Task.Delay(5).ConfigureAwait(false);
        }
    }

    /// <summary>Starts a failing task and keeps its cause and the reservations the fake still held when it refused.</summary>
    public static async Task<(Exception? Cause, string[] Reserved)> CaptureFailure(Task task, Harness harness)
    {
        Exception? cause = null;
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            cause = error;
        }

        return (cause, [.. harness.Fake.Reserved]);
    }
}

[CollectionDefinition("EnginePool", DisableParallelization = true)]
public sealed class EnginePoolCollection;
