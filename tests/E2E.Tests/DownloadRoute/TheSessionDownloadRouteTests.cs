// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.DownloadRoute;

/// <summary>
/// The session's download route (upstream's <c>createDownloadRoute</c>, <c>engine/session-routes.ts</c>). Upstream has no <c>it</c>
/// for it, so these tests are the port's own, over the port's <see cref="E2E.DownloadRoute"/> built directly.
/// </summary>
public sealed class TheSessionDownloadRouteTests
{
    private static EngineDownload Download(string name) => new("/tmp/" + name, name);

    [Fact]
    public async Task Holds_downloads_until_a_sink_is_routed_then_writes_them_in_arrival_order_and_sends_later_ones_straight_through()
    {
        var route = new E2E.DownloadRoute(_ => { });
        await route.Push(Download("a"));
        await route.Push(Download("b"));
        var kept = new List<string>();
        route.Route(download =>
        {
            kept.Add(download.SuggestedFilename);
            return Task.CompletedTask;
        });
        await route.Push(Download("c"));
        await route.SettledAsync();

        Assert.Equal(["a", "b", "c"], kept);
    }

    [Fact]
    public async Task Holds_no_more_than_fifty_downloads_while_no_sink_takes_them()
    {
        var route = new E2E.DownloadRoute(_ => { });
        for (var index = 0; index < 60; index++)
        {
            await route.Push(Download(index.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        var kept = 0;
        route.Route(_ =>
        {
            kept++;
            return Task.CompletedTask;
        });
        await route.SettledAsync();

        Assert.Equal(E2E.DownloadRoute.MaxWaitingDownloads, kept);
    }

    [Fact]
    public async Task Reports_a_waiting_download_that_failed_when_it_settles_and_keeps_the_ones_after_it()
    {
        var failures = new List<Exception>();
        var route = new E2E.DownloadRoute(failures.Add);
        await route.Push(Download("bad"));
        await route.Push(Download("good"));
        var kept = new List<string>();
        route.Route(download =>
            download.SuggestedFilename == "bad"
                ? Task.FromException(new IOException("disk full"))
                : Task.Run(() => kept.Add(download.SuggestedFilename))
        );
        await route.SettledAsync();

        Assert.Equal(["good"], kept);
        Assert.Equal("disk full", Assert.Single(failures).Message);
    }

    [Fact]
    public async Task Fails_the_push_of_a_download_written_after_the_sink_is_routed_instead_of_reporting_it_at_settle()
    {
        var failures = new List<Exception>();
        var route = new E2E.DownloadRoute(failures.Add);
        route.Route(_ => Task.FromException(new IOException("disk full")));

        await Assert.ThrowsAsync<IOException>(() => route.Push(Download("a")));
        await route.SettledAsync();

        Assert.Empty(failures);
    }
}
