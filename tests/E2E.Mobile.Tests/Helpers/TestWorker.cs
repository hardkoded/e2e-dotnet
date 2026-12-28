// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests;

/// <summary>One worker the v2 engine started, and the handles it opens, as upstream's <c>h.start()</c> and <c>h.open()</c> do.</summary>
internal sealed class TestWorker
{
    private readonly EngineWorker _worker;
    private int _attempts;

    private TestWorker(EngineWorker worker)
    {
        _worker = worker;
    }

    /// <summary>A call as a test makes it.</summary>
    public static EngineCall Call { get; } =
        new(CancellationToken.None, TimeSpan.FromSeconds(30), OperationOrigin.Test);

    public static async Task<TestWorker> StartAsync(
        Harness h,
        int workerSlot = 0,
        string runId = "run-1",
        IReadOnlyDictionary<string, string?>? env = null,
        Action<string>? log = null,
        Func<Task<IReadOnlyList<string>>>? getReservedResources = null
    ) => await StartAsync(h.Engine.Definition, h.Root, workerSlot, runId, env, log, getReservedResources);

    public static async Task<TestWorker> StartAsync(
        Engine<MobileResource> engine,
        string projectRoot,
        int workerSlot = 0,
        string runId = "run-1",
        IReadOnlyDictionary<string, string?>? env = null,
        Action<string>? log = null,
        Func<Task<IReadOnlyList<string>>>? getReservedResources = null,
        string targetName = "ios"
    ) =>
        new(
            await engine.Start!(
                new EngineStartOptions<MobileResource>
                {
                    ProjectRoot = projectRoot,
                    Worker = new MobileResource
                    {
                        RunId = runId,
                        TargetName = targetName,
                        WorkerSlot = workerSlot,
                        Env = (env ?? new Dictionary<string, string?>())
                            .Where(pair => pair.Value is not null)
                            .ToDictionary(pair => pair.Key, pair => pair.Value!),
                    },
                    GetReservedResources = getReservedResources is null ? null : _ => getReservedResources(),
                    OnEvent = notice => log?.Invoke(notice.Message),
                }
            )
        );

    public Task<EngineSessionHandle> OpenAsync(
        string? attemptId = null,
        object? overrides = null,
        CancellationToken signal = default
    ) =>
        _worker.Open(
            new EngineOpenOptions
            {
                AttemptId = attemptId ?? $"a{Interlocked.Increment(ref _attempts)}",
                Overrides = overrides,
                Signal = signal,
            }
        );

    public Task DisposeAsync(EngineDisposeOptions? options = null) =>
        _worker.Dispose(options ?? new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) });
}
