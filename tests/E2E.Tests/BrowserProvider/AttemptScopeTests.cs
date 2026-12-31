// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.BrowserProvider.WebProviderHarness;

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
        var preparation = await PreparedAsync(cloud, 2, dialer);
        Assert.Equal(
            [("run-1", "web", 0, 2, null), ("run-1", "web", 1, 2, (BrowserLease?)null)],
            preparation.Result.Workers!.Select(data => (data.RunId, data.TargetName, data.Slot, data.Slots, data.Lease))
        );
        var none = (await PreparedAsync(cloud, 0, dialer)).Result;
        Assert.Null(none.Workers);
        Assert.Null(none.Dispose);
        var worker = await StartedAsync(preparation);
        Assert.Empty(cloud.Acquired);
        Assert.Empty(dialer.Endpoints);
        await DisposeAsync(worker);
        await preparation.DisposeAsync();
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Leases_a_browser_per_handle_with_an_id_of_its_own_attaches_to_it_and_releases_it_when_the_handle_closes_once()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer();
        var preparation = await PreparedAsync(cloud, 2, dialer);
        var lines = new List<string>();
        var events = new List<string>();
        var worker = await StartedAsync(preparation, 1, lines.Add);

        // No id of the caller's: the engine names the lease's attempt itself.
        var first = await OpenedAsync(worker, onNotice: events.Add);
        var request = Assert.Single(cloud.Acquired);
        Assert.Equal((1, 2, "t"), (request.Slot, request.Slots, request.Env["BROWSER_TOKEN"]));
        var firstId = request.AttemptId;
        Assert.NotNull(firstId);
        Assert.Contains("toy-cloud: starting", events);
        Assert.Empty(lines);
        Assert.Equal(["wss://0.example"], dialer.Endpoints);
        await CloseAsync(first);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
        Assert.Equal(100, Assert.IsType<ToyLease>(cloud.Released[0]).Secret.Length);
        await CloseAsync(first);
        Assert.Single(cloud.Released);

        await OpenedAsync(worker, "attempt-1");
        Assert.Equal("attempt-1", cloud.Acquired[^1].AttemptId);
        Assert.NotEqual(firstId, cloud.Acquired[^1].AttemptId);
        Assert.Equal(["wss://0.example", "wss://1.example"], dialer.Endpoints);
        await DisposeAsync(worker);
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Leases_a_browser_of_its_own_for_a_second_handle_open_beside_the_first()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer();
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        var first = await OpenedAsync(worker, "a1");
        var second = await OpenedAsync(worker, "a2");
        Assert.Equal(["wss://0.example", "wss://1.example"], dialer.Endpoints);
        Assert.NotSame(
            WebEngineAdapter.SurfaceOf(SessionOf(first))!.Context(),
            WebEngineAdapter.SurfaceOf(SessionOf(second))!.Context()
        );
        await CloseAsync(second);
        Assert.Equal(["lease-1"], cloud.ReleasedIds);
        await DisposeAsync(worker);
        Assert.Equal(["lease-1", "lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Trusts_every_lease_to_be_a_fresh_browser_even_one_whose_default_context_id_an_earlier_lease_had()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer(_ => FakeBrowser.Persistent("snapshot-context"));
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        await RunAttemptAsync(worker, "a1");
        await RunAttemptAsync(worker, "a2");
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds);
        await DisposeAsync(worker);
    }

    [Fact]
    public async Task Releases_the_lease_when_the_handle_fails_to_attach()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var dialer = new Dialer { Failure = new PlaywrightException("endpoint refused") };
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        var error = await Assert.ThrowsAsync<EngineException>(() => OpenedAsync(worker, "a1"));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Single(cloud.Acquired);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
        await DisposeAsync(worker);
        Assert.Single(cloud.Released);
    }

    [Fact]
    public async Task Fails_the_open_naming_the_provider_when_the_lease_is_refused_and_has_nothing_to_release()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt, failSlot: 0);
        var dialer = new Dialer();
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        var error = await Assert.ThrowsAsync<EngineException>(() => OpenedAsync(worker, "a1"));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 0",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Empty(dialer.Endpoints);
        await DisposeAsync(worker);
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
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            OpenedAsync(worker, "a1", new CancellationToken(canceled: true))
        );
        Assert.Equal(0, asked);

        using var controller = new CancellationTokenSource();
        var starting = Assert.ThrowsAsync<EngineException>(() => OpenedAsync(worker, "a1", controller.Token));
        await controller.CancelAsync();
        Assert.Equal("CANCELLED", (await starting).Code);
        Assert.Empty(cloud.Released);
        await DisposeAsync(worker);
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
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        using var controller = new CancellationTokenSource();
        var opening = Assert.ThrowsAsync<EngineException>(() => OpenedAsync(worker, "a1", controller.Token));
        await asking.Task;
        if (how == "aborted")
        {
            await controller.CancelAsync();
        }
        else
        {
            await DisposeAsync(worker);
        }

        granted.SetResult();
        var error = await opening;
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal("browser lease from \"toy-cloud\" arrived after the attempt ended", error.Message);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
        Assert.Empty(dialer.Endpoints);
        if (how == "aborted")
        {
            await OpenedAsync(worker, "a2");
            await DisposeAsync(worker);
        }

        Assert.Equal(how == "aborted" ? ["lease-0", "lease-1"] : ["lease-0"], cloud.ReleasedIds);
        Assert.Equal(how == "aborted" ? ["a2"] : [], cloud.Acquired.Skip(1).Select(request => request.AttemptId));
    }

    [Fact]
    public async Task Reports_a_release_that_failed_as_a_cleanup_error_once_and_never_holds_the_lease_again()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt, failRelease: true);
        var dialer = new Dialer();
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        var session = await OpenedAsync(worker, "a1");
        var error = await Assert.ThrowsAsync<EngineException>(() => CloseAsync(session));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" could not release browser lease-0: stop failed",
            error.Message,
            StringComparison.Ordinal
        );
        await CloseAsync(session);
        await DisposeAsync(worker);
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
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);
        var session = await OpenedAsync(worker, "a1");
        await SessionOf(session).OpenAsync("https://app.test/", None);
        dialer.Browsers[0].Drop();
        Assert.Equal(
            "reattached",
            await WebEngineAdapter.Guard(SessionOf(session), "probe", None, () => Task.FromResult("reattached"))
        );
        Assert.Equal(
            ["wss://0.example", reconnect ? "wss://0.example/reconnect" : "wss://0.example"],
            dialer.Endpoints
        );

        // Recovery is the same browser: no second lease.
        Assert.Single(cloud.Acquired);
        await CloseAsync(session);
        await DisposeAsync(worker);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }
}
