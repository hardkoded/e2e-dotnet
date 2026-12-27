// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.BrowserProvider;

/// <summary><c>describe('attempt scope')</c> of upstream <c>browser-provider.test.ts</c>.</summary>
public sealed class AttemptScopeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Leases_nothing_at_prepare_hands_the_workers_their_slots_alone_and_attaches_nothing_at_start()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer();
        var runner = dialer.Engine(cloud);
        var result = await runner.PrepareAsync(Runner.PrepareInfo(2), None);
        Assert.Null(result.Workers);
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse("""{"slots":2,"leases":[]}"""),
                JsonNode.Parse(result.Env[Runner.LeasesVariableIn(result.Env.Keys)])
            )
        );
        Assert.Empty((await runner.PrepareAsync(Runner.PrepareInfo(0), None)).Env);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, Runner.Widen(result.Env)));
        Assert.Empty(cloud.Acquired);
        Assert.Empty(dialer.Endpoints);
        await worker.DisposeAsync();
        await runner.FinishAsync(Runner.FinishInfo(), None);
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Leases_a_browser_per_handle_with_an_id_of_its_own_attaches_to_it_and_releases_it_when_the_handle_closes_once()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 2);
        var worker = dialer.Engine(cloud);
        var lines = new List<string>();
        var events = new List<string>();
        env["BROWSER_TOKEN"] = "t";
        worker.Init(Runner.InitInfo(1, env, lines.Add));

        // No id of the caller's: the engine names the lease's attempt itself.
        var first = await worker.StartAsync(Opened(null, events.Add), None);
        var request = Assert.Single(cloud.Acquired);
        Assert.Equal((1, 2, "t"), (request.Slot, request.Slots, request.Env["BROWSER_TOKEN"]));
        var firstId = request.AttemptId;
        Assert.NotNull(firstId);
        Assert.Contains("toy-cloud: starting", events);
        Assert.Empty(lines);
        Assert.Equal(["wss://0.example"], dialer.Endpoints);
        await first.DisposeAsync();
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
        Assert.Equal(100, Assert.IsType<ToyLease>(cloud.Released[0]).Secret.Length);
        await first.DisposeAsync();
        Assert.Single(cloud.Released);

        await worker.StartAsync(Runner.Attempt("attempt-1"), None);
        Assert.Equal("attempt-1", cloud.Acquired[^1].AttemptId);
        Assert.NotEqual(firstId, cloud.Acquired[^1].AttemptId);
        Assert.Equal(["wss://0.example", "wss://1.example"], dialer.Endpoints);
        await worker.DisposeAsync();
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Leases_a_browser_of_its_own_for_a_second_handle_open_beside_the_first()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var first = await worker.StartAsync(Runner.Attempt("a1"), None);
        var second = await worker.StartAsync(Runner.Attempt("a2"), None);
        Assert.Equal(["wss://0.example", "wss://1.example"], dialer.Endpoints);
        Assert.NotSame(WebEngineAdapter.SurfaceOf(first)!.Context(), WebEngineAdapter.SurfaceOf(second)!.Context());
        await second.DisposeAsync();
        Assert.Equal(["lease-1"], cloud.ReleasedIds);
        await worker.DisposeAsync();
        Assert.Equal(["lease-1", "lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Trusts_every_lease_to_be_a_fresh_browser_even_one_whose_default_context_id_an_earlier_lease_had()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer(_ => FakeBrowser.Persistent("snapshot-context"));
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        await Runner.RunAttemptAsync(worker, "a1");
        await Runner.RunAttemptAsync(worker, "a2");
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds);
        await worker.DisposeAsync();
    }

    [Fact]
    public async Task Releases_the_lease_when_the_handle_fails_to_attach()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer { Failure = new PlaywrightException("endpoint refused") };
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var error = await Assert.ThrowsAsync<EngineException>(() => worker.StartAsync(Runner.Attempt("a1"), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Single(cloud.Acquired);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
        await worker.DisposeAsync();
        Assert.Single(cloud.Released);
    }

    [Fact]
    public async Task Fails_the_open_naming_the_provider_when_the_lease_is_refused_and_has_nothing_to_release()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt, failSlot: 0);
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var error = await Assert.ThrowsAsync<EngineException>(() => worker.StartAsync(Runner.Attempt("a1"), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 0",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Empty(dialer.Endpoints);
        await worker.DisposeAsync();
        Assert.Empty(cloud.Released);
    }

    /// <summary>A start cancelled before it began is a cancellation, as .NET reports one, where upstream's open throws <c>CANCELLED</c>.</summary>
    [Fact]
    public async Task Asks_for_nothing_when_the_open_is_already_cancelled_and_reports_an_aborted_acquire_as_CANCELLED()
    {
        var asked = 0;
        var cloud = new ToyCloud(BrowserProviderScope.Attempt)
        {
            OnAcquire = async (request, token) =>
            {
                asked++;
                var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await using var registration = token.Register(() => aborted.SetResult());
                await aborted.Task;
                throw new InvalidOperationException("aborted by the service client");
            },
        };
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(new ToyCloud(BrowserProviderScope.Attempt), 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            worker.StartAsync(Runner.Attempt("a1"), new CancellationToken(canceled: true))
        );
        Assert.Equal(0, asked);

        using var controller = new CancellationTokenSource();
        var starting = Assert.ThrowsAsync<EngineException>(() =>
            worker.StartAsync(Runner.Attempt("a1"), controller.Token)
        );
        await controller.CancelAsync();
        Assert.Equal("CANCELLED", (await starting).Code);
        Assert.Empty(cloud.Released);
        await worker.DisposeAsync();
    }

    [Theory]
    [InlineData("aborted")]
    [InlineData("disposed")]
    public async Task Gives_back_a_lease_that_arrives_after_the_open_was_cancelled_or_the_worker_disposed_and_never_commits_it(
        string how
    )
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var granted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cloud.OnAcquire = async (request, token) =>
        {
            asking.TrySetResult();
            await granted.Task;
            return await cloud.Grant(request);
        };
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(new ToyCloud(BrowserProviderScope.Attempt), 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        using var controller = new CancellationTokenSource();
        var opening = Assert.ThrowsAsync<EngineException>(() =>
            worker.StartAsync(Runner.Attempt("a1"), controller.Token)
        );
        await asking.Task;
        if (how == "aborted")
        {
            await controller.CancelAsync();
        }
        else
        {
            await worker.DisposeAsync();
        }

        granted.SetResult();
        var error = await opening;
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal("browser lease from \"toy-cloud\" arrived after the attempt ended", error.Message);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
        Assert.Empty(dialer.Endpoints);
        if (how == "aborted")
        {
            await worker.StartAsync(Runner.Attempt("a2"), None);
            await worker.DisposeAsync();
        }

        Assert.Equal(how == "aborted" ? ["lease-0", "lease-1"] : ["lease-0"], cloud.ReleasedIds);
        Assert.Equal(how == "aborted" ? ["a2"] : [], cloud.Acquired.Skip(1).Select(request => request.AttemptId));
    }

    [Fact]
    public async Task Reports_a_release_that_failed_as_a_cleanup_error_once_and_never_holds_the_lease_again()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt, failRelease: true);
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var session = await worker.StartAsync(Runner.Attempt("a1"), None);
        var error = await Assert.ThrowsAsync<EngineException>(() => session.DisposeAsync().AsTask());
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" could not release browser lease-0: stop failed",
            error.Message,
            StringComparison.Ordinal
        );
        await session.DisposeAsync();
        await worker.DisposeAsync();
        Assert.Single(cloud.Released);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reattaches_through_the_leases_reconnectEndpoint_after_the_transport_drops_and_through_cdpEndpoint_without_one(
        bool reconnect
    )
    {
        // One browser identity: recovery must land on the same persistent context.
        var dialer = new Dialer(_ => FakeBrowser.Persistent("same-browser"));
        var cloud = new ToyCloud(BrowserProviderScope.Attempt, reconnect: reconnect);
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var session = await worker.StartAsync(Runner.Attempt("a1"), None);
        await session.OpenAsync("http://app.test/", None);
        dialer.Browsers[0].Drop();
        Assert.Equal(
            "reattached",
            await WebEngineAdapter.Guard(session, "probe", None, () => Task.FromResult("reattached"))
        );
        Assert.Equal(
            ["wss://0.example", reconnect ? "wss://0.example/reconnect" : "wss://0.example"],
            dialer.Endpoints
        );

        // Recovery is the same browser: no second lease.
        Assert.Single(cloud.Acquired);
        await session.DisposeAsync();
        await worker.DisposeAsync();
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }

    private static EngineStartOptions Opened(string? attemptId, Action<string> log) =>
        new()
        {
            AttemptId = attemptId,
            BaseUrl = "http://app.test/",
            ActionTimeout = TimeSpan.FromSeconds(1),
            Log = log,
        };
}
