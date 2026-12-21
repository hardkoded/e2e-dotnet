// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>Upstream's <c>describe('watch')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>).</summary>
public sealed class WatchTests
{
    [Fact]
    public async Task Holds_only_what_arrives_after_it_apart_from_the_view_it_came_from_and_from_other_watches()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "before"));
        var watched = attempt.App.Logs.Watch();
        Assert.Empty(await watched.SnapshotAsync());
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "middle"));
        var later = watched.Watch();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "after"));
        // An error takes a place in the same sequence, so a log watch set after it starts past it.
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "boom"));
        Assert.Equal(["before", "middle", "after"], AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync()));
        Assert.Equal(["middle", "after"], AppLogsAttempt.Texts(await watched.SnapshotAsync()));
        Assert.Equal(["after"], AppLogsAttempt.Texts(await later.SnapshotAsync()));
        Assert.Empty(AppLogsAttempt.Messages(await attempt.App.Errors.Watch().SnapshotAsync()));
    }

    [Fact]
    public async Task Holds_what_arrives_after_it_on_its_own_kind_only()
    {
        var attempt = AppLogsAttempt.Open();
        var errors = attempt.App.Errors.Watch();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Error, "console error"));
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "uncaught"));
        Assert.Equal(["uncaught"], AppLogsAttempt.Messages(await errors.SnapshotAsync()));
    }
}
