// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;

namespace E2E.NUnit.Tests.TrackRequests;

/// <summary>
/// <c>test.describe('trackRequests')</c> of upstream's <c>apps/testbed/tests/track-requests.e2e.ts</c>, against the playground's
/// <c>/network</c> page. The class carries the <c>network</c> category (upstream's <c>tags: ['network']</c>).
/// </summary>
[Category("network")]
public sealed class TrackRequestsTests : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    // Upstream's beforeEach. NUnit runs the base class's SetUp (which starts the session) before this one.
    [SetUp]
    public async Task OpenNetwork()
    {
        await Screen.NavigateAsync("/network");
    }

    private sealed record User(string Name);

    [Test]
    public async Task Tracks_requests_after_the_action_and_retains_bodies_across_navigation()
    {
        var users = await WebContext.TrackRequestsAsync("**/api/users");
        var missing = await WebContext.TrackRequestsAsync("**/api/missing");

        await Screen.GetByRole("button", "Load users").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Network state")).ToHaveTextAsync("loaded 3");

        var entry = await users.WaitForAsync();
        Assert.That(entry.State, Is.EqualTo(TrackedRequestState.Responded));
        Assert.That(entry.Response?.Ok, Is.True);

        await Screen.NavigateAsync("/");
        Assert.That(
            await entry.Response!.JsonAsync<User[]>(),
            Is.EqualTo(new User[] { new("Ada"), new("Grace"), new("Margaret") })
        );

        Assert.That(users.Count, Is.EqualTo(1));
        Assert.That(missing.Count, Is.Zero);
    }

    [Test]
    public async Task Stops_recording_on_await_using_disposal_and_pairs_with_route_times()
    {
        await WebContext.RouteAsync(
            "**/api/users",
            route =>
                route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Status = 200,
                        ContentType = "application/json",
                        Body = """[{"name":"Mocked"}]""",
                    }
                ),
            new RouteOptions { Times = 1 }
        );

        var allUsers = await WebContext.TrackRequestsAsync("**/api/users");
        RequestTracker? scopedRef;
        await using (var scoped = await WebContext.TrackRequestsAsync("**/api/users"))
        {
            scopedRef = scoped;
            await Screen.GetByRole("button", "Load users").TapAsync();
            await Expect.That(Screen.GetByText("Mocked")).ToBeVisibleAsync();
            await Expect.Poll(() => scoped.Count).ToBeAsync(1);
        }

        await Screen.GetByRole("button", "Load users").TapAsync();
        await Expect.That(Screen.GetByText("Grace")).ToBeVisibleAsync();
        await Expect.Poll(() => allUsers.Count).ToBeAsync(2);
        Assert.That(scopedRef.Count, Is.EqualTo(1));

        var first = await allUsers.WaitForAsync();
        var second = await allUsers.WaitForAsync();
        Assert.That(await first.Response!.JsonAsync<User[]>(), Is.EqualTo(new User[] { new("Mocked") }));
        Assert.That(await second.Response!.JsonAsync<User[]>(), Has.Length.EqualTo(3));
    }

    [Test]
    public async Task Interrupts_an_in_flight_waitFor_immediately_when_a_registration_filter_throws()
    {
        var calls = 0;
        var tracker = await WebContext.TrackRequestsAsync(req =>
        {
            if (!req.Url.Contains("/api/users", StringComparison.Ordinal))
            {
                return false;
            }

            calls += 1;
            if (calls == 1)
            {
                throw new InvalidOperationException("mid-wait filter boom");
            }

            return true;
        });

        var started = Stopwatch.StartNew();
        var waiting = tracker.WaitForAsync(new TrackedRequestWaitOptions { Timeout = TimeSpan.FromSeconds(5) });
        await Screen.GetByRole("button", "Load users").TapAsync();
        var error = await Assert.CatchAsync<Exception>(async () => await waiting);
        Assert.That(error!.Message, Does.Contain("trackRequests predicate failed: mid-wait filter boom"));
        Assert.That(started.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }
}
