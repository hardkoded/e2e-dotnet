// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>What the app did on its own, as the session passes it on (upstream's <c>AppEvent</c>): a log line, or where it went.</summary>
internal abstract record AppEvent
{
    private AppEvent() { }

    /// <summary>A line the app logged.</summary>
    public sealed record Log(AppLogEntry Entry) : AppEvent;

    /// <summary>Where the app went.</summary>
    public sealed record Navigation(string Line) : AppEvent;

    /// <summary>A request of a traced attempt, normalized.</summary>
    public sealed record Network(AppNetworkEvent Request) : AppEvent;

    /// <summary>A request as <c>OnEvent</c> hears it; it never waits for a step recorder.</summary>
    public sealed record HeardNetwork(EngineEvent.Network Request) : AppEvent;
}

/// <summary>A request the app made, as the session passes it to the step recorder (upstream's <c>AppNetworkEvent</c>).</summary>
internal sealed record AppNetworkEvent(
    string Method,
    string Url,
    int? Status = null,
    string? StatusText = null,
    string? Error = null,
    string? ResourceType = null,
    long? DurationMs = null,
    DateTimeOffset? StartedAt = null,
    string? ContentType = null,
    long? ResponseBytes = null,
    string? ResponseBody = null,
    bool UrlCut = false
)
{
    /// <summary>Whether the request failed or got an error status (upstream's <c>isNetworkErrorOrWarning</c>).</summary>
    public bool IsErrorOrWarning => AppLogRoute.IsNetworkErrorOrWarning(Status, Error);
}

/// <summary>What one attempt keeps of the app's requests (upstream's <c>NETWORK_LOG_LIMITS</c>).</summary>
internal static class NetworkLogLimits
{
    /// <summary>Failed and error-status requests an attempt keeps as step events.</summary>
    public const int Errors = 100;

    /// <summary>Other requests an attempt keeps as step events.</summary>
    public const int Info = 150;

    /// <summary>Requests a step keeps.</summary>
    public const int PerStep = 30;

    /// <summary>Characters a kept error response body holds at most.</summary>
    public const int ErrorBodyChars = 1_024;

    /// <summary>Characters of error response bodies an attempt keeps in all.</summary>
    public const int ErrorBodyBudgetChars = 32_768;
}

/// <summary>App log entries one attempt keeps (upstream's <c>APP_LOG_LIMITS</c>): errors and warnings, and info apart, so chatter never crowds out an error.</summary>
internal static class AppLogLimits
{
    /// <summary>Errors and warnings an attempt keeps.</summary>
    public const int ErrorsAndWarnings = 200;

    /// <summary>Info lines an attempt keeps.</summary>
    public const int Info = 100;
}

/// <summary>
/// Where the engine's app log goes (upstream's <c>AppLogRoute</c> of <c>TargetSession</c>, built by <c>createAppLogRoute</c> in
/// <c>engine/session.ts</c>). The engine reports from the moment it starts, before any step records. What arrives before a sink is
/// routed waits, each kind within its own quota, so chatter before the first step never crowds out an error. The step recorder
/// enforces <see cref="AppLogLimits"/> on what it keeps; the route holds no more than both while no recorder takes its events.
/// </summary>
internal sealed partial class AppLogRoute
{
    /// <summary>Navigations held while no step recorder takes them, apart from the log lines so neither crowds out the other.</summary>
    internal const int MaxWaitingNavigations = 50;

    /// <summary>
    /// Entries of each other kind the session holds while no step recorder takes it, the launch's own, each in a buffer of its own that drops
    /// its oldest first (upstream's <c>WAITING_LIMITS</c>): uncaught errors and the two kinds of console line hold as many as <c>app.Errors</c>
    /// and <c>app.Logs</c> keep, and the other lines, such as failed requests and the engine's own <c>TraceOnly</c> lines, wait apart, so none
    /// of them push out what those read.
    /// </summary>
    internal const int MaxWaiting = 500;

    /// <summary>Characters an app log entry's text field holds at most, its cut marker included (upstream's <c>MAX_APP_LOG_FIELD_CHARS</c>).</summary>
    internal const int MaxAppLogFieldChars = 65_536;

    private enum Waiting
    {
        Errors,
        ConsoleErrorsAndWarnings,
        ConsoleInfoAndDebug,
        TraceOnly,
        Other,
        Navigation,
        NetworkErrors,
        NetworkInfo,
    }

    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private readonly List<(AppEvent Event, DateTimeOffset At, long Sequence)>[] _waiting =
    [
        .. Enumerable
            .Range(0, Enum.GetValues<Waiting>().Length)
            .Select(_ => new List<(AppEvent, DateTimeOffset, long)>()),
    ];
    private Action<AppEvent, DateTimeOffset>? _sink;
    private Action<AppEvent>? _heard;
    private readonly Lock _hearing = new();
    private bool _traceOnly;
    private long _sequence;

    public AppLogRoute(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Takes one entry from the engine. A malformed one, such as a blank line, is dropped.</summary>
    public void Push(AppLogEntry? entry)
    {
        if (
            entry is { Source: var source, Level: var level, Text: { } text }
            && Enum.IsDefined(source)
            && Enum.IsDefined(level)
            && (level != AppLogLevel.Debug || source == AppLogSource.Console)
            && !string.IsNullOrWhiteSpace(text)
        )
        {
            var whole = entry with { Text = text };
            Pass(new AppEvent.Log(CutEntry(whole)), new AppEvent.Log(whole));
        }
    }

    /// <summary>
    /// <paramref name="entry"/> with every text in it redacted, the error's parts and the request's too: the entry as the session takes it
    /// before it can wait for a step recorder (upstream's <c>redacted</c> in <c>engine/session.ts</c>).
    /// </summary>
    internal static AppLogEntry RedactEntry(AppLogEntry entry, Func<string, string> redact)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(redact);
        return entry with
        {
            Text = redact(entry.Text),
            Location = entry.Location is null ? null : entry.Location with { Url = redact(entry.Location.Url) },
            Error = entry.Error is null ? null : RedactErrorParts(entry.Error, redact),
            Request = entry.Request is null
                ? null
                : entry.Request with
                {
                    Url = redact(entry.Request.Url),
                    Error = entry.Request.Error is null ? null : redact(entry.Request.Error),
                },
        };
    }

    /// <summary>
    /// <paramref name="entry"/> with each text field cut by <see cref="CutField"/>, so a held entry is no larger than the one <c>app.Logs</c>
    /// keeps, and the fields it cut in <see cref="AppLogEntry.Cut"/> (upstream's <c>cutEntry</c>). It arrives redacted, and a field is cut after
    /// that: a secret cut first would leave its head behind.
    /// </summary>
    private static AppLogEntry CutEntry(AppLogEntry entry)
    {
        List<AppLogField> cut = [];
        string CutText(AppLogField field, string text)
        {
            var result = CutField(text);
            if (!string.Equals(result, text, StringComparison.Ordinal))
            {
                cut.Add(field);
            }

            return result;
        }

        return entry with
        {
            Text = CutText(AppLogField.Text, entry.Text),
            Location = entry.Location is null
                ? null
                : entry.Location with
                {
                    Url = CutText(AppLogField.Url, entry.Location.Url),
                },
            Error = entry.Error is null
                ? null
                : new ErrorParts(
                    CutText(AppLogField.Name, entry.Error.Name),
                    CutText(AppLogField.Message, entry.Error.Message),
                    CutText(AppLogField.Stack, entry.Error.Stack)
                ),
            Cut = cut.Count == 0 ? null : cut,
        };
    }

    /// <summary>The marker <see cref="CutField"/> ends a cut field with, as found at the end of a text (upstream's <c>CUT_MARKER</c>).</summary>
    internal static Regex CutMarker { get; } =
        new(@"…\[cut: \d+ more characters\]\z", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>
    /// <paramref name="text"/> cut to at most <see cref="MaxAppLogFieldChars"/> with a marker saying how much it left out, never inside a
    /// surrogate pair, so cutting it again leaves it as it is (upstream's <c>cutField</c>).
    /// </summary>
    internal static string CutField(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= MaxAppLogFieldChars)
        {
            return text;
        }

        // The marker for the whole length is at least as long as the one written, so the result fits.
        var end = MaxAppLogFieldChars - Marker(text.Length).Length;
        if (char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return string.Concat(text.AsSpan(0, end), Marker(text.Length - end));
    }

    private static string Marker(int count) =>
        $"…[cut: {count.ToString(System.Globalization.CultureInfo.InvariantCulture)} more characters]";

    /// <summary>
    /// An error's parts with each redacted, and its name and message also as the <c>name: message</c> header an error prints as: a secret that
    /// spans the two is found only there (upstream's <c>redactErrorParts</c>). The message is then what follows the name in the redacted header,
    /// or the whole header, with no name, when the secret took the name's end or the <c>: </c> after it.
    /// </summary>
    internal static T RedactErrorParts<T>(T error, Func<string, string> redact)
        where T : class => RedactErrorParts(error, (text, _) => redact(text));

    /// <summary>
    /// <see cref="RedactErrorParts{T}(T, Func{string, string})"/> with <paramref name="redact"/> told which part it redacts, so a caller can
    /// redact each by its own rule.
    /// </summary>
    internal static T RedactErrorParts<T>(T error, Func<string, ErrorPart, string> redact)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(redact);
        var (name, message, stack) = error switch
        {
            ErrorParts parts => (parts.Name, parts.Message, parts.Stack),
            AppError app => (app.Name, app.Message, app.Stack),
            _ => throw new ArgumentException("Not an error's parts.", nameof(error)),
        };
        var redactedName = redact(name, ErrorPart.Name);
        var redactedMessage = redact(message, ErrorPart.Message);
        var redactedStack = redact(stack, ErrorPart.Stack);
        (string, string) result = (redactedName, redactedMessage);
        if (name.Length > 0 && message.Length > 0)
        {
            var header = redact($"{name}: {message}", ErrorPart.Header);
            if (header != $"{redactedName}: {redactedMessage}")
            {
                result = header.StartsWith($"{redactedName}: ", StringComparison.Ordinal)
                    ? (redactedName, header[(redactedName.Length + 2)..])
                    : ("", header);
            }
        }

        return error switch
        {
            AppError app => (T)
                (object)(app with { Name = result.Item1, Message = result.Item2, Stack = redactedStack }),
            _ => (T)(object)new ErrorParts(result.Item1, result.Item2, redactedStack),
        };
    }

    /// <summary>
    /// The line a request an engine reported leaves in the app log, with the request itself: <c>GET /api 503 Service Unavailable</c>, or the
    /// error in place of the outcome. Upstream's <c>appLogEntry</c> (<c>engine/session-routes.ts</c>), for its <c>network</c> event.
    /// </summary>
    internal static AppLogEntry AppLogEntryOf(EngineEvent.Network network)
    {
        ArgumentNullException.ThrowIfNull(network);
        var reason = string.IsNullOrEmpty(network.StatusText) ? "" : " " + network.StatusText;
        var error = string.IsNullOrEmpty(network.Error) ? null : network.Error;
        var status = network.Status is { } code
            ? code.ToString(System.Globalization.CultureInfo.InvariantCulture) + reason
            : null;
        var outcome = string.Join(' ', new[] { status, error }.Where(part => part is not null));
        var level =
            error is not null || network.Status >= 500 ? AppLogLevel.Error
            : network.Status >= 400 ? AppLogLevel.Warning
            : AppLogLevel.Info;
        return new AppLogEntry(
            AppLogSource.Network,
            level,
            $"{network.Method} {NetworkUrlLabel(network.Url)}{(outcome.Length == 0 ? "" : " " + outcome)}",
            new AppLogRequest(network.Method, network.Url, network.Status, network.Error)
        );
    }

    /// <summary>
    /// A <c>console</c> event as an app log entry, checked once for both the app log and <c>OnEvent</c>; null when it is malformed: a level
    /// out of range, a blank line, or a location with a line or column below 1 (upstream's <c>acceptLogEvent</c> and <c>logEventEntry</c>).
    /// </summary>
    internal static AppLogEntry? ConsoleEntryOf(EngineEvent.Console console)
    {
        ArgumentNullException.ThrowIfNull(console);
        if (
            !Enum.IsDefined(console.Level)
            || string.IsNullOrWhiteSpace(console.Text)
            || (console.Location is { } location && !IsLocation(location))
            || !OriginIsValid(console.ScreenId, console.FirstScreen)
        )
        {
            return null;
        }

        return new AppLogEntry(
            AppLogSource.Console,
            console.Level,
            console.Text,
            Location: console.Location is { } place ? new LogLocation(place.Url, place.Line, place.Column) : null,
            ScreenId: console.ScreenId,
            FirstScreen: console.FirstScreen,
            TraceOnly: console.TraceOnly
        );
    }

    /// <summary>
    /// A <c>pageError</c> event as an app log entry; null when it is malformed. Its text, when the engine gave none, is its error's
    /// <c>name: message</c> and the top frame of its stack (upstream's <c>errorLine</c>).
    /// </summary>
    internal static AppLogEntry? PageErrorEntryOf(EngineEvent.PageError pageError)
    {
        ArgumentNullException.ThrowIfNull(pageError);
        var text =
            !string.IsNullOrWhiteSpace(pageError.Text) ? pageError.Text
            : pageError.Text is null && pageError.Error is { } parts ? ErrorLine(parts)
            : null;
        return text is null || !OriginIsValid(pageError.ScreenId, pageError.FirstScreen)
            ? null
            : new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                text,
                Error: pageError.Error is { } error
                    ? new ErrorParts(error.Name ?? "", error.Message ?? "", error.Stack ?? "")
                    : null,
                ScreenId: pageError.ScreenId,
                FirstScreen: pageError.FirstScreen,
                TraceOnly: pageError.TraceOnly
            );
    }

    /// <summary>
    /// Whether the origin of a <c>console</c> or <c>pageError</c> event is well formed (upstream's <c>originOf</c>): a
    /// <paramref name="screenId"/> that is empty, or the id core keeps for the first screen, drops the event; so does a
    /// <paramref name="firstScreen"/> with no screen id.
    /// </summary>
    private static bool OriginIsValid(string? screenId, bool firstScreen) =>
        (screenId is null || (screenId.Length > 0 && screenId != OperationContext.FirstScreen))
        && (!firstScreen || screenId is not null);

    private static bool IsLocation(LogLocation location) =>
        location.Url is not null && location.Line is null or >= 1 && location.Column is null or >= 1;

    /// <summary>An error's <c>name: message</c> and the top frame of its stack, as one line (upstream's <c>errorLine</c>).</summary>
    internal static string ErrorLine(ErrorParts error)
    {
        var head = string.Join(": ", new[] { error.Name, error.Message }.Where(each => !string.IsNullOrEmpty(each)));
        if (head.Length == 0)
        {
            head = "Uncaught error";
        }

        var top = (error.Stack ?? "")
            .Split('\n')
            .Select(frame => frame.Trim())
            .FirstOrDefault(frame => frame.StartsWith("at ", StringComparison.Ordinal));
        return top is null ? head : head + " " + top;
    }

    /// <summary>
    /// Takes one request the engine reported, already redacted: <c>OnEvent</c> hears it as it is. A <paramref name="traced"/> attempt keeps it
    /// as a structured network event, any other as an app log line, which the engine's error statuses and failures alone make.
    /// </summary>
    public void Network(EngineEvent.Network network, bool traced)
    {
        ArgumentNullException.ThrowIfNull(network);
        Hear(new AppEvent.HeardNetwork(network));
        if (traced)
        {
            if (NormalizeNetworkEvent(network) is { } normalized)
            {
                Network(normalized);
            }

            return;
        }

        var entry = AppLogEntryOf(network);
        if (!string.IsNullOrWhiteSpace(entry.Text))
        {
            Pass(new AppEvent.Log(CutEntry(entry)), hear: false);
        }
    }

    /// <summary>Whether a request failed or got an error status (upstream's <c>isNetworkErrorOrWarning</c>).</summary>
    internal static bool IsNetworkErrorOrWarning(int? status, string? error) => error is not null || status >= 400;

    /// <summary>Takes one structured request for the step recorder; one with a blank method or URL is dropped (upstream's <c>network</c>).</summary>
    public void Network(AppNetworkEvent network)
    {
        ArgumentNullException.ThrowIfNull(network);
        if (!string.IsNullOrWhiteSpace(network.Method) && !string.IsNullOrWhiteSpace(network.Url))
        {
            Pass(new AppEvent.Network(network), hear: false);
        }
    }

    /// <summary>
    /// <paramref name="url"/> with no credentials, query, or fragment, or empty when nothing of it can be shown safely
    /// (upstream's <c>networkUrlLabel</c>).
    /// </summary>
    internal static string NetworkUrlLabel(string? url)
    {
        var trimmed = url?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return "";
        }

        var labeled = Urls.NavigationLabel(trimmed);
        if (labeled.Length > 0)
        {
            return labeled;
        }

        // The shared labeler declined the input: a first segment with userinfo is never shown.
        if (Urls.FirstSegmentHasUserinfo(trimmed))
        {
            return "";
        }

        var end = trimmed.AsSpan().IndexOfAny('?', '#');
        var withoutQuery = end < 0 ? trimmed : trimmed[..end];
        if (SlashUserinfo().IsMatch(withoutQuery))
        {
            return "";
        }

        var scheme = AuthorityScheme().Match(withoutQuery);
        var authorityStart =
            scheme.Success ? scheme.Length
            : withoutQuery.Length >= 2 && withoutQuery[0] is '/' or '\\' && withoutQuery[1] is '/' or '\\' ? 2
            : -1;
        if (authorityStart >= 0)
        {
            var separator = withoutQuery.AsSpan(authorityStart).IndexOfAny('/', '\\');
            var authorityEnd = separator < 0 ? withoutQuery.Length : authorityStart + separator;
            var at = authorityEnd > 0 ? withoutQuery.LastIndexOf('@', authorityEnd - 1) : -1;
            if (at >= authorityStart)
            {
                return string.Concat(withoutQuery.AsSpan(0, authorityStart), withoutQuery.AsSpan(at + 1));
            }
        }

        return withoutQuery;
    }

    /// <summary>
    /// <paramref name="network"/> as the step recorder takes it, or null when its method or URL is blank (upstream's
    /// <c>normalizeNetworkEvent</c>). Only an error response keeps its body.
    /// </summary>
    internal static AppNetworkEvent? NormalizeNetworkEvent(EngineEvent.Network network)
    {
        ArgumentNullException.ThrowIfNull(network);
        static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        static long? NonNegative(long? value) => value >= 0 ? value : null;

        var method = NonEmpty(network.Method);
        var url = NonEmpty(NetworkUrlLabel(network.Url));
        if (method is null || url is null)
        {
            return null;
        }

        var status = network.Status >= 0 ? network.Status : null;
        return new AppNetworkEvent(
            method,
            url,
            status,
            NonEmpty(network.StatusText),
            NonEmpty(network.Error),
            NonEmpty(network.ResourceType),
            NonNegative(network.DurationMs),
            network.StartedAt,
            NonEmpty(network.ContentType),
            NonNegative(network.ResponseBytes),
            status >= 400 && !string.IsNullOrEmpty(network.ResponseBody) ? network.ResponseBody : null,
            url != network.Url.Trim()
        );
    }

    /// <summary><paramref name="network"/> with every text in it redacted (upstream's <c>redactHeardEvent</c>).</summary>
    internal static EngineEvent.Network RedactNetwork(EngineEvent.Network network, Func<string, string> redact)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(redact);
        string? Text(string? value) => value is null ? null : redact(value);
        return network with
        {
            Method = redact(network.Method),
            Url = redact(network.Url),
            StatusText = Text(network.StatusText),
            Error = Text(network.Error),
            ResourceType = Text(network.ResourceType),
            ContentType = Text(network.ContentType),
            ResponseBody = Text(network.ResponseBody),
        };
    }

    [GeneratedRegex(@"^[/\\][^/?#\\]*:[^/?#\\]*@", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SlashUserinfo();

    [GeneratedRegex(
        @"^[a-zA-Z][a-zA-Z0-9+.-]*:[/\\]{2}",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex AuthorityScheme();

    /// <summary>Takes one line saying where the app went; a blank one is dropped.</summary>
    public void Navigated(string? line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            Pass(new AppEvent.Navigation(line));
        }
    }

    /// <summary>
    /// A program's own ear on the route (<c>launch({ onEvent })</c>): it hears each event as it arrives, besides the sink and whether or not one is
    /// routed, one at a time. What it throws is ignored. Set before the engine starts; null hears nothing.
    /// </summary>
    public Action<AppEvent>? Heard
    {
        set => Volatile.Write(ref _heard, value);
    }

    /// <summary>
    /// Sends everything from now on, and everything still waiting, to <paramref name="sink"/>; null holds it again. With
    /// <paramref name="traceOnly"/>, each log entry held from now on is the trace's alone, as what a serial group's session logs between
    /// members is.
    /// </summary>
    public void Route(Action<AppEvent, DateTimeOffset>? sink, bool traceOnly = false)
    {
        lock (_gate)
        {
            _sink = sink;
            _traceOnly = sink is null && traceOnly;
            if (sink is null)
            {
                return;
            }

            var held = _waiting.SelectMany(each => each).OrderBy(each => each.Sequence).ToArray();
            foreach (var each in _waiting)
            {
                each.Clear();
            }

            foreach (var (waiting, at, _) in held)
            {
                Deliver(sink, waiting, at);
            }
        }
    }

    private void Pass(AppEvent appEvent, AppEvent? heard = null, bool hear = true)
    {
        if (hear)
        {
            Hear(heard ?? appEvent);
        }

        lock (_gate)
        {
            var at = _clock.GetUtcNow();
            if (_sink is { } sink)
            {
                Deliver(sink, appEvent, at);
                return;
            }

            var kind = appEvent switch
            {
                AppEvent.Navigation => Waiting.Navigation,
                AppEvent.Network { Request.IsErrorOrWarning: true } => Waiting.NetworkErrors,
                AppEvent.Network => Waiting.NetworkInfo,
                AppEvent.Log { Entry.TraceOnly: true } => Waiting.TraceOnly,
                AppEvent.Log { Entry.Source: AppLogSource.Error } => Waiting.Errors,
                AppEvent.Log { Entry.Source: not AppLogSource.Console } => Waiting.Other,
                AppEvent.Log { Entry.Level: AppLogLevel.Info or AppLogLevel.Debug } => Waiting.ConsoleInfoAndDebug,
                _ => Waiting.ConsoleErrorsAndWarnings,
            };
            var held = _waiting[(int)kind];
            var limit = kind switch
            {
                Waiting.Navigation => MaxWaitingNavigations,
                Waiting.NetworkErrors => AppLogLimits.ErrorsAndWarnings,
                Waiting.NetworkInfo => NetworkLogLimits.Info,
                _ => MaxWaiting,
            };
            // A burst of requests keeps its first ones: the step that started them is the one to tell.
            if (appEvent is AppEvent.Network && held.Count >= limit)
            {
                return;
            }

            _sequence++;
            held.Add(
                (
                    _traceOnly && appEvent is AppEvent.Log { Entry: var entry }
                        ? new AppEvent.Log(entry with { TraceOnly = true })
                        : appEvent,
                    at,
                    _sequence
                )
            );
            if (held.Count > limit)
            {
                held.RemoveAt(0);
            }
        }
    }

    // A listener is a reader too: one that throws never fails what the engine was doing.
    private void Hear(AppEvent appEvent)
    {
        if (Volatile.Read(ref _heard) is not { } heard)
        {
            return;
        }

        try
        {
            // One event at a time and in the order they came, as a program's listener reads them: the engine reports from several threads.
            lock (_hearing)
            {
                heard(appEvent);
            }
        }
        catch (Exception cause)
        {
            // Ignored, as the program's: only the type is traced, since the message may quote what the app printed.
            System.Diagnostics.Trace.TraceWarning("e2e: the OnEvent listener threw " + cause.GetType().Name);
        }
    }

    // The recorder is a reader: a sink that throws never fails what the engine was doing.
    [SlopwatchSuppress("SW003", "A sink that throws never fails what the engine was doing")]
    private static void Deliver(Action<AppEvent, DateTimeOffset> sink, AppEvent appEvent, DateTimeOffset at)
    {
        try
        {
            sink(appEvent, at);
        }
        catch (Exception)
        {
            // Dropped.
        }
    }
}

/// <summary>The part of an error a redaction is told it redacts: its name, message, stack, or the <c>name: message</c> header.</summary>
internal enum ErrorPart
{
    Name,
    Message,
    Stack,
    Header,
}
