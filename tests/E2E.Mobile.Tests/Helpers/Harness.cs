// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace E2E.Mobile.Tests;

/// <summary>
/// The device engine over a scripted client, for unit tests: a harness records the sessions and connections each
/// client was minted for, carries the target app the runner would hand prepare, and <see cref="Boot"/> starts the
/// worker of one slot.
/// </summary>
internal sealed class Harness
{
    /// <summary>Deliberately not the working directory: relative build paths must resolve here, not there.</summary>
    public static readonly string ProjectRoot = Path.GetFullPath("/project");

    private Harness(
        TestEngine engine,
        FakeDeviceClient fake,
        List<string> sessions,
        List<string> clientSessions,
        List<DeviceConnection?> connections,
        List<TimeSpan> delays,
        MobileAppDeclaration app,
        FakeClock clock,
        DelayHook hook,
        string root,
        Dictionary<string, string?> environment
    )
    {
        Environment = environment;
        Root = root;
        Clock = clock;
        Waits = hook;
        Engine = engine;
        Fake = fake;
        Sessions = sessions;
        ClientSessions = clientSessions;
        Connections = connections;
        Delays = delays;
        App = app;
    }

    /// <summary>The session <see cref="DevicePool.SessionFor"/> names for worker slot <paramref name="slot"/> of the harness's run on a target. Upstream's <c>IOS_TARGET</c> and <c>OWNER</c>.</summary>
    public static string SessionFor(string target, int slot, string runId = "run-1", string prefix = "e2e") =>
        $"{prefix}-{SessionNames.Owner}{SessionNames.OwnedTail(runId, slot, target)}";

    /// <summary>
    /// The environment variables the engine reads (<c>AGENT_DEVICE_SESSION</c>, <c>E2E_DEVICE</c>, the daemon's own), scripted per harness: upstream's
    /// <c>vi.stubEnv</c> changes the process, which test classes running in parallel here must not share. Each harness gets a state directory of
    /// its own, so the claims on attached sessions of two harnesses never meet.
    /// </summary>
    public Dictionary<string, string?> Environment { get; }

    /// <summary>The project root this harness boots with: <see cref="ProjectRoot"/>, unless a test passed a real directory.</summary>
    public string Root { get; }

    public TestEngine Engine { get; }

    public FakeDeviceClient Fake { get; }

    public List<string> Sessions { get; }

    /// <summary>The session of every client the engine made, the inventory's <c>e2e-inventory</c> included, which <see cref="Sessions"/> leaves out. Upstream's <c>h.sessions</c>.</summary>
    public List<string> ClientSessions { get; }

    /// <summary>The connection each client was minted with. Null is the local daemon with defaults.</summary>
    public List<DeviceConnection?> Connections { get; }

    /// <summary>The delays the engine asked for: the waits between snapshot retries and the transition waits. Each one moves <see cref="Clock"/> and costs no time.</summary>
    public List<TimeSpan> Delays { get; }

    /// <summary>Where a test makes the next delays take as long as the caller lets them: until their token is cancelled.</summary>
    public DelayHook Waits { get; }

    /// <summary>The clock the transition budget counts on. A delay advances it, as the wait it stands for would.</summary>
    public FakeClock Clock { get; }

    /// <summary>The target's app, as the runner hands it to prepare.</summary>
    public MobileAppDeclaration App { get; }

    /// <summary>An engine over the scripted client. Unpinned leaves the target's bundle id out.</summary>
    public static Harness Create(
        Func<MobileOptions, MobileOptions>? configure = null,
        bool pinned = true,
        Func<MobileAppDeclaration, MobileAppDeclaration>? app = null,
        string? projectRoot = null,
        Func<string, FakeDeviceClient?>? clientFor = null,
        Func<CancellationToken, Task>? startDaemon = null
    )
    {
        var fake = new FakeDeviceClient();
        fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "Settings",
            ["appBundleId"] = "com.apple.Preferences",
        });

        // The viewport probe's answer for a tree without geometry. Tests that need more script it.
        fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject
        {
            ["logicalWidth"] = 390,
            ["logicalHeight"] = 844,
        });
        var sessions = new List<string>();
        var clientSessions = new List<string>();
        var connections = new List<DeviceConnection?>();
        var delays = new List<TimeSpan>();
        var clock = new FakeClock();
        var hook = new DelayHook();
        var appInfo = (app ?? (current => current))(new MobileAppDeclaration { BundleId = pinned ? "Settings" : null });
        var options = new MobileOptions
        {
            Platform = MobilePlatform.Ios,
            TargetName = "ios-simulator",
            App = appInfo,
        };
        options = configure?.Invoke(options) ?? options;
        var engine = new TestEngine(
            options,
            (session, connection) =>
            {
                clientSessions.Add(session);
                if (session != "e2e-inventory")
                {
                    sessions.Add(session);
                }

                connections.Add(connection);

                // A session a test scripts apart from the rest, as agent-device gives each session its own client.
                return clientFor?.Invoke(session) ?? fake;
            },
            startDaemon
        )
        {
            Delay = (span, token) =>
            {
                delays.Add(span);
                clock.Advance(span);
                if (hook.Wait is { } wait)
                {
                    return wait(span, token);
                }

                return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
            },
            Clock = clock,
        };
        var environment = new Dictionary<string, string?>
        {
            ["AGENT_DEVICE_STATE_DIR"] = Path.Combine(Path.GetTempPath(), $"e2e-state-{Guid.NewGuid():n}"),
        };
        engine.Runtime.ReadEnvironment = name => environment.GetValueOrDefault(name);
        return new Harness(
            engine,
            fake,
            sessions,
            clientSessions,
            connections,
            delays,
            options.App,
            clock,
            hook,
            projectRoot ?? ProjectRoot,
            environment
        );
    }

    /// <summary>Starts the worker of one slot, as its init does, with the environment the runner left.</summary>
    public Task<MobileSurface> Boot(
        string targetName = "ios-simulator",
        int workerSlot = 0,
        IReadOnlyDictionary<string, string?>? env = null,
        string? artifactsDir = null,
        TimeSpan? actionTimeout = null,
        CancellationToken cancellationToken = default,
        string? attemptId = null,
        string? hostId = null,
        Action<string, double>? onTiming = null,
        object? overrides = null
    ) =>
        Engine.StartAsync(
            new MobileStartInfo
            {
                RunId = "run-1",
                AttemptId = attemptId ?? Guid.NewGuid().ToString("n"),
                TargetName = targetName,
                HostId = hostId,
                WorkerSlot = workerSlot,
                ProjectRoot = Root,
                Env = env ?? new Dictionary<string, string?>(),
                ArtifactsDir = artifactsDir,
                OnTiming = onTiming,
                Overrides = overrides,
                ActionTimeout = actionTimeout ?? E2EDefaults.ActionTimeout,
            },
            cancellationToken
        );

    /// <summary>The info the runner hands prepare.</summary>
    public MobilePrepareInfo PrepareInfo(
        int slots = 1,
        string targetName = "ios",
        Action<string>? log = null,
        IReadOnlyDictionary<string, string?>? env = null,
        string? hostId = null,
        IEnumerable<string>? reservedResources = null,
        object? overrides = null
    ) =>
        new()
        {
            RunId = "run-1",
            TargetName = targetName,
            HostId = hostId,
            ProjectRoot = Root,
            Slots = slots,
            ReservedDevices = reservedResources is null ? null : Engine.Pool.Reservations(reservedResources),
            Env = env ?? new Dictionary<string, string?>(),
            App = App,
            Log = log ?? (_ => { }),
            Overrides = overrides,
        };

    public static MobileFinishInfo FinishInfo(
        Action<string>? log = null,
        string targetName = "ios",
        string? hostId = null
    ) =>
        new()
        {
            RunId = "run-1",
            TargetName = targetName,
            HostId = hostId,
            Env = new Dictionary<string, string?>(),
            Log = log ?? (_ => { }),
            CleanupTimeout = TimeSpan.FromSeconds(5),
        };

    /// <summary>The environment a worker is started with from what <c>prepare</c> returned.</summary>
    public static IReadOnlyDictionary<string, string?> WorkerEnv(MobilePrepareResult result) =>
        result.Env.ToDictionary(pair => pair.Key, pair => (string?)pair.Value);

    /// <summary>The pool variable <c>prepare</c> wrote for a target, found by its readable prefix (the suffix is a digest of the name).</summary>
    public static string PoolVariableIn(IReadOnlyDictionary<string, string> env, string readable)
    {
        var pattern = new Regex($"^E2E_AGENT_DEVICE_POOL_{readable}_[0-9A-F]{{8}}$");
        return env.Keys.FirstOrDefault(key => pattern.IsMatch(key))
            ?? throw new InvalidOperationException($"no pool variable for {readable} in {string.Join(", ", env.Keys)}");
    }
}

/// <summary>A clock only a test moves. Its timestamps, which an input budget measures, move only when a test spends time on a device command, not with the engine's waits.</summary>
internal sealed class FakeClock : TimeProvider
{
    private long _spent;
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref _spent);

    /// <summary>Time a device command takes: it moves the clock and the budget of every input under way.</summary>
    public void Spend(TimeSpan span)
    {
        Interlocked.Add(ref _spent, span.Ticks);
        Advance(span);
        Fire();
    }

    public void Advance(TimeSpan span) => _now += span;

    /// <summary>
    /// When set, a timer made from now on fires only when <see cref="Spend"/> moves the clock to its due time, as the fake timers of
    /// upstream's tests do. Unset, a timer is a real one, and a wait that no device command answers ends in real time.
    /// </summary>
    public bool ManualTimers { get; set; }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (!ManualTimers || dueTime == Timeout.InfiniteTimeSpan)
        {
            return base.CreateTimer(callback, state, dueTime, period);
        }

        var timer = new ManualTimer(this, callback, state, Interlocked.Read(ref _spent) + dueTime.Ticks);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        return timer;
    }

    /// <summary>
    /// Spends <paramref name="step"/> again and again until <paramref name="pending"/> ends: the wait on a command that has been sent
    /// and not answered makes its manual timer when the code under test gets to it, which the test cannot tell, and a step spent before
    /// that does no harm.
    /// </summary>
    public async Task SpendUntil(Task pending, TimeSpan step, CancellationToken cancellationToken = default)
    {
        using var give = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        give.CancelAfter(TimeSpan.FromSeconds(30));
        while (!pending.IsCompleted)
        {
            Spend(step);
            await Task.Delay(1, give.Token);
        }
    }

    /// <summary>
    /// Once <paramref name="stalled"/> says the device has the command it never answers, fires the code's wait on it, so that
    /// <paramref name="pending"/> ends with that wait and not with the call's budget, a manual timer made before the call started and
    /// the only other one pending. Time does not move before, so a loaded runner cannot spend the budget before the code waits.
    /// Upstream's fake timers fire in that order.
    /// </summary>
    public async Task FireWaitOn(Task stalled, Task pending, CancellationToken cancellationToken = default)
    {
        using var give = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        give.CancelAfter(TimeSpan.FromSeconds(30));
        await Task.WhenAny(stalled, pending).WaitAsync(give.Token);
        while (!pending.IsCompleted)
        {
            long? next = null;
            lock (_timers)
            {
                if (_timers.Count > 1)
                {
                    next = _timers.Min(timer => timer.DueAt) - Interlocked.Read(ref _spent);
                }
            }

            if (next is { } ticks)
            {
                Spend(TimeSpan.FromTicks(ticks));
            }

            await Task.Delay(1, give.Token);
        }
    }

    private readonly List<ManualTimer> _timers = [];

    private void Fire()
    {
        List<ManualTimer> due;
        lock (_timers)
        {
            var now = Interlocked.Read(ref _spent);
            due = [.. _timers.Where(timer => timer.DueAt <= now)];
            _timers.RemoveAll(due.Contains);
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    private sealed class ManualTimer(FakeClock clock, TimerCallback callback, object? state, long dueAt) : ITimer
    {
        public long DueAt { get; } = dueAt;

        private volatile bool _disposed;

        public void Fire()
        {
            if (!_disposed)
            {
                callback(state);
            }
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) =>
            throw new NotSupportedException("A manual timer is not retimed.");

        public void Dispose()
        {
            _disposed = true;
            lock (clock._timers)
            {
                clock._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>What a delay does besides moving the clock. Unset, it ends at once.</summary>
internal sealed class DelayHook
{
    public Func<TimeSpan, CancellationToken, Task>? Wait { get; set; }
}
