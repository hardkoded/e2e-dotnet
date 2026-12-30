// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;

namespace E2E.MobileExperimental.Tests.Helpers;

/// <summary>Upstream's <c>HarnessOptions</c>: the mobile options and the app declaration together.</summary>
public sealed record HarnessOptions
{
    public Platform Platform { get; init; } = Platform.Ios;

    public IReadOnlyList<string>? Device { get; init; }

    public string? Session { get; init; }

    public SnapshotMode Snapshot { get; init; } = SnapshotMode.Full;

    public AndroidCoordinates? Coordinates { get; init; }

    public int? Settle { get; init; }

    public bool SkipSettle { get; init; }

    public int? Transition { get; init; }

    public bool VideoTouches { get; init; }

    public string? BundleId { get; init; }

    public string? AppPath { get; init; }

    public IReadOnlyList<string>? LaunchArguments { get; init; }

    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    public LaunchPermissions? Permissions { get; init; }

    public string? LinkBase { get; init; }

    /// <summary>.NET-only: the clock the surface's waits and cleanup budgets read.</summary>
    public TimeProvider? Time { get; init; }
}

/// <summary>What <see cref="Harness.PrepareAsync"/> returned, with upstream's <c>provision</c> field names.</summary>
public sealed class Prepared(
    IReadOnlyList<MobileResource>? resources,
    IReadOnlyList<string>? reservedResources,
    Func<EngineDisposeOptions, Task>? dispose
)
{
    public IReadOnlyList<MobileResource>? Resources { get; } = resources;

    public IReadOnlyList<string>? ReservedResources { get; } = reservedResources;

    public Func<EngineDisposeOptions, Task>? Dispose { get; } = dispose;
}

/// <summary>Upstream's <c>helpers/harness.ts</c>. .NET-only holder name: C# has no free functions.</summary>
public sealed class Harness
{
    public const string ProjectRoot = "/project";

    private const string IosTargetText = "ios";

    /// <summary>Upstream's <c>IOS_TARGET</c>: the target hash <c>sessionFor</c> names.</summary>
    public static readonly string IosTarget =
        "t"
        + Convert
            .ToHexString(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(IosTargetText))
            )
            .ToLowerInvariant()[..8];

    private readonly List<EngineWorker> _workers = [];
    private readonly List<EngineSessionHandle> _handles = [];
    private readonly List<Prepared> _prepared = [];
    private readonly List<MobileResource> _resources = [];
    private EngineWorker? _worker;

    private Harness(
        HarnessOptions options,
        bool pinned,
        IStateCommandRunner? stateRunner,
        Func<IStorageBackend>? createLocalStorageBackend
    )
    {
        Options = options;
        Fake = new FakeDriver(options.Platform, options.Coordinates ?? AndroidCoordinates.Dp);
        Events = [];
        var app = BuildApp(options, pinned);
        Runtime = MobileEngine.MobileRuntime(BuildOptions(options, app), Fake.Driver, app) with
        {
            StateRunner = stateRunner,
            CreateLocalStorageBackend = createLocalStorageBackend,
        };
        if (options.Time is not null)
        {
            Runtime = Runtime with { Time = options.Time };
        }

        if (stateRunner is not null)
        {
            Runtime = Runtime with { StateRunner = stateRunner };
        }

        Engine = MobileEngine.BuildEngine(Runtime);
    }

    public HarnessOptions Options { get; }

    public Engine<MobileResource> Engine { get; }

    internal MobileRuntime Runtime { get; }

    internal FakeDriver Fake { get; }

    public List<EngineEvent> Events { get; }

    public EngineWorker Worker => _worker ?? throw new InvalidOperationException("no worker: call start() first");

    public EngineSessionHandle Handle =>
        _handles.LastOrDefault() ?? throw new InvalidOperationException("no handle: call open() first");

    internal TimeProvider Clock => Options.Time ?? TimeProvider.System;

    public Task SleepAsync(int ms, CancellationToken signal = default) =>
        Task.Delay(TimeSpan.FromMilliseconds(ms), Clock, signal);

    internal NativeMobileSurface Surface
    {
        get
        {
            if (
                _handles.LastOrDefault() is { } handle
                && E2E.MobileExperimental.Handle.SurfaceOf(handle) is { } open
                && Runtime.Open.Contains(open)
            )
            {
                return open;
            }

            if (_worker is not null && E2E.MobileExperimental.Worker.ScopeOf(_worker)?.Primary is { } primary)
            {
                return primary;
            }

            throw new InvalidOperationException("no surface: call start() first");
        }
    }

    public static Harness Create(HarnessOptions? options = null, bool pinned = true) =>
        new(options ?? new HarnessOptions(), pinned, null, null);

    internal static Harness Create(
        HarnessOptions? options,
        bool pinned,
        IStateCommandRunner? stateRunner,
        Func<IStorageBackend>? createLocalStorageBackend = null
    ) => new(options ?? new HarnessOptions(), pinned, stateRunner, createLocalStorageBackend);

    private static NamedMobileApp BuildApp(HarnessOptions options, bool pinned)
    {
        var launchArguments = E2E.MobileExperimental.LaunchArguments.CheckLaunchArguments(
            "app.launchArguments",
            options.LaunchArguments,
            options.LaunchArgumentValues,
            "INVALID_ARGUMENT"
        );
        return new NamedMobileApp
        {
            BundleId = options.BundleId ?? (pinned ? ScreenHelpers.SettingsId : null),
            AppPath = options.AppPath,
            LaunchArguments = launchArguments,
            Permissions = options.Permissions,
            LinkBase = options.LinkBase,
        };
    }

    private static MobileOptions BuildOptions(HarnessOptions options, NamedMobileApp app) =>
        new()
        {
            Platform = options.Platform,
            Device = options.Device,
            Session = options.Session,
            Snapshot = options.Snapshot,
            Coordinates = options.Coordinates,
            Settle = options.Settle,
            SkipSettle = options.SkipSettle,
            Transition = options.Transition,
            VideoTouches = options.VideoTouches,
            App = new MobileAppOptions
            {
                BundleId = app.BundleId,
                AppPath = app.AppPath,
                LaunchArguments = options.LaunchArguments,
                LaunchArgumentValues = options.LaunchArgumentValues,
                Permissions = options.Permissions,
                LinkBase = options.LinkBase,
            },
        };

    public async Task<Prepared> PrepareAsync(
        int demand = 1,
        string runId = "run-1",
        string targetName = "ios",
        string projectRoot = ProjectRoot,
        object? overrides = null,
        IReadOnlyList<string>? reservedResources = null,
        CancellationToken signal = default,
        Action<EngineEvent.Notice>? onEvent = null
    )
    {
        var events = onEvent ?? (_ => { });
        var prepared = await Engine
            .Prepare!(
                new EnginePrepareOptions
                {
                    RunId = runId,
                    TargetName = targetName,
                    ProjectRoot = projectRoot,
                    MaxWorkers = demand,
                    Overrides = overrides,
                    ReservedResources = reservedResources ?? [],
                    Signal = signal,
                    OnEvent = events,
                }
            )
            .ConfigureAwait(false);
        var result = new Prepared(prepared.Workers, prepared.ReservedResources, prepared.Dispose);
        _prepared.Add(result);
        return result;
    }

    public async Task<EngineWorker> StartAsync(
        MobileResource? resource = null,
        Func<CancellationToken, Task<IReadOnlyList<string>>>? getReservedResources = null,
        CancellationToken signal = default,
        Action<EngineEvent.Notice>? onEvent = null
    )
    {
        var worker = await Engine
            .Start!(
                new EngineStartOptions<MobileResource>
                {
                    ProjectRoot = ProjectRoot,
                    Worker = resource ?? DefaultResource(),
                    GetReservedResources = getReservedResources,
                    Signal = signal,
                    OnEvent = onEvent ?? (_ => { }),
                }
            )
            .ConfigureAwait(false);
        _worker = worker;
        _workers.Add(worker);
        return worker;
    }

    public async Task<EngineWorker> StartUnpreparedAsync(
        Func<CancellationToken, Task<IReadOnlyList<string>>>? getReservedResources = null,
        CancellationToken signal = default,
        Action<EngineEvent.Notice>? onEvent = null
    )
    {
        var worker = await Engine
            .Start!(
                new EngineStartOptions<MobileResource>
                {
                    ProjectRoot = ProjectRoot,
                    Worker = null,
                    GetReservedResources = getReservedResources,
                    Signal = signal,
                    OnEvent = onEvent ?? (_ => { }),
                }
            )
            .ConfigureAwait(false);
        _worker = worker;
        _workers.Add(worker);
        return worker;
    }

    private MobileResource DefaultResource()
    {
        var first = Options.Device?.FirstOrDefault();
        var info = FakeDriver.DeviceInfoOf(Options.Platform);
        var binding = new SlotBinding(first ?? info.Name, info.Id);
        return new MobileResource(binding, Runtime.Pool.SessionFor("run-1", 0, IosTargetText));
    }

    public async Task<EngineSessionHandle> OpenAsync(
        object? overrides = null,
        bool traced = false,
        Action<string, double>? onTiming = null,
        CancellationToken signal = default,
        Action<EngineEvent>? onEvent = null
    )
    {
        var handle = await Worker
            .Open(
                new EngineOpenOptions
                {
                    AttemptId = Guid.NewGuid().ToString("N"),
                    Overrides = overrides,
                    Traced = traced,
                    OnTiming = onTiming,
                    OnEvent = e =>
                    {
                        Events.Add(e);
                        onEvent?.Invoke(e);
                    },
                    Signal = signal,
                }
            )
            .ConfigureAwait(false);
        _handles.Add(handle);
        return handle;
    }

    public async Task<EngineSessionHandle> OpenHandleAsync(
        object? overrides = null,
        bool traced = false,
        Action<string, double>? onTiming = null,
        CancellationToken signal = default,
        Action<EngineEvent>? onEvent = null
    )
    {
        await StartAsync(signal: signal).ConfigureAwait(false);
        var handle = await OpenAsync(overrides, traced, onTiming, signal, onEvent).ConfigureAwait(false);
        if (Runtime.App.BundleId is not null || Runtime.App.AppPath is not null)
        {
            await handle.OpenApp!(null, TestCall(signal)).ConfigureAwait(false);
        }

        return handle;
    }

    [SlopwatchSuppress("SW003", "As upstream: a failed cleanup leaves the test assertion to report it")]
    public async Task DisposeAsync()
    {
        foreach (var handle in _handles)
        {
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await handle.Dispose!(Cleanup() with { Signal = budget.Token }).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // As upstream's `.catch(() => undefined)`: the test's assertion is the failure to report.
            catch (Exception) { }
#pragma warning restore CA1031
        }

        _handles.Clear();
        foreach (var worker in _workers)
        {
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await worker.Dispose(Cleanup() with { Signal = budget.Token }).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // As upstream's `.catch(() => undefined)`.
            catch (Exception) { }
#pragma warning restore CA1031
        }

        _workers.Clear();
        _worker = null;
        await DisposePreparedAsync().ConfigureAwait(false);
    }

    [SlopwatchSuppress("SW003", "As upstream: a failed cleanup leaves the test assertion to report it")]
    public async Task DisposePreparedAsync()
    {
        foreach (var prepared in _prepared)
        {
            if (prepared.Dispose is null)
            {
                continue;
            }

            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await prepared.Dispose(Cleanup() with { Signal = budget.Token }).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // As upstream's `.catch(() => undefined)`.
            catch (Exception) { }
#pragma warning restore CA1031
        }

        _prepared.Clear();
    }

    public static async Task DisposeAllAsync(IEnumerable<Harness> harnesses)
    {
        foreach (var harness in harnesses)
        {
            await harness.DisposeAsync().ConfigureAwait(false);
        }
    }

    public static EngineCall Operation(CancellationToken signal = default, int timeoutMs = 30_000) =>
        new(signal, TimeSpan.FromMilliseconds(timeoutMs), OperationOrigin.Agent);

    public static EngineCall TestCall(CancellationToken signal = default, int timeoutMs = 30_000) =>
        new(signal, TimeSpan.FromMilliseconds(timeoutMs), OperationOrigin.Test);

    /// <summary>Upstream's <c>cleanup</c>.</summary>
    public static EngineDisposeOptions Cleanup(bool? reuse = null)
    {
        if (reuse is null)
        {
            return new EngineDisposeOptions();
        }

        return new EngineDisposeOptions
        {
            ReuseSignal = reuse == true ? CancellationToken.None : new CancellationToken(canceled: true),
        };
    }

    public EngineCall OperationCall(CancellationToken signal = default, int timeoutMs = 30_000) =>
        Operation(signal, timeoutMs);

    public EngineCall TestCallFor(CancellationToken signal = default, int timeoutMs = 30_000) =>
        TestCall(signal, timeoutMs);

    public static Task<EngineSessionHandle> OpenHandle(Harness harness, CancellationToken signal = default) =>
        harness.OpenHandleAsync(signal: signal);
}

/// <summary>Base class for a test class that creates harnesses: disposes every harness after each test. Upstream's <c>afterEach(disposeHarnesses)</c>.</summary>
public abstract class HarnessTestBase : IAsyncLifetime
{
    private readonly List<Harness> _harnesses = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await Harness.DisposeAllAsync(_harnesses).ConfigureAwait(false);

    protected Harness NewHarness(HarnessOptions? options = null, bool pinned = true)
    {
        var harness = Harness.Create(options, pinned);
        _harnesses.Add(harness);
        return harness;
    }

    internal Harness NewHarness(HarnessOptions? options, bool pinned, IStateCommandRunner? stateRunner)
    {
        var harness = Harness.Create(options, pinned, stateRunner);
        _harnesses.Add(harness);
        return harness;
    }

    protected void Track(Harness harness) => _harnesses.Add(harness);
}
