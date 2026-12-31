// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.BrowserProvider.WebProviderHarness;

namespace E2E.Tests.BrowserProvider;

/// <summary>
/// Ports the <c>it</c>s of <c>browser-provider.test.ts</c> that sit outside any <c>describe</c> (the CDP credentials), beside .NET-only tests that no upstream <c>it</c> covers.
/// .NET-only: no upstream <c>it</c> covers the others. An engine started without a runner leases for the one attempt it starts (upstream
/// runs that through <c>standalone.ts</c>, which has no unit test of its own), and <c>LeasedBrowsers.Downloads</c> is read by
/// the browser fixture's <c>waitForDownload</c> upstream, which the port does not have. The attempts an engine leases for without a
/// runner stay on <c>WebEngineAdapter.StartAsync</c>: the v2 engine refuses a start with no prepared worker, so they go with that code (#4828).
/// </summary>
public sealed class BrowserProviderTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Leases_one_browser_for_an_engine_started_without_a_runner_and_releases_it_when_the_session_ends()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var engine = dialer.Engine(cloud);
        var session = await engine.StartAsync(Alone("a1"), None);
        var request = Assert.Single(cloud.Acquired);
        Assert.Equal(
            (0, 1, (string?)null, "t"),
            (request.Slot, request.Slots, request.AttemptId, request.Env["BROWSER_TOKEN"])
        );
        Assert.Equal(["wss://0.example"], dialer.Endpoints);
        Assert.Empty(cloud.Released);
        await session.DisposeAsync();
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Leases_a_browser_with_the_attempt_id_for_an_attempt_scoped_engine_started_without_a_runner()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer();
        var engine = dialer.Engine(cloud);
        var session = await engine.StartAsync(Alone("a1"), None);
        Assert.Equal("a1", Assert.Single(cloud.Acquired).AttemptId);
        await session.DisposeAsync();
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Starts_every_attempt_of_an_engine_without_a_runner_on_a_lease_of_its_own()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var engine = dialer.Engine(cloud);
        await (await engine.StartAsync(Alone("a1"), None)).DisposeAsync();
        await (await engine.StartAsync(Alone("a2"), None)).DisposeAsync();
        Assert.Equal(["wss://0.example", "wss://1.example"], dialer.Endpoints);
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Gives_the_lease_back_when_the_start_of_an_engine_without_a_runner_fails_to_attach()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer { Failure = new Microsoft.Playwright.PlaywrightException("endpoint refused") };
        var engine = dialer.Engine(cloud);
        var error = await Assert.ThrowsAsync<EngineException>(() => engine.StartAsync(Alone("a1"), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Holds_nothing_when_the_provider_refuses_the_lease_of_an_engine_without_a_runner()
    {
        var cloud = new ToyCloud(failSlot: 0);
        var dialer = new Dialer();
        var engine = dialer.Engine(cloud);
        var error = await Assert.ThrowsAsync<EngineException>(() => engine.StartAsync(Alone("a1"), None));
        Assert.Contains("could not lease a browser: no capacity for slot 0", error.Message, StringComparison.Ordinal);
        Assert.Empty(dialer.Endpoints);
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Keeps_the_lease_prepare_made_when_an_attempt_fails_before_it_attaches()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var engine = EngineOf(
            new WebEngineOptions
            {
                Browser = cloud,
                Viewport = new WebViewport(320, 200),
                InitScripts = [WebInitScript.FromPath("setup.js")],
            },
            dialer
        );
        var root = Directory.CreateTempSubdirectory("e2e-provider-root-").FullName;
        var script = Path.Combine(root, "setup.js");
        try
        {
            await File.WriteAllTextAsync(script, "window.ready = true;", None);
            var prepared = await engine.Prepare!(PrepareOptions(1) with { ProjectRoot = root });
            var worker = await StartAsync(engine, prepared.Workers![0], projectRoot: root);

            // The script is gone, so the open fails before it asks for the endpoint.
            File.Delete(script);
            await Assert.ThrowsAsync<EngineException>(() => OpenedAsync(worker, "a1"));
            Assert.Empty(dialer.Endpoints);
            await File.WriteAllTextAsync(script, "window.ready = true;", None);
            await RunAttemptAsync(worker, "a2");

            // Still the lease prepare made: a failed open that never attached did not call it dropped.
            Assert.Equal(["wss://0.example"], dialer.Endpoints);
            Assert.Single(cloud.Acquired);
            await DisposeAsync(worker);
            await prepared.Dispose!(new EngineDisposeOptions());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The environment hand-off <see cref="LeasedBrowsers"/> still reads for a host that drives prepare and init, until #4828.</summary>
    [Fact]
    public async Task Fails_init_when_the_hand_off_is_unreadable_or_the_slot_is_outside_the_leases()
    {
        var cloud = new ToyCloud();
        var prepared = await new LeasedBrowsers(cloud).PrepareAsync(Runner.PrepareInfo(1), None);
        var variable = Runner.LeasesVariableIn(prepared.Env.Keys);
        var bare = Assert.Throws<EngineException>(() => new LeasedBrowsers(cloud).Init(Runner.InitInfo(0)));
        Assert.Equal("ENGINE_FAILURE", bare.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" prepared nothing for target \"web\"",
            bare.Message,
            StringComparison.Ordinal
        );
        foreach (
            var raw in new[]
            {
                "not json",
                "[]",
                """{"slots":1,"leases":[{"id":"x"}]}""",
                """{"slots":-1,"leases":[]}""",
            }
        )
        {
            var unreadable = Assert.Throws<EngineException>(() =>
                new LeasedBrowsers(cloud).Init(Runner.InitInfo(0, new Dictionary<string, string?> { [variable] = raw }))
            );
            Assert.Contains("prepared nothing for target \"web\"", unreadable.Message, StringComparison.Ordinal);
        }

        var outside = Assert.Throws<EngineException>(() =>
            new LeasedBrowsers(cloud).Init(Runner.InitInfo(1, Runner.Widen(prepared.Env)))
        );
        Assert.Contains(
            "worker slot 1 is outside the 1 browser(s) \"toy-cloud\" leased",
            outside.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Rejects_leases_too_large_for_a_worker_environment_by_bytes()
    {
        // Multi-byte characters: the cap is on bytes, not string length.
        var oversized = new InlineProvider("huge", request =>
            Task.FromResult(
                new BrowserLease { Id = $"l-{request.Slot}", CdpEndpoint = "wss://d.example/" + new string('ż', 9_000) }
            )
        );
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            new LeasedBrowsers(oversized).PrepareAsync(Runner.PrepareInfo(1), None)
        );
        Assert.Contains("the worker environment carries at most 16384", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offers_no_downloads_when_the_provider_has_none()
    {
        var leases = await WorkerAsync(new ToyCloud());
        Assert.Null(DownloadsOf(leases));
    }

    [Fact]
    public async Task Reads_a_download_through_the_provider_for_the_lease_the_worker_holds()
    {
        var reads = new List<(string Lease, string File, string Run, string Target, string? Token)>();
        var cloud = new ToyCloud
        {
            Downloads = new BrowserProviderDownloads
            {
                Dir = "/tmp/e2e-downloads",
                ReadAsync = (lease, file, context, token) =>
                {
                    reads.Add((lease.Id, file, context.RunId, context.TargetName, context.Env["BROWSER_TOKEN"]));
                    return Task.FromResult<byte[]>([1, 2, 3]);
                },
            },
        };
        var downloads = DownloadsOf(await WorkerAsync(cloud))!;
        Assert.Equal("/tmp/e2e-downloads", downloads.Dir);
        Assert.Equal("browser provider \"toy-cloud\"", downloads.Provider);
        Assert.Equal<byte[]>([1, 2, 3], await downloads.ReadAsync("/tmp/e2e-downloads/guid", "report.txt", None));
        Assert.Equal([("lease-0", "/tmp/e2e-downloads/guid", "run-1", "web", "t")], reads);
    }

    [Fact]
    public async Task Names_the_provider_when_a_download_cannot_be_read_and_reports_a_cancelled_read_as_CANCELLED()
    {
        var cloud = new ToyCloud
        {
            Downloads = new BrowserProviderDownloads
            {
                Dir = "/tmp/e2e-downloads",
                ReadAsync = (lease, file, context, token) => throw new InvalidOperationException("file API down"),
            },
        };
        var downloads = DownloadsOf(await WorkerAsync(cloud))!;
        var failed = await Assert.ThrowsAsync<EngineException>(() =>
            downloads.ReadAsync("/tmp/e2e-downloads/guid", "report.txt", None)
        );
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        Assert.Equal(
            "browser provider \"toy-cloud\" could not read download /tmp/e2e-downloads/guid from browser lease-0: file API down",
            failed.Message
        );
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Assert.Equal(
            "CANCELLED",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    downloads.ReadAsync("/tmp/e2e-downloads/guid", "report.txt", cancelled.Token)
                )
            ).Code
        );
    }

    [Fact]
    public async Task Refuses_a_download_before_an_attempt_scoped_worker_has_a_browser()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt)
        {
            Downloads = new BrowserProviderDownloads
            {
                Dir = "/tmp/e2e-downloads",
                ReadAsync = (lease, file, context, token) => Task.FromResult<byte[]>([]),
            },
        };
        var downloads = DownloadsOf(await WorkerAsync(cloud))!;
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            downloads.ReadAsync("/tmp/e2e-downloads/guid", "report.txt", None)
        );
        Assert.Equal("INVALID_STATE", error.Code);
    }

    [Theory]
    [InlineData(BrowserProviderScope.Worker)]
    [InlineData(BrowserProviderScope.Attempt)]
    public async Task Resolves_CDP_credentials_from_the_worker_environment_in_scope(BrowserProviderScope scope)
    {
        var cloud = new ToyCloud(scope)
        {
            OnCdpHeaders = (_, context) =>
                Task.FromResult<IReadOnlyDictionary<string, string>?>(
                    new Dictionary<string, string> { ["Authorization"] = context.Env["WORKER_TOKEN"]! }
                ),
        };
        var dialer = new Dialer();
        var preparation = await PreparedAsync(cloud, 1, dialer);
        Assert.Empty(cloud.CdpHeadersCalls);
        var resource = preparation.Result.Workers![0];
        Assert.DoesNotContain(
            "worker-secret",
            System.Text.Json.JsonSerializer.Serialize(resource.Lease),
            StringComparison.Ordinal
        );

        // What only the worker's process has: the provider reads it where it resolves the credentials.
        var env = new Dictionary<string, string?>(resource.Env) { ["WORKER_TOKEN"] = "worker-secret" };
        var worker = await StartAsync(preparation.Engine, resource with { Env = env });
        await RunAttemptAsync(worker, "with-headers");
        var target = Assert.Single(dialer.Targets);
        Assert.Equal("wss://0.example", target.Endpoint);
        Assert.Equal(new Dictionary<string, string> { ["Authorization"] = "worker-secret" }, target.Headers);
        var (lease, request) = Assert.Single(cloud.CdpHeadersCalls);
        Assert.Equal("lease-0", lease.Id);
        Assert.Equal("worker-secret", request.Env["WORKER_TOKEN"]);
        await DisposeAsync(worker);
        await preparation.DisposeAsync();
    }

    [Fact]
    public async Task Accepts_endpoint_and_handshake_headers_together_from_a_connect_resolver()
    {
        var target = new CdpTarget
        {
            Endpoint = "wss://authenticated.example",
            Headers = new Dictionary<string, string> { ["Authorization"] = "synthetic-token" },
        };
        var dialed = new List<CdpTarget>();
        var engine = WebDefinition.DefineWebEngine(
            new WebEngineOptions { Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult(target) } },
            options => new WebEngineAdapter(options)
            {
                CreatePlaywright = AttemptSession.FakeRemote.Playwright,
                ConnectCdp = (_, connection, _, _) =>
                {
                    dialed.Add(connection);
                    return Task.FromResult(FakeBrowser.Ordinary().Browser);
                },
                RegisterCdpSelectors = (_, _, _) => Task.CompletedTask,
                Clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(),
            }
        );
        var worker = await StartAsync(engine, resource: null);
        await RunAttemptAsync(worker, "a1");
        await DisposeAsync(worker);
        Assert.Same(target, Assert.Single(dialed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Retains_attempt_CDP_credentials_on_reconnect_dedicated_endpoint(bool reconnect)
    {
        var headers = new Dictionary<string, string> { ["Authorization"] = "synthetic-reconnect-token" };
        var cloud = new ToyCloud(BrowserProviderScope.Attempt, reconnect: reconnect)
        {
            OnCdpHeaders = (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(headers),
        };

        // One browser identity: recovery must land on the same persistent context.
        var dialer = new Dialer(_ => FakeBrowser.Persistent("same-browser"));
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        var handle = await OpenedAsync(worker, "a1");
        var session = SessionOf(handle);
        await session.OpenAsync("https://app.test/", None);
        dialer.Browsers[0].Drop();
        Assert.Equal(
            "recovered",
            await WebEngineAdapter.Guard(session, "probe", None, () => Task.FromResult("recovered"))
        );
        var recovered = dialer.Targets[1];
        Assert.Equal(reconnect ? "wss://0.example/reconnect" : "wss://0.example", recovered.Endpoint);
        Assert.Equal(headers, recovered.Headers);
        Assert.Equal(2, cloud.CdpHeadersCalls.Count);
        Assert.Single(cloud.Acquired);
        await session.DisposeAsync();
        await DisposeAsync(worker);
        await preparation.DisposeAsync();
    }

    private static EngineStartOptions Alone(string attemptId) =>
        new()
        {
            AttemptId = attemptId,
            BaseUrl = "http://app.test/",
            ActionTimeout = TimeSpan.FromSeconds(1),
            Env = Runner.Token,
        };

    /// <summary>The downloads a handle riding the worker's shared browser reads.</summary>
    private static LeaseDownloads? DownloadsOf(LeasedBrowsers leases) => leases.Downloads(leases.SharedLease);

    private static async Task<LeasedBrowsers> WorkerAsync(ToyCloud cloud)
    {
        var runner = new LeasedBrowsers(cloud);
        var prepared = await runner.PrepareAsync(Runner.PrepareInfo(1), None);
        var leases = new LeasedBrowsers(cloud);
        var env = new Dictionary<string, string?>(Runner.Widen(prepared.Env)) { ["BROWSER_TOKEN"] = "t" };
        leases.Init(Runner.InitInfo(0, env));
        return leases;
    }
}
