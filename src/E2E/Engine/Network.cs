// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>The network trace of one browser context. Upstream's <c>NetworkTraceHandle</c> (<c>web/src/network.ts</c>).</summary>
internal sealed class NetworkTraceHandle(NetworkTrace<IRequest> trace)
{
    public Task FlushAsync(CancellationToken cancellationToken) => trace.FlushAsync(cancellationToken);
}

/// <summary>What the web engine hears of the network through Playwright (upstream's <c>web/src/network.ts</c>).</summary>
internal static partial class Network
{
    private const string ClosedBeforeResponse = "the tab closed before the response arrived";

    /// <summary>
    /// Feeds <paramref name="hub"/> every request a page of <paramref name="context"/> makes, leaving out service worker fetches and
    /// the tabs <paramref name="leftOut"/> names (upstream's <c>feedTrackedRequests</c>).
    /// </summary>
    public static void FeedTrackedRequests(IBrowserContext context, RequestTrackerHub hub, Func<IPage, bool> leftOut)
    {
        var gate = new Lock();
        var requestStarts = new ConditionalWeakTable<IRequest, Started>();
        var views = new ConditionalWeakTable<IRequest, WebRequest>();
        var failures = new Dictionary<IRequest, TaskCompletionSource<string>>(ReferenceEqualityComparer.Instance);
        var awaitingHeaders = new Dictionary<IRequest, IPage?>(ReferenceEqualityComparer.Instance);
        var watchedPages = new HashSet<IPage>(ReferenceEqualityComparer.Instance);

        DateTimeOffset? StartOf(IRequest request) =>
            requestStarts.TryGetValue(request, out var started) ? started.At : null;

        // A route.continue override is on the Playwright request only once it was sent, so the view taken at the request event is read again.
        void Refresh(IRequest request)
        {
            if (views.TryGetValue(request, out var view))
            {
                view.Assign(RequestView(request));
            }
        }

        void Fail(IRequest request, string errorText)
        {
            lock (gate)
            {
                awaitingHeaders.Remove(request);
            }

            Refresh(request);
            var timing = TimingOf(request, StartOf(request), failed: true, TimeProvider.System);
            hub.Failed(request, errorText, TimeSpan.FromMilliseconds(timing.DurationMs));
        }

        void Abandon(IPage? page)
        {
            KeyValuePair<IRequest, IPage?>[] waiting;
            lock (gate)
            {
                waiting = [.. awaitingHeaders];
            }

            foreach (var (request, owner) in waiting)
            {
                if (page is null || ReferenceEquals(owner, page))
                {
                    Fail(request, ClosedBeforeResponse);
                }
            }
        }

        context.Request += (_, request) =>
        {
            if (!hub.Active || !OfPage(request))
            {
                return;
            }

            var page = PageOf(request);
            if (page is not null && leftOut(page))
            {
                return;
            }

            var startedAt = DateTimeOffset.UtcNow;
            requestStarts.AddOrUpdate(request, new Started(startedAt));
            var watch = false;
            lock (gate)
            {
                awaitingHeaders[request] = page;
                watch = page is not null && watchedPages.Add(page);
            }

            if (watch)
            {
                page!.Close += (_, _) =>
                {
                    Abandon(page);
                    // Upstream's WeakSet: a closed tab is not kept for as long as the context.
                    lock (gate)
                    {
                        watchedPages.Remove(page);
                    }
                };
            }

            var view = RequestView(request);
            views.AddOrUpdate(request, view);
            hub.Request(
                request,
                new TrackedRequestFacts(
                    view,
                    request.ResourceType,
                    TimingOf(request, startedAt, failed: false, TimeProvider.System).StartedAt
                )
            );
        };
        context.Response += (_, response) =>
        {
            var request = response.Request;
            lock (gate)
            {
                awaitingHeaders.Remove(request);
            }

            if (!hub.Active)
            {
                return;
            }

            Refresh(request);
            var failure = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (gate)
            {
                failures[request] = failure;
            }

            hub.Response(request, TrackedResponse(response, failure.Task, StartOf(request)));
        };
        context.RequestFailed += (_, request) =>
        {
            var errorText = request.Failure ?? "failed";
            lock (gate)
            {
                if (failures.Remove(request, out var failure))
                {
                    failure.TrySetResult(errorText);
                }
            }

            Fail(request, errorText);
        };
        context.RequestFinished += (_, request) =>
        {
            // .NET-only: a finished transfer can no longer fail, so its entry is dropped instead of living as long as the context.
            lock (gate)
            {
                failures.Remove(request);
            }
        };
        context.Close += (_, _) => Abandon(null);
    }

    /// <summary>
    /// Reports the context's failed requests and error responses to <paramref name="report"/> from now on, and, while
    /// <paramref name="traced"/> answers true, its completed API and document requests too. Upstream's <c>installNetworkTrace</c>.
    /// </summary>
    public static NetworkTraceHandle InstallNetworkTrace(
        IBrowserContext context,
        Action<EngineEvent.Network> report,
        Func<bool> traced,
        BrowserName browserName,
        TimeProvider? clock = null
    )
    {
        var time = clock ?? TimeProvider.System;
        var requestStarts = new ConditionalWeakTable<IRequest, object>();
        var failed = new ConditionalWeakTable<IRequest, object>();
        var trace = new NetworkTrace<IRequest>(
            (network, _) => report(network),
            traced,
            request =>
                TimingOf(
                    request,
                    requestStarts.TryGetValue(request, out var start) ? (DateTimeOffset)start : null,
                    failed.TryGetValue(request, out _),
                    time
                ),
            time
        );

        context.Request += (_, request) => requestStarts.AddOrUpdate(request, time.GetUtcNow());
        context.RequestFailed += (_, request) =>
        {
            if (Silenced(request))
            {
                return;
            }

            failed.AddOrUpdate(request, request);
            trace.Failed(
                request,
                request.Failure ?? "failed",
                new RequestFacts(request.Method, request.Url, request.ResourceType)
            );
        };
        context.RequestFinished += (_, request) =>
        {
            if (!Silenced(request))
            {
                trace.Finished(request);
            }
        };
        context.Response += (_, response) =>
        {
            var request = response.Request;
            if (Silenced(request))
            {
                return;
            }

            trace.Response(
                request,
                new ResponseFacts(
                    request.Method,
                    response.Url,
                    response.Status,
                    response.StatusText,
                    request.ResourceType,
                    response.Headers,
                    (maxBytes, declaredBytes) =>
                        StartBoundedBodyRead(response, maxBytes, declaredBytes, browserName, time)
                )
            );
        };

        return new NetworkTraceHandle(trace);
    }

    /// <summary>The <see cref="WebRequest"/> over a Playwright request: one reading for route handlers, waits, and trackers (upstream's <c>webRequest</c>).</summary>
    public static WebRequest RequestView(IRequest request) =>
        new()
        {
            Url = request.Url,
            Method = request.Method,
            Headers = request.Headers,
            PostData = request.PostData,
        };

    /// <summary>
    /// Whether a request is the page's own, not a service worker's fetch for it. .NET-only probe: Playwright .NET has no
    /// <c>request.serviceWorker()</c>, but a worker's request has no frame, which a navigation request without one (a popup's
    /// first, whose frame is not reported yet) is not.
    /// </summary>
    public static bool OfPage(IRequest request)
    {
        if (Silenced(request))
        {
            return false;
        }

        if (request.IsNavigationRequest)
        {
            return true;
        }

        try
        {
            _ = request.Frame;
            return true;
        }
#pragma warning disable CA1031 // Playwright throws for a request with no frame, which is what is asked.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    // Pages whose requests are the engine's own, such as the ones that restore a crashed tab's history (.NET-only).
    private static readonly ConditionalWeakTable<IPage, object> s_silenced = new();

    /// <summary>Leaves <paramref name="page"/>'s requests out of the tab's network events, and its navigations out of the app log, until <see cref="Unsilence"/>.</summary>
    public static void Silence(IPage page) => s_silenced.AddOrUpdate(page, new object());

    /// <summary>Ends <see cref="Silence"/>.</summary>
    public static void Unsilence(IPage page) => s_silenced.Remove(page);

    /// <summary>Whether <see cref="Silence"/> holds for <paramref name="page"/>.</summary>
    public static bool Silences(IPage page) => s_silenced.TryGetValue(page, out _);

    private static bool Silenced(IRequest request) =>
        PageOf(request) is { } page && s_silenced.TryGetValue(page, out _);

    private static IPage? PageOf(IRequest request)
    {
        try
        {
            return request.Frame.Page;
        }
#pragma warning disable CA1031 // A navigation request has no frame until its popup exists.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static RequestTiming TimingOf(
        IRequest request,
        DateTimeOffset? observedStart,
        bool failed,
        TimeProvider clock
    )
    {
        var timing = request.Timing;
        // Playwright .NET gives the start as a float, too coarse for epoch milliseconds: only the offsets from it are used.
        var hasTimingStart = timing is not null && float.IsFinite(timing.StartTime) && timing.StartTime > 0;
        var offsets = hasTimingStart ? timing : null;
        var now = clock.GetUtcNow();
        var start = observedStart
            ?? (
                offsets is null
                    ? null
                    : now - TimeSpan.FromMilliseconds(Math.Max(0, Math.Max(offsets.ResponseEnd, offsets.ResponseStart)))
            );
        if (start is not { } startedAt)
        {
            return new RequestTiming(now, 0);
        }

        var elapsed = ElapsedMs(offsets, startedAt, failed, clock);
        return new RequestTiming(startedAt, Math.Max(0, (long)Math.Round(elapsed, MidpointRounding.AwayFromZero)));
    }

    // `timing` is null when Playwright gave no start time, so its offsets mean nothing.
    private static double ElapsedMs(RequestTimingResult? timing, DateTimeOffset start, bool failed, TimeProvider clock)
    {
        var now = (clock.GetUtcNow() - start).TotalMilliseconds;
        if (failed)
        {
            return timing is { ResponseEnd: >= 0 } && timing.ResponseEnd > timing.ResponseStart
                ? timing.ResponseEnd
                : now;
        }

        return timing switch
        {
            { ResponseEnd: >= 0 } => timing.ResponseEnd,
            { ResponseStart: >= 0 } => timing.ResponseStart,
            _ => now,
        };
    }

    /// <summary>Whether the transfer finished (<c>Error</c> null) or failed with <c>Error</c>; null when neither happened by the deadline.</summary>
    private static async Task<Transfer?> WaitTransferAsync(
        IResponse response,
        Task<string> failed,
        DateTimeOffset deadline
    )
    {
        async Task<Transfer> FinishedAsync()
        {
            try
            {
                var error = await response.FinishedAsync().ConfigureAwait(false);
                return new Transfer(error is null ? null : response.Request.Failure ?? error);
            }
            // With no failure to name, the fault stands: the race reads it as no answer, and nothing is captured.
            catch (PlaywrightException) when (response.Request.Failure is not null)
            {
                return new Transfer(response.Request.Failure);
            }
        }

        async Task<Transfer> FailedAsync() => new(await failed.ConfigureAwait(false));

        return await NetworkTrace
            .RaceTimeoutAsync(Task.WhenAny(FinishedAsync(), FailedAsync()).Unwrap(), deadline)
            .ConfigureAwait(false);
    }

    private static TrackedResponseSource TrackedResponse(IResponse response, Task<string> failed, DateTimeOffset? start)
    {
        var request = response.Request;
        var headers = response.Headers;

        async Task<byte[]> ReadAsync()
        {
            try
            {
                return await response.BodyAsync().ConfigureAwait(false);
            }
            catch (PlaywrightException cause)
            {
                throw new IOException(request.Failure ?? WebErrors.Message(cause), cause);
            }
        }

        async Task<BodyCapture> ReadOutcomeAsync()
        {
            try
            {
                return new BodyCapture(await ReadAsync().ConfigureAwait(false), null);
            }
            catch (IOException cause)
            {
                return new BodyCapture(null, cause.Message);
            }
        }

        async Task<BodyCapture> FailedOutcomeAsync() => new(null, await failed.ConfigureAwait(false));

        async Task<BodyCapture> CaptureAsync(int maxBytes, DateTimeOffset deadline)
        {
            var empty = new BodyCapture(null, null);
            if (
                NetworkTrace.DeclaredContentLength(headers.GetValueOrDefault("content-length")) is null
                && !NetworkTrace.IsTextLikeMediaType(
                    NetworkTrace.MediaTypeOf(headers.GetValueOrDefault("content-type"))
                )
            )
            {
                var transfer = await WaitTransferAsync(response, failed, deadline).ConfigureAwait(false);
                if (transfer is not { Error: null })
                {
                    return transfer is null ? empty : new BodyCapture(null, transfer.Error);
                }

                var sizes = await NetworkTrace.RaceTimeoutAsync(request.SizesAsync(), deadline).ConfigureAwait(false);
                if (sizes is null || sizes.ResponseBodySize < 0 || sizes.ResponseBodySize > maxBytes)
                {
                    return empty;
                }
            }

            var outcome = await NetworkTrace
                .RaceTimeoutAsync(Task.WhenAny(ReadOutcomeAsync(), FailedOutcomeAsync()).Unwrap(), deadline)
                .ConfigureAwait(false);
            if (outcome?.Bytes is not { } bytes)
            {
                return outcome ?? empty;
            }

            return bytes.Length > maxBytes ? empty : outcome;
        }

        return new TrackedResponseSource(
            response.Url,
            response.Status,
            response.StatusText,
            headers,
            TimeSpan.FromMilliseconds(TimingOf(request, start, failed: false, TimeProvider.System).DurationMs),
            CaptureAsync,
            ReadAsync
        );
    }

    private static BodyRead StartBoundedBodyRead(
        IResponse response,
        long maxBytes,
        long? declaredBytes,
        BrowserName browserName,
        TimeProvider clock
    )
    {
        var pending = new List<Task>();

        Task<T> Track<T>(Task<T> task)
        {
            pending.Add(task);
            return task;
        }

        async Task<BodyReadResult> ReadAsync()
        {
            var deadline = clock.GetUtcNow() + NetworkTrace.BodyReadTimeout;

            var wireBytes = declaredBytes;
            if (declaredBytes is null)
            {
                var sizes = await NetworkTrace
                    .RaceTimeoutAsync(Track(response.Request.SizesAsync()), deadline, clock)
                    .ConfigureAwait(false);
                if (sizes is null || sizes.ResponseBodySize < 0)
                {
                    return new BodyReadResult(null, null);
                }

                wireBytes = sizes.ResponseBodySize > 0 ? sizes.ResponseBodySize : null;
                if (sizes.ResponseBodySize == 0 || sizes.ResponseBodySize > maxBytes)
                {
                    return new BodyReadResult(null, wireBytes);
                }
            }

            var bytes = await NetworkTrace
                .RaceTimeoutAsync(Track(response.BodyAsync()), deadline, clock)
                .ConfigureAwait(false);
            if (bytes is null || bytes.Length == 0 || bytes.Length > maxBytes)
            {
                return new BodyReadResult(null, wireBytes);
            }

            // Firefox hands over the raw bytes; Chromium and WebKit hand over text as UTF-8.
            return browserName == BrowserName.Firefox
                ? new BodyReadResult(bytes, bytes.Length)
                : new BodyReadResult(bytes, wireBytes ?? bytes.Length, "utf-8");
        }

        var result = ReadAsync();
        return new BodyRead(result, SettledAsync());

        async Task SettledAsync()
        {
            await ((Task)result).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await Task.WhenAll(pending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private sealed record Started(DateTimeOffset At);

    private sealed record Transfer(string? Error);
}
