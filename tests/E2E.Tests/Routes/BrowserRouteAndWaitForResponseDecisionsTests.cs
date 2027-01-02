// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Routes;

[Collection(BrowserCollection.Name)]
public sealed class BrowserRouteAndWaitForResponseDecisionsTests
{
    [Fact]
    public Task Fetches_upstream_once_keeps_configured_headers_then_fulfills_an_amended_response() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/echo", async route =>
            {
                var upstream = await route.FetchAsync();
                Assert.Equal(200, upstream.Status);
                Assert.Equal((true, "OK"), (upstream.Ok, upstream.StatusText));
                Assert.Equal(routes.Site.Origin + "/echo", upstream.Url);
                Assert.Contains("application/json", upstream.Headers["content-type"], StringComparison.Ordinal);
                var echo = (await upstream.JsonAsync<Echo>())!;
                Assert.Equal(
                    ("open-sesame", "gzip,deflate,br"),
                    (echo.Headers["x-gate"], echo.Headers["accept-encoding"])
                );
                var text = JsonSerializer.Deserialize<Echo>(await upstream.TextAsync(), JsonOptions)!;
                Assert.Equal(echo, text with { Headers = echo.Headers });
                Assert.Equal(echo.Headers, text.Headers);
                await route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Json = new
                        {
                            echo.Path,
                            echo.Method,
                            echo.Headers,
                            echo.Body,
                            amended = true,
                        },
                    }
                );
            });
            var amended = JsonDocument.Parse(await routes.FetchTextAsync(routes.Site.Origin + "/echo")).RootElement;
            Assert.True(amended.GetProperty("amended").GetBoolean());
            Assert.Equal(1, routes.Site.HitsOf("/echo"));
        });

    [Fact]
    public async Task Keeps_upstream_metadata_when_the_native_API_response_body_is_unavailable()
    {
        await WithRoutesAsync(
            async routes =>
            {
                await routes.Context.RouteAsync("**/echo", async route =>
                {
                    var upstream = await route.FetchAsync();
                    Assert.Equal(200, upstream.Status);
                    Assert.Equal(routes.Site.Origin + "/echo", upstream.Url);
                    Assert.Contains("application/json", upstream.Headers["content-type"], StringComparison.Ordinal);
                    var text = await Assert.ThrowsAsync<TestException>(() => upstream.TextAsync());
                    Assert.Equal("ACTION_FAILED", text.Code);
                    Assert.Contains("route.fetch", text.Message, StringComparison.Ordinal);
                    var json = await Assert.ThrowsAsync<TestException>(() => upstream.JsonAsync<object>());
                    Assert.Equal("ACTION_FAILED", json.Code);
                    await route.FulfillAsync(new RouteFulfillResponse { Body = "safe fallback" });
                });
                Assert.Equal("safe fallback", await routes.FetchTextAsync(routes.Site.Origin + "/echo"));
                Assert.Equal(1, routes.Site.HitsOf("/echo"));
            },
            async (route, options) =>
            {
                var response = await route.FetchAsync(options);
                await response.DisposeAsync();
                return response;
            }
        );
    }

    [Fact]
    public Task Returns_an_upstream_redirect_without_following_it() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/redirect", async route =>
            {
                var upstream = await route.FetchAsync();
                Assert.Equal(302, upstream.Status);
                Assert.Equal((false, "Found"), (upstream.Ok, upstream.StatusText));
                Assert.Equal("/echo", upstream.Headers["location"]);
                await route.FulfillAsync(new RouteFulfillResponse { Body = "inspected redirect" });
            });
            Assert.Equal("inspected redirect", await routes.FetchTextAsync(routes.Site.Origin + "/redirect"));
            Assert.Equal(1, routes.Site.HitsOf("/redirect"));
            Assert.Null(routes.Site.HitsOf("/echo"));
        });

    // Not portable, because the C# signature refuses them at compile time (upstream's tests/types/downloads.ts): a batch with no count,
    // and a trigger that is not asynchronous.
    // Partial: upstream hands a recording operation the timeouts and checks the budgets it was asked for (Infinity for 0). The port has no
    // operation to record, so this runs real calls: 0 waits for the test deadline instead of failing, and a negative timeout is refused.
    [Fact]
    public Task Partial_Hands_timeout_0_to_the_operation_as_a_budget_only_the_test_deadline_caps_and_refuses_a_negative_one() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.GotoAsync(routes.Site.Origin + "/", new GotoOptions { Timeout = TimeSpan.Zero });
            await routes.Screen.WaitForURLAsync(routes.Site.Origin + "/", TimeSpan.Zero);
            var negative = TimeSpan.FromMilliseconds(-1);
            foreach (
                var call in new Func<Task>[]
                {
                    () => routes.Context.GotoAsync(routes.Site.Origin + "/", new GotoOptions { Timeout = negative }),
                    () => routes.Screen.WaitForURLAsync(routes.Site.Origin + "/", negative),
                    () => routes.Context.WaitForDownloadAsync(() => Task.CompletedTask, negative),
                }
            )
            {
                Assert.Equal("INVALID_ARGUMENT", (await Assert.ThrowsAsync<TestException>(call)).Code);
            }
        });

    [Fact]
    public Task Rejects_an_invalid_download_count_before_running_the_trigger() =>
        WithRoutesAsync(async routes =>
        {
            var calls = 0;
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                routes.Context.WaitForDownloadsAsync(
                    () =>
                    {
                        calls++;
                        return Task.CompletedTask;
                    },
                    0
                )
            );
            Assert.Equal("INVALID_ARGUMENT", failure.Code);
            Assert.Equal(0, calls);
        });

    [Fact]
    public Task Removes_a_multi_download_listener_after_an_incomplete_trigger_times_out() =>
        WithRoutesAsync(async routes =>
        {
            var listeners = routes.DownloadListeners();
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                routes.Context.WaitForDownloadsAsync(() => Task.CompletedTask, 2, TimeSpan.FromMilliseconds(30))
            );
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Contains("0 of 2 downloads", failure.Message, StringComparison.Ordinal);
            Assert.Equal(listeners, routes.DownloadListeners());
        });

    [Theory]
    [InlineData("waitForDownload")]
    [InlineData("waitForDownloads")]
    public Task Bounds_saving_a_download_whose_HTTP_body_never_finishes(string method) =>
        WithRoutesAsync(async routes =>
        {
            await routes.AddLinkAsync("/stream-download", "Stream");
            var baseline = routes.DownloadListeners();
            var started = routes.NextDownload();
            Task Trigger() => routes.ClickLinkAsync();
            var work = routes.Collect(method, Trigger, TimeSpan.FromMilliseconds(500));
            try
            {
                var result = await Task.WhenAny(work, Task.Delay(1500));
                Assert.True(started.IsCompleted);
                Assert.Same(work, result);
                var failure = await Assert.ThrowsAsync<TestException>(() => work);
                Assert.Equal("ACTION_FAILED", failure.Code);
                Assert.Contains("did not finish", failure.Message, StringComparison.Ordinal);
                Assert.Equal(baseline, routes.DownloadListeners());
            }
            finally
            {
                routes.Site.CloseAllConnections();
                await CancelAsync(started);
                await Settle(work);
            }
        });

    [Theory]
    [InlineData("waitForDownload")]
    [InlineData("waitForDownloads")]
    public Task Closes_started_downloads_while_its_trigger_is_still_pending(string method) =>
        WithRoutesAsync(async routes =>
        {
            await routes.AddLinkAsync("/stream-download", "Pending");
            var listeners = routes.DownloadListeners();
            var started = routes.NextDownload();
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Trigger()
            {
                await routes.ClickLinkAsync();
                await pending.Task;
            }

            var work = routes.Collect(method, Trigger, TimeSpan.FromMilliseconds(500));
            try
            {
                var result = await Task.WhenAny(work, Task.Delay(1500));
                Assert.Same(work, result);
                var failure = await Assert.ThrowsAsync<TestException>(() => work);
                Assert.Equal("ACTION_FAILED", failure.Code);
                var download = await started.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Equal(listeners, routes.DownloadListeners());
                Assert.Contains("cancel", (await download.FailureAsync())!, StringComparison.Ordinal);
                pending.TrySetResult();
                await Settle(work);
                Assert.Empty(routes.Attached);
            }
            finally
            {
                pending.TrySetResult();
                routes.Site.CloseAllConnections();
                await CancelAsync(started);
                await Settle(work);
            }
        });

    [Fact]
    public Task Keeps_a_trigger_error_and_removes_the_multi_download_listener_immediately() =>
        WithRoutesAsync(async routes =>
        {
            var listeners = routes.DownloadListeners();
            var failure = new TestException("ASSERTION_FAILED", "trigger assertion");
            var thrown = await Assert.ThrowsAsync<TestException>(() =>
                routes.Context.WaitForDownloadsAsync(() => throw failure, 2, TimeSpan.FromMilliseconds(30))
            );
            Assert.Same(failure, thrown);
            Assert.Equal(listeners, routes.DownloadListeners());
        });

    /// <summary>
    /// One grammar: each row answers the same through <c>route</c> (a fetch from the page reaches the handler), <c>unroute</c> (the next
    /// fetch reaches the network), and <c>waitForURL</c>, <c>waitForRequest</c>, and <c>waitForResponse</c>, relative patterns resolved
    /// against the app's URL.
    /// </summary>
    [Theory]
    [InlineData("**/api/quote", "/api/quote", true)]
    [InlineData("/api/quote", "/api/quote", true)]
    [InlineData("/api/*", "/api/quote", true)]
    [InlineData("/api/*", "/api/a/b", false)]
    [InlineData("/api/**", "/api/a/b", true)]
    [InlineData("**/api/{quote,flags}", "/api/flags", true)]
    [InlineData("**/api/{quote,flags}", "/api/other", false)]
    [InlineData("**/api/quote?id=*", "/api/quote?id=7", true)]
    [InlineData("/api/archive/..?page=*", "/api/?page=2", true)]
    [InlineData("**/api/quote?id=?", "/api/quote?id=7", false)]
    [InlineData("**/api/q?ote", "/api/quote", false)]
    [InlineData("**/api/my file*", "/api/my%20file.txt", true)]
    [InlineData("/api/quote?name=O'Neil*", "/api/quote?name=O'Neil*", true)]
    [InlineData("/api/a`b*", "/api/a`b*", true)]
    [InlineData("/api/quote#a*/../flags", "/api/flags", false)]
    public Task Reads_a_pattern_against_a_pathname_the_same_through_route_and_URL_request_and_response_waits(
        string pattern,
        string pathname,
        bool expected
    ) =>
        WithRoutesAsync(async routes =>
        {
            var origin = routes.Site.Origin;

            // A miss is that call's timeout (the port reports an engine OPERATION_TIMEOUT as ACTION_FAILED with it inside); any other rejection fails the row instead of reading as false.
            static async Task<bool> Reached(Func<Task> wait, string timeoutCode)
            {
                try
                {
                    await wait();
                    return true;
                }
                catch (TestException error)
                    when (error.Code == timeoutCode
                        || (
                            timeoutCode == "OPERATION_TIMEOUT"
                            && error.InnerException is EngineException { Code: EngineErrorCodes.OperationTimeout }
                        )
                    )
                {
                    return false;
                }
            }

            await routes.Context.GotoAsync(pathname);
            Assert.Equal(
                expected,
                await Reached(
                    () => routes.Screen.WaitForURLAsync(pattern, TimeSpan.FromMilliseconds(200)),
                    "ASSERTION_FAILED"
                )
            );
            await routes.Context.RouteAsync(pattern, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "routed" })
            );
            Assert.Equal(expected, await routes.FetchTextAsync(origin + pathname) == "routed");
            await routes.Context.UnrouteAsync(pattern);
            var requested = Reached(
                () => routes.Context.WaitForRequestAsync(pattern, TimeSpan.FromMilliseconds(300)),
                "OPERATION_TIMEOUT"
            );
            var responded = Reached(
                () => routes.Context.WaitForResponseAsync(pattern, TimeSpan.FromMilliseconds(300)),
                "OPERATION_TIMEOUT"
            );
            var body = routes.FetchTextAsync(origin + pathname);
            await Task.WhenAll(requested, responded, body);
            Assert.Equal(expected, await requested);
            Assert.Equal(expected, await responded);
            Assert.Equal("network:" + E2E.Internal.WhatwgUrl.Parse(pathname, origin)!.Pathname, await body);
        });

    [Fact]
    public Task Clears_every_test_route_keeps_configured_headers_and_can_register_again() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/**", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "mock-api" })
            );
            await routes.Context.RouteAsync(new Regex(@"/echo\z"), route =>
                route.FulfillAsync(new RouteFulfillResponse { Json = new { intercepted = true } })
            );
            Assert.Equal("mock-api", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            await routes.Context.UnrouteAllAsync();
            Assert.Equal("network:/api/quote", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Equal("open-sesame", (await routes.FetchEchoAsync(routes.Site.Origin + "/echo")).Headers["x-gate"]);
            await routes.Context.UnrouteAllAsync();
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "new-mock" })
            );
            Assert.Equal("new-mock", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            await routes.Context.UnrouteAsync("**/api/quote");
            Assert.Equal("network:/api/quote", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
        });

    [Fact]
    public Task Routes_real_native_dialogs_by_kind_even_when_their_messages_are_identical() =>
        WithRoutesAsync(async routes =>
        {
            var kinds = new List<E2E.Engine.DialogType>();
            var off = await routes.Context.OnDialogAsync(
                (DialogHandler)
                    (Func<E2E.Engine.Dialog, Task>)(
                        async dialog =>
                        {
                            kinds.Add(dialog.Type);
                            if (dialog.Type == E2E.Engine.DialogType.Prompt)
                            {
                                await dialog.AcceptAsync("typed answer");
                            }
                            else if (dialog.Type == E2E.Engine.DialogType.Confirm)
                            {
                                await dialog.DismissAsync();
                            }
                            else
                            {
                                await dialog.AcceptAsync();
                            }
                        }
                    )
            );
            var answers = (
                await routes.Context.EvaluateAsync<DialogAnswers>(
                    "() => { window.alert('same message'); return { confirmed: window.confirm('same message'), prompt: window.prompt('same message') }; }"
                )
            )!;
            Assert.Equal(
                [E2E.Engine.DialogType.Alert, E2E.Engine.DialogType.Confirm, E2E.Engine.DialogType.Prompt],
                kinds
            );
            Assert.Equal(new DialogAnswers(false, "typed answer"), answers);
            await off();
        });

    [Fact]
    public Task Answers_with_the_route_registered_last_when_two_fulfill() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/**", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "earlier" })
            );
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "later" })
            );
            Assert.Equal("later", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Null(routes.Site.HitsOf("/api/quote"));
        });

    [Fact]
    public Task Continue_goes_to_the_network_past_an_earlier_route() =>
        WithRoutesAsync(async routes =>
        {
            var earlier = 0;
            await routes.Context.RouteAsync("**/api/**", route =>
            {
                earlier++;
                return route.FulfillAsync(new RouteFulfillResponse { Body = "earlier" });
            });
            await routes.Context.RouteAsync("**/api/quote", route => route.ContinueAsync());
            Assert.Equal("network:/api/quote", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Equal(0, earlier);
            Assert.Equal(1, routes.Site.HitsOf("/api/quote"));
        });

    [Fact]
    public Task Continue_with_headers_keeps_the_page_Authorization_on_a_same_origin_redirect() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/redirect", route =>
                route.ContinueAsync(
                    new RouteContinueOverrides
                    {
                        Headers = new Dictionary<string, string>(route.Request.Headers) { ["x-test"] = "yes" },
                    }
                )
            );
            var echo = await routes.FetchEchoAsync(
                routes.Site.Origin + "/redirect",
                new { headers = new Dictionary<string, string> { ["Authorization"] = "Bearer demo" } }
            );
            Assert.Equal(
                ("/echo", "Bearer demo", "yes"),
                (echo.Path, echo.Headers["authorization"], echo.Headers["x-test"])
            );
        });

    // Partial: upstream also expects the cookie in the views of a redirected request. Its own network layer merges the headers the
    // browser added; Playwright does not report them for a request no route intercepts.
    [Theory]
    [InlineData("the request is not redirected", "/echo", "POST", "17A", "hop=page")]
    [InlineData("a 307 replays the body", "/redirect-307", "POST", "17A", "hop=redirect")]
    [InlineData("a 302 drops the body", "/redirect", "GET", "", "hop=redirect")]
    public Task Partial_Reports_the_continue_overrides_the_request_carries_when(
        string label,
        string target,
        string method,
        string body,
        string cookie
    ) =>
        WithRoutesAsync(async routes =>
        {
            Assert.NotEmpty(label);
            await routes.Context.RouteAsync("**" + target, route => route.ContinueAsync(
                    new RouteContinueOverrides
                    {
                        PostData = "17A",
                        Headers = new Dictionary<string, string>(route.Request.Headers) { ["x-tier"] = "flex" },
                    }
                ));
            await routes.Page.EvaluateAsync("() => { document.cookie = 'hop=page'; }");
            var waitingRequest = routes.Context.WaitForRequestAsync("**/echo");
            var waitingResponse = routes.Context.WaitForResponseAsync("**/echo");
            var echo = await routes.FetchEchoAsync(
                routes.Site.Origin + target,
                new
                {
                    method = "POST",
                    headers = new Dictionary<string, string> { ["x-tier"] = "basic" },
                    body = "3C",
                }
            );
            var request = await waitingRequest;
            var response = await waitingResponse;
            Assert.Equal(
                (method, body, "flex", cookie),
                (echo.Method, echo.Body, echo.Headers["x-tier"], echo.Headers["cookie"])
            );
            foreach (var view in new[] { request, response.Request })
            {
                Assert.Equal((method, body, "flex"), (view.Method, view.PostData ?? "", view.Headers["x-tier"]));
                // A redirected request is one no route intercepts, and Playwright reports the browser's cookies only for those.
                if (target == "/echo")
                {
                    Assert.Equal(cookie, view.Headers["cookie"]);
                }
            }
        });

    [Fact]
    public Task Fallback_skips_an_older_route_the_handler_unrouted_first() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/**", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "regular" })
            );
            await routes.Context.RouteAsync(new Regex("quote$"), route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "sale" })
            );
            await routes.Context.RouteAsync("**/api/quote", async route =>
            {
                await routes.Context.UnrouteAsync(new Regex("quote$"));
                await route.FallbackAsync();
            });
            Assert.Equal("regular", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
        });

    [Fact]
    public Task Fulfills_a_cross_origin_request_readable_by_the_page_with_Origin_added_to_Vary() =>
        WithRoutesAsync(async routes =>
        {
            async Task<string?> VaryAsync() =>
                await routes.Context.EvaluateAsync<string>(
                    "(target) => fetch(target, { credentials: 'include' }).then((reply) => reply.headers.get('vary'))",
                    routes.Unlisted.Origin + "/api/quote"
                );
            var exposed = new Dictionary<string, string> { ["Access-Control-Expose-Headers"] = "Vary" };
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.FulfillAsync(new RouteFulfillResponse { Json = new { }, Headers = exposed })
            );
            Assert.Equal("Origin", await VaryAsync());
            var varied = new Dictionary<string, string>(exposed) { ["Vary"] = "Accept" };
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.FulfillAsync(new RouteFulfillResponse { Json = new { }, Headers = varied })
            );
            Assert.Equal("Accept, Origin", await VaryAsync());
        });

    [Fact]
    public Task Fallback_hands_the_request_to_the_route_before_it_once_the_handler_ends() =>
        WithRoutesAsync(async routes =>
        {
            var attempts = 0;
            await routes.Context.RouteAsync("**/api/**", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "earlier after " + attempts })
            );
            await routes.Context.RouteAsync("**/api/quote", async route =>
            {
                await route.FallbackAsync();
                attempts += 1;
            });
            Assert.Equal("earlier after 1", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Null(routes.Site.HitsOf("/api/quote"));
        });

    [Theory]
    [InlineData("continue")]
    [InlineData("fallback")]
    public Task Keeps_the_configured_header_through(string name) =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/echo", route =>
                name == "continue" ? route.ContinueAsync() : route.FallbackAsync()
            );
            var echo = await routes.FetchEchoAsync(routes.Site.Origin + "/echo");
            Assert.Equal("open-sesame", echo.Headers["x-gate"]);
        });

    [Fact]
    public Task Continue_replaces_the_request_headers_and_adds_the_configured_header_on_top() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/echo", route => route.ContinueAsync(
                    new RouteContinueOverrides
                    {
                        Headers = new Dictionary<string, string>(route.Request.Headers)
                        {
                            ["X-Added"] = "yes",
                            ["X-GATE"] = "forged",
                        },
                    }
                ));
            var echo = await routes.FetchEchoAsync(routes.Site.Origin + "/echo");
            Assert.Equal("yes", echo.Headers["x-added"]);
            Assert.Equal("open-sesame", echo.Headers["x-gate"]);
        });

    [Theory]
    [InlineData("the request", "/echo")]
    [InlineData("a redirect", "/redirect")]
    public Task Continue_drops_a_header_set_to_undefined_on(string name, string target) =>
        WithRoutesAsync(async routes =>
        {
            _ = name;
            await routes.Context.RouteAsync("**" + target, route => route.ContinueAsync(
                    new RouteContinueOverrides
                    {
                        Headers = new Dictionary<string, string>(route.Request.Headers) { ["x-keep"] = "yes" },
                        DropHeaders = ["x-drop"],
                    }
                ));
            var echo = JsonSerializer.Deserialize<Echo>(
                (
                    await routes.Context.EvaluateAsync<string>(
                        "(url) => fetch(url, { headers: { 'x-drop': 'a' } }).then((reply) => reply.text())",
                        routes.Site.Origin + target
                    )
                )!,
                JsonOptions
            )!;
            Assert.Equal("/echo", echo.Path);
            Assert.False(echo.Headers.ContainsKey("x-drop"));
            Assert.Equal("yes", echo.Headers["x-keep"]);
            Assert.Equal("open-sesame", echo.Headers["x-gate"]);
        });

    [Fact]
    public Task Continue_sends_a_rewritten_url_method_and_body_without_touching_the_original() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route => route.ContinueAsync(
                    new RouteContinueOverrides
                    {
                        Url = "/echo",
                        Method = "PUT",
                        PostData = "payload",
                    }
                ));
            var echo = await routes.FetchEchoAsync(
                routes.Site.Origin + "/api/quote",
                new { method = "POST", body = "original" }
            );
            Assert.Equal(("/echo", "PUT", "payload"), (echo.Path, echo.Method, echo.Body));
            Assert.Equal("open-sesame", echo.Headers["x-gate"]);
            Assert.Null(routes.Site.HitsOf("/api/quote"));
            Assert.Equal(1, routes.Site.HitsOf("/echo"));
        });

    [Fact]
    public Task Continue_to_another_port_on_the_same_host_leaves_the_configured_header_behind_and_to_a_listed_origin_keeps_it() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/unlisted", route =>
                route.ContinueAsync(new RouteContinueOverrides { Url = routes.Unlisted.Origin + "/echo" })
            );
            await routes.Context.RouteAsync("**/api/listed", route =>
                route.ContinueAsync(new RouteContinueOverrides { Url = routes.Listed.Origin + "/echo" })
            );
            Assert.False(
                (await routes.FetchEchoAsync(routes.Site.Origin + "/api/unlisted")).Headers.ContainsKey("x-gate")
            );
            Assert.Equal(
                "open-sesame",
                (await routes.FetchEchoAsync(routes.Site.Origin + "/api/listed")).Headers["x-gate"]
            );
        });

    [Fact]
    public Task Fetch_sends_the_configured_header_to_a_listed_origin_not_another_port_on_the_same_host() =>
        WithRoutesAsync(async routes =>
        {
            var sent = new System.Collections.Concurrent.ConcurrentDictionary<string, string?>(StringComparer.Ordinal);
            await routes.Context.RouteAsync("**/echo", async route =>
            {
                var echo = (await (await route.FetchAsync()).JsonAsync<Echo>())!;
                sent[new Uri(route.Request.Url).GetLeftPart(UriPartial.Authority)] = echo.Headers.GetValueOrDefault(
                    "x-gate"
                );
                await route.FulfillAsync(new RouteFulfillResponse { Body = "" });
            });

            // Cross-origin from the page, so the fulfilled reply fails CORS; the route has already read the echo.
            foreach (var target in new[] { routes.Unlisted.Origin, routes.Listed.Origin })
            {
                await routes.Page.EvaluateAsync(
                    "(url) => fetch(url).then(() => undefined, () => undefined)",
                    target + "/echo"
                );
            }

            Assert.Equal(
                new Dictionary<string, string?>
                {
                    [routes.Unlisted.Origin] = null,
                    [routes.Listed.Origin] = "open-sesame",
                }.OrderBy(pair => pair.Key),
                sent.OrderBy(pair => pair.Key)
            );
        });

    [Fact]
    public Task Continue_to_another_origin_leaves_the_configured_header_behind() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.ContinueAsync(new RouteContinueOverrides { Url = routes.Site.OtherSite + "/echo" })
            );
            var echo = await routes.FetchEchoAsync(routes.Site.Origin + "/api/quote");
            Assert.Equal("localhost:" + routes.Site.Port, echo.Headers["host"]);
            Assert.False(echo.Headers.ContainsKey("x-gate"));
            Assert.Null(routes.Site.HitsOf("/api/quote"));
        });

    [Theory]
    [InlineData("a forbidden scheme", "file:///etc/hosts", "POLICY_DENIED", "forbidden URL scheme: file:")]
    [InlineData(
        "a wrapped scheme",
        "view-source:file:///etc/hosts",
        "POLICY_DENIED",
        "forbidden URL scheme: view-source:"
    )]
    [InlineData(
        "about:blank",
        "about:blank",
        "INVALID_ARGUMENT",
        "route.continue url must keep the request's http: scheme; got about:"
    )]
    [InlineData(
        "another scheme",
        "https://127.0.0.1/echo",
        "INVALID_ARGUMENT",
        "route.continue url must keep the request's http: scheme; got https:"
    )]
    public Task Continue_to_aborts_the_request_and_reports_the_failure(
        string name,
        string url,
        string code,
        string message
    ) =>
        WithRoutesAsync(async routes =>
        {
            _ = name;
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.ContinueAsync(new RouteContinueOverrides { Url = url })
            );
            Assert.Equal("failed", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Null(routes.Site.HitsOf("/api/quote"));
            var failure = await routes.ReportedFailureAsync();
            Assert.Equal((code, message), (failure?.Code, failure?.Message));
        });

    [Fact]
    public Task Fulfills_a_project_file_with_its_bytes_and_a_type_from_its_extension() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.FulfillAsync(new RouteFulfillResponse { Path = "quote.json" })
            );
            Assert.Equal(
                new Reply("application/json", "{\"cents\":4200}\n"),
                await routes.FetchReplyAsync(routes.Site.Origin + "/api/quote")
            );
            Assert.Null(routes.Site.HitsOf("/api/quote"));
        });

    [Theory]
    [InlineData("a Buffer")]
    [InlineData("a Uint8Array view")]
    public Task Partial_Fulfills_the_body_byte_for_byte(string name) =>
        WithRoutesAsync(async routes =>
        {
            // Partial: a byte[] is the one kind of bytes in C#, so the view case is a slice of a larger array, copied out, not a view over it.
            var body =
                name == "a Buffer"
                    ? CountingSite.AllBytes
                    : new byte[] { 0xff }
                        .Concat(CountingSite.AllBytes)
                        .Concat(new byte[] { 0xff })
                        .ToArray()[1..257];
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.FulfillAsync(new RouteFulfillResponse { BodyBytes = body })
            );
            Assert.Equal(CountingSite.AllBytes, await routes.FetchBytesAsync(routes.Site.Origin + "/api/quote"));
        });

    [Fact]
    public Task Fetches_upstream_bytes_and_fulfills_them_unchanged() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/binary", async route =>
            {
                var upstream = await route.FetchAsync();
                await route.FulfillAsync(
                    new RouteFulfillResponse { Headers = upstream.Headers, BodyBytes = await upstream.BodyAsync() }
                );
            });
            Assert.Equal(CountingSite.AllBytes, await routes.FetchBytesAsync(routes.Site.Origin + "/binary"));
        });

    [Fact]
    public Task Fulfills_a_newline_joined_set_cookie_as_one_cookie_per_line() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route => route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Headers = new Dictionary<string, string> { ["Set-Cookie"] = "a=b\nc=d; Path=/" },
                        Body = "",
                    }
                ));
            await routes.FetchTextAsync(routes.Site.Origin + "/api/quote");
            var cookies = (await routes.Context.CookiesAsync())
                .Select(cookie => cookie.Name + "=" + cookie.Value)
                .Order()
                .ToList();
            Assert.Equal(["a=b", "c=d"], cookies);
        });

    [Fact]
    public Task Fulfills_under_the_given_contentType_or_the_last_content_type_header() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route =>
                route.FulfillAsync(
                    new RouteFulfillResponse { Json = new { cents = 1 }, ContentType = "application/vnd.quote+json" }
                )
            );
            Assert.Equal(
                new Reply("application/vnd.quote+json", "{\"cents\":1}"),
                await routes.FetchReplyAsync(routes.Site.Origin + "/api/quote")
            );
            await routes.Context.RouteAsync("**/api/quote", route => route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Path = "quote.json",
                        Headers = new Dictionary<string, string> { ["Content-Type"] = "text/plain" },
                    }
                ));
            Assert.Equal(
                new Reply("text/plain", "{\"cents\":4200}\n"),
                await routes.FetchReplyAsync(routes.Site.Origin + "/api/quote")
            );
            await routes.Context.RouteAsync("**/api/quote", route => route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Json = new { cents = 2 },
                        Headers = new Dictionary<string, string>
                        {
                            ["content-type"] = "application/json",
                            ["Content-Type"] = "application/problem+json",
                        },
                    }
                ));
            Assert.Equal(
                new Reply("application/problem+json", "{\"cents\":2}"),
                await routes.FetchReplyAsync(routes.Site.Origin + "/api/quote")
            );
        });

    // Not portable, because the C# types refuse them at compile time: an unknown
    // fulfill key, an unknown continue key, non-string continue headers, an
    // abort error code, an undefined fulfill header, and a fulfill body that is
    // neither text nor bytes.
    [Theory]
    [InlineData("two fulfill sources")]
    [InlineData("a missing fulfill file")]
    [InlineData("a fulfill status out of range")]
    [InlineData("a continue header name outside the token grammar")]
    [InlineData("a line break in a fulfill header value")]
    [InlineData("a carriage return in a set-cookie line")]
    [InlineData("a line break in a continue header value")]
    public Task Rejects_before_deciding_and_aborts_the_request(string name) =>
        WithRoutesAsync(async routes =>
        {
            var (decide, message) = name switch
            {
                "two fulfill sources" => (
                    (Func<WebRoute, Task>)(
                        route => route.FulfillAsync(new RouteFulfillResponse { Body = "a", Json = new { b = 1 } })
                    ),
                    "route.fulfill takes one of json, body, or path; got json and body"
                ),
                "a missing fulfill file" => (
                    route => route.FulfillAsync(new RouteFulfillResponse { Path = "missing.json" }),
                    "route.fulfill path is not a readable file: " + Path.Combine(routes.ProjectRoot, "missing.json")
                ),
                "a fulfill status out of range" => (
                    route => route.FulfillAsync(new RouteFulfillResponse { Status = 42 }),
                    "route.fulfill status must be an integer from 100 to 599"
                ),
                "a continue header name outside the token grammar" => (
                    route =>
                        route.ContinueAsync(
                            new RouteContinueOverrides { Headers = new Dictionary<string, string> { ["x a"] = "b" } }
                        ),
                    "route.continue has an invalid header name: \"x a\""
                ),
                "a line break in a fulfill header value" => (
                    (Func<WebRoute, Task>)(
                        route =>
                            route.FulfillAsync(
                                new RouteFulfillResponse
                                {
                                    Headers = new Dictionary<string, string> { ["x-a"] = "b\r\nset-cookie: c=d" },
                                }
                            )
                    ),
                    "route.fulfill header \"x-a\" must not contain a control character"
                ),
                "a carriage return in a set-cookie line" => (
                    route =>
                        route.FulfillAsync(
                            new RouteFulfillResponse
                            {
                                Headers = new Dictionary<string, string> { ["set-cookie"] = "a=b\r\nx-a: c" },
                            }
                        ),
                    "route.fulfill header \"set-cookie\" must not contain a control character"
                ),
                _ => (
                    route =>
                        route.ContinueAsync(
                            new RouteContinueOverrides
                            {
                                Headers = new Dictionary<string, string> { ["set-cookie"] = "a=b\nc=d" },
                            }
                        ),
                    "route.continue header \"set-cookie\" must not contain a control character"
                ),
            };
            await routes.Context.RouteAsync("**/api/quote", decide);
            Assert.Equal("failed", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Null(routes.Site.HitsOf("/api/quote"));
            var failure = await routes.ReportedFailureAsync();
            Assert.Equal(("INVALID_ARGUMENT", message), (failure?.Code, failure?.Message));
        });

    [Fact]
    public Task Aborts_the_request_when_the_handler_returns_without_deciding_and_reports_the_failure() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", _ => Task.CompletedTask);
            Assert.Equal("failed", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Null(routes.Site.HitsOf("/api/quote"));
            var failure = await routes.ReportedFailureAsync();
            Assert.Equal(
                ("ACTION_FAILED", "route handler returned without calling fulfill, continue, fallback, or abort"),
                (failure?.Code, failure?.Message)
            );
        });

    [Fact]
    public Task Keeps_the_first_decision_when_the_handler_decides_twice_and_reports_the_failure() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route =>
            {
                _ = route.FulfillAsync(new RouteFulfillResponse { Body = "first" });
                return route.FulfillAsync(new RouteFulfillResponse { Body = "second" });
            });
            Assert.Equal("first", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            var failure = await routes.ReportedFailureAsync();
            Assert.Equal(
                ("ACTION_FAILED", "route handler already decided; fulfill called twice"),
                (failure?.Code, failure?.Message)
            );
        });

    [Fact]
    public Task Fails_a_navigation_its_route_aborted_as_an_action_failure_not_an_engine_fault() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/aborted", route => route.AbortAsync());
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                routes.Context.GotoAsync(routes.Site.Origin + "/aborted")
            );
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Contains(
                "navigation failed: a route aborted the request for " + routes.Site.Origin + "/aborted",
                failure.Message,
                StringComparison.Ordinal
            );
        });

    /// <summary>
    /// Upstream reads the site URL after the reported failure, which holds only until Chromium commits its error page for the aborted
    /// request, some 20 ms later. The port reads it when the request fails: Playwright raises that event before the error page's
    /// navigation, so the read cannot lose the race (#4628).
    /// </summary>
    [Fact]
    public Task Fails_a_navigation_its_route_refused_and_reports_the_route_error_that_aborted_it() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/refused", route =>
                route.FulfillAsync(
                    new RouteFulfillResponse { Headers = new Dictionary<string, string> { ["bad name"] = "x" } }
                )
            );
            var surface = (IBrowserSession)EngineSession.Unwrap(routes.Engine);
            var urlAtFailure = new TaskCompletionSource<Task<string>>();
            routes.Page.RequestFailed += (_, _) =>
                urlAtFailure.TrySetResult(surface.GetUrlAsync(CancellationToken.None));
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                surface.GotoAsync(
                    routes.Site.Origin + "/refused",
                    GotoWaitUntil.Load,
                    TimeSpan.FromSeconds(10),
                    CancellationToken.None
                )
            );
            Assert.Equal("ACTION_FAILED", failure.Code);
            var reported = await routes.ReportedFailureAsync();
            Assert.Equal("INVALID_ARGUMENT", reported?.Code);
            Assert.Contains("invalid header name: \"bad name\"", reported!.Message, StringComparison.Ordinal);
            Assert.Equal(routes.Site.Origin + "/", await await urlAtFailure.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        });

    [Fact]
    public Task Takes_the_decision_the_moment_fulfill_is_called_awaited_or_not() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route =>
            {
                _ = route.FulfillAsync(new RouteFulfillResponse { Path = "quote.json" });
                return Task.CompletedTask;
            });
            Assert.Equal("{\"cents\":4200}\n", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Equal(routes.Site.Origin + "/", await routes.Context.UrlAsync());
        });

    [Fact]
    public Task Reports_nothing_when_the_tab_that_sent_a_routed_request_closes_before_the_handler_decides() =>
        WithRoutesAsync(async routes =>
        {
            var requested = new TaskCompletionSource();
            var released = new TaskCompletionSource();
            var decided = new TaskCompletionSource<string>();
            await routes.Context.RouteAsync("**/popup", route =>
                route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        ContentType = "text/html",
                        Body = "<script>fetch(\"/api/held\")</script>",
                    }
                )
            );
            await routes.Context.RouteAsync("**/api/held", async route =>
            {
                requested.TrySetResult();
                await released.Task;
                try
                {
                    await route.FulfillAsync(new RouteFulfillResponse { Body = "late" });
                    decided.TrySetResult("fulfilled");
                }
                catch (Exception cause)
                {
                    decided.TrySetResult(cause.ToString()!);
                }
            });
            await routes.Page.EvaluateAsync("() => { window.open('/popup', '_blank'); }");
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var operation = OperationContext.Test with { Timeout = TimeSpan.FromSeconds(10) };
            var popup = (await routes.Engine.ScreensAsync(operation, CancellationToken.None))[1];
            Assert.NotNull(popup);
            await routes.Engine.CloseScreenAsync(popup.Id, operation, CancellationToken.None);
            released.TrySetResult();
            Assert.Equal("fulfilled", await decided.Task.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Null(await routes.ReportedFailureAsync());
        });

    [Fact]
    public async Task Sets_a_cookie_with_a_relative_url_on_the_base_URL()
    {
        using var site = await TinySite.StartAsync("<!DOCTYPE html><html><body></body></html>");
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            var context = session.Web();
            await context.SetCookiesAsync([
                new BrowserCookie
                {
                    Name = "flavor",
                    Value = "oatmeal",
                    Url = "/",
                },
            ]);
            var cookie = Assert.Single(await context.CookiesAsync());
            Assert.Equal(
                ("flavor", "oatmeal", "127.0.0.1", "/"),
                (cookie.Name, cookie.Value, cookie.Domain, cookie.Path)
            );
        });
    }

    [Fact]
    public Task Does_not_abort_reload_when_a_second_navigation_triggers_a_dismissed_beforeunload_after_commit() =>
        WithRoutesAsync(async routes =>
        {
            var imageReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await routes.Context.RouteAsync("/reload-commit-then-beforeunload", route => route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        ContentType = "text/html",
                        Body = """
                        <!doctype html>
                        <title>Reload Committed</title>
                        <input id="note" type="text">
                        <img src="/slow-reload-pixel.png">
                        <script>
                          window.addEventListener('beforeunload', (event) => {
                            event.preventDefault();
                            event.returnValue = '';
                          });
                        </script>
                        """,
                    }
                ));
            var slowCount = 0;
            await routes.Context.RouteAsync("**/slow-reload-pixel.png", async route =>
            {
                if (Interlocked.Increment(ref slowCount) == 2)
                {
                    await imageReady.Task;
                }
                await route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Status = 200,
                        ContentType = "image/png",
                        Body = "",
                    }
                );
            });
            await routes.Context.GotoAsync("/reload-commit-then-beforeunload");
            var seen = new List<E2E.Engine.DialogType>();
            var off = await routes.Context.OnDialogAsync(async dialog =>
            {
                await dialog.DismissAsync();
                // Recorded once dismissed: while the dialog is open the page answers no reads, so its title reads empty.
                lock (seen)
                {
                    seen.Add(dialog.Type);
                }
            });
            try
            {
                var reloading = routes.Context.ReloadAsync();
                await WaitUntilAsync(() => Volatile.Read(ref slowCount) == 2, "the reload requested its image twice");
                // Trigger a user gesture and a second navigation while the committed reload is still waiting for load.
                var input = Assert.Single(
                    await routes.Engine.LocateAsync(
                        new LocatorExpression
                        {
                            Kind = "role",
                            Role = "textbox",
                            Exact = true,
                        },
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None
                    )
                );
                await routes.Engine.PerformAsync(
                    input,
                    new LocatorAction.Fill("dirty", Sensitive: false),
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromSeconds(5),
                    },
                    CancellationToken.None
                );
                await routes.Page.EvaluateAsync("() => { setTimeout(() => { location.href = '/other'; }, 0); }");
                await WaitUntilAsync(
                    () =>
                    {
                        lock (seen)
                        {
                            return seen.Count == 1;
                        }
                    },
                    "the beforeunload dialog was answered"
                );
                lock (seen)
                {
                    Assert.Equal([E2E.Engine.DialogType.BeforeUnload], seen);
                }
                imageReady.TrySetResult();
                await reloading;
                Assert.Equal("Reload Committed", await routes.Context.TitleAsync());
            }
            finally
            {
                imageReady.TrySetResult();
                await off();
            }
        });

    [Fact]
    public Task Completes_a_tap_on_a_download_204_or_external_scheme_link_while_the_page_is_still_loading() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.GotoAsync("/loading-links", new() { WaitUntil = GotoWaitUntil.DomContentLoaded });
            try
            {
                foreach (var name in new[] { "Download report", "Ping", "Compose" })
                {
                    await routes.Engine.PerformAsync(
                        await LinkAsync(routes, name),
                        new LocatorAction.Tap(),
                        OperationContext.Test with
                        {
                            Timeout = TimeSpan.FromSeconds(5),
                        },
                        CancellationToken.None
                    );
                    Assert.Equal(routes.Site.Origin + "/loading-links", await routes.Context.UrlAsync());
                }
            }
            finally
            {
                routes.Site.CloseAllConnections();
            }
        });

    [Fact]
    public Task Partial_keeps_waiting_after_a_tap_on_a_still_loading_page_when_the_link_navigation_replaces_the_one_its_click_handler_started() =>
        WithRoutesAsync(async routes =>
        {
            var linkAborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            routes.Page.RequestFailed += (_, request) =>
            {
                if (request.Failure == "net::ERR_ABORTED")
                {
                    linkAborted.TrySetResult();
                }
            };
            await routes.Context.RouteAsync("**/next", async route =>
            {
                // Answered only once the navigation it replaces has been aborted.
                await linkAborted.Task;
                await route.FulfillAsync(
                    new RouteFulfillResponse { ContentType = "text/html", Body = "<title>Next</title>" }
                );
            });
            await routes.Context.GotoAsync("/loading-links", new() { WaitUntil = GotoWaitUntil.DomContentLoaded });
            try
            {
                await routes.Context.EvaluateAsync<object>(
                    """
                    () => {
                      const link = document.createElement('a');
                      link.href = '/next';
                      link.textContent = 'Next';
                      link.addEventListener('click', () => location.assign('/stalled-nav'));
                      document.body.append(link);
                    }
                    """
                );
                await routes.Engine.PerformAsync(
                    await LinkAsync(routes, "Next"),
                    new LocatorAction.Tap(),
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromSeconds(5),
                    },
                    CancellationToken.None
                );
                Assert.Equal(routes.Site.Origin + "/next", await routes.Context.UrlAsync());
            }
            finally
            {
                linkAborted.TrySetResult();
                routes.Site.CloseAllConnections();
            }
        });

    private static async Task<SemanticNode> LinkAsync(RouteSession routes, string name) =>
        Assert.Single(
            await routes.Engine.LocateAsync(
                WebLocators.SelectorNode($"a:text-is(\"{name}\")"),
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        );

    [Fact]
    public Task Reads_the_loading_title_while_a_route_handler_holds_a_link_navigation() =>
        WithRoutesAsync(async routes =>
        {
            var origin = routes.Site.Origin;
            await routes.Context.RouteAsync("**/checkout", route =>
                route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        ContentType = "text/html",
                        Body =
                            $"<!doctype html><title>Order checkout</title><a href=\"{origin}/report\">Open sales report</a>",
                    }
                )
            );
            await routes.Context.GotoAsync("/checkout");
            string? pending = null;
            await routes.Context.RouteAsync("**/report", async route =>
            {
                pending = await routes.Context.TitleAsync();
                await route.FulfillAsync(
                    new RouteFulfillResponse { ContentType = "text/html", Body = "<title>Sales report</title>" }
                );
            });
            var link = Assert.Single(
                await routes.Engine.LocateAsync(
                    new LocatorExpression { Kind = "role", Role = "link" },
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
            await routes.Engine.PerformAsync(
                link,
                new LocatorAction.Tap(),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(5),
                },
                CancellationToken.None
            );
            Assert.Equal($"Loading {origin}/report", pending);
            Assert.Equal("Sales report", await routes.Context.TitleAsync());
        });

    [Fact]
    public Task Accepts_a_beforeunload_dialog_no_handler_takes_so_navigate_leaves_the_page_without_failing_the_step() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("/draft-unhandled", route => route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        ContentType = "text/html",
                        Body = """
                        <!doctype html>
                        <title>Draft Unhandled</title>
                        <input id="note" type="text">
                        <script>
                          window.addEventListener('beforeunload', (event) => {
                            event.preventDefault();
                            event.returnValue = '';
                          });
                        </script>
                        """,
                    }
                ));
            await routes.Context.GotoAsync("/draft-unhandled");
            var input = Assert.Single(
                await routes.Engine.LocateAsync(
                    new LocatorExpression
                    {
                        Kind = "role",
                        Role = "textbox",
                        Exact = true,
                    },
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
            await routes.Engine.PerformAsync(
                input,
                new LocatorAction.Fill("unsaved", Sensitive: false),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(5),
                },
                CancellationToken.None
            );
            await routes.Context.GotoAsync("/other");
            Assert.Equal(routes.Site.Origin + "/other", await routes.Context.UrlAsync());
            Assert.Null(await routes.ReportedFailureAsync());
        });

    /// <summary>Polls <paramref name="condition"/> for up to ten seconds, as upstream's <c>vi.waitFor</c> does.</summary>
    private static async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                Assert.Fail($"timed out waiting until {what}");
            }
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Runs <paramref name="body"/> against a counting server, in a session whose app
    /// is that server, with a configured header and a project root that holds
    /// <c>quote.json</c>. The page is open on the server's root.
    /// </summary>
    internal static async Task WithRoutesAsync(
        Func<RouteSession, Task> body,
        Func<IRoute, RouteFetchOptions, Task<IAPIResponse>>? fetchRoute = null
    )
    {
        using var site = CountingSite.Start();
        // Another port on the app's host: the same site, another origin. Not listed, then listed.
        using var unlisted = CountingSite.Start();
        using var listed = CountingSite.Start();
        var projectRoot = Directory.CreateTempSubdirectory("e2e-routes-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(projectRoot, "quote.json"), "{\"cents\":4200}\n");
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(
                        WebDefinition.DefineWebEngine(
                            new WebEngineOptions
                            {
                                Headless = true,
                                Headers = new Dictionary<string, string> { ["X-Gate"] = "open-sesame" },
                                CredentialOrigins = [listed.Origin],
                            },
                            settings => new WebEngineAdapter(settings)
                            {
                                FetchRoute = fetchRoute ?? ((route, options) => route.FetchAsync(options)),
                            }
                        )
                    ),
                    BaseUrl = site.Origin + "/",
                    HookApp = HookApps.At(site.Origin + "/"),
                    ProjectRoot = projectRoot,
                    TestTitle = "context.route decisions",
                    ActionTimeout = TimeSpan.FromSeconds(10),
                    TestTimeout = TimeSpan.FromSeconds(30),
                }
            );
            await WebEngineTests.RunAsync(session, async () =>
            {
                await session.Screen.NavigateAsync("/");
                site.Hits.Clear();
                var attached = new List<string>();
                var attach = session.BrowserCore.Attach;
                session.BrowserCore.Attach = (kind, relative) =>
                {
                    attached.Add(relative);
                    attach(kind, relative);
                };
                await body(
                    new RouteSession(
                        site,
                        unlisted,
                        listed,
                        session.Web(),
                        session.Screen.Members<WebScreenMembers>(),
                        projectRoot,
                        WebEngineAdapter.SurfaceOf(session.WebSession())!.Page(),
                        session.WebSession(),
                        attached,
                        async () =>
                        {
                            await session.WebSession().RestartAsync(CancellationToken.None);
                            await session.Screen.NavigateAsync("/");
                        },
                        session.Steps,
                        async () =>
                        {
                            await ((IEngineSession)EngineSession.Unwrap(session.WebSession())).SettleAttemptAsync(
                                TimeSpan.FromSeconds(10),
                                CancellationToken.None
                            );
                            try
                            {
                                session.TargetSession.ThrowPending();
                            }
                            catch
                            {
                                // Upstream's reportedFailure expects exactly one error event.
                                Assert.Null(Record.Exception(session.TargetSession.ThrowPending));
                                throw;
                            }
                        }
                    )
                );
            });
        }
        finally
        {
            Directory.Delete(projectRoot, recursive: true);
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal sealed record Reply(string? ContentType, string Body);

    private sealed record Reply2(int Status, string Body);

    private sealed record DialogAnswers(bool Confirmed, string? Prompt);

    internal sealed record Echo(string Path, string Method, Dictionary<string, string> Headers, string Body);

    /// <summary>Cancels a download the test caught, once it arrived, so a body that never finishes does not outlive the test.</summary>
    private static async Task CancelAsync(Task<IDownload> started)
    {
        if (started.IsCompletedSuccessfully)
        {
            await started.Result.CancelAsync();
        }
    }

    /// <summary>Waits for a call whose outcome the test has already checked, whatever it ends with.</summary>
    private static async Task Settle(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception)
        {
            // Checked by the test.
        }
    }

    [Fact]
    public Task Matches_one_method_and_lets_another_reach_the_network() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync(new RouteMatcher { Method = "post", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Status = 201, Json = new { ok = true } })
            );
            var posted = await routes.FetchStatusAndBodyAsync(routes.Site.Origin + "/api/orders", "POST", "payload");
            Assert.Equal((201, "{\"ok\":true}"), posted);
            Assert.Equal("network:/api/orders", await routes.FetchTextAsync(routes.Site.Origin + "/api/orders"));
            Assert.Equal(1, routes.Site.HitsOf("/api/orders"));
        });

    [Fact]
    public Task Matches_a_method_narrowed_RegExp_url() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync(
                new RouteMatcher { Method = "POST", UrlRegex = new Regex(@"/api/orders\z") },
                route => route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            Assert.Equal("post", await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "POST"));
            Assert.Equal("network:/api/orders", await routes.FetchTextAsync(routes.Site.Origin + "/api/orders"));
        });

    [Fact]
    public Task Matches_a_lowercase_custom_method() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync(new RouteMatcher { Method = "PATCH", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "patched" })
            );
            Assert.Equal("patched", await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "patch"));
        });

    [Fact]
    public Task A_method_narrowed_route_steps_aside_for_an_older_route() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/orders", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "any method" })
            );
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            Assert.Equal("any method", await routes.FetchTextAsync(routes.Site.Origin + "/api/orders"));
            Assert.Equal("post", await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "POST"));
        });

    [Fact]
    public Task A_method_narrowed_route_steps_aside_for_an_older_method_narrowed_route() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync(new RouteMatcher { Method = "GET", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "get" })
            );
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            Assert.Equal("get", await routes.FetchTextAsync(routes.Site.Origin + "/api/orders"));
            Assert.Equal("post", await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "POST"));
            Assert.Equal(
                "network:/api/orders",
                await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "DELETE")
            );
        });

    [Fact]
    public Task A_method_fallback_reaches_an_older_route_that_continues() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/echo", route => route.ContinueAsync());
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/echo" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            var echo = await routes.FetchEchoAsync(routes.Site.Origin + "/echo");
            Assert.Equal("GET", echo.Method);
            Assert.Equal("open-sesame", echo.Headers["x-gate"]);
        });

    [Fact]
    public Task A_method_fallback_reaches_an_older_route_that_aborts() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/quote", route => route.AbortAsync());
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/api/quote" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            Assert.Equal("failed", await routes.FetchTextAsync(routes.Site.Origin + "/api/quote"));
            Assert.Null(routes.Site.HitsOf("/api/quote"));
        });

    [Fact]
    public Task A_method_mismatch_lets_the_configured_headers_reach_the_network() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/echo" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            var echo = await routes.FetchEchoAsync(routes.Site.Origin + "/echo");
            Assert.Equal("GET", echo.Method);
            Assert.Equal("open-sesame", echo.Headers["x-gate"]);
        });

    [Fact]
    public Task Keeps_a_method_narrowed_route_across_a_restart() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            await routes.RestartAsync();
            Assert.Equal("post", await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "POST"));
        });

    [Fact]
    public Task Unroutes_a_method_narrowed_route_without_touching_a_URL_only_one() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync("**/api/orders", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "any method" })
            );
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            await routes.Context.UnrouteAsync(new RouteMatcher { Method = "post", Url = "**/api/orders" });
            Assert.Equal("any method", await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "POST"));
        });

    [Fact]
    public Task Unrouting_a_URL_only_leaves_a_method_narrowed_route() =>
        WithRoutesAsync(async routes =>
        {
            await routes.Context.RouteAsync(new RouteMatcher { Method = "POST", Url = "**/api/orders" }, route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "post" })
            );
            await routes.Context.UnrouteAsync("**/api/orders");
            Assert.Equal("post", await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "POST"));
        });

    [Fact]
    public Task Waits_for_a_response_of_one_method_ignoring_another() =>
        WithRoutesAsync(async routes =>
        {
            var pending = routes.Context.WaitForResponseAsync(new RouteMatcher { Method = "POST", Url = "**/echo" });
            await routes.FetchTextAsync(routes.Site.Origin + "/echo");
            await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/other", "POST", "other");
            var posted = routes.FetchMethodTextAsync(routes.Site.Origin + "/echo", "POST", "payload");
            var response = await pending;
            Assert.Equal(routes.Site.Origin + "/echo", response.Url);
            var echo = (await response.JsonAsync<Echo>())!;
            Assert.Equal(("/echo", "POST", "payload"), (echo.Path, echo.Method, echo.Body));
            await posted;
        });

    [Fact]
    public Task Partial_Labels_a_method_narrowed_pattern_with_its_method_and_URL() =>
        WithRoutesAsync(async routes =>
        {
            var lower = new RouteMatcher { Method = "post", Url = "**/api/orders" };
            var regex = new RouteMatcher { Method = "POST", UrlRegex = new Regex("orders$") };
            await routes.Context.RouteAsync(lower, route => route.ContinueAsync());
            await routes.Context.RouteAsync(regex, route => route.ContinueAsync());
            var pending = routes.Context.WaitForResponseAsync(lower);
            await routes.FetchMethodTextAsync(routes.Site.Origin + "/api/orders", "POST", "x");
            await pending;
            await routes.Context.UnrouteAsync(regex);
            string LabelOf(string api, int index) =>
                routes.Steps().Where(step => step.Api == api).ElementAt(index).Label;
            Assert.Equal("POST \"**/api/orders\"", LabelOf("context.route", 0));
            Assert.Equal("POST /orders$/", LabelOf("context.route", 1));
            Assert.Equal("POST \"**/api/orders\"", LabelOf("context.waitForResponse", 0));
            Assert.Equal("POST /orders$/", LabelOf("context.unroute", 0));
            Assert.Equal("POST \"**/api/orders\"", E2E.Internal.Routes.PatternLabel(lower));
            Assert.Equal("POST /orders$/", E2E.Internal.Routes.PatternLabel(regex));
        });

    public static TheoryData<string> MethodMembers =>
        new() { "context.route", "context.unroute", "context.waitForResponse", "context.waitForRequest" };

    [Theory]
    [MemberData(nameof(MethodMembers))]
    public Task Rejects_invalid_method_narrowed_patterns(string api) =>
        WithRoutesAsync(async routes =>
        {
            Task Call(RouteMatcher pattern) =>
                api switch
                {
                    "context.route" => routes.Context.RouteAsync(pattern, _ => Task.CompletedTask),
                    "context.unroute" => routes.Context.UnrouteAsync(pattern),
                    "context.waitForResponse" => routes.Context.WaitForResponseAsync(pattern),
                    _ => routes.Context.WaitForRequestAsync(pattern),
                };

            (RouteMatcher Pattern, string Message)[] cases =
            [
                (
                    new RouteMatcher(),
                    api.StartsWith("context.waitFor", StringComparison.Ordinal)
                        ? "must be a string, RegExp, { method, url }, or a predicate function; got an object"
                        : "must be a string, RegExp, or { method, url }; got an object"
                ),
                (new RouteMatcher { Method = "POST" }, "requires url"),
                (new RouteMatcher { Url = "**/api/orders" }, "requires method"),
                (new RouteMatcher { Method = "", Url = "**/api/orders" }, "got \"\""),
                (new RouteMatcher { Method = "PO ST", Url = "**/api/orders" }, "got \"PO ST\""),
            ];
            foreach (var (pattern, message) in cases)
            {
                var error = await Assert.ThrowsAsync<TestException>(() => Call(pattern));
                Assert.Equal("INVALID_ARGUMENT", error.Code);
                Assert.Contains(api + " pattern", error.Message, StringComparison.Ordinal);
                Assert.Contains(message, error.Message, StringComparison.Ordinal);
            }
        });

    internal sealed record RouteSession(
        CountingSite Site,
        CountingSite Unlisted,
        CountingSite Listed,
        WebContext Context,
        WebScreenMembers Screen,
        string ProjectRoot,
        IPage Page,
        IEngineSession Engine,
        List<string> Attached,
        Func<Task> RestartAsync,
        Func<IReadOnlyList<E2E.Reports.ReportStep>> Steps,
        Func<Task> FlushAsync
    )
    {
        /// <summary>How many handlers listen for the page's <c>download</c> event.</summary>
        public int DownloadListeners()
        {
            // A renamed field must fail the test, not read as no listener.
            var field = Page.GetType()
                .GetField(
                    "Download",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                )
                ?? throw new InvalidOperationException("the Playwright page keeps no field for its download event");
            return (field.GetValue(Page) as Delegate)?.GetInvocationList().Length ?? 0;
        }

        /// <summary>Adds the page's only link, to <paramref name="href"/>.</summary>
        public Task AddLinkAsync(string href, string text) =>
            Page.EvaluateAsync(
                "([href, text]) => { const link = document.createElement('a'); link.href = href; link.textContent = text; document.body.append(link); }",
                new[] { href, text }
            );

        /// <summary>Clicks the link from the page's own script.</summary>
        public Task ClickLinkAsync() => Page.EvaluateAsync("() => document.querySelector('a').click()");

        /// <summary>The next download the page starts, caught by a listener that removes itself.</summary>
        public Task<IDownload> NextDownload()
        {
            var next = new TaskCompletionSource<IDownload>(TaskCreationOptions.RunContinuationsAsynchronously);
            EventHandler<IDownload>? handler = null;
            handler = (_, value) =>
            {
                Page.Download -= handler;
                next.TrySetResult(value);
            };
            Page.Download += handler;
            return next.Task;
        }

        /// <summary>One download through <c>waitForDownload</c>, or through <c>waitForDownloads</c> with a count of one.</summary>
        public Task Collect(string method, Func<Task> trigger, TimeSpan timeout) =>
            method == "waitForDownload"
                ? Context.WaitForDownloadAsync(trigger, timeout)
                : Context.WaitForDownloadsAsync(trigger, 1, timeout);

        /// <summary>Fetches <paramref name="url"/> from the page; a failed fetch reads as <c>failed</c>.</summary>
        public async Task<string> FetchTextAsync(string url) =>
            (
                await Context.EvaluateAsync<string>(
                    "(target) => fetch(target).then((reply) => reply.text(), () => 'failed')",
                    url
                )
            )!;

        /// <summary>Fetches <paramref name="url"/> from the page with <paramref name="method"/> and returns its body.</summary>
        public async Task<string> FetchMethodTextAsync(string url, string method, string? body = null) =>
            (await FetchStatusAndBodyAsync(url, method, body)).Body;

        /// <summary>Fetches <paramref name="url"/> from the page with <paramref name="method"/> and returns its status and body.</summary>
        public async Task<(int Status, string Body)> FetchStatusAndBodyAsync(
            string url,
            string method,
            string? body = null
        )
        {
            var reply = await Context.EvaluateAsync<Reply2>(
                "async ([target, method, body]) => { const reply = await fetch(target, { method, body }); return { status: reply.status, body: await reply.text() }; }",
                new[] { url, method, body }
            );
            return (reply!.Status, reply.Body);
        }

        /// <summary>Fetches <paramref name="url"/> from the page and returns its body bytes.</summary>
        public async Task<byte[]> FetchBytesAsync(string url) =>
            (
                await Context.EvaluateAsync<int[]>(
                    "(target) => fetch(target).then(async (reply) => [...new Uint8Array(await reply.arrayBuffer())])",
                    url
                )
            )!
                .Select(value => (byte)value)
                .ToArray();

        /// <summary>Fetches <paramref name="url"/> from the page and returns its content type and body.</summary>
        public async Task<Reply> FetchReplyAsync(string url) =>
            (
                await Context.EvaluateAsync<Reply>(
                    "async (target) => { const reply = await fetch(target); return { contentType: reply.headers.get('content-type'), body: await reply.text() }; }",
                    url
                )
            )!;

        /// <summary>Fetches <paramref name="url"/> from the page and parses what <c>/echo</c> received.</summary>
        public async Task<Echo> FetchEchoAsync(string url, object? init = null)
        {
            var text = await Context.EvaluateAsync<string>(
                "([target, options]) => fetch(target, options ?? undefined).then((reply) => reply.text())",
                new[] { url, init }
            );
            return JsonSerializer.Deserialize<Echo>(text!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        }

        /// <summary>
        /// The failure the route handler reported as the handle's error event, once the handlers ran.
        /// Upstream's <c>reportedFailure</c>, which flushes the surface and reads its error events.
        /// </summary>
        public async Task<E2EException?> ReportedFailureAsync()
        {
            try
            {
                await FlushAsync();
                return null;
            }
            catch (E2EException ex)
            {
                return ex;
            }
        }
    }
}
