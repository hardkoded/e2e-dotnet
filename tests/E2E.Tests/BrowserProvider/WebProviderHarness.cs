// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.BrowserProvider;

/// <summary>A target the v2 web engine prepared: the engine, what its prepare handed back, and the lines prepare and its dispose logged. Upstream's <c>Prepared</c>.</summary>
internal sealed record Prepared(Engine<WebResource> Engine, EnginePrepareResult<WebResource> Result, List<string> Lines)
{
    /// <summary>Releases what prepare leased, as the run's teardown does.</summary>
    public Task DisposeAsync() => Result.Dispose!(new EngineDisposeOptions());
}

/// <summary>The helpers of upstream's <c>browser-provider.test.ts</c> and of the web <c>tests/helpers/harness.ts</c> it uses.</summary>
internal static class WebProviderHarness
{
    public static EnginePrepareOptions PrepareOptions(int demand, Action<string>? onNotice = null) =>
        new()
        {
            RunId = Runner.RunId,
            TargetName = Runner.TargetName,
            MaxWorkers = demand,
            Env = Runner.Token,
            OnEvent = line => onNotice?.Invoke(line.Message),
        };

    /// <summary>The v2 web engine of <paramref name="options"/>, attaching to the fakes <paramref name="dialer"/> hands out.</summary>
    public static Engine<WebResource> EngineOf(
        WebEngineOptions options,
        Dialer? dialer = null,
        TimeProvider? clock = null
    ) =>
        WebDefinition.DefineWebEngine(
            options,
            // A test that shares no dialer waits out real budgets; one that does keeps the dialer's still clock.
            settings =>
                clock is null && dialer is not null
                    ? dialer.Engine(settings)
                    : (dialer ?? new Dialer()).Engine(settings, clock ?? TimeProvider.System)
        );

    public static Engine<WebResource> EngineOf(
        IBrowserProvider cloud,
        Dialer? dialer = null,
        TimeProvider? clock = null
    ) => EngineOf(new WebEngineOptions { Browser = cloud, Viewport = new WebViewport(320, 200) }, dialer, clock);

    public static async Task<Prepared> PreparedAsync(IBrowserProvider cloud, int demand, Dialer? dialer = null)
    {
        var engine = EngineOf(cloud, dialer);
        var lines = new List<string>();
        var result = await engine.Prepare!(PrepareOptions(demand, lines.Add));
        return new Prepared(engine, result, lines);
    }

    /// <summary>The worker of one slot, handed what prepare made for it.</summary>
    public static Task<EngineWorker> StartedAsync(
        Prepared preparation,
        int slot = 0,
        Action<string>? onNotice = null,
        string? projectRoot = null,
        IReadOnlyDictionary<string, string?>? env = null
    ) =>
        StartAsync(
            preparation.Engine,
            preparation.Result.Workers is { } workers && slot < workers.Count ? workers[slot] : null,
            onNotice,
            projectRoot,
            env
        );

    public static Task<EngineWorker> StartAsync(
        Engine<WebResource> engine,
        WebResource? resource,
        Action<string>? onNotice = null,
        string? projectRoot = null,
        IReadOnlyDictionary<string, string?>? env = null
    ) =>
        engine.Start!(
            new EngineStartOptions<WebResource>
            {
                App = new EngineAppInfo { Base = E2E.Internal.Urls.NormalizeBaseUrl("https://app.test/") },
                Env = env,
                ProjectRoot = projectRoot,
                Worker = resource,
                OnEvent = line => onNotice?.Invoke(line.Message),
            }
        );

    public static Task<EngineSessionHandle> OpenedAsync(
        EngineWorker worker,
        string? attemptId = null,
        CancellationToken signal = default,
        Action<string>? onNotice = null
    ) =>
        worker.Open(
            new EngineOpenOptions
            {
                AttemptId = attemptId,
                ActionTimeout = TimeSpan.FromSeconds(1),
                Signal = signal,
                OnEvent = onNotice is null
                    ? null
                    : engineEvent =>
                    {
                        if (engineEvent is EngineEvent.Notice notice)
                        {
                            onNotice(notice.Message);
                        }
                    },
            }
        );

    /// <summary>Opens a handle and closes it at once: a connection that was made and closed.</summary>
    public static async Task RunAttemptAsync(EngineWorker worker, string attemptId) =>
        await CloseAsync(await OpenedAsync(worker, attemptId));

    /// <summary>The browser session behind <paramref name="handle"/>, for tests that read or drive the live page.</summary>
    public static IEngineSession SessionOf(EngineSessionHandle handle) => handle.WebSurface!.Session;

    public static Task CloseAsync(EngineSessionHandle handle) => handle.Dispose!(new EngineDisposeOptions());

    public static Task DisposeAsync(EngineWorker worker) => worker.Dispose(new EngineDisposeOptions());

    /// <summary>Disposes the worker, then releases what prepare leased, whether or not the worker's dispose failed.</summary>
    public static async Task DisposeAsync(EngineWorker worker, Prepared preparation)
    {
        try
        {
            await DisposeAsync(worker);
        }
        finally
        {
            await preparation.DisposeAsync();
        }
    }
}
