// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.BrowserProvider;
using static E2E.Tests.BrowserProvider.WebProviderHarness;

namespace E2E.Tests.ChromiumServices;

/// <summary>
/// <c>describe('direct Chromium services')</c> of <c>chromium-services.test.ts</c>: the redirect hops the port can drive through
/// Playwright, and the IndexedDB snapshot cases of e2e-inc/e2e#3274. Upstream builds the latter on its CDP <c>exportStorageState</c> and <c>importStorageState</c>, which the port does not have: its web engine
/// drives Chromium through Playwright. These tests feed the snapshot such an export writes to <c>RestoreStateAsync</c>, so only the
/// Playwright restore half runs; each is <c>Partial_</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class DirectChromiumServicesTests
{
    private const string Page = "<!DOCTYPE html><html><body><h1>idb</h1></body></html>";

    private static Task<IEngineSession> StartAsync(string url) =>
        new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions { BaseUrl = url, ActionTimeout = TimeSpan.FromSeconds(30) },
            CancellationToken.None
        );

    /// <summary>
    /// Partial: the port captures through the engine, and Playwright's capture writes the IndexedDB values. So the
    /// encodings and <c>nextKey</c> upstream reads are not checked (issue #5012), nor are upstream's direct calls of
    /// <c>importStorageState</c> with a <c>data:</c> origin, <c>parseStorageState</c> and <c>serializeStorageState</c>.
    /// </summary>
    [Fact]
    public async Task Partial_round_trips_cookies_local_storage_compound_indexes_and_encoded_IndexedDB_records_without_touching_the_network()
    {
        var hits = new ConcurrentQueue<string>();
        using var site = await TinySite.StartAsync(context =>
        {
            hits.Enqueue(context.Request.Url!.AbsolutePath);
            return TinySite.RespondAsync(context, Page);
        });
        await using var session = await StartAsync(site.Url);
        await session.OpenAsync(site.Url, CancellationToken.None);
        await WebEngineAdapter
            .SurfaceOf(session)!
            .Page()
            .EvaluateAsync(
                """
                () => new Promise((resolve, reject) => {
                  document.cookie = 'test=yes';
                  localStorage.setItem('theme', 'dark');
                  const open = indexedDB.open('notes', 2);
                  open.onupgradeneeded = () => {
                    const store = open.result.createObjectStore('notes', {keyPath: 'id', autoIncrement: true});
                    store.createIndex('compound', ['topic', 'title'], {unique: true});
                    store.add({topic: 'news', title: 'one'});
                    store.add({topic: 'news', title: 'two'});
                    store.delete(2);
                    open.result.createObjectStore('bytes').add({data: new Uint8Array([0, 255]), at: new Date(123), labels: new Set(['a'])}, 'k');
                  };
                  open.onsuccess = () => { open.result.close(); resolve(); };
                  open.onerror = () => reject(open.error);
                })
                """
            );

        var saved = await session.CaptureStateAsync(CancellationToken.None);
        var state = await StateAsync(saved);
        var cookie = Assert.Single(state["cookies"]!.AsArray())!.AsObject();
        Assert.Equal(("test", "yes"), ((string?)cookie["name"], (string?)cookie["value"]));
        Assert.False(cookie.ContainsKey("sameSite"));
        var origin = Assert.Single(state["origins"]!.AsArray())!.AsObject();
        Assert.Equal(site.Url.TrimEnd('/'), (string?)origin["origin"]);
        Assert.Equal("""[{"name":"theme","value":"dark"}]""", origin["localStorage"]!.ToJsonString());
        var database = Assert.Single(origin["indexedDB"]!.AsArray())!;
        Assert.Equal(("notes", 2), ((string?)database["name"], (int?)database["version"]));
        var stores = database["stores"]!.AsArray();
        Assert.Equal(["bytes", "notes"], stores.Select(store => (string?)store!["name"]));
        Assert.Equal("id", (string?)stores[1]!["keyPath"]);
        Assert.Equal("""["topic","title"]""", stores[1]!["indexes"]![0]!["keyPathArray"]!.ToJsonString());

        Assert.Equal("""[{"value":{"topic":"news","title":"one","id":1}}]""", stores[1]!["records"]!.ToJsonString());
        Assert.Equal("k", (string?)Assert.Single(stores[0]!["records"]!.AsArray())!["key"]);

        foreach (
            var (text, message) in new[]
            {
                ("bad", "not JSON"),
                ("{}", "unsupported"),
                (
                    """{"format":"playwright-storage-state","version":3,"state":{"cookies":[],"origins":[]}}""",
                    "unsupported"
                ),
                (
                    """{"format":"playwright-storage-state","version":1,"state":"secret"}""",
                    "not a storage-state object"
                ),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.RestoreStateAsync(
                    new EngineStorageData(Blob.FromBytes(Encoding.UTF8.GetBytes(text))),
                    CancellationToken.None
                )
            );
            Assert.Equal("SESSION_INVALID", error.Code);
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
        }

        var before = hits.Count(path => path == "/");
        await session.RestoreStateAsync(saved, CancellationToken.None);
        Assert.Equal(before, hits.Count(path => path == "/"));
        await session.OpenAsync(site.Url, CancellationToken.None);
        var restored = await StateAsync(await session.CaptureStateAsync(CancellationToken.None));
        Assert.Equal(state.ToJsonString(), restored.ToJsonString());
    }

    /// <summary>
    /// Partial: upstream hands <c>clearCookies</c> the session of a closed target. The port picks the page itself, so the tab is
    /// closed and no page is left.
    /// </summary>
    [Fact]
    public async Task Partial_clears_filtered_cookies_after_the_page_session_it_was_given_detaches()
    {
        using var site = await TinySite.StartAsync(Page);
        await using var session = await StartAsync(site.Url);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var browser = Assert.IsAssignableFrom<IBrowserSession>(session);
        await browser.SetCookiesAsync(
            [
                new BrowserCookie
                {
                    Name = "gone",
                    Value = "1",
                    Domain = "example.test",
                    Path = "/My App",
                },
                new BrowserCookie
                {
                    Name = "kept",
                    Value = "1",
                    Domain = "example.test",
                },
            ],
            CancellationToken.None
        );
        await WebEngineAdapter.SurfaceOf(session)!.Page().CloseAsync();

        await browser.ClearCookiesAsync(new CookieFilter { Name = "gone" }, CancellationToken.None);

        var left = await browser.GetCookiesAsync(null, CancellationToken.None);
        Assert.Equal(["kept"], left.Select(cookie => cookie.Name));
    }

    private static async Task<JsonObject> StateAsync(EngineStorageData data) =>
        JsonNode.Parse(Encoding.UTF8.GetString(await data.Data.ToArrayAsync()))!["state"]!.AsObject();

    private static string Base64(params byte[] bytes) => Convert.ToBase64String(bytes);

    private static EngineStorageData Snapshot(string origin, JsonNode valueEncoded, int version = 1)
    {
        var record = new JsonObject { ["key"] = "key", ["valueEncoded"] = valueEncoded };
        var state = new JsonObject
        {
            ["cookies"] = new JsonArray(),
            ["origins"] = new JsonArray(
                new JsonObject
                {
                    ["origin"] = origin,
                    ["localStorage"] = new JsonArray(),
                    ["indexedDB"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "pw-compat",
                            ["version"] = 1,
                            ["stores"] = new JsonArray(
                                new JsonObject
                                {
                                    ["name"] = "views",
                                    ["autoIncrement"] = false,
                                    ["indexes"] = new JsonArray(),
                                    ["records"] = new JsonArray(record),
                                }
                            ),
                        }
                    ),
                }
            ),
        };
        return new EngineStorageData(
            Blob.FromBytes(
                Encoding.UTF8.GetBytes(
                    new JsonObject
                    {
                        ["format"] = "playwright-storage-state",
                        ["version"] = version,
                        ["state"] = state,
                    }.ToJsonString()
                )
            )
        );
    }

    private static JsonObject Entry(string key, JsonNode? value) => new() { ["k"] = key, ["v"] = value };

    // Partial: upstream emits the CDP pause before Chromium announces the request, which Playwright does not let a test order.
    [Fact]
    public async Task Partial_continues_a_cross_origin_redirect_hop_paused_before_Chromium_announces_it_without_routing_it()
    {
        using var other = await TinySite.StartAsync(Page);
        using var site = await TinySite.StartAsync(context =>
        {
            if (context.Request.Url!.AbsolutePath == "/orders")
            {
                context.Response.StatusCode = 307;
                context.Response.RedirectLocation = other.Url + "eu/orders";
                context.Response.Close();
                return Task.CompletedTask;
            }

            return TinySite.RespondAsync(context, Page);
        });
        await using var session = await StartAsync(site.Url);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var surface = WebEngineAdapter.SurfaceOf(session)!;
        var routed = new List<string>();
        await surface
            .Context()
            .RouteAsync("**/*", route =>
            {
                lock (routed)
                {
                    routed.Add(route.Request.Url);
                }

                return route.ContinueAsync();
            });
        await surface
            .Page()
            .EvaluateAsync("() => fetch('/orders', { method: 'POST', body: 'sku=1' }).catch(() => undefined)");
        Assert.Equal([site.Url + "orders"], routed);
    }

    // Partial: upstream also reads the hop through its CDP waitForRequest, and drops the headers of a route that only copies
    // the request's own (its replayed, #4999).
    [Fact]
    public async Task Partial_leaves_the_headers_of_the_page_and_of_a_route_on_a_redirect_that_drops_the_configured_ones()
    {
        using var other = await TinySite.StartAsync(async context =>
        {
            context.Response.AddHeader("Access-Control-Allow-Origin", "*");
            context.Response.AddHeader("Access-Control-Allow-Headers", "*");
            await WriteAsync(
                context,
                "application/json",
                JsonSerializer.Serialize(
                    new[] { context.Request.Headers["x-gate"], context.Request.Headers["user-agent"] }
                )
            );
        });
        using var site = await TinySite.StartAsync(context =>
        {
            if (context.Request.Url!.AbsolutePath == "/cross-cors")
            {
                context.Response.StatusCode = 302;
                context.Response.RedirectLocation = other.Url + "cors-dynamic";
                context.Response.Close();
                return Task.CompletedTask;
            }

            return TinySite.RespondAsync(context, Page);
        });
        await using var context = await Launch.LaunchAsync(
            WebEngine.Create(
                new WebEngineOptions
                {
                    Headless = true,
                    Headers = new Dictionary<string, string> { ["User-Agent"] = "gatekeeper" },
                }
            ),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var web = Assert.IsType<WebContext>(context);
        await web.GotoAsync("/");
        var agent = await web.EvaluateAsync<string>("() => navigator.userAgent");
        const string Echoed = "() => fetch('/cross-cors', { headers: { 'X-Gate': 'page' } }).then((r) => r.json())";

        Assert.Equal<string>(["page", agent!], (await web.EvaluateAsync<string[]>(Echoed))!);

        await web.RouteAsync(new Regex("/cross-cors$"), route =>
            route.ContinueAsync(
                new RouteContinueOverrides
                {
                    Headers = new Dictionary<string, string>(route.Request.Headers) { ["x-gate"] = "route" },
                }
            )
        );
        Assert.Equal<string>(["route", agent!], (await web.EvaluateAsync<string[]>(Echoed))!);
    }

    [Fact]
    public async Task Recognizes_a_worker_redirect_when_only_the_Network_ID_survives_across_origins()
    {
        var app = string.Empty;
        var crossed = new TaskCompletionSource<(
            string Method,
            string? Gate,
            string? ContentType,
            string? ContentLanguage,
            string? ContentLocation
        )>(TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new TaskCompletionSource<(
            string Method,
            string? Gate,
            string? ContentType,
            string? ContentLanguage,
            string? ContentLocation
        )>(TaskCreationOptions.RunContinuationsAsynchronously);
        static (string, string?, string?, string?, string?) HopOf(System.Net.HttpListenerRequest request) =>
            (
                request.HttpMethod,
                request.Headers["x-gate"],
                request.Headers["content-type"],
                request.Headers["content-language"],
                request.Headers["content-location"]
            );
        using var other = await TinySite.StartAsync(context =>
        {
            if (context.Request.Url!.AbsolutePath == "/cross")
            {
                crossed.TrySetResult(HopOf(context.Request));
                context.Response.StatusCode = 302;
                context.Response.AddHeader("Access-Control-Allow-Origin", "*");
                context.Response.RedirectLocation = app + "echo";
                context.Response.Close();
                return Task.CompletedTask;
            }

            return TinySite.RespondAsync(context, Page);
        });
        using var site = await TinySite.StartAsync(context =>
        {
            if (context.Request.Url!.AbsolutePath == "/worker.js")
            {
                return WriteAsync(
                    context,
                    "text/javascript",
                    "onmessage = async () => postMessage(await fetch('/cross', { method: 'POST', body: 'sku=1' }).then(() => 'sent', String));"
                );
            }

            if (context.Request.Url.AbsolutePath == "/echo")
            {
                received.TrySetResult(HopOf(context.Request));
                context.Response.AddHeader("Access-Control-Allow-Origin", "*");
            }

            if (context.Request.Url.AbsolutePath == "/cross")
            {
                context.Response.StatusCode = 303;
                context.Response.RedirectLocation = other.Url + "cross";
                context.Response.Close();
                return Task.CompletedTask;
            }

            return TinySite.RespondAsync(context, Page);
        });
        app = site.Url;
        await using var context = await Launch.LaunchAsync(
            WebEngine.Create(
                new WebEngineOptions
                {
                    Headless = true,
                    Headers = new Dictionary<string, string> { ["X-Gate"] = "open", ["Content-Location"] = "/orders" },
                }
            ),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var web = Assert.IsType<WebContext>(context);
        var routed = new ConcurrentQueue<(string Url, string? ContentType)>();
        await web.RouteAsync(new Regex(@"/(cross|echo)$"), route =>
        {
            routed.Enqueue((route.Request.Url, route.Request.Headers.GetValueOrDefault("content-type")));
            return route.ContinueAsync(
                new RouteContinueOverrides
                {
                    Headers = new Dictionary<string, string>(route.Request.Headers) { ["content-language"] = "fr" },
                }
            );
        });
        await web.GotoAsync("/");

        await web.EvaluateAsync<string>(
            "() => new Promise((resolve) => { const worker = new Worker('/worker.js'); worker.onmessage = (event) => resolve(event.data); worker.postMessage(''); })"
        );

        var second = await crossed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var third = await received.Task.WaitAsync(TimeSpan.FromSeconds(30));
        // The redirected GET drops the copied Content-Type and, off the app's origin, the configured headers.
        Assert.Equal(("GET", (string?)null, (string?)null, (string?)"fr", (string?)null), second);
        Assert.Equal(("GET", (string?)"open", (string?)null, (string?)"fr", (string?)"/orders"), third);
        Assert.Equal([(site.Url + "cross", (string?)"text/plain;charset=UTF-8")], routed);
        var browser = WebEngineAdapter.SurfaceOf(web.Browser.Session!)!.Context().Browser!;
        Assert.Equal(0, E2E.Engine.Network.RedirectHeaders.Count(browser));
    }

    [Fact]
    public async Task Gives_a_service_worker_in_another_renderer_the_configured_user_agent_locale_and_time_zone()
    {
        using var site = await TinySite.StartAsync(async context =>
        {
            var request = context.Request;
            switch (request.Url!.AbsolutePath)
            {
                case "/identity.js":
                    await WriteAsync(
                        context,
                        "text/javascript",
                        """
                        addEventListener('message', async (event) => {
                          const headers = await fetch('/echo').then((response) => response.json());
                          event.source.postMessage([navigator.language, headers['user-agent'], headers['accept-language'], Intl.DateTimeFormat().resolvedOptions().timeZone]);
                        });
                        """
                    );
                    return;
                case "/echo":
                    await WriteAsync(
                        context,
                        "application/json",
                        JsonSerializer.Serialize(
                            new Dictionary<string, string?>
                            {
                                ["user-agent"] = request.Headers["User-Agent"],
                                ["accept-language"] = request.Headers["Accept-Language"],
                            }
                        )
                    );
                    return;
                default:
                    if (request.Url.AbsolutePath == "/isolated")
                    {
                        context.Response.AddHeader("Cross-Origin-Opener-Policy", "same-origin");
                        context.Response.AddHeader("Cross-Origin-Embedder-Policy", "require-corp");
                    }

                    await TinySite.RespondAsync(context, Page);
                    return;
            }
        });
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions
            {
                Headless = true,
                UserAgent = "Dispatch/23",
                Locale = "de-DE",
                TimezoneId = "Pacific/Chatham",
            }
        ).StartAsync(new EngineStartOptions { BaseUrl = site.Url }, CancellationToken.None);
        await session.OpenAsync(site.Url + "isolated", CancellationToken.None);
        var tab = WebEngineAdapter.SurfaceOf(session)!.Page();
        Assert.True(await tab.EvaluateAsync<bool>("() => crossOriginIsolated"));
        Assert.Equal(
            ["de-DE", "Dispatch/23", "de-DE", "Pacific/Chatham"],
            await tab.EvaluateAsync<string[]>(
                    """
                    async () => {
                      const container = navigator.serviceWorker;
                      await container.register('/identity.js');
                      const { active } = await container.ready;
                      return new Promise((resolve) => {
                        container.addEventListener('message', (event) => resolve(event.data), { once: true });
                        active?.postMessage('identify', []);
                      });
                    }
                    """
                )
                .WaitAsync(TimeSpan.FromSeconds(30))
        );
    }

    [Fact]
    public async Task Decodes_supported_route_fetch_encodings_keeps_the_upstream_encoding_headers_and_rejects_an_undecodable_body_after_storing_its_cookies()
    {
        const string Text = "\u017c\u00f3\u0142w";
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(Text));
        }

        var body = compressed.ToArray();
        using var site = await TinySite.StartAsync(async context =>
        {
            switch (context.Request.Url!.AbsolutePath)
            {
                case "/compressed":
                    context.Response.AddHeader("Content-Encoding", "gzip");
                    await WriteAsync(context, "text/plain; charset=utf-8", body);
                    return;
                case "/encoded":
                    // Chunked, with no Content-Length, as upstream's server answers.
                    context.Response.AddHeader("Content-Encoding", "custom");
                    context.Response.ContentType = "text/plain";
                    context.Response.SendChunked = true;
                    await context.Response.OutputStream.WriteAsync("opaque"u8.ToArray());
                    context.Response.Close();
                    return;
                case "/corrupt":
                    context.Response.AddHeader("Content-Encoding", "gzip");
                    context.Response.AddHeader("Set-Cookie", "session=renewed; Path=/");
                    await WriteAsync(context, "application/json", "{\"ok\":true}");
                    return;
                default:
                    await TinySite.RespondAsync(context, Page);
                    return;
            }
        });
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                HookApp = HookApps.At(site.Url),
                BaseUrl = site.Url,
                TestTitle = "direct Chromium services",
                ActionTimeout = TimeSpan.FromSeconds(10),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var browser = session.Web();
            await browser.RouteAsync("**/compressed", async route =>
            {
                var response = await route.FetchAsync();
                await route.FulfillAsync(
                    new RouteFulfillResponse { Headers = response.Headers, BodyBytes = await response.BodyAsync() }
                );
            });
            await browser.RouteAsync("**/encoded", async route =>
            {
                var response = await route.FetchAsync();
                await route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Json = new
                        {
                            encoding = response.Headers.GetValueOrDefault("content-encoding"),
                            length = response.Headers.GetValueOrDefault("content-length"),
                            body = await response.TextAsync(),
                        },
                    }
                );
            });
            var read = await browser.EvaluateAsync<string[]>(
                "() => fetch('/compressed').then(async r => [r.headers.get('content-encoding'), r.headers.get('content-length'), await r.text()])"
            );
            Assert.Equal(["gzip", body.Length.ToString(CultureInfo.InvariantCulture), Text], read!);
            var encoded = await browser.EvaluateAsync<JsonElement>("() => fetch('/encoded').then(r => r.json())");
            Assert.Equal("custom", encoded.GetProperty("encoding").GetString());
            Assert.Equal("opaque", encoded.GetProperty("body").GetString());
            Assert.Equal(JsonValueKind.Null, encoded.GetProperty("length").ValueKind);
            await browser.RouteAsync("**/corrupt", async route =>
            {
                string text;
                try
                {
                    text = await (await route.FetchAsync()).TextAsync();
                }
                catch (E2EException cause)
                {
                    text = cause.Message;
                }

                await route.FulfillAsync(new RouteFulfillResponse { Body = text });
            });
            Assert.Contains(
                "failed to decompress 'gzip' encoding",
                await browser.EvaluateAsync<string>("() => fetch('/corrupt').then(r => r.text())"),
                StringComparison.Ordinal
            );
            Assert.Contains(
                "session=renewed",
                await browser.EvaluateAsync<string>("document.cookie"),
                StringComparison.Ordinal
            );
        });
    }

    private static Task WriteAsync(System.Net.HttpListenerContext context, string type, string body) =>
        WriteAsync(context, type, Encoding.UTF8.GetBytes(body));

    private static async Task WriteAsync(System.Net.HttpListenerContext context, string type, byte[] body)
    {
        context.Response.ContentType = type;
        context.Response.ContentLength64 = body.Length;
        await context.Response.OutputStream.WriteAsync(body);
        context.Response.Close();
    }

    [Fact]
    public async Task Partial_restores_Chromium_extended_IndexedDB_records_views_holes_invalid_dates_literal_hole_entries_through_Playwright_restoreStorage()
    {
        using var site = await TinySite.StartAsync(Page);
        var origin = site.Url.TrimEnd('/');
        var value = new JsonObject
        {
            ["id"] = 1,
            ["o"] = new JsonArray(
                Entry(
                    "ab",
                    new JsonObject
                    {
                        ["id"] = 2,
                        ["ab"] = new JsonObject { ["b"] = Base64(10, 20, 30, 40) },
                    }
                ),
                Entry(
                    "slice",
                    new JsonObject
                    {
                        ["id"] = 3,
                        ["ta"] = new JsonObject
                        {
                            ["k"] = "ui8",
                            ["buf"] = new JsonObject { ["ref"] = 2 },
                            ["o"] = 1,
                            ["l"] = 2,
                        },
                    }
                ),
                Entry("same", new JsonObject { ["ref"] = 3 }),
                Entry("badDate", new JsonObject { ["d"] = null }),
                Entry("status", "hole"),
                Entry("map", new JsonObject { ["id"] = 4, ["m"] = new JsonArray(Entry("kind", "hole")) }),
                Entry(
                    "sparse",
                    new JsonObject { ["id"] = 5, ["a"] = new JsonArray("a", new JsonObject { ["v"] = "hole" }, "c") }
                ),
                Entry("when", new JsonObject { ["id"] = 6, ["d"] = 1700000000000 }),
                Entry(
                    "byDate",
                    new JsonObject
                    {
                        ["id"] = 7,
                        ["m"] = new JsonArray(
                            new JsonObject
                            {
                                ["k"] = new JsonObject { ["ref"] = 6 },
                                ["v"] = "meeting",
                            }
                        ),
                    }
                )
            ),
        };

        await using var session = await StartAsync(site.Url);
        await session.RestoreStateAsync(Snapshot(origin, value, version: 2), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var readBack = await WebEngineAdapter
            .SurfaceOf(session)!
            .Page()
            .EvaluateAsync<JsonElement>(
                """
                () => new Promise((resolve, reject) => {
                  const open = indexedDB.open('pw-compat');
                  open.addEventListener('success', () => {
                    const req = open.result.transaction('views').objectStore('views').get('key');
                    req.addEventListener('success', () => {
                      const v = req.result;
                      resolve({
                        ab: [...new Uint8Array(v.ab)],
                        slice: [...v.slice],
                        same: [...v.same],
                        badDateIsNaN: v.badDate instanceof Date && Number.isNaN(v.badDate.getTime()),
                        status: v.status,
                        mapKind: v.map.get('kind'),
                        sparse: [v.sparse[0], v.sparse[1] ?? null, v.sparse[2]],
                        sparseLen: v.sparse.length,
                        dateKey: [...v.byDate.keys()].map((key) => key instanceof Date && key.getTime() === v.when.getTime()),
                      });
                    });
                    req.addEventListener('error', () => reject(req.error));
                  });
                  open.addEventListener('error', () => reject(open.error));
                })
                """
            );

        // Playwright for .NET adds its own `$id` to an object it returns, so the fields are read one by one.
        string Field(string name) => readBack.GetProperty(name).GetRawText();
        Assert.Equal("[10,20,30,40]", Field("ab"));
        Assert.Equal("[20,30]", Field("slice"));
        Assert.Equal("[20,30]", Field("same"));
        Assert.Equal("true", Field("badDateIsNaN"));
        Assert.Equal("\"hole\"", Field("status"));
        Assert.Equal("\"hole\"", Field("mapKind"));
        Assert.Equal("""["a",null,"c"]""", Field("sparse"));
        Assert.Equal("3", Field("sparseLen"));
        Assert.Equal("[true]", Field("dateKey"));
    }

    [Fact]
    public async Task Partial_rejects_unsupported_kinds_without_echoing_snapshot_text_invalid_Base64_bad_refs_null_offsets_and_misaligned_lengths_with_SESSION_INVALID()
    {
        using var site = await TinySite.StartAsync(Page);
        var origin = site.Url.TrimEnd('/');
        JsonObject Buf(params byte[] bytes) => new() { ["ab"] = new JsonObject { ["b"] = Base64(bytes) } };
        JsonObject Ta(string kind, JsonNode? buf, JsonNode? offset, JsonNode? length) =>
            new()
            {
                ["ta"] = new JsonObject
                {
                    ["k"] = kind,
                    ["buf"] = buf,
                    ["o"] = offset,
                    ["l"] = length,
                },
            };

        var buf4 = Buf(1, 2, 3, 4);
        var cases = new JsonNode[]
        {
            Ta("ui8", new JsonObject { ["ref"] = 999 }, 0, 2),
            Ta("ui8", new JsonObject { ["ref"] = 999, ["ab"] = buf4["ab"]!.DeepClone() }, 0, 2),
            new JsonObject
            {
                ["ta"] = new JsonObject
                {
                    ["k"] = "ui8",
                    ["buf"] = new JsonObject { ["ab"] = new JsonObject { ["b"] = "!" } },
                },
            },
            new JsonObject { ["ab"] = new JsonObject { ["b"] = null } },
            new JsonObject
            {
                ["ta"] = new JsonObject
                {
                    ["k"] = "ui8",
                    ["buf"] = new JsonObject { ["ab"] = new JsonObject { ["b"] = null } },
                },
            },
            Ta("ui16", Buf(1, 2, 3), 0, 3),
            Ta("ui8", buf4.DeepClone(), 2, 4),
            Ta("ui8", buf4.DeepClone(), null, null),
            new JsonObject
            {
                ["ta"] = new JsonObject { ["k"] = "ui8", ["b"] = "AQ@@ID" },
            },
        };

        await using var session = await StartAsync(site.Url);
        foreach (var value in cases)
        {
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.RestoreStateAsync(Snapshot(origin, value.DeepClone()), CancellationToken.None)
            );
            Assert.Equal("SESSION_INVALID", error.Code);
        }

        var secretKind = new JsonObject
        {
            ["ta"] = new JsonObject { ["k"] = "secret-kind-token", ["b"] = Base64(1, 2) },
        };
        var dataView = new JsonObject
        {
            ["ta"] = new JsonObject { ["k"] = "dv", ["b"] = Base64(1, 2) },
        };
        var blob = new JsonObject
        {
            ["id"] = 1,
            ["blob"] = new JsonObject { ["b"] = Base64(1, 2), ["type"] = "application/octet-stream" },
        };
        foreach (var value in new JsonNode[] { secretKind, dataView, blob })
        {
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.RestoreStateAsync(Snapshot(origin, value), CancellationToken.None)
            );
            Assert.Equal("SESSION_INVALID", error.Code);
            Assert.DoesNotContain("secret-kind-token", error.Message, StringComparison.Ordinal);
        }

        // Large valid Base64 payloads (8 MiB) validate without exhausting a stack.
        var large = new JsonObject
        {
            ["ab"] = new JsonObject { ["b"] = Convert.ToBase64String(new byte[8 * 1024 * 1024]) },
        };
        await session.RestoreStateAsync(Snapshot(origin, large), CancellationToken.None);
    }

    // Partial: upstream spies on its CDP session to assert DOM.setFileInputFiles is never sent; Playwright drives CDP in the port.
    [Fact]
    public async Task Partial_sends_upload_bytes_to_a_connected_browser_without_exposing_the_local_path()
    {
        using var site = await TinySite.StartAsync(
            """<!DOCTYPE html><html><body><input id="file" type="file"></body></html>"""
        );
        await using var remote = await RemoteChrome.LaunchAsync();
        var directory = Directory.CreateTempSubdirectory("e2e-upload-");
        try
        {
            var file = Path.Combine(directory.FullName, "sample.txt");
            await File.WriteAllTextAsync(file, "uploaded");
            await using var session = await new WebEngineAdapter(
                new WebEngineOptions
                {
                    Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint) },
                }
            ).StartAsync(
                new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(30) },
                CancellationToken.None
            );
            await session.OpenAsync(site.Url, CancellationToken.None);
            var input = Assert.Single(
                await session.LocateAsync(
                    WebLocators.SelectorNode("#file"),
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
            await session.PerformAsync(input, new LocatorAction.SetInputFiles([file]), CancellationToken.None);
            Assert.Equal(
                "uploaded",
                await WebEngineAdapter
                    .SurfaceOf(session)!
                    .Page()
                    .EvaluateAsync<string>("() => document.getElementById('file').files[0].text()")
            );
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Waits_on_in_flight_dispose_without_rethrowing_prior_cleanup_failures_on_a_second_caller()
    {
        await using var chrome = await RemoteChrome.LaunchAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releases = 0;
        var cloud = new ToyCloud(BrowserProviderScope.Attempt)
        {
            OnAcquire = (request, token) =>
                Task.FromResult(new BrowserLease { Id = "lease-1", CdpEndpoint = chrome.Endpoint }),
            OnRelease = async (lease, context, token) =>
            {
                Interlocked.Increment(ref releases);
                await gate.Task;
                throw new InvalidOperationException("lease release failed");
            },
        };
        var engine = WebEngine.Create(new WebEngineOptions { Browser = cloud });
        var lines = new List<string>();
        var preparation = new Prepared(engine, await engine.Prepare!(PrepareOptions(1, lines.Add)), lines);
        var worker = await StartedAsync(preparation);
        try
        {
            var handle = await OpenedAsync(worker);
            var budget = new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) };
            var first = handle.Dispose!(budget);
            var second = handle.Dispose!(budget);
            await LeaseTestKit.Eventually(() => Volatile.Read(ref releases) == 1);
            Assert.False(second.IsCompleted);
            gate.SetResult();
            var error = await Assert.ThrowsAnyAsync<Exception>(() => first);
            Assert.Contains("lease release failed", error.Message, StringComparison.Ordinal);
            await second;
            Assert.Equal(1, releases);
        }
        finally
        {
            gate.TrySetResult();
            await DisposeAsync(worker, preparation);
        }
    }
}
