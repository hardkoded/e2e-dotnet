// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// <c>app.Logs</c> and <c>app.Errors</c>: the app's console entries and the errors it did not catch, as the engine reported them during one
/// attempt (upstream's <c>run/log-stream.ts</c>). Redacted when they arrive and again each time they are read or delivered: the first catches a secret of a
/// session beside this one, which that session takes back when it closes, and the second a secret the attempt learns after an entry arrived.
/// A field is cut past 65,536 characters once it is redacted on arrival, so an app that logs megabytes in a loop holds no more than the cap
/// times the entries kept.
/// </summary>
internal sealed class AppLogStore
{
    /// <summary>Entries each buffer keeps, its oldest dropped first (upstream's <c>LOG_STREAM_LIMIT</c>).</summary>
    internal const int LogStreamLimit = 500;

    /// <summary>Uncaught errors kept from the first, whatever the cap drops: the ones a <c>failOnAppError</c> failure quotes (upstream's <c>FIRST_UNCAUGHT</c>).</summary>
    internal const int FirstUncaught = 3;

    private readonly Func<string, string> _redact;
    private readonly Lock _gate = new();
    private readonly List<(int Index, LogEntry Value)> _errorsAndWarnings = [];
    private readonly List<(int Index, LogEntry Value)> _infoAndDebug = [];
    private readonly List<(int Index, AppError Value)> _uncaught = [];

    // How many errors nothing caught arrived, the ones the cap dropped among them.
    private int _uncaughtCount;
    private readonly List<AppError> _firstUncaught = [];
    private readonly Kind<LogEntry> _logs;
    private readonly Kind<AppError> _errors;

    // What ends each subscription once the attempt's entries end (upstream's `ended`, an AbortController).
    private readonly HashSet<Action> _ends = [];

    // Calls to listeners not made yet, in the order the entries came, and whether they are being made now.
    private readonly Queue<Action> _deliveries = new();

    // The replays `Subscribe` started and has not finished, for `SettleAsync`.
    private readonly List<Task> _replays = [];
    private ManualResetEventSlim? _replayGate;
    private volatile bool _ended;
    private bool _delivering;
    private int _last;

    /// <summary><paramref name="redact"/> replaces the secrets the attempt knows: when an entry arrives, and again each time it is read or delivered.</summary>
    public AppLogStore(Func<string, string> redact)
    {
        _redact = redact;
        _logs = new Kind<LogEntry>(() => _errorsAndWarnings.Concat(_infoAndDebug), RedactLogEntry);
        _errors = new Kind<AppError>(() => _uncaught, error => AppLogRoute.RedactErrorParts(error, _redact));
    }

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
        if (entry.Source == AppLogSource.Console)
        {
            var redacted = RedactLogEntry(new LogEntry(at, entry.Level, entry.Text, entry.Location));
            var kept = redacted with
            {
                Text = AppLogRoute.CutField(redacted.Text),
                Location = redacted.Location is null
                    ? null
                    : redacted.Location with
                    {
                        Url = AppLogRoute.CutField(redacted.Location.Url),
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
                    (_last, kept)
                );
            }

            Deliver();
            return;
        }

        var parts = entry.Error ?? new ErrorParts("", entry.Text, "");
        var safe = AppLogRoute.RedactErrorParts(parts, _redact);
        var error = new AppError(
            at,
            AppLogRoute.CutField(safe.Name),
            AppLogRoute.CutField(safe.Message),
            AppLogRoute.CutField(safe.Stack)
        );
        lock (_gate)
        {
            if (_ended)
            {
                return;
            }

            _last++;
            _uncaughtCount++;
            if (_firstUncaught.Count < FirstUncaught)
            {
                _firstUncaught.Add(error);
            }

            Keep(_errors, _uncaught, (_last, error));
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
            return (_uncaughtCount, [.. _firstUncaught.Select(error => AppLogRoute.RedactErrorParts(error, _redact))]);
        }
    }

    /// <summary>Forgets the uncaught errors counted so far, for a serial group member that checks its own (upstream's per-member store).</summary>
    internal void ResetUncaught()
    {
        lock (_gate)
        {
            _uncaughtCount = 0;
            _firstUncaught.Clear();
        }
    }

    /// <summary>
    /// <c>app.Logs</c> and <c>app.Errors</c> (upstream's <c>streams</c>). <paramref name="steps"/> records each snapshot as a step;
    /// <paramref name="session"/> says whether the engine reports them.
    /// </summary>
    public (LogStream<LogEntry> Logs, LogStream<AppError> Errors) Streams(StepRecorder? steps, ITargetSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return (
            Stream("app.logs", () => session.ReportsLogs, "logs", steps, _logs),
            Stream("app.errors", () => session.ReportsErrors, "errors", steps, _errors)
        );
    }

    /// <summary>Waits for each <c>Subscribe</c> made so far to replay what its view held, which it does once it has returned. A test seam, as upstream's <c>settle</c>.</summary>
    internal Task SettleAsync()
    {
        Task[] replays;
        lock (_gate)
        {
            replays = [.. _replays];
        }

        return Task.WhenAll(replays);
    }

    /// <summary>Holds each replay <c>Subscribe</c> starts from now on until <paramref name="gate"/> is set, so a test can report an entry before the replay, as upstream's microtask lets it. A test seam.</summary>
    internal void HoldReplays(ManualResetEventSlim gate) => _replayGate = gate;

    // Keeps `value` in `buffer`, dropping its oldest past the limit, and hands it to each subscription of `kind`. The caller holds the gate.
    private void Keep<T>(Kind<T> kind, List<(int Index, T Value)> buffer, (int Index, T Value) value)
    {
        buffer.Add(value);
        if (buffer.Count > LogStreamLimit)
        {
            buffer.RemoveAt(0);
        }

        // A copy: a listener that subscribes again has had this entry from its replay already.
        foreach (var call in kind.Listeners.ToArray())
        {
            _deliveries.Enqueue(() => call(value));
        }
    }

    private LogStream<T> Stream<T>(string api, Func<bool> reports, string capability, StepRecorder? steps, Kind<T> kind)
    {
        void Require()
        {
            if (!reports())
            {
                throw new ConfigurationException(
                    EngineErrorCodes.UnsupportedCapability,
                    $"{api} needs an engine that declares {capability}, and the engine of this target does not"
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
                    .. Held(kind, after).Select(each => kind.Redact(each.Value)),
                ]);
            }

            return steps is null ? Body() : steps.RunAsync(StepKind.Resource, api + ".snapshot", "", Body);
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
            List<(int Index, T Value)> initial;
            var early = new List<(int Index, T Value)>();
            CancellationTokenRegistration registration = default;
            Action<(int Index, T Value)> call = null!;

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

                if (!Volatile.Read(ref active) || signal.IsCancellationRequested || kept.Index <= had)
                {
                    return;
                }

                had = kept.Index;
                Notify(listener, kind.Redact, kept.Value);
            };

            lock (_gate)
            {
                initial = Held(kind, after);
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

            // Replayed once `Subscribe` has returned, so a listener may dispose what it returned from the start.
            var held = _replayGate;
            var started = new TaskCompletionSource();
            lock (_gate)
            {
                _replays.Add(started.Task);
            }

            _ = Task.Run(() =>
            {
                try
                {
                    held?.Wait();
                    lock (_gate)
                    {
                        _deliveries.Enqueue(() =>
                        {
                            replaying = true;
                            var entries = initial.Concat(early).ToArray();
                            initial.Clear();
                            early.Clear();
                            foreach (var kept in entries)
                            {
                                call(kept);
                            }
                        });
                    }

                    Deliver();
                }
                finally
                {
                    lock (_gate)
                    {
                        _replays.Remove(started.Task);
                    }

                    started.SetResult();
                }
            });

            return new Subscription(Unsubscribe);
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

    // Every entry of `kind` after `after`, in the order they arrived.
    private List<(int Index, T Value)> Held<T>(Kind<T> kind, int after)
    {
        lock (_gate)
        {
            return [.. kind.Buffers().Where(each => each.Index > after).OrderBy(each => each.Index)];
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

    private LogEntry RedactLogEntry(LogEntry entry) =>
        entry with
        {
            Text = _redact(entry.Text),
            Location = entry.Location is null ? null : entry.Location with { Url = _redact(entry.Location.Url) },
        };

    // One kind the store keeps: its buffers, the subscriptions that take each new entry, and how an entry is redacted.
    private sealed class Kind<T>(Func<IEnumerable<(int Index, T Value)>> buffers, Func<T, T> redact)
    {
        public Func<IEnumerable<(int Index, T Value)>> Buffers { get; } = buffers;

        public Func<T, T> Redact { get; } = redact;

        public List<Action<(int Index, T Value)>> Listeners { get; } = [];
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        public void Dispose() => unsubscribe();
    }
}
