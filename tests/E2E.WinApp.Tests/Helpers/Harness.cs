// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.WinApp;
using Microsoft.Extensions.Time.Testing;

namespace E2E.WinApp.Tests.Helpers;

/// <summary>An engine over a <see cref="FakeWindowDriver"/>, with the settle wait counted instead of waited.</summary>
public sealed class Harness : IAsyncDisposable
{
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-winapp-tests-root");

    public Harness(WinAppOptions? options = null, FakeWindowDriver? driver = null)
    {
        Driver = driver ?? new FakeWindowDriver();
        Engine = new WinAppEngineAdapter(options ?? Options(), () => Driver)
        {
            Clock = Clock,
            Delay = (span, token) =>
            {
                token.ThrowIfCancellationRequested();
                Settles.Add(span);
                return Task.CompletedTask;
            },
        };
    }

    public FakeWindowDriver Driver { get; }

    public WinAppEngineAdapter Engine { get; }

    public FakeTimeProvider Clock { get; } = new();

    /// <summary>Every settle wait the engine asked for.</summary>
    public List<TimeSpan> Settles { get; } = [];

    public List<AppLogEntry> AppLog { get; } = [];

    public List<IReadOnlyDictionary<string, string>> Environment { get; } = [];

    public WindowSession? Session { get; private set; }

    public static WinAppOptions Options(
        string? appPath = "bin/Desk.exe",
        string? bundleId = "Desk",
        IReadOnlyList<string>? launchArguments = null,
        bool settle = true
    ) =>
        new()
        {
            TargetName = "desk",
            App = new WinAppApp
            {
                AppPath = appPath,
                BundleId = bundleId,
                LaunchArguments = launchArguments,
            },
            Settle = settle,
        };

    public async Task<WindowSession> StartAsync(CancellationToken cancellationToken = default)
    {
        var session = await Engine.StartAsync(
            Root,
            @event =>
            {
                if (@event is EngineEvent.Console console)
                {
                    AppLog.Add(new AppLogEntry(AppLogSource.Console, console.Level, console.Text));
                }
            },
            cancellationToken
        );
        Session = session;
        return session;
    }

    /// <summary>The worker and the handle the v2 engine opens over this harness's engine; the handle's dispose closes the session.</summary>
    public async Task<EngineSessionHandle> OpenHandleAsync()
    {
        var worker = Track(
            await WinAppEngine
                .Create(Engine)
                .Start!(new EngineStartOptions<WinAppWorkerData> { ProjectRoot = Root, OnNotice = _ => { } })
        );
        return Track(await worker.Open(new EngineOpenOptions { AttemptId = "a1" }));
    }

    private readonly List<EngineWorker> _workers = [];
    private readonly List<EngineSessionHandle> _handles = [];

    /// <summary>Has <see cref="DisposeAsync"/> dispose <paramref name="worker"/>, so a failed assertion leaves none open.</summary>
    public EngineWorker Track(EngineWorker worker)
    {
        _workers.Add(worker);
        return worker;
    }

    /// <summary>Has <see cref="DisposeAsync"/> dispose <paramref name="handle"/>, so a failed assertion leaves none open.</summary>
    public EngineSessionHandle Track(EngineSessionHandle handle)
    {
        _handles.Add(handle);
        return handle;
    }

    /// <summary>Starts a session and opens the app on the scripted settings window.</summary>
    public async Task<WindowSession> OpenAsync(RawElement? tree = null)
    {
        Driver.Trees[FakeWindowDriver.MainHandle] = tree ?? RawElements.Settings();
        var session = await StartAsync();
        await session.OpenAsync("", CancellationToken.None);
        return session;
    }

    /// <summary>The node of the latest observation with <paramref name="testId"/>, as the harness would hand it to the engine.</summary>
    public static SemanticNode ByTestId(Observation observation, string testId) =>
        Walk(observation.Roots).First(node => node.TestId == testId);

    public static SemanticNode ByName(Observation observation, string name) =>
        Walk(observation.Roots).First(node => node.Name == name);

    public static IEnumerable<SemanticNode> Walk(IEnumerable<SemanticNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Walk(node.Children ?? []))
            {
                yield return child;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        var options = new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) };
        // Every disposal runs, handles before the workers that opened them, whichever one throws.
        var failures = new List<Exception>();
        foreach (var handle in _handles)
        {
            try
            {
                await handle.Dispose!(options);
            }
            catch (Exception cause)
            {
                failures.Add(cause);
            }
        }

        foreach (var worker in _workers)
        {
            try
            {
                await worker.Dispose(options);
            }
            catch (Exception cause)
            {
                failures.Add(cause);
            }
        }

        try
        {
            if (Session is { } session)
            {
                await session.DisposeAsync();
            }
        }
        catch (Exception cause)
        {
            failures.Add(cause);
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(failures);
        }
    }
}
