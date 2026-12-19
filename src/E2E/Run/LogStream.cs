// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// <c>app.Logs</c> and <c>app.Errors</c>: the app's console entries and the errors it did not catch, as the engine reported them during one
/// attempt (upstream's <c>run/log-stream.ts</c>). Redacted when they arrive and again each time they are read: the first catches a secret of a
/// session beside this one, which that session takes back when it closes, and the second a secret the attempt learns after an entry arrived.
/// A field is cut past 65,536 characters once it is redacted on arrival, so an app that logs megabytes in a loop holds no more than the cap
/// times the entries kept.
/// </summary>
internal sealed class AppLogStore(Func<string, string> redact)
{
    /// <summary>Entries each buffer keeps, its oldest dropped first (upstream's <c>LOG_STREAM_LIMIT</c>).</summary>
    internal const int LogStreamLimit = 500;

    /// <summary>Uncaught errors kept from the first, whatever the cap drops: the ones a <c>failOnAppError</c> failure quotes (upstream's <c>FIRST_UNCAUGHT</c>).</summary>
    internal const int FirstUncaught = 3;

    private readonly Lock _gate = new();
    private readonly List<(int Index, LogEntry Value)> _errorsAndWarnings = [];
    private readonly List<(int Index, LogEntry Value)> _infoAndDebug = [];
    private readonly List<(int Index, AppError Value)> _uncaught = [];

    // How many errors nothing caught arrived, the ones the cap dropped among them.
    private int _uncaughtCount;
    private readonly List<AppError> _firstUncaught = [];
    private int _last;

    /// <summary>Keeps a <c>console</c> entry as a log and an <c>error</c> entry as an error. A <c>TraceOnly</c> entry, and any other source, are the trace's alone.</summary>
    public void Push(AppLogEntry entry, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.TraceOnly || entry.Source is not (AppLogSource.Console or AppLogSource.Error))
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
                _last++;
                Keep(
                    entry.Level is AppLogLevel.Error or AppLogLevel.Warning ? _errorsAndWarnings : _infoAndDebug,
                    (_last, kept)
                );
            }

            return;
        }

        var parts = entry.Error ?? new ErrorParts("", entry.Text, "");
        var safe = AppLogRoute.RedactErrorParts(parts, redact);
        var error = new AppError(
            at,
            AppLogRoute.CutField(safe.Name),
            AppLogRoute.CutField(safe.Message),
            AppLogRoute.CutField(safe.Stack)
        );
        lock (_gate)
        {
            _last++;
            _uncaughtCount++;
            if (_firstUncaught.Count < FirstUncaught)
            {
                _firstUncaught.Add(error);
            }

            Keep(_uncaught, (_last, error));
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
            return (_uncaughtCount, [.. _firstUncaught.Select(error => AppLogRoute.RedactErrorParts(error, redact))]);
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
            Stream(
                "app.logs",
                () => session.ReportsLogs,
                "logs",
                steps,
                after => Read(_errorsAndWarnings.Concat(_infoAndDebug), after, RedactLogEntry)
            ),
            Stream(
                "app.errors",
                () => session.ReportsErrors,
                "errors",
                steps,
                after => Read(_uncaught, after, error => AppLogRoute.RedactErrorParts(error, redact))
            )
        );
    }

    private LogStream<T> Stream<T>(
        string api,
        Func<bool> reports,
        string capability,
        StepRecorder? steps,
        Func<int, IReadOnlyList<T>> read
    )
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
                return Task.FromResult(read(after));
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

        return new LogStream<T>(Snapshot, Last, Require, 0);
    }

    // Every entry of `buffers` after `after`, in the order they arrived, each redacted with what the attempt knows by now.
    private IReadOnlyList<T> Read<T>(IEnumerable<(int Index, T Value)> buffers, int after, Func<T, T> redactEntry)
    {
        (int Index, T Value)[] kept;
        lock (_gate)
        {
            kept = [.. buffers.Where(each => each.Index > after).OrderBy(each => each.Index)];
        }

        return [.. kept.Select(each => redactEntry(each.Value))];
    }

    private LogEntry RedactLogEntry(LogEntry entry) =>
        entry with
        {
            Text = redact(entry.Text),
            Location = entry.Location is null ? null : entry.Location with { Url = redact(entry.Location.Url) },
        };

    // Keeps `value` in `buffer`, dropping its oldest past the limit. The caller holds the gate.
    private static void Keep<T>(List<(int Index, T Value)> buffer, (int Index, T Value) value)
    {
        buffer.Add(value);
        if (buffer.Count > LogStreamLimit)
        {
            buffer.RemoveAt(0);
        }
    }
}
