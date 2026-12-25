// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.WebAppLog;

public sealed partial class AppLogTests
{
    private const string TracedPage = """
        <!doctype html><html><body><h1>Traced</h1>
        <script src="/static.js"></script>
        <script src="/missing.js"></script>
        <script>
          window.tracedDone = Promise.all([
            fetch('/api/ok'),
            fetch('/api/big'),
            fetch('/api/gzip-big'),
            fetch('/api/abort-mid').then((r) => r.text()).catch(() => undefined),
            fetch('/api/abort-late').then((r) => r.text()).catch(() => undefined),
            fetch('/api/sse-reset').then((r) => r.text()).catch(() => undefined),
            fetch('/api/todos'),
            fetch('/api/moved'),
          ]).then(() => true);
        </script></body></html>
        """;

    private const string PollingPage = """
        <!doctype html><html><body><h1>Polling</h1><script>
          window.slowHeaders = 0;
          window.stalledHeaders = 0;
          fetch('/api/stalled-503').then(() => { window.stalledHeaders += 1; }).catch(() => undefined);
          const poll = () => {
            fetch('/api/slow-json')
              .then((response) => { window.slowHeaders += 1; return response.text(); })
              .catch(() => undefined);
          };
          poll();
          setInterval(poll, 30);
        </script></body></html>
        """;

    private const string UnreadPage = """
        <!doctype html><html><body><h1>Unread</h1><script>
          window.unreadStatus = fetch('/api/unread-500').then((r) => r.status);
          fetch('/api/stalled-502').then((r) => r.status);
        </script></body></html>
        """;

    private static RawSite StartTracedSite() =>
        new(
            async (path, response) =>
            {
                switch (path)
                {
                    case "/traced":
                        await response.SendAsync("200 OK", "text/html", TracedPage);
                        break;
                    case "/static.js":
                        await response.SendAsync("200 OK", "application/javascript", "window.__loaded = true;");
                        break;
                    case "/api/moved":
                        await response.SendAsync("302 Found", null, [], "location: /api/ok");
                        break;
                    case "/api/ok":
                        await response.SendAsync(
                            "200 OK",
                            "application/json",
                            "{\"ok\":true,\"accessToken\":\"unregistered-jwt-token\"}"
                        );
                        break;
                    case "/api/big":
                        await response.SendAsync(
                            "500 Internal Server Error",
                            "application/json",
                            $"{{\"pad\":\"{new string('x', 70_000)}\"}}"
                        );
                        break;
                    case "/api/gzip-big":
                        await response.SendAsync(
                            "500 Internal Server Error",
                            "application/json",
                            Gzip($"{{\"blob\":\"{Convert.ToBase64String(RandomNumberGenerator.GetBytes(6_000))}\"}}"),
                            "content-encoding: gzip"
                        );
                        break;
                    case "/api/abort-mid":
                    case "/api/abort-late":
                        await response.HeadAsync("200 OK", "content-type: text/plain", "content-length: 10000");
                        await response.WriteAsync("partial");
                        await Task.Delay(path == "/api/abort-mid" ? 15 : 350);
                        break;
                    case "/api/sse-reset":
                        await response.HeadAsync(
                            "200 OK",
                            "content-type: text/event-stream",
                            "transfer-encoding: chunked"
                        );
                        await response.WriteAsync("d\r\ndata: hello\n\n\r\n");
                        await Task.Delay(25);
                        break;
                    case "/api/stalled-503":
                        await response.HeadAsync(
                            "503 Service Unavailable",
                            "content-type: application/json",
                            "content-length: 50"
                        );
                        await response.WriteAsync("{\"err\":");
                        await response.StallAsync();
                        break;
                    case "/polling":
                        await response.SendAsync("200 OK", "text/html", PollingPage);
                        break;
                    case "/api/slow-json":
                        await response.HeadAsync("200 OK", "content-type: application/json", "content-length: 15");
                        await Task.Delay(200);
                        await response.WriteAsync("{\"poll\":\"ok!!\"}");
                        break;
                    case "/unread":
                        await response.SendAsync("200 OK", "text/html", UnreadPage);
                        break;
                    case "/api/unread-500":
                        await response.SendAsync(
                            "500 Internal Server Error",
                            "application/json",
                            "{\"error\":\"unread\"}"
                        );
                        break;
                    case "/api/stalled-502":
                        await response.HeadAsync(
                            "502 Bad Gateway",
                            "content-type: application/json",
                            "transfer-encoding: chunked"
                        );
                        await response.WriteAsync("9\r\n{\"error\":\r\n");
                        await response.StallAsync();
                        break;
                    case "/api/todos":
                        await response.SendAsync("500 Internal Server Error", "application/json", "{}");
                        break;
                    default:
                        await response.SendAsync("404 Not Found", null, []);
                        break;
                }
            }
        );

    [Theory]
    [InlineData(BrowserName.Chromium, @"^net::ERR_")]
    [InlineData(BrowserName.Firefox, @"^NS_ERROR_")]
    public async Task Captures_2xx_API_document_metadata_and_4xx_5xx_bounded_bodies_when_traced_on_browser(
        BrowserName browser,
        string transportError
    )
    {
        if (browser == BrowserName.Firefox && !await FirefoxInstalledAsync())
        {
            return;
        }

        using var site = StartTracedSite();
        var url = site.Url;
        var events = new ConcurrentQueue<EngineEvent>();
        await using var session = await StartTracedAsync(url + "/", events, browser);
        await session.OpenAsync(url + "/traced", CancellationToken.None);
        await EvaluateAsync(session, "window.tracedDone");
        await FlushAsync(session);

        var network = events.OfType<EngineEvent.Network>().ToList();
        Assert.DoesNotContain(network, entry => entry.Url.EndsWith("/static.js", StringComparison.Ordinal));
        AssertContainsTimed(network, $"{url}/traced", 200, "document", "text/html");
        AssertContainsTimed(network, $"{url}/missing.js", 404, "script", null);
        AssertContainsTimed(network, $"{url}/api/ok", 200, "fetch", "application/json");
        Assert.Contains(network, entry =>
            entry
                is {
                    Method: "GET",
                    Status: 500,
                    ResourceType: "fetch",
                    ContentType: "application/json",
                    ResponseBody: "{}",
                    ResponseBytes: 2,
                    StartedAt: not null,
                    DurationMs: not null
                }
            && entry.Url == $"{url}/api/todos"
        );
        var moved = Assert.Single(network, entry => entry.Url == $"{url}/api/moved");
        Assert.Equal(((int?)302, "fetch"), (moved.Status, moved.ResourceType));
        Assert.Equal(2, network.Count(entry => entry.Url == $"{url}/api/ok" && entry.Status == 200));
        var ok = network.First(entry => entry.Url.EndsWith("/api/ok", StringComparison.Ordinal));
        Assert.Null(ok.ResponseBody);
        Assert.DoesNotContain("unregistered-jwt-token", JsonSerializer.Serialize(network), StringComparison.Ordinal);
        var big = network.First(entry => entry.Url.EndsWith("/api/big", StringComparison.Ordinal));
        Assert.Equal(
            ("GET", (int?)500, "fetch", "application/json"),
            (big.Method, big.Status, big.ResourceType, big.ContentType)
        );
        Assert.True(big.ResponseBytes > 64_000);
        Assert.Null(big.ResponseBody);
        var gzipBig = network.First(entry => entry.Url.EndsWith("/api/gzip-big", StringComparison.Ordinal));
        Assert.Equal(
            ("GET", (int?)500, "fetch", "application/json"),
            (gzipBig.Method, gzipBig.Status, gzipBig.ResourceType, gzipBig.ContentType)
        );
        Assert.Null(gzipBig.ResponseBody);
        var aborted = Assert.Single(network, entry => entry.Url.EndsWith("/api/abort-mid", StringComparison.Ordinal));
        Assert.Matches(transportError, aborted.Error);
        var lateAborted = Assert.Single(network, entry =>
            entry.Url.EndsWith("/api/abort-late", StringComparison.Ordinal)
        );
        Assert.Matches(transportError, lateAborted.Error);
        Assert.Equal(200, lateAborted.Status);
        var sseReset = network.Where(entry => entry.Url.EndsWith("/api/sse-reset", StringComparison.Ordinal)).ToList();
        Assert.Contains(sseReset, entry => entry.Status == 200);
        Assert.Contains(sseReset, entry => entry.Error is { } error && Regex.IsMatch(error, transportError));
    }

    [Fact]
    public async Task Reports_a_traced_5xx_the_page_never_reads_or_whose_body_stalls_before_the_handle_flushes_once()
    {
        using var site = StartTracedSite();
        var url = site.Url;
        var events = new ConcurrentQueue<EngineEvent>();
        await using var session = await StartTracedAsync(url + "/", events);
        await session.OpenAsync(url + "/unread", CancellationToken.None);
        Assert.Equal(500, (await EvaluateAsync(session, "window.unreadStatus"))!.Value.GetInt32());

        List<EngineEvent.Network> Errors() =>
            [
                .. events
                    .OfType<EngineEvent.Network>()
                    .Where(entry => entry.Url.Contains("/api/", StringComparison.Ordinal)),
            ];
        await PollAsync(() => Task.FromResult(Errors().Count >= 2), TimeSpan.FromSeconds(2));
        Assert.Contains(Errors(), entry =>
            entry.Url == $"{url}/api/unread-500" && entry is { Status: 500, ResponseBody: "{\"error\":\"unread\"}" }
        );
        Assert.Contains(Errors(), entry => entry.Url == $"{url}/api/stalled-502" && entry.Status == 502);
        await FlushAsync(session);
        Assert.Equal(2, Errors().Count);
    }

    [Fact]
    public async Task Never_reads_response_bodies_from_file_URLs_and_bounds_flush_under_continuous_polling()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-web-net-file-").FullName;
        try
        {
            var appDir = Path.Combine(dir, "app");
            Directory.CreateDirectory(appDir);
            var secretFile = Path.Combine(dir, "secret.json");
            await File.WriteAllTextAsync(secretFile, "{\"secret\":\"do-not-read\"}");
            var indexFile = Path.Combine(appDir, "index.html");
            var secretUrl = new Uri(secretFile).AbsoluteUri;
            var indexUrl = new Uri(indexFile).AbsoluteUri;
            await File.WriteAllTextAsync(indexFile, $"<!doctype html><iframe src=\"{secretUrl}\"></iframe>");
            var fileEvents = new ConcurrentQueue<EngineEvent>();
            await using (var session = await StartTracedAsync(indexUrl, fileEvents))
            {
                await session.OpenAsync(indexUrl, CancellationToken.None);
                await FlushAsync(session);
                Assert.DoesNotContain(fileEvents.OfType<EngineEvent.Network>(), entry =>
                    entry.Url == secretUrl && entry.ResponseBody is not null
                );
                Assert.DoesNotContain(
                    "do-not-read",
                    JsonSerializer.Serialize(fileEvents.OfType<EngineEvent.Network>()),
                    StringComparison.Ordinal
                );
            }

            using var site = StartTracedSite();
            var events = new ConcurrentQueue<EngineEvent>();
            await using var polling = await StartTracedAsync(site.Url + "/", events);
            await polling.OpenAsync(site.Url + "/polling", CancellationToken.None);
            await PollAsync(
                async () => (await EvaluateAsync(polling, "window.stalledHeaders ?? 0"))!.Value.GetInt32() == 1,
                TimeSpan.FromSeconds(5)
            );
            Assert.Equal(1, (await EvaluateAsync(polling, "window.stalledHeaders ?? 0"))!.Value.GetInt32());
            await PollAsync(
                async () => (await EvaluateAsync(polling, "window.slowHeaders ?? 0"))!.Value.GetInt32() >= 2,
                TimeSpan.FromSeconds(5)
            );
            Assert.True((await EvaluateAsync(polling, "window.slowHeaders ?? 0"))!.Value.GetInt32() >= 2);
            var started = Stopwatch.StartNew();
            await FlushAsync(polling);
            Assert.True(started.ElapsedMilliseconds < 1_500);
            var stalled = Assert.Single(events.OfType<EngineEvent.Network>(), entry =>
                entry.Url.EndsWith("/api/stalled-503", StringComparison.Ordinal)
            );
            Assert.Equal(
                ((int?)503, "application/json", (long?)50),
                (stalled.Status, stalled.ContentType, stalled.ResponseBytes)
            );
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // A session that keeps a trace takes screens, which is what makes its network trace tell successful requests and read error bodies.
    private static Task<IEngineSession> StartTracedAsync(
        string baseUrl,
        ConcurrentQueue<EngineEvent> events,
        BrowserName browser = BrowserName.Chromium
    ) =>
        new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser }).StartAsync(
            new EngineStartOptions
            {
                BaseUrl = baseUrl,
                AppLog = _ => { },
                Screen = _ => { },
                OnEvent = events.Enqueue,
            },
            CancellationToken.None
        );

    private static Task<JsonElement?> EvaluateAsync(IEngineSession session, string expression) =>
        ((IBrowserSession)session).EvaluateAsync(expression, null, hasArg: false, CancellationToken.None);

    private static Task FlushAsync(IEngineSession session) =>
        session.SettleAttemptAsync(TimeSpan.FromSeconds(10), CancellationToken.None);

    private static async Task PollAsync(Func<Task<bool>> condition, TimeSpan limit)
    {
        var watch = Stopwatch.StartNew();
        while (!await condition() && watch.Elapsed < limit)
        {
            await Task.Delay(50);
        }
    }

    private static async Task<bool> FirefoxInstalledAsync()
    {
        using var playwright = await Playwright.CreateAsync();
        return File.Exists(playwright.Firefox.ExecutablePath);
    }

    private static void AssertContainsTimed(
        IEnumerable<EngineEvent.Network> network,
        string url,
        int status,
        string resourceType,
        string? contentType
    ) =>
        Assert.Contains(network, entry =>
            entry.Method == "GET"
            && entry.Url == url
            && entry.Status == status
            && entry.ResourceType == resourceType
            && (contentType is null || entry.ContentType == contentType)
            && entry.StartedAt is not null
            && entry.DurationMs is not null
        );

    private static byte[] Gzip(string text)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal))
        {
            gzip.Write(Encoding.UTF8.GetBytes(text));
        }

        return compressed.ToArray();
    }
}
