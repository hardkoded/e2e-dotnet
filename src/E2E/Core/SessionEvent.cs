// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// What happened outside operations, on a host or any session of it, as <see cref="PrepareOptions.OnEvent"/> hears it. Upstream's <c>SessionEvent</c>
/// (<c>engine/session.ts</c>), the engine events other than a download or a snapshot: <see cref="Notice"/>, <see cref="Console"/>,
/// <see cref="PageError"/>, <see cref="Network"/>, <see cref="System"/>, <see cref="Navigation"/>, and <see cref="Failure"/>.
/// </summary>
public abstract record SessionEvent
{
    private protected SessionEvent() { }

    /// <summary>Progress such as provisioning, downloads, and device leases. Upstream's <c>{ type: 'notice', message }</c>.</summary>
    /// <param name="Message">One line, with the host's secrets redacted.</param>
    public sealed record Notice(string Message) : SessionEvent;

    /// <summary>A line of the app's console. Upstream's <c>{ type: 'console', level, text, location?, screenId?, firstScreen?, traceOnly? }</c>.</summary>
    /// <param name="Level">How bad the line was; <see cref="AppLogLevel.Debug"/> is a <c>console.debug()</c> or <c>console.trace()</c> message.</param>
    /// <param name="Text">The whole line, with the host's secrets redacted.</param>
    /// <param name="Location">Where in the app's code it came from, with the host's secrets redacted.</param>
    /// <param name="ScreenId">The id of the screen it came from, for a window screen's logs; without it, only the app's logs hold it.</param>
    /// <param name="FirstScreen">It came from the screen <see cref="OperationContext.FirstScreen"/> names, for the test's own <c>screen</c>.</param>
    /// <param name="TraceOnly">Whether it is for the trace page alone, which <see cref="App.Logs"/> never holds.</param>
    public sealed record Console(
        AppLogLevel Level,
        string Text,
        LogLocation? Location = null,
        string? ScreenId = null,
        bool FirstScreen = false,
        bool TraceOnly = false
    ) : SessionEvent;

    /// <summary>An error nothing in the app caught. Upstream's <c>{ type: 'pageError', text, error?, screenId?, firstScreen?, traceOnly? }</c>.</summary>
    /// <param name="Text">The error, with the host's secrets redacted.</param>
    /// <param name="Error">The error's parts, with the host's secrets redacted.</param>
    /// <param name="ScreenId">See <see cref="Console.ScreenId"/>.</param>
    /// <param name="FirstScreen">See <see cref="Console.FirstScreen"/>.</param>
    /// <param name="TraceOnly">Whether it is for the trace page alone, which <see cref="App.Errors"/> never holds.</param>
    public sealed record PageError(
        string Text,
        ErrorParts? Error = null,
        string? ScreenId = null,
        bool FirstScreen = false,
        bool TraceOnly = false
    ) : SessionEvent;

    /// <summary>A request that failed, or was answered with an error status. Upstream's <c>{ type: 'network', method, url, status?, error? }</c>.</summary>
    /// <param name="Method">The request's method; empty when the engine reported the line alone.</param>
    /// <param name="Url">The request's URL, with the host's secrets redacted; empty when the engine reported the line alone, which <paramref name="Error"/> then holds.</param>
    /// <param name="Status">The status the response carried; unset when none arrived.</param>
    /// <param name="Error">Why a request with no response failed, with the host's secrets redacted.</param>
    public sealed record Network(string Method, string Url, int? Status = null, string? Error = null) : SessionEvent
    {
        /// <summary>The status line's text.</summary>
        public string? StatusText { get; init; }

        /// <summary>The browser's resource classification (<c>fetch</c>, <c>xhr</c>, <c>document</c>, ...), when the engine knows it.</summary>
        public string? ResourceType { get; init; }

        /// <summary>Elapsed milliseconds from request start to response or failure, when known.</summary>
        public long? DurationMs { get; init; }

        /// <summary>When the request started, when known.</summary>
        public DateTimeOffset? StartedAt { get; init; }

        /// <summary>The response's MIME type without parameters, when known.</summary>
        public string? ContentType { get; init; }

        /// <summary>The response's payload size in bytes, when known.</summary>
        public long? ResponseBytes { get; init; }

        /// <summary>The body of a 4xx or 5xx response of a traced attempt, with the host's secrets redacted.</summary>
        public string? ResponseBody { get; init; }
    }

    /// <summary>The system the app runs on: a crash, an OS log. Upstream's <c>{ type: 'system', level, text }</c>.</summary>
    /// <param name="Level">How bad the line was.</param>
    /// <param name="Text">The line, with the host's secrets redacted.</param>
    public sealed record System(AppLogLevel Level, string Text) : SessionEvent;

    /// <summary>Where the app went on its own, as one line: <c>navigated to /login</c>. Upstream's <c>{ type: 'navigation', line }</c>.</summary>
    /// <param name="Line">The line, with the host's secrets redacted.</param>
    public sealed record Navigation(string Line) : SessionEvent;

    /// <summary>
    /// A failure on a path no call awaited, such as a throwing route handler. The error can fail a call already in progress. Otherwise, the next call into that context fails before it reaches the engine. If the error is still pending at <see cref="Context.CloseAsync"/>, closing fails. Upstream's <c>{ type: 'error', error }</c>.
    /// </summary>
    /// <param name="Cause">The failure as a program hears it: its code, and its message with the host's secrets redacted. Its inner exception is dropped.</param>
    public sealed record Failure(Exception Cause) : SessionEvent;
}

/// <summary>What a program hears of the app: the session's app log and navigations as events, redacted. Upstream's <c>redactHeardEvent</c> (<c>engine/session-routes.ts</c>).</summary>
internal static class HeardEvents
{
    /// <summary>The event the app's own <paramref name="appEvent"/> is, as a program hears it.</summary>
    public static SessionEvent? Of(AppEvent appEvent) =>
        appEvent switch
        {
            AppEvent.Navigation navigation => new SessionEvent.Navigation(navigation.Line),
            AppEvent.HeardNetwork { Request: var request } => new SessionEvent.Network(
                request.Method,
                request.Url,
                request.Status,
                request.Error
            )
            {
                StatusText = request.StatusText,
                ResourceType = request.ResourceType,
                DurationMs = request.DurationMs,
                StartedAt = request.StartedAt,
                ContentType = request.ContentType,
                ResponseBytes = request.ResponseBytes,
                ResponseBody = request.ResponseBody,
            },
            AppEvent.Log { Entry: var entry } => entry.Source switch
            {
                AppLogSource.Console => new SessionEvent.Console(
                    entry.Level,
                    entry.Text,
                    entry.Location,
                    entry.ScreenId,
                    entry.FirstScreen,
                    entry.TraceOnly
                ),
                AppLogSource.Error => new SessionEvent.PageError(
                    entry.Text,
                    entry.Error,
                    entry.ScreenId,
                    entry.FirstScreen,
                    entry.TraceOnly
                ),
                AppLogSource.System => new SessionEvent.System(entry.Level, entry.Text),
                AppLogSource.Network => entry.Request is { } request
                    ? new SessionEvent.Network(request.Method, request.Url, request.Status, request.Error)
                    : new SessionEvent.Network("", "", Error: entry.Text),
                _ => null,
            },
            _ => null,
        };

    /// <summary><paramref name="heard"/> with every string it carries run through <paramref name="redact"/>, so no secret the app printed reaches a listener.</summary>
    public static SessionEvent Redacted(SessionEvent heard, Func<string, string> redact) =>
        heard switch
        {
            SessionEvent.Notice notice => notice with { Message = redact(notice.Message) },
            SessionEvent.Console console => console with
            {
                Text = redact(console.Text),
                Location = console.Location is null
                    ? null
                    : console.Location with
                    {
                        Url = redact(console.Location.Url),
                    },
            },
            SessionEvent.PageError pageError => pageError with
            {
                Text = redact(pageError.Text),
                Error = pageError.Error is null ? null : AppLogRoute.RedactErrorParts(pageError.Error, redact),
            },
            SessionEvent.System system => system with { Text = redact(system.Text) },
            SessionEvent.Network network => network with
            {
                Method = redact(network.Method),
                Url = redact(network.Url),
                Error = network.Error is null ? null : redact(network.Error),
                StatusText = network.StatusText is null ? null : redact(network.StatusText),
                ResourceType = network.ResourceType is null ? null : redact(network.ResourceType),
                ContentType = network.ContentType is null ? null : redact(network.ContentType),
                ResponseBody = network.ResponseBody is null ? null : redact(network.ResponseBody),
            },
            SessionEvent.Navigation navigation => navigation with { Line = redact(navigation.Line) },
            SessionEvent.Failure error => error with { Cause = RedactedError(error.Cause, redact) },
            _ => heard,
        };

    // An error's own code and its message redacted, and its cause dropped: the stack and the fields of an engine's error can quote what the app printed (upstream's redactedError).
    private static Exception RedactedError(Exception cause, Func<string, string> redact) =>
        new E2EException(
            cause is E2EException { Code: var code } ? code : EngineErrorCodes.EngineFailure,
            redact(cause.Message)
        )
        {
            Details = cause is E2EException { Details: { } details }
                ? details with
                {
                    Locator = details.Locator is null ? null : redact(details.Locator),
                    Expected = details.Expected is null ? null : redact(details.Expected),
                    Observed = details.Observed is null ? null : redact(details.Observed),
                    Role = details.Role is null ? null : redact(details.Role),
                    Name = details.Name is null ? null : redact(details.Name),
                    TestId = details.TestId is null ? null : redact(details.TestId),
                }
                : null,
        };

    /// <summary>Tells a program's listener one event; what it throws is the program's, so it never fails the session. Upstream's <c>tell</c>.</summary>
    public static void Tell(Action<SessionEvent> listener, SessionEvent heard)
    {
        try
        {
            listener(heard);
        }
#pragma warning disable CA1031 // A listener that throws is ignored.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            // Only the type is traced: the message may quote what the app printed.
            System.Diagnostics.Trace.TraceWarning("e2e: the OnEvent listener threw " + cause.GetType().Name);
        }
    }
}
