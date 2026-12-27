// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>What the views of one owner read: <c>app</c>'s, or one window screen's (upstream's <c>LogViewParts</c>).</summary>
/// <param name="Owner">Names the views in errors and steps: <c>app.logs</c>, <c>screen.errors</c>.</param>
/// <param name="Screen">The screen whose entries the views hold: an engine id, or <see cref="OperationContext.FirstScreen"/>; null for every screen.</param>
/// <param name="Steps">Records <c>snapshot</c> as a step; null outside a session.</param>
/// <param name="Session">Says whether the engine reports logs and errors; null outside a session, which reports neither.</param>
internal sealed record LogViewParts(string Owner, string? Screen, StepRecorder? Steps, ITargetSession? Session);

/// <summary>
/// <c>app.Logs</c> and <c>app.Errors</c>: the app's console entries and the errors it did not catch, as the engine reported them during one
/// attempt (upstream's <c>run/log-stream.ts</c>). Redacted when they arrive and again each time they are read or delivered: the first catches a secret of a
/// session beside this one, which that session takes back when it closes, and the second a secret the attempt learns after an entry arrived.
/// A field is cut past 65,536 characters once it is redacted on arrival, so an app that logs megabytes in a loop holds no more than the cap
/// times the entries kept. A cut field is redacted again as text cut short, so a secret learned later that the cut stops partway through
/// leaves no head behind.
/// </summary>
internal sealed class AppLogStore
{
    /// <summary>Entries each buffer keeps, its oldest dropped first (upstream's <c>LOG_STREAM_LIMIT</c>).</summary>
    internal const int LogStreamLimit = 500;

    /// <summary>Uncaught errors kept from the first, whatever the cap drops: the ones a <c>failOnAppError</c> failure quotes (upstream's <c>FIRST_UNCAUGHT</c>).</summary>
    internal const int FirstUncaught = 3;

    private readonly Func<string, string> _redact;
    private readonly Func<string, string> _redactCut;
    private readonly Lock _gate = new();
    private readonly List<Kept<LogEntry>> _errorsAndWarnings = [];
    private readonly List<Kept<LogEntry>> _infoAndDebug = [];
    private readonly List<Kept<AppError>> _uncaught = [];

    // How many errors nothing caught arrived, the ones the cap dropped among them.
    private int _uncaughtCount;
    private readonly List<Kept<AppError>> _firstUncaught = [];
    private readonly Kind<LogEntry> _logs;
    private readonly Kind<AppError> _errors;

    // What ends each subscription once the attempt's entries end (upstream's `ended`, an AbortController).
    private readonly HashSet<Action> _ends = [];

    // Calls to listeners not made yet, in the order the entries came, and whether they are being made now.
    private readonly Queue<Action> _deliveries = new();

    // The last replay `Subscribe` started: it completes once its entries were delivered, not only queued. Each runs after the one before,
    // in the order of the calls, as upstream's microtasks do.
    private Task _replay = Task.CompletedTask;
    private ManualResetEventSlim? _replayGate;
    private volatile bool _ended;
    private bool _delivering;
    private int _last;

    /// <summary>
    /// <paramref name="redact"/> replaces the secrets the attempt knows: when an entry arrives, and again each time it is read or delivered.
    /// <paramref name="redactCut"/> does that for a field cut at its limit; see <c>Redactor.RedactCut</c>.
    /// </summary>
    public AppLogStore(Func<string, string> redact, Func<string, string> redactCut)
    {
        _redact = redact;
        _redactCut = redactCut;
        _logs = new Kind<LogEntry>(
            () => _errorsAndWarnings.Concat(_infoAndDebug),
            (entry, cut) => RedactLogEntry(entry, (text, part) => RedactField(text, cut.Contains(part)))
        );

        // A cut name has lost its end, so no secret spans it and the message, but one can still start at the `: ` after it: the message is
        // redacted with that before it, and is the whole result when the secret took it. The `name: message` header ends where the message ends,
        // so it is cut when the message is.
        _errors = new Kind<AppError>(
            () => _uncaught,
            (error, cut) =>
            {
                if (!cut.Contains(AppLogField.Name))
                {
                    return AppLogRoute.RedactErrorParts(error, (text, part) => RedactField(
                            text,
                            cut.Contains(
                                part switch
                                {
                                    ErrorPart.Name => AppLogField.Name,
                                    ErrorPart.Stack => AppLogField.Stack,
                                    _ => AppLogField.Message,
                                }
                            )
                        ));
                }

                var message = RedactField($": {error.Message}", cut.Contains(AppLogField.Message));
                return error with
                {
                    Name = RedactField(error.Name, true),
                    Message = message.StartsWith(": ", StringComparison.Ordinal) ? message[2..] : message,
                    Stack = RedactField(error.Stack, cut.Contains(AppLogField.Stack)),
                };
            }
        );
    }

    /// <summary>
    /// One entry as the store keeps it, with its place in the one sequence both kinds share and the screen it came from, as the engine said
    /// (upstream's <c>Kept</c>).
    /// </summary>
    private sealed record Kept<T>(
        int Index,
        T Value,
        string? ScreenId,
        bool FirstScreen,
        IReadOnlySet<AppLogField> Cut
    );

    /// <summary>
    /// Keeps a <c>console</c> entry as a log and an <c>error</c> entry as an error. A <c>TraceOnly</c> entry, any other source, and anything
    /// after <see cref="Close"/> are the trace's alone.
    /// </summary>
    public void Push(AppLogEntry entry, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_ended || entry.TraceOnly || entry.Source is not (AppLogSource.Console or AppLogSource.Error))
        {
            return;
        }

        Secrecy.RegisterProviderKeys();
        HashSet<AppLogField> cut = [.. entry.Cut ?? []];
        string CutText(AppLogField part, string text)
        {
            var result = AppLogRoute.CutField(text);
            if (!string.Equals(result, text, StringComparison.Ordinal))
            {
                cut.Add(part);
            }

            return result;
        }

        if (entry.Source == AppLogSource.Console)
        {
            var redacted = _logs.Redact(new LogEntry(at, entry.Level, entry.Text, entry.Location), cut);
            var kept = redacted with
            {
                Text = CutText(AppLogField.Text, redacted.Text),
                Location = redacted.Location is null
                    ? null
                    : redacted.Location with
                    {
                        Url = CutText(AppLogField.Url, redacted.Location.Url),
                    },
            };
            lock (_gate)
            {
                if (_ended)
                {
                    return;
                }

                _last++;
                Keep(
                    _logs,
                    entry.Level is AppLogLevel.Error or AppLogLevel.Warning ? _errorsAndWarnings : _infoAndDebug,
                    new Kept<LogEntry>(_last, kept, entry.ScreenId, entry.FirstScreen, cut)
                );
            }

            Deliver();
            return;
        }

        var parts = entry.Error ?? new ErrorParts("", entry.Text, "");
        if (entry.Error is null && cut.Remove(AppLogField.Text))
        {
            _ = cut.Add(AppLogField.Message);
        }

        var safe = _errors.Redact(new AppError(at, parts.Name, parts.Message, parts.Stack), cut);
        var error = new AppError(
            at,
            CutText(AppLogField.Name, safe.Name),
            CutText(AppLogField.Message, safe.Message),
            CutText(AppLogField.Stack, safe.Stack)
        );
        lock (_gate)
        {
            if (_ended)
            {
                return;
            }

            _last++;
            var kept = new Kept<AppError>(_last, error, entry.ScreenId, entry.FirstScreen, cut);
            _uncaughtCount++;
            if (_firstUncaught.Count < FirstUncaught)
            {
                _firstUncaught.Add(kept);
            }

            Keep(_errors, _uncaught, kept);
        }

        Deliver();
    }

    /// <summary>Ends the attempt's entries: nothing more is kept, and every subscription ends. What is kept stays readable (upstream's <c>close</c>).</summary>
    public void Close()
    {
        Action[] ends;
        lock (_gate)
        {
            _ended = true;
            ends = [.. _ends];
        }

        foreach (var end in ends)
        {
            end();
        }
    }

    /// <summary>Every entry kept, console entries and errors, oldest first, redacted with what the attempt knows by now (upstream's <c>lines</c>).</summary>
    public IReadOnlyList<AppLogLine> Lines()
    {
        Secrecy.RegisterProviderKeys();
        List<Kept<LogEntry>> logs;
        List<Kept<AppError>> errors;
        lock (_gate)
        {
            logs = [.. _errorsAndWarnings, .. _infoAndDebug];
            errors = [.. _uncaught];
        }

        return
        [
            .. logs.Select(kept => (kept.Index, Line: (AppLogLine)new LoggedLine(_logs.Redact(kept.Value, kept.Cut))))
                .Concat(
                    errors.Select(kept =>
                        (kept.Index, Line: (AppLogLine)new ErroredLine(_errors.Redact(kept.Value, kept.Cut)))
                    )
                )
                .OrderBy(each => each.Index)
                .Select(each => each.Line),
        ];
    }

    /// <summary>
    /// Ends the entries of the serial group member that ran before and starts the store empty for the next one: upstream gives each member an
    /// <c>AppLogStore</c> of its own, so the next member's <c>app.Logs</c> and <c>app.Errors</c> start with none of the member before.
    /// </summary>
    public void Reset()
    {
        Close();
        lock (_gate)
        {
            _errorsAndWarnings.Clear();
            _infoAndDebug.Clear();
            _uncaught.Clear();
            _uncaughtCount = 0;
            _firstUncaught.Clear();
            _last = 0;
            _ended = false;
        }
    }

    /// <summary>
    /// How many errors nothing caught arrived before the store closed, and the first few, redacted with what the attempt knows now
    /// (upstream's <c>uncaughtErrors</c>).
    /// </summary>
    public (int Count, IReadOnlyList<AppError> First) UncaughtErrors()
    {
        // A test may set a provider key after the error arrived, as before a step.
        Secrecy.RegisterProviderKeys();
        lock (_gate)
        {
            return (_uncaughtCount, [.. _firstUncaught.Select(kept => _errors.Redact(kept.Value, kept.Cut))]);
        }
    }

    /// <summary>
    /// <c>logs</c> and <c>errors</c> of <c>app</c>, or of one window screen (upstream's <c>streams</c>): <see cref="LogViewParts.Steps"/> records
    /// each <c>snapshot</c> as a step, and <see cref="LogViewParts.Session"/> says whether the engine reports them.
    /// </summary>
    public (LogStream<LogEntry> Logs, LogStream<AppError> Errors) Streams(LogViewParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return (
            Stream(parts, "logs", _logs, () => parts.Session?.ReportsLogs == true),
            Stream(parts, "errors", _errors, () => parts.Session?.ReportsErrors == true)
        );
    }

    /// <summary>Waits for each <c>Subscribe</c> made so far to replay what its view held, which it does once it has returned, and for the entries of the replay to be delivered. A test seam, as upstream's <c>settle</c>.</summary>
    internal Task SettleAsync()
    {
        lock (_gate)
        {
            return _replay;
        }
    }

    /// <summary>Holds each replay <c>Subscribe</c> starts from now on until <paramref name="gate"/> is set, so a test can report an entry before the replay, as upstream's microtask lets it. A test seam.</summary>
    internal void HoldReplays(ManualResetEventSlim gate) => _replayGate = gate;

    // `text` redacted, or when `CutField` cut it, its kept part by `redactCut` with the marker after it: a secret the attempt learned after the cut
    // leaves only its head before the marker, which no whole value matches.
    private string RedactField(string text, bool cut)
    {
        var marker = cut ? AppLogRoute.CutMarker.Match(text) : null;
        return marker is { Success: true } ? _redactCut(text[..marker.Index]) + marker.Value : _redact(text);
    }

    // Keeps `kept` in `buffer`, dropping its oldest past the limit, and hands it to each subscription of `kind`. The caller holds the gate.
    private void Keep<T>(Kind<T> kind, List<Kept<T>> buffer, Kept<T> kept)
    {
        buffer.Add(kept);
        if (buffer.Count > LogStreamLimit)
        {
            buffer.RemoveAt(0);
        }

        // A copy: a listener that subscribes again has had this entry from its replay already.
        foreach (var call in kind.Listeners.ToArray())
        {
            _deliveries.Enqueue(() => call(kept));
        }
    }

    private LogStream<T> Stream<T>(LogViewParts parts, string kindName, Kind<T> kind, Func<bool> reports)
    {
        var api = $"{parts.Owner}.{kindName}";

        // Whether an entry belongs to the screen the view reads, or to every screen for the app's views (upstream's `matches`).
        bool Matches(Kept<T> kept) =>
            parts.Screen is null
            || (parts.Screen == OperationContext.FirstScreen ? kept.FirstScreen : kept.ScreenId == parts.Screen);

        void Require()
        {
            if (!reports())
            {
                throw new ConfigurationException(
                    EngineErrorCodes.UnsupportedCapability,
                    $"{api} needs an engine that declares {kindName}, and the engine of this target does not"
                );
            }
        }

        Task<IReadOnlyList<T>> Snapshot(int after, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task<IReadOnlyList<T>> Body()
            {
                Require();
                // A test may set a provider key after the entry arrived, as before a step.
                Secrecy.RegisterProviderKeys();
                return Task.FromResult<IReadOnlyList<T>>([
                    .. Held(kind, after, Matches).Select(each => kind.Redact(each.Value, each.Cut)),
                ]);
            }

            return parts.Steps is null ? Body() : parts.Steps.RunAsync(StepKind.Resource, api + ".snapshot", "", Body);
        }

        int Last()
        {
            lock (_gate)
            {
                return _last;
            }
        }

        IDisposable Subscribe(int after, Action<T> listener, CancellationToken signal)
        {
            Require();
            ArgumentNullException.ThrowIfNull(listener);

            // Whether the replay has begun: an entry that arrives before it is in the replay, so not delivered live first.
            var replaying = false;
            var active = true;
            // The last entry this listener had: a replay call and a live call may both carry one.
            var had = after;
            // What the view held when `Subscribe` was called, and what came before the replay: a full buffer drops its oldest as an entry
            // arrives, so a replay that read the buffer later could miss one.
            List<Kept<T>> initial;
            var early = new List<Kept<T>>();
            CancellationTokenRegistration registration = default;
            Action<Kept<T>> call = null!;

            void Unsubscribe()
            {
                lock (_gate)
                {
                    active = false;
                    kind.Listeners.Remove(call);
                    _ends.Remove(Unsubscribe);
                }

                registration.Dispose();
            }

            call = kept =>
            {
                if (!replaying)
                {
                    early.Add(kept);
                    return;
                }

                if (!Volatile.Read(ref active) || signal.IsCancellationRequested || kept.Index <= had || !Matches(kept))
                {
                    return;
                }

                had = kept.Index;
                Notify(listener, value => kind.Redact(value, kept.Cut), kept.Value);
            };

            lock (_gate)
            {
                initial = Held(kind, after, Matches);
                if (!signal.IsCancellationRequested && !_ended)
                {
                    kind.Listeners.Add(call);
                    _ends.Add(Unsubscribe);
                }
            }

            if (!signal.IsCancellationRequested && signal.CanBeCanceled)
            {
                registration = signal.Register(Unsubscribe);
            }

            // The subscription the caller stores once `Subscribe` returns, built before the replay is scheduled so nothing of the call's
            // own is left after it but returning.
            var subscription = new Subscription(Unsubscribe);

            // Replayed once `Subscribe` has returned, so a listener may dispose what it returned from the start. The task completes once
            // the replay's entries were delivered, not only queued, so `SettleAsync` waits for them even when another thread delivers.
            var held = _replayGate;
            var delivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Replay()
            {
                held?.Wait();

                // .NET-only: C# runs no code after `Subscribe` returns, so the pool task yields once, letting the subscribing thread run
                // its next instructions (storing the returned subscription) before the first listener call, as upstream's microtask does.
                Thread.Yield();
                lock (_gate)
                {
                    _deliveries.Enqueue(() =>
                    {
                        try
                        {
                            replaying = true;
                            var entries = initial.Concat(early).ToArray();
                            initial.Clear();
                            early.Clear();
                            foreach (var kept in entries)
                            {
                                call(kept);
                            }
                        }
                        finally
                        {
                            delivered.TrySetResult();
                        }
                    });
                }

                Deliver();
                await delivered.Task.ConfigureAwait(false);
            }

            lock (_gate)
            {
                _replay = _replay
                    .ContinueWith(
                        _ => Replay(),
                        CancellationToken.None,
                        TaskContinuationOptions.DenyChildAttach,
                        TaskScheduler.Default
                    )
                    .Unwrap();
            }

            return subscription;
        }

        return new LogStream<T>(Snapshot, Last, Require, Subscribe, 0);
    }

    // Calls `listener` with `value` redacted. A listener runs inside the engine's notification: what it throws must not stop the entries after it, or the attempt.
    [SlopwatchSuppress("SW003", "A failing listener is ignored, as upstream's is: it must not fail the attempt")]
    private static void Notify<T>(Action<T> listener, Func<T, T> redact, T value)
    {
        try
        {
            // A test may set a provider key after the entry arrived, as before a step.
            Secrecy.RegisterProviderKeys();
            listener(redact(value));
        }
#pragma warning disable CA1031 // See above.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Ignored.
        }
    }

    // Every entry of `kind` after `after` that `matches` names, in the order they arrived.
    private List<Kept<T>> Held<T>(Kind<T> kind, int after, Func<Kept<T>, bool> matches)
    {
        lock (_gate)
        {
            return [.. kind.Buffers().Where(each => each.Index > after && matches(each)).OrderBy(each => each.Index)];
        }
    }

    /// <summary>
    /// Makes the calls waiting, one at a time. A listener may log, or subscribe, while it runs: what that leads to waits its turn, so every
    /// listener gets the entries in the order the store holds them.
    /// </summary>
    private void Deliver()
    {
        lock (_gate)
        {
            if (_delivering)
            {
                return;
            }

            _delivering = true;
        }

        try
        {
            while (true)
            {
                Action next;
                lock (_gate)
                {
                    if (!_deliveries.TryDequeue(out next!))
                    {
                        _delivering = false;
                        return;
                    }
                }

                next();
            }
        }
        catch
        {
            lock (_gate)
            {
                _delivering = false;
            }

            throw;
        }
    }

    // `entry` with its text and its location's URL redacted, `redact` told which it redacts.
    private static LogEntry RedactLogEntry(LogEntry entry, Func<string, AppLogField, string> redact) =>
        entry with
        {
            Text = redact(entry.Text, AppLogField.Text),
            Location = entry.Location is null
                ? null
                : entry.Location with
                {
                    Url = redact(entry.Location.Url, AppLogField.Url),
                },
        };

    // One kind the store keeps: its buffers, the subscriptions that take each new entry, and how an entry is redacted, each field in `cut` as text
    // cut short.
    private sealed class Kind<T>(Func<IEnumerable<Kept<T>>> buffers, Func<T, IReadOnlySet<AppLogField>, T> redact)
    {
        public Func<IEnumerable<Kept<T>>> Buffers { get; } = buffers;

        public Func<T, IReadOnlySet<AppLogField>, T> Redact { get; } = redact;

        public List<Action<Kept<T>>> Listeners { get; } = [];
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        public void Dispose() => unsubscribe();
    }
}

/// <summary>One line of an attempt's app log file: a console entry or an uncaught error, told apart by its kind (upstream's <c>AppLogLine</c>).</summary>
internal abstract record AppLogLine;

/// <summary>A console entry, a <c>"kind":"log"</c> line.</summary>
internal sealed record LoggedLine(LogEntry Entry) : AppLogLine;

/// <summary>An uncaught error, a <c>"kind":"error"</c> line.</summary>
internal sealed record ErroredLine(AppError Error) : AppLogLine;
