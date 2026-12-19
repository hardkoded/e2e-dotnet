// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// One line of what the app did on its own, as an engine reports it to <see cref="EngineStartOptions.AppLog"/> (upstream's
/// <c>AppLogEntry</c>): console output, an exception nothing caught, a failed request. The harness redacts and bounds it.
/// </summary>
/// <param name="Source">Where the line came from.</param>
/// <param name="Level">How bad it was.</param>
/// <param name="Text">The line. A blank one is dropped.</param>
/// <param name="Request">The request a <see cref="AppLogSource.Network"/> line is about, when the engine knows it; <c>launch</c>'s <c>OnEvent</c> hears it as a <see cref="SessionEvent.Network"/>.</param>
/// <param name="Location">Where in the app's code a <see cref="AppLogSource.Console"/> entry came from.</param>
/// <param name="Error">The parts of an <see cref="AppLogSource.Error"/> entry, which <see cref="App.Errors"/> returns.</param>
/// <param name="ScreenId">The id of the screen it came from, for a window screen's <c>Logs</c> and <c>Errors</c>; without it, the app's views hold it alone.</param>
/// <param name="FirstScreen">It came from the screen <see cref="OperationContext.FirstScreen"/> names, for the test's own <c>screen</c>; set beside <paramref name="ScreenId"/>. Provisional: it may change in a later release.</param>
/// <param name="TraceOnly">For the trace page alone: <see cref="App.Logs"/> and <see cref="App.Errors"/> never hold it.</param>
/// <param name="Cut">The fields the session's app log route cut at their limit. The app's text can end in what looks like a cut marker, so only this says a field was cut.</param>
public sealed record AppLogEntry(
    AppLogSource Source,
    AppLogLevel Level,
    string Text,
    AppLogRequest? Request = null,
    LogLocation? Location = null,
    ErrorParts? Error = null,
    string? ScreenId = null,
    bool FirstScreen = false,
    bool TraceOnly = false,
    IReadOnlyList<AppLogField>? Cut = null
);

/// <summary>A text field of an app log entry that can be cut at its limit (upstream's <c>AppLogField</c>).</summary>
public enum AppLogField
{
    /// <summary>A console entry's text.</summary>
    Text,

    /// <summary>A console entry's location URL.</summary>
    Url,

    /// <summary>An error's name.</summary>
    Name,

    /// <summary>An error's message.</summary>
    Message,

    /// <summary>An error's stack.</summary>
    Stack,
}

/// <summary>The parts of an error nothing in the app caught: upstream's inline <c>{ name, message, stack }</c> of a <c>pageError</c> event.</summary>
/// <param name="Name">The error's name, such as <c>TypeError</c>; empty when the engine reports none.</param>
/// <param name="Message">The error's message.</param>
/// <param name="Stack">The stack as the app's runtime printed it; empty when the engine reports none.</param>
public sealed record ErrorParts(string Name, string Message, string Stack);

/// <summary>A request that failed or got an error status: the fields of upstream's <c>network</c> engine event.</summary>
/// <param name="Method">The request's method.</param>
/// <param name="Url">The request's URL.</param>
/// <param name="Status">The status the response carried; unset for a request that failed with no response.</param>
/// <param name="Error">Why a request with no response failed.</param>
public sealed record AppLogRequest(string Method, string Url, int? Status = null, string? Error = null);
