// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi;

/// <summary>
/// What a handle reports as it runs: the lines of its app log, the screen an action left, and a failure no step awaited. Upstream's
/// <c>EngineEvent</c> (<c>engine/index.ts</c>), which the surface hands to <c>EngineOpenOptions.onEvent</c>. .NET-only placement: the port's
/// contract has no event channel yet (#3285), so this package declares the shapes it reports, and the engine maps them onto the sinks of the
/// attempt (<see cref="EngineStartOptions.AppLog"/>, <see cref="EngineStartOptions.Navigation"/>, <see cref="EngineStartOptions.Screen"/>).
/// </summary>
internal abstract record EngineEvent
{
    /// <summary>One line of progress. Upstream's <c>{ type: 'notice' }</c>.</summary>
    public sealed record Notice(string Message) : EngineEvent;

    /// <summary>A console line of the page. Upstream's <c>{ type: 'console' }</c>.</summary>
    public sealed record ConsoleLine(string Level, string Text) : EngineEvent;

    /// <summary>An error nothing in the page caught. Upstream's <c>{ type: 'pageError' }</c>.</summary>
    public sealed record PageError(string Text) : EngineEvent;

    /// <summary>Where the app went on its own. Upstream's <c>{ type: 'navigation' }</c>.</summary>
    public sealed record Navigation(string Line) : EngineEvent;

    /// <summary>A request that failed or was answered with an error status. Upstream's <c>{ type: 'network' }</c>.</summary>
    public sealed record NetworkFailure(string Method, string Url, int? Status = null, string? Error = null)
        : EngineEvent;

    /// <summary>A fact about the browser itself. Upstream's <c>{ type: 'system' }</c>.</summary>
    public sealed record SystemLine(string Level, string Text) : EngineEvent;

    /// <summary>The screen an action left, for the trace. Upstream's <c>{ type: 'snapshot' }</c>.</summary>
    public sealed record Snapshot(EngineSnapshot Screen) : EngineEvent;

    /// <summary>A failure no step awaited. Upstream's <c>{ type: 'error' }</c>.</summary>
    public sealed record Failure(Exception Cause) : EngineEvent;
}

/// <summary>
/// What a surface is opened with. Upstream's <c>EngineOpenOptions</c> (<c>engine/index.ts</c>), whose <c>onEvent</c> the port's
/// <see cref="EngineOpenOptions"/> has not got (#3285). .NET-only name.
/// </summary>
/// <param name="Signal">Aborts with the attempt, and when the open exceeds the launch timeout. Upstream's <c>signal</c>.</param>
/// <param name="OnEvent">Takes what the handle reports. Upstream's <c>onEvent</c>.</param>
/// <param name="Traced">The handle keeps a trace: it may report <see cref="EngineEvent.Snapshot"/>. Upstream's <c>traced</c>.</param>
/// <param name="BasicAuth">Resolved HTTP Basic credentials, which a <c>bidi()</c> target cannot send yet. Upstream's <c>basicAuth</c>.</param>
internal sealed record SurfaceOpenOptions(
    CancellationToken Signal,
    Action<EngineEvent>? OnEvent = null,
    bool Traced = false,
    EngineBasicAuth? BasicAuth = null
);
