// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>A driver call a surface runs. Upstream's <c>Run</c>.</summary>
internal delegate Task<Envelope<T>> Run<T>(IOpenMobileDriver driver, DriverCall call);

/// <summary>Upstream's <c>surface-link.ts</c>: the open driver, and the commands it has in flight.</summary>
internal sealed class DriverLink(Func<Action<string, double>?> timing, TimeProvider? time = null)
{
    private readonly HashSet<Task> _inflight = [];

    private readonly Lock _gate = new();

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public IOpenMobileDriver? Driver { get; set; }

    public string? Where { get; set; }

    public bool SeesFrames => Driver?.Session.Device.Kind is DeviceKind.Simulator or DeviceKind.Emulator;

    [SlopwatchSuppress("SW003", "As upstream: a listener's failure is not the device's, and is dropped")]
    public static void TellHarness(Action call)
    {
        ArgumentNullException.ThrowIfNull(call);
#pragma warning disable CA1031 // A listener's failure is not the device's.
        try
        {
            call();
        }
        catch (Exception) { }
#pragma warning restore CA1031
    }

    public IOpenMobileDriver RequireDriver() =>
        Driver ?? throw Support.InvalidState("the mobile engine is not started");

    public Task<T> Command<T>(string label, Run<T> run, EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(operation);
        var driver = RequireDriver();

        async Task<T> Answer() =>
            Errors.Answered(await run(driver, Support.BoundedCall(operation, _time)).ConfigureAwait(false));

        return Errors.RunCommand(label, () => Track(Answer()), operation.Signal, Where, operation.TimeoutSignal);
    }

    public Task<T> Input<T>(string label, EngineCall operation, Func<IOpenMobileDriver, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(work);
        var driver = RequireDriver();
        return Errors.RunCommand(label, () => work(driver), operation.Signal, Where, operation.TimeoutSignal);
    }

    public Task<T> Timed<T>(string phase, Task<T> pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        if (timing() is not { } report)
        {
            return pending;
        }

        var start = _time.GetTimestamp();
        _ = pending.ContinueWith(
            _ => TellHarness(() => report($"mobile.{phase}", _time.GetElapsedTime(start).TotalMilliseconds)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return pending;
    }

    /// <summary>.NET-only: <see cref="Timed{T}(string, Task{T})"/> for a task with no value.</summary>
    public Task Timed(string phase, Task pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        if (timing() is not { } report)
        {
            return pending;
        }

        var start = _time.GetTimestamp();
        _ = pending.ContinueWith(
            _ => TellHarness(() => report($"mobile.{phase}", _time.GetElapsedTime(start).TotalMilliseconds)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return pending;
    }

    public Task<T> Track<T>(Task<T> pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        Track((Task)pending);
        return pending;
    }

    /// <summary>.NET-only: <see cref="Track{T}(Task{T})"/> for a task with no value.</summary>
    public Task Track(Task pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        lock (_gate)
        {
            _inflight.Add(pending);
        }

        _ = pending.ContinueWith(
            settled =>
            {
                lock (_gate)
                {
                    _inflight.Remove(settled);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return pending;
    }

    public async Task SettleInflight(CancellationToken signal)
    {
        while (Pending() is { Length: > 0 } pending)
        {
            await Timing
                .RaceAbortAsync(() => AllSettled(pending), signal, "settling in-flight device commands")
                .ConfigureAwait(false);
        }
    }

    public void WhenSettled(Action done)
    {
        ArgumentNullException.ThrowIfNull(done);
        var pending = Pending();
        if (pending.Length == 0)
        {
            done();
            return;
        }

        _ = AllSettled(pending)
            .ContinueWith(
                _ => WhenSettled(done),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
    }

    // Upstream's `Promise.allSettled`.
    private static async Task AllSettled(Task[] pending) =>
        await Task.WhenAll(pending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    private Task[] Pending()
    {
        lock (_gate)
        {
            return [.. _inflight.Where(task => !task.IsCompleted)];
        }
    }
}
