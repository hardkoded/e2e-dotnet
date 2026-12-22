// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// One thing the app or the engine did on its own, reported through <see cref="EngineOpenOptions.OnEvent"/>: a notice, a console line, a page
/// error, a failed request, a system line, a navigation, a download, a trace snapshot, or a failure no step awaited. Upstream's
/// <c>EngineEvent</c> (<c>engine/index.ts</c>).
/// </summary>
public abstract record EngineEvent
{
    private protected EngineEvent() { }

    /// <summary>One line of progress, the one event <c>doctor</c>, <c>prepare</c> and <c>start</c> report. Upstream's <c>EngineNoticeEvent</c>.</summary>
    /// <param name="Message">One line. Keep secrets out of it.</param>
    public sealed record Notice(string Message) : EngineEvent;

    /// <summary>
    /// A line of the app's console. It is what <see cref="App.Logs"/> and <see cref="WindowScreen.Logs"/> read on a handle that declares
    /// <see cref="EngineCapabilities.Logs"/>, unless it is <paramref name="TraceOnly"/>. A malformed one is dropped whole. Upstream's <c>{ type: 'console' }</c>.
    /// </summary>
    /// <param name="Level"><see cref="AppLogLevel.Debug"/> reaches <see cref="App.Logs"/> only: the trace page leaves it out.</param>
    /// <param name="Text">The whole line, such as <c>TypeError: x is undefined</c>. The trace clips it; <see cref="App.Logs"/> cuts it past 65,536 characters.</param>
    /// <param name="Location">Where in the app's code it came from.</param>
    /// <param name="ScreenId">The id of the screen it came from, for <see cref="WindowScreen.Logs"/>; without it, only <see cref="App.Logs"/> holds it. An event that uses <see cref="OperationContext.FirstScreen"/> here is dropped.</param>
    /// <param name="FirstScreen">It came from the screen <see cref="OperationContext.FirstScreen"/> names, for the test's own <c>screen</c>. Set it beside <see cref="ScreenId"/> on every event of that screen; without <see cref="ScreenId"/>, the event is dropped. Provisional: it may change in a later release.</param>
    /// <param name="TraceOnly">It is for the trace page alone, such as a notice of the engine's own: <see cref="App.Logs"/> never holds it.</param>
    public sealed record Console(
        AppLogLevel Level,
        string Text,
        LogLocation? Location = null,
        string? ScreenId = null,
        bool FirstScreen = false,
        bool TraceOnly = false
    ) : EngineEvent;

    /// <summary>
    /// An error nothing in the app caught. It is what <see cref="App.Errors"/> and <see cref="WindowScreen.Errors"/> read on a handle that
    /// declares <see cref="EngineCapabilities.Errors"/>, unless it is <paramref name="TraceOnly"/>. A malformed one is dropped whole. Upstream's <c>{ type: 'pageError' }</c>.
    /// </summary>
    /// <param name="Text">One line for the trace. With <paramref name="Error"/>, it may be left out: the trace then shows the error's <c>name: message</c> and the top frame of its stack.</param>
    /// <param name="Error">The error's parts, which <see cref="App.Errors"/> returns; without them its message is <paramref name="Text"/>, and its name and stack are empty.</param>
    /// <param name="ScreenId">See <see cref="Console.ScreenId"/>.</param>
    /// <param name="FirstScreen">See <see cref="Console.FirstScreen"/>.</param>
    /// <param name="TraceOnly">It is for the trace page alone: <see cref="App.Errors"/> never holds it.</param>
    public sealed record PageError(
        string? Text = null,
        ErrorParts? Error = null,
        string? ScreenId = null,
        bool FirstScreen = false,
        bool TraceOnly = false
    ) : EngineEvent;

    /// <summary>A network request observed on the handle: a failure, an error status, or, when the attempt is traced, a completed API or document request.</summary>
    /// <param name="Method">The request's method.</param>
    /// <param name="Url">The request's URL.</param>
    /// <param name="Status">The status the response carried; unset when none arrived.</param>
    /// <param name="StatusText">The status line's text.</param>
    /// <param name="Error">Why a request with no response failed.</param>
    public sealed record Network(
        string Method,
        string Url,
        int? Status = null,
        string? StatusText = null,
        string? Error = null
    ) : EngineEvent
    {
        /// <summary>The browser's resource classification (<c>fetch</c>, <c>xhr</c>, <c>document</c>, ...), when the engine knows it.</summary>
        public string? ResourceType { get; init; }

        /// <summary>Elapsed milliseconds from request start to response or failure, when known.</summary>
        public long? DurationMs { get; init; }

        /// <summary>When the request started, for ordering and step attribution.</summary>
        public DateTimeOffset? StartedAt { get; init; }

        /// <summary>The response's MIME type without parameters, such as <c>application/json</c>, when known.</summary>
        public string? ContentType { get; init; }

        /// <summary>The response's payload size in bytes, when known.</summary>
        public long? ResponseBytes { get; init; }

        /// <summary>
        /// The raw body text of a 4xx or 5xx response, only set when the attempt is traced. The harness keeps it only when
        /// <see cref="Status"/> is 400 or more, and redacts it before it cuts it.
        /// </summary>
        public string? ResponseBody { get; init; }
    }

    /// <summary>The system the app runs on: a crash, an OS log. Upstream's <c>{ type: 'system' }</c>.</summary>
    /// <param name="Level">How bad the line was.</param>
    /// <param name="Text">The line.</param>
    public sealed record System(AppLogLevel Level, string Text) : EngineEvent;

    /// <summary>Where the app went on its own, as one line: <c>navigated to /login</c>. Upstream's <c>{ type: 'navigation' }</c>.</summary>
    /// <param name="Line">The line.</param>
    public sealed record Navigation(string Line) : EngineEvent;

    /// <summary>
    /// A file the app downloaded. Core writes it into the attempt's folder, a text file redacted first. Keep a file-backed blob (see
    /// <see cref="Blob.OpenAsBlob"/>) until the handle is disposed. Upstream's <c>{ type: 'download' }</c>.
    /// </summary>
    /// <param name="Data">The downloaded file.</param>
    /// <param name="SuggestedFilename">The name the app suggested; core keeps only its extension, and only a known one.</param>
    public sealed record Download(Blob Data, string? SuggestedFilename = null) : EngineEvent;

    /// <summary>
    /// A screen for the trace: what a locate matched against, or one read right after an action. Never an observation: its refs are not valid
    /// for <c>Perform</c>. Only emitted when <see cref="EngineOpenOptions.Traced"/> was set. Upstream's <c>{ type: 'snapshot' }</c>.
    /// </summary>
    /// <param name="Screen">The screen. Upstream's <c>snapshot</c>.</param>
    public sealed record Snapshot(EngineSnapshot Screen) : EngineEvent;

    /// <summary>
    /// A failure on a path no step awaited (a throwing route or dialog handler, an unhandled native dialog). The attempt fails with the first
    /// one, as a step would; an error already classified keeps its code. Upstream's <c>{ type: 'error' }</c>.
    /// </summary>
    /// <param name="Cause">The failure.</param>
    public sealed record Failure(Exception Cause) : EngineEvent;
}
