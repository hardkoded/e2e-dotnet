// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Text.Json.Nodes;
using E2E.Mobile.Lease;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Mobile.Tests.Lease;

/// <summary>
/// Ports <c>describe('agentDeviceLeases()')</c> of <c>packages/mobile/tests/unit/lease.test.ts</c>: the lease it allocates and hands the
/// worker, the environment and home each daemon gets, and the release on every exit path, against a stubbed daemon.
/// <c>LeaseDaemon/</c> covers the stop report.
/// </summary>
public sealed class AgentDeviceLeasesTests : IDisposable
{
    private static readonly AgentDeviceLeaseOptions Options = new() { Provider = "cloud", Label = "Cloud" };

    private static readonly Dictionary<string, string?> RunEnvironment = new() { ["PATH"] = "/bin" };

    private static readonly DeviceReleaseContext ReleaseContext = new()
    {
        RunId = "run-1",
        TargetName = "ios",
        Env = RunEnvironment,
        Timeout = TimeSpan.FromSeconds(30),
        Log = _ => { },
    };

    private readonly FakeLeaseHost _host = new();
    private readonly FakeTimeProvider _time = new();

    public void Dispose() => _host.Dispose();

    private AgentDeviceLeases Leases() => new(Options, _host, _time);

    private static JsonObject Scope(string leaseId = "lease-1") =>
        new()
        {
            ["tenant"] = "cloud",
            ["runId"] = "run-1",
            ["leaseId"] = leaseId,
            ["leaseBackend"] = "android-instance",
            ["leaseProvider"] = "cloud",
        };

    /// <summary>Upstream's <c>hangUntilAborted</c>: a lease release that never answers until its token is cancelled.</summary>
    private static Func<CancellationToken, Task<bool>> HangUntilAborted(Action onCalled) =>
        token =>
        {
            var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            onCalled();
            token.Register(() => source.TrySetException(new OperationCanceledException(token)));
            return source.Task;
        };

    /// <summary>Moves the fake clock in steps, letting what each step woke run before the next, as upstream's <c>advanceTimersByTimeAsync</c> does.</summary>
    private async Task AdvanceAsync(TimeSpan by)
    {
        var step = TimeSpan.FromMilliseconds(500);
        while (by > TimeSpan.Zero)
        {
            var next = by < step ? by : step;
            _time.Advance(next);
            by -= next;
            // Real time for what the step woke to run; 2 ms was not enough on a loaded runner.
            await Task.Delay(25);
        }
    }

    private static AgentDeviceLeaseRequest Allocation(
        Func<string, CancellationToken, Task>? prepareHome = null,
        IReadOnlyDictionary<string, string>? env = null
    ) =>
        new()
        {
            Env = env
                ?? new Dictionary<string, string> { ["CLOUD_USERNAME"] = "ada", ["CLOUD_ACCESS_KEY"] = "cloud-key" },
            Selectors = new LeaseSelectors
            {
                Device = "Google Pixel 9",
                ProviderOsVersion = "16.0",
                ProviderApp = "cloud://APP0",
            },
            Summary = "Google Pixel 9, android 16.0",
            PrepareHome = prepareHome,
        };

    private static DeviceRequest Request(
        MobilePlatform platform = MobilePlatform.Android,
        int slot = 0,
        IReadOnlyDictionary<string, string?>? env = null,
        Action<string>? log = null
    ) =>
        new()
        {
            Platform = platform,
            RunId = "run-1",
            TargetName = "android",
            Slot = slot,
            Slots = 2,
            AgentDeviceVersion = AgentDeviceVersion.Pinned,
            ProjectRoot = "/project",
            Env = env ?? RunEnvironment,
            Log = log ?? (_ => { }),
        };

    [Fact]
    public async Task Allocates_a_retained_lease_from_its_own_daemon_with_the_selectors_and_the_platform_backend()
    {
        var lease = await Leases().AcquireAsync(Request(), Allocation(), CancellationToken.None);

        JsonAssert.Args(
            """{"tenant":"cloud","runId":"run-1","leaseBackend":"android-instance","leaseProvider":"cloud","platform":"android","target":"mobile","device":"Google Pixel 9","providerOsVersion":"16.0","providerApp":"cloud://APP0","retainOnClose":true}""",
            _host.Starts[0].Request.Allocate
        );
        Assert.Equal("Cloud", _host.Starts[0].Label);
        Assert.True(Directory.Exists(_host.DirectoryOf()));
        await Leases().AcquireAsync(Request(MobilePlatform.Ios), Allocation(), CancellationToken.None);
        Assert.Equal("ios-instance", _host.Starts[1].Request.Allocate["leaseBackend"]!.GetValue<string>());
        Assert.Equal("ios", _host.Starts[1].Request.Allocate["platform"]!.GetValue<string>());
        Assert.Equal("lease-1", lease.Id);
    }

    [Fact]
    public async Task Hands_the_worker_the_lease_scope_and_the_selectors_as_JSON_client_configuration_without_credentials()
    {
        var request = Request();
        var lease = await Leases().AcquireAsync(request, Allocation(), CancellationToken.None);

        var stateDirectory = _host.Starts[0].Request.StateDirectory;
        Assert.Equal("lease-1", lease.Id);
        JsonAssert.Args(
            $$"""{"stateDir":{{JsonValue.Create(stateDirectory)!.ToJsonString()}},"tenant":"cloud","runId":"run-1","leaseId":"lease-1","leaseBackend":"android-instance","leaseProvider":"cloud","platform":"android","target":"mobile","providerOsVersion":"16.0","providerApp":"cloud://APP0"}""",
            lease.Client
        );
        Assert.DoesNotContain("cloud-key", lease.Client!.ToJsonString(), StringComparison.Ordinal);
        var (scope, log) = Assert.Single(_host.Heartbeats);
        JsonAssert.Args(
            $$"""{"stateDir":{{JsonValue.Create(stateDirectory)!.ToJsonString()}},"tenant":"cloud","runId":"run-1","leaseId":"lease-1","leaseBackend":"android-instance","leaseProvider":"cloud"}""",
            scope
        );
        Assert.Same(request.Log, log);
    }

    [Fact]
    public async Task Logs_the_granted_lease_with_its_summary()
    {
        var lines = new List<string>();

        await Leases().AcquireAsync(Request(log: lines.Add), Allocation(), CancellationToken.None);

        Assert.Equal(["lease lease-1: Google Pixel 9, android 16.0"], lines);
    }

    [Fact]
    public async Task Releases_a_granted_lease_when_the_runs_log_throws_instead_of_losing_it()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Leases()
                .AcquireAsync(
                    Request(log: _ => throw new InvalidOperationException("log closed")),
                    Allocation(),
                    CancellationToken.None
                )
        );

        Assert.Equal("log closed", error.Message);
        var stop = Assert.Single(_host.Stops);
        Assert.Equal(
            (_host.Starts[0].Request.StateDirectory, "lease-1", "Cloud"),
            (stop.StateDirectory, stop.LeaseId, stop.Label)
        );
        Assert.Same(_host.Starts[0].Env, stop.Env);
        Assert.Equal(1, _host.HeartbeatsStopped);
        var release = Assert.Single(_host.Releases);
        Assert.Equal(_host.Starts[0].Request.StateDirectory, release.StateDirectory);
        Assert.Equal(Scope().ToJsonString(), release.Scope.ToJsonString());
        Assert.True(stop.Options?.SessionEnded);
    }

    [Fact]
    public async Task Gives_stopLeaseDaemon_an_un_aborted_signal_during_acquire_cleanup_when_releaseLease_hangs_until_its_RPC_timeout()
    {
        var releaseCalled = new TaskCompletionSource();
        _host.NextReleases.Enqueue(HangUntilAborted(() => releaseCalled.SetResult()));
        var pending = Assert.ThrowsAsync<InvalidOperationException>(() =>
            Leases()
                .AcquireAsync(
                    Request(log: _ => throw new InvalidOperationException("log closed")),
                    Allocation(),
                    CancellationToken.None
                )
        );
        await releaseCalled.Task;
        await AdvanceAsync(TimeSpan.FromMilliseconds(11_999));
        Assert.Empty(_host.Stops);
        await AdvanceAsync(TimeSpan.FromMilliseconds(1));
        var error = await pending;

        Assert.Equal("log closed", error.Message);
        var stop = Assert.Single(_host.Stops);
        Assert.False(stop.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task Gives_each_leases_daemon_its_own_state_agent_device_home_and_the_services_env_and_never_mutates_the_process_environment()
    {
        var before = Snapshot();
        var provider = Leases();
        var runEnvironment = new Dictionary<string, string?>
        {
            ["PATH"] = "/bin",
            ["CLOUD_USERNAME"] = "run-user",
            ["AGENT_DEVICE_STATE_DIR"] = "/foreign",
            ["AGENT_DEVICE_HOME"] = "/foreign-home",
            ["AGENT_DEVICE_DAEMON_POLICY"] = "/policy.json",
        };

        await Task.WhenAll(
            provider.AcquireAsync(Request(env: runEnvironment), Allocation(), CancellationToken.None),
            provider.AcquireAsync(Request(slot: 1, env: runEnvironment), Allocation(), CancellationToken.None)
        );

        Assert.NotEqual(_host.Starts[0].Request.StateDirectory, _host.Starts[1].Request.StateDirectory);
        Assert.NotEqual(_host.Starts[0].Env["AGENT_DEVICE_HOME"], _host.Starts[1].Env["AGENT_DEVICE_HOME"]);
        var env = _host.Starts[0].Env;
        Assert.Equal("ada", env["CLOUD_USERNAME"]);
        Assert.Equal("cloud-key", env["CLOUD_ACCESS_KEY"]);
        Assert.Equal("/bin", env["PATH"]);
        Assert.Equal("/policy.json", env["AGENT_DEVICE_DAEMON_POLICY"]);
        Assert.False(env.ContainsKey("AGENT_DEVICE_STATE_DIR"));
        Assert.Equal(Path.Combine(_host.DirectoryOf(), "home"), env["AGENT_DEVICE_HOME"]);
        Assert.Equal(before, Snapshot());
    }

    /// <summary>.NET-only: <see cref="AgentDeviceLeaseOptions.StateDir"/>, which no upstream <c>it</c> covers. A stop ends every session of the daemon it reaches.</summary>
    [Fact]
    public async Task Gives_each_leases_daemon_its_own_state_under_a_shared_StateDir_so_a_release_stops_only_its_own()
    {
        var shared = Directory.CreateTempSubdirectory("e2e-state-dir-").FullName;
        try
        {
            var provider = new AgentDeviceLeases(
                new AgentDeviceLeaseOptions
                {
                    Provider = "cloud",
                    Label = "Cloud",
                    StateDir = shared,
                },
                _host,
                _time
            );
            var first = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
            var second = await provider.AcquireAsync(Request(slot: 1), Allocation(), CancellationToken.None);

            var states = _host.Starts.Select(start => start.Request.StateDirectory).ToList();
            Assert.NotEqual(states[0], states[1]);
            Assert.All(states, state => Assert.Equal(Path.Combine(shared, "run-1"), Path.GetDirectoryName(state)));

            await provider.ReleaseAsync(first, ReleaseContext, CancellationToken.None);

            Assert.Equal(states[0], Assert.Single(_host.Stops).StateDirectory);
            await provider.ReleaseAsync(second, ReleaseContext, CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(shared))
            {
                Directory.Delete(shared, recursive: true);
            }
        }
    }

    /// <summary>.NET-only: a <c>~</c> in <see cref="AgentDeviceLeaseOptions.StateDir"/>, which no upstream <c>it</c> covers.</summary>
    [Fact]
    public async Task Expands_a_home_relative_StateDir_so_a_failed_starts_daemon_is_looked_for_where_it_started()
    {
        var provider = new AgentDeviceLeases(
            new AgentDeviceLeaseOptions
            {
                Provider = "cloud",
                Label = "Cloud",
                StateDir = "~/e2e-state",
            },
            _host,
            _time
        );

        var lease = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);

        var expected = Path.Combine(AgentDeviceDaemon.ResolveStateDirectory("~/e2e-state"), "run-1");
        Assert.Equal(expected, Path.GetDirectoryName(_host.Starts[0].Request.StateDirectory));
        await provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None);
    }

    [Fact]
    public async Task Drops_agent_device_daemon_settings_from_the_services_env_too_so_it_cannot_pick_another_daemon_or_home()
    {
        var env = new Dictionary<string, string>
        {
            ["CLOUD_USERNAME"] = "ada",
            ["AGENT_DEVICE_HOME"] = "/foreign-home",
            ["AGENT_DEVICE_DAEMON_BASE_URL"] = "http://foreign",
        };

        await Leases().AcquireAsync(Request(), Allocation(env: env), CancellationToken.None);

        var daemon = _host.Starts[0].Env;
        Assert.Equal(Path.Combine(_host.DirectoryOf(), "home"), daemon["AGENT_DEVICE_HOME"]);
        Assert.False(daemon.ContainsKey("AGENT_DEVICE_DAEMON_BASE_URL"));
        Assert.Equal("ada", daemon["CLOUD_USERNAME"]);
    }

    [Fact]
    public async Task Prepares_the_daemons_home_before_it_starts()
    {
        string? prepared = null;
        var startedBefore = -1;

        await Leases()
            .AcquireAsync(
                Request(),
                Allocation(
                    (home, _) =>
                    {
                        prepared = home;
                        startedBefore = _host.Ensures.Count;
                        return File.WriteAllTextAsync(Path.Combine(home, "..", "prepared"), home);
                    }
                ),
                CancellationToken.None
            );

        Assert.Equal(_host.Starts[0].Env["AGENT_DEVICE_HOME"], prepared);
        Assert.Equal(prepared, await File.ReadAllTextAsync(Path.Combine(_host.DirectoryOf(), "prepared")));
        Assert.Equal(0, startedBefore);
    }

    [Fact]
    public async Task Allocates_nothing_once_the_run_is_interrupted()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Leases().AcquireAsync(Request(), Allocation(), cancelled.Token)
        );

        Assert.Empty(_host.Ensures);
    }

    [Fact]
    public async Task Stops_the_daemon_of_a_lease_granted_after_an_interrupt_instead_of_handing_it_over()
    {
        using var cancelled = new CancellationTokenSource();
        _host.NextStarts.Enqueue(async _ =>
        {
            await cancelled.CancelAsync();
            return new LeaseGrant("lease-1", "cloud", "run-1", true);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Leases().AcquireAsync(Request(), Allocation(), cancelled.Token)
        );

        var release = Assert.Single(_host.Releases);
        Assert.Equal(Scope().ToJsonString(), release.Scope.ToJsonString());
        var stop = Assert.Single(_host.Stops);
        Assert.Equal(
            (_host.Starts[0].Request.StateDirectory, "lease-1", "Cloud"),
            (stop.StateDirectory, stop.LeaseId, stop.Label)
        );
        Assert.True(stop.Options?.SessionEnded);
        Assert.Empty(_host.Heartbeats);
        Assert.False(Directory.Exists(_host.DirectoryOf()));
    }

    [Fact]
    public async Task Stops_the_daemon_when_agent_device_does_not_acknowledge_retainOnClose()
    {
        _host.NextStarts.Enqueue(_ => Task.FromResult(new LeaseGrant("lease-1", "cloud", "run-1", false)));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Leases().AcquireAsync(Request(), Allocation(), CancellationToken.None)
        );

        Assert.Equal(
            "agent-device did not acknowledge retainOnClose. Closing the engine session could end the Cloud lease before run-end release",
            error.Message
        );
        Assert.Single(_host.Stops);
    }

    [Fact]
    public async Task Stops_the_daemon_after_a_failed_allocation_and_reports_a_failed_cleanup_with_the_cause()
    {
        _host.NextStarts.Enqueue(_ => throw new InvalidOperationException("no capacity"));
        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Leases().AcquireAsync(Request(), Allocation(), CancellationToken.None)
        );
        Assert.Equal("no capacity", failed.Message);
        var stop = Assert.Single(_host.Stops);

        // Nothing was granted, so a stop that finds no daemon has nothing to confirm.
        Assert.Equal(
            (_host.Starts[0].Request.StateDirectory, (string?)null, "Cloud"),
            (stop.StateDirectory, stop.LeaseId, stop.Label)
        );
        Assert.False(stop.Options?.SessionEnded);
        Assert.Empty(_host.Heartbeats);

        _host.NextStarts.Enqueue(_ => throw new InvalidOperationException("no capacity"));
        _host.NextStops.Enqueue((_, _) => throw new InvalidOperationException("daemon did not stop"));
        var both = await Assert.ThrowsAsync<AggregateException>(() =>
            Leases().AcquireAsync(Request(), Allocation(), CancellationToken.None)
        );
        Assert.StartsWith(
            "Cloud lease failed: no capacity; cleanup also failed: daemon did not stop",
            both.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(["no capacity", "daemon did not stop"], both.InnerExceptions.Select(inner => inner.Message));

        Assert.Equal(2, _host.Stops.Count);
    }

    [Fact]
    public async Task Stops_nothing_and_removes_the_directory_when_the_daemon_did_not_start()
    {
        _host.NextEnsures.Enqueue(_ => throw new InvalidOperationException("daemon did not start"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Leases().AcquireAsync(Request(), Allocation(), CancellationToken.None)
        );

        Assert.Equal("daemon did not start", error.Message);
        Assert.Empty(_host.Starts);
        Assert.Empty(_host.Stops);
        Assert.Empty(_host.DaemonStops);
        Assert.False(Directory.Exists(_host.DirectoryOf()));
    }

    [Theory]
    [InlineData("stop failed")]
    [InlineData("A daemon is still registered")]
    public async Task Retains_and_reports_daemon_state_after_a_failed_start(string reason)
    {
        _host.NextEnsures.Enqueue(async stateDirectory =>
        {
            Directory.CreateDirectory(stateDirectory);
            await File.WriteAllTextAsync(
                Path.Combine(stateDirectory, "daemon.json"),
                """{"pid":123,"processStartTime":"start","token":"private"}"""
            );
            throw new InvalidOperationException("connect denied");
        });
        _host.NextDaemonStops.Enqueue(
            reason == "stop failed"
                ? () => Task.FromException<string>(new InvalidOperationException("stop failed"))
                : () => Task.FromResult("""{"success":true,"data":{"stopped":false,"mode":"not-running"}}""")
        );

        var failure = await Assert.ThrowsAsync<AggregateException>(() =>
            Leases().AcquireAsync(Request(), Allocation(), CancellationToken.None)
        );

        var stateDirectory = _host.Ensures[0].StateDirectory;
        Assert.Contains(
            $"connect denied; cleanup also failed: Could not confirm daemon exit: {reason}. Retained state at {stateDirectory}",
            failure.Message,
            StringComparison.Ordinal
        );
        var stop = Assert.Single(_host.DaemonStops);
        Assert.Equal(stateDirectory, stop.StateDirectory);
        Assert.Same(_host.Ensures[0].Env, stop.Env);
        Assert.True(File.Exists(Path.Combine(stateDirectory, "daemon.json")));
    }

    [Fact]
    public async Task Stops_the_heartbeat_and_the_daemon_and_removes_its_directory_once_however_often_it_is_asked()
    {
        var provider = Leases();
        var lease = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
        using var token = new CancellationTokenSource();

        await Task.WhenAll(
            provider.ReleaseAsync(lease, ReleaseContext, token.Token),
            provider.ReleaseAsync(lease, ReleaseContext, token.Token)
        );
        await provider.ReleaseAsync(lease, ReleaseContext, token.Token);

        Assert.Equal(1, _host.HeartbeatsStopped);
        var release = Assert.Single(_host.Releases);
        Assert.Equal(_host.Starts[0].Request.StateDirectory, release.StateDirectory);
        Assert.Equal(Scope().ToJsonString(), release.Scope.ToJsonString());
        var stop = Assert.Single(_host.Stops);
        Assert.Equal(["release", "stop"], _host.Calls);
        Assert.Equal(
            (_host.Starts[0].Request.StateDirectory, "lease-1", "Cloud"),
            (stop.StateDirectory, stop.LeaseId, stop.Label)
        );
        Assert.Equal(token.Token, stop.Token);
        Assert.True(stop.Options?.SessionEnded);
        Assert.False(Directory.Exists(_host.DirectoryOf()));
    }

    [Fact]
    public async Task Tries_a_release_again_after_one_failed_without_repeating_an_already_confirmed_RPC_lease_release()
    {
        var provider = Leases();
        var lease = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
        _host.NextStops.Enqueue((_, _) => throw new InvalidOperationException("daemon busy"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None)
        );
        await provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None);

        Assert.Equal("daemon busy", error.Message);
        Assert.Single(_host.Releases);
        Assert.Equal(2, _host.Stops.Count);
        Assert.True(_host.Stops[^1].Options?.SessionEnded);
    }

    [Fact]
    public async Task Keeps_failing_to_release_a_lease_whose_session_end_is_unknown_once_its_daemon_is_gone()
    {
        static string Stop(object data) => System.Text.Json.JsonSerializer.Serialize(new { success = true, data });
        var forced = Stop(
            new
            {
                stopped = true,
                mode = "forced",
                providerReleases = new
                {
                    status = "unknown",
                    released = Array.Empty<object>(),
                    pending = (object?)null,
                },
                warnings = Array.Empty<string>(),
            }
        );
        var notRunning = Stop(
            new
            {
                stopped = false,
                mode = "not-running",
                providerReleases = new
                {
                    status = "completed",
                    released = Array.Empty<object>(),
                    pending = Array.Empty<object>(),
                },
                warnings = Array.Empty<string>(),
            }
        );
        _host.Release = _ => Task.FromResult(false);
        _host.Stop = (leaseId, count) =>
        {
            Mobile.Lease.LeaseDaemon.AssertSessionsEnded(count == 1 ? forced : notRunning, leaseId, "Cloud");
            return Task.CompletedTask;
        };
        var provider = Leases();
        var lease = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
        var directory = _host.DirectoryOf();

        var first = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None)
        );
        Assert.Contains(
            "agent-device could not confirm its Cloud sessions ended",
            first.Message,
            StringComparison.Ordinal
        );

        // The forced stop killed the daemon, so every later stop finds none: the release never resolves without evidence.
        var second = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None)
        );
        Assert.Equal(
            "agent-device found no daemon running for lease lease-1, so nothing confirms its Cloud session ended",
            second.Message
        );
        var third = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None)
        );
        Assert.Contains(
            "agent-device found no daemon running for lease lease-1",
            third.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(3, _host.Stops.Count);
        Assert.True(Directory.Exists(directory));
    }

    [Fact]
    public async Task Caps_the_RPC_release_budget_so_a_hung_releaseLease_still_leaves_stopLeaseDaemon_an_un_aborted_signal_while_honoring_outer_aborts()
    {
        var provider = Leases();
        var lease = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
        using var outer = new CancellationTokenSource();
        var releaseCalled = new TaskCompletionSource();
        _host.NextReleases.Enqueue(HangUntilAborted(() => releaseCalled.SetResult()));

        var pending = provider.ReleaseAsync(lease, ReleaseContext, outer.Token);
        await releaseCalled.Task;
        await AdvanceAsync(TimeSpan.FromMilliseconds(11_999));
        Assert.Empty(_host.Stops);
        await AdvanceAsync(TimeSpan.FromMilliseconds(1));
        await pending;

        Assert.Single(_host.Releases);
        var stop = Assert.Single(_host.Stops);
        Assert.Equal(outer.Token, stop.Token);
        Assert.False(stop.Token.IsCancellationRequested);

        var second = await provider.AcquireAsync(Request(slot: 1), Allocation(), CancellationToken.None);
        using var expiredOuter = new CancellationTokenSource();
        var secondReleaseCalled = new TaskCompletionSource();
        _host.NextReleases.Enqueue(HangUntilAborted(() => secondReleaseCalled.SetResult()));

        var pendingExpired = provider.ReleaseAsync(second, ReleaseContext, expiredOuter.Token);
        await secondReleaseCalled.Task;
        await expiredOuter.CancelAsync();
        await pendingExpired;

        Assert.Equal(expiredOuter.Token, _host.Stops[^1].Token);
        Assert.True(_host.Stops[^1].Token.IsCancellationRequested);

        var shortLease = await provider.AcquireAsync(Request(slot: 2), Allocation(), CancellationToken.None);
        using var budget20s = new CancellationTokenSource(TimeSpan.FromSeconds(20), _time);
        var shortReleaseCalled = new TaskCompletionSource();
        _host.NextReleases.Enqueue(HangUntilAborted(() => shortReleaseCalled.SetResult()));

        var pending20s = provider.ReleaseAsync(shortLease, WithTimeout(TimeSpan.FromSeconds(20)), budget20s.Token);
        await shortReleaseCalled.Task;

        // 20 s minus the 15 s stop reserve gives the RPC 5 s.
        await AdvanceAsync(TimeSpan.FromMilliseconds(4_999));
        Assert.Equal(2, _host.Stops.Count);
        await AdvanceAsync(TimeSpan.FromMilliseconds(1));
        Assert.Equal(3, _host.Stops.Count);
        await pending20s;

        Assert.Equal(budget20s.Token, _host.Stops[^1].Token);
        Assert.False(_host.Stops[^1].Token.IsCancellationRequested);

        // When the RPC hits its 12 s cap and agent-device rejects with a generic `request canceled`, report the timeout duration instead.
        var cappedLease = await provider.AcquireAsync(Request(slot: 9), Allocation(), CancellationToken.None);
        var cappedCalled = new TaskCompletionSource();
        _host.NextReleases.Enqueue(token =>
        {
            cappedCalled.SetResult();
            var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            token.Register(() => source.TrySetException(new InvalidOperationException("request canceled")));
            return source.Task;
        });
        _host.NextStops.Enqueue((_, _) => throw new InvalidOperationException("graceful shutdown report unavailable"));
        var cappedPending = Assert.ThrowsAsync<AggregateException>(() =>
            provider.ReleaseAsync(cappedLease, ReleaseContext, CancellationToken.None)
        );
        await cappedCalled.Task;
        await AdvanceAsync(TimeSpan.FromSeconds(12));
        var capped = await cappedPending;
        Assert.StartsWith(
            "Cloud lease release failed: Timed out after 12000 ms waiting for lease RPC release; graceful shutdown report unavailable",
            capped.Message,
            StringComparison.Ordinal
        );

        // Above 30 s, retain the 18 s stop reserve and grant the remaining budget (42 s at 60 s) to the RPC.
        var largeBudgetLease = await provider.AcquireAsync(Request(slot: 10), Allocation(), CancellationToken.None);
        var largeBudgetCalled = new TaskCompletionSource();
        _host.NextReleases.Enqueue(HangUntilAborted(() => largeBudgetCalled.SetResult()));
        var pending60s = provider.ReleaseAsync(
            largeBudgetLease,
            WithTimeout(TimeSpan.FromSeconds(60)),
            CancellationToken.None
        );
        await largeBudgetCalled.Task;
        await AdvanceAsync(TimeSpan.FromMilliseconds(41_999));
        Assert.Equal(4, _host.Stops.Count);
        await AdvanceAsync(TimeSpan.FromMilliseconds(1));
        Assert.Equal(5, _host.Stops.Count);
        await pending60s;

        // Budgets with less than 5 s above the 15 s stop reserve, or none, skip the RPC.
        // Upstream also passes NaN: a TimeSpan has no such value.
        var slot = 3;
        foreach (
            var budget in new TimeSpan?[]
            {
                TimeSpan.FromMilliseconds(19_999),
                TimeSpan.FromSeconds(16),
                TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(5),
                null,
            }
        )
        {
            var releasesBefore = _host.Releases.Count;
            var stopsBefore = _host.Stops.Count;
            var skippedLease = await provider.AcquireAsync(Request(slot: slot++), Allocation(), CancellationToken.None);
            var index = _host.Starts.Count - 1;
            using var outerSource = new CancellationTokenSource();

            await provider.ReleaseAsync(skippedLease, ReleaseContext with { Timeout = budget }, outerSource.Token);

            Assert.Equal(releasesBefore, _host.Releases.Count);
            Assert.Equal(stopsBefore + 1, _host.Stops.Count);
            var last = _host.Stops[^1];
            Assert.Equal(
                (_host.Starts[index].Request.StateDirectory, skippedLease.Id, "Cloud", outerSource.Token),
                (last.StateDirectory, last.LeaseId, last.Label, last.Token)
            );
            Assert.False(last.Options?.SessionEnded);
        }
    }

    private static DeviceReleaseContext WithTimeout(TimeSpan timeout) => ReleaseContext with { Timeout = timeout };

    [Fact]
    public async Task Gives_a_slow_POSIX_daemon_stop_9_s_10_5_s_enough_budget_under_10_s_and_20_s_cleanup_timeouts()
    {
        var provider = Leases();
        var slot = 0;
        foreach (
            var (budget, stopDuration) in new[]
            {
                (TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(9)),
                (TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(10.5)),
            }
        )
        {
            var lease = await provider.AcquireAsync(Request(slot: slot++), Allocation(), CancellationToken.None);
            using var budgetSource = new CancellationTokenSource(budget, _time);
            var daemonExited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseCalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (budget > TimeSpan.FromSeconds(15))
            {
                _host.NextReleases.Enqueue(HangUntilAborted(() => releaseCalled.TrySetResult()));
            }
            else
            {
                releaseCalled.SetResult();
            }

            var stopStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _host.NextStops.Enqueue(
                async (_, _) =>
                {
                    var token = _host.Stops[^1].Token;

                    // The delay is registered on the fake clock right after this signal, before the test moves the clock on.
                    var delay = Task.Delay(stopDuration, _time, token);
                    stopStarted.TrySetResult();
                    await delay;
                    daemonExited.TrySetResult();
                }
            );

            var pendingSlowStop = provider.ReleaseAsync(lease, WithTimeout(budget), budgetSource.Token);

            // The stop starts at once, or, with a hung RPC release, when the RPC's share of the budget (5 s of 20 s) is spent. Under load
            // the stop trails the clock, and a delay registered after the last advance never fires, so the clock waits for it.
            await releaseCalled.Task.WaitAsync(TimeSpan.FromSeconds(30));
            var stopStartsAt = budget > TimeSpan.FromSeconds(15) ? TimeSpan.FromSeconds(5) : TimeSpan.Zero;
            await AdvanceAsync(stopStartsAt);
            await stopStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await AdvanceAsync(budget - stopStartsAt - TimeSpan.FromMilliseconds(1));

            // The continuation of the fake-clock delay runs on the pool: under load it can trail the last advance, so the exit is awaited, bounded.
            await daemonExited.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await pendingSlowStop;
        }
    }

    [Fact]
    public async Task Falls_back_to_daemon_stop_confirmation_on_non_warning_RPC_errors_or_false_and_combines_both_errors_when_stop_fails()
    {
        var provider = Leases();
        var first = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
        _host.NextReleases.Enqueue(_ => Task.FromResult(false));
        await provider.ReleaseAsync(first, ReleaseContext, CancellationToken.None);
        Assert.False(_host.Stops[^1].Options?.SessionEnded);
        Assert.Equal("lease-1", _host.Stops[^1].LeaseId);

        var second = await provider.AcquireAsync(Request(slot: 1), Allocation(), CancellationToken.None);
        _host.NextReleases.Enqueue(_ => throw new HttpRequestException("socket hang up"));
        await provider.ReleaseAsync(second, ReleaseContext, CancellationToken.None);
        Assert.False(_host.Stops[^1].Options?.SessionEnded);
        Assert.Equal("lease-2", _host.Stops[^1].LeaseId);

        var third = await provider.AcquireAsync(Request(slot: 2), Allocation(), CancellationToken.None);
        _host.NextReleases.Enqueue(_ => throw new TimeoutException("Timed out waiting for lease RPC release"));
        _host.NextStops.Enqueue((_, _) => throw new InvalidOperationException("graceful shutdown report unavailable"));
        var combined = await Assert.ThrowsAsync<AggregateException>(() =>
            provider.ReleaseAsync(third, ReleaseContext, CancellationToken.None)
        );
        Assert.StartsWith(
            "Cloud lease release failed: Timed out waiting for lease RPC release; graceful shutdown report unavailable",
            combined.Message,
            StringComparison.Ordinal
        );

        _host.NextReleases.Enqueue(_ =>
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "No daemon is running.",
                new Dictionary<string, object?> { ["reason"] = "daemon-not-running" }
            )
        );
        _host.NextStops.Enqueue(
            (_, _) => throw new InvalidOperationException("agent-device found no daemon running for lease lease-3")
        );
        var daemonNotRunning = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.ReleaseAsync(third, ReleaseContext, CancellationToken.None)
        );
        Assert.Equal("agent-device found no daemon running for lease lease-3", daemonNotRunning.Message);
    }

    [Fact]
    public async Task Always_fails_on_provider_warning_rejections_even_when_daemon_stop_resolves_and_aggregates_with_stop_failures()
    {
        var provider = Leases();
        var first = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
        _host.NextReleases.Enqueue(_ =>
            throw new ProviderReleaseWarningError("WEBDRIVER_SESSION_DELETE_FAILED: DELETE /session returned 500")
        );
        var warning = await Assert.ThrowsAsync<ProviderReleaseWarningError>(() =>
            provider.ReleaseAsync(first, ReleaseContext, CancellationToken.None)
        );
        Assert.Equal("WEBDRIVER_SESSION_DELETE_FAILED: DELETE /session returned 500", warning.Message);
        Assert.Single(_host.Stops);
        Assert.False(_host.Stops[^1].Options?.SessionEnded);

        var second = await provider.AcquireAsync(Request(slot: 1), Allocation(), CancellationToken.None);
        _host.NextReleases.Enqueue(_ =>
            throw new ProviderReleaseWarningError("WEBDRIVER_SESSION_DELETE_FAILED: DELETE /session returned 500")
        );
        _host.NextStops.Enqueue((_, _) => throw new InvalidOperationException("graceful shutdown report unavailable"));
        var combined = await Assert.ThrowsAsync<AggregateException>(() =>
            provider.ReleaseAsync(second, ReleaseContext, CancellationToken.None)
        );
        Assert.StartsWith(
            "Cloud lease release failed: WEBDRIVER_SESSION_DELETE_FAILED: DELETE /session returned 500; graceful shutdown report unavailable",
            combined.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Cleans_up_without_stopping_again_when_the_stop_confirmed_the_session_ended_but_the_cleanup_failed()
    {
        var provider = Leases();
        var lease = await provider.AcquireAsync(Request(), Allocation(), CancellationToken.None);
        _host.NextDeleteFailures.Enqueue(new IOException("EBUSY: resource busy or locked"));

        var error = await Assert.ThrowsAsync<IOException>(() =>
            provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None)
        );
        await provider.ReleaseAsync(lease, ReleaseContext, CancellationToken.None);

        Assert.Contains("EBUSY", error.Message, StringComparison.Ordinal);
        Assert.Single(_host.Stops);
        Assert.Equal(2, _host.Deletes);
        Assert.False(Directory.Exists(_host.DirectoryOf()));
    }

    [Fact]
    public async Task Ignores_a_lease_it_does_not_hold()
    {
        await Leases()
            .ReleaseAsync(
                new DeviceLease
                {
                    Id = "other",
                    Client = new JsonObject { ["stateDir"] = "/tmp/x" },
                },
                ReleaseContext,
                CancellationToken.None
            );

        Assert.Empty(_host.Stops);
    }

    private static Dictionary<string, string> Snapshot() =>
        Environment
            .GetEnvironmentVariables()
            .Cast<DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value ?? "");
}
