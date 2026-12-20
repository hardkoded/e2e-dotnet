// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLog;

/// <summary>
/// .NET-only: the public <see cref="E2E.Engine.AppLogRoute"/> an engine author reaches through <c>ITargetSession.AppLog</c> delegates to the session's
/// route, so it holds the same buffers and <c>traceOnly</c> behavior as upstream's <c>createAppLogRoute</c>.
/// </summary>
public sealed class EngineAppLogRouteTests
{
    private static readonly AppLogEntry Error = new(AppLogSource.Console, AppLogLevel.Error, "boom");

    [Fact]
    public void Holds_each_kind_within_its_own_quota_and_drops_its_oldest_so_chatter_never_crowds_out_an_error()
    {
        var route = new global::E2E.Engine.AppLogRoute(TimeProvider.System);
        for (var index = 0; index < 600; index++)
        {
            route.Push(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, $"tick {index}"));
        }

        for (var index = 0; index < 80; index++)
        {
            route.Navigated($"navigated to /{index}");
        }

        route.Push(Error);
        var heard = new List<global::E2E.Engine.AppEvent>();
        route.Route((appEvent, _) => heard.Add(appEvent));

        var info = heard.OfType<AppLogEvent>().Where(appEvent => appEvent.Entry.Level == AppLogLevel.Info).ToArray();
        Assert.Equal(500, info.Length);
        Assert.Equal("tick 100", info[0].Entry.Text);
        Assert.Equal(50, heard.OfType<AppNavigationEvent>().Count());
        Assert.Equal(new AppLogEvent(Error), heard[^1]);
    }

    [Fact]
    public void Marks_held_log_entries_trace_only_when_routed_without_a_sink()
    {
        var route = new global::E2E.Engine.AppLogRoute(TimeProvider.System);
        route.Route(null, traceOnly: true);
        route.Push(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "between members"));
        route.Navigated("navigated to /next");
        var events = new List<global::E2E.Engine.AppEvent>();
        route.Route((appEvent, _) => events.Add(appEvent));
        route.Push(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "during"));

        Assert.Equal(
            [
                new AppLogEvent(
                    new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "between members") { TraceOnly = true }
                ),
                new AppNavigationEvent("navigated to /next"),
                new AppLogEvent(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "during")),
            ],
            events
        );
    }
}
