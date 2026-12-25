// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Mobile.Lease;

namespace E2E.Mobile.Tests.LeaseDaemon;

/// <summary>
/// Ports <c>packages/mobile/tests/unit/lease-daemon.test.ts</c>: the daemon stop a lease's release relies on, and the report it checks.
/// The first three <c>it</c>s, and the five that lease from a real daemon against a mock WebDriver server, run agent-device for real, so they need Node and the pinned agent-device (through npx).
/// </summary>
public sealed class LeaseDaemonTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("lease-daemon-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static string Report(object data) => JsonSerializer.Serialize(new { success = true, data });

    private static string Graceful(object[] released, object[]? pending = null) =>
        Report(
            new
            {
                stopped = true,
                mode = "graceful",
                providerReleases = new
                {
                    status = "completed",
                    released,
                    pending = pending ?? [],
                },
                warnings = Array.Empty<string>(),
            }
        );

    private static readonly string NotRunning = Report(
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

    private static Dictionary<string, string?> StopEnvironment()
    {
        var result = new Dictionary<string, string?>
        {
            ["PATH"] = System.Environment.GetEnvironmentVariable("PATH"),
            ["HOME"] = System.Environment.GetEnvironmentVariable("HOME"),
        };

        // Where npx fetches the pinned agent-device from, when the machine reaches the registry through a proxy.
        foreach (
            var key in new[]
            {
                "HTTPS_PROXY",
                "https_proxy",
                "HTTP_PROXY",
                "http_proxy",
                "NO_PROXY",
                "no_proxy",
                "NODE_EXTRA_CA_CERTS",
            }
        )
        {
            if (System.Environment.GetEnvironmentVariable(key) is { } value)
            {
                result[key] = value;
            }
        }

        // The daemon reaches the mock WebDriver on loopback, never through the proxy.
        foreach (var key in new[] { "NO_PROXY", "no_proxy" })
        {
            result[key] = string.Join(
                ',',
                new[] { result.GetValueOrDefault(key), "127.0.0.1,localhost" }.Where(v => !string.IsNullOrEmpty(v))
            );
        }

        return result;
    }

    [Fact]
    public async Task Stops_a_registered_daemon_using_only_the_state_directory_when_startup_returned_no_handle()
    {
        var daemon = new Mobile.Lease.LeaseDaemon();
        var stateDirectory = Path.Combine(_directory, "partial-start");
        var environment = StopEnvironment();
        await daemon.EnsureDaemonAsync(stateDirectory, environment);
        var registration = Path.Combine(stateDirectory, "daemon.json");
        var pid = JsonNode.Parse(await File.ReadAllTextAsync(registration))!["pid"]!.GetValue<int>();
        try
        {
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await Mobile.Lease.LeaseDaemon.StopAfterFailedStartAsync(
                stateDirectory,
                token => daemon.StopDaemonAsync(stateDirectory, environment, token),
                budget.Token
            );

            var waited = Stopwatch.StartNew();
            while (IsPidAlive(pid) && waited.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(50);
            }

            Assert.False(IsPidAlive(pid));
        }
        finally
        {
            if (File.Exists(registration))
            {
                await daemon.StopDaemonAsync(stateDirectory, environment, CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task Stops_a_daemon_that_is_no_longer_running_without_error_before_a_lease_was_granted()
    {
        await new Mobile.Lease.LeaseDaemon().StopLeaseDaemonAsync(
            Path.Combine(_directory, "state"),
            StopEnvironment(),
            null,
            "BrowserStack",
            CancellationToken.None
        );
    }

    [Fact]
    public async Task Refuses_to_confirm_a_granted_lease_ended_when_no_daemon_is_running_to_release_it()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new Mobile.Lease.LeaseDaemon().StopLeaseDaemonAsync(
                Path.Combine(_directory, "state"),
                StopEnvironment(),
                "lease-1",
                "BrowserStack",
                CancellationToken.None
            )
        );

        Assert.Equal(
            "agent-device found no daemon running for lease lease-1, so nothing confirms its BrowserStack session ended",
            error.Message
        );
    }

    [Fact]
    public void Accepts_a_graceful_stop_that_released_the_lease_and_any_graceful_stop_before_a_grant()
    {
        Mobile.Lease.LeaseDaemon.AssertSessionsEnded(
            Graceful([new { leaseId = "l1", provider = "browserstack" }]),
            "l1",
            "BrowserStack"
        );
        Mobile.Lease.LeaseDaemon.AssertSessionsEnded(Graceful([]), null, "BrowserStack");
    }

    [Fact]
    public void Accepts_no_running_daemon_only_before_a_lease_was_granted()
    {
        Mobile.Lease.LeaseDaemon.AssertSessionsEnded(NotRunning, null, "BrowserStack");
        var error = Assert.Throws<InvalidOperationException>(() =>
            Mobile.Lease.LeaseDaemon.AssertSessionsEnded(NotRunning, "l1", "BrowserStack")
        );
        Assert.Equal(
            "agent-device found no daemon running for lease l1, so nothing confirms its BrowserStack session ended",
            error.Message
        );
    }

    [Fact]
    public void Refuses_a_graceful_stop_that_did_not_release_the_granted_lease()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            Mobile.Lease.LeaseDaemon.AssertSessionsEnded(
                Graceful([new { leaseId = "l2", provider = "browserstack" }]),
                "l1",
                "BrowserStack"
            )
        );
        Assert.Equal(
            "agent-device stopped without listing lease l1 as released, so nothing confirms its BrowserStack session ended",
            error.Message
        );
    }

    [Fact]
    public void Refuses_a_report_with_sessions_still_pending()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            Mobile.Lease.LeaseDaemon.AssertSessionsEnded(
                Graceful([], [new { leaseId = "l1" }, new { leaseId = "l2" }]),
                null,
                "BrowserStack"
            )
        );
        Assert.Equal("agent-device stopped without ending 2 BrowserStack session(s)", error.Message);
    }

    [Fact]
    public void Refuses_a_forced_stop_whose_cleanup_is_unknown_with_the_daemons_warning()
    {
        var warning =
            "The daemon was force-killed before provider lease state could be finalized. Provider allocations may remain active.";
        var forced = Report(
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
                warnings = new[] { warning },
            }
        );

        var error = Assert.Throws<InvalidOperationException>(() =>
            Mobile.Lease.LeaseDaemon.AssertSessionsEnded(forced, "l1", "BrowserStack")
        );

        Assert.Equal($"agent-device could not confirm its BrowserStack sessions ended: {warning}", error.Message);
        var unknown = Report(
            new
            {
                stopped = true,
                mode = "graceful",
                providerReleases = new
                {
                    status = "unknown",
                    released = Array.Empty<object>(),
                    pending = (object?)null,
                },
                warnings = Array.Empty<string>(),
            }
        );
        Assert.Equal(
            "agent-device could not confirm its BrowserStack sessions ended",
            Assert
                .Throws<InvalidOperationException>(() =>
                    Mobile.Lease.LeaseDaemon.AssertSessionsEnded(unknown, null, "BrowserStack")
                )
                .Message
        );
    }

    // .NET-only: the port reads the report `daemon stop --json` prints, where upstream has a typed one.
    [Fact]
    public void Refuses_a_report_without_provider_releases_and_one_that_is_not_json()
    {
        var missing = Assert.Throws<InvalidOperationException>(() =>
            Mobile.Lease.LeaseDaemon.AssertSessionsEnded(Report(new { stopped = true }), null, "BrowserStack")
        );
        Assert.Equal("agent-device could not confirm its BrowserStack sessions ended", missing.Message);
        var unreadable = Assert.Throws<InvalidOperationException>(() =>
            Mobile.Lease.LeaseDaemon.AssertSessionsEnded("killed", null, "BrowserStack")
        );
        Assert.Equal(
            "agent-device stopped without a readable shutdown report; BrowserStack sessions may still be running",
            unreadable.Message
        );
    }

    private static readonly JsonObject BrowserStackScope = new()
    {
        ["leaseId"] = "lease-1",
        ["tenant"] = "browserstack",
        ["runId"] = "run-1",
        ["leaseBackend"] = "ios-instance",
        ["leaseProvider"] = "browserstack",
    };

    [Fact]
    public void Accepts_an_unconfirmed_or_missing_lease_stop_report_when_leases_release_already_ended_the_session_while_still_rejecting_pending_reports()
    {
        var unknown = Report(
            new
            {
                stopped = true,
                mode = "graceful",
                providerReleases = new
                {
                    status = "unknown",
                    released = Array.Empty<object>(),
                    pending = (object?)null,
                },
                warnings = new[] { "The graceful shutdown report is unavailable." },
            }
        );
        var ended = new StopLeaseDaemonOptions(SessionEnded: true);

        Mobile.Lease.LeaseDaemon.AssertSessionsEnded(Graceful([]), "l1", "BrowserStack", ended);
        Mobile.Lease.LeaseDaemon.AssertSessionsEnded(NotRunning, "l1", "BrowserStack", ended);
        Mobile.Lease.LeaseDaemon.AssertSessionsEnded(unknown, "l1", "BrowserStack", ended);
        Assert.Equal(
            "agent-device stopped without ending 1 BrowserStack session(s)",
            Assert
                .Throws<InvalidOperationException>(() =>
                    Mobile.Lease.LeaseDaemon.AssertSessionsEnded(
                        Graceful([], [new { leaseId = "l1" }]),
                        "l1",
                        "BrowserStack",
                        ended
                    )
                )
                .Message
        );
    }

    [Fact]
    public async Task Attaches_to_release_a_lease_without_spawning_a_daemon_when_none_is_running()
    {
        var emptyState = Path.Combine(_directory, "empty-state");

        var error = await Assert.ThrowsAsync<AgentDeviceError>(() =>
            new Mobile.Lease.LeaseDaemon().ReleaseLeaseAsync(
                emptyState,
                (JsonObject)BrowserStackScope.DeepClone(),
                new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token
            )
        );

        Assert.Equal("daemon-not-running", error.Details?["reason"]);
        Assert.False(File.Exists(Path.Combine(emptyState, "daemon.json")));
    }

    [Fact]
    public async Task Rejects_when_leases_release_reports_provider_cleanup_warnings_even_if_released_is_true()
    {
        var state = Path.Combine(_directory, "warn-state");
        Directory.CreateDirectory(state);
        using var listener = new HttpListener();
        var port = StartListener(listener);
        File.WriteAllText(
            Path.Combine(state, "daemon.json"),
            new JsonObject
            {
                ["httpPort"] = port,
                ["token"] = "t",
                ["version"] = AgentDeviceVersion.Pinned,
            }.ToJsonString()
        );
        var served = ServeAsync(
            listener,
            new JsonObject
            {
                ["released"] = true,
                ["provider"] = new JsonObject
                {
                    ["provider"] = "browserstack",
                    ["providerSessionId"] = "wd-1",
                    ["warnings"] = new JsonArray(
                        new JsonObject
                        {
                            ["code"] = "WEBDRIVER_SESSION_DELETE_FAILED",
                            ["message"] = "HTTP 500 on DELETE /session/wd-1",
                        }
                    ),
                },
            }
        );

        var error = await Assert.ThrowsAsync<ProviderReleaseWarningError>(() =>
            new Mobile.Lease.LeaseDaemon().ReleaseLeaseAsync(
                state,
                (JsonObject)BrowserStackScope.DeepClone(),
                new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token
            )
        );

        Assert.Equal("WEBDRIVER_SESSION_DELETE_FAILED: HTTP 500 on DELETE /session/wd-1", error.Message);
        listener.Stop();
        await served;
    }

    private static bool IsPidAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited)
            {
                return false;
            }
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException)
        {
            return false;
        }

        // A daemon its parent never reaped (a container without an init process) is a zombie: it has exited.
        if (OperatingSystem.IsLinux())
        {
            try
            {
                var stat = File.ReadAllText($"/proc/{pid}/stat");
                return stat[(stat.LastIndexOf(')') + 2)..].StartsWith('Z') is false;
            }
            catch (IOException)
            {
                return false;
            }
        }

        return true;
    }

    private static async Task<bool> WaitForDaemonExitAsync(int pid, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(1));
        while (IsPidAlive(pid))
        {
            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }

            await Task.Delay(25).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Upstream's <c>withMockWebDriver</c>: a WebDriver endpoint that answers session creation and hands each DELETE to <paramref name="onDelete"/>.</summary>
    private static async Task WithMockWebDriverAsync(Action<Action<int, JsonNode?>> onDelete, Func<string, Task> run)
    {
        using var listener = new HttpListener();
        var port = StartListener(listener);
        var served = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }

                var path = context.Request.Url?.AbsolutePath ?? "";
                var response = context.Response;
                if (context.Request.HttpMethod == "POST" && path.EndsWith("/session", StringComparison.Ordinal))
                {
                    Reply(
                        response,
                        200,
                        new JsonObject
                        {
                            ["value"] = new JsonObject
                            {
                                ["sessionId"] = "wd-short-1",
                                ["capabilities"] = new JsonObject(),
                            },
                        }
                    );
                }
                else if (context.Request.HttpMethod == "DELETE" && path.Contains("/session/", StringComparison.Ordinal))
                {
                    onDelete((status, body) => Reply(response, status, body));
                }
                else
                {
                    response.StatusCode = 404;
                    response.Close();
                }
            }
        });
        try
        {
            await run($"http://127.0.0.1:{port}/wd/hub").ConfigureAwait(false);
        }
        finally
        {
            listener.Abort();
            await served.ConfigureAwait(false);
        }
    }

    private static void Reply(HttpListenerResponse response, int status, JsonNode? body)
    {
        try
        {
            response.StatusCode = status;
            response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(body?.ToJsonString() ?? "null");
            response.OutputStream.Write(bytes);
            response.Close();
        }
        catch (Exception cause)
            when (cause is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // The client gave up first.
            Debug.WriteLine(cause.Message);
        }
    }

    /// <summary>Upstream's <c>withRealMockLease</c>: a lease on a real agent-device daemon against a mock WebDriver endpoint.</summary>
    private async Task WithRealMockLeaseAsync(
        string runId,
        Action<Action<int, JsonNode?>> onDelete,
        Func<AgentDeviceLeases, DeviceLease, IReadOnlyDictionary<string, string?>, int, Task> fn
    )
    {
        int? pid = null;
        string? leaseDirectory = null;

        // The lease's daemon state lives where the test can find it, so a lease that fails part-way still gets its daemon killed.
        var stateRoot = Path.Combine(_directory, "leases");
        var leases = new AgentDeviceLeases(
            new AgentDeviceLeaseOptions
            {
                Provider = "browserstack",
                Label = "BrowserStack",
                StateDir = stateRoot,
            }
        );
        try
        {
            await WithMockWebDriverAsync(onDelete, async endpoint =>
                {
                    var env = StopEnvironment();
                    env["BROWSERSTACK_USERNAME"] = "u";
                    env["BROWSERSTACK_ACCESS_KEY"] = "k";
                    env["BROWSERSTACK_WEBDRIVER_ENDPOINT"] = endpoint;
                    env["BROWSERSTACK_SESSION_DETAILS_ENDPOINT"] = endpoint;
                    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                    var lease = await leases
                        .AcquireAsync(
                            new DeviceRequest
                            {
                                Platform = MobilePlatform.Android,
                                RunId = runId,
                                TargetName = "android",
                                Slot = 0,
                                Slots = 1,
                                AgentDeviceVersion = AgentDeviceVersion.Pinned,
                                ProjectRoot = _directory,
                                Env = env,
                                Log = _ => { },
                            },
                            new AgentDeviceLeaseRequest
                            {
                                Env = new Dictionary<string, string>(),
                                Selectors = new LeaseSelectors
                                {
                                    Device = "Pixel 9",
                                    ProviderOsVersion = "15.0",
                                    ProviderApp = "bs://app",
                                },
                                Summary = "Pixel 9, android 15.0",
                                PrepareHome = new AgentDevicePlugin("@agent-device/browserstack").PrepareHomeAsync,
                            },
                            cancellation.Token
                        )
                        .ConfigureAwait(false);
                    var stateDirectory = lease.Client!["stateDir"]!.GetValue<string>();
                    leaseDirectory = Path.GetDirectoryName(stateDirectory);
                    pid = JsonNode.Parse(
                        await File.ReadAllTextAsync(Path.Combine(stateDirectory, "daemon.json")).ConfigureAwait(false)
                    )!["pid"]!.GetValue<int>();
                    Assert.True(IsPidAlive(pid.Value));
                    await fn(leases, lease, env, pid.Value).ConfigureAwait(false);
                })
                .ConfigureAwait(false);
        }
        finally
        {
            var runDirectory = Path.Combine(stateRoot, runId);
            var daemonInfo = Directory.Exists(runDirectory)
                ? Directory.EnumerateFiles(runDirectory, "daemon.json", SearchOption.AllDirectories).FirstOrDefault()
                : null;
            if (pid is null && daemonInfo is not null)
            {
                try
                {
                    pid = JsonNode.Parse(File.ReadAllText(daemonInfo))?["pid"]?.GetValue<int>();
                }
                catch (Exception cause) when (cause is IOException or JsonException)
                {
                    // Unreadable: nothing to kill by.
                    Debug.WriteLine(cause.Message);
                }
            }

            if (pid is { } alive && IsPidAlive(alive))
            {
                try
                {
                    using var daemon = Process.GetProcessById(alive);
                    daemon.Kill(entireProcessTree: true);
                }
                catch (Exception cause) when (cause is ArgumentException or InvalidOperationException)
                {
                    // Already gone.
                    Debug.WriteLine(cause.Message);
                }
            }

            if (leaseDirectory is not null && Directory.Exists(leaseDirectory))
            {
                Directory.Delete(leaseDirectory, recursive: true);
            }
        }
    }

    private static DeviceReleaseContext ReleaseContext(
        string runId,
        IReadOnlyDictionary<string, string?> env,
        TimeSpan timeout
    ) =>
        new()
        {
            RunId = runId,
            TargetName = "android",
            Env = env,
            Timeout = timeout,
            Log = _ => { },
        };

    [Fact]
    public async Task Stops_the_real_daemon_process_within_a_5_s_budget_when_DELETE_takes_1_5_s_passing_on_POSIX_unconfirmed_stop_on_Windows()
    {
        var timers = new List<Timer>();
        try
        {
            await WithRealMockLeaseAsync(
                "short-ok",
                reply =>
                    timers.Add(
                        new Timer(_ => reply(200, new JsonObject { ["value"] = null }), null, 1500, Timeout.Infinite)
                    ),
                async (leases, lease, env, pid) =>
                {
                    using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    var release = leases.ReleaseAsync(
                        lease,
                        ReleaseContext("short-ok", env, TimeSpan.FromSeconds(5)),
                        budget.Token
                    );
                    if (OperatingSystem.IsWindows())
                    {
                        // Budgets below the stop reserve plus the minimum RPC skip the RPC and fall back to daemon stop, whose Win32 SIGTERM leaves no shutdown report.
                        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => release);
                        Assert.Contains("could not confirm its BrowserStack sessions ended", error.Message);
                    }
                    else
                    {
                        await release;
                    }

                    Assert.True(await WaitForDaemonExitAsync(pid));
                }
            );
        }
        finally
        {
            foreach (var timer in timers)
            {
                await timer.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Stops_the_real_daemon_process_under_a_16_s_budget_when_DELETE_takes_1_5_s_instead_of_cancelling_mid_flight()
    {
        var timers = new List<Timer>();
        try
        {
            await WithRealMockLeaseAsync(
                "short-16s-ok",
                reply =>
                    timers.Add(
                        new Timer(_ => reply(200, new JsonObject { ["value"] = null }), null, 1500, Timeout.Infinite)
                    ),
                async (leases, lease, env, pid) =>
                {
                    using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(16));
                    var release = leases.ReleaseAsync(
                        lease,
                        ReleaseContext("short-16s-ok", env, TimeSpan.FromSeconds(16)),
                        budget.Token
                    );
                    if (OperatingSystem.IsWindows())
                    {
                        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => release);
                        Assert.Contains("could not confirm its BrowserStack sessions ended", error.Message);
                    }
                    else
                    {
                        await release;
                    }

                    Assert.True(await WaitForDaemonExitAsync(pid));
                }
            );
        }
        finally
        {
            foreach (var timer in timers)
            {
                await timer.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Releases_a_slow_4_s_DELETE_200_via_RPC_under_a_30_s_budget_and_stops_the_real_daemon_cleanly()
    {
        var timers = new List<Timer>();
        try
        {
            await WithRealMockLeaseAsync(
                "rpc-30s-ok",
                reply =>
                    timers.Add(
                        new Timer(_ => reply(200, new JsonObject { ["value"] = null }), null, 4000, Timeout.Infinite)
                    ),
                async (leases, lease, env, pid) =>
                {
                    using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    await leases.ReleaseAsync(
                        lease,
                        ReleaseContext("rpc-30s-ok", env, TimeSpan.FromSeconds(30)),
                        budget.Token
                    );
                    Assert.True(await WaitForDaemonExitAsync(pid));
                }
            );
        }
        finally
        {
            foreach (var timer in timers)
            {
                await timer.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Caps_the_RPC_after_12_s_and_stops_the_real_daemon_process_under_a_30_s_budget_when_DELETE_session_hangs()
    {
        await WithRealMockLeaseAsync(
            "hung-30s",
            _ =>
            {
                // Intentionally never respond so the 12 s RPC cap fires and daemon stop still has its reserve to shut down cleanly.
            },
            async (leases, lease, env, pid) =>
            {
                using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var error = await Assert.ThrowsAnyAsync<Exception>(() =>
                    leases.ReleaseAsync(lease, ReleaseContext("hung-30s", env, TimeSpan.FromSeconds(30)), budget.Token)
                );
                Assert.Contains("Timed out after 12000 ms waiting for lease RPC release", error.Message);
                Assert.True(await WaitForDaemonExitAsync(pid));
            }
        );
    }

    [Fact]
    public async Task Fails_release_and_stops_the_real_daemon_when_DELETE_session_returns_HTTP_500()
    {
        await WithRealMockLeaseAsync(
            "rpc-500",
            reply =>
                reply(
                    500,
                    new JsonObject
                    {
                        ["value"] = new JsonObject { ["error"] = "unknown error", ["message"] = "provider failed" },
                    }
                ),
            async (leases, lease, env, pid) =>
            {
                using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var error = await Assert.ThrowsAnyAsync<Exception>(() =>
                    leases.ReleaseAsync(lease, ReleaseContext("rpc-500", env, TimeSpan.FromSeconds(30)), budget.Token)
                );
                Assert.Contains("WEBDRIVER_SESSION_DELETE_FAILED", error.Message);
                Assert.True(await WaitForDaemonExitAsync(pid));
            }
        );
    }

    private static int StartListener(HttpListener listener)
    {
        // Ask the OS for a free port, then hand it to the listener.
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        return port;
    }

    /// <summary>A stand-in for the lease's daemon: answers <c>/health</c> and every RPC with <paramref name="data"/>.</summary>
    private static async Task ServeAsync(HttpListener listener, JsonObject data)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            var body =
                context.Request.Url?.AbsolutePath == "/health"
                    ? new JsonObject { ["ok"] = true, ["rpcProtocolVersion"] = AgentDeviceVersion.RpcProtocol }
                    : new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = 1,
                        ["result"] = new JsonObject { ["ok"] = true, ["data"] = data.DeepClone() },
                    };
            var bytes = Encoding.UTF8.GetBytes(body.ToJsonString());
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
            context.Response.Close();
        }
    }
}
