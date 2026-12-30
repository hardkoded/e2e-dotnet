// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.WaitForResponse;

/// <summary><c>describe('browser.waitForResponse and waitForRequest')</c> of upstream's <c>wait-for-response.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class BrowserWaitForResponseAndWaitForRequestTests
{
    [Fact]
    public async Task Observes_the_first_navigation_before_any_page_is_open()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            var waiting = session.Web().WaitForResponseAsync(site.Origin + "/");
            await session.Web().GotoAsync("/");
            var response = await waiting;
            Assert.Equal(site.Origin + "/", response.Url);
            Assert.Equal(200, response.Status);
            Assert.Equal("text/html", response.Headers["content-type"]);
            Assert.Contains("<h1>Bodies</h1>", await response.TextAsync(), StringComparison.Ordinal);
            var live = WebEngineAdapter.SurfaceOf(session.WebSession())!;
            Assert.Equal([live.Page()], live.Context().Pages);
        });
    }

    [Fact]
    public async Task Surfaces_a_cancel_before_any_page_is_open_as_cancellation()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, _) =>
        {
            using var cancel = new CancellationTokenSource();
            var waiting = session.Web().WaitForResponseAsync("**/never", cancellationToken: cancel.Token);
            await cancel.CancelAsync();
            Assert.Equal(
                "CANCELLED",
                (await Assert.ThrowsAsync<EngineException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(2)))).Code
            );
        });
    }

    [Fact]
    public async Task Reads_a_full_body_as_text_and_JSON()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            var response = await ObserveAsync(session, site, "/api/full");
            Assert.Equal(200, response.Status);
            Assert.Equal((true, "OK"), (response.Ok, response.StatusText));
            Assert.Equal("{\"ok\":true}", await response.TextAsync());
            Assert.Equal(
                new Dictionary<string, bool> { ["ok"] = true },
                await response.JsonAsync<Dictionary<string, bool>>()
            );
        });
    }

    [Fact]
    public async Task Reads_the_body_of_a_link_rel_prefetch_response_that_Chromium_does_not_keep()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            await session.Screen.NavigateAsync("/");
            var waiting = session.Web().WaitForResponseAsync("**/api/prefetched");
            await FireAsync(
                session,
                "const link = document.createElement('link'); link.rel = 'prefetch'; link.href = '/api/prefetched'; document.head.append(link);"
            );
            var response = await waiting.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(200, response.Status);
            Assert.Equal("B", (await response.JsonAsync<Dictionary<string, string>>())!["sku"]);
        });
    }

    [Theory]
    [InlineData("/api/empty", 200)]
    [InlineData("/api/no-content", 204)]
    public async Task Resolves_a_genuinely_empty_body_at_pathname_to_an_empty_string(string pathname, int status)
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            var response = await ObserveAsync(session, site, pathname);
            Assert.Equal(status, response.Status);
            Assert.Equal("", await response.TextAsync());
        });
    }

    [Fact]
    public async Task Keeps_the_status_of_a_body_the_connection_cut_short_and_rejects_reading_it()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            var response = await ObserveAsync(session, site, "/api/cut");
            Assert.Equal(200, response.Status);
            Assert.Equal(site.Origin + "/api/cut", response.Url);
            Assert.Equal("1000", response.Headers["content-length"]);
            var text = await Assert.ThrowsAsync<TestException>(() => response.TextAsync());
            Assert.Equal("ACTION_FAILED", text.Code);
            Assert.Equal(
                "waitForResponse: response body could not be read: net::ERR_CONTENT_LENGTH_MISMATCH",
                text.Message
            );
            var json = await Assert.ThrowsAsync<TestException>(() => response.JsonAsync<object>());
            Assert.Equal("ACTION_FAILED", json.Code);
        });
    }

    [Fact]
    public async Task Matches_on_headers_inside_its_timeout_and_lets_text_wait_for_a_slower_body()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            var response = await ObserveAsync(session, site, "/api/slow", TimeSpan.FromMilliseconds(500));
            Assert.Equal(200, response.Status);
            Assert.Equal("slow-body", await response.TextAsync());
        });
    }

    [Fact]
    public async Task Rejects_reading_a_body_that_never_finishes_once_the_action_budget_runs_out()
    {
        // The port's action budget is fixed for the session, so the session starts
        // with the 300ms budget upstream sets after the match.
        await RunAsync(TimeSpan.FromMilliseconds(300), async (session, site) =>
        {
            var response = await ObserveAsync(session, site, "/api/endless", TimeSpan.FromMilliseconds(500));
            Assert.Equal(200, response.Status);
            var error = await Assert.ThrowsAsync<TestException>(() => response.TextAsync());
            Assert.Equal("ACTION_FAILED", error.Code);
            Assert.Equal("waitForResponse: response body did not finish within 300ms", error.Message);
        });
    }

    [Fact]
    public async Task Keeps_a_leading_byte_order_mark_in_text()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            var response = await ObserveAsync(session, site, "/api/statement.csv");
            Assert.Equal("\ufeffDate,Amount\r\n", await response.TextAsync());
        });
    }

    [Fact]
    public async Task Returns_the_response_a_predicate_accepts_the_same_object_it_saw_with_its_request()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, _) =>
        {
            await session.Screen.NavigateAsync("/");
            PageResponse? seen = null;
            var waiting = session
                .Web()
                .WaitForResponseAsync(candidate =>
                {
                    if (candidate.Request.Method != "POST")
                    {
                        return false;
                    }

                    seen = candidate;
                    return true;
                });
            await FireAsync(
                session,
                "await fetch('/api/orders'); await fetch('/api/orders', { method: 'POST', body: '{\"sku\":1}' });"
            );
            var response = await waiting.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Same(seen, response);
            Assert.Equal(201, response.Status);
            Assert.EndsWith("/api/orders", response.Request.Url, StringComparison.Ordinal);
            Assert.Equal("POST", response.Request.Method);
            Assert.Equal("{\"sku\":1}", response.Request.PostData);
            Assert.Equal("POST", (await response.JsonAsync<Dictionary<string, string>>())!["method"]);
        });
    }

    [Fact]
    public async Task Takes_an_async_predicate_that_reads_bodies_bounded_by_the_wait_and_not_the_action_budget()
    {
        await RunAsync(TimeSpan.FromMilliseconds(300), async (session, site) =>
        {
            await session.Screen.NavigateAsync("/");
            var waiting = session
                .Web()
                .WaitForResponseAsync(
                    async candidate => await candidate.TextAsync() == "slow-body",
                    TimeSpan.FromSeconds(2)
                );
            await FireAsync(
                session,
                "await fetch('/api/full').then((r) => r.text()); await fetch('/api/slow').then((r) => r.text());"
            );
            var response = await waiting.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(site.Origin + "/api/slow", response.Url);
            Assert.Equal("slow-body", await response.TextAsync());
        });
    }

    [Fact]
    public async Task Fails_the_wait_with_what_a_predicate_throws_untouched()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, _) =>
        {
            await session.Screen.NavigateAsync("/");
            var thrown = new InvalidOperationException("not this one");
            var first = session.Web().WaitForResponseAsync(new Func<PageResponse, bool>(_ => throw thrown));
            await FireAsync(session, "await fetch('/api/full');");
            Assert.Same(thrown, await Assert.ThrowsAsync<InvalidOperationException>(() => first));
            Assert.Equal("not this one", thrown.Message);

            // .NET throws only exceptions: the second throw is of another type, from an async predicate on the request wait.
            var other = new ArgumentException("a string");
            var second = session
                .Web()
                .WaitForRequestAsync(
                    async (WebRequest _) =>
                    {
                        await Task.Yield();
                        throw other;
                    }
                );
            await FireAsync(session, "await fetch('/api/full');");
            Assert.Same(other, await Assert.ThrowsAsync<ArgumentException>(() => second));
        });
    }

    [Fact]
    public async Task Cancels_the_body_read_of_a_response_the_wait_passed_over_once_it_settles()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            await session.Screen.NavigateAsync("/");
            EngineException? passedOver = null;
            var waiting = session
                .Web()
                .WaitForResponseAsync(async candidate =>
                {
                    if (candidate.Url.EndsWith("/api/endless", StringComparison.Ordinal))
                    {
                        try
                        {
                            await candidate.TextAsync();
                        }
                        catch (EngineException cause)
                        {
                            passedOver = cause;
                        }

                        return false;
                    }

                    return candidate.Url.EndsWith("/api/full", StringComparison.Ordinal);
                });
            await FireAsync(
                session,
                "void fetch('/api/endless').then((r) => r.text()); await new Promise((r) => setTimeout(r, 100)); await fetch('/api/full');"
            );
            var response = await waiting.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(site.Origin + "/api/full", response.Url);
            await WaitUntilAsync(() => passedOver is not null);
            Assert.Equal("CANCELLED", passedOver!.Code);
        });
    }

    [Fact]
    public async Task Reads_the_body_of_a_response_the_wait_passed_over_after_it_settles()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, _) =>
        {
            await session.Screen.NavigateAsync("/");
            var seen = new List<PageResponse>();
            var waiting = session
                .Web()
                .WaitForResponseAsync(async candidate =>
                {
                    seen.Add(candidate);
                    return candidate.Url.Contains("/api/", StringComparison.Ordinal)
                        && (await candidate.JsonAsync<System.Text.Json.JsonElement>()).TryGetProperty(
                            "method",
                            out var method
                        )
                        && method.GetString() == "POST";
                });
            await FireAsync(
                session,
                "await fetch('/api/full').then((r) => r.text()); await fetch('/api/orders', { method: 'POST' }).then((r) => r.text());"
            );
            await waiting.WaitAsync(TimeSpan.FromSeconds(3));
            var passedOver = seen.Find(candidate => candidate.Url.EndsWith("/api/full", StringComparison.Ordinal));
            Assert.Equal(
                new Dictionary<string, bool> { ["ok"] = true },
                await passedOver!.JsonAsync<Dictionary<string, bool>>()
            );
        });
    }

    [Fact]
    public async Task Keeps_a_read_the_predicate_left_pending_on_the_response_it_returns()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, _) =>
        {
            await session.Screen.NavigateAsync("/");
            Task<string>? pending = null;
            var waiting = session
                .Web()
                .WaitForResponseAsync(candidate =>
                {
                    if (!candidate.Url.EndsWith("/api/slow", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    pending = candidate.TextAsync();
                    return true;
                });
            await FireAsync(session, "await fetch('/api/slow').then((r) => r.text());");
            var response = await waiting.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal("slow-body", await pending!);
            Assert.Equal("slow-body", await response.TextAsync());
        });
    }

    [Fact]
    public async Task Keeps_the_timeout_when_a_predicate_throws_after_it()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, _) =>
        {
            await session.Screen.NavigateAsync("/");
            var waiting = session
                .Web()
                .WaitForResponseAsync(
                    async (PageResponse _) =>
                    {
                        await Task.Delay(400);
                        throw new InvalidOperationException("too late");
                    },
                    TimeSpan.FromMilliseconds(200)
                );
            await FireAsync(session, "await fetch('/api/full');");
            var failure = await Assert.ThrowsAsync<TestException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(3)));
            // The step maps the engine's OPERATION_TIMEOUT onto the runner's ACTION_FAILED, as for every timeout of the port.
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.DoesNotContain("too late", failure.Message, StringComparison.Ordinal);

            // The late throw lands after the wait settled and must not surface anywhere.
            await Task.Delay(300);
        });
    }

    [Fact]
    public async Task Stops_listening_once_the_step_is_aborted()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, _) =>
        {
            await session.Screen.NavigateAsync("/");
            // The waits listen on the context, for every tab.
            var page = WebEngineAdapter.SurfaceOf(session.WebSession())!.Context();
            var before = ListenerCount(page);
            using var step = new CancellationTokenSource();
            var calls = 0;
            var responses = session
                .Web()
                .WaitForResponseAsync(_ => Interlocked.Increment(ref calls) < 0, cancellationToken: step.Token);
            var requests = session
                .Web()
                .WaitForRequestAsync(_ => Interlocked.Increment(ref calls) < 0, cancellationToken: step.Token);
            await WaitUntilAsync(() => ListenerCount(page) == before + 2);
            await step.CancelAsync();
            foreach (var wait in new Task[] { responses, requests })
            {
                var failure = await Assert.ThrowsAnyAsync<Exception>(() => wait.WaitAsync(TimeSpan.FromSeconds(2)));
                Assert.Equal("CANCELLED", (failure as EngineException)?.Code);
            }

            await WaitUntilAsync(() => ListenerCount(page) == before);
            await session.Web().EvaluateAsync<object>("() => fetch('/api/full').then((reply) => reply.text())");
            Assert.Equal(0, Volatile.Read(ref calls));
        });
    }

    [Fact]
    public async Task Waits_for_a_request_before_any_page_is_open_and_returns_the_object_its_predicate_saw()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            WebRequest? seen = null;
            var waiting = session
                .Web()
                .WaitForRequestAsync(candidate =>
                {
                    seen = candidate;
                    return true;
                });
            await session.Web().GotoAsync("/");
            var request = await waiting.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Same(seen, request);
            Assert.Equal(site.Origin + "/", request.Url);
            Assert.Equal("GET", request.Method);
        });
    }

    [Fact]
    public async Task Resolves_a_request_wait_before_the_response_starts()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            await session.Screen.NavigateAsync("/");
            var waiting = session.Web().WaitForRequestAsync("**/api/held", TimeSpan.FromSeconds(2));
            await FireAsync(session, "void fetch('/api/held');");
            var request = await waiting.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(site.Origin + "/api/held", request.Url);

            // The server still holds the response: a wait that needed it could only have timed out.
            await WaitUntilAsync(() => site.HeldCount == 1);
            Assert.Equal(1, site.HeldCount);
        });
    }

    [Fact]
    public async Task Waits_for_a_request_by_glob_method_and_predicate()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            await session.Screen.NavigateAsync("/");
            var byGlob = session.Web().WaitForRequestAsync("**/api/endless");
            var byMethod = session
                .Web()
                .WaitForRequestAsync(new RouteMatcher { Method = "post", Url = "**/api/orders" });
            var byPredicate = session.Web().WaitForRequestAsync(request => request.PostData == "{\"sku\":2}");
            await FireAsync(
                session,
                "void fetch('/api/endless'); await fetch('/api/orders'); await fetch('/api/orders', { method: 'POST', body: '{\"sku\":2}' });"
            );
            var glob = await byGlob.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(site.Origin + "/api/endless", glob.Url);
            Assert.Equal("GET", glob.Method);
            Assert.Null(glob.PostData);
            var method = await byMethod.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal("POST", method.Method);
            Assert.Equal("{\"sku\":2}", method.PostData);
            var predicate = await byPredicate.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(site.Origin + "/api/orders", predicate.Url);
            Assert.Equal("POST", predicate.Method);
            Assert.Equal("text/plain;charset=UTF-8", predicate.Headers["content-type"]);
        });
    }

    [Fact]
    public async Task Gives_a_POST_with_an_empty_body_no_postData_with_or_without_a_route()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            await session.Screen.NavigateAsync("/");
            async Task<WebRequest> PostAsync()
            {
                var waiting = session
                    .Web()
                    .WaitForRequestAsync(new RouteMatcher { Method = "post", Url = "**/api/orders" });
                await FireAsync(session, "await fetch('/api/orders', { method: 'POST', body: '' });");
                return await waiting.WaitAsync(TimeSpan.FromSeconds(3));
            }

            var bare = await PostAsync();
            await session.Web().RouteAsync("**/api/orders", route => route.ContinueAsync());
            var routed = await PostAsync();
            Assert.Null(bare.PostData);
            Assert.Null(routed.PostData);
        });
    }

    [Fact]
    public async Task Sees_the_requests_and_responses_of_a_page_a_service_worker_controls_and_not_the_workers_own_fetches()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            await session.Web().GotoAsync("/pwa");
            await session.Web().EvaluateAsync<object>("() => window.controlled");
            var requests = new List<string>();
            var responses = new List<string>();
            var last = site.Origin + "/api/empty";
            var byGlob = session.Web().WaitForResponseAsync("**/api/full");
            var byRequest = session
                .Web()
                .WaitForRequestAsync(request =>
                {
                    lock (requests)
                    {
                        requests.Add(request.Url);
                    }

                    return request.Url == last;
                });
            var byResponse = session
                .Web()
                .WaitForResponseAsync(response =>
                {
                    lock (responses)
                    {
                        responses.Add(response.Url);
                    }

                    return response.Url == last;
                });
            await FireAsync(session, "await fetch('/api/full').then((r) => r.text()); await fetch('/api/empty');");
            var full = await byGlob.WaitAsync(TimeSpan.FromSeconds(3));
            await byRequest.WaitAsync(TimeSpan.FromSeconds(3));
            await byResponse.WaitAsync(TimeSpan.FromSeconds(3));

            // The page's response is the worker's; the one the worker got from the network came first and is not it.
            Assert.Equal("worker", full.Headers["x-via"]);
            Assert.Equal("{\"ok\":true}", await full.TextAsync());
            Assert.Equal([site.Origin + "/api/full", site.Origin + "/api/empty"], requests);
            Assert.Equal([site.Origin + "/api/full", site.Origin + "/api/empty"], responses);
        });
    }

    [Fact]
    public async Task Keeps_the_status_of_a_redirect_and_rejects_reading_its_body()
    {
        await RunAsync(TimeSpan.FromSeconds(2), async (session, site) =>
        {
            var response = await ObserveAsync(session, site, "/api/redirect");
            Assert.Equal(302, response.Status);
            Assert.Equal((false, "Found"), (response.Ok, response.StatusText));
            var error = await Assert.ThrowsAsync<TestException>(() => response.TextAsync());
            Assert.Equal("ACTION_FAILED", error.Code);
            Assert.Contains(
                "Response body is unavailable for redirect responses",
                error.Message,
                StringComparison.Ordinal
            );
        });
    }

    /// <summary>Opens the page, then runs <paramref name="requests"/> in it without waiting on them, as an app's own fetches.</summary>
    private static Task FireAsync(E2ESession session, string requests) =>
        session
            .Web()
            .EvaluateAsync<object>("() => { void (async () => { " + requests + " })().catch(() => undefined); }");

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition did not hold within 5s");
            await Task.Delay(20);
        }
    }

    /// <summary>Playwright's browser context is an event source at runtime; its interface leaves the listener counts out.</summary>
    private static int ListenerCount(object page)
    {
        var count = 0;
        foreach (var name in new[] { "_responseImpl", "_requestImpl" })
        {
            // A renamed field must fail the test, not read as no listener.
            var field = page.GetType()
                .GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("the Playwright object keeps no field " + name);
            count += (field.GetValue(page) as Delegate)?.GetInvocationList().Length ?? 0;
        }

        return count;
    }

    /// <summary>Runs a test in a session with the given action budget, before any page is open.</summary>
    private static async Task RunAsync(TimeSpan actionTimeout, Func<E2ESession, BodySite, Task> test)
    {
        using var site = BodySite.Start();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                BaseUrl = site.Origin + "/",
                HookApp = HookApps.At(site.Origin + "/"),
                TestTitle = "context.waitForResponse and waitForRequest",
                ActionTimeout = actionTimeout,
            }
        );
        try
        {
            await test(session, site);
        }
        finally
        {
            site.ReleaseHeld();
        }

        session.Complete(null);
    }

    /// <summary>
    /// Fires one page-side fetch that reads its body the way an app does and
    /// returns the response <c>WaitForResponseAsync</c> observed for it.
    /// </summary>
    private static async Task<WebResponse> ObserveAsync(
        E2ESession session,
        BodySite site,
        string pathname,
        TimeSpan? timeout = null
    )
    {
        await session.Screen.NavigateAsync("/");

        // The step bound upstream's harness applies to every browser call.
        var bound = timeout ?? TimeSpan.FromSeconds(2);
        var waiting = session.Web().WaitForResponseAsync("**" + pathname, timeout);
        await session
            .Web()
            .EvaluateAsync<object>(
                "(url) => { void fetch(url).then((reply) => reply.text()).catch(() => undefined); }",
                site.Origin + pathname
            );
        return await waiting.WaitAsync(bound);
    }
}
