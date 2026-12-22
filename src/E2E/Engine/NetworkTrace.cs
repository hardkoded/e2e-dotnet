// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Engine;

/// <summary>When a request started and how long it has taken. Upstream's <c>RequestTiming</c> (<c>web/src/network-trace.ts</c>).</summary>
internal sealed record RequestTiming(DateTimeOffset StartedAt, long DurationMs);

/// <summary>What a body read found: the decoded-on-the-wire bytes, the size on the wire, and the charset the bytes are in when known.</summary>
internal sealed record BodyReadResult(byte[]? Bytes, long? WireBytes, string? Charset = null);

/// <summary>A body read in flight: its bounded result, and when every call it made has settled. Upstream's <c>BodyRead</c>.</summary>
internal sealed record BodyRead(Task<BodyReadResult> Result, Task Settled);

/// <summary>What a response's headers told. Upstream's <c>ResponseFacts</c>.</summary>
internal sealed record ResponseFacts(
    string Method,
    string Url,
    int Status,
    string StatusText,
    string ResourceType,
    IReadOnlyDictionary<string, string> Headers,
    Func<long, long?, BodyRead> ReadBody
);

/// <summary>What a failed request told. Upstream's <c>RequestFacts</c>.</summary>
internal sealed record RequestFacts(string Method, string Url, string ResourceType);

/// <summary>
/// Turns what a browser tells of its requests into one <see cref="EngineEvent.Network"/> each: error statuses always, and, when the attempt
/// is traced, completed API and document requests with their timing, and the bounded body of an error response. Upstream's
/// <c>createNetworkTrace</c> (<c>web/src/network-trace.ts</c>). Events go out in the order their transfers ended, safe to call from the
/// browser's event thread while a body read finishes elsewhere.
/// </summary>
internal sealed partial class NetworkTrace<TRequest>
    where TRequest : class
{
    private readonly Action<EngineEvent.Network, TRequest> _report;
    private readonly Func<bool> _traced;
    private readonly Func<TRequest, RequestTiming> _timing;
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TRequest, object> _reported = [];
    private readonly Dictionary<TRequest, PendingResponse> _pendingResponses = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TRequest, ITimer> _openErrorTimers = new(ReferenceEqualityComparer.Instance);
    private static readonly object Headers = new();
    private static readonly object Terminal = new();
    private bool _flushing;
    private int _activeBodyReads;
    private int _queued;
    private Task _order = Task.CompletedTask;

    public NetworkTrace(
        Action<EngineEvent.Network, TRequest> report,
        Func<bool> traced,
        Func<TRequest, RequestTiming> timing,
        TimeProvider? clock = null
    )
    {
        _report = report;
        _traced = traced;
        _timing = timing;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Takes a response's headers.</summary>
    public void Response(TRequest request, ResponseFacts facts)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(facts);
        var (status, url, resourceType) = (facts.Status, facts.Url, facts.ResourceType);
        if (url.StartsWith("data:", StringComparison.Ordinal) || url.StartsWith("blob:", StringComparison.Ordinal))
        {
            return;
        }

        var traced = _traced();
        var isError = status >= 400;
        if (isError && NetworkTrace.IsMissingFavicon(status, url))
        {
            return;
        }

        if (!isError && (!traced || !NetworkTrace.TracedResourceTypes.Contains(resourceType)))
        {
            return;
        }

        var contentType = NetworkTrace.MediaTypeOf(Header(facts, "content-type"));
        var declaredBytes = NetworkTrace.DeclaredContentLength(Header(facts, "content-length"));
        var encoding = Header(facts, "content-encoding")?.Trim().ToLowerInvariant();
        var isCompressed = encoding is not (null or "" or "identity");
        var isAttachment =
            Header(facts, "content-disposition")?.Contains("attachment", StringComparison.OrdinalIgnoreCase) == true;
        var isStream = contentType == "text/event-stream" || resourceType == "eventsource";
        lock (_gate)
        {
            var bodyEligible =
                traced
                && !_flushing
                && isError
                && !isCompressed
                && NetworkTrace.IsHttpUrl(url)
                && facts.Method != "HEAD"
                && !NetworkTrace.NoBodyStatuses.Contains(status)
                && !isAttachment
                && !isStream
                && (declaredBytes is null || declaredBytes <= NetworkTrace.MaxErrorRawBodyBytes)
                && (contentType is null || NetworkTrace.IsTextLikeMediaType(contentType));

            var entry = new PendingResponse(
                facts.Method,
                url,
                status,
                facts.StatusText.Length == 0 ? null : facts.StatusText,
                isError,
                resourceType,
                contentType,
                NetworkTrace.CharsetOf(Header(facts, "content-type")),
                declaredBytes,
                bodyEligible,
                _timing(request),
                facts.ReadBody
            );

            if (!traced || isAttachment || isStream)
            {
                RunInOrder(() => EmitResponse(request, entry, declaredBytes, null, entry.Timing.DurationMs, Headers));
                return;
            }

            ClearOpenTimer(request);
            _pendingResponses[request] = entry;
            if (isError)
            {
                _openErrorTimers[request] = _clock.CreateTimer(
                    _ => ReportHeld(request),
                    null,
                    NetworkTrace.OpenErrorResponse,
                    Timeout.InfiniteTimeSpan
                );
            }
        }
    }

    // An error response whose transfer stays open is told status-only.
    private void ReportHeld(TRequest request)
    {
        lock (_gate)
        {
            if (!_openErrorTimers.Remove(request, out var timer))
            {
                return;
            }

            timer.Dispose();
            if (!_pendingResponses.Remove(request, out var held))
            {
                return;
            }

            var durationMs = SettledDuration(request, held);
            RunInOrder(() => EmitResponse(request, held, held.DeclaredBytes, null, durationMs, Headers));
        }
    }

    /// <summary>Takes the end of a transfer.</summary>
    public void Finished(TRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_gate)
        {
            ClearOpenTimer(request);
            if (!_pendingResponses.Remove(request, out var entry))
            {
                return;
            }

            var durationMs = SettledDuration(request, entry);
            if (!entry.BodyEligible || _flushing || _activeBodyReads >= NetworkTrace.MaxConcurrentBodyReads)
            {
                RunInOrder(() => EmitResponse(request, entry, entry.DeclaredBytes, null, durationMs, Terminal));
                return;
            }

            _activeBodyReads++;
            BodyRead reading;
            try
            {
                reading = entry.ReadBody(NetworkTrace.MaxErrorRawBodyBytes, entry.DeclaredBytes);
            }
#pragma warning disable CA1031 // A read that cannot start is a response with no body.
            catch (Exception)
#pragma warning restore CA1031
            {
                reading = new BodyRead(Task.FromResult(new BodyReadResult(null, null)), Task.CompletedTask);
            }

            // A body read holds its slot until every call it made settles, past its own timeout.
            _ = reading.Settled.ContinueWith(
                _ =>
                {
                    lock (_gate)
                    {
                        _activeBodyReads--;
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
            Enqueue(async () =>
            {
                BodyReadResult read;
                try
                {
                    read = await reading.Result.ConfigureAwait(false);
                }
#pragma warning disable CA1031 // A read that failed is a response with no body.
                catch (Exception)
#pragma warning restore CA1031
                {
                    read = new BodyReadResult(null, null);
                }

                string? body = null;
                if (read.Bytes is { } bytes && !(entry.ContentType is null && bytes.AsSpan().Contains((byte)0)))
                {
                    body = NetworkTrace.DecodeBody(bytes, read.Charset ?? entry.Charset);
                }

                lock (_gate)
                {
                    EmitResponse(request, entry, read.WireBytes ?? entry.DeclaredBytes, body, durationMs, Terminal);
                }
            });
        }
    }

    /// <summary>Takes a request that failed.</summary>
    public void Failed(TRequest request, string failure, RequestFacts facts)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(failure);
        ArgumentNullException.ThrowIfNull(facts);
        lock (_gate)
        {
            ClearOpenTimer(request);
            _pendingResponses.Remove(request, out var entry);
            if (_reported.TryGetValue(request, out var prior) && ReferenceEquals(prior, Terminal))
            {
                return;
            }

            if (NetworkTrace.IsCancelled(failure))
            {
                if (entry is { IsError: true })
                {
                    var durationMs = SettledDuration(request, entry);
                    RunInOrder(() => EmitResponse(request, entry, entry.DeclaredBytes, null, durationMs, Terminal));
                }
                else
                {
                    RunInOrder(() => _reported.AddOrUpdate(request, Terminal));
                }

                return;
            }

            var url = entry?.Url ?? facts.Url;
            if (url.StartsWith("data:", StringComparison.Ordinal) || url.StartsWith("blob:", StringComparison.Ordinal))
            {
                return;
            }

            var settled = _timing(request);
            var failed = new EngineEvent.Network(
                entry?.Method ?? facts.Method,
                url,
                entry?.Status,
                entry?.StatusText,
                failure
            )
            {
                ResourceType = entry?.ResourceType ?? facts.ResourceType,
                StartedAt = entry?.Timing.StartedAt ?? settled.StartedAt,
                DurationMs = Math.Max(entry?.Timing.DurationMs ?? 0, settled.DurationMs),
                ContentType = entry?.ContentType,
                ResponseBytes = entry?.DeclaredBytes,
            };
            RunInOrder(() => EmitOnce(request, failed, Terminal));
        }
    }

    /// <summary>
    /// Waits, at most <see cref="NetworkTrace.FlushTimeout"/> or until <paramref name="cancellationToken"/> is cancelled, for the body
    /// reads in flight, then tells every response still open. No new body read starts while it drains. Never throws.
    /// </summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _flushing = true;
        }

        try
        {
            // What is queued while this waits is waited for too, within the one deadline: upstream's microtask order runs it before its
            // flush resumes, where a task queued here would not.
            var started = _clock.GetTimestamp();
            Task? waited = null;
            while (!cancellationToken.IsCancellationRequested)
            {
                Task order;
                lock (_gate)
                {
                    order = _queued > 0 ? _order : Task.CompletedTask;
                }

                var left = NetworkTrace.FlushTimeout - _clock.GetElapsedTime(started);
                if (order.IsCompleted || ReferenceEquals(order, waited) || left <= TimeSpan.Zero)
                {
                    break;
                }

                waited = order;
                await order
                    .WaitAsync(left, _clock, cancellationToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            lock (_gate)
            {
                foreach (var request in _pendingResponses.Keys.ToArray())
                {
                    EmitOpen(request);
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _flushing = false;
            }
        }
    }

    // Holds _gate.
    [SlopwatchSuppress("SW003", "The harness's sink never fails a page event, so what it throws is dropped")]
    private void EmitOnce(TRequest request, EngineEvent.Network network, object kind)
    {
        if (
            _reported.TryGetValue(request, out var prior)
            && (ReferenceEquals(prior, Terminal) || ReferenceEquals(kind, Headers))
        )
        {
            return;
        }

        _reported.AddOrUpdate(request, kind);
        try
        {
            _report(network, request);
        }
#pragma warning disable CA1031 // The harness's sink never fails a page event.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Dropped.
        }
    }

    // Holds _gate. Runs `run` now, or after the body reads queued before it.
    private void RunInOrder(Action run)
    {
        if (_queued == 0)
        {
            run();
            return;
        }

        Enqueue(() =>
        {
            lock (_gate)
            {
                run();
            }

            return Task.CompletedTask;
        });
    }

    // Holds _gate.
    private void Enqueue(Func<Task> run)
    {
        _queued++;
        _order = Chain(_order);

        async Task Chain(Task prior)
        {
            await prior.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ForceYielding);
            try
            {
                await run().ConfigureAwait(false);
            }
            finally
            {
                lock (_gate)
                {
                    _queued--;
                }
            }
        }
    }

    private void EmitResponse(
        TRequest request,
        PendingResponse entry,
        long? responseBytes,
        string? responseBody,
        long durationMs,
        object kind
    ) =>
        EmitOnce(
            request,
            new EngineEvent.Network(entry.Method, entry.Url, entry.Status, entry.StatusText)
            {
                ResourceType = entry.ResourceType,
                StartedAt = entry.Timing.StartedAt,
                DurationMs = durationMs,
                ContentType = entry.ContentType,
                ResponseBytes = responseBytes,
                ResponseBody = responseBody,
            },
            kind
        );

    private long SettledDuration(TRequest request, PendingResponse entry) =>
        Math.Max(entry.Timing.DurationMs, _timing(request).DurationMs);

    // Holds _gate.
    private void ClearOpenTimer(TRequest request)
    {
        if (_openErrorTimers.Remove(request, out var timer))
        {
            timer.Dispose();
        }
    }

    // Holds _gate.
    private void EmitOpen(TRequest request)
    {
        ClearOpenTimer(request);
        if (_pendingResponses.Remove(request, out var entry))
        {
            EmitResponse(request, entry, entry.DeclaredBytes, null, SettledDuration(request, entry), Headers);
        }
    }

    private static string? Header(ResponseFacts facts, string name) => facts.Headers.GetValueOrDefault(name);

    private sealed record PendingResponse(
        string Method,
        string Url,
        int Status,
        string? StatusText,
        bool IsError,
        string ResourceType,
        string? ContentType,
        string? Charset,
        long? DeclaredBytes,
        bool BodyEligible,
        RequestTiming Timing,
        Func<long, long?, BodyRead> ReadBody
    );
}

/// <summary>The constants and checks of upstream's <c>web/src/network-trace.ts</c>.</summary>
internal static partial class NetworkTrace
{
    public static readonly TimeSpan BodyReadTimeout = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan OpenErrorResponse = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan FlushTimeout = TimeSpan.FromMilliseconds(500);
    public const int MaxErrorRawBodyBytes = 64 * 1024;
    public const int MaxConcurrentBodyReads = 8;

    public static readonly HashSet<string> TracedResourceTypes = new(StringComparer.Ordinal)
    {
        "fetch",
        "xhr",
        "document",
        "eventsource",
        "ping",
        "beacon",
    };

    public static readonly System.Collections.Frozen.FrozenSet<int> NoBodyStatuses =
        System.Collections.Frozen.FrozenSet.Create(204, 205, 304);

    /// <summary>
    /// Whether a failed request is one the browser cancelled because the page moved on, not the app failing: Chromium's and
    /// Firefox's abort codes, and WebKit's text, read the way Playwright reads each browser's cancellation.
    /// </summary>
    public static bool IsCancelled(string errorText) =>
        errorText is "net::ERR_ABORTED" or "NS_BINDING_ABORTED"
        || errorText.Contains("cancelled", StringComparison.Ordinal);

    public static bool IsHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed) && (parsed.Scheme is "http" or "https");

    /// <summary>A browser's own request for a site icon the app never served: noise on every page of most apps.</summary>
    public static bool IsMissingFavicon(int status, string url) =>
        status == 404 && Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.AbsolutePath == "/favicon.ico";

    public static string? MediaTypeOf(string? contentType)
    {
        var media = contentType?.Split(';', 2)[0].Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(media) ? null : media;
    }

    public static string? CharsetOf(string? contentType)
    {
        var match = CharsetPattern().Match(contentType ?? "");
        return match.Success ? match.Groups[1].Value : null;
    }

    public static string DecodeBody(byte[] bytes, string? charset)
    {
        var encoding = Encoding.UTF8;
        charset = WebLabel(charset);
        if (charset is not null)
        {
            try
            {
                encoding = CodePagesEncodingProvider.Instance.GetEncoding(charset) ?? Encoding.GetEncoding(charset);
            }
            catch (Exception cause) when (cause is ArgumentException or NotSupportedException)
            {
                encoding = Encoding.UTF8;
            }
        }

        // TextDecoder drops the byte order mark of its own encoding.
        var preamble = encoding.Preamble;
        var start = preamble.Length > 0 && bytes.AsSpan().StartsWith(preamble) ? preamble.Length : 0;
        return encoding.GetString(bytes, start, bytes.Length - start);
    }

    // The labels TextDecoder reads as another encoding than .NET does by that name (the WHATWG Encoding standard).
    private static string? WebLabel(string? charset) =>
        charset?.Trim().ToLowerInvariant() switch
        {
            "iso-8859-1"
            or "iso8859-1"
            or "iso_8859-1"
            or "latin1"
            or "l1"
            or "us-ascii"
            or "ascii"
            or "cp1252"
            or "x-cp1252" => "windows-1252",
            "iso-8859-9" or "iso8859-9" or "latin5" => "windows-1254",
            "iso-8859-11" or "iso8859-11" or "tis-620" => "windows-874",
            "gb2312" or "gbk" => "gb18030",
            var other => other,
        };

    public static bool IsTextLikeMediaType(string? mediaType) =>
        mediaType is "application/json" or "application/xml" or "application/x-www-form-urlencoded"
        || mediaType?.EndsWith("+json", StringComparison.Ordinal) == true
        || mediaType?.EndsWith("+xml", StringComparison.Ordinal) == true
        || mediaType?.StartsWith("text/", StringComparison.Ordinal) == true;

    public static long? DeclaredContentLength(string? header) =>
        long.TryParse(header?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>What <paramref name="work"/> yields by <paramref name="deadline"/>; null when it fails or is still running then. The abandoned work's failure is observed.</summary>
    public static async Task<T?> RaceTimeoutAsync<T>(Task<T> work, DateTimeOffset deadline, TimeProvider? clock = null)
        where T : class
    {
        _ = work.ContinueWith(
            static done => _ = done.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        var time = clock ?? TimeProvider.System;
        var remaining = deadline - time.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            return null;
        }

        using var timer = new CancellationTokenSource();
        var first = await Task.WhenAny(work, Task.Delay(remaining, time, timer.Token)).ConfigureAwait(false);
        await timer.CancelAsync().ConfigureAwait(false);
        return first == work && work.IsCompletedSuccessfully ? await work.ConfigureAwait(false) : null;
    }

    [GeneratedRegex(
        @";\s*charset\s*=\s*""?([^"";\s]+)""?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex CharsetPattern();
}
