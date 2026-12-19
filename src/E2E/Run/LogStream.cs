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
/// <c>app.Logs</c> and <c>app.Errors</c>, and a window screen's: the app's console entries and the errors it did not catch, as the engine
/// reported them during one attempt (upstream's <c>run/log-stream.ts</c>). Redacted when they arrive and again each time they are read: the first
/// catches a secret of a session beside this one, which that session takes back when it closes, and the second a secret the attempt learns after
/// an entry arrived. A field is cut past 65,536 characters once it is redacted on arrival, so an app that logs megabytes in a loop holds no more
/// than the cap times the entries kept.
/// </summary>
internal sealed class AppLogStore(Func<string, string> redact)
{
    /// <summary>Entries each buffer keeps, its oldest dropped first (upstream's <c>LOG_STREAM_LIMIT</c>).</summary>
    internal const int LogStreamLimit = 500;

    private readonly Lock _gate = new();
    private readonly List<Kept<LogEntry>> _errorsAndWarnings = [];
    private readonly List<Kept<LogEntry>> _infoAndDebug = [];
    private readonly List<Kept<AppError>> _uncaught = [];
    private int _last;

    /// <summary>
    /// One entry as the store keeps it, with its place in the one sequence both kinds share and the screen it came from, as the engine said
    /// (upstream's <c>Kept</c>).
    /// </summary>
    private sealed record Kept<T>(int Index, T Value, string? ScreenId, bool FirstScreen);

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
                    new Kept<LogEntry>(_last, kept, entry.ScreenId, entry.FirstScreen)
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
            Keep(_uncaught, new Kept<AppError>(_last, error, entry.ScreenId, entry.FirstScreen));
        }
    }

    /// <summary>
    /// <c>logs</c> and <c>errors</c> of <c>app</c>, or of one window screen (upstream's <c>streams</c>): <see cref="LogViewParts.Steps"/> records
    /// each <c>snapshot</c> as a step and <see cref="LogViewParts.Session"/> says whether the engine reports them.
    /// </summary>
    public (LogStream<LogEntry> Logs, LogStream<AppError> Errors) Streams(LogViewParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        bool Matches<T>(Kept<T> kept) =>
            parts.Screen is null
            || (parts.Screen == OperationContext.FirstScreen ? kept.FirstScreen : kept.ScreenId == parts.Screen);
        return (
            Stream(
                $"{parts.Owner}.logs",
                () => parts.Session?.ReportsLogs == true,
                "logs",
                parts.Steps,
                after => Read(_errorsAndWarnings.Concat(_infoAndDebug), after, Matches, RedactLogEntry)
            ),
            Stream(
                $"{parts.Owner}.errors",
                () => parts.Session?.ReportsErrors == true,
                "errors",
                parts.Steps,
                after => Read(_uncaught, after, Matches, error => AppLogRoute.RedactErrorParts(error, redact))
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

    // Every entry of `buffers` after `after` that `matches` names, in the order they arrived, each redacted with what the attempt knows by now.
    private IReadOnlyList<T> Read<T>(
        IEnumerable<Kept<T>> buffers,
        int after,
        Func<Kept<T>, bool> matches,
        Func<T, T> redactEntry
    )
    {
        Kept<T>[] kept;
        lock (_gate)
        {
            kept = [.. buffers.Where(each => each.Index > after && matches(each)).OrderBy(each => each.Index)];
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
    private static void Keep<T>(List<Kept<T>> buffer, Kept<T> value)
    {
        buffer.Add(value);
        if (buffer.Count > LogStreamLimit)
        {
            buffer.RemoveAt(0);
        }
    }
}
