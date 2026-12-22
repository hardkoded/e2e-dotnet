// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>What the web engine hears of the network through Playwright (upstream's <c>web/src/network.ts</c>).</summary>
internal static class Network
{
    private const string ClosedBeforeResponse = "the tab closed before the response arrived";

    /// <summary>
    /// Feeds <paramref name="hub"/> every request a page of <paramref name="context"/> makes, leaving out service worker fetches and
    /// the tabs <paramref name="leftOut"/> names (upstream's <c>feedTrackedRequests</c>).
    /// </summary>
    public static void FeedTrackedRequests(IBrowserContext context, RequestTrackerHub hub, Func<IPage, bool> leftOut)
    {
        var gate = new Lock();
        var requestStarts = new System.Runtime.CompilerServices.ConditionalWeakTable<IRequest, Started>();
        var failures = new Dictionary<IRequest, TaskCompletionSource<string>>(ReferenceEqualityComparer.Instance);
        var awaitingHeaders = new Dictionary<IRequest, IPage?>(ReferenceEqualityComparer.Instance);
        var watchedPages = new HashSet<IPage>(ReferenceEqualityComparer.Instance);

        DateTimeOffset? StartOf(IRequest request) =>
            requestStarts.TryGetValue(request, out var started) ? started.At : null;

        void Fail(IRequest request, string errorText)
        {
            lock (gate)
            {
                awaitingHeaders.Remove(request);
            }

            hub.Failed(request, errorText, TimingOf(request, StartOf(request), failed: true).Duration);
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

            hub.Request(
                request,
                new TrackedRequestFacts(
                    RequestView(request),
                    request.ResourceType,
                    TimingOf(request, startedAt, failed: false).StartedAt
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

    private static (DateTimeOffset StartedAt, TimeSpan Duration) TimingOf(
        IRequest request,
        DateTimeOffset? observedStart,
        bool failed
    )
    {
        var timing = request.Timing;
        var hasTimingStart = float.IsFinite(timing.StartTime) && timing.StartTime > 0;
        DateTimeOffset? start = observedStart
            ?? (hasTimingStart ? DateTimeOffset.FromUnixTimeMilliseconds((long)timing.StartTime) : null);
        if (start is not { } startedAt)
        {
            return (DateTimeOffset.UtcNow, TimeSpan.Zero);
        }

        var sinceStart = (DateTimeOffset.UtcNow - startedAt).TotalMilliseconds;
        double elapsed;
        if (failed)
        {
            elapsed =
                hasTimingStart && timing.ResponseEnd >= 0 && timing.ResponseEnd > timing.ResponseStart
                    ? timing.ResponseEnd
                    : sinceStart;
        }
        else
        {
            elapsed =
                hasTimingStart && timing.ResponseEnd >= 0 ? timing.ResponseEnd
                : hasTimingStart && timing.ResponseStart >= 0 ? timing.ResponseStart
                : sinceStart;
        }

        return (startedAt, TimeSpan.FromMilliseconds(Math.Max(0, Math.Round(elapsed))));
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
            TimingOf(request, start, failed: false).Duration,
            CaptureAsync,
            ReadAsync
        );
    }

    private sealed record Started(DateTimeOffset At);

    private sealed record Transfer(string? Error);
}
