// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.Routes;
using static E2E.Tests.BrowserInfo.BrowserInfoHarness;

namespace E2E.Tests.TrackRequests;

/// <summary>
/// Upstream's <c>describe.each(BROWSERS)('context.trackRequests and route times on %s')</c> in
/// <c>track-requests.test.ts</c>. Firefox rows exist where Playwright's build is installed. Upstream's
/// <c>latches an async filter predicate as INVALID_ARGUMENT</c> has no C# form: the filter is a <c>Func&lt;WebRequest, bool&gt;</c>,
/// so an async one does not compile.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ContextTrackRequestsAndRouteTimesTests
{
    /// <summary>Upstream's <c>BROWSERS</c>: Chromium, and Firefox where Playwright's build is installed, so a missing one has no row to pass.</summary>
    public static TheoryData<BrowserName> Browsers { get; } = InstalledBrowsers();

    private static TheoryData<BrowserName> InstalledBrowsers()
    {
        using var playwright = Microsoft.Playwright.Playwright.CreateAsync().GetAwaiter().GetResult();
        var browsers = new TheoryData<BrowserName> { BrowserName.Chromium };
        if (File.Exists(playwright.Firefox.ExecutablePath))
        {
            browsers.Add(BrowserName.Firefox);
        }

        return browsers;
    }

    [Fact]
    public Task Partial_Supports_context_route_with_times_to_handle_only_the_first_N_matching_requests() =>
        BrowserRouteAndWaitForResponseDecisionsTests.WithRoutesAsync(async routes =>
        {
            // `{ times: 1.5 }` has no C# form: Times is an int.
            var zero = await Assert.ThrowsAsync<TestException>(() =>
                routes.Context.RouteAsync(
                    "**/api/echo",
                    r => r.FulfillAsync(new RouteFulfillResponse { Body = "x" }),
                    new E2E.RouteOptions { Times = 0 }
                )
            );
            Assert.Equal("INVALID_ARGUMENT", zero.Code);

            await routes.Context.RouteAsync(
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
            await routes.Context.RouteAsync(
                "**/api/echo",
                _ => throw new InvalidOperationException("one-shot boom"),
                new E2E.RouteOptions { Times = 1 }
            );
            await routes.FetchTextAsync("/api/echo");
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => routes.FlushAsync());
            Assert.Equal("one-shot boom", failure.Message);

            Assert.Equal("network:/api/echo", await routes.FetchTextAsync("/api/echo"));
            Assert.Equal(1, routes.Site.HitsOf("/api/echo"));

            var callNum = 0;
            var secondHandled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await routes.Context.RouteAsync(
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
            // One in-page Promise.all, as upstream's, so the first request is the first to reach the route.
            var concurrent = await routes.Context.EvaluateAsync<string[]>(
                """
                () => Promise.all([
                  fetch('/api/echo?first=1').then((r) => r.text()),
                  fetch('/api/echo?second=2').then((r) => r.text()),
                ])
                """
            );
            Assert.Equal(["mocked:1", "mocked:2"], concurrent!);
            Assert.Equal("network:/api/echo", await routes.FetchTextAsync("/api/echo?third=3"));
            Assert.Equal(2, routes.Site.HitsOf("/api/echo"));
            Assert.Null(await routes.ReportedFailureAsync());
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Waits_after_the_action_completes_and_exposes_request_response_metadata_and_bodies(BrowserName name) =>
        WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            await using var orders = await t.Context.TrackRequestsAsync(
                new RouteMatcher { Method = "POST", Url = "**/api/orders*" }
            );

            await t.RunAsync(
                """
                async () => {
                  await fetch('/api/orders?seq=1', {
                    method: 'POST',
                    headers: { 'content-type': 'application/json', 'x-custom': 'yes' },
                    body: JSON.stringify({ sku: 'A-1', qty: 2 }),
                  });
                }
                """
            );

            var entry = await orders.WaitForAsync();
            Assert.Equal("POST", entry.Method);
            Assert.Equal(t.Url("/api/orders?seq=1"), entry.Url);
            Assert.Equal("yes", entry.Headers["x-custom"]);
            Assert.Equal("""{"sku":"A-1","qty":2}""", entry.PostData);
            Assert.Equal("fetch", entry.ResourceType);
            Assert.NotEqual(default, entry.StartedAt);
            Assert.True(entry.Duration >= TimeSpan.Zero);
            Assert.Equal(TrackedRequestState.Responded, entry.State);
            Assert.Null(entry.Error);
            Assert.Equal(201, entry.Response?.Status);
            Assert.True(entry.Response?.Ok);
            Assert.Equal(new Order("POST", "1", """{"sku":"A-1","qty":2}"""), await entry.Response!.JsonAsync<Order>());
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Advances_a_cursor_across_sequential_and_concurrent_waitFor_calls_and_resets_on_clear(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var tracker = await t.Context.TrackRequestsAsync("**/api/orders*");

            await t.RunAsync("async () => { await fetch('/api/orders?seq=1'); await fetch('/api/orders?seq=2'); }");

            Assert.Equal(2, tracker.Count);
            Assert.Equal(t.Url("/api/orders?seq=1"), tracker.First()?.Url);
            Assert.Equal(t.Url("/api/orders?seq=2"), tracker.Last()?.Url);
            Assert.Equal(t.Url("/api/orders?seq=1"), tracker.At(0)?.Url);
            Assert.Equal(t.Url("/api/orders?seq=2"), tracker.At(-1)?.Url);
            Assert.Null(tracker.At(5));

            var snapshot = tracker.Requests();
            Assert.Equal(2, snapshot.Count);

            var first = await tracker.WaitForAsync();
            var second = await tracker.WaitForAsync();
            Assert.Equal(t.Url("/api/orders?seq=1"), first.Url);
            Assert.Equal(t.Url("/api/orders?seq=2"), second.Url);

            var waitingThird = tracker.WaitForAsync();
            var waitingFourth = tracker.WaitForAsync();
            await t.RunAsync("async () => { await fetch('/api/orders?seq=3'); await fetch('/api/orders?seq=4'); }");
            Assert.Equal(t.Url("/api/orders?seq=3"), (await waitingThird).Url);
            Assert.Equal(t.Url("/api/orders?seq=4"), (await waitingFourth).Url);

            tracker.Clear();
            Assert.Equal(0, tracker.Count);
            Assert.Empty(tracker.Requests());
            Assert.Null(tracker.First());

            await t.RunAsync("async () => { await fetch('/api/orders?seq=5'); }");
            var fifth = await tracker.WaitForAsync();
            Assert.Equal(t.Url("/api/orders?seq=5"), fifth.Url);
            Assert.Equal(1, tracker.Count);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Supports_RegExp_omitted_pattern_sync_filter_predicates_and_async_waitFor_predicates(BrowserName name) =>
        WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var all = await t.Context.TrackRequestsAsync();
            var regex = await t.Context.TrackRequestsAsync(new Regex(@"/api/orders\?seq=2$"));
            var filtered = await t.Context.TrackRequestsAsync(req =>
                req.Method == "POST" && req.PostData?.Contains("target", StringComparison.Ordinal) == true
            );

            await t.RunAsync(
                """
                async () => {
                  await fetch('/api/orders?seq=1', { method: 'POST', body: 'other' });
                  await fetch('/api/orders?seq=2', { method: 'POST', body: 'target-payload' });
                }
                """
            );

            await PollAsync(() => regex.Count, 1);
            await PollAsync(() => filtered.Count, 1);
            Assert.True(all.Count >= 2);

            var matched = await all.WaitForAsync(async entry =>
            {
                if (!entry.Url.Contains("/api/orders", StringComparison.Ordinal))
                {
                    return false;
                }

                var body = entry.Response is { } response ? await response.JsonAsync<Order>() : null;
                return body?.Seq == "2";
            });
            Assert.Equal(t.Url("/api/orders?seq=2"), matched.Url);

            var predicateSteps = t.Steps()
                .Where(s => s.Api is "context.trackRequests" or "context.trackRequests.waitFor")
                .ToList();
            Assert.Contains(predicateSteps, s => s.Label == "predicate");
            Assert.All(predicateSteps, s => Assert.DoesNotContain("target", s.Label, StringComparison.Ordinal));

            var boom = new TestException("ASSERTION_FAILED", "custom predicate error");
            await t.RunAsync("async () => { await fetch('/api/orders?seq=3'); }");
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                all.WaitForAsync((Func<TrackedRequest, bool>)(_ => throw boom))
            );
            Assert.Same(boom, failure);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Supports_stage_request_vs_default_stage_settled(BrowserName name) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var sent = await t.Context.TrackRequestsAsync("**/api/held");
            var settled = await t.Context.TrackRequestsAsync("**/api/held");

            await t.RunAsync("() => { void fetch('/api/held').then((r) => r.text()).catch(() => undefined); }");

            var pending = await sent.WaitForAsync(
                new TrackedRequestWaitOptions { Stage = TrackedRequestStage.Request }
            );
            Assert.Equal(TrackedRequestState.Pending, pending.State);
            Assert.Null(pending.Response);
            Assert.Null(pending.Duration);

            var waitingSettled = settled.WaitForAsync();
            // A deliberate negative wait: the settled wait must stay pending while the server holds the response.
            await Task.Delay(80);
            Assert.Equal(TrackedRequestState.Pending, settled.First()?.State);
            await t.Site.ReleaseHeldAsync();

            var done = await waitingSettled;
            Assert.Equal(TrackedRequestState.Responded, done.State);
            Assert.Equal(200, done.Response?.Status);
            Assert.True((await done.Response!.JsonAsync<Released>())!.Value);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Eagerly_buffers_bounded_response_bodies_across_navigation_and_handles_empty_redirect_cut_and_prefetched_responses(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var orders = await t.Context.TrackRequestsAsync("**/api/orders*");
            var specials = await t.Context.TrackRequestsAsync("**/api/{empty,no-content,redirect,cut,prefetched}");

            await t.RunAsync(
                """
                async () => {
                  await (await fetch('/api/orders?seq=nav', { method: 'POST', body: 'hello' })).text();
                  await (await fetch('/api/empty')).text();
                  await (await fetch('/api/no-content')).text();
                  await (await fetch('/api/redirect')).text();
                  await fetch('/api/cut').then((r) => r.text()).catch(() => undefined);
                  const link = document.createElement('link');
                  link.rel = 'prefetch';
                  link.href = '/api/prefetched';
                  document.head.append(link);
                }
                """
            );

            var orderEntry = await orders.WaitForAsync();
            await PollAsync(() => specials.Requests().Count(r => r.State != TrackedRequestState.Pending), 5);
            await t.GotoAsync("/other");

            Assert.Equal(new Order("POST", "nav", "hello"), await orderEntry.Response!.JsonAsync<Order>());

            var empty = Ending(specials, "/api/empty");
            var noContent = Ending(specials, "/api/no-content");
            var redirect = Ending(specials, "/api/redirect");
            var cut = Ending(specials, "/api/cut");
            var prefetched = Ending(specials, "/api/prefetched");

            Assert.Equal("", await empty.Response!.TextAsync());
            Assert.Equal("", await noContent.Response!.TextAsync());
            var redirected = await Assert.ThrowsAsync<TestException>(() => redirect.Response!.TextAsync());
            Assert.Equal("ACTION_FAILED", redirected.Code);
            var severed = await Assert.ThrowsAsync<TestException>(() => cut.Response!.TextAsync());
            Assert.Equal("ACTION_FAILED", severed.Code);
            Assert.Equal("B", (await prefetched.Response!.JsonAsync<Dictionary<string, string>>())!["sku"]);

            await t.GotoAsync("/");
            var unbuffered = await t.Context.TrackRequestsAsync(
                "**/api/orders*",
                new TrackRequestsOptions { CaptureBodies = false }
            );
            await t.RunAsync("async () => { await (await fetch('/api/orders?seq=live')).text(); }");
            var liveEntry = await unbuffered.WaitForAsync();
            Assert.Equal("live", (await liveEntry.Response!.JsonAsync<Order>())!.Seq);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Records_cancelled_requests_static_assets_404s_and_route_fulfilled_aborted_requests(BrowserName name) =>
        WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var cancelled = await t.Context.TrackRequestsAsync("**/api/held");
            var missing = await t.Context.TrackRequestsAsync("**/api/missing");
            var image = await t.Context.TrackRequestsAsync("**/logo.png");
            var mocked = await t.Context.TrackRequestsAsync("**/api/mocked");
            var aborted = await t.Context.TrackRequestsAsync("**/api/aborted");

            await t.Context.RouteAsync("**/api/mocked", route =>
                route.FulfillAsync(new RouteFulfillResponse { Status = 202, Json = new { mocked = true } })
            );
            await t.Context.RouteAsync("**/api/aborted", route => route.AbortAsync());

            await t.RunAsync(
                """
                async () => {
                  const img = document.createElement('img');
                  const loaded = new Promise((resolve) => {
                    img.addEventListener('load', () => resolve(), { once: true });
                    img.addEventListener('error', () => resolve(), { once: true });
                  });
                  img.src = '/logo.png';
                  document.body.append(img);
                  await loaded;
                  await (await fetch('/api/missing')).text();
                  await (await fetch('/api/mocked')).text();
                  await fetch('/api/aborted').catch(() => undefined);
                  const controller = new AbortController();
                  const pending = fetch('/api/held', { signal: controller.signal }).catch(() => undefined);
                  setTimeout(() => controller.abort(), 40);
                  await pending;
                }
                """
            );

            var cancelledEntry = await cancelled.WaitForAsync();
            Assert.Equal(TrackedRequestState.Failed, cancelledEntry.State);
            Assert.NotNull(cancelledEntry.Error);
            Assert.True(cancelledEntry.Duration > TimeSpan.Zero);

            var missingEntry = await missing.WaitForAsync();
            Assert.Equal(TrackedRequestState.Responded, missingEntry.State);
            Assert.Equal(404, missingEntry.Response?.Status);

            var imgEntry = await image.WaitForAsync();
            Assert.Equal(TrackedRequestState.Responded, imgEntry.State);
            Assert.Equal("image", imgEntry.ResourceType);
            Assert.Equal(200, imgEntry.Response?.Status);

            var mockEntry = await mocked.WaitForAsync();
            Assert.Equal(TrackedRequestState.Responded, mockEntry.State);
            Assert.Equal(202, mockEntry.Response?.Status);
            Assert.Equal("""{"mocked":true}""", await mockEntry.Response!.TextAsync());

            var abortEntry = await aborted.WaitForAsync();
            Assert.Equal(TrackedRequestState.Failed, abortEntry.State);
            Assert.NotNull(abortEntry.Error);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Fails_a_request_whose_tab_closes_before_its_response_so_a_stopped_tracker_still_settles_it(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var tracker = await t.Context.TrackRequestsAsync("**/api/held");
            var tab = await t.OpenTabAsync();
            await t.GotoAsync("/");
            await t.RunAsync("() => { void fetch('/api/held').catch(() => undefined); }");
            await PollAsync(() => string.Join(',', tracker.Requests().Select(e => e.State)), "Pending");

            await tracker.StopAsync();
            await t.CloseTabAsync(tab);
            var entry = await tracker.WaitForAsync();
            Assert.Equal(TrackedRequestState.Failed, entry.State);
            Assert.NotNull(entry.Error);
            Assert.True(entry.Duration >= TimeSpan.Zero);
        });

    [Fact]
    public Task Fails_pending_page_and_child_frame_requests_that_a_navigation_cancels() =>
        WithTrackingAsync(BrowserName.Chromium, async t =>
        {
            await t.GotoAsync("/");
            var tracker = await t.Context.TrackRequestsAsync("**/api/held");
            await t.RunAsync(
                """
                async () => {
                  void fetch('/api/held').catch(() => undefined);
                  const frame = document.createElement('iframe');
                  frame.src = '/other';
                  const loaded = new Promise((resolve) => frame.addEventListener('load', resolve, { once: true }));
                  document.body.append(frame);
                  await loaded;
                  void frame.contentWindow?.fetch('/api/held').catch(() => undefined);
                }
                """
            );
            await PollAsync(() => tracker.Requests().Count(entry => entry.State == TrackedRequestState.Pending), 2);

            await t.GotoAsync("/other");
            await PollAsync(
                () => string.Join(",", tracker.Requests().Select(entry => $"{entry.State}:{entry.Error}")),
                "Failed:net::ERR_ABORTED,Failed:net::ERR_ABORTED"
            );
        });

    [Fact]
    public Task Reports_a_request_the_Content_Security_Policy_blocked_as_failed_with_error_csp() =>
        WithTrackingAsync(BrowserName.Chromium, async t =>
        {
            var pixels = await t.Context.TrackRequestsAsync("**/pixel.png");
            await t.GotoAsync("/csp");
            var entry = await pixels.WaitForAsync();
            Assert.Equal((TrackedRequestState.Failed, "csp"), (entry.State, entry.Error));
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Records_requests_from_a_cross_origin_frame_and_a_dedicated_worker(BrowserName name) =>
        WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var tracker = await t.Context.TrackRequestsAsync("**/api/orders*");
            var frameOrigin = t.Site.Origin.Replace("127.0.0.1", "localhost", StringComparison.Ordinal);
            await t.Context.EvaluateAsync<object>(
                """
                async ([frameUrl, api]) => {
                  const frame = document.createElement('iframe');
                  frame.src = `${frameUrl}/frame?api=${encodeURIComponent(api)}`;
                  document.body.append(frame);
                  const source = `fetch(${JSON.stringify(`${api}?seq=worker`)}).then(() => postMessage('done'))`;
                  const dedicated = new Worker(URL.createObjectURL(new Blob([source], { type: 'text/javascript' })));
                  await new Promise((resolve) => dedicated.addEventListener('message', resolve, { once: true }));
                  return null;
                }
                """,
                new[] { frameOrigin, t.Url("/api/orders") }
            );
            await PollAsync(
                () => string.Join(' ', tracker.Requests().Select(e => e.Url).Order(StringComparer.Ordinal)),
                t.Url("/api/orders?seq=frame") + " " + t.Url("/api/orders?seq=worker")
            );
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Ignores_service_worker_internal_fetches(BrowserName name) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/pwa");
            await t.RunAsync("async () => { await window.controlled; }");
            var tracker = await t.Context.TrackRequestsAsync("**/api/orders*");

            await t.RunAsync("async () => { await fetch('/api/orders?seq=sw'); }");

            var entry = await tracker.WaitForAsync();
            Assert.Equal("worker", entry.Response?.Headers["x-via"]);
            Assert.Equal(1, tracker.Count);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Counts_calls_for_expect_poll_and_keeps_request_secrets_out_of_wait_diagnostics(BrowserName name) =>
        WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var analytics = await t.Context.TrackRequestsAsync("**/api/analytics");
            var orders = await t.Context.TrackRequestsAsync("**/api/orders*");

            await t.RunAsync(
                """
                async () => {
                  await fetch('/api/orders?seq=a', {
                    method: 'POST',
                    headers: { authorization: 'Bearer super-secret-token' },
                    body: JSON.stringify({ secretField: 'never-print-body' }),
                  });
                  await fetch('/api/orders?seq=b');
                }
                """
            );
            await PollAsync(() => orders.Count, 2);
            Assert.Equal(0, analytics.Count);

            await orders.WaitForAsync();
            await orders.WaitForAsync();
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                orders.WaitForAsync(new TrackedRequestWaitOptions { Timeout = TimeSpan.FromMilliseconds(200) })
            );
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Contains("/api/orders?…", failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("seq=a", failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("super-secret-token", failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("never-print-body", failure.Message, StringComparison.Ordinal);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Works_before_first_navigation_across_restart_clearState_across_tabs_and_stops_cleanly_with_stop_await_using(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            var docs = await t.Context.TrackRequestsAsync("**/other");
            await t.GotoAsync("/other");
            await PollAsync(() => docs.Count, 1);

            var orders = await t.Context.TrackRequestsAsync("**/api/orders*");
            await t.Engine.RestartAsync(CancellationToken.None);
            await t.GotoAsync("/");
            await t.RunAsync("() => fetch('/api/orders?seq=after-restart').then((r) => r.text())");
            await PollAsync(() => orders.Count, 1);

            await t.Engine.ClearStateAsync(CancellationToken.None);
            await t.GotoAsync("/");
            await t.RunAsync("() => fetch('/api/orders?seq=after-reset').then((r) => r.text())");
            await PollAsync(() => orders.Count, 2);

            var secondTab = await t.OpenTabAsync();
            await t.GotoAsync("/");
            await t.RunAsync("() => fetch('/api/orders?seq=tab2').then((r) => r.text())");
            await PollAsync(() => orders.Count, 3);
            await t.CloseTabAsync(secondTab);

            await orders.StopAsync();
            await orders.StopAsync();
            await t.RunAsync("() => fetch('/api/orders?seq=after-stop').then((r) => r.text())");
            Assert.Equal(3, orders.Count);

            Assert.Contains("after-restart", (await orders.WaitForAsync()).Url, StringComparison.Ordinal);
            Assert.Contains("after-reset", (await orders.WaitForAsync()).Url, StringComparison.Ordinal);
            Assert.Contains("tab2", (await orders.WaitForAsync()).Url, StringComparison.Ordinal);
            var stopWait = Stopwatch.StartNew();
            var stopped = await Assert.ThrowsAsync<TestException>(() =>
                orders.WaitForAsync(new TrackedRequestWaitOptions { Timeout = TimeSpan.FromMilliseconds(1_500) })
            );
            Assert.Equal("ACTION_FAILED", stopped.Code);
            Assert.True(stopWait.ElapsedMilliseconds < 500);

            E2E.RequestTracker? scopedRef;
            await using (var scoped = await t.Context.TrackRequestsAsync("**/api/orders*"))
            {
                scopedRef = scoped;
                await t.RunAsync("() => fetch('/api/orders?seq=in-scope').then((r) => r.text())");
                await PollAsync(() => scoped.Count, 1);
            }

            await t.RunAsync("() => fetch('/api/orders?seq=after-using').then((r) => r.text())");
            Assert.Equal(1, scopedRef.Count);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Shows_the_body_and_cookie_a_routed_request_sent_in_waitForRequest_and_the_tracked_request(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            await t.RunAsync("() => { document.cookie = 'lang=en; path=/'; }");
            var tracker = await t.Context.TrackRequestsAsync("**/api/orders*");
            await t.Context.RouteAsync("**/api/orders*", route =>
                route.ContinueAsync(new RouteContinueOverrides { PostData = "final" })
            );
            var waitingRequest = t.Context.WaitForRequestAsync("**/api/orders*");
            var waitingResponse = t.Context.WaitForResponseAsync("**/api/orders*");
            await t.RunAsync(
                "() => fetch('/api/orders?seq=continued', { method: 'POST', body: 'draft' }).then(() => null)"
            );
            var request = await waitingRequest;
            var response = await waitingResponse;
            var tracked = await tracker.WaitForAsync();
            Assert.Equal(("final", "final", "final"), (request.PostData, response.Request.PostData, tracked.PostData));
            Assert.Equal(("lang=en", "lang=en"), (request.Headers["cookie"], tracked.Headers["cookie"]));
            Assert.Equal("final", (await response.JsonAsync<Order>())!.Received);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Does_not_let_a_timed_out_predicate_consume_entries_invalidates_pre_clear_predicates_lets_pending_entries_settle_after_stop_and_labels_throwing_filter_predicates(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var tracker = await t.Context.TrackRequestsAsync("**/api/orders*");
            await t.RunAsync("async () => { await (await fetch('/api/orders?seq=late')).text(); }");

            var latePredicate = Signal();
            var latePredicateDone = Signal();
            var late = await Assert.ThrowsAsync<TestException>(() =>
                tracker.WaitForAsync(
                    async _ =>
                    {
                        await latePredicate.Task;
                        latePredicateDone.TrySetResult();
                        return true;
                    },
                    new TrackedRequestWaitOptions { Timeout = TimeSpan.FromMilliseconds(100) }
                )
            );
            Assert.Equal("ACTION_FAILED", late.Code);
            latePredicate.TrySetResult();
            await latePredicateDone.Task;
            await Task.Yield();
            var next = await tracker.WaitForAsync(
                new TrackedRequestWaitOptions { Timeout = TimeSpan.FromMilliseconds(500) }
            );
            Assert.Contains("seq=late", next.Url, StringComparison.Ordinal);

            tracker.Clear();
            await t.RunAsync("async () => { await (await fetch('/api/orders?seq=before-clear')).text(); }");
            var firstSeen = Signal();
            var firstReleased = Signal();
            var waitAfterClear = tracker.WaitForAsync(async entry =>
            {
                if (entry.Url.Contains("before-clear", StringComparison.Ordinal))
                {
                    firstSeen.TrySetResult();
                    await firstReleased.Task;
                    return true;
                }

                return entry.Url.Contains("after-clear", StringComparison.Ordinal);
            });
            await firstSeen.Task;
            tracker.Clear();
            await t.RunAsync("async () => { await (await fetch('/api/orders?seq=after-clear')).text(); }");
            firstReleased.TrySetResult();
            Assert.Contains("seq=after-clear", (await waitAfterClear).Url, StringComparison.Ordinal);

            var heldTracker = await t.Context.TrackRequestsAsync("**/api/held*");
            var oldHeld = t.Context.EvaluateAsync<string>("() => fetch('/api/held?old=1').then((r) => r.text())");
            await PollAsync(() => heldTracker.Count, 1);
            heldTracker.Clear();
            await t.RunAsync("() => { void fetch('/api/held?new=1').then((r) => r.text()).catch(() => undefined); }");
            await PollAsync(() => heldTracker.Count, 1);
            var waitSettled = heldTracker.WaitForAsync(
                new TrackedRequestWaitOptions { Timeout = TimeSpan.FromMilliseconds(1_500) }
            );
            await heldTracker.StopAsync();
            await t.Site.ReleaseOldestAsync("\"old\"");
            await oldHeld;
            await t.Site.ReleaseHeldAsync();
            var settledEntry = await waitSettled;
            Assert.Contains("new=1", settledEntry.Url, StringComparison.Ordinal);
            Assert.Equal(TrackedRequestState.Responded, settledEntry.State);
            Assert.Equal(200, settledEntry.Response?.Status);

            var hangingTracker = await t.Context.TrackRequestsAsync("**/api/orders*");
            await t.RunAsync("async () => { await (await fetch('/api/orders?seq=pre-clear-hang')).text(); }");
            var hangStarted = Signal();
            var hangReleased = Signal();
            var hangWait = hangingTracker.WaitForAsync(
                async _ =>
                {
                    hangStarted.TrySetResult();
                    await hangReleased.Task;
                    return false;
                },
                new TrackedRequestWaitOptions { Timeout = TimeSpan.FromMilliseconds(1_500) }
            );
            await hangStarted.Task;
            var hangStop = Stopwatch.StartNew();
            hangingTracker.Clear();
            await hangingTracker.StopAsync();
            var hung = await Assert.ThrowsAsync<TestException>(() => hangWait);
            Assert.Equal("ACTION_FAILED", hung.Code);
            Assert.True(hangStop.ElapsedMilliseconds < 500);
            hangReleased.TrySetResult();

            await t.Context.TrackRequestsAsync(_ => throw new InvalidOperationException("filter boom"));
            await t.RunAsync("async () => { await (await fetch('/api/orders?seq=throw-filter')).text(); }");
            var reported = await t.ReportedFailureAsync();
            Assert.Equal("ACTION_FAILED", reported?.Code);
            Assert.Contains("trackRequests predicate failed: filter boom", reported!.Message, StringComparison.Ordinal);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Captures_inline_filename_attachment_and_under_512KiB_gzip_bodies_across_navigation_and_enforces_the_16MiB_concurrent_body_budget(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var inlineTracker = await t.Context.TrackRequestsAsync("**/api/inline-named-attachment");
            var gzipTracker = await t.Context.TrackRequestsAsync("**/api/gzip-large");
            await t.RunAsync(
                """
                async () => {
                  await (await fetch('/api/inline-named-attachment')).text();
                  await (await fetch('/api/gzip-large')).text();
                }
                """
            );
            var inlineEntry = await inlineTracker.WaitForAsync();
            var gzipEntry = await gzipTracker.WaitForAsync();
            // Eager body captures have no completion signal; this lets them finish before the navigation they must survive.
            await Task.Delay(100);
            await t.GotoAsync("/other");

            var (decoded, compressed) = TrackedSite.LargeGzipJson;
            Assert.True(compressed.Length > 64 * 1024);
            Assert.True(decoded.Length < 512 * 1024);
            Assert.Equal("inline-body", await inlineEntry.Response!.TextAsync());
            Assert.Equal(decoded, await gzipEntry.Response!.TextAsync());

            var burstTab = await t.OpenTabAsync();
            await t.GotoAsync("/");
            var burst = await t.Context.TrackRequestsAsync("**/api/half-meg*");
            await t.RunAsync(
                """
                async () => {
                  await Promise.all(
                    Array.from({ length: 40 }, (_, i) => fetch(`/api/half-meg?i=${i}`).then((r) => r.arrayBuffer())),
                  );
                }
                """
            );
            await PollAsync(() => burst.Count, 40);
            // Eager body captures have no completion signal; this lets the burst fill the body budget before the tab closes.
            await Task.Delay(1_000);
            await t.CloseTabAsync(burstTab);

            var survived = 0;
            foreach (var entry in burst.Requests())
            {
                var lost = await Record.ExceptionAsync(() => entry.Response!.BodyAsync());
                if (lost is null)
                {
                    survived++;
                }
                else
                {
                    // Past the budget, and the tab that held the body is gone.
                    Assert.IsType<TestException>(lost);
                }
            }

            Assert.InRange(survived, 1, 32);
        });

    [Theory]
    [MemberData(nameof(Browsers))]
    public Task Rejects_a_waitFor_with_an_in_flight_async_predicate_immediately_when_the_handle_is_disposed(
        BrowserName name
    ) => WithTrackingAsync(name, async t =>
        {
            await t.GotoAsync("/");
            var tracker = await t.Context.TrackRequestsAsync("**/api/orders*");
            await t.RunAsync("() => fetch('/api/orders?seq=dispose-pred').then((r) => r.text())");
            await PollAsync(() => tracker.Count, 1);

            var entered = Signal();
            var release = Signal();
            var waiting = tracker.WaitForAsync(
                async _ =>
                {
                    entered.TrySetResult();
                    await release.Task;
                    return true;
                },
                new TrackedRequestWaitOptions { Timeout = TimeSpan.FromSeconds(2) }
            );

            await entered.Task;
            var disposing = Stopwatch.StartNew();
            var disposed = t.Engine.DisposeAsync().AsTask();
            var failure = await Assert.ThrowsAsync<TestException>(() => waiting);
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Contains("browser context was closed", failure.Message, StringComparison.Ordinal);
            Assert.True(disposing.ElapsedMilliseconds < 500);
            await disposed;

            release.TrySetResult();
        });

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static TrackedRequest Ending(E2E.RequestTracker tracker, string path) =>
        tracker.Requests().First(entry => entry.Url.EndsWith(path, StringComparison.Ordinal));

    private static async Task PollAsync<T>(Func<T> read, T expected)
    {
        var waited = Stopwatch.StartNew();
        while (!EqualityComparer<T>.Default.Equals(read(), expected) && waited.Elapsed < TimeSpan.FromSeconds(5))
        {
            await Task.Delay(20);
        }

        Assert.Equal(expected, read());
    }

    private static async Task WithTrackingAsync(BrowserName name, Func<Tracking, Task> body)
    {
        using var site = TrackedSite.Start();
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { BrowserName = name, Headless = true })
                ),
                BaseUrl = site.Origin + "/",
                HookApp = HookApps.At(site.Origin + "/"),
                TestTitle = "context.trackRequests",
                ActionTimeout = TimeSpan.FromSeconds(10),
                TestTimeout = TimeSpan.FromSeconds(60),
            }
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            try
            {
                await body(new Tracking(site, session));
            }
            finally
            {
                await site.ReleaseHeldAsync();
            }
        });
    }

    private sealed record Order(string Method, string? Seq, string Received);

    private sealed record Released([property: System.Text.Json.Serialization.JsonPropertyName("released")] bool Value);

    private sealed record Tracking(TrackedSite Site, E2ESession Session)
    {
        public WebContext Context => Session.Web();

        public IEngineSession Engine => Session.WebSession();

        public string Url(string path) => Site.Origin + path;

        public Task GotoAsync(string path) => Context.GotoAsync(path);

        public Task RunAsync(string expression) => Context.EvaluateAsync<object>(expression);

        public async Task<IAttemptTab> OpenTabAsync() =>
            await Session.BrowserCore.Session!.NewTabAsync(CancellationToken.None);

        public Task CloseTabAsync(IAttemptTab tab) =>
            Session.BrowserCore.Session!.CloseTabAsync(tab, CancellationToken.None);

        public IReadOnlyList<E2E.Reports.ReportStep> Steps() => Session.Steps();

        public async Task<E2EException?> ReportedFailureAsync()
        {
            try
            {
                await Session.SettleAttemptAsync();
                return null;
            }
            catch (E2EException failure)
            {
                return failure;
            }
        }
    }
}
