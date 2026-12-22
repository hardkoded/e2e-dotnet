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

/// <summary>Upstream's <c>web/src/network.ts</c>: the network trace over a Playwright context's requests.</summary>
internal static class NetworkHooks
{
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
            failed.AddOrUpdate(request, request);
            trace.Failed(
                request,
                request.Failure ?? "failed",
                new RequestFacts(request.Method, request.Url, request.ResourceType)
            );
        };
        context.RequestFinished += (_, request) => trace.Finished(request);
        context.Response += (_, response) =>
        {
            var request = response.Request;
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
            var started = clock.GetTimestamp();
            TimeSpan Left() => NetworkTraceRules.BodyReadTimeout - clock.GetElapsedTime(started);

            var wireBytes = declaredBytes;
            if (declaredBytes is null)
            {
                var sizes = await NetworkTraceRules
                    .RaceTimeoutAsync(Track(response.Request.SizesAsync()), Left(), clock)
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

            var bytes = await NetworkTraceRules
                .RaceTimeoutAsync(Track(response.BodyAsync()), Left(), clock)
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
}
