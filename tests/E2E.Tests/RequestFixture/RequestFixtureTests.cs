// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Core;

namespace E2E.Tests.RequestFixture;

/// <summary>
/// Upstream: <c>packages/e2e/tests/integration/request-fixture.test.ts</c>, <c>describe('request fixture')</c>: HTTP calls from a test and
/// its hooks, each one a step on the running budget. The run is the in-memory one, so the report is not a report document and its schema
/// is not checked.
/// </summary>
public sealed class RequestFixtureTests : IAsyncLifetime
{
    private RequestApiServer _api = null!;

    public Task InitializeAsync()
    {
        _api = RequestApiServer.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private string ApiConfig(Action<JsonObject>? more = null)
    {
        var config = new JsonObject
        {
            ["targets"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "fake",
                    ["app"] = new JsonObject { ["url"] = _api.Url },
                }
            ),
        };
        more?.Invoke(config);
        return config.ToJsonString();
    }

    private static async Task<RunOutcome> RunAsync(string config, params InMemoryTest[] tests)
    {
        var project = RunProject.CreateProject();
        try
        {
            return await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = config,
                    Tests = tests,
                }
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static E2E.Reports.ReportError? ErrorOf(RunOutcome outcome, string title) =>
        RunProject.ResultByTitle(outcome, title).Attempts[0].Error;

    private static IReadOnlyList<E2E.Reports.ReportStep> StepsOf(RunOutcome outcome, string title) =>
        RunProject.ResultByTitle(outcome, title).Attempts[0].Steps;

    [Fact]
    public async Task Sends_calls_against_the_app_URL_records_each_as_a_step_and_returns_a_Fetch_Response()
    {
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("creates an order", async session =>
            {
                var request = session.Request;
                var created = await request.PostAsync(
                    "/api/orders?ref=r1",
                    new APIRequestOptions
                    {
                        Json = new Dictionary<string, object?> { ["sku"] = "A1" },
                        Headers = new Dictionary<string, RequestHeaderValue> { ["authorization"] = "Bearer t" },
                    }
                );
                Expect.That(created.Status).ToBe(201);
                Expect.That(created.Url).ToBe($"{_api.Url}/api/orders?ref=r1");
                var createdJson = JsonNode.Parse(await created.TextAsync())!;
                Expect.That(createdJson["received"]!.ToJsonString()).ToBe("""{"sku":"A1"}""");
                Expect.That(createdJson["contentType"]!.GetValue<string>()).ToBe("application/json");
                Expect.That(createdJson["query"]!.GetValue<string>()).ToBe("?ref=r1");
                Expect.That(createdJson["auth"]!.GetValue<string>()).ToBe("Bearer t");
                var cookies = await request.GetAsync("/api/cookies");
                Expect.That(cookies.Headers.GetSetCookie()).ToEqual(new[] { "a=1", "b=2" });
                Expect.That((await request.GetAsync("/api/proto")).Headers.Get("__proto__")).ToBe("kept");
                var copy = cookies.Clone();
                Expect.That(await cookies.TextAsync()).ToBe("ok");
                Expect.That(await copy.BytesAsync()).ToEqual("ok"u8.ToArray());
                var missing = await request.FetchAsync(
                    "/api/missing",
                    new APIRequestFetchOptions { Method = "delete" }
                );
                Expect.That(missing.Status).ToBe(404);
                Expect.That(await missing.TextAsync()).ToBe("DELETE");
                foreach (
                    var (expected, call) in new (string, Func<string, APIRequestOptions?, Task<Response>>)[]
                    {
                        ("PUT", (url, options) => request.PutAsync(url, options)),
                        ("PATCH", (url, options) => request.PatchAsync(url, options)),
                        ("DELETE", (url, options) => request.DeleteAsync(url, options)),
                    }
                )
                {
                    var echoed = await call("/api/echo", null);
                    Expect.That(JsonNode.Parse(await echoed.TextAsync())!["method"]!.GetValue<string>()).ToBe(expected);
                }

                Expect.That((await request.HeadAsync("/api/echo")).Headers.Get("x-method")).ToBe("HEAD");
                var posted = await request.PostAsync(
                    "/api/echo",
                    new APIRequestOptions
                    {
                        Body = new StringContent("{\"raw\":1}"),
                        Headers = new Dictionary<string, RequestHeaderValue>
                        {
                            ["cookie"] = "session=abc",
                            ["connection"] = "Close",
                        },
                    }
                );
                var echoedPost = JsonNode.Parse(await posted.TextAsync())!;
                Expect.That(echoedPost["method"]!.GetValue<string>()).ToBe("POST");
                Expect.That(echoedPost["cookie"]!.GetValue<string>()).ToBe("session=abc");
                Expect.That(echoedPost["connection"]!.GetValue<string>()).ToBe("close");
                Expect.That(echoedPost["contentType"]!.GetValue<string>()).ToBe("text/plain;charset=UTF-8");
                var encodingOnly = await request.GetAsync(
                    "/api/echo",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue> { ["accept-encoding"] = "gzip" },
                    }
                );
                var encodingJson = JsonNode.Parse(await encodingOnly.TextAsync())!;
                Expect.That(encodingJson["acceptEncoding"]!.GetValue<string>()).ToBe("gzip");
                Expect.That(encodingJson["range"]).ToBeNull();
                var rangeOnly = await request.GetAsync(
                    "/api/echo",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue> { ["range"] = "bytes=0-9" },
                    }
                );
                Expect
                    .That(JsonNode.Parse(await rangeOnly.TextAsync())!["range"]!.GetValue<string>())
                    .ToBe("bytes=0-9");
            }));
        var createdResult = RunProject.ResultByTitle(outcome, "creates an order");
        Expect.That(createdResult.Status).ToBe(E2E.Reports.ResultStatus.Passed);
        Expect
            .That(
                createdResult.Attempts[0].Steps.Select(step => (step.Kind, step.Api, step.Label, step.Status)).ToArray()
            )
            .ToEqual(
                new (E2E.Reports.StepKind, string, string, E2E.Reports.StepStatus)[]
                {
                    (E2E.Reports.StepKind.Resource, "request.post", "POST /api/orders", E2E.Reports.StepStatus.Passed),
                    (E2E.Reports.StepKind.Resource, "request.get", "GET /api/cookies", E2E.Reports.StepStatus.Passed),
                    (E2E.Reports.StepKind.Resource, "request.get", "GET /api/proto", E2E.Reports.StepStatus.Passed),
                    (
                        E2E.Reports.StepKind.Resource,
                        "request.fetch",
                        "DELETE /api/missing",
                        E2E.Reports.StepStatus.Passed
                    ),
                    (E2E.Reports.StepKind.Resource, "request.put", "PUT /api/echo", E2E.Reports.StepStatus.Passed),
                    (E2E.Reports.StepKind.Resource, "request.patch", "PATCH /api/echo", E2E.Reports.StepStatus.Passed),
                    (
                        E2E.Reports.StepKind.Resource,
                        "request.delete",
                        "DELETE /api/echo",
                        E2E.Reports.StepStatus.Passed
                    ),
                    (E2E.Reports.StepKind.Resource, "request.head", "HEAD /api/echo", E2E.Reports.StepStatus.Passed),
                    (E2E.Reports.StepKind.Resource, "request.post", "POST /api/echo", E2E.Reports.StepStatus.Passed),
                    (E2E.Reports.StepKind.Resource, "request.get", "GET /api/echo", E2E.Reports.StepStatus.Passed),
                    (E2E.Reports.StepKind.Resource, "request.get", "GET /api/echo", E2E.Reports.StepStatus.Passed),
                }
            );
    }

    [Fact]
    public async Task Follows_redirects_by_default_returns_the_3xx_response_on_redirect_manual_and_fails_on_redirect_error()
    {
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("redirect modes", async session =>
            {
                var request = session.Request;
                var followed = await request.GetAsync("/api/redirect");
                Expect.That(followed.Status).ToBe(200);
                Expect.That(followed.Redirected).ToBe(true);
                Expect.That(followed.Url).ToBe($"{_api.Url}/api/ok");
                Expect.That(followed.Headers.GetSetCookie()).ToEqual(Array.Empty<string>());
                Expect.That(await followed.TextAsync()).ToBe("ok");
                var explicitFollow = await request.GetAsync(
                    "/api/redirect",
                    new APIRequestOptions { Redirect = RequestRedirect.Follow }
                );
                Expect.That(explicitFollow.Status).ToBe(200);
                Expect.That(explicitFollow.Url).ToBe($"{_api.Url}/api/ok");
                var manual = await request.GetAsync(
                    "/api/redirect#section",
                    new APIRequestOptions { Redirect = RequestRedirect.Manual }
                );
                Expect.That(manual.Status).ToBe(302);
                Expect.That(manual.Redirected).ToBe(false);
                Expect.That(manual.Url).ToBe($"{_api.Url}/api/redirect");
                Expect.That(manual.Headers.Get("location")).ToBe("/api/ok");
                Expect.That(manual.Headers.GetSetCookie()).ToEqual(new[] { "sid=1; Path=/", "csrf=2; Path=/" });
                Expect.That(await manual.TextAsync()).ToBe("redirecting");
                var okWithError = await request.GetAsync(
                    "/api/ok",
                    new APIRequestOptions { Redirect = RequestRedirect.Error }
                );
                Expect.That(okWithError.Status).ToBe(200);
            }), new InMemoryTest("redirect error on redirect", session => session.Request.GetAsync("/api/redirect", new APIRequestOptions { Redirect = RequestRedirect.Error })));
        Expect.That(ErrorOf(outcome, "redirect modes")).ToBeNull();
        var redirectError = ErrorOf(outcome, "redirect error on redirect");
        Expect.That(redirectError?.Code).ToBe("ACTION_FAILED");
        Expect.That(redirectError?.Message).ToBe("GET /api/redirect refused a redirect (HTTP 302)");
    }

    [Fact]
    public async Task Follows_a_redirect_loop_back_to_the_requested_URL_and_reports_redirected()
    {
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("redirect loop", async session =>
            {
                var looped = await session.Request.GetAsync("/api/redirect-loop");
                Expect.That(looped.Status).ToBe(200);
                Expect.That(looped.Redirected).ToBe(true);
                Expect.That(looped.Url).ToBe($"{_api.Url}/api/redirect-loop");
                Expect.That(await looped.TextAsync()).ToBe("ok");
                Expect.That(_api.Paths.Count(path => path == "/api/redirect-loop")).ToBe(2);
            }));
        Expect.That(ErrorOf(outcome, "redirect loop")).ToBeNull();
    }

    [Fact]
    public async Task Follows_Fetch_redirect_rules_for_methods_bodies_and_cross_origin_headers()
    {
        await using var other = RequestApiServer.Start();
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("redirect rules", async session =>
            {
                var moved = await session.Request.PostAsync(
                    "/api/redirect-301",
                    new APIRequestOptions { Body = new StringContent("gone") }
                );
                var movedEcho = JsonNode.Parse(await moved.TextAsync())!;
                Expect.That((moved.Status, moved.Redirected, moved.Url)).ToBe((200, true, $"{_api.Url}/api/echo"));
                Expect.That(movedEcho["method"]!.GetValue<string>()).ToBe("GET");
                Expect.That(movedEcho["contentType"]).ToBeNull();
                var kept = await session.Request.PutAsync(
                    "/api/redirect-302",
                    new APIRequestOptions { Body = new StringContent("kept") }
                );
                var keptEcho = JsonNode.Parse(await kept.TextAsync())!;
                Expect.That(keptEcho["method"]!.GetValue<string>()).ToBe("PUT");
                Expect.That(keptEcho["contentType"]!.GetValue<string>()).ToBe("text/plain;charset=UTF-8");
                var seeOther = await session.Request.PutAsync(
                    "/api/redirect-303",
                    new APIRequestOptions { Body = new StringContent("gone") }
                );
                var seeOtherEcho = JsonNode.Parse(await seeOther.TextAsync())!;
                Expect.That(seeOtherEcho["method"]!.GetValue<string>()).ToBe("GET");
                Expect.That(seeOtherEcho["contentType"]).ToBeNull();
                var permanent = JsonNode
                    .Parse(
                        await (
                            await session.Request.PostAsync(
                                "/api/redirect-308",
                                new APIRequestOptions { Body = new StringContent("kept") }
                            )
                        ).TextAsync()
                    )!
                    .AsObject();
                Expect.That(permanent["url"]!.GetValue<string>()).ToBe("/api/raw");
                Expect
                    .That(
                        System.Text.Encoding.UTF8.GetString(
                            Convert.FromBase64String(permanent["body"]!.GetValue<string>())
                        )
                    )
                    .ToBe("kept");
                var externalTo = Uri.EscapeDataString($"{other.Url}/api/raw");
                var external = await session.Request.GetAsync(
                    $"/api/redirect-external?to={externalTo}",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue>
                        {
                            ["authorization"] = "Bearer t",
                            ["cookie"] = "a=1",
                            ["x-kept"] = "1",
                        },
                    }
                );
                var externalRaw = JsonNode.Parse(await external.TextAsync())!;
                var externalRawHeaders = externalRaw["rawHeaders"]!
                    .AsArray()
                    .Select(node => node!.GetValue<string>())
                    .ToArray();
                var externalHeaders = externalRawHeaders
                    .Where((_, index) => index % 2 == 0)
                    .Select(name => name.ToLowerInvariant())
                    .ToArray();
                Expect.That((external.Redirected, external.Url)).ToBe((true, $"{other.Url}/api/raw"));
                Expect.That(externalHeaders).Not.ToContain("authorization");
                Expect.That(externalHeaders).Not.ToContain("cookie");
                Expect.That(externalHeaders).ToContain("x-kept");
                var contentOnly = JsonNode
                    .Parse(
                        await (
                            await session.Request.PostAsync(
                                "/api/redirect-303-raw",
                                new APIRequestOptions
                                {
                                    Body = new StringContent("gone"),
                                    Headers = new Dictionary<string, RequestHeaderValue>
                                    {
                                        ["content-disposition"] = "attachment",
                                    },
                                }
                            )
                        ).TextAsync()
                    )!
                    .AsObject();
                var contentRawHeaders = contentOnly["rawHeaders"]!
                    .AsArray()
                    .Select(node => node!.GetValue<string>())
                    .ToArray();
                var contentHeaders = contentRawHeaders
                    .Where((_, index) => index % 2 == 0)
                    .Select(name => name.ToLowerInvariant())
                    .ToArray();
                Expect.That(contentHeaders).ToContain("content-disposition");
                Expect.That(contentHeaders).Not.ToContain("content-type");
                Expect
                    .That(Convert.FromBase64String(contentOnly["body"]!.GetValue<string>()))
                    .ToEqual(Array.Empty<byte>());
            }));
        Expect.That(ErrorOf(outcome, "redirect rules")).ToBeNull();
    }

    [Fact]
    public async Task Refuses_a_redirect_chain_past_Fetch_20_redirect_limit()
    {
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("redirect limit", async session =>
            {
                APIRequestError? failure = null;
                try
                {
                    await session.Request.GetAsync("/api/redirect-infinite");
                }
                catch (APIRequestError caught)
                {
                    failure = caught;
                }

                Expect.That(failure?.Kind).ToBe(APIRequestErrorKind.Network);
                Expect
                    .That(failure?.Message)
                    .ToBe("GET /api/redirect-infinite failed: fetch failed: redirect count exceeded");
            }));
        Expect.That(ErrorOf(outcome, "redirect limit")).ToBeNull();
        Expect.That(_api.Paths.Count(path => path == "/api/redirect-infinite")).ToBe(21);
    }

    [Fact]
    public async Task Adds_params_after_the_query_the_URL_has_sends_repeated_headers_as_one_and_reports_ok_and_statusText()
    {
        const string placeholder = "params-placeholder-7343";
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("params", async session =>
            {
                var request = session.Request;
                async Task<(string Sent, string Url)> Asked(
                    string url,
                    IEnumerable<KeyValuePair<string, RequestParamValue>>? entries = null,
                    string? query = null
                )
                {
                    var response = await request.GetAsync(
                        url,
                        new APIRequestOptions { Params = entries, Query = query }
                    );
                    var raw = JsonNode.Parse(await response.TextAsync())!;
                    return (raw["url"]!.GetValue<string>(), response.Url);
                }

                var typed = await Asked(
                    "/api/raw?a=%20b&flag&c=1+2",
                    new Dictionary<string, RequestParamValue>
                    {
                        ["z"] = "x y",
                        ["n"] = 3,
                        ["on"] = true,
                        ["k&"] = "=",
                    }
                );
                Expect.That(typed.Sent).ToBe("/api/raw?a=%20b&flag&c=1+2&z=x+y&n=3&on=true&k%26=%3D");
                Expect
                    .That(
                        (
                            await Asked(
                                "/api/raw",
                                new List<KeyValuePair<string, RequestParamValue>> { new("id", "1"), new("id", "2") }
                            )
                        ).Sent
                    )
                    .ToBe("/api/raw?id=1&id=2");
                Expect
                    .That((await Asked("/api/raw", new Dictionary<string, RequestParamValue>())).Sent)
                    .ToBe("/api/raw");
                Expect
                    .That((await Asked("/api/raw?kept=%20", query: "?flag&q=a%20b&plus=1+1")).Sent)
                    .ToBe("/api/raw?kept=%20&flag&q=a%20b&plus=1+1");
                Expect.That((await Asked("/api/raw", query: "page=2")).Sent).ToBe("/api/raw?page=2");
                Expect.That((await Asked("/api/raw", query: "")).Sent).ToBe("/api/raw");
                Expect.That((await Asked("/api/raw", query: "?")).Sent).ToBe("/api/raw");
                Expect.That((await Asked("/api/raw?p=1", query: "?\t\r\n")).Sent).ToBe("/api/raw?p=1");
                Expect.That((await Asked("/api/raw", query: "\n")).Sent).ToBe("/api/raw");
                Expect.That((await Asked("/api/raw", query: " ")).Sent).ToBe("/api/raw?%20");
                Expect.That((await Asked("/api/raw", query: "??field=1")).Sent).ToBe("/api/raw??field=1");
                Expect.That((await Asked("/api/raw?p=0", query: "??field=1")).Sent).ToBe("/api/raw?p=0&?field=1");
                Expect
                    .That((await Asked("/api/raw?", new Dictionary<string, RequestParamValue> { ["a"] = "" })).Sent)
                    .ToBe("/api/raw?a=");
                Expect
                    .That((await Asked("/api/raw?a=1&", new Dictionary<string, RequestParamValue> { ["b"] = 2 })).Sent)
                    .ToBe("/api/raw?a=1&b=2");
                Expect.That((await Asked("/api/raw?a=1&", query: "b=2")).Sent).ToBe("/api/raw?a=1&b=2");
                var fragment = await Asked(
                    $"{_api.Url}/api/raw#top",
                    new Dictionary<string, RequestParamValue> { ["token"] = placeholder }
                );
                Expect.That(fragment.Sent).ToBe($"/api/raw?token={placeholder}");
                Expect.That(fragment.Url).ToBe($"{_api.Url}/api/raw?token={placeholder}");
                var posted = await request.PostAsync(
                    "/api/raw",
                    new APIRequestOptions
                    {
                        Params = new Dictionary<string, RequestParamValue> { ["dry"] = true },
                        Json = new Dictionary<string, object?> { ["a"] = 1 },
                    }
                );
                Expect
                    .That(JsonNode.Parse(await posted.TextAsync())!["url"]!.GetValue<string>())
                    .ToBe("/api/raw?dry=true");
            }), new InMemoryTest("headers", async session =>
            {
                var request = session.Request;
                async Task<string[]> ValuesOf(
                    IEnumerable<KeyValuePair<string, RequestHeaderValue>> headers,
                    string name
                )
                {
                    var response = await request.GetAsync("/api/raw", new APIRequestOptions { Headers = headers });
                    var raw = JsonNode.Parse(await response.TextAsync())!.AsObject();
                    var list = raw["rawHeaders"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray();
                    var values = new List<string>();
                    for (var index = 0; index + 1 < list.Length; index += 2)
                    {
                        if (string.Equals(list[index], name, StringComparison.OrdinalIgnoreCase))
                        {
                            values.Add(list[index + 1]);
                        }
                    }

                    return [.. values];
                }

                Expect
                    .That(
                        await ValuesOf(
                            new Dictionary<string, RequestHeaderValue> { ["X-Tag"] = "a", ["x-tag"] = "b" },
                            "x-tag"
                        )
                    )
                    .ToEqual(new[] { "a, b" });
                Expect
                    .That(
                        await ValuesOf(
                            new Dictionary<string, RequestHeaderValue>
                            {
                                ["accept"] = "text/a",
                                ["Accept"] = "text/b",
                                ["ACCEPT"] = "text/c",
                            },
                            "accept"
                        )
                    )
                    .ToEqual(new[] { "text/a, text/b, text/c" });
                Expect
                    .That(
                        await ValuesOf(
                            new Dictionary<string, RequestHeaderValue> { ["cookie"] = "a=1", ["Cookie"] = "b=2" },
                            "cookie"
                        )
                    )
                    .ToEqual(new[] { "a=1; b=2" });
                var entries = new List<KeyValuePair<string, RequestHeaderValue>>
                {
                    new("X-Tag", "a"),
                    new("x-tag", "b"),
                    new("cookie", "a=1"),
                    new("Cookie", "b=2"),
                    new("authorization", "Bearer t"),
                };
                Expect.That(await ValuesOf(entries, "x-tag")).ToEqual(new[] { "a, b" });
                Expect.That(await ValuesOf(entries, "cookie")).ToEqual(new[] { "a=1; b=2" });
                Expect.That(await ValuesOf(entries, "authorization")).ToEqual(new[] { "Bearer t" });
                var built = new List<KeyValuePair<string, RequestHeaderValue>>
                {
                    new("accept", "text/a"),
                    new("Accept", "text/b"),
                };
                Expect.That(await ValuesOf(built, "accept")).ToEqual(new[] { "text/a, text/b" });
                Expect
                    .That(await ValuesOf(new List<KeyValuePair<string, RequestHeaderValue>>(), "x-tag"))
                    .ToEqual(Array.Empty<string>());
                Expect
                    .That(
                        await ValuesOf(
                            new List<KeyValuePair<string, RequestHeaderValue>> { new("connection", "Close") },
                            "connection"
                        )
                    )
                    .ToEqual(new[] { "close" });
            }), new InMemoryTest("ok and statusText", async session =>
            {
                var request = session.Request;
                var created = await request.PostAsync(
                    "/api/orders",
                    new APIRequestOptions { Json = new Dictionary<string, object?> { ["sku"] = "A1" } }
                );
                Expect.That((created.Status, created.Ok, created.StatusText)).ToBe((201, true, "Created"));
                var missing = await request.GetAsync("/api/missing");
                Expect.That((missing.Status, missing.Ok, missing.StatusText)).ToBe((404, false, "Not Found"));
                var redirect = await request.GetAsync(
                    "/api/redirect",
                    new APIRequestOptions { Redirect = RequestRedirect.Manual }
                );
                Expect.That((redirect.Status, redirect.Ok, redirect.StatusText)).ToBe((302, false, "Found"));
                Expect.That(created).ToBeOK();
                Expect.That(missing).Not.ToBeOK();
            }));
        foreach (var title in new[] { "params", "headers", "ok and statusText" })
        {
            var result = RunProject.ResultByTitle(outcome, title);
            Expect.That(result.Status).ToBe(E2E.Reports.ResultStatus.Passed);
        }

        Expect
            .That(StepsOf(outcome, "params").Select(step => step.Label).ToArray())
            .ToEqual(
                new[] { "GET /api/raw", "GET /api/raw", "GET /api/raw", "GET /api/raw" }
                    .Concat(Enumerable.Repeat("GET /api/raw", 12))
                    .Append("POST /api/raw")
                    .ToArray()
            );
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain(placeholder);
    }

    [Fact]
    public async Task Waits_past_the_action_timeout_with_timeout_0()
    {
        var outcome = await RunAsync(
            ApiConfig(config => config["actionTimeout"] = 300),
            new InMemoryTest("no own timeout", async session =>
            {
                var response = await session.Request.GetAsync(
                    "/api/slow",
                    new APIRequestOptions { Timeout = TimeSpan.Zero }
                );
                Expect.That(await response.TextAsync()).ToBe("slow");
            }),
            new InMemoryTest("the action timeout", session => session.Request.GetAsync("/api/slow"))
        );
        var unbounded = RunProject.ResultByTitle(outcome, "no own timeout");
        Expect.That(unbounded.Status).ToBe(E2E.Reports.ResultStatus.Passed);
        Expect
            .That(ErrorOf(outcome, "the action timeout")?.Message)
            .ToContain("GET /api/slow exceeded its timeout of 300ms");
    }

    [Fact]
    public async Task Keeps_a_configured_secret_out_of_the_step_label_and_the_failure()
    {
        const string secret = "tok-secret-4711";
        var outcome = await RunAsync(
            ApiConfig(config => config["secrets"] = new JsonObject { ["TOKEN"] = secret }),
            new InMemoryTest("leaks nothing", async session =>
            {
                var response = await session.Request.GetAsync($"/api/missing/{secret}");
                Expect.That(response.Status).ToBe(200);
            })
        );
        var attempt = RunProject.ResultByTitle(outcome, "leaks nothing").Attempts[0];
        Expect.That(attempt.Error?.Code).ToBe("ASSERTION_FAILED");
        Expect
            .That(attempt.Steps.Select(step => step.Label).ToArray())
            .ToEqual(new[] { "GET /api/missing/<secret:TOKEN>" });
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain(secret);
    }

    [Fact]
    public async Task Partial_Cuts_a_step_label_to_what_the_report_admits_and_sends_the_whole_URL()
    {
        var longPath = "/files/" + new string('x', 9000);
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("a long path", async session =>
            {
                var response = await session.Request.GetAsync(longPath);
                Expect.That(response.Status).ToBe(404);
            }));
        // The port's in-memory outcome is the wire report, so its step label is already cut at 8192; the recorder's own raw label is not exposed.
        var reported = ReportedRequestSteps(outcome.Document!);
        Expect.That(reported[0].Label).ToHaveLength(8192);
        Expect.That(reported[0].Label.EndsWith('…')).ToBe(true);
        Expect.That(_api.Paths).ToContain(longPath);
    }

    [Fact]
    public async Task Partial_Redacts_a_secret_before_it_cuts_a_long_label_so_no_part_of_it_is_shown()
    {
        const string secret = "zq-straddle-secret-7731";
        var path = "/files/" + new string('x', 8170) + secret;
        var outcome = await RunAsync(
            ApiConfig(config => config["secrets"] = new JsonObject { ["TOKEN"] = secret }),
            new InMemoryTest("a secret across the cut", session => session.Request.GetAsync(path))
        );
        var reported = ReportedRequestSteps(outcome.Document!);
        Expect.That(reported[0].Label).ToHaveLength(8192);
        Expect.That(reported[0].Label).Not.ToContain(secret[..10]);
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain(secret[..10]);
    }

    [Fact]
    public async Task Partial_Sends_a_form_a_multipart_form_and_bytes_as_fetch_does_each_as_it_was_when_the_call_was_made()
    {
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("bodies", async session =>
            {
                var request = session.Request;
                async Task<JsonObject> Sent(
                    HttpContent body,
                    IEnumerable<KeyValuePair<string, RequestHeaderValue>>? headers = null
                )
                {
                    var response = await request.PostAsync(
                        "/api/raw",
                        new APIRequestOptions { Body = body, Headers = headers }
                    );
                    return JsonNode.Parse(await response.TextAsync())!.AsObject();
                }

                byte[] BytesOf(JsonObject raw) => Convert.FromBase64String(raw["body"]!.GetValue<string>());
                string TextOf(JsonObject raw) => System.Text.Encoding.UTF8.GetString(BytesOf(raw));

                var form = await Sent(
                    new FormUrlEncodedContent(new Dictionary<string, string> { ["a"] = "1 2", ["b"] = "ż" })
                );
                Expect
                    .That(form["contentType"]!.GetValue<string>())
                    .ToBe("application/x-www-form-urlencoded;charset=UTF-8");
                Expect.That(TextOf(form)).ToBe("a=1+2&b=%C5%BC");
                var customForm = await Sent(
                    new FormUrlEncodedContent(new Dictionary<string, string> { ["a"] = "1" }),
                    new Dictionary<string, RequestHeaderValue> { ["Content-Type"] = "application/x-custom" }
                );
                Expect.That(customForm["contentType"]!.GetValue<string>()).ToBe("application/x-custom");

                var multipart = new MultipartFormDataContent();
                multipart.Add(new StringContent("Report"), "title");
                var file = new ByteArrayContent([0, 255, 10, 13]);
                file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-report");
                multipart.Add(file, "file", "report.bin");
                var parts = await Sent(multipart);
                var partsType = parts["contentType"]!.GetValue<string>();
                Expect
                    .That(System.Text.RegularExpressions.Regex.IsMatch(partsType, "^multipart/form-data; boundary="))
                    .ToBe(true);
                var parsed = ParseMultipart(BytesOf(parts), partsType);
                Expect.That(parsed.Keys.ToArray()).ToEqual(new[] { "title", "file" });
                Expect.That(System.Text.Encoding.UTF8.GetString(parsed["title"].Bytes)).ToBe("Report");
                Expect.That(parsed["file"].Name).ToBe("report.bin");
                Expect.That(parsed["file"].Type).ToBe("application/x-report");
                Expect.That(parsed["file"].Bytes).ToEqual(new byte[] { 0, 255, 10, 13 });

                var typed = await Sent(new ByteArrayContent([0, 255, 128]));
                Expect.That(BytesOf(typed)).ToEqual(new byte[] { 0, 255, 128 });
                Expect.That(typed["contentType"]).ToBeNull();
                Expect
                    .That(TextOf(await Sent(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("from a buffer")))))
                    .ToBe("from a buffer");
                Expect
                    .That(BytesOf(await Sent(new ByteArrayContent(new byte[] { 9, 1, 2, 9 }[1..3]))))
                    .ToEqual(new byte[] { 1, 2 });
                Expect.That(BytesOf(await Sent(new ByteArrayContent([1, 2])))).ToEqual(new byte[] { 1, 2 });
                Expect.That(BytesOf(await Sent(new ByteArrayContent([8, 9])))).ToEqual(new byte[] { 8, 9 });
                Expect.That(BytesOf(await Sent(new ByteArrayContent([])))).ToEqual(Array.Empty<byte>());
                var blob = await Sent(Blob("png", "image/png"));
                Expect.That(TextOf(blob)).ToBe("png");
                Expect.That(blob["contentType"]!.GetValue<string>()).ToBe("image/png");
                Expect.That((await Sent(Blob("x", null)))["contentType"]).ToBeNull();
                Expect
                    .That(
                        (
                            await Sent(
                                Blob(new byte[] { 1 }, null),
                                new Dictionary<string, RequestHeaderValue>
                                {
                                    ["content-type"] = "application/octet-stream",
                                }
                            )
                        )["contentType"]!.GetValue<string>()
                    )
                    .ToBe("application/octet-stream");

                // What the test changes meanwhile is not what the call named.
                var bytes = new byte[] { 1, 2, 3 };
                var pendingBytes = request.PostAsync(
                    "/api/raw",
                    new APIRequestOptions { Body = new ByteArrayContent(bytes) }
                );
                Array.Fill(bytes, (byte)7);
                var sentBytes = JsonNode.Parse(await (await pendingBytes).TextAsync())!.AsObject();
                Expect.That(BytesOf(sentBytes)).ToEqual(new byte[] { 1, 2, 3 });
                var growing = new MultipartFormDataContent();
                growing.Add(new StringContent("1"), "first");
                var pendingForm = request.PostAsync("/api/raw", new APIRequestOptions { Body = growing });
                growing.Add(new StringContent("2"), "late");
                var sentForm = JsonNode.Parse(await (await pendingForm).TextAsync())!.AsObject();
                Expect
                    .That(ParseMultipart(BytesOf(sentForm), sentForm["contentType"]!.GetValue<string>()).Keys.ToArray())
                    .ToEqual(new[] { "first" });
                var fields = new Dictionary<string, string> { ["first"] = "1" };
                var query = new FormUrlEncodedContent(fields);
                var pendingQuery = request.PostAsync("/api/raw", new APIRequestOptions { Body = query });
                fields["late"] = "2";
                Expect
                    .That(
                        System.Text.Encoding.UTF8.GetString(
                            BytesOf(JsonNode.Parse(await (await pendingQuery).TextAsync())!.AsObject())
                        )
                    )
                    .ToBe("first=1");

                var again = new MultipartFormDataContent();
                again.Add(new StringContent("yes"), "kept");
                var redirected = JsonNode
                    .Parse(
                        await (
                            await request.PostAsync("/api/redirect-post", new APIRequestOptions { Body = again })
                        ).TextAsync()
                    )!
                    .AsObject();
                Expect.That(redirected["url"]!.GetValue<string>()).ToBe("/api/raw");
                var keptAgain = ParseMultipart(BytesOf(redirected), redirected["contentType"]!.GetValue<string>());
                Expect.That(System.Text.Encoding.UTF8.GetString(keptAgain["kept"].Bytes)).ToBe("yes");
            }));
        var bodies = RunProject.ResultByTitle(outcome, "bodies");
        Expect.That(bodies.Status).ToBe(E2E.Reports.ResultStatus.Passed);
    }

    [Fact]
    public async Task Takes_an_absolute_URL_on_a_target_with_no_app_URL_and_names_the_missing_app_URL_for_a_path()
    {
        var config = new JsonObject { ["targets"] = new JsonArray(new JsonObject { ["name"] = "api" }) }.ToJsonString();
        var outcome = await RunAsync(config, new InMemoryTest("absolute", async session =>
            {
                var response = await session.Request.GetAsync($"{_api.Url}/api/ok?x=1");
                Expect.That(response.Status).ToBe(200);
            }), new InMemoryTest("a malformed absolute URL", session => session.Request.GetAsync("http://[invalid")), new InMemoryTest("relative", session => session.Request.GetAsync("/api/ok?token=query-placeholder-6021")), new InMemoryTest("another scheme", session => session.Request.GetAsync("file:///etc/hosts")), new InMemoryTest("a blank page", session => session.Request.GetAsync("about:blank")));
        var absolute = RunProject.ResultByTitle(outcome, "absolute");
        Expect.That(absolute.Status).ToBe(E2E.Reports.ResultStatus.Passed);
        Expect
            .That(absolute.Attempts[0].Steps.Select(step => step.Label).ToArray())
            .ToEqual(new[] { $"GET {_api.Url}/api/ok" });
        var relative = ErrorOf(outcome, "relative");
        Expect.That(relative?.Code).ToBe("APP_URL_REQUIRED");
        Expect.That(relative?.Message).ToContain("request: a path needs an app URL");
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain("query-placeholder-6021");
        Expect.That(ErrorOf(outcome, "another scheme")?.Code).ToBe("POLICY_DENIED");
        var malformed = ErrorOf(outcome, "a malformed absolute URL");
        Expect.That(malformed?.Code).ToBe("POLICY_DENIED");
        Expect.That(malformed?.Message).ToBe("request: malformed URL");
        var blank = ErrorOf(outcome, "a blank page");
        Expect.That(blank?.Code).ToBe("POLICY_DENIED");
        Expect.That(blank?.Message).ToBe("request: a URL must be a path or an absolute http(s) URL");
    }

    [Fact]
    public async Task Partial_Refuses_a_malformed_call_before_sending_it_and_names_a_network_failure()
    {
        var closed = FreePort();
        const string placeholder = "unregistered-placeholder-5150";
        var outcome = await RunAsync(
            ApiConfig(config => config["secrets"] = new JsonObject { ["TOKEN"] = "request-sink-secret" }),
            new InMemoryTest("a GET with a body", session =>
                session.Request.GetAsync(
                    "/api/ok",
                    new APIRequestOptions { Json = new Dictionary<string, object?> { ["a"] = 1 } }
                )
            ),
            new InMemoryTest("json and body", session => session.Request.PostAsync(
                    "/api/orders",
                    new APIRequestOptions
                    {
                        Json = new Dictionary<string, object?> { ["a"] = 1 },
                        Body = new StringContent("x"),
                    }
                )),
            new InMemoryTest("a method with a space", session =>
                session.Request.FetchAsync("/api/ok", new APIRequestFetchOptions { Method = "GET X" })
            ),
            new InMemoryTest("a refused connection", session =>
                session.Request.GetAsync($"http://127.0.0.1:{closed}/api/ok")
            ),
            new InMemoryTest("a refused connection on localhost", session =>
                session.Request.GetAsync($"http://localhost:{closed}/api/ok")
            ),
            new InMemoryTest("a content-length header", session =>
                session.Request.PostAsync(
                    "/api/refused-options",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue> { ["content-length"] = "1" },
                    }
                )
            ),
            new InMemoryTest("a host header", session =>
                session.Request.GetAsync(
                    "/api/refused-options",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue> { ["Host"] = "tenant-a.example.test" },
                    }
                )
            ),
            new InMemoryTest("a header fetch sets itself", session =>
                session.Request.GetAsync(
                    "/api/refused-options",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue> { ["Sec-Fetch-Mode"] = "navigate" },
                    }
                )
            ),
            new InMemoryTest("a header fetch refuses", session => session.Request.PostAsync(
                    "/api/refused-options",
                    new APIRequestOptions
                    {
                        Body = new StringContent("a"),
                        Headers = new Dictionary<string, RequestHeaderValue> { ["Transfer-Encoding"] = "chunked" },
                    }
                )),
            new InMemoryTest("a connection header fetch would replace", session =>
                session.Request.GetAsync(
                    "/api/refused-options",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue> { ["connection"] = "upgrade" },
                    }
                )
            ),
            new InMemoryTest("an expect header", session => session.Request.PostAsync(
                    "/api/refused-options",
                    new APIRequestOptions
                    {
                        Body = new StringContent("a"),
                        Headers = new Dictionary<string, RequestHeaderValue> { ["Expect"] = "100-continue" },
                    }
                )),
            new InMemoryTest("accept-encoding with range", session => session.Request.GetAsync(
                    "/api/refused-options",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue>
                        {
                            ["Range"] = "bytes=0-9",
                            ["Accept-Encoding"] = "gzip, identity;q=0",
                        },
                    }
                )),
            new InMemoryTest("a body that is not JSON", async session =>
            {
                var response = await session.Request.GetAsync("/api/ok");
                await response.JsonAsync<JsonNode>();
            }),
            new InMemoryTest("a refusal is a rejected promise and a failed step", async session =>
            {
                var settled = await session
                    .Request.GetAsync("/api/ok", new APIRequestOptions { Body = new StringContent("raw") })
                    .ContinueWith(
                        task => task.IsFaulted ? ((E2EException)task.Exception!.InnerException!).Code : "sent",
                        TaskScheduler.Default
                    );
                if (settled != "INVALID_ARGUMENT")
                {
                    throw new InvalidOperationException("settled as " + settled);
                }
            }),
            new InMemoryTest("a header value with a line break", session =>
                session.Request.GetAsync(
                    "/api/ok",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue>
                        {
                            ["authorization"] = $"Bearer {placeholder}\nx: y",
                        },
                    }
                )
            ),
            new InMemoryTest("credentials in the URL", session =>
                session.Request.GetAsync($"http://user:{placeholder}@127.0.0.1:{closed}/api/ok?token={placeholder}")
            ),
            new InMemoryTest("TRACE", session =>
                session.Request.FetchAsync("/api/ok", new APIRequestFetchOptions { Method = "trace" })
            ),
            new InMemoryTest("a negative timeout", session =>
                session.Request.GetAsync("/api/ok", new APIRequestOptions { Timeout = TimeSpan.FromMilliseconds(-1) })
            ),
            new InMemoryTest("a timeout no timer holds", session =>
                session.Request.GetAsync(
                    "/api/ok",
                    new APIRequestOptions { Timeout = TimeSpan.FromMilliseconds(2_147_483_648) }
                )
            ),
            new InMemoryTest("a control character in a header", session =>
                session.Request.GetAsync(
                    "/api/ok",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue> { ["x-trace"] = "a\u0001b" },
                    }
                )
            ),
            new InMemoryTest("a secret in json", session =>
                session.Request.PostAsync(
                    "/api/secret-sink",
                    new APIRequestOptions
                    {
                        Json = new Dictionary<string, object?> { ["token"] = E2E.Secrets.Current.Get("TOKEN") },
                    }
                )
            )
        );
        Expect
            .That(ErrorOf(outcome, "a GET with a body"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = "request: a GET request takes no body" });
        Expect
            .That(ErrorOf(outcome, "json and body"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = "request: pass json or body, not both" });
        Expect.That(ErrorOf(outcome, "a method with a space")?.Code).ToBe("INVALID_ARGUMENT");
        Expect
            .That(ErrorOf(outcome, "a refused connection"))
            .ToMatchObject(
                new
                {
                    Code = "ACTION_FAILED",
                    Message = $"GET http://127.0.0.1:{closed}/api/ok failed: fetch failed: connect ECONNREFUSED",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a refused connection on localhost")?.Message)
            .ToMatch(
                new System.Text.RegularExpressions.Regex(
                    $"^GET http://localhost:{closed}/api/ok failed: fetch failed: .*ECONNREFUSED"
                )
            );
        Expect
            .That(ErrorOf(outcome, "a body that is not JSON")?.Message)
            .ToBe("the response body of GET /api/ok is not valid JSON");
        Expect
            .That(ErrorOf(outcome, "a content-length header"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"content-length\" is set by fetch itself; leave it out",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a host header"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"Host\" is set by fetch itself; leave it out",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a header fetch sets itself"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"Sec-Fetch-Mode\" is set by fetch itself; leave it out",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a header fetch refuses"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"Transfer-Encoding\" cannot be sent with fetch; leave it out",
                }
            );
        Expect
            .That(ErrorOf(outcome, "an expect header"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"Expect\" cannot be sent with fetch; leave it out",
                }
            );
        Expect
            .That(ErrorOf(outcome, "accept-encoding with range"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"Accept-Encoding\" cannot be combined with \"range\"; fetch appends identity to accept-encoding on range requests",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a connection header fetch would replace"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"connection\" must be close or keep-alive; fetch manages the connection",
                }
            );
        Expect.That(_api.Paths).Not.ToContain("/api/refused-options");
        var refusal = RunProject.ResultByTitle(outcome, "a refusal is a rejected promise and a failed step").Attempts[
            0
        ];
        Expect.That(refusal.Error).ToBeNull();
        Expect
            .That(refusal.Steps.Select(step => (step.Api, step.Label, step.Status, step.Error?.Code)).ToArray())
            .ToEqual(
                new (string, string, E2E.Reports.StepStatus, string?)[]
                {
                    ("request.get", "GET /api/ok", E2E.Reports.StepStatus.Failed, "INVALID_ARGUMENT"),
                }
            );
        Expect
            .That(ErrorOf(outcome, "a negative timeout")?.Message)
            .ToBe("request.get timeout must be a finite number of milliseconds, 0 or more; got -1");
        Expect
            .That(
                RunProject
                    .ResultByTitle(outcome, "credentials in the URL")
                    .Attempts[0]
                    .Steps.Select(step => step.Label)
                    .ToArray()
            )
            .ToEqual(new[] { "" });
        Expect
            .That(ErrorOf(outcome, "a header value with a line break"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"authorization\" has an invalid name or value",
                }
            );
        Expect
            .That(ErrorOf(outcome, "credentials in the URL"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: a URL must not contain credentials; send them in headers",
                }
            );
        Expect.That(ErrorOf(outcome, "TRACE")?.Code).ToBe("INVALID_ARGUMENT");
        Expect
            .That(ErrorOf(outcome, "a timeout no timer holds"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request.get timeout must be at most 2147483647 milliseconds, got 2147483648",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a control character in a header"))
            .ToMatchObject(
                new { Code = "INVALID_ARGUMENT", Message = "request: header \"x-trace\" has an invalid name or value" }
            );
        Expect
            .That(ErrorOf(outcome, "a secret in json"))
            .ToMatchObject(new { Code = "POLICY_DENIED", Message = "request: json must not contain a Secret" });
        Expect.That(_api.Paths).Not.ToContain("/api/secret-sink");
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain(placeholder);
    }

    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    [Fact]
    public async Task Aborts_a_call_at_the_action_timeout_closes_unfinished_bodies_and_gives_afterEach_its_own_budget()
    {
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        E2ESession? session = null;
        // Keep both responses reachable so garbage collection cannot close the connection for us.
        var unfinished = new List<Response>();
        var cleanup = new InMemoryScope([], [])
        {
            Title = "cleanup",
            AfterEach = [new TestHook { Kind = "afterEach", Fn = _ => RunAfterEachAsync(session!, log) }],
        };
        var outcome = await RunAsync(
            ApiConfig(config => config["actionTimeout"] = 1500),
            new InMemoryTest("hangs past the action timeout", s => s.Request.GetAsync("/api/hang?who=action")),
            new InMemoryTest("leaves an unfinished body and its clone at attempt end", async s =>
            {
                var response = await s.Request.GetAsync(
                    "/api/stall-body?who=body",
                    new APIRequestOptions { Timeout = TimeSpan.FromMilliseconds(1500) }
                );
                unfinished.Add(response);
                unfinished.Add(response.Clone());
            }),
            new InMemoryTest("the previous attempt closed the connection before worker exit", async s =>
            {
                await EventuallyAsync(() => _api.Closed.Contains("body"));
                Expect.That(unfinished.Count).ToBe(2);
            }),
            new InMemoryTest("hangs past its own timeout", s =>
                s.Request.GetAsync(
                    "/api/hang?who=own",
                    new APIRequestOptions { Timeout = TimeSpan.FromMilliseconds(300) }
                )
            ),
            new InMemoryTest("hangs past the test timeout", s =>
            {
                session = s;
                return s.Request.GetAsync("/api/hang?who=deadline");
            }) { Timeout = TimeSpan.FromMilliseconds(400), Scopes = [cleanup] }
        );
        var action = ErrorOf(outcome, "hangs past the action timeout");
        Expect.That(action?.Code).ToBe("ACTION_FAILED");
        Expect.That(action?.Message).ToContain("GET /api/hang exceeded its timeout of 1500ms");
        Expect
            .That(ErrorOf(outcome, "hangs past its own timeout")?.Message)
            .ToContain("GET /api/hang exceeded its timeout of 300ms");
        Expect
            .That(RunProject.ResultByTitle(outcome, "leaves an unfinished body and its clone at attempt end").Status)
            .ToBe(E2E.Reports.ResultStatus.Passed);
        Expect
            .That(
                RunProject
                    .ResultByTitle(outcome, "the previous attempt closed the connection before worker exit")
                    .Status
            )
            .ToBe(E2E.Reports.ResultStatus.Passed);
        var deadline = RunProject.ResultByTitle(outcome, "hangs past the test timeout");
        Expect.That(deadline.Attempts[0].Error?.Code).ToBe("TEST_TIMEOUT");
        Expect.That(log.ToArray()).ToEqual(new[] { "afterEach:200" });
        await EventuallyAsync(() => _api.Closed.SequenceEqual(new[] { "action", "body", "deadline", "own" }));
    }

    [Fact]
    public async Task Partial_Refuses_a_body_params_or_headers_fetch_would_not_send_as_the_call_names_them()
    {
        const string placeholder = "unregistered-placeholder-8088";
        var shape = "request: headers must be a plain object, a Headers, or an iterable of [name, value] entries";
        var disposed = new ByteArrayContent([1]);
        disposed.Dispose();
        var outcome = await RunAsync(
            ApiConfig(config => config["secrets"] = new JsonObject { ["TOKEN"] = "request-sink-secret" }),
            new InMemoryTest("a header iterator that throws", session =>
                session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions { Headers = ThrowingHeaders(placeholder) }
                )
            ),
            new InMemoryTest("a hole in the header entries", session =>
                session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions { Headers = new List<KeyValuePair<string, RequestHeaderValue>> { default } }
                )
            ),
            new InMemoryTest("a header fetch sets itself, as an entry", session =>
                session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Headers = new List<KeyValuePair<string, RequestHeaderValue>>
                        {
                            new("Host", "tenant-a.example.test"),
                        },
                    }
                )
            ),
            new InMemoryTest("a header fetch refuses, in a Headers", session => session.Request.PostAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Body = new StringContent("a"),
                        Headers = new List<KeyValuePair<string, RequestHeaderValue>>
                        {
                            new("transfer-encoding", "chunked"),
                        },
                    }
                )),
            new InMemoryTest("an invalid value under a second casing", session => session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue>
                        {
                            ["X-Trace"] = "a",
                            ["x-trace"] = $"{placeholder}\nx: y",
                        },
                    }
                )),
            new InMemoryTest("a connection header repeated in an object", session => session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Headers = new Dictionary<string, RequestHeaderValue>
                        {
                            ["Connection"] = "close",
                            ["connection"] = "keep-alive",
                        },
                    }
                )),
            new InMemoryTest("a connection header repeated into a list", session => session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Headers = new List<KeyValuePair<string, RequestHeaderValue>>
                        {
                            new("Connection", "close"),
                            new("connection", "keep-alive"),
                        },
                    }
                )),
            new InMemoryTest("accept-encoding with range, as entries", session => session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Headers = new List<KeyValuePair<string, RequestHeaderValue>>
                        {
                            new("Range", "bytes=0-9"),
                            new("Accept-Encoding", "gzip"),
                        },
                    }
                )),
            new InMemoryTest("a header value with a line break, as an entry", session =>
                session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Headers = new List<KeyValuePair<string, RequestHeaderValue>>
                        {
                            new("authorization", $"Bearer {placeholder}\nx: y"),
                        },
                    }
                )
            ),
            new InMemoryTest("a content type with a multipart form", session => session.Request.PostAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Body = new MultipartFormDataContent(),
                        Headers = new Dictionary<string, RequestHeaderValue>
                        {
                            ["Content-Type"] = "multipart/form-data",
                        },
                    }
                )),
            new InMemoryTest("a detached buffer", session =>
                session.Request.PostAsync("/api/refused-shapes", new APIRequestOptions { Body = disposed })
            ),
            new InMemoryTest("a GET with a multipart form", session =>
                session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions { Body = new MultipartFormDataContent() }
                )
            ),
            new InMemoryTest("json and a multipart form", session => session.Request.PostAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Json = new Dictionary<string, object?> { ["a"] = 1 },
                        Body = new MultipartFormDataContent(),
                    }
                )),
            new InMemoryTest("a param that is null", session =>
                session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Params = new List<KeyValuePair<string, RequestParamValue>> { new("page", default) },
                    }
                )
            ),
            new InMemoryTest("a param that is not finite", session =>
                session.Request.GetAsync(
                    "/api/refused-shapes",
                    new APIRequestOptions
                    {
                        Params = new Dictionary<string, RequestParamValue> { ["page"] = double.NaN },
                    }
                )
            )
        );
        Expect
            .That(ErrorOf(outcome, "a header iterator that throws"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = shape });
        Expect
            .That(ErrorOf(outcome, "a hole in the header entries"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = shape });
        Expect
            .That(ErrorOf(outcome, "a header fetch sets itself, as an entry"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"Host\" is set by fetch itself; leave it out",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a header fetch refuses, in a Headers"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"transfer-encoding\" cannot be sent with fetch; leave it out",
                }
            );
        Expect
            .That(ErrorOf(outcome, "an invalid value under a second casing"))
            .ToMatchObject(
                new { Code = "INVALID_ARGUMENT", Message = "request: header \"x-trace\" has an invalid name or value" }
            );
        foreach (
            var title in new[]
            {
                "a connection header repeated in an object",
                "a connection header repeated into a list",
            }
        )
        {
            Expect
                .That(ErrorOf(outcome, title))
                .ToMatchObject(
                    new
                    {
                        Code = "INVALID_ARGUMENT",
                        Message = "request: header \"connection\" must be close or keep-alive; fetch manages the connection",
                    }
                );
        }

        Expect
            .That(ErrorOf(outcome, "accept-encoding with range, as entries"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"Accept-Encoding\" cannot be combined with \"range\"; fetch appends identity to accept-encoding on range requests",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a header value with a line break, as an entry"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"authorization\" has an invalid name or value",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a content type with a multipart form"))
            .ToMatchObject(
                new
                {
                    Code = "INVALID_ARGUMENT",
                    Message = "request: header \"content-type\" cannot be set with a FormData body; fetch writes it with the multipart boundary",
                }
            );
        Expect
            .That(ErrorOf(outcome, "a detached buffer"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = "request: body bytes cannot be read" });
        Expect
            .That(ErrorOf(outcome, "a GET with a multipart form"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = "request: a GET request takes no body" });
        Expect
            .That(ErrorOf(outcome, "json and a multipart form"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = "request: pass json or body, not both" });
        var param = "request: param \"page\" must be a string, a finite number, or a boolean";
        Expect
            .That(ErrorOf(outcome, "a param that is null"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = param });
        Expect
            .That(ErrorOf(outcome, "a param that is not finite"))
            .ToMatchObject(new { Code = "INVALID_ARGUMENT", Message = param });
        Expect.That(_api.Paths).Not.ToContain("/api/refused-shapes");
        Expect.That(_api.Paths).Not.ToContain("/api/secret-sink");
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain(placeholder);
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain("request-sink-secret");
    }

    private static IEnumerable<KeyValuePair<string, RequestHeaderValue>> ThrowingHeaders(string placeholder)
    {
        yield return new KeyValuePair<string, RequestHeaderValue>("x-n", 1);
        throw new InvalidOperationException(placeholder);
    }

    [Fact]
    public async Task Partial_Is_a_test_fixture_which_a_beforeAll_hook_cannot_name()
    {
        var hook = new SuiteHook
        {
            Kind = "beforeAll",
            Names = ["request"],
            Fn = async fixtures =>
            {
                await ((APIRequest)fixtures["request"]!).GetAsync("/api/ok");
            },
        };
        var outcome = await RunAsync(
            ApiConfig(),
            new InMemoryTest("runs", _ => Task.CompletedTask) { Scopes = [new InMemoryScope([hook], [])] }
        );
        // The port plans fixtures per attempt, so the error is on the run or on an attempt rather than on the result; it carries upstream's code and wording.
        var result = RunProject.ResultByTitle(outcome, "runs");
        var errors = outcome
            .Report.Run.Errors.Concat(
                result.Attempts.Select(attempt => attempt.Error).OfType<E2E.Reports.ReportError>()
            )
            .ToArray();
        if (errors.Length == 0)
        {
            throw new InvalidOperationException(
                $"status={result.Status} skip={result.Skip?.Cause} attempts={result.Attempts.Count} runErrors={outcome.Report.Run.Errors.Count}"
            );
        }
        // The port plans suite-hook fixtures when the pass runs, so the failure is a HOOK_FAILED error; its text is upstream's.
        Expect.That(errors.Select(error => error.Code).ToArray()).ToContain("HOOK_FAILED");
        Expect
            .That(
                errors.Any(error =>
                    error.Message.Contains(
                        "beforeAll hook names \"request\", a test fixture on target \"fake\"",
                        StringComparison.Ordinal
                    )
                )
            )
            .ToBe(true);
    }

    [Fact]
    public async Task Runs_a_worker_scoped_project_fixture_named_request_in_place_of_the_builtin()
    {
        var custom = new OverrideRequest();
        var fixture = new FixtureDefinition
        {
            Name = "request",
            Scope = FixtureScope.Worker,
            Fn = async (_, use) => await use(custom),
            Names = [],
            Source = new SourceLocation("/repo/tests/support.ts", 2, 1),
        };
        var outcome = await RunAsync(
            ApiConfig(),
            new InMemoryTest("uses it", _ => Task.CompletedTask)
            {
                Fixtures = [fixture],
                Names = ["request"],
                FixtureBody = (_, fixtures) =>
                {
                    if (fixtures["request"] is not OverrideRequest request || request.Hello() != "mine")
                    {
                        throw new InvalidOperationException("got the built-in");
                    }

                    return Task.CompletedTask;
                },
            }
        );
        Expect.That(outcome.Report.Run.Errors.Count).ToBe(0);
        Expect.That(RunProject.ResultByTitle(outcome, "uses it").Status).ToBe(E2E.Reports.ResultStatus.Passed);
    }

    private sealed class OverrideRequest
    {
        public string Hello() => "mine";
    }

    private static async Task RunAfterEachAsync(
        E2ESession session,
        System.Collections.Concurrent.ConcurrentQueue<string> log
    )
    {
        var response = await session.Request.GetAsync("/api/ok");
        log.Enqueue($"afterEach:{response.Status}");
    }

    [Fact]
    public async Task Partial_Ends_a_call_at_the_callers_signal_and_lets_the_timeout_and_the_budget_still_bound_it()
    {
        const string reasonMarker = "caller-reason-5512";
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        E2ESession? session = null;
        E2ESession? deadlineSession = null;
        var cleanup = new InMemoryScope([], [])
        {
            Title = "cleanup",
            AfterEach = [new TestHook { Kind = "afterEach", Fn = _ => RunSignalAfterEachAsync(session!, log) }],
        };
        var cleanupDeadline = new InMemoryScope([], [])
        {
            Title = "cleanup deadline",
            AfterEach =
            [
                new TestHook { Kind = "afterEach", Fn = _ => RunDeadlineAfterEachAsync(deadlineSession!, log) },
            ],
        };
        var outcome = await RunAsync(
            ApiConfig(config =>
            {
                config["actionTimeout"] = 5000;
                config["cleanupTimeout"] = 1500;
            }),
            new InMemoryTest("a signal aborted before the call", async session =>
            {
                using var signal = CancellationSignal.Aborted(new InvalidOperationException(reasonMarker));
                await session.Request.GetAsync("/api/never-asked", null, signal.Token);
            }),
            new InMemoryTest("a signal aborted while the server holds the response", async session =>
            {
                using var controller = new CancellationTokenSource(150);
                await session.Request.GetAsync("/api/hang?who=caller", null, controller.Token);
            }),
            new InMemoryTest("a signal aborted while the body arrives", async session =>
            {
                using var controller = new CancellationSignal();
                var response = await session.Request.GetAsync(
                    "/api/stall-body?who=caller-body",
                    null,
                    controller.Token
                );
                var clone = response.Clone();
                var reads = new[] { response.TextAsync(), clone.TextAsync() };
                controller.Cancel(new InvalidOperationException(reasonMarker));
                foreach (var read in reads)
                {
                    var aborted = await Record.ExceptionAsync(() => read);
                    Expect.That(aborted is OperationCanceledException).ToBe(true);
                    Expect.That(ReferenceEquals(aborted?.InnerException, controller.Reason)).ToBe(true);
                }
            }),
            new InMemoryTest("an uncaught abort on a cloned body", async session =>
            {
                using var controller = new CancellationSignal();
                var response = await session.Request.GetAsync(
                    "/api/stall-body?who=caller-clone",
                    null,
                    controller.Token
                );
                var reading = response.Clone().TextAsync();
                controller.Cancel(new InvalidOperationException(reasonMarker));
                await reading;
            }),
            new InMemoryTest("a signal that never aborts", async session =>
            {
                var request = session.Request;
                using var controller = new CancellationTokenSource();
                Expect.That(await (await request.GetAsync("/api/ok", null, controller.Token)).TextAsync()).ToBe("ok");
                using var timeout = CancellationSignal.Timeout(TimeSpan.FromMilliseconds(150));
                APIRequestError? settled = null;
                try
                {
                    await request.GetAsync("/api/hang?who=caught", null, timeout.Token);
                }
                catch (APIRequestError caught)
                {
                    settled = caught;
                }

                Expect.That(settled?.Code).ToBe("ACTION_FAILED");
                Expect.That(settled?.Kind).ToBe(APIRequestErrorKind.Aborted);
                Expect.That(settled?.InnerException).Not.ToBeNull();
                Expect.That(ReferenceEquals(settled?.InnerException, timeout.Reason)).ToBe(true);
                var reason = new InvalidOperationException(reasonMarker);
                using var reasoned = new CancellationSignal();
                reasoned.Cancel(reason);
                APIRequestError? failure = null;
                try
                {
                    await request.GetAsync("/api/never-asked", null, reasoned.Token);
                }
                catch (APIRequestError caught)
                {
                    failure = caught;
                }

                Expect.That(failure?.Message).ToBe("GET /api/never-asked was aborted by its signal");
                Expect.That(ReferenceEquals(failure?.InnerException, reason)).ToBe(true);
                Expect.That(ReferenceEquals(failure?.InnerException, reasoned.Reason)).ToBe(true);
            }),
            new InMemoryTest("the timeout with a signal that never aborts", async session =>
            {
                using var controller = new CancellationTokenSource();
                await session.Request.GetAsync(
                    "/api/hang?who=own-with-signal",
                    new APIRequestOptions { Timeout = TimeSpan.FromMilliseconds(200) },
                    controller.Token
                );
            }),
            new InMemoryTest("the test timeout with a signal that never aborts", async s =>
            {
                session = s;
                using var controller = new CancellationTokenSource();
                await s.Request.GetAsync("/api/hang?who=deadline-with-signal", null, controller.Token);
            }) { Timeout = TimeSpan.FromMilliseconds(400), Scopes = [cleanup] },
            new InMemoryTest("a hook that hangs with a signal that never aborts", s =>
            {
                deadlineSession = s;
                return Task.CompletedTask;
            }) { Scopes = [cleanupDeadline] },
            new InMemoryTest("the timeout and a signal that abort together", async session =>
            {
                var outcomes = new HashSet<string>(StringComparer.Ordinal);
                for (var round = 0; round < 20; round++)
                {
                    using var controller = new CancellationTokenSource(100);
                    outcomes.Add(
                        await CodeAndMessageAsync(
                            session.Request.GetAsync(
                                "/api/hang?who=tie",
                                new APIRequestOptions { Timeout = TimeSpan.FromMilliseconds(100) },
                                controller.Token
                            )
                        )
                    );
                }

                var named = new[]
                {
                    "ACTION_FAILED: GET /api/hang exceeded its timeout of 100ms",
                    "ACTION_FAILED: GET /api/hang was aborted by its signal",
                };
                foreach (var outcomeText in outcomes)
                {
                    Expect.That(named).ToContain(outcomeText);
                }
            })
        );
        Expect
            .That(ErrorOf(outcome, "a signal aborted before the call"))
            .ToMatchObject(new { Code = "ACTION_FAILED", Message = "GET /api/never-asked was aborted by its signal" });
        Expect
            .That(ErrorOf(outcome, "a signal aborted while the server holds the response"))
            .ToMatchObject(new { Code = "ACTION_FAILED", Message = "GET /api/hang was aborted by its signal" });
        Expect
            .That(RunProject.ResultByTitle(outcome, "a signal aborted while the body arrives").Status)
            .ToBe(E2E.Reports.ResultStatus.Passed);
        Expect.That(ErrorOf(outcome, "an uncaught abort on a cloned body")?.Message).ToContain("canceled");
        var unaborted = RunProject.ResultByTitle(outcome, "a signal that never aborts");
        Expect.That(unaborted.Status).ToBe(E2E.Reports.ResultStatus.Passed);
        Expect
            .That(unaborted.Attempts[0].Steps.Select(step => (step.Label, step.Status, step.Error?.Code)).ToArray())
            .ToEqual(
                new (string, E2E.Reports.StepStatus, string?)[]
                {
                    ("GET /api/ok", E2E.Reports.StepStatus.Passed, null),
                    ("GET /api/hang", E2E.Reports.StepStatus.Failed, "ACTION_FAILED"),
                    ("GET /api/never-asked", E2E.Reports.StepStatus.Failed, "ACTION_FAILED"),
                }
            );
        Expect
            .That(ErrorOf(outcome, "the timeout with a signal that never aborts")?.Message)
            .ToContain("GET /api/hang exceeded its timeout of 200ms");
        Expect.That(ErrorOf(outcome, "the test timeout with a signal that never aborts")?.Code).ToBe("TEST_TIMEOUT");
        Expect.That(log.ToArray()).ToEqual(new[] { "afterEach:200", "afterEach:ACTION_FAILED" });
        var hung = RunProject.ResultByTitle(outcome, "a hook that hangs with a signal that never aborts").Attempts[0];
        Expect
            .That(hung.Steps.Select(step => (step.Label, step.Status, step.Error?.Code)).ToArray())
            .ToEqual(
                new (string, E2E.Reports.StepStatus, string?)[]
                {
                    ("GET /api/hang", E2E.Reports.StepStatus.Cancelled, "CANCELLED"),
                }
            );
        Expect.That(hung.Error?.Message).ToContain("afterEach hook timed out");
        var tie = RunProject.ResultByTitle(outcome, "the timeout and a signal that abort together");
        Expect.That(tie.Status).ToBe(E2E.Reports.ResultStatus.Passed);
        Expect
            .That(
                tie.Attempts[0]
                    .Steps.Count(step =>
                        step.Status == E2E.Reports.StepStatus.Failed && step.Error?.Code == "ACTION_FAILED"
                    )
            )
            .ToBe(20);
        Expect.That(_api.Paths).Not.ToContain("/api/never-asked");
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain(reasonMarker);
        await EventuallyAsync(() =>
            _api.Closed.Contains("caller")
            && _api.Closed.Contains("caller-body")
            && _api.Closed.Contains("caller-clone")
            && _api.Closed.Contains("caught")
            && _api.Closed.Contains("cleanup-deadline")
            && _api.Closed.Contains("cleanup-signal")
            && _api.Closed.Contains("deadline-with-signal")
            && _api.Closed.Contains("own-with-signal")
        );
    }

    private static async Task RunSignalAfterEachAsync(
        E2ESession session,
        System.Collections.Concurrent.ConcurrentQueue<string> log
    )
    {
        using var controller = new CancellationTokenSource();
        var ok = await session.Request.GetAsync("/api/ok", null, controller.Token);
        log.Enqueue($"afterEach:{ok.Status}");
        controller.CancelAfter(100);
        log.Enqueue(
            "afterEach:"
                + await CodeOfAsync(session.Request.GetAsync("/api/hang?who=cleanup-signal", null, controller.Token))
        );
    }

    private static async Task RunDeadlineAfterEachAsync(
        E2ESession session,
        System.Collections.Concurrent.ConcurrentQueue<string> log
    )
    {
        using var controller = new CancellationTokenSource();
        await session.Request.GetAsync(
            "/api/hang?who=cleanup-deadline",
            new APIRequestOptions { Timeout = TimeSpan.Zero },
            controller.Token
        );
        log.Enqueue("afterEach:past the hang");
    }

    private static async Task<string> CodeOfAsync(Task<Response> call)
    {
        try
        {
            await call;
            return "sent";
        }
        catch (E2EException error)
        {
            return error.Code;
        }
    }

    private static async Task<string> CodeAndMessageAsync(Task<Response> call)
    {
        try
        {
            await call;
            return "sent";
        }
        catch (E2EException error)
        {
            return error.Code + ": " + error.Message;
        }
    }

    [SlopwatchSuppress(
        "SW004",
        "The test polls for a server-side effect after a timed request; the small delay is intentional"
    )]
    private static async Task EventuallyAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Expect.That(condition()).ToBe(true);
    }

    [Fact]
    public async Task Partial_Sends_iterable_headers_in_order_and_converts_each_value_once_like_Fetch()
    {
        var outcome = await RunAsync(ApiConfig(), new InMemoryTest("header inputs", async session =>
            {
                var request = session.Request;
                async Task<string[]> Sent(IEnumerable<KeyValuePair<string, RequestHeaderValue>> headers)
                {
                    var response = await request.FetchAsync(
                        "/api/raw",
                        new APIRequestFetchOptions { Headers = headers }
                    );
                    var rawHeaders = JsonNode.Parse(await response.TextAsync())!["rawHeaders"]!
                        .AsArray()
                        .Select(node => node!.GetValue<string>())
                        .ToArray();
                    var values = new List<string>();
                    for (var index = 0; index + 1 < rawHeaders.Length; index += 2)
                    {
                        if (string.Equals(rawHeaders[index], "x-n", StringComparison.OrdinalIgnoreCase))
                        {
                            values.Add(rawHeaders[index + 1]);
                        }
                    }

                    return [.. values];
                }

                Expect
                    .That(await Sent(new Dictionary<string, RequestHeaderValue> { ["x-n"] = "m" }))
                    .ToEqual(new[] { "m" });
                Expect
                    .That(await Sent(new Dictionary<string, RequestHeaderValue> { ["x-n"] = 1 }))
                    .ToEqual(new[] { "1" });
                Expect
                    .That(
                        await Sent(
                            new List<KeyValuePair<string, RequestHeaderValue>> { new("x-n", new RequestHeaderValue()) }
                        )
                    )
                    .ToEqual(new[] { "undefined" });
                Expect
                    .That(
                        await Sent(
                            new List<KeyValuePair<string, RequestHeaderValue>>
                            {
                                new("x-n", false),
                                new("X-N", new RequestHeaderValue(null!)),
                            }
                        )
                    )
                    .ToEqual(new[] { "false, null" });
            }));
        var result = RunProject.ResultByTitle(outcome, "header inputs");
        Expect.That(result.Status).ToBe(E2E.Reports.ResultStatus.Passed);
    }

    private static ByteArrayContent Blob(byte[] bytes, string? type)
    {
        var content = new ByteArrayContent(bytes);
        if (type is not null)
        {
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type);
        }

        return content;
    }

    private static ByteArrayContent Blob(string text, string? type) =>
        Blob(System.Text.Encoding.UTF8.GetBytes(text), type);

    private static Dictionary<string, (string? Name, string? Type, byte[] Bytes)> ParseMultipart(
        byte[] body,
        string contentType
    )
    {
        var boundary = contentType.Split("boundary=", 2)[1].Trim().Trim('"');
        var text = System.Text.Encoding.Latin1.GetString(body);
        var result = new Dictionary<string, (string? Name, string? Type, byte[] Bytes)>(StringComparer.Ordinal);
        foreach (var section in text.Split("--" + boundary))
        {
            var part = section.TrimStart('\r', '\n');
            if (part.StartsWith("--", StringComparison.Ordinal) || part.Length == 0)
            {
                continue;
            }

            var split = part.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (split < 0)
            {
                continue;
            }

            var head = part[..split];
            var content = part[(split + 4)..];
            if (content.EndsWith("\r\n", StringComparison.Ordinal))
            {
                content = content[..^2];
            }

            string? name = null;
            string? fileName = null;
            string? type = null;
            foreach (var line in head.Split("\r\n"))
            {
                if (line.StartsWith("Content-Disposition:", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var piece in line.Split(';'))
                    {
                        var trimmed = piece.Trim();
                        if (trimmed.StartsWith("name=", StringComparison.Ordinal))
                        {
                            name = trimmed[5..].Trim('"');
                        }
                        else if (trimmed.StartsWith("filename=", StringComparison.Ordinal))
                        {
                            fileName = trimmed[9..].Trim('"');
                        }
                    }
                }
                else if (line.StartsWith("Content-Type:", StringComparison.OrdinalIgnoreCase))
                {
                    type = line[13..].Trim();
                }
            }

            if (name is not null)
            {
                result[name] = (fileName, type, System.Text.Encoding.Latin1.GetBytes(content));
            }
        }

        return result;
    }

    private static List<(string Api, string Label)> ReportedRequestSteps(JsonNode report)
    {
        var found = new List<(string Api, string Label)>();
        void Walk(JsonNode? node)
        {
            if (node is JsonObject obj)
            {
                if (
                    obj["api"] is JsonNode api
                    && api.GetValue<string>().StartsWith("request.", StringComparison.Ordinal)
                    && obj["label"] is JsonNode label
                )
                {
                    found.Add((api.GetValue<string>(), label.GetValue<string>()));
                }

                foreach (var pair in obj)
                {
                    Walk(pair.Value);
                }
            }
            else if (node is JsonArray array)
            {
                foreach (var item in array)
                {
                    Walk(item);
                }
            }
        }

        Walk(report);
        return found;
    }
}
