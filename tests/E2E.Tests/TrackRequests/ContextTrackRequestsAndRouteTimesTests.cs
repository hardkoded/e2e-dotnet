// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Routes;

namespace E2E.Tests.TrackRequests;

/// <summary>
/// Upstream's <c>describe.each(BROWSERS)('context.trackRequests and route times on %s')</c> in
/// <c>track-requests.test.ts</c>. This class holds the <c>route times</c> tests; the port has no <c>trackRequests</c> yet.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ContextTrackRequestsAndRouteTimesTests
{
    [Fact]
    public Task Partial_Supports_context_route_with_times_to_handle_only_the_first_N_matching_requests() =>
        BrowserRouteAndWaitForResponseDecisionsTests.WithRoutesAsync(async routes =>
        {
            // `{ times: 1.5 }` has no C# form: Times is an int.
            var zero = await Assert.ThrowsAsync<TestException>(() =>
                routes.Browser.RouteAsync(
                    "**/api/echo",
                    r => r.FulfillAsync(new RouteFulfillResponse { Body = "x" }),
                    new E2E.RouteOptions { Times = 0 }
                )
            );
            Assert.Equal("INVALID_ARGUMENT", zero.Code);

            await routes.Browser.RouteAsync(
                "**/api/echo",
                route => route.FulfillAsync(new RouteFulfillResponse { Body = "mocked" }),
                new E2E.RouteOptions { Times = 2 }
            );

            var replies = new[]
            {
                await routes.FetchTextAsync("/api/echo"),
                await routes.FetchTextAsync("/api/echo"),
                await routes.FetchTextAsync("/api/echo"),
            };
            Assert.Equal(["mocked", "mocked", "network:/api/echo"], replies);
            Assert.Equal(1, routes.Site.HitsOf("/api/echo"));
        });

    [Fact]
    public Task Preserves_latched_handler_errors_when_a_times_1_route_throws_or_fails_to_decide() =>
        BrowserRouteAndWaitForResponseDecisionsTests.WithRoutesAsync(async routes =>
        {
            await routes.Browser.RouteAsync(
                "**/api/echo",
                _ => throw new InvalidOperationException("one-shot boom"),
                new E2E.RouteOptions { Times = 1 }
            );
            await routes.FetchTextAsync("/api/echo");
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => routes.SettleAsync());
            Assert.Equal("one-shot boom", failure.Message);

            Assert.Equal("network:/api/echo", await routes.FetchTextAsync("/api/echo"));
            Assert.Equal(1, routes.Site.HitsOf("/api/echo"));

            var callNum = 0;
            var secondHandled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await routes.Browser.RouteAsync(
                "**/api/echo*",
                async route =>
                {
                    var current = Interlocked.Increment(ref callNum);
                    if (current == 1)
                    {
                        await secondHandled.Task;
                    }
                    else
                    {
                        secondHandled.TrySetResult();
                    }

                    await route.FulfillAsync(new RouteFulfillResponse { Body = "mocked:" + current });
                },
                new E2E.RouteOptions { Times = 2 }
            );
            var concurrent = await Task.WhenAll(
                routes.FetchTextAsync("/api/echo?first=1"),
                routes.FetchTextAsync("/api/echo?second=2")
            );
            // Task.WhenAll starts both fetches at once, so which request reaches the route first is not fixed: compare unordered.
            Assert.Equal(["mocked:1", "mocked:2"], concurrent.Order(StringComparer.Ordinal));
            Assert.Equal("network:/api/echo", await routes.FetchTextAsync("/api/echo?third=3"));
            Assert.Equal(2, routes.Site.HitsOf("/api/echo"));
            Assert.Null(await routes.ReportedFailureAsync());
        });
}
