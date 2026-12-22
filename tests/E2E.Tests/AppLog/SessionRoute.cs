// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLog;

/// <summary>
/// .NET-only: upstream's <c>openEngineSession</c> (<c>tests/helpers/engine-session.ts</c>) for the app log, wired as <see cref="E2ESession"/>
/// wires the engine's events to the session's <see cref="AppLogRoute"/> and to <c>OnEvent</c>.
/// </summary>
internal sealed record SessionRoute(AppLogRoute Route, List<SessionEvent> Heard, Action<EngineEvent> Emit)
{
    public static SessionRoute Open(Func<string, string>? redact = null, bool traced = false)
    {
        redact ??= text => text;
        var route = new AppLogRoute();
        var heard = new List<SessionEvent>();
        route.Heard = appEvent =>
        {
            if (HeardEvents.Of(appEvent) is { } told)
            {
                heard.Add(HeardEvents.Redacted(told, redact));
            }
        };
        var sinks = new EngineAttemptSinks
        {
            AppLog = entry => route.Push(AppLogRoute.RedactEntry(entry, redact)),
            Navigation = route.Navigated,
            Network = (request, keep) => route.Network(AppLogRoute.RedactNetwork(request, redact), keep),
            Environment = _ => { },
            Ledger = [],
        };
        var opening = new AttemptOpening
        {
            AttemptId = "attempt",
            ArtifactsDir = Path.GetTempPath(),
            Start = new EngineStartOptions(),
            Sinks = sinks,
            ResolveSecret = (_, _, _) => Task.FromResult(""),
        };
        return new SessionRoute(route, heard, EngineSessions.Route(sinks, opening, traced));
    }
}
