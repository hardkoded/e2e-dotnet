// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>Options for <c>context.TrackRequestsAsync</c>.</summary>
public sealed record TrackRequestsOptions
{
    /// <summary>
    /// Eagerly buffer bounded <c>http(s)</c> response bodies as responses arrive, so the response's <c>BodyAsync</c>, <c>TextAsync</c>,
    /// and <c>JsonAsync</c> keep working after the page navigates or evicts its network buffer. Defaults to <c>true</c>.
    /// Only bodies of up to 512 KiB are kept, 16 MiB per tracker in all until <see cref="RequestTracker.Clear"/>. Redirects,
    /// other URL schemes, attachments, event streams, and bodies declared above 512 KiB are not captured. A body that was not
    /// kept is read from the browser when asked for, which can fail once the browser has evicted it.
    /// </summary>
    public bool CaptureBodies { get; init; } = true;
}

/// <summary>When <see cref="RequestTracker.WaitForAsync(TrackedRequestWaitOptions?, CancellationToken)"/> resolves.</summary>
public enum TrackedRequestStage
{
    /// <summary>Once a response arrives or the request fails. The default.</summary>
    Settled,

    /// <summary>As soon as the page sends the request, before any response arrives.</summary>
    Request,
}

/// <summary>Lifecycle state of a <see cref="TrackedRequest"/> at the moment the snapshot was read.</summary>
public enum TrackedRequestState
{
    /// <summary>No response or failure yet.</summary>
    Pending,

    /// <summary>The response headers arrived.</summary>
    Responded,

    /// <summary>The request failed before a response arrived.</summary>
    Failed,
}

/// <summary>Options for <see cref="RequestTracker.WaitForAsync(TrackedRequestWaitOptions?, CancellationToken)"/>.</summary>
public sealed record TrackedRequestWaitOptions
{
    /// <summary>
    /// How long to wait. Defaults to the action timeout, capped by the test deadline; <see cref="TimeSpan.Zero"/> waits until the
    /// test deadline.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>When the wait resolves.</summary>
    public TrackedRequestStage Stage { get; init; }
}

/// <summary>
/// One page request recorded by <c>context.TrackRequestsAsync</c>, together with its outcome. It is a <see cref="WebRequest"/>, so
/// <c>Url</c>, <c>Method</c>, <c>Headers</c>, and <c>PostData</c> sit directly on the entry.
/// </summary>
public sealed record TrackedRequest : WebRequest
{
    /// <summary>Browser resource classification (<c>fetch</c>, <c>xhr</c>, <c>document</c>, ...).</summary>
    public required string ResourceType { get; init; }

    /// <summary>When the request started.</summary>
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Elapsed time once a response or failure settled; <c>null</c> while pending.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Lifecycle state of this request at the moment the snapshot was read.</summary>
    public required TrackedRequestState State { get; init; }

    /// <summary>The response once headers arrived; <c>null</c> while pending or when the request failed first.</summary>
    public WebResponse? Response { get; init; }

    /// <summary>
    /// Browser failure text (such as <c>net::ERR_CONNECTION_REFUSED</c>) when <see cref="State"/> is
    /// <see cref="TrackedRequestState.Failed"/>.
    /// </summary>
    public string? Error { get; init; }
}

/// <summary>
/// A live request log returned by <c>context.TrackRequestsAsync</c>. Disposing it (<c>await using</c>) stops tracking. Upstream's
/// <c>RequestTracker</c> and <c>createRequestTracker</c> (<c>web/src/request-tracker.ts</c>).
/// </summary>
public sealed class RequestTracker : IAsyncDisposable
{
    private const int MaxTrackedRequests = 2_000;
    private const int MaxCaptureBodyBytes = 512 * 1024;
    private const int MaxTrackerBodyBytes = 16 * 1024 * 1024;
    private const int MaxDiagnosticRequests = 8;

    private static readonly TimeSpan EagerBodyTimeout = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private readonly List<InternalEntry> _entries = [];

    // Weak keys, as upstream's WeakMap: a tracker does not keep the browser's requests, and their frames and pages, alive.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, InternalEntry> _byRequest = [];

    // A list: waiters are woken in the order they registered, as upstream's insertion-ordered Set does.
    private readonly List<Action> _listeners = [];

    // One queue for the predicate calls of every wait, as upstream's one microtask queue: they start in the order they were asked for.
    private Task _turns = Task.CompletedTask;
    private readonly RequestTrackerHub _hub;
    private readonly TrackPattern _pattern;
    private readonly bool _captureBodies;
    private readonly Func<Func<Task<byte[]>>, CancellationToken, Task<byte[]>> _readTrackedBody;
    private readonly Func<WaitArgs, Task<TrackedRequest>> _waitForStep;
    private readonly Func<Task<bool>> _stopStep;
    private readonly Action _detach;
    private BodyBudget _bodyBudget = new();
    private int _totalMatched;
    private int _cursor;
    private int _generation;
    private int _pendingCount;
    private int _admitting;
    private bool _stopped;

    private RequestTracker(
        RequestTrackerHub hub,
        EngineStepFactory step,
        TrackPattern pattern,
        TrackRequestsOptions options
    )
    {
        _hub = hub;
        _pattern = pattern;
        _captureBodies = options.CaptureBodies;
        _readTrackedBody = step.Step<Func<Task<byte[]>>, CancellationToken, byte[]>(
            new EngineStepOptions { Name = "context.trackRequests.body" },
            ReadTrackedBodyAsync
        );
        _waitForStep = step.Step<WaitArgs, TrackedRequest>(
            new EngineStepOptions
            {
                Name = "context.trackRequests.waitFor",
                Label = args => ((WaitArgs)args[0]!).Predicate is null ? pattern.Label : "predicate",
                Verifies = true,
                Timeout = args =>
                    ((WaitArgs)args[0]!).Options?.Timeout is { } timeout ? EngineStepBudget.Of(timeout) : null,
            },
            RunWaitForAsync
        );
        var stopStep = step.Step(
            new EngineStepOptions { Name = "context.trackRequests.stop", Label = _ => pattern.Label },
            static _ => Task.FromResult(true)
        );
        _stopStep = stopStep;
        _detach = hub.Register(new TrackerSink(OnRequest, OnResponse, OnRequestFailed, OnDispose));
    }

    /// <summary>Number of matching requests seen so far; keeps counting past the 2,000 entries <see cref="Requests"/> retains.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _totalMatched;
            }
        }
    }

    /// <summary>Snapshot of all recorded matching requests, in request-start order.</summary>
    public IReadOnlyList<TrackedRequest> Requests()
    {
        lock (_gate)
        {
            return [.. _entries.Select(Snapshot)];
        }
    }

    /// <summary>First recorded matching request, or <c>null</c> if none yet.</summary>
    public TrackedRequest? First() => At(0);

    /// <summary>Most recent recorded matching request, or <c>null</c> if none yet.</summary>
    public TrackedRequest? Last() => At(-1);

    /// <summary>Matching request at 0-based <paramref name="index"/> (negative indices count from the end), or <c>null</c>.</summary>
    public TrackedRequest? At(int index)
    {
        lock (_gate)
        {
            var position = index < 0 ? _entries.Count + index : index;
            return position >= 0 && position < _entries.Count ? Snapshot(_entries[position]) : null;
        }
    }

    /// <summary>
    /// Waits for the next unconsumed matching request. It is cursor-based: it sees requests recorded before the call, and each call
    /// takes a later one. With the default <see cref="TrackedRequestStage.Settled"/> stage a still pending request is passed over
    /// until it settles, so successive waits need not return requests in the order they started.
    /// </summary>
    public Task<TrackedRequest> WaitForAsync(
        TrackedRequestWaitOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _waitForStep(new WaitArgs(null, options, cancellationToken));

    /// <summary>Waits for the next unconsumed matching request <paramref name="predicate"/> accepts.</summary>
    public Task<TrackedRequest> WaitForAsync(
        Func<TrackedRequest, bool> predicate,
        TrackedRequestWaitOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return _waitForStep(new WaitArgs(entry => Task.FromResult(predicate(entry)), options, cancellationToken));
    }

    /// <inheritdoc cref="WaitForAsync(Func{TrackedRequest, bool}, TrackedRequestWaitOptions?, CancellationToken)"/>
    public Task<TrackedRequest> WaitForAsync(
        Func<TrackedRequest, Task<bool>> predicate,
        TrackedRequestWaitOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return _waitForStep(new WaitArgs(predicate, options, cancellationToken));
    }

    /// <summary>Clears recorded requests and resets the wait cursor without stopping tracking.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _byRequest.Clear();
            _totalMatched = 0;
            _cursor = 0;
            _generation++;
            _pendingCount = 0;
            _admitting = 0;
            _bodyBudget = new BodyBudget();
            if (_stopped)
            {
                _detach();
            }

            Notify();
        }
    }

    /// <summary>Stops recording new requests. Recorded requests stay readable. Calling it again does nothing more.</summary>
    public Task StopAsync()
    {
        lock (_gate)
        {
            if (!_stopped)
            {
                _stopped = true;
                if (_pendingCount == 0)
                {
                    _detach();
                }

                Notify();
            }
        }

        return _stopStep();
    }

    /// <summary>Stops tracking, as <see cref="StopAsync"/> does.</summary>
    public ValueTask DisposeAsync() => new(StopAsync());

    internal static RequestTracker CreateRequestTracker(
        RequestTrackerHub hub,
        EngineStepFactory step,
        TrackPattern pattern,
        TrackRequestsOptions options
    ) => new(hub, step, pattern, options);

    /// <summary>A pattern's label with its query and fragment masked: it reaches reports and failure messages (upstream's <c>trackPatternLabel</c>).</summary>
    internal static string TrackPatternLabel(object? pattern) =>
        pattern switch
        {
            null => "\"**/*\"",
            string glob => Routes.PatternLabel(MaskPatternString(glob)),
            Regex => "RegExp",
            RouteMatcher { Method: { } method, Url: { } url } => method.ToUpperInvariant()
                + " "
                + Routes.PatternLabel(MaskPatternString(url)),
            RouteMatcher { Method: { } method, UrlRegex: not null } => method.ToUpperInvariant() + " RegExp",
            _ => Routes.PatternLabel(pattern),
        };

    /// <summary>
    /// Compiles what <c>TrackRequestsAsync</c> was given: nothing (every request), a synchronous filter, or a route pattern
    /// (upstream's <c>compileTrackPattern</c>).
    /// </summary>
    internal static TrackPattern CompileTrackPattern(object? pattern, Func<string> baseOf)
    {
        if (pattern is null)
        {
            return new TrackPattern(static _ => true, "\"**/*\"");
        }

        var normalized = Routes.ToWaitPattern("context.trackRequests", pattern);
        var label = TrackPatternLabel(pattern);
        if (normalized is Func<WebRequest, bool> filter)
        {
            return new TrackPattern(filter, label);
        }

        var route = (NormalizedRoutePattern)normalized;
        UrlPattern compiled;
        try
        {
            compiled = UrlGlob.UrlPattern(route.Url, baseOf);
        }
        catch (TestException cause) when (cause.Code == "INVALID_ARGUMENT")
        {
            var problem = cause.Message.StartsWith("URL glob \"", StringComparison.Ordinal)
                ? cause.Message[(cause.Message.LastIndexOf('"') + 2)..]
                : "is not a valid URL glob";
            throw new TestException("INVALID_ARGUMENT", "context.trackRequests URL glob " + label + " " + problem);
        }

        return new TrackPattern(
            request => compiled.Matches(request.Url) && Routes.MethodMatches(route, request.Method),
            label
        );
    }

    private static string MaskPatternString(string raw)
    {
        var query = raw.IndexOf('?', StringComparison.Ordinal);
        var hash = raw.IndexOf('#', StringComparison.Ordinal);
        if (query == -1 && hash == -1)
        {
            return raw;
        }

        if (query != -1 && (hash == -1 || query < hash))
        {
            return raw[..query] + "?…" + (hash != -1 ? "#…" : "");
        }

        return raw[..hash] + "#…";
    }

    private static bool IsAttachmentDisposition(string? contentDisposition) =>
        string.Equals(contentDisposition?.Split(';', 2)[0].Trim(), "attachment", StringComparison.OrdinalIgnoreCase);

    private static string DiagnosticUrl(string raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var parsed))
        {
            return raw.Split('?', '#')[0];
        }

        // SchemeAndServer leaves out a user and password, as upstream's `origin` does.
        return parsed.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped)
            + (parsed.Query.Length > 1 ? "?…" : "")
            + (parsed.Fragment.Length > 1 ? "#…" : "");
    }

    private static string OutcomeOf(InternalEntry entry) =>
        entry.State switch
        {
            TrackedRequestState.Responded => entry.ResponseStatus.ToString(CultureInfo.InvariantCulture),
            TrackedRequestState.Failed => "failed: " + (entry.Error ?? "failed"),
            _ => "pending",
        };

    private static TrackedRequest Snapshot(InternalEntry entry) =>
        new()
        {
            Url = entry.Request.Url,
            Method = entry.Request.Method,
            Headers = entry.Request.Headers,
            PostData = entry.Request.PostData,
            ResourceType = entry.ResourceType,
            StartedAt = entry.StartedAt,
            Duration = entry.Duration,
            State = entry.State,
            Response = entry.Response,
            Error = entry.Error,
        };

    private static string Stage(TrackedRequestStage stage) =>
        stage == TrackedRequestStage.Request ? "request" : "settled request";

    private static async Task<byte[]> ReadTrackedBodyAsync(
        EngineCall call,
        Func<Task<byte[]>> load,
        CancellationToken callerToken
    )
    {
        // The caller's cancel ends the recorded step too, not only the caller's wait for it.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(call.Signal, callerToken);
        var wait = Timing.WaitDeadline(call.Timeout).Remaining(DateTimeOffset.UtcNow);
        return await Timing
            .RaceAbortAsync(
                () =>
                    Time.WithTimeout(load(), wait, () =>
                        new TestException(
                            "ACTION_FAILED",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"trackRequests: response body did not finish within {(long)wait.TotalMilliseconds}ms"
                            )
                        )
                    ),
                linked.Token,
                "trackRequests body"
            )
            .ConfigureAwait(false);
    }

    private string FormatObserved()
    {
        var retained = _entries.Count;
        var dropped = _totalMatched - retained;
        var heading =
            dropped > 0
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"{_totalMatched} requests ({retained} retained; {dropped} dropped after the {MaxTrackedRequests}-request retention cap)"
                )
                : string.Create(CultureInfo.InvariantCulture, $"{retained} {(retained == 1 ? "request" : "requests")}");
        if (retained == 0)
        {
            return heading;
        }

        var offset = Math.Max(0, retained - MaxDiagnosticRequests);
        var lines = new List<string> { heading };
        if (offset > 0)
        {
            lines.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"  ... {offset} earlier {(offset == 1 ? "request" : "requests")} omitted"
                )
            );
        }

        for (var i = offset; i < retained; i++)
        {
            var entry = _entries[i];
            lines.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"  {i + 1}. {entry.Request.Method} {DiagnosticUrl(entry.Request.Url)} ({OutcomeOf(entry)})"
                )
            );
        }

        return string.Join('\n', lines);
    }

    // Every method from here to the wait runs under _gate.
    private void Notify()
    {
        foreach (var wake in _listeners.ToArray())
        {
            wake();
        }
    }

    private void Settle()
    {
        _pendingCount = Math.Max(0, _pendingCount - 1);
        if (_stopped && _pendingCount == 0)
        {
            _detach();
        }

        Notify();
    }

    private void OnRequest(object key, TrackedRequestFacts facts, Task? ready)
    {
        // The request as sent: facts may change while the source reads the rest of it.
        var sent = facts.Request;
        int at;
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            at = _generation;
            if (ready is not null)
            {
                _pendingCount++;
                _admitting++;
            }
        }

        if (ready is null)
        {
            Record(key, facts, sent, at, admitted: false);
            return;
        }

        _ = AdmitAsync(key, facts, sent, ready, at);
    }

    // Upstream's `ready.then` callback in `onRequest`.
    private async Task AdmitAsync(object key, TrackedRequestFacts facts, WebRequest sent, Task ready, int at)
    {
        await ready.ConfigureAwait(false);
        lock (_gate)
        {
            if (_generation != at)
            {
                return;
            }
        }

        var postData = facts.Request.PostData;
        Record(key, facts, postData is null ? sent : sent with { PostData = postData }, at, admitted: true);
        lock (_gate)
        {
            if (_generation == at)
            {
                _admitting = Math.Max(0, _admitting - 1);
                Settle();
            }
        }
    }

    // The filter runs outside _gate. `at` drops a request that Clear() passed by. A request that started before
    // StopAsync() and was admitted later is still recorded.
    private void Record(object key, TrackedRequestFacts facts, WebRequest sent, int at, bool admitted)
    {
        bool matched;
        try
        {
            matched = _pattern.Matches(sent);
        }
#pragma warning disable CA1031 // A filter that throws is reported to the next step, never to the browser's event pump.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            _hub.LatchPredicateError(cause);
            lock (_gate)
            {
                Notify();
            }

            return;
        }

        if (!matched)
        {
            return;
        }

        lock (_gate)
        {
            if (_generation != at || (_stopped && !admitted))
            {
                return;
            }

            _totalMatched++;
            if (_entries.Count < MaxTrackedRequests)
            {
                var entry = new InternalEntry(facts.Request, facts.ResourceType, facts.StartedAt);
                _entries.Add(entry);
                _byRequest.AddOrUpdate(key, entry);
                _pendingCount++;
            }

            Notify();
        }
    }

    private void OnResponse(object key, TrackedResponseSource source)
    {
        lock (_gate)
        {
            if (!_byRequest.TryGetValue(key, out var entry) || entry.State != TrackedRequestState.Pending)
            {
                return;
            }

            var status = source.Status;
            var isRedirect = status is >= 300 and < 400 and not 304;
            var immediateEmpty = NetworkTrace.NoBodyStatuses.Contains(status) || entry.Request.Method == "HEAD";
            var eager = immediateEmpty ? null : StartCapture(source, entry.ResourceType, isRedirect);
            var load = BuildLoad(source, eager, immediateEmpty);
            entry.State = TrackedRequestState.Responded;
            entry.ResponseStatus = status;
            entry.Duration = source.Duration;
            entry.Response = new TrackedWebResponse(source, token => _readTrackedBody(load, token));
            entry.LoadBody = load;
            Settle();
        }
    }

    private void OnRequestFailed(object key, string errorText, TimeSpan duration)
    {
        lock (_gate)
        {
            if (!_byRequest.TryGetValue(key, out var entry) || entry.State != TrackedRequestState.Pending)
            {
                return;
            }

            entry.State = TrackedRequestState.Failed;
            entry.Error = errorText;
            entry.Duration = duration;
            Settle();
        }
    }

    private void OnDispose()
    {
        lock (_gate)
        {
            _stopped = true;
            _pendingCount = 0;
            _admitting = 0;
            Notify();
        }
    }

    private Task<BodyCapture>? StartCapture(TrackedResponseSource source, string resourceType, bool isRedirect)
    {
        if (!_captureBodies || isRedirect || !NetworkTrace.IsHttpUrl(source.Url))
        {
            return null;
        }

        var headers = source.Headers;
        var declared = NetworkTrace.DeclaredContentLength(headers.GetValueOrDefault("content-length"));
        var isStream =
            NetworkTrace.MediaTypeOf(headers.GetValueOrDefault("content-type")) == "text/event-stream"
            || resourceType == "eventsource";
        if (isStream || IsAttachmentDisposition(headers.GetValueOrDefault("content-disposition")))
        {
            return null;
        }

        var budget = _bodyBudget;
        if (budget.Remaining <= 0 || declared > MaxCaptureBodyBytes)
        {
            return null;
        }

        return CaptureWithinBudgetAsync(source, budget);
    }

    private async Task<BodyCapture> CaptureWithinBudgetAsync(TrackedResponseSource source, BodyBudget budget)
    {
        BodyCapture captured;
        try
        {
            captured = await source
                .Capture(MaxCaptureBodyBytes, DateTimeOffset.UtcNow + EagerBodyTimeout)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A capture that fails leaves the body to be read on demand.
        catch (Exception)
#pragma warning restore CA1031
        {
            return new BodyCapture(null, null);
        }

        if (captured.Bytes is not { } bytes)
        {
            return captured;
        }

        lock (_gate)
        {
            if (bytes.Length > MaxCaptureBodyBytes || bytes.Length > budget.Remaining)
            {
                return new BodyCapture(null, null);
            }

            budget.Remaining -= bytes.Length;
        }

        return new BodyCapture(bytes, null);
    }

    private Func<Task<byte[]>> BuildLoad(TrackedResponseSource source, Task<BodyCapture>? eager, bool immediateEmpty)
    {
        var budget = _bodyBudget;
        var liveGate = new Lock();
        Task<byte[]>? live = null;

        async Task<byte[]> ReadAsync()
        {
            // Yields first, so two callers of a read that completes at once still share it.
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            try
            {
                return await source.Read().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Whatever the browser failed with is the body read's failure.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                throw new TestException(
                    "ACTION_FAILED",
                    "trackRequests: response body could not be read: " + cause.Message,
                    cause
                );
            }
        }

        async Task<byte[]> LoadLiveAsync()
        {
            Task<byte[]> reading;
            var created = false;
            lock (liveGate)
            {
                if (live is null)
                {
                    live = ReadAsync();
                    created = true;
                }

                reading = live;
            }

            var bytes = await reading.ConfigureAwait(false);
            if (created)
            {
                var kept = false;
                lock (_gate)
                {
                    if (bytes.Length <= MaxCaptureBodyBytes && bytes.Length <= budget.Remaining)
                    {
                        budget.Remaining -= bytes.Length;
                        kept = true;
                    }
                }

                if (!kept)
                {
                    lock (liveGate)
                    {
                        if (live == reading)
                        {
                            live = null;
                        }
                    }
                }
            }

            return (byte[])bytes.Clone();
        }

        return async () =>
        {
            if (immediateEmpty)
            {
                return [];
            }

            if (eager is not null)
            {
                var result = await eager.ConfigureAwait(false);
                if (result.Bytes is { } bytes)
                {
                    return (byte[])bytes.Clone();
                }

                if (result.Failure is { } failure)
                {
                    throw new TestException(
                        "ACTION_FAILED",
                        "trackRequests: response body could not be read: " + failure
                    );
                }
            }

            return await LoadLiveAsync().ConfigureAwait(false);
        };
    }

    private async Task<TrackedRequest> RunWaitForAsync(EngineCall call, WaitArgs args)
    {
        var (predicate, options, callerToken) = args;
        var stage = options?.Stage ?? TrackedRequestStage.Settled;
        if (!Enum.IsDefined(stage))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "tracker.waitFor stage must be \"request\" or \"settled\", got " + JsonSerializer.Serialize((int)stage)
            );
        }

        var deadline = Timing.WaitDeadline(call.Timeout);
        var waitMs = (long)deadline.Remaining(DateTimeOffset.UtcNow).TotalMilliseconds;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(call.Signal, callerToken);
        var signal = linked.Token;
        using var predicateAbort = new CancellationTokenSource();
        var predicateSignal = predicateAbort.Token;
        var found = new TaskCompletionSource<TrackedRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        var evaluated = new HashSet<InternalEntry>();
        var evaluating = new Dictionary<InternalEntry, int>();
        var settled = false;

        TestException TimedOut() =>
            Failure(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"tracker.waitFor exceeded its timeout of {waitMs}ms waiting for {(stage == TrackedRequestStage.Request ? "a request" : "a settled request")} matching {_pattern.Label}"
                )
            );

        void Finish(TrackedRequest? value, Exception? error)
        {
            if (settled)
            {
                return;
            }

            settled = true;
            _listeners.Remove(Scan);
            if (error is null)
            {
                found.TrySetResult(value!);
            }
            else
            {
                found.TrySetException(error);
            }
        }

        bool HasCurrentEvaluation() => evaluating.ContainsValue(_generation);

        bool HasPendingCandidate() =>
            stage == TrackedRequestStage.Settled
            && _entries.Skip(_cursor).Any(entry => !entry.Consumed && entry.State == TrackedRequestState.Pending);

        bool IsUnchecked(InternalEntry entry) =>
            !entry.Consumed
            && !evaluated.Contains(entry)
            && !evaluating.ContainsKey(entry)
            && (stage != TrackedRequestStage.Settled || entry.State != TrackedRequestState.Pending);

        bool HasUncheckedCandidate() => _entries.Skip(_cursor).Any(IsUnchecked);

        void Claim(InternalEntry entry, TrackedRequest view)
        {
            if (signal.IsCancellationRequested)
            {
                Finish(null, new OperationCanceledException(signal));
                return;
            }

            if (deadline.Expired(DateTimeOffset.UtcNow))
            {
                Finish(null, TimedOut());
                return;
            }

            entry.Consumed = true;
            while (_cursor < _entries.Count && _entries[_cursor].Consumed)
            {
                _cursor++;
            }

            Finish(view, null);
        }

        // The one shape every waitFor failure takes: its message, then the observed requests (upstream's `failure`).
        TestException Failure(string message) => new("ACTION_FAILED", message + "\nobserved: " + FormatObserved());

        void CheckStopped()
        {
            if (settled)
            {
                return;
            }

            if (_hub.IsDisposed)
            {
                Finish(
                    null,
                    Failure(
                        $"tracker.waitFor: browser context was closed before a matching {Stage(stage)} arrived for {_pattern.Label}"
                    )
                );
                return;
            }

            if (_stopped && _admitting == 0 && !HasPendingCandidate() && !HasCurrentEvaluation())
            {
                Finish(
                    null,
                    Failure(
                        $"tracker.waitFor: tracker was stopped before a matching {Stage(stage)} arrived for {_pattern.Label}"
                    )
                );
                return;
            }

            if (
                _totalMatched > _entries.Count
                && !HasCurrentEvaluation()
                && !HasPendingCandidate()
                && !HasUncheckedCandidate()
            )
            {
                Finish(
                    null,
                    Failure(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"tracker.waitFor: retained history reached its {MaxTrackedRequests}-request limit ({_totalMatched} matched); call tracker.clear() before waiting for later requests"
                        )
                    )
                );
            }
        }

        void Judge(InternalEntry entry, TrackedRequest view, int scanGeneration, Task<bool> verdict)
        {
            lock (_gate)
            {
                evaluating.Remove(entry);
                evaluated.Add(entry);
                var failure = verdict.Exception?.InnerException;
                if (settled || _hub.IsDisposed)
                {
                    return;
                }

                if (scanGeneration != _generation)
                {
                    Scan();
                    return;
                }

                if (verdict.IsFaulted || verdict.IsCanceled)
                {
                    Finish(null, failure ?? new TaskCanceledException(verdict));
                    return;
                }

                if (verdict.Result && !entry.Consumed)
                {
                    Claim(entry, view);
                    return;
                }

                CheckStopped();
            }
        }

        // One turn after the one before it, so synchronous predicates see the candidates in order. A predicate still running never
        // holds the next one back.
        void Evaluate(InternalEntry entry, int scanGeneration)
        {
            var view = Snapshot(entry);
            var predicateView = view;
            if (view.Response is TrackedWebResponse response && entry.LoadBody is { } load)
            {
                predicateView = view with
                {
                    Response = new TrackedWebResponse(response.Source, token =>
                        Timing.RaceAbortAsync(load, predicateSignal, "trackRequests body").WaitAsync(token)
                    ),
                };
            }

            _turns = _turns.ContinueWith(
                _ =>
                {
                    lock (_gate)
                    {
                        if (settled)
                        {
                            return;
                        }
                    }

                    Task<bool> verdict;
                    try
                    {
                        verdict = predicate!(predicateView);
                    }
#pragma warning disable CA1031 // A predicate that throws before its first await fails the wait as one that throws after it.
                    catch (Exception cause)
#pragma warning restore CA1031
                    {
                        verdict = Task.FromException<bool>(cause);
                    }

                    _ = verdict.ContinueWith(
                        done => Judge(entry, view, scanGeneration, done),
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
        }

        void Scan()
        {
            if (settled)
            {
                return;
            }

            if (_hub.IsDisposed)
            {
                CheckStopped();
                return;
            }

            var scanGeneration = _generation;
            for (var i = _cursor; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                if (!IsUnchecked(entry))
                {
                    continue;
                }

                if (predicate is null)
                {
                    Claim(entry, Snapshot(entry));
                    return;
                }

                evaluating[entry] = scanGeneration;
                Evaluate(entry, scanGeneration);
            }

            CheckStopped();
        }

        using var offDispose = new Unsubscribe(
            _hub.OnDispose(() =>
            {
                lock (_gate)
                {
                    Scan();
                }
            })
        );
        using var aborted = signal.Register(() =>
        {
            lock (_gate)
            {
                Finish(null, new OperationCanceledException(signal));
            }
        });
        try
        {
            lock (_gate)
            {
                if (!settled)
                {
                    _listeners.Add(Scan);
                    Scan();
                }
            }

            try
            {
                return await found.Task.WaitAsync(deadline.Remaining(DateTimeOffset.UtcNow)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                lock (_gate)
                {
                    if (!found.Task.IsCompleted)
                    {
                        throw TimedOut();
                    }
                }

                // The wait ended as the timer did, or the predicate itself threw a TimeoutException: its outcome stands.
                return await found.Task.ConfigureAwait(false);
            }
        }
        finally
        {
            lock (_gate)
            {
                settled = true;
                _listeners.Remove(Scan);
            }

            await predicateAbort.CancelAsync().ConfigureAwait(false);
        }
    }

    private sealed record WaitArgs(
        Func<TrackedRequest, Task<bool>>? Predicate,
        TrackedRequestWaitOptions? Options,
        CancellationToken CancellationToken
    );

    private sealed class Unsubscribe(Action off) : IDisposable
    {
        public void Dispose() => off();
    }

    private sealed class BodyBudget
    {
        public int Remaining { get; set; } = MaxTrackerBodyBytes;
    }

    private sealed class InternalEntry(WebRequest request, string resourceType, DateTimeOffset startedAt)
    {
        public WebRequest Request { get; } = request;

        public string ResourceType { get; } = resourceType;

        public DateTimeOffset StartedAt { get; } = startedAt;

        public TimeSpan? Duration { get; set; }

        public TrackedRequestState State { get; set; }

        public int ResponseStatus { get; set; }

        public WebResponse? Response { get; set; }

        public Func<Task<byte[]>>? LoadBody { get; set; }

        public string? Error { get; set; }

        public bool Consumed { get; set; }
    }
}

/// <summary>A compiled <c>TrackRequestsAsync</c> pattern and the label steps and failures name it by.</summary>
internal sealed record TrackPattern(Func<WebRequest, bool> Matches, string Label);

/// <summary>What the engine knows of a request when the page sends it.</summary>
internal sealed record TrackedRequestFacts(WebRequest Request, string ResourceType, DateTimeOffset StartedAt)
{
    /// <summary>The request. A source that admits it later may replace it with one that carries the <c>PostData</c> read since.</summary>
    public WebRequest Request { get; set; } = Request;
}

/// <summary>A body read eagerly: its bytes, or why the browser could not read it; neither when it was not captured.</summary>
internal sealed record BodyCapture(byte[]? Bytes, string? Failure);

/// <summary>A response as the engine hands it to the trackers (upstream's <c>TrackedResponseSource</c>).</summary>
internal sealed record TrackedResponseSource(
    string Url,
    int Status,
    string StatusText,
    IReadOnlyDictionary<string, string> Headers,
    TimeSpan Duration,
    Func<int, DateTimeOffset, Task<BodyCapture>> Capture,
    Func<Task<byte[]>> Read
);

/// <summary>One tracker's end of the <see cref="RequestTrackerHub"/>.</summary>
internal sealed record TrackerSink(
    Action<object, TrackedRequestFacts, Task?> OnRequest,
    Action<object, TrackedResponseSource> OnResponse,
    Action<object, string, TimeSpan> OnRequestFailed,
    Action OnDispose
);

/// <summary>
/// The session's trackers and the sources that feed them: a source binds only once a tracker is active (upstream's
/// <c>RequestTrackerHub</c>).
/// </summary>
internal sealed class RequestTrackerHub(BackgroundHandlers handlers)
{
    private readonly Lock _gate = new();
    private readonly HashSet<TrackerSink> _sinks = new(ReferenceEqualityComparer.Instance);
    private readonly List<Action> _disposers = [];
    private readonly List<Action> _unbound = [];
    private bool _disposed;

    public bool IsDisposed
    {
        get
        {
            lock (_gate)
            {
                return _disposed;
            }
        }
    }

    public bool Active
    {
        get
        {
            lock (_gate)
            {
                return _sinks.Count > 0;
            }
        }
    }

    public Action AddSource(Action bind)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return static () => { };
            }

            if (_sinks.Count == 0)
            {
                _unbound.Add(bind);
                return () =>
                {
                    lock (_gate)
                    {
                        _unbound.Remove(bind);
                    }
                };
            }
        }

        bind();
        return static () => { };
    }

    public Action OnDispose(Action listener)
    {
        lock (_gate)
        {
            if (!_disposed)
            {
                _disposers.Add(listener);
                return () =>
                {
                    lock (_gate)
                    {
                        _disposers.Remove(listener);
                    }
                };
            }
        }

        listener();
        return static () => { };
    }

    public Action Register(TrackerSink sink)
    {
        Action[] waiting = [];
        var disposed = false;
        lock (_gate)
        {
            disposed = _disposed;
            if (!disposed)
            {
                _sinks.Add(sink);
                waiting = [.. _unbound];
                _unbound.Clear();
            }
        }

        if (disposed)
        {
            sink.OnDispose();
            return static () => { };
        }

        foreach (var bind in waiting)
        {
            bind();
        }

        return () =>
        {
            lock (_gate)
            {
                _sinks.Remove(sink);
            }
        };
    }

    /// <summary>
    /// Feeds a request. With <paramref name="ready"/>, the trackers admit it once that ends; it must not fail. The source then
    /// holds this request's <see cref="Response"/> or <see cref="Failed"/> until then: one that arrives earlier is dropped. Trackers
    /// list requests in the order they admit them, so the source also holds back later requests, as upstream's <c>EventOrder</c> does.
    /// </summary>
    public void Request(object key, TrackedRequestFacts facts, Task? ready = null)
    {
        foreach (var sink in Sinks())
        {
            sink.OnRequest(key, facts, ready);
        }
    }

    public void Response(object key, TrackedResponseSource source)
    {
        foreach (var sink in Sinks())
        {
            sink.OnResponse(key, source);
        }
    }

    public void Failed(object key, string errorText, TimeSpan duration)
    {
        foreach (var sink in Sinks())
        {
            sink.OnRequestFailed(key, errorText, duration);
        }
    }

    public void LatchPredicateError(Exception cause) =>
        handlers.Fail(
            cause is E2EException
                ? cause
                : new TestException("ACTION_FAILED", "trackRequests predicate failed: " + cause.Message, cause)
        );

    public void Dispose()
    {
        TrackerSink[] sinks;
        Action[] disposers;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _unbound.Clear();
            sinks = [.. _sinks];
            _sinks.Clear();
            disposers = [.. _disposers];
            _disposers.Clear();
        }

        foreach (var sink in sinks)
        {
            sink.OnDispose();
        }

        foreach (var notify in disposers)
        {
            notify();
        }
    }

    private TrackerSink[] Sinks()
    {
        lock (_gate)
        {
            return [.. _sinks];
        }
    }
}

/// <summary>The response of a <see cref="TrackedRequest"/>: its body comes from the tracker's buffer, else from the browser.</summary>
internal sealed class TrackedWebResponse : WebResponse
{
    private readonly Func<CancellationToken, Task<byte[]>> _read;

    internal TrackedWebResponse(TrackedResponseSource source, Func<CancellationToken, Task<byte[]>> read)
        : base(
            new BrowserResponse
            {
                Url = source.Url,
                Status = source.Status,
                StatusText = source.StatusText,
                Headers = source.Headers,
                Body = Task.FromResult(""),
            },
            TimeSpan.Zero,
            static () => CancellationToken.None
        )
    {
        Source = source;
        _read = read;
    }

    internal TrackedResponseSource Source { get; }

    private protected override async Task<byte[]> ReadBytesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _read(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("the body read was cancelled", cause, cancellationToken);
        }
    }

    private protected override async Task<string> ReadTextAsync(CancellationToken cancellationToken) =>
        System.Text.Encoding.UTF8.GetString(await ReadBytesAsync(cancellationToken).ConfigureAwait(false));
}

/// <summary>A session whose requests <c>context.TrackRequestsAsync</c> can record. .NET-only: upstream reads <c>surface.requestTrackers</c> off its own surface.</summary>
internal interface IRequestTrackingSession
{
    RequestTrackerHub RequestTrackers { get; }
}
