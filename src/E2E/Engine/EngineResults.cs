// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>engine/results.ts</c> (<c>handleShapeProblem</c>): what an engine returns, held to the contract at the seam, so a wrong shape fails
/// where the engine produced it, not as a missing member later. .NET-only holder name: C# has no free functions.
/// </summary>
public static class EngineResults
{
    /// <summary>
    /// What is wrong with the members an opened handle declares, or null: a member that comes with another (<c>perform</c> with <c>actions</c>,
    /// <c>performAt</c> with <c>pointerActions</c>, video's start with its stop) and a group missing a required method. Read once at open, so a
    /// half-declared capability fails there and not at its first use. Upstream's <c>handleShapeProblem</c>.
    /// </summary>
    public static string? HandleShapeProblem(EngineSessionHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        (bool One, bool Other, string Rule)[] pairs =
        [
            (handle.Perform is not null, handle.Actions is not null, "declare perform and actions together"),
            (
                handle.PerformAt is not null,
                handle.PointerActions is not null,
                "declare performAt and pointerActions together"
            ),
            (
                handle.Artifacts?.StartVideo is not null,
                handle.Artifacts?.StopVideo is not null,
                "declare artifacts.startVideo and stopVideo together"
            ),
        ];
        foreach (var (one, other, rule) in pairs)
        {
            if (one != other)
            {
                return $"must {rule}";
            }
        }

        if (handle.Perform is not null && handle.Actions is not { Kinds.Count: > 0 })
        {
            return "must give perform with a non-empty actions.kinds";
        }

        if (handle.PerformAt is not null && handle.PointerActions is not { Kinds.Count: > 0 })
        {
            return "must give performAt with a non-empty pointerActions.kinds";
        }

        (string Name, object? Group, (string Method, bool Present)[] Required)[] groups =
        [
            (
                "keyboard",
                handle.Keyboard,
                [("type", handle.Keyboard?.Type is not null), ("press", handle.Keyboard?.Press is not null)]
            ),
            (
                "screens",
                handle.Screens,
                [
                    ("list", handle.Screens?.List is not null),
                    ("focus", handle.Screens?.Focus is not null),
                    ("close", handle.Screens?.Close is not null),
                ]
            ),
            (
                "storage",
                handle.Storage,
                [("get", handle.Storage?.Get is not null), ("set", handle.Storage?.Set is not null)]
            ),
            ("artifacts", handle.Artifacts, [("screenshot", handle.Artifacts?.Screenshot is not null)]),
        ];
        foreach (var (name, group, required) in groups)
        {
            if (group is null)
            {
                continue;
            }

            foreach (var (method, present) in required)
            {
                if (!present)
                {
                    return $"declares {name} without {name}.{method}()";
                }
            }
        }

        if (handle.Screens is not null && handle.Observe is null)
        {
            return "declares screens without observe";
        }

        return null;
    }
}

/// <summary>
/// The worker of an engine without <c>start</c> (upstream's <c>startEmpty</c>, <c>engine/manifest.ts</c>), and the lifecycle checks core makes where
/// it opens a handle (<c>HandleSession.open</c>, <c>engine/session.ts</c>). .NET-only holder name: C# has no free functions.
/// </summary>
public static class EngineWorkers
{
    /// <summary>How long a handle that opened after its session closed gets to dispose. Upstream's <c>LATE_HANDLE_DISPOSE_MS</c>.</summary>
    public static readonly TimeSpan LateHandleDisposeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The worker of an engine without <c>Start</c>: its handles declare nothing beside <c>Dispose</c>. Upstream's <c>startEmpty</c>.</summary>
    public static EngineWorker StartEmpty() =>
        new()
        {
            Open = _ => Task.FromResult(new EngineSessionHandle { Dispose = _ => Task.CompletedTask }),
            Dispose = _ => Task.CompletedTask,
        };

    /// <summary>What <see cref="PrepareAsync{TWorkerData}"/> provisioned: the entry of each worker, and what releases it.</summary>
    /// <param name="Workers">The entry of each worker, at most the slots asked for; null when the engine hands over none (the worker count is the run's own).</param>
    /// <param name="Dispose">Called after the last worker is gone, on every exit path; null when the engine declares none.</param>
    public sealed record PreparedWorkers<TWorkerData>(
        IReadOnlyList<TWorkerData>? Workers,
        Func<EngineDisposeOptions, Task>? Dispose
    );

    /// <summary>
    /// Runs one engine's <c>Prepare</c> for at most <c>MaxWorkers</c> workers, streaming its progress lines as notices, and returns the
    /// entry of each worker it can serve, at most <c>MaxWorkers</c> of them. An engine without <c>Prepare</c>, or one that hands over no
    /// entries, leaves the worker count to the run. A result with an empty list is <c>ENGINE_FAILURE</c>; more entries than slots are cut
    /// to the first slots, with a notice. Anything the hook throws that is not an <see cref="E2EException"/> is a non-retryable
    /// <c>ENGINE_FAILURE</c>. Upstream's <c>PreparedEngines.prepare</c> (<c>run/provision.ts</c>). The entries stay in-process here, so
    /// upstream's JSON-safety check of an entry, which guards the crossing to a worker process, does not apply.
    /// </summary>
    public static async Task<PreparedWorkers<TWorkerData>> PrepareAsync<TWorkerData>(
        Engine<TWorkerData> engine,
        EnginePrepareOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(options);
        if (engine.Prepare is null)
        {
            return new PreparedWorkers<TWorkerData>(null, null);
        }

        var label = $" while preparing engine {engine.Name} for target \"{options.TargetName}\"";
        EnginePrepareResult<TWorkerData>? result;
        try
        {
            result = await engine.Prepare(options).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException and not E2EException)
        {
            throw new EngineException(EngineErrorCodes.EngineFailure, $"prepare failed{label}: {cause.Message}", cause);
        }

        if (result is null)
        {
            return new PreparedWorkers<TWorkerData>(null, null);
        }

        if (result.Workers is null)
        {
            return new PreparedWorkers<TWorkerData>(null, result.Dispose);
        }

        if (result.Workers.Count == 0)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"prepare() returned no worker entry: the run has nothing to start a worker with{label}"
            );
        }

        var slots = Math.Max(1, options.MaxWorkers);
        if (result.Workers.Count > slots)
        {
            var asked = $"{slots} worker{(slots == 1 ? "" : "s")}";
            options.OnNotice(
                $"engine {engine.Name} prepared {result.Workers.Count} worker entries for at most {asked}; the run uses the first {slots}"
            );
        }

        return new PreparedWorkers<TWorkerData>([.. result.Workers.Take(slots)], result.Dispose);
    }

    /// <summary>
    /// Starts one worker of <paramref name="engine"/>: its <c>Start</c>, or the empty worker when it declares none.
    /// </summary>
    public static Task<EngineWorker> StartAsync<TWorkerData>(
        Engine<TWorkerData> engine,
        EngineStartOptions<TWorkerData> options
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(options);
        return engine.Start is null ? Task.FromResult(StartEmpty()) : engine.Start(options);
    }

    /// <summary>
    /// Opens one handle on <paramref name="worker"/> and holds it to the contract before anything keeps it. A throw that is not an
    /// <see cref="E2EException"/> is a non-retryable <c>ENGINE_FAILURE</c>; a handle without <c>Dispose</c>, or one that declares half a capability
    /// (<see cref="EngineResults.HandleShapeProblem"/>), is <c>ENGINE_FAILURE</c> too, and a handle with a dispose is disposed first. Upstream's
    /// <c>HandleSession.open</c>.
    /// </summary>
    public static async Task<EngineSessionHandle> OpenAsync(
        EngineWorker worker,
        string engineName,
        EngineOpenOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(worker);
        ArgumentNullException.ThrowIfNull(options);
        EngineSessionHandle? opened;
        try
        {
            opened = await worker.Open(options).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException and not E2EException)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"opening a handle on engine {engineName} failed: {cause.Message}",
                cause
            );
        }

        if (opened?.Dispose is null)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"engine {engineName} opened a handle without dispose()"
            );
        }

        string? problem;
        try
        {
            problem = EngineResults.HandleShapeProblem(opened);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            problem = $"could not be read: {cause.Message}";
        }

        if (problem is not null)
        {
            await DisposeLateAsync(opened).ConfigureAwait(false);
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"engine {engineName} opened a handle that {problem}"
            );
        }

        return opened;
    }

    /// <summary>
    /// Disposes a handle no one else will, within <see cref="LateHandleDisposeTimeout"/>, ignoring its failure. Upstream's <c>disposeLate</c>.
    /// </summary>
    private static async Task DisposeLateAsync(EngineSessionHandle handle)
    {
        using var cts = new CancellationTokenSource(LateHandleDisposeTimeout);
        try
        {
            await handle
                .Dispose!(new EngineDisposeOptions { Signal = cts.Token, Timeout = LateHandleDisposeTimeout })
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // The open already failed; a dispose that fails too adds nothing to report.
            System.Diagnostics.Debug.WriteLine($"late dispose of a refused handle failed: {cause.Message}");
        }
    }
}
