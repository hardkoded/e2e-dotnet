// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace E2E.Tests.Network;

/// <summary>Upstream's <c>describe('installNetworkTrace')</c> (<c>packages/web/tests/unit/network.test.ts</c>).</summary>
public sealed class InstallNetworkTraceTests
{
    [Fact]
    public async Task Emits_exactly_one_failed_event_when_a_traced_2xx_transfer_resets_more_than_250_ms_after_headers()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var (emitter, events, handle) = Install(clock: clock);

        var req = Request(new("https://app.test/api/late-reset") { ResponseStart = 12 }, clock);
        var res = FakeResponse.Of(
            req.Request,
            200,
            Headers(("content-type", "application/json"), ("content-length", "500"))
        );
        emitter.Emit(nameof(IBrowserContext.Response), res);
        clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Empty(events);

        req.SetFailure("net::ERR_CONNECTION_RESET");
        req.SetResponseEnd(310);
        emitter.Emit(nameof(IBrowserContext.RequestFailed), req.Request);
        await handle.FlushAsync(CancellationToken.None);

        var item = Assert.Single(events);
        Assert.Equal(
            ("GET", "https://app.test/api/late-reset", (int?)200, "net::ERR_CONNECTION_RESET", (long?)310),
            (item.Method, item.Url, item.Status, item.Error, item.DurationMs)
        );
    }

    [Fact]
    public async Task Emits_the_status_event_without_fabricating_an_error_when_body_reading_rejects_on_target_close_and_request_failure_is_null()
    {
        var (emitter, events, handle) = Install();

        var req = Request(new("https://app.test/api/closing-tab") { ResponseStart = 8, ResponseEnd = 15 });
        var res = FakeResponse.Of(
            req.Request,
            500,
            Headers(("content-type", "application/json"), ("content-length", "20")),
            () => Task.FromException<byte[]>(new PlaywrightException("Target page, context or browser has been closed"))
        );
        emitter.Emit(nameof(IBrowserContext.Response), res);
        emitter.Emit(nameof(IBrowserContext.RequestFinished), req.Request);
        await handle.FlushAsync(CancellationToken.None);

        var item = Assert.Single(events);
        Assert.Equal(
            ("GET", "https://app.test/api/closing-tab", (int?)500, "application/json", (long?)20, (long?)15),
            (item.Method, item.Url, item.Status, item.ContentType, item.ResponseBytes, item.DurationMs)
        );
        Assert.Null(item.Error);
        Assert.Null(item.ResponseBody);
    }

    [Fact]
    public async Task Keeps_flush_bounded_and_stops_admitting_new_body_reads_while_draining()
    {
        var (emitter, events, handle) = Install();

        var bodyReadCalls = 0;
        var req1 = Request(new("https://app.test/api/in-flight") { ResponseEnd = 10 });
        var res1 = FakeResponse.Of(
            req1.Request,
            500,
            Headers(("content-type", "application/json"), ("content-length", "15")),
            async () =>
            {
                Interlocked.Increment(ref bodyReadCalls);
                await Task.Delay(60);
                return Utf8("{\"err\":\"busy\"}");
            }
        );
        emitter.Emit(nameof(IBrowserContext.Response), res1);
        emitter.Emit(nameof(IBrowserContext.RequestFinished), req1.Request);

        var flushing = handle.FlushAsync(CancellationToken.None);
        var req2 = Request(new("https://app.test/api/during-flush") { ResponseEnd = 5 });
        var res2 = FakeResponse.Of(
            req2.Request,
            500,
            Headers(("content-type", "application/json"), ("content-length", "12")),
            () =>
            {
                Interlocked.Increment(ref bodyReadCalls);
                return Task.FromResult(Utf8("{\"ok\":false}"));
            }
        );
        emitter.Emit(nameof(IBrowserContext.Response), res2);
        emitter.Emit(nameof(IBrowserContext.RequestFinished), req2.Request);

        var started = System.Diagnostics.Stopwatch.StartNew();
        await flushing;
        Assert.True(started.ElapsedMilliseconds < 500);
        Assert.Equal(1, bodyReadCalls);
        var first = events.First();
        Assert.Equal(
            ("https://app.test/api/in-flight", (int?)500, "{\"err\":\"busy\"}"),
            (first.Url, first.Status, first.ResponseBody)
        );
    }

    [Fact]
    public void Allows_a_non_cancellation_transport_failure_after_an_early_SSE_or_attachment_header_row_while_ignoring_cancellation()
    {
        var (emitter, events, _) = Install();

        var sseReq = Request(new("https://app.test/api/events") { ResourceType = "eventsource", ResponseStart = 4 });
        var sseRes = FakeResponse.Of(sseReq.Request, 200, Headers(("content-type", "text/event-stream")));
        emitter.Emit(nameof(IBrowserContext.Response), sseRes);
        var first = Assert.Single(events);
        Assert.Equal(("https://app.test/api/events", (int?)200), (first.Url, first.Status));

        sseReq.SetFailure("net::ERR_INCOMPLETE_CHUNKED_ENCODING");
        sseReq.SetResponseEnd(120);
        emitter.Emit(nameof(IBrowserContext.RequestFailed), sseReq.Request);
        Assert.Equal(2, events.Count);
        var second = events.ElementAt(1);
        Assert.Equal(
            ("https://app.test/api/events", "net::ERR_INCOMPLETE_CHUNKED_ENCODING", (long?)120),
            (second.Url, second.Error, second.DurationMs)
        );

        var dlReq = Request(new("https://app.test/api/export.csv") { ResponseStart = 5 });
        var dlRes = FakeResponse.Of(
            dlReq.Request,
            200,
            Headers(("content-disposition", "attachment; filename=\"export.csv\""))
        );
        emitter.Emit(nameof(IBrowserContext.Response), dlRes);
        dlReq.SetFailure("net::ERR_ABORTED");
        emitter.Emit(nameof(IBrowserContext.RequestFailed), dlReq.Request);
        var download = Assert.Single(events, item => item.Url.EndsWith("/export.csv", StringComparison.Ordinal));
        Assert.Equal(200, download.Status);
    }

    [Fact]
    public async Task Drains_open_held_responses_during_flush_without_duplicating_a_later_requestfinished()
    {
        var (emitter, events, handle) = Install();

        var req = Request(new("https://app.test/api/stalled-503") { ResponseStart = 25 });
        var res = FakeResponse.Of(
            req.Request,
            503,
            Headers(("content-type", "application/json"), ("content-length", "64"))
        );
        emitter.Emit(nameof(IBrowserContext.Response), res);
        Assert.Empty(events);

        await handle.FlushAsync(CancellationToken.None);
        var item = Assert.Single(events);
        Assert.Equal(
            ("https://app.test/api/stalled-503", (int?)503, "application/json", (long?)64, (long?)25),
            (item.Url, item.Status, item.ContentType, item.ResponseBytes, item.DurationMs)
        );
        Assert.Null(item.ResponseBody);

        emitter.Emit(nameof(IBrowserContext.RequestFinished), req.Request);
        Assert.Single(events);
    }

    [Fact]
    public void Reports_a_held_4xx_5xx_status_only_once_its_transfer_stays_open_500_ms_without_duplicating_a_later_requestfinished()
    {
        var clock = new CountingTimeProvider();
        var (emitter, events, _) = Install(clock: clock);

        var req = Request(new("https://app.test/api/stalled-502"), clock);
        emitter.Emit(
            nameof(IBrowserContext.Response),
            FakeResponse.Of(req.Request, 502, Headers(("content-type", "application/json")), () =>
                Task.FromResult(Utf8("{\"error\":\"late\"}"))
            )
        );
        clock.Advance(TimeSpan.FromMilliseconds(499));
        Assert.Empty(events);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        var item = Assert.Single(events);
        Assert.Equal(("https://app.test/api/stalled-502", (int?)502), (item.Url, item.Status));
        Assert.Null(item.ResponseBody);

        emitter.Emit(nameof(IBrowserContext.RequestFinished), req.Request);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(events);
        Assert.Equal(0, clock.LiveTimers);
    }

    [Fact]
    public async Task Preserves_a_queued_attachment_or_stream_status_row_when_ERR_ABORTED_fires_while_another_body_read_is_in_flight()
    {
        var (emitter, events, handle) = Install();

        var resolveBody = new TaskCompletionSource<byte[]>();
        var slowReq = Request(new("https://app.test/api/slow") { ResponseEnd = 10 });
        var slowRes = FakeResponse.Of(
            slowReq.Request,
            500,
            Headers(("content-type", "application/json"), ("content-length", "15")),
            () => resolveBody.Task
        );
        emitter.Emit(nameof(IBrowserContext.Response), slowRes);
        emitter.Emit(nameof(IBrowserContext.RequestFinished), slowReq.Request);

        var dlReq = Request(new("https://app.test/api/failing-export.csv") { ResponseStart = 6 });
        var dlRes = FakeResponse.Of(
            dlReq.Request,
            503,
            Headers(("content-disposition", "attachment; filename=\"failing-export.csv\""))
        );
        emitter.Emit(nameof(IBrowserContext.Response), dlRes);
        dlReq.SetFailure("net::ERR_ABORTED");
        emitter.Emit(nameof(IBrowserContext.RequestFailed), dlReq.Request);

        var sseReq = Request(new("https://app.test/api/live") { ResourceType = "eventsource", ResponseStart = 7 });
        var sseRes = FakeResponse.Of(sseReq.Request, 200, Headers(("content-type", "text/event-stream")));
        emitter.Emit(nameof(IBrowserContext.Response), sseRes);
        sseReq.SetFailure("net::ERR_INCOMPLETE_CHUNKED_ENCODING");
        sseReq.SetResponseEnd(40);
        emitter.Emit(nameof(IBrowserContext.RequestFailed), sseReq.Request);

        resolveBody.SetResult(Utf8("{\"err\":\"slow\"}"));
        await handle.FlushAsync(CancellationToken.None);

        Assert.Collection(
            events,
            item =>
                Assert.Equal(
                    ("https://app.test/api/slow", (int?)500, "{\"err\":\"slow\"}"),
                    (item.Url, item.Status, item.ResponseBody)
                ),
            item => Assert.Equal(("https://app.test/api/failing-export.csv", (int?)503), (item.Url, item.Status)),
            item => Assert.Equal(("https://app.test/api/live", (int?)200), (item.Url, item.Status)),
            item =>
                Assert.Equal(
                    ("https://app.test/api/live", "net::ERR_INCOMPLETE_CHUNKED_ENCODING", (long?)40),
                    (item.Url, item.Error, item.DurationMs)
                )
        );
        Assert.DoesNotContain(events, item => item.Error == "net::ERR_ABORTED");
    }

    [Fact]
    public void Preserves_HTTP_status_and_statusText_alongside_a_post_headers_connection_reset()
    {
        var (emitter, events, _) = Install();

        var req = Request(new("https://app.test/api/503-reset") { ResponseStart = 10 });
        var res = FakeResponse.Of(
            req.Request,
            503,
            Headers(("content-type", "application/json"), ("content-length", "42")),
            statusText: "Service Unavailable"
        );
        emitter.Emit(nameof(IBrowserContext.Request), req.Request);
        emitter.Emit(nameof(IBrowserContext.Response), res);
        req.SetFailure("net::ERR_CONNECTION_RESET");
        req.SetResponseEnd(55);
        emitter.Emit(nameof(IBrowserContext.RequestFailed), req.Request);

        var item = Assert.Single(events);
        Assert.Equal(
            (
                "https://app.test/api/503-reset",
                (int?)503,
                "Service Unavailable",
                "net::ERR_CONNECTION_RESET",
                "application/json",
                (long?)42,
                (long?)55
            ),
            (item.Url, item.Status, item.StatusText, item.Error, item.ContentType, item.ResponseBytes, item.DurationMs)
        );
    }

    [Fact]
    public void Times_a_Firefox_failure_from_the_request_start_not_from_the_header_time_Playwright_reports_as_its_end()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var (emitter, events, _) = Install(clock: clock);

        var req = Request(new("https://app.test/api/stream") { ResponseStart = 10, ResponseEnd = 10 }, clock);
        emitter.Emit(nameof(IBrowserContext.Request), req.Request);
        emitter.Emit(
            nameof(IBrowserContext.Response),
            FakeResponse.Of(req.Request, 200, Headers(("content-type", "application/json")))
        );
        clock.Advance(TimeSpan.FromMilliseconds(80));
        req.SetFailure("NS_ERROR_NET_RESET");
        emitter.Emit(nameof(IBrowserContext.RequestFailed), req.Request);

        var item = Assert.Single(events);
        Assert.Equal(
            ("https://app.test/api/stream", (int?)200, "NS_ERROR_NET_RESET"),
            (item.Url, item.Status, item.Error)
        );
        Assert.True(item.DurationMs >= 70);
    }

    [Fact]
    public async Task Reads_only_http_s_bodies_decoding_Firefox_raw_bytes_with_the_declared_charset_and_WebKit_text_as_UTF_8()
    {
        var (emitter, events, handle) = Install();
        var read = new ConcurrentQueue<string>();
        void Serve(string url, string contentType, byte[] body)
        {
            var req = Request(new(url));
            emitter.Emit(
                nameof(IBrowserContext.Response),
                FakeResponse.Of(
                    req.Request,
                    500,
                    Headers(
                        ("content-type", contentType),
                        ("content-length", body.Length.ToString(CultureInfo.InvariantCulture))
                    ),
                    () =>
                    {
                        read.Enqueue(url);
                        return Task.FromResult(body);
                    }
                )
            );
            emitter.Emit(nameof(IBrowserContext.RequestFinished), req.Request);
        }

        Serve("file:///Users/me/secret.json", "application/json", Utf8("{\"secret\":\"do-not-read\"}"));
        Serve("https://app.test/api/legacy", "text/plain; charset=ISO-8859-1", [0x63, 0x61, 0x66, 0xe9]);
        await handle.FlushAsync(CancellationToken.None);

        Assert.Equal(["https://app.test/api/legacy"], read);
        Assert.Collection(
            events,
            item => Assert.Equal(("file:///Users/me/secret.json", (int?)500), (item.Url, item.Status)),
            item =>
                Assert.Equal(
                    ("https://app.test/api/legacy", (int?)500, "café"),
                    (item.Url, item.Status, item.ResponseBody)
                )
        );
        Assert.Null(events.First().ResponseBody);

        var (webkit, webkitEvents, webkitHandle) = Install(BrowserName.Webkit);
        var request = Request(new("https://app.test/api/legacy") { ResponseBodySize = 4 });
        webkit.Emit(
            nameof(IBrowserContext.Response),
            FakeResponse.Of(request.Request, 500, Headers(("content-type", "text/plain; charset=ISO-8859-1")), () =>
                Task.FromResult(Utf8("café"))
            )
        );
        webkit.Emit(nameof(IBrowserContext.RequestFinished), request.Request);
        await webkitHandle.FlushAsync(CancellationToken.None);
        var only = Assert.Single(webkitEvents);
        Assert.Equal(
            ("https://app.test/api/legacy", "café", (long?)4),
            (only.Url, only.ResponseBody, only.ResponseBytes)
        );
    }

    [Fact]
    public async Task Never_reads_2xx_bodies_skips_compressed_5xx_bodies_and_holds_concurrency_slots_until_timed_out_IPC_reads_settle()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var (emitter, events, handle) = Install(clock: clock);

        var okBodyReads = 0;
        var okReq = Request(new("https://app.test/api/session") { ResponseEnd = 8 }, clock);
        var okRes = FakeResponse.Of(
            okReq.Request,
            200,
            Headers(("content-type", "application/json"), ("content-length", "36")),
            () =>
            {
                okBodyReads++;
                return Task.FromResult(Utf8("{\"accessToken\":\"unregistered-jwt\"}"));
            }
        );
        emitter.Emit(nameof(IBrowserContext.Response), okRes);
        emitter.Emit(nameof(IBrowserContext.RequestFinished), okReq.Request);
        Assert.Equal(0, okBodyReads);
        var ok = events.First();
        Assert.Equal(("https://app.test/api/session", (int?)200, (long?)36), (ok.Url, ok.Status, ok.ResponseBytes));
        Assert.Null(ok.ResponseBody);

        var gzipBodyReads = 0;
        var gzipReq = Request(new("https://app.test/api/gzip") { ResponseEnd = 12 }, clock);
        var gzipRes = FakeResponse.Of(
            gzipReq.Request,
            500,
            Headers(("content-type", "application/json"), ("content-encoding", "gzip"), ("content-length", "29")),
            () =>
            {
                gzipBodyReads++;
                return Task.FromResult(Utf8("{\"huge\":true}"));
            }
        );
        emitter.Emit(nameof(IBrowserContext.Response), gzipRes);
        emitter.Emit(nameof(IBrowserContext.RequestFinished), gzipReq.Request);
        Assert.Equal(0, gzipBodyReads);
        var gzip = events.ElementAt(1);
        Assert.Equal(("https://app.test/api/gzip", (int?)500, (long?)29), (gzip.Url, gzip.Status, gzip.ResponseBytes));
        Assert.Null(gzip.ResponseBody);

        var resolvers = new List<TaskCompletionSource<byte[]>>();
        var bodyReadsStarted = 0;
        void Serve(string url, Func<Task<byte[]>> body)
        {
            var req = Request(new(url) { ResponseEnd = 5 }, clock);
            emitter.Emit(
                nameof(IBrowserContext.Response),
                FakeResponse.Of(
                    req.Request,
                    500,
                    Headers(("content-type", "application/json"), ("content-length", "15")),
                    body
                )
            );
            emitter.Emit(nameof(IBrowserContext.RequestFinished), req.Request);
        }

        for (var index = 0; index < 8; index++)
        {
            Serve($"https://app.test/api/concurrent/{index}", () =>
            {
                bodyReadsStarted++;
                var source = new TaskCompletionSource<byte[]>();
                resolvers.Add(source);
                return source.Task;
            });
        }

        Assert.Equal(8, bodyReadsStarted);
        clock.Advance(TimeSpan.FromMilliseconds(300));
        await WaitUntilAsync(() => Concurrent().Count() == 8);
        Assert.Equal(8, Concurrent().Count());
        Assert.All(Concurrent(), item => Assert.Null(item.ResponseBody));

        Serve("https://app.test/api/ninth", () =>
        {
            bodyReadsStarted++;
            return Task.FromResult(Utf8("{\"err\":\"ninth\"}"));
        });
        Assert.Equal(8, bodyReadsStarted);
        await WaitUntilAsync(() => events.Any(item => item.Url.EndsWith("/api/ninth", StringComparison.Ordinal)));
        Assert.Null(events.Single(item => item.Url.EndsWith("/api/ninth", StringComparison.Ordinal)).ResponseBody);

        resolvers[0].SetResult(Utf8("{\"late\":true}"));
        // The slot frees in a continuation off this thread: the wait is upstream's advance of 10 ms. The reads' clock is the fake one.
        await Task.Delay(200);
        Serve("https://app.test/api/tenth", () =>
        {
            bodyReadsStarted++;
            return Task.FromResult(Utf8("{\"err\":\"tenth\"}"));
        });
        await handle.FlushAsync(CancellationToken.None);
        Assert.Equal(9, bodyReadsStarted);
        Assert.Equal(
            "{\"err\":\"tenth\"}",
            events.Single(item => item.Url.EndsWith("/api/tenth", StringComparison.Ordinal)).ResponseBody
        );

        foreach (var source in resolvers.Skip(1))
        {
            source.SetResult([]);
        }

        IEnumerable<EngineEvent.Network> Concurrent() =>
            events.Where(item => item.Url.Contains("/api/concurrent/", StringComparison.Ordinal));
    }

    private static (
        FakeContext Emitter,
        ConcurrentQueue<EngineEvent.Network> Events,
        NetworkTraceHandle Handle
    ) Install(BrowserName browserName = BrowserName.Firefox, TimeProvider? clock = null)
    {
        var emitter = FakeContext.Of();
        var events = new ConcurrentQueue<EngineEvent.Network>();
        var handle = global::E2E.Engine.Network.InstallNetworkTrace(
            emitter.Context,
            events.Enqueue,
            () => true,
            browserName,
            clock
        );
        return (emitter, events, handle);
    }

    private static FakeRequest Request(FakeRequestOptions options, TimeProvider? clock = null) =>
        FakeRequest.Of(options, clock);

    private static Dictionary<string, string> Headers(params (string Name, string Value)[] headers) =>
        headers.ToDictionary(header => header.Name, header => header.Value, StringComparer.Ordinal);

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }

    /// <summary>A fake clock that counts the timers not yet disposed (upstream's <c>vi.getTimerCount()</c>).</summary>
    private sealed class CountingTimeProvider : FakeTimeProvider
    {
        private int _live;

        public int LiveTimers => Volatile.Read(ref _live);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Increment(ref _live);
            return new Counted(this, base.CreateTimer(callback, state, dueTime, period));
        }

        private sealed class Counted(CountingTimeProvider owner, ITimer inner) : ITimer
        {
            private int _disposed;

            public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(dueTime, period);

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    Interlocked.Decrement(ref owner._live);
                }

                inner.Dispose();
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
