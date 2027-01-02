// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.RequestTracker;

/// <summary>Upstream's <c>describe('RequestTrackerHub &amp; createRequestTracker')</c> in <c>request-tracker.test.ts</c>.</summary>
public sealed class RequestTrackerHubAndCreateRequestTrackerTests
{
    private static readonly Dictionary<string, string> Text = new() { ["content-type"] = "text/plain" };

    [Fact]
    public async Task Binds_request_sources_lazily_once_and_only_while_a_tracker_is_active()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var step = new TestStep();
        List<string> bound = [];

        hub.AddSource(() => bound.Add("first"));
        Assert.Empty(bound);

        var tracker = Create(hub, step);
        Assert.Equal(["first"], bound);

        var secondTracker = Create(hub, step);
        Assert.Equal(["first"], bound);

        hub.AddSource(() => bound.Add("replacement"));
        Assert.Equal(["first", "replacement"], bound);

        await tracker.StopAsync();
        await secondTracker.StopAsync();
        hub.AddSource(() => bound.Add("after stop"));
        var removed = hub.AddSource(() => bound.Add("closed"));
        removed();
        Assert.Equal(["first", "replacement"], bound);
        Create(hub, step);
        Assert.Equal(["first", "replacement", "after stop"], bound);
    }

    [Fact]
    public async Task Keeps_exact_counts_past_the_2000_entry_retention_cap_and_fails_waitFor_explicitly_on_overflow()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(
            hub,
            new TestStep(),
            new TrackPattern(req => req.Url.Contains("/api/", StringComparison.Ordinal), "\"**/api/*\"")
        );

        void EmitSettled(int index) => Settled(hub, "http://localhost/api/item/" + index);

        for (var i = 1; i <= 2_000; i++)
        {
            EmitSettled(i);
        }

        Assert.Equal(2_000, tracker.Count);
        Assert.Equal(2_000, tracker.Requests().Count);

        var waitStarted = Stopwatch.StartNew();
        var overflowWait = tracker.WaitForAsync(
            entry => entry.Url.EndsWith("/2001", StringComparison.Ordinal),
            Within(2_000)
        );
        EmitSettled(2_001);

        var overflow = await Assert.ThrowsAsync<TestException>(() => overflowWait);
        Assert.Equal("ACTION_FAILED", overflow.Code);
        Assert.Contains("2000-request limit", overflow.Message, StringComparison.Ordinal);
        Assert.True(waitStarted.ElapsedMilliseconds < 500);

        Assert.Equal(2_001, tracker.Count);
        Assert.Equal(2_000, tracker.Requests().Count);
        var never = await Assert.ThrowsAsync<TestException>(() =>
            tracker.WaitForAsync(entry => entry.Url.EndsWith("/never", StringComparison.Ordinal), Within(50))
        );
        Assert.Contains("2001 requests (2000 retained; 1 dropped", never.Message, StringComparison.Ordinal);

        tracker.Clear();
        Assert.Equal(0, tracker.Count);
        Assert.Empty(tracker.Requests());
        EmitSettled(2_002);
        Assert.Equal(1, tracker.Count);
        Assert.Equal("http://localhost/api/item/2002", (await tracker.WaitForAsync()).Url);
    }

    [Fact]
    public async Task Scopes_predicate_body_reads_to_waitFor_without_recording_independent_body_steps()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var step = new TestStep();
        var tracker = Create(hub, step);

        var json = new Dictionary<string, string> { ["content-type"] = "application/json" };
        Settled(hub, "http://localhost/api/slow", json, () => new TaskCompletionSource<byte[]>().Task);
        Settled(hub, "http://localhost/api/fast", json, () => Bytes("""{"ok":true}"""));

        var matched = await tracker.WaitForAsync(
            async entry => (await entry.Response!.JsonAsync<Flag>())?.Ok == true,
            Within(1_000)
        );

        Assert.Equal("http://localhost/api/fast", matched.Url);
        Assert.Equal(["context.trackRequests.waitFor"], step.Recorded.Select(s => s.Name));

        Assert.True((await matched.Response!.JsonAsync<Flag>())!.Ok);
        Assert.Equal(
            ["context.trackRequests.waitFor", "context.trackRequests.body"],
            step.Recorded.Select(s => s.Name)
        );
    }

    [Fact]
    public async Task Does_not_consume_a_candidate_when_its_predicate_resolves_after_the_waitFor_deadline_expired()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep());

        Settled(hub, "http://localhost/api/slow-pred");

        var expired = await Assert.ThrowsAsync<TestException>(() =>
            tracker.WaitForAsync(
                _ =>
                {
                    var end = Stopwatch.StartNew();
                    while (end.ElapsedMilliseconds < 50) { }

                    return true;
                },
                Within(25)
            )
        );
        Assert.Equal("ACTION_FAILED", expired.Code);
        Assert.Contains("exceeded its timeout", expired.Message, StringComparison.Ordinal);

        var next = await tracker.WaitForAsync(Within(500));
        Assert.Equal("http://localhost/api/slow-pred", next.Url);
    }

    [Fact]
    public async Task Masks_query_and_fragment_values_in_tracker_pattern_labels_while_preserving_exact_matching()
    {
        Assert.Equal(
            "\"https://app.test/download?…#…\"",
            E2E.RequestTracker.TrackPatternLabel("https://app.test/download?sig=super-secret#frag")
        );
        Assert.Equal(
            "POST \"**/api/auth?…\"",
            E2E.RequestTracker.TrackPatternLabel(new RouteMatcher { Method = "post", Url = "**/api/auth?token=abc123" })
        );
        Assert.Equal("RegExp", E2E.RequestTracker.TrackPatternLabel(new Regex(@"/api/auth\?token=super-secret")));
        Assert.Equal(
            "POST RegExp",
            E2E.RequestTracker.TrackPatternLabel(
                new RouteMatcher { Method = "post", UrlRegex = new Regex(@"/api/auth\?token=super-secret") }
            )
        );

        var compiled = E2E.RequestTracker.CompileTrackPattern("**/api/auth?token=signed-secret", () =>
            "http://localhost/"
        );
        Assert.Equal("\"**/api/auth?…\"", compiled.Label);
        Assert.DoesNotContain("signed-secret", compiled.Label, StringComparison.Ordinal);
        Assert.True(compiled.Matches(Get("http://localhost/api/auth?token=signed-secret")));
        Assert.False(compiled.Matches(Get("http://localhost/api/auth?token=other")));

        var compiledRegex = E2E.RequestTracker.CompileTrackPattern(
            new RouteMatcher { Method = "POST", UrlRegex = new Regex("token=regex-secret") },
            () => "http://localhost/"
        );
        Assert.Equal("POST RegExp", compiledRegex.Label);
        Assert.DoesNotContain("regex-secret", compiledRegex.Label, StringComparison.Ordinal);
        Assert.True(compiledRegex.Matches(Get("http://localhost/api?token=regex-secret", "POST")));
        Assert.False(compiledRegex.Matches(Get("http://localhost/api?token=other", "POST")));

        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep(), compiled);
        Settled(hub, "http://localhost/api/auth?token=other-secret");

        var failure = await Assert.ThrowsAsync<TestException>(() => tracker.WaitForAsync(Within(40)));
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.DoesNotContain("signed-secret", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("other-secret", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_a_waitFor_predicate_on_hub_disposal_even_after_tracker_stop_detached_the_sink()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep());

        Settled(hub, "http://localhost/api/stopped-then-disposed");

        var entered = Signal();
        var release = Signal();
        var waiting = tracker.WaitForAsync(
            async _ =>
            {
                entered.TrySetResult();
                await release.Task;
                return true;
            },
            Within(2_000)
        );

        await entered.Task;
        await tracker.StopAsync();

        var disposing = Stopwatch.StartNew();
        hub.Dispose();
        var failure = await Assert.ThrowsAsync<TestException>(() => waiting);
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Contains("browser context was closed", failure.Message, StringComparison.Ordinal);
        Assert.True(disposing.ElapsedMilliseconds < 500);

        release.TrySetResult();
    }

    [Fact]
    public async Task Keeps_a_stopped_tracker_waiting_for_a_request_that_started_before_stop_and_is_still_being_admitted()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep());
        var ready = new TaskCompletionSource();
        hub.Request(
            new object(),
            new TrackedRequestFacts(
                new WebRequest
                {
                    Url = "http://localhost/api/blob",
                    Method = "POST",
                    Headers = new Dictionary<string, string>(),
                },
                "fetch",
                DateTimeOffset.UtcNow
            ),
            ready.Task
        );

        var waiting = tracker.WaitForAsync(
            new TrackedRequestWaitOptions { Stage = TrackedRequestStage.Request, Timeout = TimeSpan.FromSeconds(2) }
        );
        await tracker.StopAsync();
        ready.SetResult();

        var request = await waiting;
        Assert.Equal(("http://localhost/api/blob", TrackedRequestState.Pending), (request.Url, request.State));
    }

    [Fact]
    public async Task Does_not_read_the_body_when_a_losing_predicate_resumes_after_waitFor_settled()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep());

        var loserBodyCalls = 0;
        Settled(hub, "http://localhost/api/loser", Text, () =>
        {
            loserBodyCalls++;
            return Bytes("loser");
        });
        Settled(hub, "http://localhost/api/winner", Text, () => Bytes("winner"));

        var releaseLoser = Signal();
        Exception? loserReadError = null;
        var loserDone = Signal();

        var matched = await tracker.WaitForAsync(
            async entry =>
            {
                if (entry.Url.EndsWith("/loser", StringComparison.Ordinal))
                {
                    await releaseLoser.Task;
                    try
                    {
                        await entry.Response!.TextAsync();
                    }
                    catch (Exception cause)
                    {
                        loserReadError = cause;
                    }
                    finally
                    {
                        loserDone.TrySetResult();
                    }

                    return false;
                }

                return await entry.Response!.TextAsync() == "winner";
            },
            Within(1_000)
        );

        Assert.Equal("http://localhost/api/winner", matched.Url);
        releaseLoser.TrySetResult();
        await loserDone.Task;
        Assert.Equal(0, loserBodyCalls);
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(loserReadError).Code);
    }

    [Fact]
    public async Task Shares_a_lazy_body_read_but_keeps_its_bytes_only_within_the_per_body_limit()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep());
        var small = 0;
        var large = 0;
        Settled(hub, "http://localhost/api/small", Text, () =>
        {
            Interlocked.Increment(ref small);
            return Bytes("small");
        });
        Settled(hub, "http://localhost/api/large", Text, () =>
        {
            Interlocked.Increment(ref large);
            return Task.FromResult(Enumerable.Repeat((byte)0x78, 600 * 1024).ToArray());
        });
        var entries = tracker.Requests();
        var (first, second) = (entries[0].Response!, entries[1].Response!);

        await Task.WhenAll(first.TextAsync(), first.TextAsync(), second.BodyAsync(), second.BodyAsync());
        Assert.Equal((1, 1), (small, large));

        Assert.Equal("small", await first.TextAsync());
        Assert.Equal(600 * 1024, (await second.BodyAsync()).Length);
        Assert.Equal((1, 2), (small, large));
    }

    [Fact]
    public async Task Reads_the_body_of_a_response_that_declares_Content_Length_0()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep(), captureBodies: true);
        Settled(hub, "http://localhost/api/replaced", new Dictionary<string, string> { ["content-length"] = "0" }, () =>
            Bytes("from the worker")
        );

        Assert.Equal("from the worker", await tracker.Requests()[0].Response!.TextAsync());
    }

    [Fact]
    public async Task Unsubscribes_a_throwing_filter_even_when_stop_and_await_using_reject_with_its_pending_failure()
    {
        Exception? pending = null;
        var hub = new RequestTrackerHub(new BackgroundHandlers(error => pending = error));
        var step = new TestStep(() =>
        {
            if (pending is { } error)
            {
                pending = null;
                throw error;
            }
        });
        var calls = 0;
        var throwing = new TrackPattern(
            _ =>
            {
                calls++;
                throw new InvalidOperationException("filter boom");
            },
            "predicate"
        );

        var stopped = Create(hub, step, throwing);
        Sent(hub, "http://localhost/api/first");
        var stopFailure = await Assert.ThrowsAsync<TestException>(() => stopped.StopAsync());
        Assert.Contains("filter boom", stopFailure.Message, StringComparison.Ordinal);

        int? scopedCount = null;
        var disposeFailure = await Assert.ThrowsAsync<TestException>(async () =>
        {
            await using var scoped = Create(hub, step, throwing);
            Sent(hub, "http://localhost/api/second");
            scopedCount = scoped.Count;
        });
        Assert.Equal(0, scopedCount);
        Assert.Contains("filter boom", disposeFailure.Message, StringComparison.Ordinal);

        Assert.Equal(2, calls);
        Assert.False(hub.Active);
        Sent(hub, "http://localhost/api/third");
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Keeps_signed_query_and_fragment_values_out_of_an_invalid_URL_glob_error()
    {
        var failure = Assert.Throws<TestException>(() =>
            E2E.RequestTracker.CompileTrackPattern("**/download/{file?sig=secret#frag", () => "http://localhost/")
        );
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Contains("unmatched '{'", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("sig=secret", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("#frag", failure.Message, StringComparison.Ordinal);
    }

    // .NET-only: upstream's body readers take no AbortSignal.
    [Fact]
    public async Task A_caller_cancel_ends_the_recorded_body_read()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var step = new TestStep();
        var tracker = Create(hub, step);
        Settled(hub, "http://localhost/api/slow", Text, () => new TaskCompletionSource<byte[]>().Task);
        using var caller = new CancellationTokenSource();

        var reading = tracker.Requests()[0].Response!.BodyAsync(caller.Token);
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
        Assert.Equal(1, step.Ended);
    }

    // .NET-only: upstream's one microtask queue orders these by itself.
    [Fact]
    public async Task Concurrent_predicate_waits_take_requests_in_the_order_they_were_asked()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        var tracker = Create(hub, new TestStep());

        for (var i = 0; i < 200; i++)
        {
            tracker.Clear();
            var first = tracker.WaitForAsync(static _ => true, Within(2_000));
            var second = tracker.WaitForAsync(static _ => true, Within(2_000));
            Settled(hub, "http://localhost/api/a");
            Settled(hub, "http://localhost/api/b");

            Assert.Equal("http://localhost/api/a", (await first).Url);
            Assert.Equal("http://localhost/api/b", (await second).Url);
        }
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static TrackedRequestWaitOptions Within(int milliseconds) =>
        new() { Timeout = TimeSpan.FromMilliseconds(milliseconds) };

    private static Task<byte[]> Bytes(string text) => Task.FromResult(Encoding.UTF8.GetBytes(text));

    private static WebRequest Get(string url, string method = "GET") =>
        new()
        {
            Url = url,
            Method = method,
            Headers = new Dictionary<string, string>(),
        };

    private static E2E.RequestTracker Create(
        RequestTrackerHub hub,
        EngineStepFactory step,
        TrackPattern? pattern = null,
        bool captureBodies = false
    ) =>
        E2E.RequestTracker.CreateRequestTracker(
            hub,
            step,
            pattern ?? new TrackPattern(static _ => true, "\"**/*\""),
            new TrackRequestsOptions { CaptureBodies = captureBodies }
        );

    private static object Sent(RequestTrackerHub hub, string url)
    {
        var key = new object();
        hub.Request(key, new TrackedRequestFacts(Get(url), "fetch", DateTimeOffset.UtcNow));
        return key;
    }

    private static void Settled(
        RequestTrackerHub hub,
        string url,
        Dictionary<string, string>? headers = null,
        Func<Task<byte[]>>? read = null
    ) =>
        hub.Response(
            Sent(hub, url),
            new TrackedResponseSource(
                url,
                200,
                "",
                headers ?? new Dictionary<string, string> { ["content-length"] = "0" },
                TimeSpan.FromMilliseconds(1),
                static (_, _) => Task.FromResult(new BodyCapture(null, null)),
                read ?? (static () => Task.FromResult(Array.Empty<byte>()))
            )
        );

    private sealed record Flag(bool Ok);

    /// <summary>Upstream's <c>testStep</c>: runs each step as it is, recording its name, with <paramref name="before"/> run ahead of the body.</summary>
    private sealed class TestStep(Action? before = null) : EngineStepFactory
    {
        public List<(string Name, string Label)> Recorded { get; } = [];

        /// <summary>How many step bodies have ended.</summary>
        public int Ended { get; private set; }

        public override Func<Task<TResult>> Step<TResult>(
            EngineStepOptions options,
            Func<EngineCall, Task<TResult>> run
        ) => () => RunAsync(options, [], run);

        public override Func<T1, Task<TResult>> Step<T1, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, Task<TResult>> run
        ) => first => RunAsync(options, [first], call => run(call, first));

        public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, T2, Task<TResult>> run
        ) => (first, second) => RunAsync(options, [first, second], call => run(call, first, second));

        private async Task<TResult> RunAsync<TResult>(
            EngineStepOptions options,
            object?[] args,
            Func<EngineCall, Task<TResult>> run
        )
        {
            Recorded.Add((options.Name, options.Label?.Invoke(args) ?? ""));
            before?.Invoke();
            var timeout = options.Timeout?.Invoke(args) is EngineStepBudget.FixedBudget fixedBudget
                ? fixedBudget.Timeout
                : TimeSpan.FromSeconds(5);
            try
            {
                return await run(new EngineCall(CancellationToken.None, timeout, OperationOrigin.Test));
            }
            finally
            {
                Ended++;
            }
        }
    }
}
